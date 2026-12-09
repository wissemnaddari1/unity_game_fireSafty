using System;
using Project.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Project.Fire
{
    /// <summary>
    /// Reads the smoke layer at the player's head (VR camera or desktop eye): accumulates smoke dose
    /// (health), sets fog for visibility, muffles all audio with a low-pass on the listener, and
    /// weights a "smoke" post volume (dark vignette / desaturation). Crouching or crawling below the
    /// layer stops the exposure - the key smoke lesson.
    /// </summary>
    public sealed class PlayerSmokeSensor : MonoBehaviour
    {
        [SerializeField] Volume smokeVolume;
        [SerializeField] Color fogColor = new Color(0.16f, 0.15f, 0.14f);
        [SerializeField] float cleanFogDensity = 0.004f;

        readonly SmokeExposure _exposure = new SmokeExposure();
        AudioLowPassFilter _lowPass;
        AudioListener _listener;
        float _listenerCheck;
        float _fog;
        float _inLayer;
        int _lastWarnLevel;

        public float Health01 => _exposure.Health01;
        public float Dose => _exposure.Dose;
        public float ExposureRate => _exposure.CurrentRate;
        public bool HeadInSmoke { get; private set; }
        public float EyeHeight { get; private set; }
        public float LayerBottom { get; private set; } = 99f;
        public float Density { get; private set; }

        /// <summary>Raised when the dose crosses 25/50/75/100 % (coughing, warnings, evaluation).</summary>
        public event Action<int> WarningLevelReached;

        public static PlayerSmokeSensor Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            if (GetComponent<PlayerHealth>() == null) gameObject.AddComponent<PlayerHealth>();
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = cleanFogDensity;
            _fog = cleanFogDensity;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ResetExposure()
        {
            _exposure.Reset();
            _lastWarnLevel = 0;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            var head = PlayerLocator.Head;
            var fs = FireSystem.Instance;
            float rate = 0f, visibility = 40f, density = 0f, temp = 20f;
            HeadInSmoke = false;

            if (head != null && fs != null && fs.Sim != null)
            {
                var room = fs.RoomContaining(head.position);
                if (room != null && room.Index >= 0)
                {
                    int r = room.Index;
                    EyeHeight = head.position.y - room.FloorY;
                    LayerBottom = fs.Sim.RoomLayerBottom(r);
                    density = fs.Sim.RoomDensity(r);
                    temp = fs.Sim.RoomUpperTemp(r);
                    HeadInSmoke = density > 0.02f && SmokeModel.EyeInLayer(EyeHeight, LayerBottom);
                    rate = SmokeModel.ExposureRate(EyeHeight, LayerBottom, density, temp);
                    visibility = SmokeModel.Visibility(HeadInSmoke, density);
                }
            }
            Density = density;
            _exposure.Step(dt, rate);

            int level = Mathf.Min(4, Mathf.FloorToInt(_exposure.Dose * 4f));
            if (level > _lastWarnLevel)
            {
                _lastWarnLevel = level;
                DecisionLog.Shared.Add("SMOKE_EXPOSURE", null, level >= 3 ? DecisionSeverity.Error : DecisionSeverity.Warning, "Player");
                WarningLevelReached?.Invoke(level);
            }

            // Fog: exponential density ~ 3 / visibility.
            float targetFog = Mathf.Max(cleanFogDensity, 3f / Mathf.Max(0.5f, visibility) * (HeadInSmoke ? 1f : 0.15f));
            _fog = Mathf.Lerp(_fog, targetFog, 1f - Mathf.Exp(-2.5f * dt));
            RenderSettings.fogDensity = _fog;

            _inLayer = Mathf.Lerp(_inLayer, HeadInSmoke ? density : 0f, 1f - Mathf.Exp(-3f * dt));
            if (smokeVolume != null) smokeVolume.weight = Mathf.Clamp01(_inLayer * 0.8f + _exposure.Dose * 0.4f);
            UpdateLowPass(dt);
        }

        void UpdateLowPass(float dt)
        {
            _listenerCheck -= dt;
            if (_listener == null || !_listener.isActiveAndEnabled)
            {
                if (_listenerCheck > 0f) return;
                _listenerCheck = 1f;
                _listener = FindAnyObjectByType<AudioListener>();
                if (_listener == null) return;
                _lowPass = _listener.GetComponent<AudioLowPassFilter>();
                if (_lowPass == null) _lowPass = _listener.gameObject.AddComponent<AudioLowPassFilter>();
            }
            if (_lowPass == null) return;
            float target = Mathf.Lerp(22000f, 1100f, Mathf.Clamp01(_inLayer * 1.2f));
            _lowPass.cutoffFrequency = Mathf.Lerp(_lowPass.cutoffFrequency, target, 1f - Mathf.Exp(-4f * dt));
        }
    }
}
