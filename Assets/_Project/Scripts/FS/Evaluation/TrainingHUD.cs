using System.Collections.Generic;
using System.Text;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Scenario;
using Project.FS.XR;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// FS-T3 instructions UI + visual/audio cues, and the FS-T4 VR UI (wrist panel with objectives and
    /// evacuation map). Desktop: screen overlay. VR: wrist canvas on the left controller + head-locked
    /// subtitle strip. Guided mode shows the instruction, highlights the target (outline + floating marker)
    /// (the guide card, <see cref="GuideCard"/>, and its floor trail); Evaluation mode shows only the objective title and timers.
    /// Report screen at the end (score, what was done, what was not, advice: TrainingReportView).
    /// </summary>
    public sealed class TrainingHUD : MonoBehaviour
    {
        [SerializeField] AudioClip stepDoneClip;
        [SerializeField] AudioClip warningClip;
        [SerializeField] AudioClip alarmCueClip;
        [SerializeField] GuideMarker markerPrefab;

        ScenarioRunner _runner;
        Canvas _screen, _wrist;
        TextMeshProUGUI _objTitle, _objText, _timer, _subtitle, _tooltip, _toast, _wristTitle, _wristTimer, _wristHealth, _wristAir, _brief, _health;
        Image _wristHealthFill, _wristAirFill;
        Image _healthFill, _toastBg;
        RectTransform _briefPanel, _reportPanel, _mapRoot, _playerDot, _tooltipPanel;
        AudioSource _audio;
        GuideMarker _marker;
        GuideCard _guide;
        Transform _guideTarget;
        float _toastUntil;
        int _shownStep = -2;
        InteractableBehaviour _highlighted;
        readonly StringBuilder _sb = new StringBuilder(512);
        readonly Dictionary<string, List<Transform>> _named = new Dictionary<string, List<Transform>>();
        float _nextUpdate;

        static void RegisterStrings()
        {
            Loc.Add("HUD_OBJECTIVE", "OBJECTIF", "OBJECTIVE", "الهدف");
            Loc.Add("HUD_TIME", "Temps", "Time", "الوقت");
            Loc.Add("HUD_STEP", "Étape", "Step", "خطوة");
            Loc.Add("HUD_GUIDED", "MODE GUIDÉ", "GUIDED MODE", "الوضع الموجه");
            Loc.Add("HUD_EVAL", "MODE ÉVALUATION", "EVALUATION MODE", "وضع التقييم");
            Loc.Add("HUD_STARTING", "Début dans", "Starting in", "يبدأ خلال");
            Loc.Add("HUD_HEALTH", "Air", "Air", "الهواء");
            Loc.Add("HUD_DONE", "Étape réussie", "Step complete", "تمت الخطوة");
            Loc.Add("HUD_RETRY", "Recommencer", "Retry", "إعادة");
            Loc.Add("HUD_NEXT", "Suivant", "Next", "التالي");
            Loc.Add("HUD_MENU", "Menu", "Menu", "القائمة");
            Loc.Add("HUD_REPORT", "RAPPORT", "REPORT", "التقرير");
            Loc.Add("HUD_EXPORTED", "Rapport exporté (JSON + TXT) :", "Report exported (JSON + TXT):", "تم تصدير التقرير:");
            Loc.Add("HUD_EXIT_ARROW", "Sortie la plus proche", "Nearest exit", "أقرب مخرج");
            Loc.Add("HUD_BLOCKED", "Passage bloqué : dégager les débris à la main", "Way blocked: clear the debris by hand", "الممر مسدود: أزح الحطام بيديك");
            Loc.Add("HUD_BLOCKED_HOW", "Attraper chaque morceau, l'écarter du passage et le lâcher. S'il brûle : un jet court d'extincteur d'abord si possible. Vos collègues attendent de passer.",
                "Grab each piece, carry it out of the way and let go. If it burns: a short extinguisher burst first if you can. Your colleagues are waiting to get through.",
                "أمسك كل قطعة وأبعدها عن الممر ثم اتركها. إن كانت تحترق فأطفئها أولا إن أمكن. زملاؤك ينتظرون المرور.");
            Loc.Add("HUD_BLOCKED_LEFT", "Morceaux restants", "Pieces left", "القطع المتبقية");
            Loc.Add("HUD_BLOCKED_FELL", "Attention, le plafond tombe !", "Look out, the ceiling is coming down!", "انتبه، السقف ينهار!");
            Loc.Add("HUD_BLOCKED_DONE", "Passage dégagé, tout le monde peut passer", "Way cleared, everybody can get through", "الممر مفتوح، يمكن للجميع المرور");
            Loc.Add("HUD_DISCLAIMER", "Simulation de formation – ne vaut pas certificat.", "Training simulation – not a certificate.", "محاكاة تدريبية – ليست شهادة.");
        }

        void Awake() => RegisterStrings();

        /// <summary>Wrist menu (VR): end the exercise when the player wants and see the score.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterWristPage() => VRWristMenu.AddPage("training", "Exercice", () => new List<VRWristMenu.Item>
        {
            new VRWristMenu.Item { label = "Terminer et voir le score", action = () => { if (ScenarioRunner.Instance != null) ScenarioRunner.Instance.Stop("asked for the score"); } },
            new VRWristMenu.Item { label = "Recommencer", action = () => SceneManager.LoadScene(SceneManager.GetActiveScene().name) },
        });

        void Start()
        {
            if (GetComponent<HealthHUD>() == null) gameObject.AddComponent<HealthHUD>();
            _runner = ScenarioRunner.Instance;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;
            _audio.playOnAwake = false;
            BuildScreen();
            BuildWrist();
            if (markerPrefab != null) { _marker = Instantiate(markerPrefab); _marker.gameObject.SetActive(false); }
            _guide = gameObject.AddComponent<GuideCard>();
            _guide.Init(this, _runner);
            EquipmentEvents.Raised += OnEquipment;
            if (_runner != null)
            {
                _runner.StepCompleted += OnStep;
                _runner.Violation += OnViolation;
                _runner.Started += _ => { _shownStep = -2; IndexNames(); };
                IndexNames();
            }
            if (AlarmSystem.Instance != null) AlarmSystem.Instance.Raised += OnAlarm;
            DebrisSpot.Fell += OnDebrisFell;
            DebrisSpot.Cleared += OnDebrisCleared;
            if (EvaluationController.Instance != null) EvaluationController.Instance.ReportReady += ShowReport;
            Loc.Changed += _ => _shownStep = -2;
        }

        void OnDestroy()
        {
            EquipmentEvents.Raised -= OnEquipment;
            if (_runner != null) { _runner.StepCompleted -= OnStep; _runner.Violation -= OnViolation; }
            if (AlarmSystem.Instance != null) AlarmSystem.Instance.Raised -= OnAlarm;
            DebrisSpot.Fell -= OnDebrisFell;
            DebrisSpot.Cleared -= OnDebrisCleared;
            if (EvaluationController.Instance != null) EvaluationController.Instance.ReportReady -= ShowReport;
        }

        void IndexNames()
        {
            _named.Clear();
            foreach (var t in FindObjectsByType<Transform>())
            {
                if (!_named.TryGetValue(t.name, out var l)) _named[t.name] = l = new List<Transform>(2);
                l.Add(t);
            }
        }

        // ------------------------------------------------------------------ build UI

        void BuildScreen()
        {
            _screen = UiKit.Canvas("HUD_Screen", false, 20);
            _screen.transform.SetParent(transform, false);
            Transform root = UiKit.SafeRoot(_screen);
            // Objective panel (top-left).
            var obj = UiKit.Box(root, "Objective", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -226f), new Vector2(600f, 0f), UiKit.Panel).rectTransform;
            UiKit.Box(obj, "Accent", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(6f, 0f), UiKit.Accent);
            _objTitle = UiKit.Text(obj, "Title", 30f, TextAlignmentOptions.TopLeft, Color.white, true);
            _objTitle.rectTransform.offsetMin = new Vector2(22f, 0f);
            _objTitle.rectTransform.offsetMax = new Vector2(-14f, -12f);
            _objText = UiKit.Text(obj, "Text", 22f, TextAlignmentOptions.BottomLeft, new Color(0.85f, 0.9f, 0.95f));
            _objText.rectTransform.offsetMin = new Vector2(22f, 14f);
            _objText.rectTransform.offsetMax = new Vector2(-14f, -96f);
            // Long titles / instructions wrap and shrink instead of being cut.
            _objTitle.rectTransform.offsetMin = new Vector2(22f, 134f);
            _objTitle.enableAutoSizing = true; _objTitle.fontSizeMin = 18f; _objTitle.fontSizeMax = 30f;
            _objText.enableAutoSizing = true; _objText.fontSizeMin = 15f; _objText.fontSizeMax = 22f;
            // Timer (top-right).
            var tim = UiKit.Box(root, "Timer", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-336f, -86f), new Vector2(0f, 0f), UiKit.Panel).rectTransform;
            _timer = UiKit.Text(tim, "Text", 26f, TextAlignmentOptions.Right, Color.white, true);
            // Health / air bar under the timer.
            var hb = UiKit.Box(root, "Health", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-336f, -126f), new Vector2(0f, -98f), UiKit.Panel).rectTransform;
            _healthFill = UiKit.Box(hb, "Fill", Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f), UiKit.Good);
            _healthFill.type = Image.Type.Filled; _healthFill.fillMethod = Image.FillMethod.Horizontal;
            _healthFill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.zero);
            _health = UiKit.Text(hb, "Label", 18f, TextAlignmentOptions.Center, Color.white, true);
            // Subtitles (bottom centre).
            var sub = UiKit.Box(root, "Subtitles", new Vector2(0.18f, 0f), new Vector2(0.82f, 0f), new Vector2(0f, 0f), new Vector2(0f, 110f), new Color(0f, 0f, 0f, 0.55f)).rectTransform;
            _subtitle = UiKit.Text(sub, "Text", 26f, TextAlignmentOptions.Center, Color.white);
            _subtitle.enableAutoSizing = true; _subtitle.fontSizeMin = 16f; _subtitle.fontSizeMax = 26f;
            // Tooltip near crosshair + crosshair.
            UiKit.Box(root, "Crosshair", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-3f, -3f), new Vector2(3f, 3f), new Color(1f, 1f, 1f, 0.8f));
            // Interaction prompt: charcoal panel below-right of the crosshair (never over it), left-aligned,
            // at most 3 lines, text shrinks to fit; hidden unless something is in range and looked at.
            _tooltipPanel = UiKit.Box(root, "Tooltip", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(36f, -148f), new Vector2(556f, -28f), new Color(0.11f, 0.12f, 0.14f, 0.75f)).rectTransform;
            _tooltip = UiKit.Text(_tooltipPanel, "Text", 22f, TextAlignmentOptions.TopLeft, Color.white);
            _tooltip.enableAutoSizing = true; _tooltip.fontSizeMin = 14f; _tooltip.fontSizeMax = 22f;
            _tooltip.maxVisibleLines = 3; _tooltip.overflowMode = TextOverflowModes.Ellipsis; _tooltip.lineSpacing = -8f;
            _tooltipPanel.gameObject.SetActive(false);
            // Toast (top centre) for cues / warnings.
            _toastBg = UiKit.Box(root, "Toast", new Vector2(0.37f, 1f), new Vector2(0.79f, 1f), new Vector2(0f, -86f), new Vector2(0f, 0f), UiKit.Bad);
            _toast = UiKit.Text(_toastBg.transform, "Text", 26f, TextAlignmentOptions.Center, Color.white, true);
            _toast.enableAutoSizing = true; _toast.fontSizeMin = 15f; _toast.fontSizeMax = 26f; // wraps, never cut
            _toastBg.gameObject.SetActive(false);
            // Key hints (bottom-left).
            var keys = UiKit.Rect(root, "Keys", new Vector2(0f, 0f), new Vector2(0.8f, 0f), new Vector2(24f, 8f), new Vector2(0f, 40f));
            var kt = UiKit.Text(keys, "Text", 16f, TextAlignmentOptions.BottomLeft, new Color(1f, 1f, 1f, 0.7f));
            string sep = "     ";
            kt.text = ControlNames.For(GameControl.Move) + "  " + UiKit.Pick("marcher", "walk", "المشي") + sep + ControlNames.For(GameControl.Grab) + "  " + UiKit.Pick("prendre / appuyer", "take / press", "أخذ / ضغط") + sep +
                      ControlNames.For(GameControl.Use) + "  " + UiKit.Pick("utiliser", "use", "استعمال") + sep + ControlNames.For(GameControl.Pin) + "  " + UiKit.Pick("goupille / 2e action", "pin / 2nd action", "المسمار / إجراء ثان") + sep +
                      ControlNames.Key("c") + "  " + UiKit.Pick("s'accroupir", "crouch", "انحناء") + sep + ControlNames.Key("x") + "  " + UiKit.Pick("ramper", "crawl", "زحف");
            // Briefing card.
            _briefPanel = UiKit.Box(root, "Briefing", new Vector2(0.2f, 0.25f), new Vector2(0.8f, 0.75f), Vector2.zero, Vector2.zero, UiKit.Panel).rectTransform;
            UiKit.Round(_briefPanel.GetComponent<Image>(), 26f).color = new Color(0.045f, 0.07f, 0.105f, 1f);
            UiKit.Round(UiKit.Box(_briefPanel, "Accent", Vector2.zero, Vector2.up, new Vector2(16f, 30f), new Vector2(23f, -30f), UiKit.Accent), 3f);
            _brief = UiKit.Text(_briefPanel, "Text", 28f, TextAlignmentOptions.TopLeft, Color.white);
            _brief.rectTransform.offsetMin = new Vector2(52f, 30f); _brief.rectTransform.offsetMax = new Vector2(-40f, -34f);
            _brief.enableAutoSizing = true; _brief.fontSizeMin = 18f; _brief.fontSizeMax = 28f;
            foreach (var box in new Component[] { tim, hb, _tooltipPanel, _toastBg }) UiKit.Round(box.GetComponent<Image>(), 14f);
            _briefPanel.gameObject.SetActive(false);
            // Report panel (built when shown).
            _reportPanel = UiKit.Box(root, "Report", new Vector2(0.12f, 0.08f), new Vector2(0.88f, 0.92f), Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.08f, 1f)).rectTransform;
            _reportPanel.gameObject.SetActive(false);
            // Mini evacuation map (bottom-right, desktop) — same widget as on the wrist.
            _mapRoot = UiKit.Box(root, "Map", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-320f, 130f), new Vector2(0f, 310f), UiKit.Panel).rectTransform;
            BuildMap(_mapRoot, 320f, 180f);
        }

        /// <summary>
        /// VR wrist panel (400 x 280 px, shown 12 cm wide by <see cref="VRWristPanel"/> on the left hand, fading in on
        /// a watch check): objective, timers, health and air bars (the screen's corner widgets and the floating health
        /// bar live here in VR), evacuation map.
        /// </summary>
        void BuildWrist()
        {
            _wrist = UiKit.Canvas("HUD_Wrist", true, 5);
            var rt = (RectTransform)_wrist.transform;
            rt.sizeDelta = new Vector2(400f, 280f);
            UiKit.Box(rt, "Bg", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.04f, 0.06f, 0.09f, 0.92f));
            UiKit.Box(rt, "Accent", new Vector2(0f, 0.72f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(5f, 0f), UiKit.Accent);
            _wristTitle = UiKit.Text(UiKit.Rect(rt, "Title", new Vector2(0f, 0.72f), new Vector2(1f, 1f), new Vector2(14f, 0f), new Vector2(-10f, -6f)),
                "Text", 24f, TextAlignmentOptions.TopLeft, Color.white, true);
            _wristTitle.enableAutoSizing = true; _wristTitle.fontSizeMin = 14f; _wristTitle.fontSizeMax = 24f;
            _wristTimer = UiKit.Text(UiKit.Rect(rt, "Timer", new Vector2(0f, 0.6f), new Vector2(1f, 0.72f), new Vector2(14f, 0f), new Vector2(-10f, 0f)),
                "Text", 18f, TextAlignmentOptions.MidlineLeft, new Color(0.85f, 0.9f, 0.95f));
            _wristTimer.enableAutoSizing = true; _wristTimer.fontSizeMin = 12f; _wristTimer.fontSizeMax = 18f;
            _wristHealthFill = Bar(rt, "HealthBar", 0f, 0.5f, out _wristHealth);
            _wristAirFill = Bar(rt, "AirBar", 0.5f, 1f, out _wristAir);
            var map = UiKit.Box(rt, "Map", new Vector2(0f, 0f), new Vector2(1f, 0.46f), new Vector2(10f, 8f), new Vector2(-10f, -4f), new Color(0f, 0f, 0f, 0.35f)).rectTransform;
            BuildMap(map, 380f, 120f);
            _wrist.gameObject.AddComponent<VRWristPanel>();
            _wrist.gameObject.SetActive(false);
        }

        static Image Bar(RectTransform parent, string name, float x0, float x1, out TextMeshProUGUI label)
        {
            var box = UiKit.Box(parent, name, new Vector2(x0, 0.48f), new Vector2(x1, 0.6f), new Vector2(10f, 2f), new Vector2(x1 >= 1f ? -10f : -4f, -2f), new Color(0.15f, 0.17f, 0.2f, 1f)).rectTransform;
            var fill = UiKit.Box(box, "Fill", Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f), UiKit.Good);
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal;
            fill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.zero);
            label = UiKit.Text(box, "Label", 22f, TextAlignmentOptions.Center, Color.white, true);
            label.enableAutoSizing = true; label.fontSizeMin = 14f; label.fontSizeMax = 22f;
            return fill;
        }

        void BuildMap(RectTransform root, float w, float h)
        {
            var dir = BuildingDirectory.Instance;
            if (dir == null || dir.Rooms == null) return;
            var f = dir.Footprint;
            float sx = w / Mathf.Max(1f, f.size.x), sz = h / Mathf.Max(1f, f.size.z);
            foreach (var r in dir.Rooms)
            {
                if (r == null) continue;
                var b = r.WorldBounds;
                var box = UiKit.Box(root, r.roomName, new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2((b.min.x - f.min.x) * sx + 1f, (b.min.z - f.min.z) * sz + 1f), new Vector2((b.max.x - f.min.x) * sx - 1f, (b.max.z - f.min.z) * sz - 1f),
                    r.isEscapeRoute ? new Color(0.1f, 0.55f, 0.3f, 0.9f) : new Color(0.75f, 0.78f, 0.82f, 0.85f));
            }
            foreach (var e in dir.Exits)
            {
                if (e == null) continue;
                var p = e.transform.position;
                UiKit.Box(root, "Exit", Vector2.zero, Vector2.zero, new Vector2((p.x - f.min.x) * sx - 5f, (p.z - f.min.z) * sz - 5f), new Vector2((p.x - f.min.x) * sx + 5f, (p.z - f.min.z) * sz + 5f), UiKit.Good);
            }
            var dot = UiKit.Box(root, "Player", Vector2.zero, Vector2.zero, new Vector2(-4f, -4f), new Vector2(4f, 4f), UiKit.Bad).rectTransform;
            if (root == _mapRoot || _playerDot == null) _playerDot = dot;
            root.gameObject.AddComponent<MapDotFollower>().Init(dot, f, sx, sz);
        }

        // ------------------------------------------------------------------ cues

        void OnStep(int i)
        {
            if (_audio != null && stepDoneClip != null) _audio.PlayOneShot(stepDoneClip);
            Toast("✓ " + Loc.T("HUD_DONE") + " : " + StepTitle(i), UiKit.Good, 3f);
        }

        void OnViolation(string code, string msg, DecisionSeverity sev)
        {
            if (_audio != null && warningClip != null && code != "STEP_TOO_SLOW") _audio.PlayOneShot(warningClip);
            // Evaluation mode: no coaching, but safety-critical warnings still show (comfort/safety).
            if (GameSession.Mode == TrainingMode.Evaluation && sev < DecisionSeverity.Critical) return;
            if (_guide != null) _guide.Explain();
            if (code == "STEP_TOO_SLOW") return; // no pressure: the guide card opens up again and helps instead
            Toast("! " + (SafetyTips.For(code) ?? msg), sev >= DecisionSeverity.Error ? UiKit.Bad : UiKit.Warn, 4f);
        }

        /// <summary>
        /// The extinguisher says why nothing comes out: pin still in, empty, wrong type. In both modes: it is about how
        /// the thing works, not about what to do.
        /// </summary>
        void OnEquipment(string code, string item, Vector3 at)
        {
            if (code == EquipCodes.SqueezePinIn)
                Toast(UiKit.Pick("Goupille encore en place : retirez-la avec", "The pin is still in: pull it with", "المسمار ما زال في مكانه: اسحبه بـ") + " [" + ControlNames.For(GameControl.Pin) + "]", UiKit.Warn, 4f);
            else if (code == EquipCodes.Empty || code == EquipCodes.WrongAgent || code == EquipCodes.BlanketIneffective)
                Toast("! " + SafetyTips.For(code), UiKit.Warn, 5f);
        }

        void OnDebrisFell(DebrisSpot s)
        {
            if (_audio != null && warningClip != null) _audio.PlayOneShot(warningClip);
            Toast("! " + Loc.T("HUD_BLOCKED_FELL"), UiKit.Bad, 4f);
        }

        void OnDebrisCleared(DebrisSpot s)
        {
            if (_audio != null && stepDoneClip != null) _audio.PlayOneShot(stepDoneClip);
            Toast("✓ " + Loc.T("HUD_BLOCKED_DONE"), UiKit.Good, 4f);
        }

        DebrisSpot _shownSpot;
        int _shownLeft = -1;

        /// <summary>
        /// Fallen debris close to the player takes over the objective panel (both modes: it is the situation, not
        /// coaching; how to clear it is Guided only) until it is cleared or left behind. True while it does.
        /// </summary>
        bool ShowBlockedPassage(bool guided)
        {
            var body = PlayerLocator.Body;
            var spot = body != null && _runner.Phase == ScenarioPhase.Running ? DebrisSpot.NearestBlocking(body.position, 7f) : null;
            if (spot == null)
            {
                if (_shownSpot == null && _shownLeft < 0) return false;
                _shownSpot = null; _shownLeft = -1;
                _shownStep = -2; // back to the objective of the step
                return false;
            }
            if (spot == _shownSpot && spot.Remaining == _shownLeft) return true;
            _shownSpot = spot; _shownLeft = spot.Remaining;
            _objTitle.text = "<size=60%><color=#fa5>" + Loc.T("HUD_BLOCKED_LEFT") + "  " + spot.Remaining + "/" + spot.Pieces.Count + "</color></size>\n" + Loc.T("HUD_BLOCKED");
            _objText.text = guided ? Loc.T("HUD_BLOCKED_HOW") : "";
            _subtitle.text = Loc.T(guided ? "HUD_BLOCKED_HOW" : "HUD_BLOCKED");
            UiKit.Dir(_objTitle, TextAlignmentOptions.TopLeft);
            UiKit.Dir(_objText, TextAlignmentOptions.BottomLeft);
            return true;
        }

        void OnAlarm(AlarmSource s)
        {
            if (_audio != null && alarmCueClip != null) _audio.PlayOneShot(alarmCueClip);
        }

        void Toast(string text, Color c, float seconds)
        {
            if (_toastBg == null || (_reportPanel != null && _reportPanel.gameObject.activeSelf)) return;
            if (_guide != null && _guide.Flash(text, c, seconds)) return;
            _toastBg.gameObject.SetActive(true);
            _toastBg.color = new Color(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f, 0.92f);
            _toast.text = text;
            _toastUntil = Time.unscaledTime + seconds;
        }

        string StepTitle(int i)
        {
            if (_runner == null || _runner.Current == null || i < 0 || i >= _runner.StepCount) return "";
            var s = _runner.Current.steps[i];
            return UiKit.Pick(s.titleFR, s.titleEN, s.titleAR);
        }

        // ------------------------------------------------------------------ frame update

        void Update()
        {
            if (_toastBg != null && _toastBg.gameObject.activeSelf && Time.unscaledTime > _toastUntil) _toastBg.gameObject.SetActive(false);
            UpdateTooltip();
            UpdateWristAnchor();
            if (Time.unscaledTime < _nextUpdate) return;
            _nextUpdate = Time.unscaledTime + 0.2f;
            UpdatePanels();
        }

        void UpdateTooltip()
        {
            var f = InteractableBehaviour.Focused;
            if (_tooltip == null) return;
            bool show = f != null && !(_reportPanel != null && _reportPanel.gameObject.activeSelf);
            if (_tooltipPanel.gameObject.activeSelf != show) _tooltipPanel.gameObject.SetActive(show);
            if (!show) { _tooltip.text = ""; return; }
            _sb.Clear();
            _sb.Append("<b>").Append(LocalName(f)).Append("</b>");
            if (GameSession.Mode == TrainingMode.Guided)
            {
                string tip = LocalTip(f);
                if (!string.IsNullOrEmpty(tip)) _sb.Append('\n').Append("<size=80%>").Append(tip).Append("</size>");
            }
            if (f is ISecondaryAction sa && !string.IsNullOrEmpty(sa.SecondaryLabel)) _sb.Append("\n<size=75%>[").Append(ControlNames.For(GameControl.Pin)).Append("] ").Append(LocalAction(sa.SecondaryLabel)).Append("</size>");
            _tooltip.text = _sb.ToString();
            UiKit.Dir(_tooltip, TextAlignmentOptions.TopLeft);
        }

        static string LocalName(InteractableBehaviour f)
        {
            var d = f.Definition;
            return d != null ? UiKit.Pick(d.displayNameFR, d.displayName, d.displayNameAR) : f.DisplayName;
        }

        static string LocalAction(string label)
        {
            switch (label)
            {
                case "Pull pin": return UiKit.Pick("Retirer la goupille", label, "سحب المسمار");
                case "Go to the exit": return UiKit.Pick("Dire d'aller à la sortie", label, "اذهب إلى المخرج");
                case "Next action": return UiKit.Pick("Action suivante", label, "الإجراء التالي");
                default: return label;
            }
        }

        static string LocalTip(InteractableBehaviour f)
        {
            var d = f.Definition;
            return d != null ? UiKit.Pick(d.tooltipFR, d.tooltip, d.tooltipAR) : f.GuidedTooltip;
        }

        void UpdatePanels()
        {
            if (_runner == null || _runner.Current == null) return;
            var def = _runner.Current;
            bool guided = GameSession.Mode == TrainingMode.Guided;
            if (_mapRoot != null && !_reportPanel.gameObject.activeSelf && _mapRoot.gameObject.activeSelf != def.requireEvacuation)
                _mapRoot.gameObject.SetActive(def.requireEvacuation);
            // Briefing card.
            bool briefing = _runner.Phase == ScenarioPhase.Briefing;
            _briefPanel.gameObject.SetActive(briefing);
            if (briefing)
            {
                _brief.text = "<size=130%><b>" + UiKit.Pick(def.titleFR, def.titleEN, def.titleAR) + "</b></size>\n<color=#5cd>" + Loc.T(guided ? "HUD_GUIDED" : "HUD_EVAL") + "</color>\n\n" +
                              UiKit.Pick(def.briefingFR, def.briefingEN, def.briefingAR) + "\n\n<size=80%>" + Loc.T("HUD_DISCLAIMER") + "</size>";
                UiKit.Dir(_brief, TextAlignmentOptions.TopLeft);
            }
            // Guided: the guide card says it all (goal, action, key): no second and third copy of the same text on screen.
            if (!_reportPanel.gameObject.activeSelf)
            {
                bool plain = !guided && !briefing;
                if (_objTitle.transform.parent.gameObject.activeSelf != plain) _objTitle.transform.parent.gameObject.SetActive(plain);
                if (_subtitle.transform.parent.gameObject.activeSelf != plain) _subtitle.transform.parent.gameObject.SetActive(plain);
            }
            // Objective.
            int cur = _runner.CurrentStep;
            if (ShowBlockedPassage(guided)) { }
            else if (cur != _shownStep)
            {
                _shownStep = cur;
                if (cur >= 0)
                {
                    var s = def.steps[cur];
                    _objTitle.text = "<size=60%><color=#5cd>" + Loc.T("HUD_OBJECTIVE") + "  " + (cur + 1) + "/" + def.steps.Length + "</color></size>\n" + UiKit.Pick(s.titleFR, s.titleEN, s.titleAR);
                    _objText.text = guided ? UiKit.Pick(s.instructionFR, s.instructionEN, s.instructionAR) : "";
                    _subtitle.text = guided ? UiKit.Pick(s.instructionFR, s.instructionEN, s.instructionAR) : UiKit.Pick(s.titleFR, s.titleEN, s.titleAR);
                    UiKit.Dir(_objTitle, TextAlignmentOptions.TopLeft);
                    UiKit.Dir(_objText, TextAlignmentOptions.BottomLeft);
                }
                else { _objTitle.text = ""; _objText.text = ""; HighlightTarget(null); }
            }
            // Timers: total + current step (no countdown: nothing is lost by taking one's time).
            float onStep = Mathf.Max(0f, _runner.StepElapsed);
            _sb.Clear();
            _sb.Append(Loc.T("HUD_TIME")).Append("  ").Append(Clock(_runner.Elapsed)).Append('\n').Append("<size=75%>").Append(Loc.T("HUD_STEP")).Append("  ").Append(Clock(onStep));
            _sb.Append("</size>");
            _timer.text = _sb.ToString();
            // Air / health from smoke exposure.
            var sensor = PlayerSmokeSensor.Instance;
            float h = sensor != null ? sensor.Health01 : 1f;
            _healthFill.fillAmount = h;
            _healthFill.color = h > 0.6f ? UiKit.Good : h > 0.3f ? UiKit.Warn : UiKit.Bad;
            _health.text = Loc.T("HUD_HEALTH") + " " + Mathf.RoundToInt(h * 100f) + "%" + (sensor != null && sensor.HeadInSmoke ? "  ▼" : "");
            // Wrist text (VR).
            if (_wrist.gameObject.activeSelf)
            {
                _wristTitle.text = _objTitle.text;
                _wristTimer.text = _timer.text.Replace('\n', ' ').Replace("<size=75%>", "  <size=85%>");
                _wristAirFill.fillAmount = h;
                _wristAirFill.color = _healthFill.color;
                _wristAir.text = _health.text;
                var hp = PlayerHealth.Instance;
                float life = hp != null ? hp.Health01 : 1f;
                _wristHealthFill.fillAmount = life;
                _wristHealthFill.color = life > 0.6f ? UiKit.Good : life > 0.3f ? UiKit.Warn : UiKit.Bad;
                _wristHealth.text = UiKit.Pick("Santé", "Health", "الصحة") + " " + Mathf.RoundToInt(life * 100f) + "%";
            }
        }

        static string Clock(float s)
        {
            int t = Mathf.Max(0, Mathf.RoundToInt(s));
            return (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
        }

        /// <summary>Outline + floating marker on the object to go to (Guided mode, driven by the guide card).</summary>
        public void HighlightTarget(Transform target)
        {
            if (target == _guideTarget && (target != null || _highlighted == null)) return;
            _guideTarget = target;
            if (_highlighted != null) { _highlighted.SetGuideHighlight(false); _highlighted = null; }
            if (_marker != null) _marker.gameObject.SetActive(false);
            if (target == null) return;
            _highlighted = target.GetComponentInChildren<InteractableBehaviour>();
            if (_highlighted != null) _highlighted.SetGuideHighlight(true);
            if (_marker != null) { _marker.gameObject.SetActive(true); _marker.Follow(target); }
        }

        /// <summary>The nearest object of that name ("EXIT": open exit, "NPC": colleague who waits).</summary>
        public Transform Nearest(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var body = PlayerLocator.Body;
            Vector3 p = body != null ? body.position : Vector3.zero;
            if (name == "EXIT")
            {
                var dir = BuildingDirectory.Instance;
                var e = dir != null ? dir.NearestOpenExit(p) : null;
                return e != null ? e.transform : null;
            }
            if (name == "NPC")
            {
                NpcAgent best = null; float bd = float.MaxValue;
                foreach (var a in EvacuationRegistry.All)
                {
                    if (a.State != NpcState.Waiting && a.State != NpcState.Frozen) continue;
                    float d = (a.transform.position - p).sqrMagnitude;
                    if (d < bd) { bd = d; best = a; }
                }
                return best != null ? best.transform : null;
            }
            if (!_named.TryGetValue(name, out var list) || list.Count == 0) return null;
            Transform bestT = null; float bestD = float.MaxValue;
            foreach (var t in list)
            {
                if (t == null) continue;
                float d = (t.position - p).sqrMagnitude;
                if (d < bestD) { bestD = d; bestT = t; }
            }
            return bestT;
        }

        void UpdateWristAnchor()
        {
            bool vr = PlayerLocator.IsVR;
            if (_wrist.gameObject.activeSelf != vr) _wrist.gameObject.SetActive(vr);
            // VR: the screen HUD stays on; VRCanvasPresenter shows it as a head-follow sheet (corner widgets on the wrist).
            if (!_screen.gameObject.activeSelf) _screen.gameObject.SetActive(true);
            if (!vr) return;
            // Placement on the left hand, watch-check gate and fade: VRWristPanel.
        }

        // ------------------------------------------------------------------ report

        void ShowReport(TrainingReport r)
        {
            HighlightTarget(null);
            _reportPanel.gameObject.SetActive(true);
            _reportPanel.SetAsLastSibling();
            if (_mapRoot != null) _mapRoot.gameObject.SetActive(false);
            foreach (var n in new[] { "Timer", "Health", "Keys" }) { var w = _reportPanel.parent.Find(n); if (w != null) w.gameObject.SetActive(false); }
            UiKit.Round(_reportPanel.GetComponent<Image>(), 26f);
            // The report owns the screen: no objective / toast / subtitle bleeding through or on top.
            _toastBg.gameObject.SetActive(false);
            _objTitle.transform.parent.gameObject.SetActive(false);
            _subtitle.transform.parent.gameObject.SetActive(false);
            for (int i = _reportPanel.childCount - 1; i >= 0; i--) Destroy(_reportPanel.GetChild(i).gameObject);
            TrainingReportView.Build(_reportPanel, r, _runner != null ? _runner.Current : null);
            UiKit.Button(_reportPanel, "Retry", Loc.T("HUD_RETRY"), new Vector2(0.05f, 0.03f), new Vector2(0.3f, 0.12f), () => SceneManager.LoadScene(SceneManager.GetActiveScene().name));
            string next = GameSession.CampaignActive && GameSession.CampaignIndex + 1 < GameSession.CampaignOrder.Length ? GameSession.CampaignOrder[GameSession.CampaignIndex + 1] : null;
            if (next != null)
                UiKit.Button(_reportPanel, "Next", Loc.T("HUD_NEXT") + " → " + next, new Vector2(0.375f, 0.03f), new Vector2(0.625f, 0.12f), () =>
                {
                    GameSession.PendingScenario = GameSession.NextInCampaign();
                    SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                }, UiKit.Good);
            UiKit.Button(_reportPanel, "Menu", Loc.T("HUD_MENU"), new Vector2(0.7f, 0.03f), new Vector2(0.95f, 0.12f), () =>
            {
                if (Application.CanStreamedLevelBeLoaded("MainMenu")) SceneManager.LoadScene("MainMenu");
            }, UiKit.PanelLight);
            foreach (var b in _reportPanel.GetComponentsInChildren<Button>()) UiKit.Round(b.GetComponent<Image>(), 14f);
            // Free the mouse for the buttons: gameplay input off (a click would otherwise re-lock the cursor).
            UiKit.EnsureEventSystem();
            foreach (var di in FindObjectsByType<Project.FS.XR.DesktopInput>()) di.GameplayEnabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

    }
}
