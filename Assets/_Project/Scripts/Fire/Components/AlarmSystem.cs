using System;
using Project.Core;
using UnityEngine;

namespace Project.Fire
{
    public enum AlarmSource { SmokeDetector, ManualCallPoint, Sprinkler, Scenario }

    /// <summary>
    /// Alarm chain: detector or manual call point -> alarm bells -> visual alarm beacons (strobe capped
    /// at the 3 Hz photosensitivity limit) -> exit signs to full brightness -> emergency lighting.
    /// </summary>
    public sealed class AlarmSystem : MonoBehaviour
    {
        static readonly int s_EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] AudioSource[] bells;
        [SerializeField] Light[] beaconLights;
        [SerializeField] Renderer[] beaconRenderers;
        [SerializeField] Color beaconColor = new Color(1f, 0.1f, 0.05f);
        [SerializeField] float beaconHz = 1f;
        [SerializeField] Renderer[] exitSigns;
        [SerializeField] Color exitSignColor = new Color(0.1f, 1.4f, 0.45f);
        [SerializeField] PowerSystem power;

        MaterialPropertyBlock _mpb;
        float _phase;

        public static AlarmSystem Instance { get; private set; }
        public bool IsRaised { get; private set; }
        public AlarmSource RaisedBy { get; private set; }
        public double RaisedAt { get; private set; }

        public event Action<AlarmSource> Raised;
        public event Action Silenced;

        void Awake()
        {
            Instance = this;
            _mpb = new MaterialPropertyBlock();
            SetBeacons(false);
            SetExitSigns(0.6f);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Trigger(AlarmSource source, string by)
        {
            if (IsRaised) return;
            IsRaised = true;
            RaisedBy = source;
            RaisedAt = Time.timeAsDouble;
            for (int i = 0; i < bells.Length; i++) if (bells[i] != null) bells[i].Play();
            SetExitSigns(1f);
            if (power != null) power.SetEmergencyLighting(true);
            DecisionLog.Shared.Add(source == AlarmSource.ManualCallPoint ? "ALARM_MANUAL" : "ALARM_AUTO", by,
                source == AlarmSource.ManualCallPoint ? DecisionSeverity.Good : DecisionSeverity.Info, "Alarm");
            Raised?.Invoke(source);
        }

        public void Silence()
        {
            if (!IsRaised) return;
            IsRaised = false;
            for (int i = 0; i < bells.Length; i++) if (bells[i] != null) bells[i].Stop();
            SetBeacons(false);
            Silenced?.Invoke();
        }

        void Update()
        {
            if (!IsRaised) return;
            float hz = ComfortSettings.ClampFlashHz(beaconHz, ComfortSettings.Current.maxFlashHz);
            _phase += Time.deltaTime * hz;
            if (_phase >= 1f) _phase -= 1f;
            SetBeacons(_phase < 0.35f);
        }

        void SetBeacons(bool on)
        {
            for (int i = 0; i < beaconLights.Length; i++) if (beaconLights[i] != null) beaconLights[i].enabled = on;
            for (int i = 0; i < beaconRenderers.Length; i++)
            {
                var r = beaconRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(s_EmissionColor, on ? beaconColor * 3f : beaconColor * 0.05f);
                r.SetPropertyBlock(_mpb);
            }
        }

        void SetExitSigns(float level)
        {
            if (exitSigns == null) return;
            for (int i = 0; i < exitSigns.Length; i++)
            {
                var r = exitSigns[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(s_EmissionColor, exitSignColor * level);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
