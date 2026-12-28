using System.Collections.Generic;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.XR;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Project.AI
{
    /// <summary>
    /// VR talk menu for colleagues: a world-space uGUI canvas (event camera = head, tracked-device raycaster, XR UI
    /// Input Module) 0.8 m in front of the player, upright and facing them; it stays where it opened (it does not ride
    /// on the colleague's head). Options: "1 Suivez-moi" (= desktop E), "2 Sortie !" (= desktop Q), "3 Fermer".
    /// <list type="bullet">
    /// <item>Opens when you stand within 1.5 m facing a colleague, or when a hand ray points at one and you pull the
    /// trigger or press B / Y.</item>
    /// <item>Options: hand ray + trigger (hover highlight), index fingertip (poke), or keys 1 / 2 / 3 in the simulator.</item>
    /// <item>Closes on an order, on B / Y, when you look away or walk away.</item>
    /// </list>
    /// Same NpcInteraction path as desktop: the colleague reacts and the order is logged for the evaluation.
    /// </summary>
    public sealed class VRNpcRadial : MonoBehaviour
    {
        public enum Option { Follow, Exit, Close }

        public const float Distance = 0.8f, Drop = 0.18f, Width = 0.42f;
        public const float ShowAfter = 0.3f, NearRange = 1.5f, LookAwayAngle = 55f, LookAwayTime = 0.5f, WalkAway = 1.2f;
        const float PixelWidth = 600f, PixelHeight = 330f;

        static VRNpcRadial s_Instance;
        public static VRNpcRadial Instance => s_Instance;

        readonly List<NpcInteraction> _npcs = new List<NpcInteraction>(32);
        float _refresh;
        NpcInteraction _target, _candidate, _dismissed;
        float _candidateT, _awayT, _lastChoice = -10f;
        Vector3 _openedAt;
        Canvas _canvas;
        Button _follow, _exit, _close;
        TextMeshProUGUI _title;

        public NpcInteraction Target => _target;
        public bool Visible => _canvas != null && _canvas.gameObject.activeSelf;
        public Canvas Canvas => _canvas;
        public Button FollowUI => _follow;
        public Button ExitUI => _exit;
        public Button CloseUI => _close;
        /// <summary>Fingertip / ray proxies of the options (same press path as every VR button).</summary>
        public VRPokeButton FollowButton => VRUIButtonProxy.For(_follow) != null ? VRUIButtonProxy.For(_follow).Poke : null;
        public VRPokeButton ExitButton => VRUIButtonProxy.For(_exit) != null ? VRUIButtonProxy.For(_exit).Poke : null;
        public VRPokeButton CloseButton => VRUIButtonProxy.For(_close) != null ? VRUIButtonProxy.For(_close).Poke : null;
        public int Choices { get; private set; }
        public Option? LastChoice { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Hook()
        {
            VRRigSetup.LevelPrepared -= Ensure;
            VRRigSetup.LevelPrepared += Ensure;
        }

        public static void Ensure()
        {
            if (s_Instance != null) return;
            new GameObject("VR_NpcRadial").AddComponent<VRNpcRadial>();
        }

        void Awake()
        {
            s_Instance = this;
            Build();
            VRActionRouter.PrimaryIntercept = OnPrimary;
            VRActionRouter.TriggerIntercept = OnTrigger;
            VRInputMap.SuppressDevice = () => s_Instance != null && s_Instance.Visible && DigitKey() >= 0;
        }

        void OnDestroy()
        {
            if (s_Instance != this) return;
            s_Instance = null;
            VRActionRouter.PrimaryIntercept = null;
            VRActionRouter.TriggerIntercept = null;
            VRInputMap.SuppressDevice = null;
        }

        // ------------------------------------------------------------------ build

        void Build()
        {
            var go = new GameObject("VR_NpcMenu", typeof(RectTransform));
            int ui = LayerMask.NameToLayer("UI");
            if (ui >= 0) go.layer = ui;
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.sortingOrder = 70;
            VRUIInput.MakeHandCanvas(_canvas);
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(PixelWidth, PixelHeight);
            rt.localScale = Vector3.one * (Width / PixelWidth);

            var bg = Box(rt, "Background", Vector2.zero, Vector2.one, new Color(0.03f, 0.05f, 0.08f, 0.94f));
            bg.raycastTarget = false;
            var accent = Box(rt, "Accent", new Vector2(0f, 0.97f), Vector2.one, new Color(0.1f, 0.75f, 0.95f));
            accent.raycastTarget = false;
            _title = Label(rt, "Title", new Vector2(0.04f, 0.72f), new Vector2(0.96f, 0.95f), 40f, Color.white);
            _follow = MakeOption(rt, "Npc_Follow", "1  Suivez-moi", new Vector2(0.04f, 0.33f), new Vector2(0.49f, 0.68f), new Color(0.1f, 0.55f, 0.25f), Option.Follow);
            _exit = MakeOption(rt, "Npc_Exit", "2  Sortie !", new Vector2(0.51f, 0.33f), new Vector2(0.96f, 0.68f), new Color(0.75f, 0.45f, 0.05f), Option.Exit);
            _close = MakeOption(rt, "Npc_Close", "3  Fermer", new Vector2(0.3f, 0.05f), new Vector2(0.7f, 0.28f), new Color(0.22f, 0.26f, 0.32f), Option.Close);
            go.SetActive(false);
            VRUIButtonProxy.EnsureFor(_canvas);
        }

        static Image Box(RectTransform parent, string name, Vector2 min, Vector2 max, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.color = c;
            return img;
        }

        static TextMeshProUGUI Label(RectTransform parent, string name, Vector2 min, Vector2 max, float size, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero;
            var t = go.AddComponent<TextMeshProUGUI>();
            var font = Resources.Load<TMP_FontAsset>("Fonts/TMP_Inter_Bold");
            if (font != null) t.font = font;
            t.fontSize = size;
            t.enableAutoSizing = true; t.fontSizeMin = size * 0.5f; t.fontSizeMax = size;
            t.alignment = TextAlignmentOptions.Center;
            t.color = c;
            t.raycastTarget = false;
            return t;
        }

        Button MakeOption(RectTransform parent, string name, string text, Vector2 min, Vector2 max, Color c, Option option)
        {
            var img = Box(parent, name, min, max, c);
            img.raycastTarget = true; // the only raycast targets of the menu
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f, 1f); // hover: brighter
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            colors.colorMultiplier = 1.5f;
            colors.fadeDuration = 0.06f;
            b.colors = colors;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => Choose(option, null));
            Label((RectTransform)img.transform, "Label", new Vector2(0.04f, 0.05f), new Vector2(0.96f, 0.95f), 38f, Color.white).text = text;
            return b;
        }

        // ------------------------------------------------------------------ open / choose / close

        /// <summary>Opens the menu for a colleague, 0.8 m in front of the eyes, upright.</summary>
        public bool Open(NpcInteraction npc)
        {
            if (npc == null || !npc.CanInteract(null) || PlayerLocator.Head == null) return false;
            _target = npc;
            _dismissed = null;
            _awayT = 0f;
            _title.text = npc.DisplayName;
            Place();
            if (!_canvas.gameObject.activeSelf) _canvas.gameObject.SetActive(true);
            VRUIInput.MakeHandCanvas(_canvas); // event camera = this level's head
            return true;
        }

        public void Close(bool dismissTarget)
        {
            if (dismissTarget && _target != null) _dismissed = _target;
            _target = null;
            _candidate = null; _candidateT = 0f;
            if (_canvas != null && _canvas.gameObject.activeSelf) _canvas.gameObject.SetActive(false);
        }

        /// <summary>Runs an option (ray, finger, key 1/2/3, tests). One choice per <see cref="VRPokeButton.Debounce"/>.</summary>
        public void Choose(Option option, IInteractor who)
        {
            if (!Visible || _target == null) return;
            if (Time.unscaledTime - _lastChoice < VRPokeButton.Debounce) return;
            _lastChoice = Time.unscaledTime;
            if (who == null)
            {
                var hand = VRHand.Right != null ? VRHand.Right : VRHand.Left;
                who = hand != null ? hand.Interactor : null;
            }
            Choices++;
            LastChoice = option;
            var npc = _target;
            if (option == Option.Follow) { npc.UseStarted(who); npc.UseEnded(who); }
            else if (option == Option.Exit) npc.Secondary(who);
            Close(true);
        }

        bool OnPrimary(VRHand hand, GameObject pointed)
        {
            if (Visible) { Close(true); return true; } // B / Y closes
            var npc = pointed != null ? pointed.GetComponentInParent<NpcInteraction>() : null;
            return npc != null && Open(npc);
        }

        bool OnTrigger(VRHand hand, GameObject pointed)
        {
            var npc = pointed != null ? pointed.GetComponentInParent<NpcInteraction>() : null;
            return npc != null && Open(npc);
        }

        /// <summary>Simulator keys 1 / 2 / 3 (top row or keypad) this frame, else -1.</summary>
        static int DigitKey()
        {
            var kb = Keyboard.current;
            if (kb == null) return -1;
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) return 0;
            if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) return 1;
            if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) return 2;
            return -1;
        }

        // ------------------------------------------------------------------ update

        const float FightRange = 5f;

        static bool HandsBusy()
        {
            foreach (var h in VRHand.Both) if (h != null && h.Holds) return true;
            return false;
        }

        NpcInteraction Nearby()
        {
            var head = PlayerLocator.Head;
            if (head == null) return null;
            // Hands full with fallen debris: a colleague waiting beside it does not pop the menu up in front of it (the ray still opens it).
            if (DebrisSpot.NearestBlocking(head.position, 3.2f) != null) return null;
            // An item in hand and a fire close by: the menu would open over the fire and take the keys (the ray still opens it).
            var fire = FireSystem.Instance;
            if (HandsBusy() && fire != null && fire.NearestBurningNode(head.position, FightRange) >= 0) return null;
            NpcInteraction best = null; float bd = float.MaxValue;
            foreach (var n in _npcs)
            {
                if (n == null || !n.isActiveAndEnabled || !n.CanInteract(null)) continue;
                // Reach is measured on the floor plan (head height vs. the colleague's feet must not count).
                Vector3 to = n.transform.position - head.position; to.y = 0f;
                float d = to.sqrMagnitude;
                if (d >= NearRange * NearRange || d >= bd) continue;
                Vector3 f = head.forward; f.y = 0f;
                if (Vector3.Angle(to, f) < 35f) { bd = d; best = n; }
            }
            return best;
        }

        void Update()
        {
            if (!PlayerLocator.IsVR) { if (Visible) Close(false); return; }
            if ((_refresh -= Time.deltaTime) <= 0f)
            {
                _refresh = 2f;
                _npcs.Clear();
                _npcs.AddRange(FindObjectsByType<NpcInteraction>());
            }
            if (Visible) { KeepOrClose(); return; }

            var seen = Nearby();
            if (seen != _dismissed) _dismissed = null; // looked away from the one we dismissed: it may open again later
            if (seen != null && seen == _candidate) _candidateT += Time.deltaTime;
            else { _candidate = seen; _candidateT = 0f; }
            if (_candidate != null && _candidate != _dismissed && _candidateT >= ShowAfter) Open(_candidate);
        }

        void KeepOrClose()
        {
            var head = PlayerLocator.Head;
            if (_target == null || !_target.CanInteract(null) || head == null) { Close(false); return; }
            int digit = DigitKey();
            if (digit >= 0) { Choose((Option)digit, null); return; }
            // Walked away from where it opened, or looked away for a moment: close.
            Vector3 moved = head.position - _openedAt; moved.y = 0f;
            if (moved.magnitude > WalkAway) { Close(false); return; }
            float angle = Vector3.Angle(head.forward, _canvas.transform.position - head.position);
            _awayT = angle > LookAwayAngle ? _awayT + Time.deltaTime : 0f;
            if (_awayT > LookAwayTime) Close(true);
        }

        void Place()
        {
            var head = PlayerLocator.Head;
            Vector3 fwd = head.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-3f) { fwd = _target.transform.position - head.position; fwd.y = 0f; }
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 pos = head.position + fwd * Distance - Vector3.up * Drop;
            // Upright and square to the player (a canvas is read from its -Z side, so +Z points away from the eyes).
            _canvas.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, Vector3.up));
            _openedAt = head.position;
        }
    }
}
