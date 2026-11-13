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
