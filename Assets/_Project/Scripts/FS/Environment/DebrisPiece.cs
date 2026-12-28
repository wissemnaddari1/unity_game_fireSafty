using Project.Core;
using Project.Fire;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.FS.Environment
{
    /// <summary>
    /// One burning piece of a <see cref="DebrisSpot"/> (beam, ceiling tile, box, jacket). Parked out of sight until its
    /// spot lets go; then it drops from the ceiling onto its authored rest pose (scripted fall: always the same pile, it
    /// never ends up in a wall or through the floor) and can be taken by hand and carried away. Its small flames are real
    /// simulation nodes that follow it, so any class A extinguisher works on them; they die down on their own.
    /// </summary>
    [DefaultExecutionOrder(-200)] // parked before FireSystem reads the fuel positions
    public sealed class DebrisPiece : InteractableBehaviour
    {
        public enum Phase { Dormant, Falling, Resting, Loose }

        /// <summary>Where the pieces wait (far below the building: no neighbour can heat them up there).</summary>
        public const float ParkDepth = 30f;

        [SerializeField] string nameFR = "Débris", nameEN = "Debris", nameAR = "حطام";
        [SerializeField] FuelObject fuel;
        [Tooltip("Pose in the pile, in the frame of the spot.")]
        [SerializeField] Vector3 restPosition;
        [SerializeField] Vector3 restEuler;
        [SerializeField] float dropHeight = 2.3f;
        [SerializeField] Vector3 dropTilt = new Vector3(0f, 0f, 25f);
        [SerializeField] float dropDelay;
        [Tooltip("Flame intensity when it falls (0 = not burning).")]
        [SerializeField, Range(0f, 1f)] float burn = 0.4f;
        [SerializeField] AudioSource audioSource;
        [SerializeField] AudioClip[] impactClips;

        Renderer[] _renderers;
        Collider[] _colliders;
        XRGrabInteractable _grab;
        Vector3 _restPos;
        Quaternion _restRot, _startRot;
        float _t, _fallTime, _nextSync, _nextHaptic, _nextHit;
        float _wobble, _settle;
        DebrisSpot _spot;

        public Phase State { get; private set; } = Phase.Dormant;
        public FuelObject Fuel => fuel;
        public bool IsBurning
        {
            get
            {
                var fs = FireSystem.Instance;
                return fs != null && fs.Sim != null && fuel != null && fuel.FirstNode >= 0 && fs.Sim.State(fuel.FirstNode) == NodeState.Burning;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            _grab = GetComponent<XRGrabInteractable>();
            _renderers = GetComponentsInChildren<Renderer>(true);
            _colliders = GetComponentsInChildren<Collider>(true);
            _spot = GetComponentInParent<DebrisSpot>(true);
            var spot = transform.parent;
            _restPos = spot != null ? spot.TransformPoint(restPosition) : restPosition;
            _restRot = (spot != null ? spot.rotation : Quaternion.identity) * Quaternion.Euler(restEuler);
            Label(Loc.Current);
            Park();
        }

        void OnEnable() => Loc.Changed += Label;

        protected override void OnDisable()
        {
            Loc.Changed -= Label;
            base.OnDisable();
        }

        void Label(Lang l) => SetLabel(l == Lang.EN ? nameEN : l == Lang.AR ? ArabicShaper.Shape(nameAR) : nameFR,
            l == Lang.EN ? "Take it and drop it out of the way. Flames: a short extinguisher burst first."
            : l == Lang.AR ? ArabicShaper.Shape("خذه وارمه بعيدا عن الممر.")
            : "Le prendre et le poser hors du passage. S'il brûle : un jet court d'extincteur d'abord.");

        void Park()
        {
            State = Phase.Dormant;
            transform.SetPositionAndRotation(_restPos + Vector3.down * ParkDepth, _restRot);
            Show(false);
            Solid(false);
            if (Body != null) { Body.isKinematic = true; Body.useGravity = false; }
        }

        void Show(bool on) { foreach (var r in _renderers) if (r != null) r.enabled = on; }

        void Solid(bool on)
        {
            foreach (var c in _colliders) if (c != null) c.enabled = on;
            if (_grab != null) _grab.enabled = on;
        }

        // ------------------------------------------------------------------ fall

        /// <summary>Lets go of the ceiling (called by the spot). Returns the seconds until it has landed.</summary>
        public float Fall()
        {
            if (State != Phase.Dormant) return 0f;
            State = Phase.Falling;
            _t = -dropDelay;
            _fallTime = Mathf.Sqrt(2f * dropHeight / 9.81f);
            _startRot = _restRot * Quaternion.Euler(dropTilt);
            return dropDelay + _fallTime;
        }

        void Update()
        {
            switch (State)
            {
                case Phase.Falling:
                    bool waiting = _t < 0f;
                    _t += Time.deltaTime;
                    if (_t < 0f) return;
                    if (waiting) { Show(true); Light(); }
                    float k = Mathf.Clamp01(_t / _fallTime);
                    float y = Mathf.Max(0f, dropHeight - 0.5f * 9.81f * _t * _t);
                    transform.SetPositionAndRotation(_restPos + Vector3.up * y, Quaternion.Slerp(_startRot, _restRot, k * k));
                    if (k >= 1f) Land();
                    break;
                case Phase.Resting:
                    if (_settle > 0f)
                    {
                        _settle -= Time.deltaTime;
                        if (_settle <= 0f && Body != null) { Body.isKinematic = true; _restRot = transform.rotation; } // lies still again: solid for the player
                        break;
                    }
                    if (_wobble <= 0f) break;
                    _wobble = Mathf.Max(0f, _wobble - Time.deltaTime);
                    transform.rotation = _restRot * Quaternion.Euler(0f, 0f, Mathf.Sin(_wobble * 45f) * 4f * _wobble);
                    break;
                case Phase.Loose:
                    if (IsHeld && Time.time > _nextHaptic && IsBurning)
                    {
                        _nextHaptic = Time.time + 0.45f; // hot in the hand: get rid of it
                        Holder.SendHaptic(0.2f, 0.06f);
                    }
                    break;
            }
            if (State == Phase.Dormant || Time.time < _nextSync) return;
            _nextSync = Time.time + 0.1f;
            if (FireSystem.Instance != null) FireSystem.Instance.FollowFuel(fuel);
        }

        void LateUpdate()
        {
            // Flames rise whatever way the piece is held.
            if (State != Phase.Dormant && fuel != null && fuel.firePoints != null)
                foreach (var p in fuel.firePoints) if (p != null) p.rotation = Quaternion.identity;
        }

        void Light()
        {
            var fs = FireSystem.Instance;
            if (fs == null || fuel == null || burn <= 0f) return;
            transform.SetPositionAndRotation(_restPos + Vector3.up * dropHeight, _startRot);
            fs.FollowFuel(fuel);
            fs.IgniteFuel(fuel, burn);
        }

        void Land()
        {
            State = Phase.Resting;
            transform.SetPositionAndRotation(_restPos, _restRot);
            _wobble = 0.45f;
            Solid(true);
            Hit(1f);
        }

        /// <summary>The pile moved: falls onto what is left of it, then lies still (and in the way) again.</summary>
        public void Settle()
        {
            if (State != Phase.Resting || Body == null) return;
            _wobble = 0f;
            _settle = 1.5f;
            Body.isKinematic = false;
            Body.useGravity = true;
        }

        void Hit(float volume)
        {
            if (audioSource == null || impactClips == null || impactClips.Length == 0 || Time.time < _nextHit) return;
            _nextHit = Time.time + 0.15f;
            audioSource.pitch = Random.Range(0.85f, 1.05f);
            audioSource.PlayOneShot(impactClips[Random.Range(0, impactClips.Length)], volume);
        }

        void OnCollisionEnter(Collision c)
        {
            if ((State == Phase.Loose || _settle > 0f) && !IsHeld && c.relativeVelocity.magnitude > 0.8f) Hit(Mathf.Clamp01(c.relativeVelocity.magnitude / 5f));
        }

        // ------------------------------------------------------------------ hands

        public override bool CanInteract(IInteractor interactor) => base.CanInteract(interactor) && (State == Phase.Resting || State == Phase.Loose);

        protected override void OnGrabbed(IInteractor interactor)
        {
            bool first = State == Phase.Resting;
            State = Phase.Loose;
            Hit(0.35f); // scrapes out of the pile
            if (first && _spot != null) _spot.Loosen(this);
        }
    }
}
