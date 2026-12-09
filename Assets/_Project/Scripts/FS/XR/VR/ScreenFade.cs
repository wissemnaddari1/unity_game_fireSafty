using System.Collections;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Comfortable VR fade: a small sphere around the eyes (Project/ScreenFade, drawn on top, stereo-safe).
    /// Used instead of any camera motion: head pushed into a ceiling / desk top, blink cuts (warp, cutscene,
    /// level start) and death. Fades are slow enough never to flash (well under 3 Hz).
    /// </summary>
    public sealed class ScreenFade : MonoBehaviour
    {
        static readonly int s_Color = Shader.PropertyToID("_Color");

        [SerializeField] Renderer sphere;
        [SerializeField] float blockedFadeSpeed = 4f;

        MaterialPropertyBlock _mpb;
        float _blocked, _blockedTarget;
        float _scripted;
        Coroutine _running;

        public static ScreenFade Instance { get; private set; }
        public float Alpha => Mathf.Max(_blocked, _scripted);

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            Apply();
        }

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        public void SetBlocked(bool blocked) => _blockedTarget = blocked ? 1f : 0f;

        /// <summary>Scripted fade level (0 clear .. 1 black), e.g. death screen backdrop.</summary>
        public void SetLevel(float alpha) { _scripted = Mathf.Clamp01(alpha); Apply(); }

        /// <summary>Blink: fade out, run <paramref name="atBlack"/> (move the player, swap the scene), fade in.</summary>
        public void Blink(System.Action atBlack, float half = 0.2f)
        {
            if (!isActiveAndEnabled) { atBlack?.Invoke(); return; }
            if (_running != null) StopCoroutine(_running);
            _running = StartCoroutine(BlinkRoutine(atBlack, half));
        }

        IEnumerator BlinkRoutine(System.Action atBlack, float half)
        {
            for (float t = 0f; t < half; t += Time.unscaledDeltaTime) { SetLevel(t / half); yield return null; }
            SetLevel(1f);
            atBlack?.Invoke();
            yield return null;
            for (float t = 0f; t < half; t += Time.unscaledDeltaTime) { SetLevel(1f - t / half); yield return null; }
            SetLevel(0f);
            _running = null;
        }

        void Update()
        {
            if (Mathf.Approximately(_blocked, _blockedTarget)) return;
            _blocked = Mathf.MoveTowards(_blocked, _blockedTarget, Time.unscaledDeltaTime * blockedFadeSpeed);
            Apply();
        }

        void Apply()
        {
            if (sphere == null) return;
            float a = Alpha;
            sphere.enabled = a > 0.001f;
            sphere.GetPropertyBlock(_mpb);
            _mpb.SetColor(s_Color, new Color(0f, 0f, 0f, a));
            sphere.SetPropertyBlock(_mpb);
        }
    }
}
