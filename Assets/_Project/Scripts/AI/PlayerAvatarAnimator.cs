using Project.Core;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace Project.AI
{
    /// <summary>
    /// Drives the player's humanoid avatar (third person body, first-person shadow) from the desktop
    /// controller: locomotion speed, stance (stand / crouch / crawl), upper-body pose for held equipment
    /// (extinguisher aim, blanket/kit carry), and an Animation Rigging Two-Bone IK that puts the left hand
    /// on the held item's off-hand grip (hose nozzle, blanket corner). Same data in VR via PlayerLocator.
    /// </summary>
    public sealed class PlayerAvatarAnimator : MonoBehaviour
    {
        [SerializeField] DesktopPlayerController controller;
        [SerializeField] DesktopInteractor interactor;
        [SerializeField] CharacterAnimator character;
        [SerializeField] TwoBoneIKConstraint leftHandIK;
        [SerializeField] Transform leftHandTarget;

        AvatarFacing _facing;
        float _ikWeight;
        Transform _offHand;
        InteractableBehaviour _lastHeld;

        void Update()
        {
            if (character == null || controller == null) return;
            if (_facing == null) _facing = GetComponent<AvatarFacing>();
            character.SetSpeed(controller.PlanarSpeed);
            character.SetMoveDirection(_facing != null && _facing.Backpedal ? -1f : 1f);
            character.SetStance((int)controller.Stance);

            var held = interactor != null ? interactor.HeldBehaviour : null;
            if (held != _lastHeld)
            {
                _lastHeld = held;
                _offHand = null;
                if (held != null)
                {
                    var hint = held.GripPoint != null ? held.GripPoint.GetComponent<HandPoseHint>() : null;
                    if (hint != null) _offHand = hint.offHandTarget;
                }
            }
            character.SetUpper(held == null ? UpperAction.None : held is Extinguisher ? UpperAction.AimExtinguisher : UpperAction.Carry);

            // Two-bone IK: left hand onto the nozzle / second grip while something is held.
            float want = _offHand != null ? 1f : 0f;
            _ikWeight = Mathf.MoveTowards(_ikWeight, want, Time.deltaTime * 4f);
            if (leftHandIK != null) leftHandIK.weight = _ikWeight;
            if (leftHandTarget != null && _offHand != null) leftHandTarget.SetPositionAndRotation(_offHand.position, _offHand.rotation);
        }
    }
}
