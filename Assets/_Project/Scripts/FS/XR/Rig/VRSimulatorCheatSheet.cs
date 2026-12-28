using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Project.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Project.FS.XR
{
    /// <summary>
    /// In-game cheat sheet for the simulator (Game view, top left; hidden until F12), written from the simulator's
    /// own input actions at runtime (their display strings follow the keyboard layout: AZERTY shows Z Q S D), plus the
    /// game's VR controls and one-hand assists.
    /// </summary>
    public sealed class VRSimulatorCheatSheet : MonoBehaviour
    {
        public static VRSimulatorCheatSheet Instance { get; private set; }
        public static bool Shown { get; set; }

        readonly Dictionary<string, string> _keys = new Dictionary<string, string>();
        Canvas _canvas;
        TextMeshProUGUI _text;

        public string Text => _text != null ? _text.text : "";
        public IReadOnlyDictionary<string, string> Bindings => _keys;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; Shown = false; }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>The simulator's own strip in the same corner (R / L, Trig, Grip...): not wanted on the picture.</summary>
        const string InputStrip = "SelectedInputFeedbackPanel";
        bool _stripHidden;

        void HideInputStrip()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == InputStrip) { t.gameObject.SetActive(false); _stripHidden = true; }
        }

        void Start()
        {
            HideInputStrip();
            Collect();
            CollectEnabled();
            Build();
        }

        /// <summary>Every input action the simulator's components reference, by action name → bound keys.</summary>
        void Collect()
        {
            _keys.Clear();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var mb in GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                for (var t = mb.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                    foreach (var f in t.GetFields(all | BindingFlags.DeclaredOnly))
                    {
                        if (f.FieldType == typeof(InputActionAsset))
                        {
                            var asset = f.GetValue(mb) as InputActionAsset;
                            if (asset != null)
                                foreach (var map in asset.actionMaps)
                                    foreach (var act in map.actions) Add(act);
                            continue;
                        }
                        InputAction a = null;
                        if (f.FieldType == typeof(InputActionReference)) a = (f.GetValue(mb) as InputActionReference)?.action;
                        else if (f.FieldType == typeof(InputActionProperty)) a = ((InputActionProperty)f.GetValue(mb)).action;
                        if (a != null) Add(a);
                    }
            }
        }

        /// <summary>Also every enabled action of the simulator's own action assets (they live in its settings, not in fields).</summary>
        void CollectEnabled()
        {
            foreach (var a in InputSystem.ListEnabledActions())
            {
                var asset = a.actionMap != null ? a.actionMap.asset : null;
                string n = asset != null ? asset.name : "";
                if (n.Contains("Simulator") || n.Contains("Interaction Controller") || n.Contains("Device Simulator")) Add(a);
            }
        }

        void Add(InputAction a)
        {
            if (a == null || _keys.ContainsKey(a.name)) return;
            string s = a.GetBindingDisplayString();
            if (!string.IsNullOrEmpty(s)) _keys[a.name] = s;
        }

        string K(string action, string fallback)
        {
            return _keys.TryGetValue(action, out var s) ? s : fallback;
        }

        public string Compose()
        {
            var sb = new StringBuilder(900);
            sb.Append("<b>SIMULATEUR VR</b>  <color=#8FA3B8>(F12 masquer)</color>\n");
            sb.Append("<color=#5BC8F0>Corps</color>  déplacer ").Append(K("X Translate", "A/D")).Append(" · ").Append(K("Z Translate", "S/W"))
              .Append("   courir ").Append(K("Run", "Maj"))
              .Append("   monter/descendre ").Append(K("Y Translate", "Q/E")).Append(" (limité)\n");
            sb.Append("regarder : ").Append(K("Toggle Mouse", "clic droit")).Append(" + souris   réinitialiser ").Append(K("Reset", "R")).Append('\n');
            sb.Append("<color=#5BC8F0>Mains</color>  gauche ").Append(K("Select Left Hand", "T")).Append("   droite ").Append(K("Select Right Hand", "Y"))
              .Append("   (bascule ; les deux ensemble = 2 mains ; même touche = retour au corps)\n");
            sb.Append("main choisie : la souris la déplace et la vise, molette = plus près / plus loin ; ")
              .Append(K("X Translate", "A/D")).Append(" ").Append(K("Z Translate", "S/W")).Append(" marchent toujours\n");
            sb.Append("<color=#5BC8F0>Boutons</color>  grip ").Append(K("Grip Latch", "G")).Append(" saisir / lâcher (reste tenu)   gâchette ").Append(K("Trigger Hold", "F")).Append(" (maintenir)\n");
            sb.Append("A/X ").Append(K("A/X Button", "1")).Append("   B/Y ").Append(K("B/Y Button", "2")).Append("   menu poignet ").Append(K("Menu Button", "M"))
              .Append("   joystick ").Append(K("Axis 2D", "I/J/K/L")).Append('\n');
            var hands = VRSimulatorHands.Instance;
            string sel = hands == null ? "?" : hands.LeftSelected && hands.RightSelected ? "les deux" : hands.LeftSelected ? "GAUCHE" : hands.RightSelected ? "DROITE" : "corps";
            sb.Append("<color=#7CE38B>Active : ").Append(sel);
            if (hands != null) sb.Append("   tient : G ").Append(hands.GripLatched(Handedness.Left) ? "oui" : "non").Append(" · D ").Append(hands.GripLatched(Handedness.Right) ? "oui" : "non");
            sb.Append("   aide une main (").Append(K("One Hand Assist", "U")).Append(") ").Append(VRAssist.OneHand ? "ON" : "OFF").Append("</color>\n");
            sb.Append("<color=#F0B43C>Le plus simple : aucune main choisie</color>\n");
            sb.Append("• regarder l'objet + ").Append(K("Grip Latch", "G")).Append(" = prendre, appuyer, ouvrir (point sur l'objet visé)\n");
            sb.Append("• extincteur en main : ").Append(K("A/X Button", "1")).Append(" = goupille, regarder le feu + ").Append(K("Trigger Hold", "F")).Append(" maintenu = projeter\n");
            sb.Append("<color=#F0B43C>Avec une main choisie</color>\n");
            sb.Append("• viser + gâchette = cliquer (boutons, déclencheur, porte)\n");
            sb.Append("• collègue : viser + gâchette ou B/Y → menu, touches 1 / 2 / 3\n");
            sb.Append("• extincteur : grip pour saisir, autre main sur l'anneau ou A/X = goupille, gâchette = levier\n");
            sb.Append("• couverture : une main par coin (aide : A/X = 2e coin)\n");
            sb.Append("• téléphone : menu poignet › Secours › Téléphone en main\n");
            sb.Append("• F11 debug extincteur   F1-F10 panneaux");
            return sb.ToString();
        }

        void Build()
        {
            var go = new GameObject("SimulatorCheatSheet", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 400;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            var box = new GameObject("Box", typeof(RectTransform));
            box.transform.SetParent(go.transform, false);
            var r = (RectTransform)box.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(16f, -16f);
            r.sizeDelta = new Vector2(780f, 470f);
            var img = box.AddComponent<Image>();
            img.color = new Color(0.03f, 0.05f, 0.08f, 0.8f);
            img.raycastTarget = false;
            var t = new GameObject("Text", typeof(RectTransform));
            t.transform.SetParent(box.transform, false);
            var tr = (RectTransform)t.transform;
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(14f, 10f); tr.offsetMax = new Vector2(-14f, -10f);
            _text = t.AddComponent<TextMeshProUGUI>();
            var font = Resources.Load<TMP_FontAsset>("Fonts/TMP_Inter_Medium");
            if (font != null) _text.font = font;
            _text.fontSize = 19f;
            _text.richText = true;
            _text.raycastTarget = false;
            _text.color = Color.white;
            _text.text = Compose();
            FitBox();
            _canvas.enabled = Shown;
        }

        /// <summary>The dark box is as tall as its text (long lines wrap, key names differ per keyboard).</summary>
        void FitBox()
        {
            var box = (RectTransform)_text.transform.parent;
            box.sizeDelta = new Vector2(box.sizeDelta.x, _text.preferredHeight + 20f);
        }

        float _retry;

        void Update()
        {
            // The simulator enables its actions in its own OnEnable / first frames: refresh until they are known.
            // Refreshed twice a second: the active hand, what each holds and the assist state change while playing.
            if (_text != null && (_retry -= Time.unscaledDeltaTime) <= 0f)
            {
                _retry = 0.5f;
                if (!_keys.ContainsKey("Select Left Hand") || !_keys.ContainsKey("Cycle Devices")) { Collect(); CollectEnabled(); }
                _text.text = Compose();
                FitBox();
            }
            if (!_stripHidden) HideInputStrip();
            if (KeyInput.Down(Key.F12)) Shown = !Shown;
            if (_canvas != null && _canvas.enabled != Shown) _canvas.enabled = Shown;
        }
    }
}
