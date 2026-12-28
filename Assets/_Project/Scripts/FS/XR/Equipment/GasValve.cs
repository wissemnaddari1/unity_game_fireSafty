using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Quarter-turn gas isolation valve (kitchen). Isolating the gas first is mandatory for a gas fire.
    /// Open = lever along the pipe; closed = lever across it: it turns around the spindle, which comes out of the
    /// wall towards the player (the handle's local Z), clockwise to close.
    /// </summary>
    public sealed class GasValve : InteractableBehaviour
    {
        [SerializeField] int gasLine;
        [SerializeField] Transform handle;
        [SerializeField] AudioSource audioSource;
        float _t;

        public bool IsClosed { get; private set; }
        public Transform Handle => handle;

        protected override void OnUseStarted(IInteractor interactor)
        {
            IsClosed = !IsClosed;
            interactor.SendHaptic(0.5f, 0.15f);
            if (audioSource != null) audioSource.Play();
            var fs = FireSystem.Instance;
            if (fs != null) fs.SetGasFlowing(gasLine, !IsClosed);
            string code = IsClosed ? EquipCodes.GasIsolated : "GAS_REOPENED";
            DecisionLog.Shared.Add(code, DisplayName, IsClosed ? DecisionSeverity.Good : DecisionSeverity.Error, InteractionNames.Of(interactor.Kind));
            EquipmentEvents.Raise(code, DisplayName, transform.position);
        }

        void Update()
        {
            if (handle == null) return;
            _t = Mathf.MoveTowards(_t, IsClosed ? 1f : 0f, Time.deltaTime * 5f);
            handle.localRotation = Quaternion.Euler(0f, 0f, 90f * _t);
        }
    }
}
