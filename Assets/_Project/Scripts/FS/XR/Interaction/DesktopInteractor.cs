using System;
using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Desktop "hand" used in both first and third person. Sphere-casts from the camera
    /// (NonAlloc), hovers the nearest interactable, E grabs/releases (or presses non-grabbable
    /// items), left mouse = use/squeeze, Q = secondary (pull pin...). Same IInteractable calls as
    /// the XR bridge. Also provides the camera aim point used to aim held equipment in third person.
    /// </summary>
    public sealed class DesktopInteractor : MonoBehaviour, IInteractor
    {
        [SerializeField] DesktopInput input;
        [SerializeField] Transform viewOrigin;
        [SerializeField] Transform attachPoint;
        [SerializeField] Transform reachOrigin;
        [SerializeField] float reach = 2.4f;
        [SerializeField] float probeRadius = 0.12f;
        [SerializeField] LayerMask mask = ~0;
        [SerializeField] float holdBlendSpeed = 14f;
        [SerializeField] float aimRange = 15f;

        readonly RaycastHit[] _hits = new RaycastHit[12];
        InteractableBehaviour _hovered;
        InteractableBehaviour _held;
        InteractableBehaviour _pressing;
        Transform _heldOriginalParent;
        bool _heldWasKinematic;
        bool _heldHadGravity;
        Collider[] _heldColliders = Array.Empty<Collider>();

        public InteractorKind Kind => InteractorKind.DesktopHand;
        public Handedness Hand => Handedness.Right;
        public Transform AttachPoint => attachPoint;
        public Transform ViewOrigin => viewOrigin;
        public IInteractable Hovered => _hovered;
        public IInteractable Held => _held;
        public InteractableBehaviour HeldBehaviour => _held;

        /// <summary>Desktop has no rumble; listeners (camera shake, arm jolt) can react.</summary>
        public event Action<float, float> HapticRequested;

        public static DesktopInteractor Active { get; private set; }

        public void SendHaptic(float amplitude, float duration) => HapticRequested?.Invoke(amplitude, duration);

        public void SetViewOrigin(Transform t) => viewOrigin = t;

        void OnEnable() => Active = this;

        /// <summary>World point under the screen centre (what the player is aiming at), up to aimRange.</summary>
        public Vector3 AimPoint()
        {
            if (viewOrigin == null) return transform.position + transform.forward * 5f;
            var ray = new Ray(viewOrigin.position, viewOrigin.forward);
            if (Physics.Raycast(ray, out var hit, aimRange, mask, QueryTriggerInteraction.Ignore))
                return hit.point;
            return ray.GetPoint(aimRange);
        }

        void Update()
        {
            if (input == null || viewOrigin == null) return;
            UpdateHover();
            if (!input.GameplayEnabled) return;

            if (input.GrabPressed)
            {
                if (_held != null) Release();
                else if (_hovered != null && _hovered.CanInteract(this))
                {
                    if (_hovered.IsGrabbable) Grab(_hovered);
                    else { _pressing = _hovered; _pressing.UseStarted(this); }
                }
            }
            if (input.GrabReleased && _pressing != null)
            {
                _pressing.UseEnded(this);
                _pressing = null;
            }
            if (_held != null)
            {
                if (input.UsePressed) _held.UseStarted(this);
                else if (input.UseReleased) _held.UseEnded(this);
                if (input.SecondaryPressed && _held is ISecondaryAction sec) sec.Secondary(this);
            }
            else if (input.SecondaryPressed && _hovered is ISecondaryAction hoverSec) hoverSec.Secondary(this);
        }

        void LateUpdate()
        {
            if (_held == null || attachPoint == null) return;
            // Smoothly bring the grip point onto the hand anchor (works for FP arms and TP hand bone).
            Transform t = _held.transform;
            Transform grip = _held.GripPoint;
            Quaternion gripLocal = Quaternion.Inverse(t.rotation) * grip.rotation;
            Quaternion targetRot = attachPoint.rotation * Quaternion.Inverse(gripLocal);
            Vector3 gripOffsetWorld = targetRot * (Quaternion.Inverse(t.rotation) * (grip.position - t.position));
            Vector3 targetPos = attachPoint.position - gripOffsetWorld;
            float k = 1f - Mathf.Exp(-holdBlendSpeed * Time.deltaTime);
            t.SetPositionAndRotation(Vector3.Lerp(t.position, targetPos, k), Quaternion.Slerp(t.rotation, targetRot, k));
        }

        void UpdateHover()
        {
            InteractableBehaviour best = null;
            if (_held == null)
            {
                Vector3 origin = viewOrigin.position;
                // In third person the camera is behind the avatar: measure reach from the body.
                float extra = reachOrigin != null ? Vector3.Distance(origin, reachOrigin.position) : 0f;
                int n = Physics.SphereCastNonAlloc(origin, probeRadius, viewOrigin.forward, _hits, reach + extra, mask, QueryTriggerInteraction.Collide);
                float bestDist = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    var col = _hits[i].collider;
                    if (col == null) continue;
                    var ib = col.GetComponentInParent<InteractableBehaviour>();
                    if (ib == null || !ib.CanInteract(this)) continue;
                    if (reachOrigin != null && (col.ClosestPoint(reachOrigin.position) - reachOrigin.position).sqrMagnitude > (reach + 0.3f) * (reach + 0.3f)) continue;
                    if (_hits[i].distance < bestDist) { bestDist = _hits[i].distance; best = ib; }
                }
            }
            if (best == _hovered) return;
            if (_hovered != null) _hovered.SetHovered(this, false);
            _hovered = best;
            if (_hovered != null) _hovered.SetHovered(this, true);
        }

        void Grab(InteractableBehaviour target)
        {
            if (_hovered != null) { _hovered.SetHovered(this, false); _hovered = null; }
            _held = target;
            Transform t = target.transform;
            _heldOriginalParent = t.parent;
            var rb = target.Body;
            if (rb != null)
            {
                _heldWasKinematic = rb.isKinematic;
                _heldHadGravity = rb.useGravity;
                if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
                rb.isKinematic = true;
                rb.useGravity = false;
            }
            _heldColliders = target.GetComponentsInChildren<Collider>(); // once per grab, not per frame
            for (int i = 0; i < _heldColliders.Length; i++)
                if (!_heldColliders[i].isTrigger) _heldColliders[i].enabled = false;
            target.GrabStarted(this);
        }

        public void Release()
        {
            if (_held == null) return;
            var target = _held;
            _held = null;
            // Restore physics first so the item can then place itself (blanket over a pan, bracket snap).
            target.transform.SetParent(_heldOriginalParent, true);
            for (int i = 0; i < _heldColliders.Length; i++)
                if (_heldColliders[i] != null) _heldColliders[i].enabled = true;
            _heldColliders = Array.Empty<Collider>();
            var rb = target.Body;
            if (rb != null)
            {
                rb.isKinematic = _heldWasKinematic;
                rb.useGravity = _heldHadGravity;
            }
            target.GrabEnded(this);
        }

        void OnDisable()
        {
            if (_pressing != null) { _pressing.UseEnded(this); _pressing = null; }
            Release();
            if (_hovered != null) { _hovered.SetHovered(this, false); _hovered = null; }
            if (Active == this) Active = null;
        }
    }
}
