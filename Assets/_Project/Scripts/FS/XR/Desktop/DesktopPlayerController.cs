using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Desktop locomotion shared by first and third person: CharacterController movement,
    /// yaw/pitch look pivot, stand/crouch/crawl stances (needed to stay under the smoke layer),
    /// headroom check before standing up. The root never rotates; the look pivot carries yaw
    /// and pitch, the avatar turns separately (turn-in-place, see AvatarFacing).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class DesktopPlayerController : MonoBehaviour
    {
        [SerializeField] DesktopInput input;
        [SerializeField] Transform lookPivot;
        [SerializeField] float stickDegreesPerSecond = 160f;
        [SerializeField] float minPitch = -80f;
        [SerializeField] float maxPitch = 80f;
        [SerializeField] float gravity = -19.6f;
        [SerializeField] float acceleration = 12f;
        [SerializeField] float stanceBlendSpeed = 6f;
        [SerializeField] LayerMask headroomMask = ~0;

        CharacterController _cc;
        float _yaw, _pitch;
        float _verticalVelocity;
        Vector3 _planarVelocity;
        float _height;
        float _eyeHeight;

        public Stance Stance { get; private set; } = Stance.Stand;
        public float PlanarSpeed { get; private set; }
        /// <summary>0 idle, 0.5 walk, 1 run (relative to stand run speed).</summary>
        public float Speed01 { get; private set; }
        public Vector3 MoveDirection { get; private set; }
        public Vector2 LocalMove { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public float Yaw => _yaw;
        public float Pitch => _pitch;
        public float EyeHeight => _eyeHeight;
        public Transform LookPivot => lookPivot;
        public bool MovementLocked { get; set; }
        public bool LookLocked { get; set; }
        public float SpeedMultiplier { get; set; } = 1f;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (input == null) input = GetComponent<DesktopInput>();
            var p = StanceRules.Get(Stance);
            _height = p.Height;
            _eyeHeight = p.EyeHeight;
            _yaw = transform.eulerAngles.y;
            ApplyHeights();
        }

        public void SetYaw(float yaw)
        {
            _yaw = yaw;
            _pitch = 0f;
            ApplyLook();
        }

        /// <summary>Look direction (yaw, pitch down positive): scripted aiming, tests, demo.</summary>
        public void SetLook(float yaw, float pitch)
        {
            _yaw = yaw;
            _pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            ApplyLook();
        }

        /// <summary>Teleport safely (CharacterController must be disabled to move).</summary>
        public void Warp(Vector3 position, float yaw)
        {
            bool was = _cc.enabled;
            _cc.enabled = false;
            transform.position = position;
            _cc.enabled = was;
            _planarVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            SetYaw(yaw);
        }

        public void ForceStance(Stance s)
        {
            Stance = s;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            bool live = input != null && input.GameplayEnabled;
            if (live && !LookLocked) Look(dt);
            if (live) HandleStanceInput();
            UpdateHeights(dt);
            Move(dt, live && !MovementLocked);
            ApplyLook();
            PlayerLocator.Stance = Stance;
            PlayerLocator.EyeHeight = _eyeHeight;
        }

        void Look(float dt)
        {
            float sens = ComfortSettings.Current.desktopMouseSensitivity;
            Vector2 m = Cursor.lockState == CursorLockMode.Locked ? input.LookMouse : Vector2.zero;
            Vector2 s = input.LookStick;
            _yaw += m.x * sens + s.x * stickDegreesPerSecond * dt;
            _pitch -= m.y * sens + s.y * stickDegreesPerSecond * dt;
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
            if (_yaw > 360f) _yaw -= 360f; else if (_yaw < -360f) _yaw += 360f;
        }

        void HandleStanceInput()
        {
            Stance target = Stance;
            if (input.CrouchPressed) target = StanceRules.ToggleCrouch(Stance);
            if (input.CrawlPressed) target = StanceRules.ToggleCrawl(Stance);
            if (target == Stance) return;
            if (StanceRules.Get(target).Height > _height + 0.01f && !HasHeadroom(StanceRules.Get(target).Height))
                return; // ceiling or obstacle above: stay low
            Stance = target;
        }

        bool HasHeadroom(float targetHeight)
        {
            float r = _cc.radius * 0.95f;
            Vector3 bottom = transform.position + Vector3.up * (_height - r);
            Vector3 top = transform.position + Vector3.up * (targetHeight - r);
            if (top.y <= bottom.y) return true;
            return !Physics.CheckCapsule(bottom + Vector3.up * 0.05f, top, r, headroomMask, QueryTriggerInteraction.Ignore);
        }

        void UpdateHeights(float dt)
        {
            var p = StanceRules.Get(Stance);
            float k = 1f - Mathf.Exp(-stanceBlendSpeed * dt);
            _height = Mathf.Lerp(_height, p.Height, k);
            _eyeHeight = Mathf.Lerp(_eyeHeight, p.EyeHeight, k);
            ApplyHeights();
        }

        void ApplyHeights()
        {
            if (_cc == null) return;
            _cc.height = _height;
            _cc.center = new Vector3(0f, _height * 0.5f + _cc.skinWidth, 0f);
            if (lookPivot != null) lookPivot.localPosition = new Vector3(0f, _eyeHeight, 0f);
        }

        void Move(float dt, bool allowInput)
        {
            Vector2 raw = allowInput ? input.Move : Vector2.zero;
            if (raw.sqrMagnitude > 1f) raw.Normalize();
            LocalMove = raw;
            IsSprinting = allowInput && input.Sprint && StanceRules.CanSprint(Stance) && raw.y > 0.1f;
            float speed = StanceRules.Speed(Stance, IsSprinting) * SpeedMultiplier;

            Quaternion yawRot = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 wish = yawRot * new Vector3(raw.x, 0f, raw.y) * speed;
            float k = 1f - Mathf.Exp(-acceleration * dt);
            _planarVelocity = Vector3.Lerp(_planarVelocity, wish, k);

            if (_cc.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            _verticalVelocity += gravity * dt;

            Vector3 motion = (_planarVelocity + Vector3.up * _verticalVelocity) * dt;
            _cc.Move(motion);

            PlanarSpeed = new Vector3(_planarVelocity.x, 0f, _planarVelocity.z).magnitude;
            float runRef = StanceRules.Get(Stance.Stand).RunSpeed;
            Speed01 = Mathf.Clamp01(PlanarSpeed / runRef);
            MoveDirection = PlanarSpeed > 0.05f ? _planarVelocity / Mathf.Max(PlanarSpeed, 0.0001f) : Vector3.zero;
        }

        void ApplyLook()
        {
            if (lookPivot != null) lookPivot.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }
    }
}
