using System.Text;
using Project.Core;
using Project.Fire;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Project.FS.XR
{
    /// <summary>
    /// Extinguisher debug overlay (F11, or wrist menu › Debug › F11): for the held extinguisher (else the nearest one)
    /// — held, pin pulled, lever pressed, jet, nozzle aim target, fire class, extinguisher type, distance — and every
    /// PASS condition live, green when met / red when not, plus the attempt's PASS flags so far. VR: a small sheet
    /// fixed low in the view; desktop: a screen box.
    /// </summary>
    public sealed class ExtinguisherDebugOverlay : MonoBehaviour
    {
        public static bool Shown { get; set; }
        public static ExtinguisherDebugOverlay Instance { get; private set; }

        readonly StringBuilder _sb = new StringBuilder(512);
        TextMeshPro _vrText;
        Transform _vrRoot;
        Transform _vrBack;
        float _refresh;
        string _text = "";
        GUIStyle _style;

        public string Text => _text;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Shown = false; Instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("ExtinguisherDebugOverlay");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ExtinguisherDebugOverlay>();
        }

        void Update()
        {
            if (KeyInput.Down(Key.F11)) Shown = !Shown;
            bool vr = Shown && PlayerLocator.IsVR && PlayerLocator.Head != null;
            if (!Shown) { if (_vrRoot != null && _vrRoot.gameObject.activeSelf) _vrRoot.gameObject.SetActive(false); return; }
            if ((_refresh -= Time.unscaledDeltaTime) <= 0f)
            {
                _refresh = 0.1f;
                _sb.Clear();
                Build(_sb, Pick());
                BuildTools(_sb);
                _text = _sb.ToString();
                if (_vrText != null) { _vrText.text = _text; FitBack(); }
            }
            if (vr) ShowVR(); else if (_vrRoot != null && _vrRoot.gameObject.activeSelf) _vrRoot.gameObject.SetActive(false);
        }

        static Extinguisher Pick()
        {
            Extinguisher best = null; float bd = float.MaxValue;
            var p = PlayerLocator.Head != null ? PlayerLocator.Head.position : Vector3.zero;
            foreach (var e in FindObjectsByType<Extinguisher>())
            {
                if (e.IsHeld) return e;
                float d = (e.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        static void Dot(StringBuilder sb, bool ok, string label) =>
            sb.Append(ok ? "<color=#5EE07A>● </color>" : "<color=#FF5A4A>● </color>").Append(label).Append('\n');

        /// <summary>The overlay text for an extinguisher (also used by tests).</summary>
        public static void Build(StringBuilder sb, Extinguisher e)
        {
            sb.Append("<b>EXTINCTEUR (F11)</b>\n");
            if (e == null) { sb.Append("aucun"); return; }
            var def = e.Definition;
            sb.Append(e.DisplayName).Append(" — ").Append(e.Agent).Append(def != null ? "  classes " + Classes(def) : "").Append('\n');
            Dot(sb, e.IsHeld, "tenu" + (e.Holder != null ? " (" + InteractionNames.Of(e.Holder.Kind) + ")" : ""));
            Dot(sb, e.PinPulled, "goupille retirée");
            Dot(sb, e.LeverPressed, "levier pressé");
            Dot(sb, e.IsDischarging, "jet" + (e.IsDischarging ? (e.JetVfxPlaying ? " · VFX" : " · pas de VFX") + (e.JetAudioPlaying ? " · son" : " · pas de son") : ""));
            bool buzz = XRInteractableBridge.LastHapticTime >= 0f && Time.time - XRInteractableBridge.LastHapticTime < 0.3f;
            Dot(sb, buzz, "vibration" + (buzz ? " main " + (XRInteractableBridge.LastHapticHand == Handedness.Left ? "gauche" : "droite") : ""));
            Dot(sb, e.Charge01 > 0f, "charge " + Mathf.RoundToInt(e.Charge01 * 100f) + " %  pression " + Mathf.RoundToInt(e.Pressure01 * 100f) + " %");
            var nz = e.Nozzle;
            if (nz != null)
            {
                string aim = "-";
                if (Physics.Raycast(nz.position, nz.forward, out var hit, 12f, ~0, QueryTriggerInteraction.Ignore)) aim = hit.collider.name + " " + hit.distance.ToString("0.0") + " m";
                sb.Append("visée buse: ").Append(aim).Append('\n');
            }
            var fs = FireSystem.Instance;
            int near = fs != null && nz != null ? fs.NearestBurningNode(nz.position, 10f) : -1;
            float dist = e.HasTarget ? e.TargetDistance : near >= 0 ? Flat(fs.Sim.Position(near) - nz.position) : -1f;
            sb.Append("feu: ").Append(e.HasTarget ? "classe " + e.TargetFireClass + " (touché)" : near >= 0 ? "classe " + fs.ClassOf(near) : "aucun")
              .Append("   distance: ").Append(dist >= 0f ? dist.ToString("0.0") + " m" : "-").Append('\n');
            var pass = e.Pass;
            sb.Append("<b>PASS</b>\n");
            Dot(sb, e.PinPulled && !pass.SqueezedWithPinIn, "P  goupille avant le levier");
            Dot(sb, e.HasTarget && e.TargetAimHeight01 <= pass.BaseAimThreshold, "A  visée base des flammes" + (e.HasTarget ? " (h " + e.TargetAimHeight01.ToString("0.00") + ")" : ""));
            Dot(sb, e.IsDischarging, "S  levier pressé, jet");
            Dot(sb, pass.SweepReversals >= 2, "S  balayage (" + pass.SweepReversals + " allers-retours)");
            bool inRange = dist >= pass.MinSafeDistance && dist <= pass.MaxEffectiveDistance;
            Dot(sb, inRange, "distance " + pass.MinSafeDistance.ToString("0.#") + "–" + pass.MaxEffectiveDistance.ToString("0.#") + " m");
            sb.Append("tentative: ").Append(pass.Flags).Append("  score ").Append(pass.Score);
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        const float ToolRange = 6f;

        static T Nearest<T>(Vector3 p) where T : Component
        {
            T best = null; float bd = ToolRange * ToolRange;
            foreach (var t in FindObjectsByType<T>())
            {
                if (t is InteractableBehaviour ib && ib.IsHeld) return t;
                float d = (t.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = t; }
            }
            return best;
        }

        static string By(InteractableBehaviour ib) =>
            ib.IsHeld && ib.Holder != null ? " (" + InteractionNames.Of(ib.Holder.Kind) + ")" : ib.IsHovered ? " (visé)" : "";

        /// <summary>The other fire / first-aid tools within reach (or held): blanket, call point, door, kit, AED.</summary>
        public static void BuildTools(StringBuilder sb)
        {
            var p = PlayerLocator.Head != null ? PlayerLocator.Head.position : Vector3.zero;
            sb.Append("\n<b>OUTILS</b>  (≤ ").Append(ToolRange.ToString("0")).Append(" m ou tenus)\n");
            var bl = Nearest<FireBlanket>(p);
            if (bl != null)
            {
                var grab = bl.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
                int hands = grab != null ? grab.interactorsSelecting.Count : (bl.IsHeld ? 1 : 0);
                var grips = bl.GetComponent<VRCornerGrips>();
                Dot(sb, bl.IsHeld, "couverture tenue" + By(bl) + (hands > 0 ? " · " + hands + " main(s)" : "") + (grips != null && grips.Spread ? " · dépliée en grand" : ""));
                Dot(sb, bl.IsDeployed, "couverture dépliée");
                Dot(sb, bl.IsSmothering, "couverture étouffe le feu");
            }
            var cp = Nearest<CallPoint>(p);
            if (cp != null) Dot(sb, cp.Activated, "déclencheur manuel activé" + By(cp));
            var door = Nearest<FireDoor>(p);
            if (door != null)
            {
                Dot(sb, door.DriverHand != null, "porte : poignée tenue" + (door.DriverHand != null ? " (" + InteractionNames.Of(door.DriverHand.Kind) + ")" : ""));
                Dot(sb, door.IsOpen, "porte ouverte " + Mathf.RoundToInt(door.OpenAmount01 * 100f) + " %");
                Dot(sb, door.CheckedRecently, "chaleur vérifiée" + (door.LastCheckedTemperature >= 0f ? " " + door.LastCheckedTemperature.ToString("0") + " °C" : ""));
            }
            var kit = Nearest<EquipmentCase>(p);
            if (kit != null)
            {
                Dot(sb, kit.IsHeld, "trousse tenue" + By(kit));
                Dot(sb, kit.IsOpen, "trousse ouverte");
            }
            IDebugState other = null; float od = ToolRange * ToolRange;
            foreach (var mb in FindObjectsByType<MonoBehaviour>())
                if (mb is IDebugState ds)
                {
                    float d = (mb.transform.position - p).sqrMagnitude;
                    if (mb is InteractableBehaviour ib && ib.IsHeld) d = 0f;
                    if (d < od) { od = d; other = ds; }
                }
            if (other != null)
                foreach (var (ok, label) in other.DebugLines) Dot(sb, ok, other.DebugTitle + " : " + label);
        }

        static string Classes(EquipmentDefinition def)
        {
            var sb = new StringBuilder(8);
            foreach (FireClass c in System.Enum.GetValues(typeof(FireClass)))
                if (ExtinguishRules.Evaluate(def.agent, c, true, false, false).Outcome == AgentOutcome.Effective) sb.Append(c);
            return sb.Length > 0 ? sb.ToString() : "-";
        }

        void ShowVR()
        {
            var head = PlayerLocator.Head;
            if (_vrRoot == null)
            {
                _vrRoot = new GameObject("ExtDebug_VR").transform;
                var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(back.GetComponent<Collider>());
                back.name = "Back";
                _vrBack = back.transform;
                back.transform.SetParent(_vrRoot, false);
                back.transform.localPosition = new Vector3(0f, 0f, 0.002f);
                back.transform.localScale = new Vector3(0.3f, 0.36f, 1f);
                back.GetComponent<Renderer>().sharedMaterial = RuntimeMaterials.Glow(new Color(0.02f, 0.03f, 0.05f));
                var t = new GameObject("Text");
                t.transform.SetParent(_vrRoot, false);
                _vrText = t.AddComponent<TextMeshPro>();
                _vrText.rectTransform.sizeDelta = new Vector2(0.28f, 0.34f);
                _vrText.enableAutoSizing = true; // the tools block varies: always fits the sheet
                _vrText.fontSizeMin = 0.045f;
                _vrText.fontSizeMax = 0.07f;
                _vrText.alignment = TextAlignmentOptions.TopLeft;
                _vrText.color = Color.white;
                _vrText.richText = true;
                _vrText.text = _text;
                FitBack();
            }
            if (_vrRoot.parent != head) _vrRoot.SetParent(head, false);
            if (!_vrRoot.gameObject.activeSelf) _vrRoot.gameObject.SetActive(true);
            // Low right of the view, square to the eyes (read from -Z, like every TextMeshPro).
            _vrRoot.localPosition = new Vector3(0.24f, -0.1f, 0.62f);
            _vrRoot.localRotation = Quaternion.Euler(12f, 16f, 0f);
        }

        /// <summary>The dark sheet behind the VR text hugs the text (no empty black block).</summary>
        void FitBack()
        {
            if (_vrText == null || _vrBack == null) return;
            _vrText.ForceMeshUpdate();
            var b = _vrText.textBounds;
            if (b.size.x <= 0f || b.size.y <= 0f) return;
            _vrBack.localPosition = new Vector3(b.center.x, b.center.y, 0.002f);
            _vrBack.localScale = new Vector3(b.size.x + 0.02f, b.size.y + 0.02f, 1f);
        }

        void OnGUI()
        {
            if (!Shown || PlayerLocator.IsVR) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.box) { richText = true, alignment = TextAnchor.UpperLeft, fontSize = 14, wordWrap = true };
            GUI.Box(new Rect(Screen.width - 430, 120, 410, 520), _text, _style);
        }
    }
}
