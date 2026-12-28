using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Scenario;
using Project.FS.XR;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// Guided mode: the one card that tells the player what to do now. Step number and progress, the goal in big, then a
    /// single action with the control that does it (its name on the player's own keyboard or controller), an arrow and a
    /// distance along the walkable way, and with an extinguisher in hand the four PASS chips ticked as they are done.
    /// The explanation text opens with a new step and when the player is stuck, then folds away to leave the view free.
    /// Desktop: top left. VR: its own sheet high in the view that follows the head up and down (VRCanvasPresenter "HUD_Guide").
    /// Created by TrainingHUD; absent in Evaluation mode.
    /// </summary>
    public sealed class GuideCard : MonoBehaviour
    {
        const float DesktopWidth = 620f, VRWidth = 800f, OpenSeconds = 9f;

        static readonly Color Ink = new Color(0.95f, 0.97f, 0.99f);
        static readonly Color Soft = new Color(0.72f, 0.79f, 0.86f);
        // Opaque: 5 % of a bright sky behind it was enough to wash the text out.
        static readonly Color Back = new Color(0.045f, 0.07f, 0.105f, 1f);
        static readonly Color ChipOff = new Color(0.16f, 0.21f, 0.28f, 1f);
        static readonly Color Dark = new Color(0.04f, 0.07f, 0.1f);

        TrainingHUD _hud;
        ScenarioRunner _runner;
        GuideTrail _trail;
        readonly GuideAdvice _advice = new GuideAdvice();
        Canvas _canvas;
        RectTransform _root, _card, _flash;
        CanvasGroup _group;
        Image _accent, _arrow, _keyBox, _flashBox;
        LayoutElement _keySize;
        TextMeshProUGUI _step, _title, _dist, _key, _action, _detail, _flashText;
        readonly Image[] _dots = new Image[16];
        readonly Image[] _chips = new Image[4];
        readonly TextMeshProUGUI[] _chipText = new TextMeshProUGUI[4];
        FireDoor[] _doors = new FireDoor[0];
        GameObject _chipRow;
        int _shown = -2;
        float _openUntil, _flashUntil, _next, _arrowAngle;
        string _flashKey;
        bool _vr, _placed;
        DebrisSpot _spot;

        /// <summary>The action shown now (tests).</summary>
        public Advice Current { get; private set; }
        public string ActionText => _action != null ? _action.text : "";
        public string KeyText => _keyBox != null && _keyBox.gameObject.activeSelf ? _key.text : null;
        public bool Visible => _canvas != null && _canvas.gameObject.activeSelf;
        public bool DetailOpen => _detail != null && _detail.gameObject.activeSelf;
        public GuideTrail Trail => _trail;
        public RectTransform Card => _card;

        public void Init(TrainingHUD hud, ScenarioRunner runner)
        {
            _hud = hud; _runner = runner;
            // A root object: in VR this HUD becomes a small sheet in front of the eyes, the floor arrows with it.
            _trail = new GameObject("GuideTrail").AddComponent<GuideTrail>();
            Build();
            _canvas.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ build

        void Build()
        {
            _canvas = UiKit.Canvas("HUD_Guide", false, 22);
            _canvas.transform.SetParent(transform, false);
            _root = UiKit.SafeRoot(_canvas);
            var bg = UiKit.Round(UiKit.Box(_root, "Guide", Vector2.up, Vector2.up, Vector2.zero, Vector2.zero, Back), 22f);
            _card = bg.rectTransform;
            _group = _card.gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            var v = _card.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(30, 24, 18, 20);
            v.spacing = 10f;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            _card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _accent = UiKit.Round(UiKit.Box(_card, "Accent", Vector2.zero, Vector2.up, new Vector2(10f, 18f), new Vector2(16f, -18f), UiKit.Accent), 3f);
            _accent.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            // Header: step, progress dots, arrow + distance.
            var head = Row("Header", 40f);
            _step = Text(head, "Step", 22f, TextAlignmentOptions.Left, UiKit.Accent, true);
            Span(_step.rectTransform, 0f, 0.34f);
            var dots = UiKit.Rect(head, "Dots", new Vector2(0.34f, 0f), new Vector2(0.72f, 1f), Vector2.zero, Vector2.zero);
            for (int i = 0; i < _dots.Length; i++)
                _dots[i] = UiKit.Round(UiKit.Box(dots, "Dot", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(i * 20f, -5f), new Vector2(i * 20f + 14f, 5f), ChipOff), 5f);
            _dist = Text(head, "Distance", 22f, TextAlignmentOptions.Right, Ink, true);
            Span(_dist.rectTransform, 0.72f, 1f); _dist.rectTransform.offsetMax = new Vector2(-52f, 0f);
            _arrow = UiKit.Box(head, "Arrow", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-44f, -22f), new Vector2(0f, 22f), UiKit.Accent);
            _arrow.sprite = UiKit.Arrow;

            _title = Text(_card, "Title", 32f, TextAlignmentOptions.TopLeft, Ink, true);

            // Action: key cap + one sentence.
            var act = Row("Action", 0f);
            var h = act.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 16f; h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = false;
            _keyBox = UiKit.Round(UiKit.Box(act, "Key", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Ink), 10f);
            var kl = _keyBox.gameObject.AddComponent<HorizontalLayoutGroup>();
            kl.padding = new RectOffset(16, 16, 6, 8); kl.childAlignment = TextAnchor.MiddleCenter;
            kl.childControlWidth = kl.childControlHeight = true; kl.childForceExpandWidth = true; kl.childForceExpandHeight = true;
            var ke = _keyBox.gameObject.AddComponent<LayoutElement>(); ke.minWidth = 50f; ke.minHeight = 48f; ke.flexibleWidth = 0f;
            _keySize = ke;
            _key = Text(_keyBox.transform, "Label", 27f, TextAlignmentOptions.Center, Dark, true);
            _key.textWrappingMode = TextWrappingModes.NoWrap;
            _action = Text(act, "Text", 26f, TextAlignmentOptions.Left, Ink, false);
            var ae = _action.gameObject.AddComponent<LayoutElement>(); ae.flexibleWidth = 1f; ae.minHeight = 48f;

            // PASS chips.
            var chips = Row("Pass", 40f);
            _chipRow = chips.gameObject;
            for (int i = 0; i < 4; i++)
            {
                _chips[i] = UiKit.Round(UiKit.Box(chips, "Chip" + i, new Vector2(i * 0.25f, 0f), new Vector2((i + 1) * 0.25f, 1f), new Vector2(i == 0 ? 0f : 5f, 0f), new Vector2(i == 3 ? 0f : -5f, 0f), ChipOff), 12f);
                _chipText[i] = UiKit.Text(_chips[i].transform, "Label", 20f, TextAlignmentOptions.Center, Ink, true);
                _chipText[i].rectTransform.offsetMin = new Vector2(6f, 2f); _chipText[i].rectTransform.offsetMax = new Vector2(-6f, -2f);
                _chipText[i].enableAutoSizing = true; _chipText[i].fontSizeMin = 13f; _chipText[i].fontSizeMax = 20f;
                _chipText[i].textWrappingMode = TextWrappingModes.NoWrap;
            }
            _detail = Text(_card, "Detail", 21f, TextAlignmentOptions.TopLeft, Soft, false);

            // Short news (step done, advice) right under the card in VR; Desktop keeps its toast.
            _flashBox = UiKit.Round(UiKit.Box(_root, "GuideNews", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-VRWidth * 0.5f, -80f), new Vector2(VRWidth * 0.5f, 0f), UiKit.Good), 18f);
            _flash = _flashBox.rectTransform;
            _flashText = UiKit.Text(_flash, "Text", 26f, TextAlignmentOptions.Center, Color.white, true);
            _flashText.enableAutoSizing = true; _flashText.fontSizeMin = 17f; _flashText.fontSizeMax = 26f;
            _flash.gameObject.SetActive(false);
        }

        RectTransform Row(string name, float height)
        {
            var r = UiKit.Rect(_card, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (height > 0f) { var e = r.gameObject.AddComponent<LayoutElement>(); e.minHeight = e.preferredHeight = height; }
            return r;
        }

        static TextMeshProUGUI Text(Transform parent, string name, float size, TextAlignmentOptions align, Color c, bool bold)
        {
            var t = UiKit.Text(parent, name, size, align, c, bold);
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            return t;
        }

        static void Span(RectTransform r, float x0, float x1) { r.anchorMin = new Vector2(x0, 0f); r.anchorMax = new Vector2(x1, 1f); }

        void Place(bool vr)
        {
            if (_placed && vr == _vr) return;
            _placed = true; _vr = vr;
            float x = vr ? 0.5f : 0f;
            _card.anchorMin = _card.anchorMax = _card.pivot = new Vector2(x, 1f);
            _card.anchoredPosition = Vector2.zero;
            _card.sizeDelta = new Vector2(vr ? VRWidth : DesktopWidth, _card.sizeDelta.y);
        }

        void OnDestroy()
        {
            if (_trail != null) Destroy(_trail.gameObject);
            foreach (var m in _over.Values) if (m != null) Destroy(m);
        }

        readonly System.Collections.Generic.Dictionary<Material, Material> _over = new System.Collections.Generic.Dictionary<Material, Material>();
        Graphic[] _graphics;

        /// <summary>
        /// Simulator (a flat picture, resting hands that cannot be moved aside by simply lowering them): the card is drawn
        /// over the hands. In a headset it keeps its real depth, a card seen through a hand would hurt the eyes.
        /// </summary>
        void DrawOverHands()
        {
            if (_graphics == null) _graphics = _canvas.GetComponentsInChildren<Graphic>(true);
            foreach (var g in _graphics)
            {
                if (g == null || g is TMP_SubMeshUI) continue;
                var text = g as TMP_Text;
                var now = text != null ? text.fontSharedMaterial : g.material;
                if (now == null || _over.ContainsValue(now)) continue;
                if (!_over.TryGetValue(now, out var over))
                {
                    over = new Material(now) { name = now.name + " (over hands)" };
                    over.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                    _over[now] = over;
                }
                if (text != null) text.fontSharedMaterial = over; else g.material = over;
            }
        }

        // ------------------------------------------------------------------ news

        /// <summary>VR: a short message right under the card. False on Desktop or while the card is hidden (use the toast).</summary>
        public bool Flash(string text, Color c, float seconds)
        {
            if (!Visible || !_vr) return false;
            _flash.gameObject.SetActive(true);
            _flashBox.color = new Color(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f, 1f);
            _flashText.text = text;
            _flashUntil = Time.unscaledTime + seconds;
            _flashKey = c == UiKit.Warn ? Current.key : null;
            return true;
        }

        /// <summary>Opens the explanation again (a mistake, a slow step).</summary>
        public void Explain() => _openUntil = Time.unscaledTime + OpenSeconds;

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (_canvas == null || _runner == null) return;
            bool on = GameSession.Mode == TrainingMode.Guided && _runner.Current != null && _runner.Phase == ScenarioPhase.Running && _runner.CurrentStep >= 0;
            if (_canvas.gameObject.activeSelf != on) _canvas.gameObject.SetActive(on);
            if (!on) { if (_trail != null) { _trail.Show = false; _trail.SetTarget(null); } _shown = -2; return; }
            Place(PlayerLocator.IsVR);
            if (_flash.gameObject.activeSelf)
            {
                if (Time.unscaledTime > _flashUntil) _flash.gameObject.SetActive(false);
                else _flash.anchoredPosition = new Vector2(_flash.anchoredPosition.x, -_card.rect.height - 12f - _flash.rect.height * 0.5f);
            }
            if (Time.unscaledTime >= _next) { _next = Time.unscaledTime + 0.15f; Refresh(); if (_vr && PlayerModeController.SimulatorActive) DrawOverHands(); }
            PointArrow();
        }

        void Refresh()
        {
            var def = _runner.Current;
            int cur = _runner.CurrentStep;
            var s = def.steps[cur];
            if (cur != _shown)
            {
                _shown = cur;
                Explain();
                _doors = FindObjectsByType<FireDoor>();
                _step.text = Loc.T("HUD_STEP") + " " + (cur + 1) + " / " + def.steps.Length;
            }
            for (int i = 0; i < _dots.Length; i++)
            {
                bool used = i < def.steps.Length;
                if (_dots[i].gameObject.activeSelf != used) _dots[i].gameObject.SetActive(used);
                if (used) _dots[i].color = _runner.IsDone(i) ? UiKit.Good : i == cur ? UiKit.Accent : ChipOff;
            }

            string title = UiKit.Pick(s.titleFR, s.titleEN, s.titleAR), detail = UiKit.Pick(s.instructionFR, s.instructionEN, s.instructionAR);
            Advice a;
            Transform target;
            var body = PlayerLocator.Body;
            _spot = body != null ? DebrisSpot.NearestBlocking(body.position, 7f) : null;
            if (_spot != null)
            {
                // Fallen debris in the way comes first.
                title = Loc.T("HUD_BLOCKED") ; detail = Loc.T("HUD_BLOCKED_HOW");
                target = null;
                foreach (var p in _spot.Pieces) if (p != null && !p.IsHeld && p.State == DebrisPiece.Phase.Resting) { target = p.transform; break; }
                a = new Advice { key = ControlNames.For(GameControl.Grab), text = UiKit.Pick("Prenez un morceau, écartez-le et lâchez", "Take a piece, move it aside and let go", "خذ قطعة وأبعدها ثم اتركها") + "  (" + _spot.Remaining + ")" };
                Explain();
            }
            else
            {
                var fire = s.condition == StepCondition.FuelOut ? Fuel(s.target) : null;
                a = _advice.For(def, cur, _trail.Distance, fire);
                target = _hud.Nearest(!string.IsNullOrEmpty(a.target) ? a.target : s.highlight);
                if (target == null && fire != null) target = fire.transform;
                if (DoorInTheWay(s, body)) a = new Advice { key = ControlNames.For(GameControl.Grab), text = UiKit.Pick("Regardez la porte et ouvrez-la", "Look at the door and open it", "انظر إلى الباب وافتحه") };
            }
            _trail.SetTarget(target);
            _hud.HighlightTarget(target);
            Current = a;
            if (_flashKey != null && a.key != _flashKey) { _flashKey = null; _flashUntil = 0f; } // the warning was acted on
            bool walk = target != null && !a.stay;
            _trail.Show = walk && _spot == null && _trail.Distance > 1.8f;

            // The way is behind or beside the player: turn first (the arrows on the floor are out of the view).
            if (_trail.Show) a = Turn(a);
            Current = a;
            bool stuck = _runner.StepElapsed > s.expectedSeconds && s.expectedSeconds > 0f;
            Set(_title, title, TextAlignmentOptions.TopLeft);
            Set(_action, a.text, TextAlignmentOptions.Left);
            bool open = (Time.unscaledTime < _openUntil || stuck) && detail != a.text && !string.IsNullOrEmpty(detail) && !a.coach;
            if (_detail.gameObject.activeSelf != open) _detail.gameObject.SetActive(open);
            if (open) Set(_detail, detail, TextAlignmentOptions.TopLeft);

            bool key = !string.IsNullOrEmpty(a.key);
            if (_keyBox.gameObject.activeSelf != key) _keyBox.gameObject.SetActive(key);
            if (key && _key.text != a.key)
            {
                _key.text = a.key;
                // Never squeezed by a long sentence: the name of the key touched the edges of its cap.
                _keySize.minWidth = Mathf.Max(50f, _key.GetPreferredValues(a.key).x + 34f);
            }
            var tone = a.warn ? UiKit.Warn : UiKit.Accent;
            _accent.color = tone;
            _keyBox.color = a.warn ? UiKit.Warn : Ink;

            if (_chipRow.activeSelf != a.coach) _chipRow.SetActive(a.coach);
            if (a.coach) Chips(a.done);

            bool way = walk && _trail.Distance > 1f;
            if (_arrow.gameObject.activeSelf != way) { _arrow.gameObject.SetActive(way); _dist.gameObject.SetActive(way); }
            if (way) _dist.text = Mathf.RoundToInt(_trail.Distance) + " m";
        }

        bool _turning;

        Advice Turn(Advice a)
        {
            var head = PlayerLocator.Head;
            if (head == null || a.key != ControlNames.For(GameControl.Move)) { _turning = false; return a; }
            Vector3 f = Vector3.ProjectOnPlane(head.forward, Vector3.up), to = Vector3.ProjectOnPlane(_trail.Next - head.position, Vector3.up);
            if (f.sqrMagnitude < 1e-3f || to.sqrMagnitude < 0.04f) return a;
            float angle = Vector3.SignedAngle(f, to, Vector3.up), abs = Mathf.Abs(angle);
            _turning = abs > (_turning ? 35f : 65f);
            if (!_turning) return a;
            a.key = ControlNames.For(GameControl.Look);
            a.text = abs > 135f ? UiKit.Pick("Demi-tour : le chemin est derrière vous", "Turn around: the way is behind you", "استدر: الطريق خلفك")
                   : angle > 0f ? UiKit.Pick("Tournez-vous à droite, le chemin est par là", "Turn right, the way is there", "استدر يمينا، الطريق من هناك")
                                : UiKit.Pick("Tournez-vous à gauche, le chemin est par là", "Turn left, the way is there", "استدر يسارا، الطريق من هناك");
            return a;
        }

        static void Set(TextMeshProUGUI t, string text, TextAlignmentOptions align)
        {
            if (t.text != text) t.text = text;
            UiKit.Dir(t, align);
        }

        void Chips(int done)
        {
            int next = 0;
            while (next < 4 && (done & (1 << next)) != 0) next++;
            for (int i = 0; i < 4; i++)
            {
                bool ok = (done & (1 << i)) != 0;
                string name = i == 0 ? UiKit.Pick("Goupille", "Pin", "المسمار") : i == 1 ? UiKit.Pick("Viser", "Aim", "التصويب")
                            : i == 2 ? UiKit.Pick("Presser", "Squeeze", "الضغط") : UiKit.Pick("Balayer", "Sweep", "التحريك");
                string text = (ok ? "✓ " : (i + 1) + "  ") + name;
                if (_chipText[i].text != text) _chipText[i].text = text;
                _chips[i].color = ok ? new Color(0.13f, 0.5f, 0.27f) : i == next ? new Color(0.08f, 0.42f, 0.55f) : ChipOff;
            }
        }

        FuelObject Fuel(string id)
        {
            var t = _hud.Nearest(id);
            return t != null ? t.GetComponentInChildren<FuelObject>() : null;
        }

        /// <summary>A closed door between the player and the next metres of the way (never one the step wants shut).</summary>
        bool DoorInTheWay(StepDefinition s, Transform body)
        {
            if (body == null || s.condition == StepCondition.DoorChecked || s.condition == StepCondition.DoorKeptClosed || !_trail.HasPath) return false;
            foreach (var d in _doors)
            {
                if (d == null || d.IsOpen || !d.isActiveAndEnabled) continue;
                Vector3 to = d.transform.position - body.position; to.y = 0f;
                if (to.sqrMagnitude < 1.9f * 1.9f && d.LeadsThrough(body.position, _trail.Ahead(2.4f))) return true;
            }
            return false;
        }

        void PointArrow()
        {
            var head = PlayerLocator.Head;
            if (!_arrow.gameObject.activeSelf || head == null) return;
            Vector3 f = head.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-3f) { f = head.up; f.y = 0f; }
            Vector3 to = _trail.Next - head.position; to.y = 0f;
            if (to.sqrMagnitude < 0.04f) return;
            _arrowAngle = Mathf.LerpAngle(_arrowAngle, -Vector3.SignedAngle(f, to, Vector3.up), 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            _arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _arrowAngle);
        }
    }
}
