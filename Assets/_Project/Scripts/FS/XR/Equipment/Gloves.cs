using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>Disposable gloves: use while holding = put on (logged; first aid hygiene rule).</summary>
    public sealed class Gloves : InteractableBehaviour
    {
        public static bool Worn { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Worn = false;

        /// <summary>VR: holding the gloves against the other hand's palm puts them on (the trigger does too).</summary>
        public const float PutOnDistance = 0.12f;

        void Update()
        {
            if (Worn || !IsHeld || Holder == null || Holder.Kind != InteractorKind.XRController) return;
            var other = VRHand.Get(Holder.Hand == Handedness.Left ? Handedness.Right : Handedness.Left);
            if (other == null || other.Held != null) return;
            if ((transform.position - other.PalmPosition).sqrMagnitude <= PutOnDistance * PutOnDistance) UseStarted(Holder);
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            if (Worn) return;
            Worn = true;
            interactor.SendHaptic(0.2f, 0.2f);
            DecisionLog.Shared.Add(EquipCodes.GlovesOn, DisplayName, DecisionSeverity.Good, InteractionNames.Of(interactor.Kind));
            EquipmentEvents.Raise(EquipCodes.GlovesOn, DisplayName, transform.position);
            gameObject.SetActive(false);
        }
    }
}
