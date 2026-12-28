using Project.Core;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// VR grounding: the player's body is glued to the floor whatever the head does.
    /// <list type="bullet">
    /// <item>Tracking origin Floor: the camera Y is the real head height above the floor, nothing else is added
    /// (seated / device mode adds a fixed calibrated offset). Pitch and roll never touch the rig.</item>
    /// <item>An invisible CharacterController capsule stands under the head (XZ), its height = head height
    /// (0.5-2.2 m). XRI stick locomotion moves it with collisions; this component handles the rest.</item>
    /// <item>Physical walking into walls/furniture: the capsule (above the step height) and the head sphere are
    /// pushed back out of geometry horizontally, so the player is never inside it. A head pushed into a ceiling or
    /// a desk top (cannot be pushed down) fades the view to black instead.</item>
    /// <item>Gravity + ground snap on the floor colliders, steps up to <see cref="stepOffset"/> (stairs), no climbing.</item>
    /// <item>Stance from the real head height: crouch below ~1.0 m, crawl below ~0.6 m (hysteresis). The stick-click
    /// toggle (seated fallback) lowers only the camera, like a real crouch.</item>
    /// </list>
    /// Runs after XRI locomotion (LateUpdate). <see cref="Step"/> is public so PlayMode tests can drive it frame by frame.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class VRBodyController : MonoBehaviour
    {
        public const float MinHeight = 0.5f, MaxHeight = 2.2f;
        public const float CrouchBelow = 1.0f, CrawlBelow = 0.6f, Hysteresis = 0.05f;

        [SerializeField] XROrigin origin;
        [SerializeField] LayerMask environmentMask = ~0;
        [SerializeField] float radius = 0.18f;
        [SerializeField] float stepOffset = 0.35f;
        [SerializeField] float slopeLimit = 45f;
        [SerializeField] float snapDistance = 0.45f;
        [SerializeField] float gravity = -9.81f;
        [SerializeField] float headRadius = 0.11f;
        [SerializeField] ScreenFade fade;

        CharacterController _cc;
        CapsuleCollider _bodyProbe;
        SphereCollider _headProbe;
        Transform _bodyAnchor;
        Transform _cameraOffset;
        readonly Collider[] _hits = new Collider[24];
        float _verticalVelocity;
        float _virtualDrop;
        float _baseOffset;
        bool _seatedToggleCrawl;

        public float HeadHeight { get; private set; } = 1.65f;
        public Stance Stance { get; private set; } = Stance.Stand;
        public bool Grounded { get; private set; } = true;
        public bool HeadBlocked { get; private set; }
        public Vector3 LastPushBack { get; private set; }
        /// <summary>The last collider that pushed the body or head out (diagnostics).</summary>
        public Collider LastPushedBy { get; private set; }
        public float VirtualDrop => _virtualDrop;
        public Transform BodyAnchor => _bodyAnchor != null ? _bodyAnchor : transform;
        public XROrigin Origin => origin;
        public CharacterController Capsule => _cc;
        public Transform Head => origin != null && origin.Camera != null ? origin.Camera.transform : null;
        public LayerMask EnvironmentMask => environmentMask;
        /// <summary>Tests and the menu: disable to freeze grounding.</summary>
        public bool Simulate { get; set; } = true;

        void Awake()
        {
            if (origin == null) origin = GetComponent<XROrigin>();
            _cc = GetComponent<CharacterController>();
            _cc.radius = radius;
            _cc.stepOffset = stepOffset;
            _cc.slopeLimit = slopeLimit;
            _cc.skinWidth = 0.02f;
            _cc.minMoveDistance = 0f;
            _cameraOffset = origin != null && origin.CameraFloorOffsetObject != null ? origin.CameraFloorOffsetObject.transform : null;

            var probes = new GameObject("BodyProbes");
            probes.transform.SetParent(transform, false);
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) probes.layer = playerLayer;
            _bodyProbe = probes.AddComponent<CapsuleCollider>();
            _bodyProbe.isTrigger = true;
            _bodyProbe.direction = 1;
            _headProbe = probes.AddComponent<SphereCollider>();
            _headProbe.isTrigger = true;
            _headProbe.radius = headRadius;
            // Never collide with the player's own layer (hands, held items) in the queries.
            if (playerLayer >= 0) environmentMask &= ~(1 << playerLayer);

            _bodyAnchor = new GameObject("BodyAnchor").transform;
            _bodyAnchor.SetParent(transform, false);
            if (fade == null) fade = GetComponentInChildren<ScreenFade>(true);
        }

        void OnEnable()
        {
            if (PlayerLocator.IsVR) PlayerLocator.Body = BodyAnchor;
        }

        void Start()
        {
            ApplyTrackingMode(ComfortSettings.Current.seated);
            if (PlayerLocator.IsVR) PlayerLocator.Body = BodyAnchor;
        }

        void LateUpdate()
        {
            if (Simulate) Step(Time.deltaTime);
        }

        // ------------------------------------------------------------------ calibration

        /// <summary>
        /// Standing eye height under the XR Interaction Simulator: its headset starts at the tracking origin (y 0) and
        /// no OpenXR runtime lifts a Floor origin, so the camera offset carries the height instead.
        /// </summary>
        public const float SimulatorEyeHeight = 1.65f;

        /// <summary>Standing = Floor origin (real height). Seated = Device origin + offset so the eyes sit at standing height.</summary>
        public void ApplyTrackingMode(bool seated)
        {
            if (origin == null) return;
            var s = ComfortSettings.Current;
            if (seated)
            {
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
                origin.CameraYOffset = 1.2f + s.seatedHeightOffset;
                _baseOffset = origin.CameraYOffset;
            }
            else
            {
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                var pmc = PlayerModeController.Instance;
                _baseOffset = pmc != null && pmc.UsingSimulator ? SimulatorEyeHeight : 0f;
            }
            _virtualDrop = 0f;
        }

        /// <summary>Seated calibration: the current real head pose becomes a standing eye height (1.65 m).</summary>
        public void CalibrateSeatedHeight(float targetEye = 1.65f)
        {
            if (origin == null || origin.Camera == null) return;
            float deviceY = origin.Camera.transform.localPosition.y;
            if (origin.CurrentTrackingOriginMode == UnityEngine.XR.TrackingOriginModeFlags.Floor) return; // standing: real height is right
            _baseOffset = Mathf.Max(0f, targetEye - deviceY);
            origin.CameraYOffset = _baseOffset;
        }

        /// <summary>Recenter: put the head on the body anchor's spot, facing <paramref name="yaw"/>.</summary>
        public void Recenter() => WarpHeadTo(BodyAnchor.position, transform.eulerAngles.y + (Head != null ? Head.localEulerAngles.y : 0f));

        /// <summary>Teleports so the head's floor point lands on <paramref name="floorPoint"/> and the head yaw equals <paramref name="yaw"/>.</summary>
        public void WarpHeadTo(Vector3 floorPoint, float yaw)
        {
            var head = Head;
            if (head == null) { transform.SetPositionAndRotation(floorPoint, Quaternion.Euler(0f, yaw, 0f)); return; }
            // Yaw: rotate the rig so the head's horizontal forward matches.
            Vector3 f = head.forward; f.y = 0f;
            float headYaw = f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f).eulerAngles.y : transform.eulerAngles.y;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y + Mathf.DeltaAngle(headYaw, yaw), 0f);
            // Position: the head's XZ over the point, the rig's Y (floor) on the point.
            Vector3 headLocal = transform.InverseTransformPoint(head.position);
            Vector3 offset = transform.rotation * new Vector3(headLocal.x, 0f, headLocal.z);
            transform.position = floorPoint - offset;
            _verticalVelocity = 0f;
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------ seated fallback (stick click)

        /// <summary>Eye heights the stick-click fallback brings the camera to (below the physical thresholds).</summary>
        public const float VirtualCrouchEye = 0.9f, VirtualCrawlEye = 0.45f;

        /// <summary>Seated / accessibility fallback for C: lowers only the camera to a crouch eye height.</summary>
        public void ToggleVirtualCrouch()
        {
            _seatedToggleCrawl = false;
            _virtualDrop = _virtualDrop > 0.01f ? 0f : DropTo(VirtualCrouchEye);
        }

        /// <summary>Seated fallback for X: crawl eye height; again = back to crouch (never straight up into the smoke).</summary>
        public void ToggleVirtualCrawl()
        {
            _seatedToggleCrawl = !_seatedToggleCrawl;
            _virtualDrop = DropTo(_seatedToggleCrawl ? VirtualCrawlEye : VirtualCrouchEye);
        }

        /// <summary>Camera drop that brings the current (undropped) head height to <paramref name="eye"/>.</summary>
        float DropTo(float eye)
        {
            float natural = HeadHeight + _virtualDrop;
            return Mathf.Max(0f, natural - eye);
        }

        // ------------------------------------------------------------------ per frame

        public void Step(float dt)
        {
            var head = Head;
            if (head == null || _cc == null) return;
            if (_cameraOffset != null)
            {
                var lp = _cameraOffset.localPosition;
                float want = _baseOffset - _virtualDrop;
                if (Mathf.Abs(lp.y - want) > 1e-4f) _cameraOffset.localPosition = new Vector3(0f, want, 0f);
            }

            // 1. Capsule under the head, height = head height (pitch/roll of the head are irrelevant).
            Vector3 headLocal = transform.InverseTransformPoint(head.position);
            HeadHeight = headLocal.y;
            float h = Mathf.Clamp(headLocal.y, MinHeight, MaxHeight);
            _cc.height = h;
            _cc.center = new Vector3(headLocal.x, h * 0.5f + _cc.skinWidth, headLocal.z);
            _bodyAnchor.localPosition = new Vector3(headLocal.x, 0f, headLocal.z);
            _bodyAnchor.localRotation = Quaternion.Euler(0f, head.localEulerAngles.y, 0f);

            // 1b. The CharacterController (XRI locomotion moves it) must not shove the player off pass-through volumes either.
            IgnorePassThrough(headLocal, h);

            // 2. Push the body and head out of walls / furniture (horizontal only: Y is the ground's business).
            Vector3 push = Vector3.zero;
            for (int iter = 0; iter < 3; iter++)
            {
                Vector3 p = ResolveBody(headLocal, h) + ResolveHead(head.position);
                if (p.sqrMagnitude < 1e-8f) break;
                transform.position += p;
                push += p;
                Physics.SyncTransforms();
            }
            LastPushBack = push;
            HeadBlocked = HeadOverlapsVertically(head.position);
            if (fade != null) fade.SetBlocked(HeadBlocked);

            // 3. Ground: snap onto floors and steps, fall with gravity otherwise.
            Ground(headLocal, dt);

            // 4. Stance from the head height (hysteresis so it doesn't flicker at the threshold).
            float eye = HeadHeight;
            Stance s = Stance;
            switch (s)
            {
                case Stance.Stand: if (eye < CrouchBelow - Hysteresis) s = eye < CrawlBelow - Hysteresis ? Stance.Crawl : Stance.Crouch; break;
                case Stance.Crouch: if (eye > CrouchBelow + Hysteresis) s = Stance.Stand; else if (eye < CrawlBelow - Hysteresis) s = Stance.Crawl; break;
                default: if (eye > CrawlBelow + Hysteresis) s = eye > CrouchBelow + Hysteresis ? Stance.Stand : Stance.Crouch; break;
            }
            Stance = s;
            if (PlayerLocator.IsVR)
            {
                PlayerLocator.Stance = s;
                PlayerLocator.EyeHeight = eye;
            }
        }

        readonly Collider[] _near = new Collider[24];
        readonly System.Collections.Generic.Dictionary<Collider, bool> _passThrough = new System.Collections.Generic.Dictionary<Collider, bool>();

        void IgnorePassThrough(Vector3 headLocal, float h)
        {
            if (_cc == null) return;
            Vector3 a = transform.TransformPoint(new Vector3(headLocal.x, 0.05f, headLocal.z));
            Vector3 b = transform.TransformPoint(new Vector3(headLocal.x, Mathf.Max(0.1f, h), headLocal.z));
            int n = Physics.OverlapCapsuleNonAlloc(a, b, radius + 0.5f, _near, environmentMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = _near[i];
                if (!_passThrough.TryGetValue(c, out bool pass))
                {
                    pass = c.GetComponentInParent<PassThroughVolume>() != null;
                    if (_passThrough.Count > 256) _passThrough.Clear();
                    _passThrough[c] = pass;
                }
                if (pass) Physics.IgnoreCollision(_cc, c, true); // re-applied each frame: a disabled collider loses the pair
            }
        }

        Vector3 ResolveBody(Vector3 headLocal, float h)
        {
            // Only the part above the step height: steps and thresholds are climbed, not pushed against.
            float bottom = stepOffset + radius;
            float top = Mathf.Max(bottom, h - radius);
            Vector3 a = transform.TransformPoint(new Vector3(headLocal.x, bottom, headLocal.z));
            Vector3 b = transform.TransformPoint(new Vector3(headLocal.x, top, headLocal.z));
            _bodyProbe.radius = radius;
            _bodyProbe.height = (top - bottom) + radius * 2f;
            _bodyProbe.center = Vector3.zero;
            Vector3 probePos = (a + b) * 0.5f;
            int n = Physics.OverlapCapsuleNonAlloc(a, b, radius, _hits, environmentMask, QueryTriggerInteraction.Ignore);
            return Accumulate(n, _bodyProbe, probePos);
        }

        Vector3 ResolveHead(Vector3 headPos)
        {
            int n = Physics.OverlapSphereNonAlloc(headPos, headRadius, _hits, environmentMask, QueryTriggerInteraction.Ignore);
            _headProbe.center = Vector3.zero;
            return Accumulate(n, _headProbe, headPos);
        }

        Vector3 Accumulate(int n, Collider probe, Vector3 probePos)
        {
            Vector3 push = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                var c = _hits[i];
                if (!Blocks(c)) continue;
                if (!Physics.ComputePenetration(probe, probePos, Quaternion.identity, c, c.transform.position, c.transform.rotation, out Vector3 dir, out float dist)) continue;
                dir.y = 0f;
                if (dir.sqrMagnitude < 1e-6f) continue; // pure vertical overlap (ceiling, desk top): handled by the fade
                dir.Normalize();
                // Penetration is measured along the full direction; horizontally we need dist / cos.
                push += dir * (dist + 0.002f);
                LastPushedBy = c;
            }
            return push;
        }

        bool Blocks(Collider c)
        {
            if (c == null || c == _cc || c.isTrigger) return false;
            if (c.transform.IsChildOf(transform)) return false;               // hands, held items, probes
            // A door is solid, also with its handle in the hand (it used to count as "carried": one walked through the
            // closed leaf). Swung open by hand, it no longer pushes the body that pulls it.
            var door = c.GetComponentInParent<FireDoor>();
            if (door != null) return door.DriverHand == null || door.OpenAmount01 < 0.15f;
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic) return false;                 // loose props get pushed by physics instead
            // What the hands carry never shoves the body — nor its parts on their own kinematic bodies (extinguisher
            // pin, hose nozzle): they ride along with the held item, so the body would be pushed forever.
            foreach (var ib in c.GetComponentsInParent<InteractableBehaviour>()) if (ib.IsHeld) return false;
            if (c.GetComponentInParent<VRHand>() != null) return false;
            if (c.gameObject.layer == 5) return false;                       // UI buttons (world panels, wrist menu)
            var xi = c.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
            if (xi != null && xi.isSelected) return false;                    // in a hand or a body socket (phone, belt): rides with the player
            if (c.GetComponentInParent<PassThroughVolume>() != null) return false;   // coarse volumes (victim box): kneel beside the body
            return true;
        }

        /// <summary>
        /// A grabbable item is never a floor: in a level it is a loose (dynamic) prop anyway; on a static display (the
        /// menu's kinematic AED case, 20 cm high) the body would otherwise step up onto it.
        /// </summary>
        static bool IsProp(Collider c) => c.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() != null;

        readonly RaycastHit[] _groundHits = new RaycastHit[16];

        bool HeadOverlapsVertically(Vector3 headPos)
        {
            int n = Physics.OverlapSphereNonAlloc(headPos, headRadius * 0.8f, _hits, environmentMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Blocks(_hits[i])) return true;
            return false;
        }

        void Ground(Vector3 headLocal, float dt)
        {
            float castUp = stepOffset + radius;
            Vector3 feet = transform.TransformPoint(new Vector3(headLocal.x, 0f, headLocal.z));
            Vector3 from = feet + Vector3.up * castUp;
            float reach = castUp + snapDistance + Mathf.Max(0f, -_verticalVelocity * dt);
            // Nearest blocking surface below (pass-through volumes, held items and hands are skipped, not stood on).
            bool found = false; RaycastHit hit = default;
            int hn = Physics.SphereCastNonAlloc(from, radius * 0.9f, Vector3.down, _groundHits, reach, environmentMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hn; i++)
            {
                var h = _groundHits[i];
                if (h.distance <= 0f && h.point == Vector3.zero) continue; // started inside it
                if (!Blocks(h.collider) || IsProp(h.collider) || (found && h.distance >= hit.distance)) continue;
                hit = h; found = true;
            }
            if (found && hit.normal.y >= Mathf.Cos(slopeLimit * Mathf.Deg2Rad))
            {
                float groundY = from.y - hit.distance - radius * 0.9f;
                float dy = groundY - transform.position.y;
                if (dy <= stepOffset + 1e-3f)
                {
                    Vector3 p = transform.position;
                    // Step up/down smoothly (stairs), settle exactly on flat floors.
                    p.y = Mathf.Abs(dy) < 0.02f ? groundY : Mathf.Lerp(p.y, groundY, 1f - Mathf.Exp(-18f * dt));
                    transform.position = p;
                    _verticalVelocity = 0f;
                    Grounded = true;
                    _lastFloor = new Vector3(feet.x, p.y, feet.z);
                    _hasFloor = true;
                    return;
                }
            }
            // Nothing under the feet within reach: fall (never through a floor: the cast above covers this frame's drop).
            Grounded = false;
            _verticalVelocity = Mathf.Max(_verticalVelocity + gravity * dt, -20f);
            transform.position += Vector3.up * (_verticalVelocity * dt);
            // Off the edge of the level (a headset walked past the last floor): never fall forever, back onto the
            // last floor stood on, facing the same way.
            if (_hasFloor && transform.position.y < _lastFloor.y - FallLimit)
            {
                var head = Head;
                Vector3 f = head != null ? Vector3.ProjectOnPlane(head.forward, Vector3.up) : transform.forward;
                WarpHeadTo(_lastFloor, f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f).eulerAngles.y : transform.eulerAngles.y);
                FallRecoveries++;
            }
        }

        /// <summary>A fall deeper than this below the last floor is off the level: the body is put back on that floor.</summary>
        public const float FallLimit = 5f;
        Vector3 _lastFloor;
        bool _hasFloor;
        /// <summary>How many times the body was put back after falling off the level (tests, diagnostics).</summary>
        public int FallRecoveries { get; private set; }
    }
}
