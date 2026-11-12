using System;
using Project.Core;
using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Electrical circuits of the building. Cutting a circuit (breaker in the electrical room, B3)
    /// makes electrical fires on it safe for water/foam and stops arcing re-ignition. Power failure
    /// turns the normal lights off after a short flicker (kept under 3 Hz) and the battery emergency
    /// lights on.
    /// </summary>
    public sealed class PowerSystem : MonoBehaviour
    {
        [Serializable]
        public sealed class Circuit
        {
            public string name = "Circuit";
            public Light[] lights = Array.Empty<Light>();
            public Renderer[] lampRenderers = Array.Empty<Renderer>();
            [NonSerialized] public bool live = true;
        }

        static readonly int s_EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] Circuit[] circuits = Array.Empty<Circuit>();
        [SerializeField] Light[] emergencyLights = Array.Empty<Light>();
        [SerializeField] Color lampEmission = new Color(2.2f, 2.1f, 1.9f);

        MaterialPropertyBlock _mpb;
        float[] _lightBase = Array.Empty<float>();
        float _flickerTime = -1f;
        int _flickerCircuit = -1;

        public static PowerSystem Instance { get; private set; }
        public int CircuitCount => circuits.Length;
        public bool EmergencyLighting { get; private set; }
        public bool IsLive(int c) => c >= 0 && c < circuits.Length && circuits[c].live;
        public string CircuitName(int c) => c >= 0 && c < circuits.Length ? circuits[c].name : "?";

        public event Action<int, bool> CircuitChanged;

        void Awake()
        {
            Instance = this;
            _mpb = new MaterialPropertyBlock();
            int n = 0;
            for (int c = 0; c < circuits.Length; c++) n += circuits[c].lights.Length;
            _lightBase = new float[n];
            int k = 0;
            for (int c = 0; c < circuits.Length; c++)
                for (int i = 0; i < circuits[c].lights.Length; i++)
                    _lightBase[k++] = circuits[c].lights[i] != null ? circuits[c].lights[i].intensity : 1f;
            SetEmergencyLighting(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetCircuit(int c, bool live, bool logDecision = true)
        {
            if (c < 0 || c >= circuits.Length || circuits[c].live == live) return;
            circuits[c].live = live;
            ApplyCircuit(c, live ? 1f : 0f);
            var fs = FireSystem.Instance;
            if (fs != null) fs.SetCircuitLive(c, live);
            if (logDecision) DecisionLog.Shared.Add(live ? "POWER_RESTORED" : "POWER_CUT", circuits[c].name, live ? DecisionSeverity.Info : DecisionSeverity.Good, "Power");
            CircuitChanged?.Invoke(c, live);
        }

        /// <summary>Fire damage / scenario: lights flicker then die, emergency lights take over.</summary>
        public void PowerFailure(int circuit)
        {
            _flickerCircuit = circuit;
            _flickerTime = 1.6f;
        }

        public void SetEmergencyLighting(bool on)
        {
            EmergencyLighting = on;
            for (int i = 0; i < emergencyLights.Length; i++) if (emergencyLights[i] != null) emergencyLights[i].enabled = on;
        }

        void Update()
        {
            if (_flickerTime < 0f) return;
            _flickerTime -= Time.deltaTime;
            if (_flickerTime <= 0f)
            {
                _flickerTime = -1f;
                SetCircuit(_flickerCircuit, false, false);
                DecisionLog.Shared.Add("POWER_FAILURE", CircuitName(_flickerCircuit), DecisionSeverity.Info, "Power");
                SetEmergencyLighting(true);
                return;
            }
            // 2.5 Hz flicker: below the 3 Hz flashing limit.
            float level = Mathf.Repeat(_flickerTime * 2.5f, 1f) < 0.5f ? 1f : 0.25f;
            ApplyCircuit(_flickerCircuit, level);
        }

        void ApplyCircuit(int c, float level)
        {
            if (c < 0 || c >= circuits.Length) return;
            int k = 0;
            for (int j = 0; j < c; j++) k += circuits[j].lights.Length;
            var cir = circuits[c];
            for (int i = 0; i < cir.lights.Length; i++)
            {
                var l = cir.lights[i];
                if (l != null)
                {
                    l.enabled = level > 0f;
                    l.intensity = _lightBase[k + i] * level;
                }
            }
            for (int i = 0; i < cir.lampRenderers.Length; i++)
            {
                var r = cir.lampRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(s_EmissionColor, lampEmission * level);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
