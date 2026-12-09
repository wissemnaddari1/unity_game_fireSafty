using Project.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Handedness = Project.Core.Handedness;

namespace Project.FS.XR
{
    /// <summary>
    /// One VR hand (replaces the controller model and the desktop body). The realistic rigged hand (XR Hands model,
    /// skin material, wrist + short sleeve) follows the tracked controller, and the grab / poke interactors ride on it:
    /// <list type="bullet">
    /// <item>Physical hand: a kinematic body swept from its last pose to the tracked pose; walls, desks and people stop
    /// it (the real hand continues, the visual hand and what it holds stay outside). Far apart → it catches up.</item>
    /// <item>Fingers: controller mode = index from the trigger, middle/ring/little from the grip, thumb from the
    /// thumb touch sensors, smoothed (no jitter). Holding = the item's <see cref="VRGrabPose"/> curls + trigger squeeze.
    /// Hand tracking (XR Hands subsystem) drives the same model joint by joint when the hands are tracked.</item>
    /// <item>Haptics: touch (hover), grab, release, poke press; equipment adds pressure / recoil / heat pulses.</item>
    /// </list>
    /// </summary>
    [DefaultExecutionOrder(-110)] // before the XR Interaction Manager (-105): grabs see this frame's hand pose
    public sealed class VRHand : MonoBehaviour
    {
        [SerializeField] Handedness hand = Handedness.Right;
        [SerializeField] Transform tracked;              // the controller transform written by tracking
        [SerializeField] HandPoser poser;
        [SerializeField] XRBaseInputInteractor grabInteractor;
        [SerializeField] XRPokeInteractor pokeInteractor;
        [SerializeField] Transform gripAttach;
        [SerializeField] XRHandSkeletonDriver skeletonDriver;
        [SerializeField] XRHandTrackingEvents trackingEvents;
        [SerializeField] LayerMask blockMask = ~0;
        [SerializeField] float palmRadius = 0.04f;
        [SerializeField] float catchUpDistance = 0.35f;
        [SerializeField] float curlSmoothing = 18f;

        static VRHand s_Left, s_Right;

        InputAction _grip, _trigger, _thumbTouch, _indexTouch;
        readonly RaycastHit[] _hits = new RaycastHit[8];
        readonly float[] _curl = new float[5];
        bool _blocked;
        bool _trackingMode;
        Vector3 _lastPos;
        Vector3 _velocity;

        /// <summary>Smoothed world velocity of the physical hand (m/s).</summary>
        public Vector3 Velocity => _velocity;
        Transform _modelParent;
        Vector3 _modelPos, _modelScale;
        Quaternion _modelRot;

        public Handedness Hand => hand;
        public HandPoser Poser => poser;
        public Transform Tracked => tracked;
        public XRBaseInputInteractor GrabInteractor => grabInteractor;
        public XRPokeInteractor PokeInteractor => pokeInteractor;
        public Transform GripAttach => gripAttach != null ? gripAttach : transform;
        /// <summary>The visual hand is held back by geometry this frame.</summary>
        public bool Blocked => _blocked;
        public bool HandTracked => trackingEvents != null && trackingEvents.handIsTracked;
        public Transform IndexTip => poser != null ? poser.IndexTip : transform;
        /// <summary>Palm centre (world), for touch gestures (victim, door heat check).</summary>
        public Vector3 PalmPosition => transform.position;
        /// <summary>Back of the hand direction (world): the hot-door check uses the back of the hand.</summary>
        public Vector3 BackOfHand => poser != null && poser.Frame != null ? poser.Frame.up : transform.up;
        public IXRSelectInteractable Held => grabInteractor != null && grabInteractor.hasSelection ? grabInteractor.interactablesSelected[0] : null;
        /// <summary>Test override of the grip / trigger values (negative = read the controller).</summary>
        public float GripOverride { get; set; } = -1f;
        public float TriggerOverride { get; set; } = -1f;
        public float Grip => GripOverride >= 0f ? GripOverride : _grip.ReadValue<float>();
        public float Trigger => TriggerOverride >= 0f ? TriggerOverride : _trigger.ReadValue<float>();

        public static VRHand Left => s_Left;
        public static VRHand Right => s_Right;
        public static VRHand Get(Handedness h) => h == Handedness.Left ? s_Left : s_Right;

