using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// First-person view model: head bob while walking, look sway, a small jolt on "haptic"
    /// events (desktop has no rumble), and raises the right arm while holding equipment.
    /// </summary>
    public sealed class FirstPersonArms : MonoBehaviour
    {
        [SerializeField] DesktopPlayerController controller;
        [SerializeField] DesktopInteractor interactor;
        [SerializeField] DesktopInput input;
        [SerializeField] Transform rightArm;
        [SerializeField] Transform leftArm;
        [SerializeField] HandPoser rightHand;
        [SerializeField] HandPoser leftHand;
        [SerializeField] float bobAmount = 0.012f;
        [SerializeField] float swayAmount = 0.0015f;

        Vector3 _restPos;
        Quaternion _rightRest, _leftRest;
        float _phase;
        Vector3 _sway;
        float _jolt;
        float _idle = 1f;

        void Awake()
        {
            _restPos = transform.localPosition;
            if (rightArm != null) _rightRest = rightArm.localRotation;
            if (leftArm != null) _leftRest = leftArm.localRotation;
        }

        void OnEnable() { if (interactor != null) interactor.HapticRequested += OnHaptic; }
        void OnDisable() { if (interactor != null) interactor.HapticRequested -= OnHaptic; }

        void OnHaptic(float amplitude, float duration) => _jolt = Mathf.Max(_jolt, amplitude);

        void LateUpdate()
        {
            if (controller == null) return;
            float dt = Time.deltaTime;
            float speed = controller.PlanarSpeed;
            _phase += speed * dt * 4.2f;
            Vector3 bob = new Vector3(Mathf.Cos(_phase) * bobAmount, Mathf.Abs(Mathf.Sin(_phase)) * bobAmount, 0f) * Mathf.Clamp01(speed / 1.6f);

            Vector2 look = input != null ? input.LookMouse : Vector2.zero;
            Vector3 targetSway = new Vector3(-look.x, -look.y, 0f) * swayAmount;
            targetSway = Vector3.ClampMagnitude(targetSway, 0.03f);
            _sway = Vector3.Lerp(_sway, targetSway, 1f - Mathf.Exp(-10f * dt));

            _jolt = Mathf.MoveTowards(_jolt, 0f, dt * 4f);
            // Empty hands hang lower (only the fingertips at the bottom of the view); they come up to hold or reach.
            bool raised = interactor != null && (interactor.Held != null || InteractableBehaviour.Focused != null);
            _idle = Mathf.Lerp(_idle, raised ? 0f : 1f, 1f - Mathf.Exp(-8f * dt));
            transform.localPosition = _restPos + bob + _sway + new Vector3(0f, -0.085f * _idle, -0.03f * _idle - _jolt * 0.03f);

            bool holding = interactor != null && interactor.Held != null;
            // Fingers: closed on what is held (handle grip on the extinguisher, pinch on the blanket tab / pin,
            // full grip on kits and cases), tighter while squeezing; open when reaching for something in range.
            var held = interactor != null ? interactor.HeldBehaviour : null;
            if (rightHand != null)
            {
                rightHand.SetPose(held == null ? (InteractableBehaviour.Focused != null ? HandPose.Open : HandPose.Relaxed)
                    : held is Extinguisher ? HandPose.GripHandle
                    : held is FireBlanket || held is ExtinguisherPin ? HandPose.Pinch : HandPose.Grip);
                rightHand.Squeeze = held != null && input != null && input.UseHeld ? 1f : 0f;
            }
            if (leftHand != null)
                leftHand.SetPose(held is Extinguisher ? HandPose.GripHandle : held is FireBlanket ? HandPose.Pinch : HandPose.Relaxed);
            if (rightArm != null)
            {
                Quaternion target = holding ? _rightRest * Quaternion.Euler(-12f, -6f, 0f) : _rightRest;
                rightArm.localRotation = Quaternion.Slerp(rightArm.localRotation, target, 1f - Mathf.Exp(-12f * dt));
            }
            if (leftArm != null)
            {
                Quaternion target = holding ? _leftRest * Quaternion.Euler(-8f, 10f, 0f) : _leftRest;
                leftArm.localRotation = Quaternion.Slerp(leftArm.localRotation, target, 1f - Mathf.Exp(-12f * dt));
            }
        }
    }
}
