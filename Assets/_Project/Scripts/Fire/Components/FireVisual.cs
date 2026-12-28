using System;
using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Pooled visual for one burning node: flipbook flames, bright core, embers, sparks, rising soot
    /// smoke, a flickering point light (noise curve, colour temperature follows intensity) and a crackle
    /// loop whose volume follows intensity. Flare-ups play a whoosh and spike the flames; smothering
    /// shrinks them. All parameter changes go through particle modules (no allocations).
    /// </summary>
    public sealed class FireVisual : MonoBehaviour
    {
        [SerializeField] ParticleSystem flames;
        [SerializeField] ParticleSystem core;
        [SerializeField] ParticleSystem embers;
        [SerializeField] ParticleSystem sparks;
        [SerializeField] ParticleSystem smoke;
        [SerializeField] Light fireLight;
        [SerializeField] AudioSource crackle;
        [SerializeField] AudioSource oneShot;
        [SerializeField] AudioClip whooshClip;
        [SerializeField] Material smokeMaterialHigh;
        [SerializeField] Material smokeMaterialLow;
        [SerializeField] float lightRange = 6f;
        [SerializeField] float lightIntensity = 5f;
        float _lightScale = 1f;

        float _flamesRate, _coreRate, _embersRate, _sparksRate, _smokeRate;
        float _flamesSize, _coreSize, _smokeSize;
        float _flamesSpeed, _smokeSpeed;
        bool _captured;

        float _target, _current, _flare, _height = 1f, _radius = 0.3f, _seed;
        bool _fading;
        Action<FireVisual> _onFaded;
        Color _smokeColor = new Color(0.2f, 0.19f, 0.18f, 1f);

        public float CurrentIntensity => _current;
        public int Node { get; set; } = -1;

        void Awake()
        {
            Capture();
            _seed = UnityEngine.Random.value * 100f;
            var smokeR = smoke != null ? smoke.GetComponent<ParticleSystemRenderer>() : null;
            var mat = FireQuality.HighTier ? smokeMaterialHigh : smokeMaterialLow;
            if (smokeR != null && mat != null) smokeR.sharedMaterial = mat;
            if (sparks != null && !FireQuality.Sparks) sparks.gameObject.SetActive(false);
        }

        void Capture()
        {
            if (_captured) return;
            _captured = true;
            if (flames != null) { _flamesRate = flames.emission.rateOverTimeMultiplier; _flamesSize = flames.main.startSizeMultiplier; _flamesSpeed = flames.main.startSpeedMultiplier; }
            if (core != null) { _coreRate = core.emission.rateOverTimeMultiplier; _coreSize = core.main.startSizeMultiplier; }
            if (embers != null) _embersRate = embers.emission.rateOverTimeMultiplier;
            if (sparks != null) _sparksRate = sparks.emission.rateOverTimeMultiplier;
            if (smoke != null) { _smokeRate = smoke.emission.rateOverTimeMultiplier; _smokeSize = smoke.main.startSizeMultiplier; _smokeSpeed = smoke.main.startSpeedMultiplier; }
        }

        /// <summary>Called when taken from the pool.</summary>
        public void Begin(FuelType fuel, float intensity)
        {
            Capture();
            _fading = false;
            _onFaded = null;
            _flare = 0f;
            _current = 0.05f;
            _target = intensity;
            if (fuel != null)
            {
                _height = fuel.flameHeight;
                _radius = fuel.flameRadius;
                _smokeColor = fuel.smokeColor;
                _lightScale = fuel.lightScale;
            }
            ApplyShape();
            SetPlaying(true);
            if (crackle != null)
            {
                crackle.time = UnityEngine.Random.value * Mathf.Max(0.01f, crackle.clip != null ? crackle.clip.length - 0.05f : 0f);
                crackle.Play();
            }
            Apply(_current, 0f);
        }

        public void SetTarget(float intensity) => _target = Mathf.Clamp01(intensity);

        public void Flare(float strength)
        {
            _flare = Mathf.Max(_flare, Mathf.Clamp01(strength));
            if (oneShot != null && whooshClip != null) oneShot.PlayOneShot(whooshClip, 0.6f + 0.4f * strength);
        }

        public void FadeOut(Action<FireVisual> onFaded)
        {
            _fading = true;
            _target = 0f;
            _onFaded = onFaded;
            SetPlaying(false);
        }

        /// <summary>Editor preview (builders / screenshots): set state without Update.</summary>
        public void ApplyImmediate(FuelType fuel, float intensity)
        {
            Capture();
            if (fuel != null) { _height = fuel.flameHeight; _radius = fuel.flameRadius; _smokeColor = fuel.smokeColor; _lightScale = fuel.lightScale; }
            _current = _target = intensity;
            ApplyShape();
            Apply(intensity, 0.5f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float rate = _target > _current ? 1.5f : (_fading ? 2.5f : 1.2f);
            _current = Mathf.MoveTowards(_current, _target, rate * dt);
            _flare = Mathf.MoveTowards(_flare, 0f, dt * 1.2f);
            Apply(Mathf.Clamp01(_current + _flare * 0.6f), Time.time);

            if (_fading && _current <= 0.001f && _onFaded != null)
            {
                bool alive = (flames != null && flames.IsAlive(true)) || (smoke != null && smoke.IsAlive(true));
                if (!alive)
                {
                    var cb = _onFaded;
                    _onFaded = null;
                    if (crackle != null) crackle.Stop();
                    cb(this);
                }
            }
        }

        void ApplyShape()
        {
            if (flames != null) { var sh = flames.shape; sh.radius = _radius; }
            if (core != null) { var sh = core.shape; sh.radius = _radius * 0.6f; }
            if (embers != null) { var sh = embers.shape; sh.radius = _radius; }
            if (smoke != null)
            {
                var sh = smoke.shape;
                sh.radius = _radius * 0.8f;
                sh.position = new Vector3(0f, _height * 0.7f, 0f);
                var main = smoke.main;
                main.startColor = new ParticleSystem.MinMaxGradient(_smokeColor, _smokeColor * 0.75f);
            }
        }

        void Apply(float I, float time)
        {
            float scale = FireQuality.ParticleScale;
            float h = Mathf.Max(0.2f, _height);
            if (flames != null)
            {
                var em = flames.emission; em.rateOverTimeMultiplier = _flamesRate * scale * Mathf.Lerp(0.15f, 1f, I) * (0.6f + _radius);
                var main = flames.main;
                main.startSizeMultiplier = _flamesSize * Mathf.Lerp(0.35f, 1f, I) * Mathf.Lerp(0.6f, 1.3f, Mathf.Clamp01(h / 1.5f));
                main.startSpeedMultiplier = _flamesSpeed * Mathf.Lerp(0.4f, 1f, I) * Mathf.Sqrt(h);
            }
            if (core != null)
            {
                var em = core.emission; em.rateOverTimeMultiplier = _coreRate * scale * Mathf.Lerp(0.2f, 1f, I);
                var main = core.main; main.startSizeMultiplier = _coreSize * Mathf.Lerp(0.4f, 1f, I);
            }
            if (embers != null) { var em = embers.emission; em.rateOverTimeMultiplier = _embersRate * scale * I; }
            if (sparks != null && sparks.gameObject.activeSelf) { var em = sparks.emission; em.rateOverTimeMultiplier = _sparksRate * scale * I * I + _flare * 40f; }
            if (smoke != null)
            {
                var em = smoke.emission; em.rateOverTimeMultiplier = _smokeRate * scale * Mathf.Lerp(0.2f, 1f, I);
                var main = smoke.main;
                main.startSizeMultiplier = _smokeSize * Mathf.Lerp(0.5f, 1.2f, I);
                main.startSpeedMultiplier = _smokeSpeed * Mathf.Lerp(0.6f, 1.2f, I);
            }
            if (fireLight != null)
            {
                // Flame flicker: smooth noise ~5-8 Hz of small amplitude (not a strobe: luminance stays continuous).
                float n = Mathf.PerlinNoise(_seed, time * 6.5f) * 0.65f + Mathf.PerlinNoise(_seed + 7.3f, time * 13f) * 0.35f;
                float flicker = 0.78f + 0.3f * n;
                fireLight.intensity = lightIntensity * _lightScale * I * flicker;
                fireLight.range = lightRange * Mathf.Lerp(0.5f, 1f, I);
                fireLight.color = Mathf.CorrelatedColorTemperatureToRGB(Mathf.Lerp(1700f, 2400f, I));
                fireLight.enabled = I > 0.01f;
                fireLight.transform.localPosition = new Vector3(0f, h * 0.45f, 0f);
            }
            if (crackle != null)
            {
                crackle.volume = Mathf.Lerp(0.15f, 1f, I);
                crackle.pitch = Mathf.Lerp(0.85f, 1.1f, I);
            }
        }

        void SetPlaying(bool on)
        {
            Toggle(flames, on); Toggle(core, on); Toggle(embers, on); Toggle(sparks, on); Toggle(smoke, on);
        }

        static void Toggle(ParticleSystem ps, bool on)
        {
            if (ps == null || !ps.gameObject.activeInHierarchy) return;
            if (on) { if (!ps.isPlaying) ps.Play(false); }
            else ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        public void SetShadows(bool on)
        {
            if (fireLight != null) fireLight.shadows = on ? LightShadows.Soft : LightShadows.None;
        }
    }
}