        void Awake()
        {
            string side = hand == Handedness.Left ? "{LeftHand}" : "{RightHand}";
            _grip = new InputAction(null, InputActionType.Value, "<XRController>" + side + "/{Grip}");
            _trigger = new InputAction(null, InputActionType.Value, "<XRController>" + side + "/{Trigger}");
            _thumbTouch = new InputAction(null, InputActionType.Button, "<XRController>" + side + "/{Primary2DAxisTouch}");
            _thumbTouch.AddBinding("<XRController>" + side + "/{PrimaryTouch}");
            _thumbTouch.AddBinding("<XRController>" + side + "/{SecondaryTouch}");
            _indexTouch = new InputAction(null, InputActionType.Button, "<XRController>" + side + "/{TriggerTouch}");
        }

        void Start()
        {
            if (poser == null) return;
            var m = poser.transform;
            _modelParent = m.parent; _modelPos = m.localPosition; _modelRot = m.localRotation; _modelScale = m.localScale;
        }

        void OnEnable()
        {
            if (hand == Handedness.Left) s_Left = this; else s_Right = this;
            _grip.Enable(); _trigger.Enable(); _thumbTouch.Enable(); _indexTouch.Enable();
            if (grabInteractor != null)
            {
                grabInteractor.hoverEntered.AddListener(OnHover);
                grabInteractor.selectEntered.AddListener(OnSelect);
                grabInteractor.selectExited.AddListener(OnRelease);
            }
            if (pokeInteractor != null) pokeInteractor.selectEntered.AddListener(OnPoke);
            SnapToTracked();
        }

        void OnDisable()
        {
            if (s_Left == this) s_Left = null;
            if (s_Right == this) s_Right = null;
            _grip.Disable(); _trigger.Disable(); _thumbTouch.Disable(); _indexTouch.Disable();
            if (grabInteractor != null)
            {
                grabInteractor.hoverEntered.RemoveListener(OnHover);
                grabInteractor.selectEntered.RemoveListener(OnSelect);
                grabInteractor.selectExited.RemoveListener(OnRelease);
            }
            if (pokeInteractor != null) pokeInteractor.selectEntered.RemoveListener(OnPoke);
        }

        void OnDestroy()
        {
            _grip.Dispose(); _trigger.Dispose(); _thumbTouch.Dispose(); _indexTouch.Dispose();
        }

        // ------------------------------------------------------------------ haptics

        public void Haptic(float amplitude, float duration)
        {
            if (grabInteractor != null) grabInteractor.SendHapticImpulse(amplitude, duration);
        }

        void OnHover(HoverEnterEventArgs a) { if (!grabInteractor.hasSelection) Haptic(0.08f, 0.02f); }
        void OnSelect(SelectEnterEventArgs a) => Haptic(0.3f, 0.06f);
        void OnRelease(SelectExitEventArgs a) => Haptic(0.15f, 0.04f);
        void OnPoke(SelectEnterEventArgs a) => Haptic(0.5f, 0.05f);

        // ------------------------------------------------------------------ follow (physical hand)

        public void SnapToTracked()
        {
            if (tracked == null) return;
            transform.SetPositionAndRotation(tracked.position, tracked.rotation);
            _lastPos = tracked.position; _velocity = Vector3.zero;
            _blocked = false;
        }

        void Update() => Follow();

        void LateUpdate()
        {
            Follow();
            float dt = Time.deltaTime;
            if (dt > 1e-5f) _velocity = Vector3.Lerp(_velocity, (transform.position - _lastPos) / dt, 0.6f);
            _lastPos = transform.position;
            UpdateFingers(dt);
        }

        public void Follow()
        {
            if (tracked == null) return;
            Vector3 from = transform.position, to = tracked.position;
            Vector3 d = to - from;
            float dist = d.magnitude;
            Quaternion rot = tracked.rotation;
            if (dist < 1e-5f) { transform.SetPositionAndRotation(to, rot); _blocked = false; return; }
            // Far from the real hand (recentre, hand back from behind a wall): catch up only if the real hand is
            // reachable from the head without passing through geometry; otherwise keep sliding along the obstacle.
            if (dist > catchUpDistance)
            {
                Transform head = PlayerLocator.Head;
                Vector3 h = head != null ? head.position : to;
                Vector3 hd = to - h;
                if (hd.sqrMagnitude < 1e-6f || FreeDistance(h, hd.normalized, hd.magnitude) >= hd.magnitude - 1e-4f)
                {
                    transform.SetPositionAndRotation(to, rot); _blocked = false; return;
                }
            }
            float best = FreeDistance(from, d / dist, dist);
            _blocked = best < dist - 1e-4f;
            transform.SetPositionAndRotation(from + d / dist * Mathf.Max(0f, best - 0.002f), rot);
        }

