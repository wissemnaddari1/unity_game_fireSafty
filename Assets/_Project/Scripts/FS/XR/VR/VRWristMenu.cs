using System;
using System.Collections.Generic;
using Project.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Project.FS.XR
{
    /// <summary>
    /// VR wrist menu on the left wrist, next to the wrist HUD: shown when the player turns the inside of the left wrist
    /// toward their face (like checking a watch), pressed with the right index fingertip (or the right hand ray).
    /// Its buttons press the same keys as the desktop (<see cref="KeyInput.Press"/>), so every desktop key handler has
    /// a VR twin without a keyboard: debug page F1-F10 + M, victim actions, MIST hand-over, call. Modules add pages
    /// with <see cref="AddPage"/> (first aid adds "Victim" and "MIST").
    /// </summary>
    public sealed class VRWristMenu : MonoBehaviour
    {
        public struct Item { public string label; public Key key; public Action action; }

        class Page { public string id, title; public Func<IList<Item>> items; }

        static readonly List<Page> s_Pages = new List<Page>();
        public static VRWristMenu Instance { get; private set; }

        /// <summary>Tests: show the menu whatever the wrist pose.</summary>
        public static bool ForceVisible;

        const int Columns = 3;
        const float ButtonW = 0.042f, ButtonH = 0.024f, Gap = 0.006f;

        Transform _panel, _buttons;
        TextMeshPro _title;
        readonly List<VRPokeButton> _live = new List<VRPokeButton>();
        string _page = "main";
        bool _shown, _pinned;
        VRInputMap _map;
        float _rebuildAt;
        string _signature = "";

        public bool Visible => _shown;
        public string CurrentPage => _page;
        public IReadOnlyList<VRPokeButton> Buttons => _live;

        public static void AddPage(string id, string title, Func<IList<Item>> items)
        {
            s_Pages.RemoveAll(p => p.id == id);
            s_Pages.Add(new Page { id = id, title = title, items = items });
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Hook()
        {
            VRRigSetup.LevelPrepared -= Create;
            VRRigSetup.LevelPrepared += Create;
            AddPage("debug", "Debug", () =>
            {
                var l = new List<Item>();
                Key[] f = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9, Key.F10 };
                for (int i = 0; i < f.Length; i++) l.Add(new Item { label = "F" + (i + 1), key = f[i] });
                l.Add(new Item { label = "F11 Extincteur", key = Key.F11 });
                l.Add(new Item { label = "M  Guidé/Éval", key = Key.M });
                return l;
            });
        }

        static void Create()
        {
            if (Instance != null) return;
            var left = VRHand.Left;
            if (left == null || left.Tracked == null) return;
            var go = new GameObject("VR_WristMenu");
            Instance = go.AddComponent<VRWristMenu>();
            Instance.Build(left.Tracked);
        }

        void Build(Transform wrist)
        {
            // Beside the wrist HUD (which sits on top of the wrist), toward the thumb side, tilted to the face.
            _panel = new GameObject("Panel").transform;
            _panel.SetParent(wrist, false);
            _panel.localPosition = new Vector3(0.085f, 0.035f, -0.07f);
            _panel.localRotation = Quaternion.Euler(70f, -25f, 0f);
            var bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bg.name = "Bg";
            DestroyImmediate(bg.GetComponent<Collider>());
            bg.transform.SetParent(_panel, false);
            bg.transform.localScale = new Vector3(Columns * (ButtonW + Gap) + Gap, 0.13f, 0.004f);
            bg.transform.localPosition = new Vector3(0f, -0.045f, 0.004f);
            bg.GetComponent<Renderer>().sharedMaterial = RuntimeMaterials.Lit(new Color(0.06f, 0.08f, 0.11f));
            var t = new GameObject("Title");
            t.transform.SetParent(_panel, false);
            // TextMeshPro reads from its -Z side: the panel's -Z is the side facing the player, so no turn here.
            t.transform.localPosition = new Vector3(0f, 0.008f, -0.001f);
            _title = t.AddComponent<TextMeshPro>();
            _title.fontSize = 0.12f; _title.alignment = TextAlignmentOptions.Center; _title.color = Color.white;
            _title.rectTransform.sizeDelta = new Vector2(0.15f, 0.02f);
            if (UiFont != null) _title.font = UiFont;
            _buttons = new GameObject("Buttons").transform;
            _buttons.SetParent(_panel, false);
            Show("main");
            SetShown(false);
            // Left menu button: pin the menu open (or closed) whatever the wrist pose.
            _map = FindAnyObjectByType<VRInputMap>();
            if (_map != null) _map.Pressed += OnButton;
        }

        void OnButton(VRButton b, Handedness h)
        {
            if (b != VRButton.Menu) return;
            _pinned = !_pinned;
            if (_pinned) Show("main");
        }

        static TMP_FontAsset UiFont => Resources.Load<TMP_FontAsset>("Fonts/TMP_Inter_Medium");

        IList<Item> MainItems()
        {
            var l = new List<Item>();
            foreach (var p in s_Pages) { var id = p.id; l.Add(new Item { label = p.title + " ›", action = () => Show(id) }); }
            return l;
        }

        /// <summary>Opens a page ("main" or a page id).</summary>
        public void Show(string id)
        {
            _page = id;
            foreach (var b in _live) if (b != null) Destroy(b.gameObject);
            _live.Clear();
            IList<Item> items;
            string title;
            var page = s_Pages.Find(p => p.id == id);
            if (page == null) { _page = "main"; items = MainItems(); title = "Menu"; }
            else
            {
                items = new List<Item>(page.items());
                items.Add(new Item { label = "‹ Retour", action = () => Show("main") });
                title = page.title;
            }
            _title.text = title;
            _signature = Signature(items);
            for (int i = 0; i < items.Count; i++)
            {
                int col = i % Columns, row = i / Columns;
                float x = (col - (Columns - 1) * 0.5f) * (ButtonW + Gap);
                float y = -0.012f - row * (ButtonH + Gap) - ButtonH * 0.5f;
                var it = items[i];
                // +Z of a poke button is its press side: toward the face, i.e. the panel's -Z.
                var b = VRPokeButton.Create(_buttons, "Btn_" + i, it.label, new Vector3(x, y, -0.004f), new Vector2(ButtonW, ButtonH), 0.008f,
                    it.action != null ? new Color(0.2f, 0.32f, 0.45f) : new Color(0.15f, 0.42f, 0.3f));
                b.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                Label(b.transform, it.label);
                var item = it;
                b.Pressed += (_, __) => Do(item);
                _live.Add(b);
            }
            // Room for every row.
            int rows = (items.Count + Columns - 1) / Columns;
            var bg = _panel.Find("Bg");
            float h = 0.02f + rows * (ButtonH + Gap);
            bg.localScale = new Vector3(bg.localScale.x, h, bg.localScale.z);
            bg.localPosition = new Vector3(0f, 0.012f - h * 0.5f, 0.004f);
            _rebuildAt = Time.unscaledTime + 1f;
        }

        static string Signature(IList<Item> items)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var i in items) sb.Append(i.label).Append('|');
            return sb.ToString();
        }

        void Label(Transform button, string text)
        {
            var go = new GameObject("Label");
            go.layer = button.gameObject.layer;
            go.transform.SetParent(button, false);
            // In front of the cap's face (cap depth 0.008, centred), readable from the press side (+Z of the button).
            go.transform.localPosition = new Vector3(0f, 0f, 0.0055f);
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var tmp = go.AddComponent<TextMeshPro>();
            if (UiFont != null) tmp.font = UiFont;
            tmp.rectTransform.sizeDelta = new Vector2(ButtonW * 0.92f, ButtonH * 0.9f);
            tmp.text = text;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            // Fixed size (shorter for long labels) instead of auto-size: stable and cheap.
            tmp.fontSize = text.Length > 12 ? 0.05f : text.Length > 8 ? 0.06f : 0.075f;
        }

        static void Do(Item it)
        {
            if (it.action != null) it.action();
            else if (it.key != Key.None) KeyInput.Press(it.key);
        }

        void LateUpdate()
        {
            if (_panel == null) { Destroy(gameObject); return; }
            var head = Camera.main != null ? Camera.main.transform : null;
            bool show = ForceVisible || _pinned;
            if (!show && head != null && PlayerLocator.IsVR)
            {
                // Watch check: the panel's face (-Z) toward the eyes, within arm's reach.
                Vector3 toHead = head.position - _panel.position;
                show = toHead.magnitude < 0.75f && Vector3.Dot(-_panel.forward, toHead.normalized) > 0.55f;
            }
            if (show != _shown) SetShown(show);
            // Pages whose items depend on the situation (victim nearby, dialog open) refresh while shown.
            if (_shown && _page != "main" && Time.unscaledTime > _rebuildAt)
            {
                _rebuildAt = Time.unscaledTime + 0.5f;
                var page = s_Pages.Find(p => p.id == _page);
                if (page != null)
                {
                    var now = new List<Item>(page.items());
                    now.Add(new Item { label = "‹ Retour" });
                    if (Signature(now) != _signature) Show(_page);
                }
            }
        }

        void SetShown(bool on)
        {
            _shown = on;
            _panel.gameObject.SetActive(on);
        }

        void OnDestroy()
        {
            if (_map != null) _map.Pressed -= OnButton;
            if (Instance == this) Instance = null;
        }
    }
}
