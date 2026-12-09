using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Interactive door leaf (on the hinge child of a FireDoorLink). Hovering the leaf with the hand /
    /// looking at it within reach for 0.8 s performs the back-of-hand heat check: haptic pulse and a red
    /// glow proportional to the hot-side temperature. Use toggles open/closed. Fire doors have a closer
    /// and swing shut by themselves; magnetic hold-open releases when the alarm sounds.
    /// Opening a hot door without checking it is a critical error (backdraft risk handled by the simulation).
    /// </summary>
    public sealed class FireDoor : InteractableBehaviour
    {
        static readonly int s_Emission = Shader.PropertyToID("_EmissionColor");

        [SerializeField] FireDoorLink link;
        [SerializeField] Transform hinge;
        [SerializeField] float openAngle = 95f;
        [SerializeField] float openSpeed = 110f;
        [SerializeField] float closerSpeed = 35f;
        [SerializeField] float autoCloseDelay = 4f;
        [SerializeField] bool heldOpenByMagnet;
        [SerializeField] Renderer[] heatRenderers;
        [SerializeField] Transform handle;
        [SerializeField] AudioSource audioSource;
        [SerializeField] AudioClip openClip;
        [SerializeField] AudioClip closeClip;
        [SerializeField] float hotThreshold = 50f;

        MaterialPropertyBlock _mpb;
        float _targetYaw, _closedYaw, _openYaw;
        float _hoverStart = -1f;
        bool _checkedThisHover;
        float _lastCheckTime = -999f;
        float _openedAt;
        float _heatGlow;
        float _handleT;
        bool _open;
        float _npcCloseAt = -1f;
        // VR hand drive (grip the handle and swing the leaf).
        IInteractor _driver;
        float _driveStart, _driveYaw0, _hand0;
        bool _driveMoved;

        /// <summary>The VR hand swinging the leaf by its handle (null otherwise).</summary>
        public IInteractor DriverHand => _driver;
        public Transform Hinge => hinge;
        public Transform Handle => handle;
        public float OpenAngleSigned => openAngle;

        /// <summary>World direction the leaf (at its handle side) moves when it opens.</summary>
        public Vector3 SwingDirection
        {
            get
            {
                if (hinge == null) return transform.forward;
                Vector3 arm = transform.position - hinge.position; arm.y = 0f;
                return Vector3.Cross(hinge.up, arm).normalized * Mathf.Sign(openAngle);
            }
        }
        public float OpenAmount01 => hinge == null ? 0f : Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(_closedYaw, hinge.localEulerAngles.y)) / Mathf.Max(1f, Mathf.Abs(openAngle)));

        public FireDoorLink Link => link;
        public bool IsOpen => _open;
        public bool IsFireDoor => link != null && link.isFireDoor;
        public float LastCheckedTemperature { get; private set; } = -1f;
        public bool CheckedRecently => Time.time - _lastCheckTime < 20f;

        protected override void Awake()
        {
            base.Awake();
            _mpb = new MaterialPropertyBlock();
            if (link == null) link = GetComponentInParent<FireDoorLink>();
            if (hinge == null && link != null) hinge = link.hinge;
            if (hinge == null) hinge = transform.parent;
            _closedYaw = link != null ? link.closedYaw : hinge.localEulerAngles.y;
            _openYaw = _closedYaw + openAngle;
            float current = hinge.localEulerAngles.y;
            _open = Mathf.Abs(Mathf.DeltaAngle(current, _closedYaw)) > 10f;
            _targetYaw = _open ? current : _closedYaw;
        }

        void OnEnable()
        {
            if (AlarmSystem.Instance != null) AlarmSystem.Instance.Raised += OnAlarm;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (AlarmSystem.Instance != null) AlarmSystem.Instance.Raised -= OnAlarm;
        }

        void Start()
        {
            // AlarmSystem may awake after us.
            if (AlarmSystem.Instance != null) { AlarmSystem.Instance.Raised -= OnAlarm; AlarmSystem.Instance.Raised += OnAlarm; }
        }

        void OnAlarm(AlarmSource s)
        {
            if (IsFireDoor && heldOpenByMagnet) { heldOpenByMagnet = false; _openedAt = Time.time - autoCloseDelay; }
        }

        protected override void OnHoverChanged(IInteractor interactor, bool hovered)
        {
            if (hovered) { _hoverStart = Time.time; _checkedThisHover = false; }
            else _hoverStart = -1f;
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            // VR grip on the handle: the hand swings the leaf (a quick grip / B-Y press without moving = open / close).
            if (interactor != null && interactor.Kind == InteractorKind.XRController && interactor.AttachPoint != null && hinge != null)
            {
                _driver = interactor;
                _driveStart = Time.time;
                _driveMoved = false;
                _driveYaw0 = hinge.localEulerAngles.y;
                _hand0 = HandAngle(interactor.AttachPoint.position);
                return;
            }
            if (_open) Close(interactor, true);
            else Open(interactor, true);
        }

        protected override void OnUseEnded(IInteractor interactor)
        {
            if (_driver == null || !ReferenceEquals(interactor, _driver)) return;
            bool click = !_driveMoved && Time.time - _driveStart < 0.35f;
            _driver = null;
            if (click) { if (_open) Close(interactor, true); else Open(interactor, true); return; }
            _targetYaw = hinge.localEulerAngles.y; // stays where the hand left it; the fire-door closer takes over
            _openedAt = Time.time;
        }

        /// <summary>Yaw (degrees, hinge parent space) of a point around the hinge axis.</summary>
        float HandAngle(Vector3 p)
        {
            Vector3 v = p - hinge.position;
            if (hinge.parent != null) v = hinge.parent.InverseTransformDirection(v);
            return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        }

        void DriveByHand()
        {
            float delta = Mathf.DeltaAngle(_hand0, HandAngle(_driver.AttachPoint.position));
            if (Mathf.Abs(delta) > 2f) _driveMoved = true;
            float rel = Mathf.Clamp(Mathf.DeltaAngle(_closedYaw, _driveYaw0 + delta), Mathf.Min(0f, openAngle), Mathf.Max(0f, openAngle));
            float yaw = _closedYaw + rel;
            var e = hinge.localEulerAngles;
            hinge.localEulerAngles = new Vector3(e.x, yaw, e.z);
            if (!_open && Mathf.Abs(rel) > 25f) Open(_driver, true);
            else if (_open && Mathf.Abs(rel) < 5f) Close(_driver, true);
            _targetYaw = yaw;
            _openedAt = Time.time;
        }

        /// <summary>VR palm push on the leaf: opens it if pushed the way it swings.</summary>
        public void PushOpen(IInteractor interactor, Vector3 push)
        {
            if (_open || hinge == null || _driver != null) return;
            if (Vector3.Dot(SwingDirection, push) <= 0f) return; // pull side: grab the handle instead
            Open(interactor, true);
        }

        /// <summary>Heat check (desktop: hover 0.8 s; VR: back of the hand on the leaf 0.8 s).</summary>
        public void CheckHeat(IInteractor interactor) => Check(interactor);

        public void Open(IInteractor interactor, bool byPlayer)
        {
            if (_open) return;
            _open = true;
            _openedAt = Time.time;
            _targetYaw = _openYaw;
            if (audioSource != null && openClip != null) audioSource.PlayOneShot(openClip);
            if (!byPlayer) return;
            float temp = link != null ? link.SurfaceTemperature : 20f;
            string code = EquipCodes.DoorOpened;
            var sev = DecisionSeverity.Info;
            if (temp > hotThreshold)
            {
                code = CheckedRecently ? EquipCodes.DoorOpenedHot : EquipCodes.DoorOpenedUnchecked;
                sev = CheckedRecently ? DecisionSeverity.Error : DecisionSeverity.Critical;
            }
            interactor?.SendHaptic(0.3f, 0.08f);
            DecisionLog.Shared.Add(code, (link != null ? link.name : name) + " " + Mathf.RoundToInt(temp) + " °C", sev, interactor != null ? InteractionNames.Of(interactor.Kind) : "door");
            EquipmentEvents.Raise(code, DisplayName, transform.position);
        }

        public void Close(IInteractor interactor, bool byPlayer)
        {
            if (!_open) return;
            _open = false;
            _targetYaw = _closedYaw;
            if (!byPlayer) return;
            interactor?.SendHaptic(0.3f, 0.08f);
            DecisionLog.Shared.Add(EquipCodes.DoorClosed, DisplayName, DecisionSeverity.Info, interactor != null ? InteractionNames.Of(interactor.Kind) : "door");
            EquipmentEvents.Raise(EquipCodes.DoorClosed, DisplayName, transform.position);
        }

        /// <summary>NPCs passing through: open, then let the closer shut it.</summary>
        public void OpenFor(float seconds)
        {
            Open(null, false);
            _npcCloseAt = Time.time + seconds;
        }

        void Check(IInteractor interactor)
        {
            _checkedThisHover = true;
            _lastCheckTime = Time.time;
            float temp = link != null ? link.SurfaceTemperature : 20f;
            LastCheckedTemperature = temp;
            float heat = Mathf.Clamp01((temp - 35f) / 120f);
            _heatGlow = heat;
            interactor?.SendHaptic(Mathf.Lerp(0.08f, 1f, heat), Mathf.Lerp(0.05f, 0.4f, heat));
            DecisionLog.Shared.Add(EquipCodes.DoorChecked, (link != null ? link.name : name) + " " + Mathf.RoundToInt(temp) + " °C" + (temp > hotThreshold ? " HOT" : ""),
                DecisionSeverity.Good, interactor != null ? InteractionNames.Of(interactor.Kind) : "door");
            EquipmentEvents.Raise(EquipCodes.DoorChecked, DisplayName, transform.position);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            // Desktop look / hover check; VR checks with the back of the hand (VRDoorHands), never by pointing a ray.
            if (IsHovered && !_checkedThisHover && _hoverStart >= 0f && Time.time - _hoverStart > 0.8f &&
                (HoverInteractor == null || HoverInteractor.Kind != InteractorKind.XRController)) Check(HoverInteractor);
            if (_driver != null) { if (_driver.AttachPoint == null) _driver = null; else DriveByHand(); }

            // Fire-door closer / NPC passage.
            if (_driver == null && _open && ((IsFireDoor && !heldOpenByMagnet && Time.time - _openedAt > autoCloseDelay) || (_npcCloseAt > 0f && Time.time > _npcCloseAt)))
            {
                _npcCloseAt = -1f;
                _open = false;
                _targetYaw = _closedYaw;
            }

            float current = hinge.localEulerAngles.y;
            float speed = _open ? openSpeed : (IsFireDoor ? closerSpeed : openSpeed);
            float next = Mathf.MoveTowardsAngle(current, _targetYaw, speed * dt);
            if (!Mathf.Approximately(next, current))
            {
                var e = hinge.localEulerAngles;
                hinge.localEulerAngles = new Vector3(e.x, next, e.z);
                if (!_open && Mathf.Abs(Mathf.DeltaAngle(next, _closedYaw)) < 0.5f && audioSource != null && closeClip != null)
                    audioSource.PlayOneShot(closeClip);
            }

            if (handle != null)
            {
                _handleT = Mathf.MoveTowards(_handleT, IsUsing ? 1f : 0f, dt * 8f);
                handle.localRotation = Quaternion.Euler(0f, 0f, -35f * _handleT);
            }

            // Heat glow fades out after a check (visual cue paired with the haptic).
            if (_heatGlow > 0f && heatRenderers != null)
            {
                _heatGlow = Mathf.MoveTowards(_heatGlow, 0f, dt * 0.25f);
                Color c = new Color(2.4f, 0.35f, 0.05f) * _heatGlow;
                for (int i = 0; i < heatRenderers.Length; i++)
                {
                    var r = heatRenderers[i];
                    if (r == null) continue;
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(s_Emission, c);
                    r.SetPropertyBlock(_mpb);
                }
            }
        }
    }
}