        /// <summary>How far the palm sphere travels from <paramref name="from"/> along <paramref name="dir"/> before a blocking hit.</summary>
        float FreeDistance(Vector3 from, Vector3 dir, float dist)
        {
            int n = Physics.SphereCastNonAlloc(from, palmRadius, dir, _hits, dist, blockMask, QueryTriggerInteraction.Ignore);
            float best = dist;
            for (int i = 0; i < n; i++)
            {
                var c = _hits[i].collider;
                if (!Blocks(c)) continue;
                if (_hits[i].distance <= 0f) continue; // started inside: let it slide out rather than stick
                if (_hits[i].distance < best) best = _hits[i].distance;
            }
            return best;
        }

        bool Blocks(Collider c)
        {
            if (c == null || c.isTrigger) return false;
            if (c.transform.IsChildOf(transform)) return false;
            var rig = transform.root;
            if (c.transform.IsChildOf(rig)) return false;
            var ib = c.GetComponentInParent<InteractableBehaviour>();
            if (ib != null && ib.IsHeld) return false;                          // what we (or the other hand) hold
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic) return false;                    // loose props: pushed, not blocking
            var xi = c.GetComponentInParent<XRBaseInteractable>();
            if (xi != null && xi.isHovered && grabInteractor != null && grabInteractor.IsHovering(xi)) return false; // reach in to grab it
            return true;
        }

        // ------------------------------------------------------------------ fingers

        void UpdateFingers(float dt)
        {
            if (poser == null) return;
            bool tracking = HandTracked && skeletonDriver != null;
            if (tracking != _trackingMode) SetTrackingMode(tracking);
            if (tracking) return;

            float t0, t1, t2, t3, t4, squeeze = 0f;
            var held = Held;
            var pose = held != null ? VRGrabPose.For(held) : null;
            if (pose != null && pose.Pose != null)
            {
                var p = pose.Pose;
                t0 = p.thumb; t1 = p.index; t2 = p.middle; t3 = p.ring; t4 = p.little;
                squeeze = Trigger * p.squeeze;
            }
            else if (held != null)
            {
                t0 = 0.55f; t1 = 0.8f; t2 = 0.85f; t3 = 0.85f; t4 = 0.85f;
                squeeze = Trigger * 0.15f;
            }
            else
            {
                float grip = Grip, trig = Trigger;
                bool thumb = _thumbTouch.IsPressed();
                bool indexTouch = _indexTouch.IsPressed();
                t1 = Mathf.Max(trig, indexTouch ? 0.22f : 0.06f);           // pointing = grip without trigger
                t2 = t3 = t4 = Mathf.Lerp(0.08f, 0.95f, grip);
                t0 = Mathf.Max(thumb ? 0.55f : 0.12f, grip * 0.45f);
            }
            float k = 1f - Mathf.Exp(-curlSmoothing * dt);
            _curl[0] = Mathf.Lerp(_curl[0], t0, k); _curl[1] = Mathf.Lerp(_curl[1], t1, k); _curl[2] = Mathf.Lerp(_curl[2], t2, k);
            _curl[3] = Mathf.Lerp(_curl[3], t3, k); _curl[4] = Mathf.Lerp(_curl[4], t4, k);
            poser.SetCurls(_curl[0], _curl[1], _curl[2], _curl[3], _curl[4]);
            poser.Squeeze = squeeze;
        }

        /// <summary>
        /// Hand tracking: XR Hands drives the model root in tracking space (Camera Offset) and every joint, so the model
        /// leaves the controller pivot; back on controllers it returns to the pivot and the curls take over again.
        /// </summary>
        void SetTrackingMode(bool on)
        {
            _trackingMode = on;
            var m = poser.transform;
            if (on)
            {
                if (tracked != null && tracked.parent != null) m.SetParent(tracked.parent, false); // tracking space, scale kept
            }
            else if (_modelParent != null)
            {
                m.SetParent(_modelParent, false);
                m.SetLocalPositionAndRotation(_modelPos, _modelRot);
                m.localScale = _modelScale;
            }
            skeletonDriver.enabled = on;
            poser.enabled = !on;
        }

        /// <summary>Current smoothed curl of a finger (0 thumb .. 4 little).</summary>
        public float Curl(int finger) => _curl[finger];
    }
}
