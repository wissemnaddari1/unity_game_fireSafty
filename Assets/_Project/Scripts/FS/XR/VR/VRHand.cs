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
    /// skin material, a floating hand whose wrist end fades out: no arm, sleeve, watch, disc or cap) follows the tracked controller, and the grab / poke interactors ride on it:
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
        float _punchCooldown;
        Collider _blocker;
        Vector3 _lastTracked;

        /// <summary>Hand speed that counts as a punch / slap (m/s).</summary>
        public const float PunchSpeed = 1.0f;
        Transform _modelParent;
        Vector3 _modelPos, _modelScale;
        Quaternion _modelRot;

        public Handedness Hand => hand;
        public HandPoser Poser => poser;
        public Transform Tracked => tracked;
        public XRBaseInputInteractor GrabInteractor => grabInteractor;
        public XRPokeInteractor PokeInteractor => pokeInteractor;
        /// <summary>This hand as a game interactor (bridge proxy of its grab interactor): haptics, logs, orders.</summary>
        public IInteractor Interactor => grabInteractor != null ? XRInteractableBridge.For(grabInteractor) : null;
        public Transform GripAttach => gripAttach != null ? gripAttach : transform;
        /// <summary>The visual hand is held back by geometry this frame.</summary>
        public bool Blocked => _blocked;
        /// <summary>Real hand tracking (never in the simulator: its hands are its controllers).</summary>
        public bool HandTracked => trackingEvents != null && trackingEvents.handIsTracked && !PlayerModeController.SimulatorActive;
        public Transform IndexTip => poser != null ? poser.IndexTip : transform;
        /// <summary>Palm centre (world), for touch gestures (victim, door heat check).</summary>
        public Vector3 PalmPosition => transform.position;
        /// <summary>Back of the hand direction (world): the hot-door check uses the back of the hand.</summary>
        public Vector3 BackOfHand => poser != null && poser.Frame != null ? poser.Frame.up : transform.up;
        /// <summary>Something is in this hand.</summary>
        public bool Holds => grabInteractor != null && grabInteractor.hasSelection;
        public IXRSelectInteractable Held => grabInteractor != null && grabInteractor.hasSelection ? grabInteractor.interactablesSelected[0] : null;
        /// <summary>Test override of the grip / trigger values (negative = read the controller).</summary>
        public float GripOverride { get; set; } = -1f;
        public float TriggerOverride { get; set; } = -1f;
        public float Grip => GripOverride >= 0f ? GripOverride : _grip.ReadValue<float>();
        public float Trigger => TriggerOverride >= 0f ? TriggerOverride : _trigger.ReadValue<float>();

        public static VRHand Left => s_Left;
        public static VRHand Right => s_Right;
        public static VRHand Get(Handedness h) => h == Handedness.Left ? s_Left : s_Right;

        static readonly VRHand[] s_Both = new VRHand[2];
        /// <summary>Left and right hands (either may be null) in a shared array: per-frame loops allocate nothing.</summary>
        public static VRHand[] Both { get { s_Both[0] = s_Left; s_Both[1] = s_Right; return s_Both; } }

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
            if (grabInteractor != null && grabInteractor.targetFilter == null) grabInteractor.targetFilter = new VRPartFirstFilter();
            ConfigureRay();
            if (poser != null)
            {
                var m = poser.transform;
                _modelParent = m.parent; _modelPos = m.localPosition; _modelRot = m.localRotation; _modelScale = m.localScale;
                MakePokeIndicator();
            }
            var skin = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r != _pokeDot && r.GetComponentInParent<XRBaseInteractable>() == null) skin.Add(r);
            _skin = skin.ToArray();
        }

        /// <summary>
        /// A controller closer than this to the eyes hides its hand (shown again past <see cref="ShowFartherThan"/>):
        /// at a few cm a hand-sized mesh would fill the view, cut open by the near plane. Also covers the first frames,
        /// before the controller has a pose and sits at the tracking origin, i.e. in the eyes.
        /// </summary>
        public const float HideCloserThan = 0.12f, ShowFartherThan = 0.14f;
        Renderer[] _skin = System.Array.Empty<Renderer>();
        /// <summary>The hand mesh is hidden because the controller is at the eyes (<see cref="HideCloserThan"/>).</summary>
        public bool HiddenNearFace { get; private set; }

        void HideNearFace()
        {
            var head = PlayerLocator.Head;
            bool hide = false;
            if (head != null && PlayerLocator.IsVR)
            {
                float d = Vector3.Distance(tracked != null ? tracked.position : transform.position, head.position);
                hide = HiddenNearFace ? d < ShowFartherThan : d < HideCloserThan;
            }
            if (hide == HiddenNearFace) return;
            HiddenNearFace = hide;
            foreach (var r in _skin) if (r != null) r.forceRenderingOff = hide;
            // Its rays too: from a hidden hand at the eyes they would start as a wide wedge across the view.
            if (tracked != null)
                foreach (var l in tracked.GetComponentsInChildren<LineRenderer>(true)) l.forceRenderingOff = hide;
        }

        static Material s_RayMat;

        /// <summary>
        /// The hand ray: a thin (4 mm) line, drawn only while it points at UI or something it can use; nothing when it
        /// hits nothing. XRI's line came with Default-Line, a legacy particle shader URP does not draw.
        /// </summary>
        void ConfigureRay()
        {
            if (tracked == null) return;
            if (s_RayMat == null)
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
                s_RayMat = new Material(sh) { name = "HandRay" };
            }
            foreach (var cvc in tracked.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.CurveVisualController>(true))
            {
                if (cvc.lineRenderer != null)
                {
                    cvc.lineRenderer.sharedMaterial = s_RayMat;
                    cvc.lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    cvc.lineRenderer.receiveShadows = false;
                    cvc.lineRenderer.startWidth = 0.004f;
                    cvc.lineRenderer.endWidth = 0.003f;
                    cvc.lineRenderer.sortingOrder = 200; // over world-space menus (canvas order 70), not hidden behind them
                }
                cvc.baseLineMaterial = s_RayMat;
                cvc.emptyHitMaterial = s_RayMat;
                cvc.customizeLinePropertiesForState = true;
                cvc.linePropertyAnimationSpeed = Mathf.Max(cvc.linePropertyAnimationSpeed, 20f);
                var on = new Color(0.85f, 0.97f, 1f);
                cvc.uiHitProperties = RayProps(cvc.uiHitProperties, on, 0.85f, 0.004f);
                cvc.hoverHitProperties = RayProps(cvc.hoverHitProperties, on, 0.85f, 0.004f);
                cvc.uiPressHitProperties = RayProps(cvc.uiPressHitProperties, new Color(0.45f, 0.85f, 1f), 1f, 0.005f);
                cvc.selectHitProperties = RayProps(cvc.selectHitProperties, new Color(0.45f, 0.85f, 1f), 1f, 0.004f);
                cvc.noValidHitProperties = RayProps(cvc.noValidHitProperties, on, 0f, 0.003f);
            }
        }

        static UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.LineProperties RayProps(UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.LineProperties p, Color c, float alpha, float width)
        {
            p ??= new UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.LineProperties();
            p.adjustWidth = true;
            p.startWidth = width;
            p.endWidth = width * 0.75f;
            p.endWidthScaleDistanceFactor = 0f;
            p.adjustGradient = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(alpha * 0.4f, 0f), new GradientAlphaKey(alpha, 0.15f), new GradientAlphaKey(alpha * 0.6f, 1f) });
            p.gradient = g;
            return p;
        }

        Renderer _pokeDot;
        /// <summary>Small glowing dot on the index fingertip (the poke point), shown while the hand is empty.</summary>
        public Renderer PokeIndicator => _pokeDot;

        void MakePokeIndicator()
        {
            if (poser == null || poser.IndexTip == null || _pokeDot != null) return;
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "PokeIndicator";
            Destroy(dot.GetComponent<Collider>());
            dot.layer = gameObject.layer;
            dot.transform.SetParent(poser.IndexTip, false);
            dot.transform.localPosition = Vector3.zero;
            float s = 0.007f / Mathf.Max(1e-4f, poser.IndexTip.lossyScale.x); // 7 mm in the world
            dot.transform.localScale = Vector3.one * s;
            _pokeDot = dot.GetComponent<Renderer>();
            _pokeDot.sharedMaterial = RuntimeMaterials.Glow(new Color(0.55f, 0.9f, 1f));
            _pokeDot.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _pokeDot.receiveShadows = false;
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
            _lastPos = tracked.position; _velocity = Vector3.zero; _trackedVelocity = Vector3.zero;
            _samples = 0;
            _blocked = false;
        }

        void Update() => Follow();

        // Speed over the last ~80 ms (not frame to frame: at a few hundred fps a 1 mm jitter would read as metres/s).
        const float VelocityWindow = 0.08f;
        readonly Vector3[] _pos = new Vector3[24];
        readonly Vector3[] _tpos = new Vector3[24];
        readonly Vector3[] _epos = new Vector3[24];
        Vector3 _trackedVelocity, _walkVelocity, _lastEyes;

        /// <summary>Where the body stands (the eyes, horizontally): it moves when the player walks, not when the arm does.</summary>
        static Vector3 Eyes()
        {
            var head = PlayerLocator.Head;
            return head != null ? new Vector3(head.position.x, 0f, head.position.z) : Vector3.zero;
        }

        /// <summary>
        /// The controller's speed relative to the player's rig (what the arm did): not the physical hand that may rub
        /// on contacts, and not locomotion / teleports, which are never a throw.
        /// </summary>
        public Vector3 TrackedVelocity => _trackedVelocity;
        readonly float[] _time = new float[24];
        int _head, _samples;

        /// <summary>
        /// The controller in the rig's space. The simulator walks by moving the headset and both controllers through that
        /// space: there the walk is taken out, so an item let go while running is dropped, not thrown.
        /// </summary>
        Vector3 TrackedLocal()
        {
            if (tracked == null) return transform.position;
            Vector3 p = PlayerModeController.SimulatorActive ? tracked.position - Eyes() : tracked.position;
            return tracked.parent == null ? p
                : PlayerModeController.SimulatorActive ? tracked.parent.InverseTransformVector(p) : tracked.parent.InverseTransformPoint(p);
        }

        void SampleVelocity()
        {
            float now = Time.time;
            int last = (_head + _pos.Length - 1) % _pos.Length;
            if (_samples == 0 || now - _time[last] >= 0.005f)
            {
                _pos[_head] = transform.position; _time[_head] = now;
                _tpos[_head] = TrackedLocal(); _epos[_head] = Eyes();
                _head = (_head + 1) % _pos.Length;
                if (_samples < _pos.Length) _samples++;
            }
            else { _pos[last] = transform.position; _tpos[last] = TrackedLocal(); _epos[last] = Eyes(); } // newest sample tracks the hand within the 5 ms slot
            int newest = (_head + _pos.Length - 1) % _pos.Length, oldest = newest;
            for (int k = 1; k < _samples; k++)
            {
                int i = (newest - k + _pos.Length) % _pos.Length;
                oldest = i;
                if (now - _time[i] >= VelocityWindow) break;
            }
            float span = now - _time[oldest];
            _velocity = span > 1e-4f ? (_pos[newest] - _pos[oldest]) / span : Vector3.zero;
            _walkVelocity = span > 1e-4f ? (_epos[newest] - _epos[oldest]) / span : Vector3.zero;
            Vector3 local = span > 1e-4f ? (_tpos[newest] - _tpos[oldest]) / span : Vector3.zero;
            _trackedVelocity = tracked != null && tracked.parent != null ? tracked.parent.TransformVector(local) : local;
        }

        void LateUpdate()
        {
            Follow();
            float dt = Time.deltaTime;
            SampleVelocity();
            _lastPos = transform.position;
            if (_punchCooldown > 0f) _punchCooldown -= dt;
            if (tracked != null) { _lastTracked = tracked.position; _lastEyes = Eyes(); }
            UpdateFingers(dt);
            HideNearFace();
            if (_pokeDot != null)
            {
                bool dotOn = PlayerLocator.IsVR && Held == null && !HiddenNearFace;
                if (_pokeDot.enabled != dotOn) _pokeDot.enabled = dotOn;
            }
        }

        // Walking (or running) with a hand held out is not a punch: only the arm's own speed counts.
        void OnTriggerEnter(Collider other) => TryPunch(other, (_velocity - _walkVelocity).magnitude);

        /// <summary>A fist (or slap) hitting a punchable control (call point glass) fast enough presses it.</summary>
        void TryPunch(Collider other, float speed)
        {
            if (other == null || _punchCooldown > 0f || speed < PunchSpeed || grabInteractor == null || Held != null) return;
            var ib = other.GetComponentInParent<InteractableBehaviour>();
            if (ib == null || !ib.AcceptsPunch) return;
            var who = XRInteractableBridge.For(grabInteractor);
            if (!ib.CanInteract(who)) return;
            _punchCooldown = 0.5f;
            ib.UseStarted(who);
            ib.UseEnded(who);
            Haptic(0.9f, 0.1f);
        }

        /// <summary>Closest the palm comes to the eyes: a hand raised to the face stops short of the camera (never cut open by it).</summary>
        public const float MinFromEyes = 0.13f;

        public void Follow()
        {
            FollowTracked();
            KeepOutOfFace();
        }

        void KeepOutOfFace()
        {
            var head = PlayerLocator.Head;
            if (head == null || !PlayerLocator.IsVR) return;
            Vector3 v = transform.position - head.position;
            float d = v.magnitude;
            if (d >= MinFromEyes) return;
            Vector3 dir = d > 1e-4f ? v / d : head.forward;
            transform.position = head.position + dir * MinFromEyes;
        }

        void FollowTracked()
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
            // The physical hand stops on the surface: the controller's own speed into it decides a punch.
            if (_blocked && _blocker != null && Time.deltaTime > 1e-5f)
                TryPunch(_blocker, Vector3.Dot((to - _lastTracked - (Eyes() - _lastEyes)) / Time.deltaTime, d / dist));
            transform.SetPositionAndRotation(from + d / dist * Mathf.Max(0f, best - 0.002f), rot);
        }

        /// <summary>How far the palm sphere travels from <paramref name="from"/> along <paramref name="dir"/> before a blocking hit.</summary>
        float FreeDistance(Vector3 from, Vector3 dir, float dist)
        {
            int n = Physics.SphereCastNonAlloc(from, palmRadius, dir, _hits, dist, blockMask, QueryTriggerInteraction.Ignore);
            float best = dist;
            _blocker = null;
            for (int i = 0; i < n; i++)
            {
                var c = _hits[i].collider;
                if (!Blocks(c)) continue;
                if (_hits[i].distance <= 0f) continue; // started inside: let it slide out rather than stick
                if (_hits[i].distance < best) { best = _hits[i].distance; _blocker = c; }
            }
            return best;
        }

        bool Blocks(Collider c)
        {
            if (c == null || c.isTrigger) return false;
            if (c.transform.IsChildOf(transform)) return false;
            if (c.GetComponent<VRPokeButton>() != null) return false;                // buttons are pressed, never block
            if (c.GetComponentInParent<PassThroughVolume>() != null) return false;     // coarse volumes (victim box): reach the body inside
            var used = c.GetComponentInParent<InteractableBehaviour>();
            if (used != null && used.IsUsing) return false;                          // a door handle in the hand swings with it
            var sel = c.GetComponentInParent<XRBaseInteractable>();
            if (sel != null && sel.isSelected && !(sel.firstInteractorSelecting is XRSocketInteractor)) return false; // held items never block a hand
            if (c.GetComponentInParent<XRGrabInteractable>() != null) return false;           // props / pins: reach into them to grab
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
