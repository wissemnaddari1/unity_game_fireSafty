using Project.Core;
using Project.Fire;
using Project.FS.Scenario;
using Project.FS.XR;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// Health feedback and death (added by TrainingHUD): health bar (heat + smoke), red vignette, heartbeat and
    /// haptic pulses proportional to the damage being taken, "Trop près du feu !" warning, slower movement at
    /// low health, and at 0 health a fade to black with the "Vous êtes mort" screen: cause, what went wrong,
    /// Retry (reloads the level: fire, steps, health and timers reset) and Menu. Nothing here moves the camera.
    /// In VR the canvas is head-locked (camera space) so the fade and the screen are visible in the headset.
    /// </summary>
    public sealed class HealthHUD : MonoBehaviour
    {
        Canvas _canvas;
        Image _vignette, _fill, _black;
        TextMeshProUGUI _label, _warn, _deathText;
        RectTransform _warnBox, _deathPanel;
        AudioSource _heart, _burn;
        DesktopPlayerController _desktop;
        float _vignetteAlpha, _pulse, _nextHaptic, _deathAt = -1f;
        bool _deathShown;
        DeathCause _cause;

        public bool DeathScreenVisible => _deathShown;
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
            // Death: black fade, then the panel.
            _black = UiKit.Box(root, "DeathFade", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0f));
            _black.raycastTarget = false;
            _deathPanel = UiKit.Rect(root, "DeathPanel", new Vector2(0.14f, 0.12f), new Vector2(0.86f, 0.88f), Vector2.zero, Vector2.zero);
            _deathText = UiKit.Text(UiKit.Rect(_deathPanel, "Body", new Vector2(0f, 0.2f), Vector2.one, Vector2.zero, Vector2.zero), "Text", 30f, TextAlignmentOptions.Center, Color.white);
            _deathText.enableAutoSizing = true; _deathText.fontSizeMin = 16f; _deathText.fontSizeMax = 30f;
            UiKit.Button(_deathPanel, "Retry", UiKit.Pick("Recommencer", "Retry", "إعادة"), new Vector2(0.12f, 0.02f), new Vector2(0.45f, 0.14f), Retry, UiKit.Good);
            UiKit.Button(_deathPanel, "Menu", UiKit.Pick("Menu", "Menu", "القائمة"), new Vector2(0.55f, 0.02f), new Vector2(0.88f, 0.14f), () =>
            {
                Time.timeScale = 1f;
                if (Application.CanStreamedLevelBeLoaded("MainMenu")) SceneManager.LoadScene("MainMenu");
            }, UiKit.PanelLight);
            _deathPanel.gameObject.SetActive(false);

            _heart = Source(HeartbeatClip());
            _burn = Source(SizzleClip());
            _desktop = FindAnyObjectByType<DesktopPlayerController>();
        }

        AudioSource Source(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f;
            return s;
        }

        /// <summary>Restart the level from step 1: the scene is reloaded, so fire, steps, health and timers are new.</summary>
        public void Retry()
        {
            var r = ScenarioRunner.Instance;
            if (r != null && r.Current != null) GameSession.PendingScenario = r.Current.id;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        void Update()
        {
            var hp = PlayerHealth.Instance;
            if (hp == null || _fill == null) return;
            float dt = Time.unscaledDeltaTime;
            float h = hp.Health01;
            _fill.fillAmount = h;
            _fill.color = h > 0.6f ? UiKit.Good : h > 0.3f ? UiKit.Warn : UiKit.Bad;
            _label.text = UiKit.Pick("Santé", "Health", "الصحة") + " " + Mathf.RoundToInt(hp.Health) + "%";

            // Damage feedback: proportional to the heat being taken, plus a slow pulse at low health.
            float hit = Mathf.Clamp01(hp.HeatRate / 30f);
            float low = hp.IsDead ? 0f : Mathf.Clamp01((0.35f - h) / 0.35f);
            _pulse += dt * Mathf.Lerp(1.1f, 2.4f, Mathf.Max(hit, low)) * Mathf.PI * 2f;
            float target = Mathf.Clamp01(hit * 0.85f + low * (0.35f + 0.15f * Mathf.Sin(_pulse)));
            _vignetteAlpha = Mathf.Lerp(_vignetteAlpha, target, 1f - Mathf.Exp(-8f * dt));
            var vc = _vignette.color; vc.a = _vignetteAlpha; _vignette.color = vc;

            bool hot = hp.HeatRate > 0f && !hp.IsDead;
            if (_warnBox.gameObject.activeSelf != hot) _warnBox.gameObject.SetActive(hot);
            if (hot) _warn.text = UiKit.Pick("Trop près du feu ! Reculez", "Too close to the fire! Back away", "قريب جدا من النار! تراجع");

            Volume(_heart, hp.IsDead ? 0f : Mathf.Max(hit, low) * 0.8f, dt);
            Volume(_burn, hp.IsDead ? 0f : hit * 0.6f, dt);
            if (hot && Time.unscaledTime >= _nextHaptic)
            {
                _nextHaptic = Time.unscaledTime + Mathf.Lerp(0.6f, 0.2f, hit);
                float amp = 0.25f + 0.6f * hit;
                DesktopInteractor.Active?.SendHaptic(amp, 0.1f);
                Pulse(UnityEngine.XR.XRNode.LeftHand, amp);
                Pulse(UnityEngine.XR.XRNode.RightHand, amp);
            }
            // Low health: slower on your feet.
            if (_desktop != null) _desktop.SpeedMultiplier = hp.IsDead ? 0f : h < 0.3f ? 0.65f : 1f;

            if (hp.IsDead && _deathAt < 0f) { _deathAt = Time.unscaledTime; _cause = hp.Cause; }
            if (_deathAt >= 0f)
            {
                // Fade to black over 1.5 s (no camera motion), then the screen.
                float k = Mathf.Clamp01((Time.unscaledTime - _deathAt) / 1.5f);
                _black.color = new Color(0f, 0f, 0f, k);
                if (k >= 1f && !_deathShown) ShowDeath();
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

        void ShowDeath()
        {
            _deathShown = true;
            _black.raycastTarget = true;
            _deathPanel.gameObject.SetActive(true);
            bool flames = _cause == DeathCause.Flames;
            string title = UiKit.Pick("VOUS ÊTES MORT", "YOU DIED", "لقد مت");
            string cause = flames
                ? UiKit.Pick("Cause : brûlures (flammes / chaleur)", "Cause: burns (flames / heat)", "السبب: حروق (لهب / حرارة)")
                : UiKit.Pick("Cause : intoxication par les fumées", "Cause: smoke inhalation", "السبب: استنشاق الدخان");
            string lesson = flames
                ? UiKit.Pick("Attaquez le feu depuis le côté de la sortie, restez à 2-3 m, ne tournez jamais le dos à la sortie.\nSi le feu grandit ou si l'extincteur est vide : sortez et fermez la porte.",
                             "Approach from the exit side, keep 2-3 m away, never turn your back on the exit.\nIf the fire grows or the extinguisher is empty: get out and close the door.",
                             "اقترب من جهة المخرج، ابق على بعد مترين إلى ثلاثة، لا تدر ظهرك للمخرج.\nإذا كبر الحريق: اخرج وأغلق الباب.")
                : UiKit.Pick("La fumée tue avant les flammes : baissez-vous sous la couche de fumée, fermez les portes derrière vous et sortez sans attendre.",
                             "Smoke kills before the flames: stay low under the smoke layer, close doors behind you and get out without delay.",
                             "الدخان يقتل قبل اللهب: ابق منخفضا تحت الدخان، أغلق الأبواب خلفك واخرج فورا.");
            var rep = EvaluationController.Instance != null ? EvaluationController.Instance.LastReport : null;
            string score = rep != null ? "\n\n<size=70%>" + UiKit.Pick("Résultat : échec", "Result: failed", "النتيجة: فشل") + "  –  " + rep.grade + "  " + rep.total.ToString("0") + " / 100</size>" : "";
            _deathText.text = "<size=170%><b><color=#ff5a4a>" + title + "</color></b></size>\n\n<b>" + cause + "</b>\n\n<size=85%>" + lesson + "</size>" + score;
            UiKit.Dir(_deathText, TextAlignmentOptions.Center);
            UiKit.EnsureEventSystem();
            foreach (var di in FindObjectsByType<DesktopInput>()) di.GameplayEnabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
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
