using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Rotates the visible avatar. Moving: face the movement direction (strafe keeps camera yaw
    /// when aiming). Idle: turn-in-place once the camera is more than 75 deg away, then align.
    /// First person: always camera yaw (body hidden, shadow only).
    /// </summary>
    public sealed class AvatarFacing : MonoBehaviour
    {
        [SerializeField] DesktopPlayerController controller;
        [SerializeField] CameraModeSwitcher cameraMode;
        [SerializeField] DesktopInteractor interactor;
        [SerializeField] float turnSpeed = 540f;
        [SerializeField] float turnInPlaceThreshold = 75f;
        [SerializeField] float turnInPlaceSpeed = 260f;

        float _bodyYaw;
        bool _turningInPlace;

        public bool IsTurningInPlace => _turningInPlace;
        /// <summary>-1..1 signed turn rate for the animator (turn-in-place clips).</summary>
        public float TurnSignal { get; private set; }
        public bool IsAiming => interactor != null && interactor.Held != null;
        /// <summary>Third person, moving mostly backwards: body keeps the camera heading, legs play in reverse.</summary>
        public bool Backpedal { get; private set; }

        void Start() => _bodyYaw = controller != null ? controller.Yaw : transform.eulerAngles.y;

        void LateUpdate()
        {
            if (controller == null) return;
            float dt = Time.deltaTime;
            float camYaw = controller.Yaw;
            float target = _bodyYaw;
            float speed = turnSpeed;
            bool fp = cameraMode == null || cameraMode.View == ViewMode.FirstPerson;
            Vector2 lm = controller.LocalMove;
            Backpedal = !fp && controller.PlanarSpeed > 0.15f && lm.y < -0.3f && Mathf.Abs(lm.x) < -lm.y;

            if (fp || IsAiming || Backpedal)
            {
                target = camYaw;
                _turningInPlace = false;
            }
            else if (controller.PlanarSpeed > 0.15f)
            {
                Vector3 d = controller.MoveDirection;
                target = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                _turningInPlace = false;
            }
            else
            {
                float delta = Mathf.DeltaAngle(_bodyYaw, camYaw);
                if (!_turningInPlace && Mathf.Abs(delta) > turnInPlaceThreshold) _turningInPlace = true;
                if (_turningInPlace)
                {
                    target = camYaw;
                    speed = turnInPlaceSpeed;
                    if (Mathf.Abs(delta) < 4f) _turningInPlace = false;
                }
            }

            float before = _bodyYaw;
            _bodyYaw = Mathf.MoveTowardsAngle(_bodyYaw, target, speed * dt);
            TurnSignal = dt > 0f ? Mathf.Clamp(Mathf.DeltaAngle(before, _bodyYaw) / (turnInPlaceSpeed * dt), -1f, 1f) : 0f;
            transform.rotation = Quaternion.Euler(0f, _bodyYaw, 0f);
        }
    }
}
