using UnityEngine;

namespace Project.Core
{
    public enum InteractorKind { XRController, DesktopHand }
    public enum Handedness { None, Left, Right }

    /// <summary>
    /// Anything that can grab/use equipment: an XR controller (FS-T1) or the desktop hand used in
    /// first and third person. Equipment logic only ever talks to this interface, so the same
    /// extinguisher/blanket/door code runs in VR, first person and third person.
    /// </summary>
    public interface IInteractor
    {
        InteractorKind Kind { get; }
        Handedness Hand { get; }
        /// <summary>Where a held object's grip point should sit.</summary>
        Transform AttachPoint { get; }
        /// <summary>Aiming origin (controller or camera) - used e.g. for extinguisher aim checks.</summary>
        Transform ViewOrigin { get; }
        void SendHaptic(float amplitude, float duration);
    }

    public interface IInteractable
    {
        string DisplayName { get; }
        string GuidedTooltip { get; }
        bool IsGrabbable { get; }
        bool IsHeld { get; }
        bool CanInteract(IInteractor interactor);
        void GrabStarted(IInteractor interactor);
        void GrabEnded(IInteractor interactor);
        void UseStarted(IInteractor interactor);
        void UseEnded(IInteractor interactor);
        /// <summary>Hand/ray hovering the object (highlight, tooltip, "feel the door").</summary>
        void SetHovered(IInteractor interactor, bool hovered);
    }

    /// <summary>Optional second action while holding (desktop Q / gamepad X): pull the pin, open a case...</summary>
    public interface ISecondaryAction
    {
        string SecondaryLabel { get; }
        void Secondary(IInteractor interactor);
    }

    public static class InteractionNames
    {
        static readonly string[] s_Kinds = { "XRController", "DesktopHand" };
        public static string Of(InteractorKind k) => s_Kinds[(int)k];
    }
}
