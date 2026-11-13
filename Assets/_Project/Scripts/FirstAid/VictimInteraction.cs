using Project.Core;
using Project.FS.XR;
using UnityEngine;

namespace Project.FirstAid
{
    /// <summary>
    /// Touching / treating a victim with the shared interaction path: Secondary (Q / other hand) cycles the
    /// selected first-aid action, Use (trigger / E / click) performs it. Desktop also maps number keys via
    /// the First Aid HUD. Haptics on every gesture; CPR compressions come from the HUD (Space / VR push).
    /// </summary>
    public sealed class VictimInteraction : InteractableBehaviour, ISecondaryAction
    {
        static readonly FirstAidAction[] s_Cycle =
        {
            FirstAidAction.CheckResponse, FirstAidAction.CheckBreathing, FirstAidAction.AssessBurn, FirstAidAction.RecoveryPosition,
            FirstAidAction.CoolBurn, FirstAidAction.CoverBurn, FirstAidAction.KeepWarm, FirstAidAction.CPR, FirstAidAction.AttachAED,
            FirstAidAction.Reassure, FirstAidAction.ApplyIce, FirstAidAction.PopBlisters, FirstAidAction.RemoveStuckClothing, FirstAidAction.GiveDrink
        };

        Victim _victim;
        int _sel;

        public Victim Victim => _victim != null ? _victim : (_victim = GetComponent<Victim>());
        public FirstAidAction Selected => s_Cycle[_sel];
        public string SecondaryLabel => "Next action";
        public static FirstAidAction[] Actions => s_Cycle;

        public void Secondary(IInteractor interactor)
        {
            _sel = (_sel + 1) % s_Cycle.Length;
            interactor?.SendHaptic(0.1f, 0.03f);
        }

        public void Select(FirstAidAction a)
        {
            for (int i = 0; i < s_Cycle.Length; i++) if (s_Cycle[i] == a) _sel = i;
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            if (Victim == null) return;
            interactor.SendHaptic(0.25f, 0.08f);
            if (Selected == FirstAidAction.CPR && Victim.CprActive) { Victim.Compress(); return; }
            Victim.Perform(Selected);
        }
    }
}
