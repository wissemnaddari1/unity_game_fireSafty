using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Main electrical isolator (rotary switch on the distribution board) or a single circuit breaker.
    /// Cutting power first makes an electrical fire a class A fire and stops arcing re-ignition.
    /// </summary>
    public sealed class PowerIsolator : InteractableBehaviour
    {
        [SerializeField] int[] circuits = { 0 };
        [SerializeField] Transform handle;
        [SerializeField] float offAngle = -90f;
        [SerializeField] Renderer onLamp;
        [SerializeField] AudioSource audioSource;

        static readonly int s_Emission = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock _mpb;
        float _t;

        public bool IsOff { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            _mpb = new MaterialPropertyBlock();
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            IsOff = !IsOff;
            interactor.SendHaptic(0.7f, 0.1f);
            if (audioSource != null) audioSource.Play();
            var ps = PowerSystem.Instance;
            var fs = FireSystem.Instance;
            for (int i = 0; i < circuits.Length; i++)
            {
                if (ps != null) ps.SetCircuit(circuits[i], !IsOff, false);
                else if (fs != null) fs.SetCircuitLive(circuits[i], !IsOff);
            }
            string code = IsOff ? EquipCodes.PowerCut : "POWER_RESTORED";
            DecisionLog.Shared.Add(code, DisplayName, IsOff ? DecisionSeverity.Good : DecisionSeverity.Warning, InteractionNames.Of(interactor.Kind));
            EquipmentEvents.Raise(code, DisplayName, transform.position);
            if (onLamp != null)
            {
                onLamp.GetPropertyBlock(_mpb);
                _mpb.SetColor(s_Emission, IsOff ? Color.black : new Color(0.2f, 2f, 0.4f));
                onLamp.SetPropertyBlock(_mpb);
            }
        }

        void Update()
        {
            if (handle == null) return;
            _t = Mathf.MoveTowards(_t, IsOff ? 1f : 0f, Time.deltaTime * 6f);
            handle.localRotation = Quaternion.Euler(0f, 0f, offAngle * _t);
        }
    }
}
