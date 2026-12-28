using Project.Core;
using Project.Fire;
using Project.FS.XR;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// Health feedback (added by TrainingHUD): health bar (heat + smoke), red vignette, heartbeat and haptic pulses
    /// proportional to the heat being taken, and the "Trop près du feu ! Reculez" warning. A training: nobody dies and
    /// nothing slows the player down or lingers once they have stepped back. Nothing here moves the camera.
    /// </summary>
    public sealed class HealthHUD : MonoBehaviour
    {
        Canvas _canvas;
        Image _vignette, _fill;
        TextMeshProUGUI _label, _warn;
        RectTransform _warnBox;
        AudioSource _heart, _burn;
        float _vignetteAlpha, _nextHaptic;

        public float VignetteAlpha => _vignetteAlpha;

        void Start()
        {
            _canvas = UiKit.Canvas("HUD_Health", false, 30);
            _canvas.transform.SetParent(transform, false);
            if (UnityEngine.XR.XRSettings.isDeviceActive && Camera.main != null)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceCamera;
                _canvas.worldCamera = Camera.main;
                _canvas.planeDistance = 0.6f;
            }
            var root = _canvas.transform;
            _vignette = UiKit.Box(root, "DamageVignette", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.85f, 0.05f, 0.02f, 0f));
            _vignette.sprite = VignetteSprite();
            _vignette.raycastTarget = false;
            var safe = UiKit.SafeRoot(_canvas);
            // Health bar under the air bar (top right).
            var hb = UiKit.Box(safe, "HealthBar", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-336f, -166f), new Vector2(0f, -138f), UiKit.Panel).rectTransform;
            _fill = UiKit.Box(hb, "Fill", Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f), UiKit.Good);
            _fill.type = Image.Type.Filled; _fill.fillMethod = Image.FillMethod.Horizontal;
            _fill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.zero);
            _label = UiKit.Text(hb, "Label", 18f, TextAlignmentOptions.Center, Color.white, true);
            // Heat warning (centre, above the crosshair).
            _warnBox = UiKit.Box(safe, "HeatWarning", new Vector2(0.3f, 0.5f), new Vector2(0.7f, 0.5f), new Vector2(0f, 150f), new Vector2(0f, 214f), new Color(0.6f, 0.08f, 0.03f, 0.88f)).rectTransform;
            _warn = UiKit.Text(_warnBox, "Text", 28f, TextAlignmentOptions.Center, Color.white, true);
            _warn.enableAutoSizing = true; _warn.fontSizeMin = 16f; _warn.fontSizeMax = 28f;
            _warnBox.gameObject.SetActive(false);
            _heart = Source(HeartbeatClip());
            _burn = Source(SizzleClip());
        }

        AudioSource Source(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f;
            return s;
        }

        void Update()
        {
            var hp = PlayerHealth.Instance;
            if (hp == null || _fill == null) return;
            float dt = Time.unscaledDeltaTime;
            float h = hp.Health01;
            _fill.fillAmount = h;
            var runner = Project.FS.Scenario.ScenarioRunner.Instance;
            bool playing = runner == null || !runner.Ended; // not over the final report
            var bar = _fill.transform.parent.gameObject;
            if (bar.activeSelf != playing) bar.SetActive(playing);
            _fill.color = h > 0.6f ? UiKit.Good : h > 0.3f ? UiKit.Warn : UiKit.Bad;
            _label.text = UiKit.Pick("Santé", "Health", "الصحة") + " " + Mathf.RoundToInt(hp.Health) + "%";

            // Damage feedback: proportional to the heat being taken, gone as soon as the player steps back.
            float hit = Mathf.Clamp01(hp.HeatRate / 30f);
            float target = hit * 0.7f;
            _vignetteAlpha = Mathf.Lerp(_vignetteAlpha, target, 1f - Mathf.Exp(-8f * dt));
            var vc = _vignette.color; vc.a = _vignetteAlpha; _vignette.color = vc;

            bool hot = hp.HeatRate > 0f;
            if (_warnBox.gameObject.activeSelf != hot) _warnBox.gameObject.SetActive(hot);
            if (hot) _warn.text = UiKit.Pick("Trop près du feu ! Reculez", "Too close to the fire! Back away", "قريب جدا من النار! تراجع");

            Volume(_heart, hit * 0.7f, dt);
            Volume(_burn, hit * 0.6f, dt);
            if (hot && Time.unscaledTime >= _nextHaptic)
            {
                _nextHaptic = Time.unscaledTime + Mathf.Lerp(0.6f, 0.2f, hit);
                float amp = 0.25f + 0.6f * hit;
                DesktopInteractor.Active?.SendHaptic(amp, 0.1f);
                Pulse(UnityEngine.XR.XRNode.LeftHand, amp);
                Pulse(UnityEngine.XR.XRNode.RightHand, amp);
            }
        }

        static void Volume(AudioSource s, float v, float dt)
        {
            if (s == null) return;
            s.volume = Mathf.Lerp(s.volume, v, 1f - Mathf.Exp(-6f * dt));
            if (s.volume > 0.01f && !s.isPlaying) s.Play();
            else if (s.volume <= 0.01f && s.isPlaying) s.Stop();
        }

        static void Pulse(UnityEngine.XR.XRNode node, float amplitude)
        {
            var dev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
            if (dev.isValid) dev.SendHapticImpulse(0, Mathf.Clamp01(amplitude), 0.1f);
        }

        // ------------------------------------------------------------------ generated media

        static Sprite s_Vignette;

        /// <summary>Radial sprite: clear centre, opaque edges.</summary>
        static Sprite VignetteSprite()
        {
            if (s_Vignette != null) return s_Vignette;
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Mathf.Sqrt(dx * dx + dy * dy) - 0.45f) / 0.75f));
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply();
            s_Vignette = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f));
            return s_Vignette;
        }

        /// <summary>One second: two low thumps (lub-dub).</summary>
        static AudioClip HeartbeatClip()
        {
            const int Rate = 22050;
            var data = new float[Rate];
            for (int i = 0; i < Rate; i++)
            {
                float t = i / (float)Rate;
                float a = Thump(t, 0.05f) + 0.7f * Thump(t, 0.30f);
                data[i] = a * Mathf.Sin(2f * Mathf.PI * 55f * t);
            }
            var clip = AudioClip.Create("Heartbeat", Rate, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Thump(float t, float at)
        {
            float d = t - at;
            return d < 0f ? 0f : Mathf.Exp(-d * 28f) * Mathf.Clamp01(d * 200f);
        }

        /// <summary>One second of filtered noise: skin-close heat / sizzle.</summary>
        static AudioClip SizzleClip()
        {
            const int Rate = 22050;
            var data = new float[Rate];
            uint seed = 12345u;
            float lp = 0f;
            for (int i = 0; i < Rate; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float n = (seed >> 9) / 4194304f - 1f;
                lp += (n - lp) * 0.55f;
                data[i] = (n - lp) * 0.5f;
            }
            var clip = AudioClip.Create("Sizzle", Rate, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
