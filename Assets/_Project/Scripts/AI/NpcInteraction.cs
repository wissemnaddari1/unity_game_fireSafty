using Project.Core;
using Project.FS.XR;
using UnityEngine;

namespace Project.AI
{
    /// <summary>
    /// Talking to a colleague (same shared interaction path as equipment): use (trigger / E) tells them
    /// to follow you out; secondary (Q / other hand) sends them to the nearest exit on their own.
    /// </summary>
    [RequireComponent(typeof(NpcAgent))]
    public sealed class NpcInteraction : InteractableBehaviour, ISecondaryAction
    {
        NpcAgent _npc;

        public string SecondaryLabel => "Go to the exit";

        protected override void Awake()
        {
            base.Awake();
            _npc = GetComponent<NpcAgent>();
        }

        public override bool CanInteract(IInteractor interactor) =>
            base.CanInteract(interactor) && _npc != null && _npc.State != NpcState.AtAssembly && _npc.State != NpcState.Incapacitated;

        protected override void OnUseStarted(IInteractor interactor)
        {
            interactor.SendHaptic(0.2f, 0.05f);
            _npc.Instruct(interactor, true);
        }

        public void Secondary(IInteractor interactor)
        {
            interactor?.SendHaptic(0.2f, 0.05f);
            _npc.Instruct(interactor, false);
        }
    }
}
