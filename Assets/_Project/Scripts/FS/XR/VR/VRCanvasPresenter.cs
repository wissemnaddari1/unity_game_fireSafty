using System.Collections.Generic;
using Project.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Project.FS.XR
{
    /// <summary>
    /// VR presentation of the screen-space UI (an overlay canvas is invisible in a headset). In VR every overlay
    /// canvas becomes a world-space sheet: the HUD (subtitles, toasts, first-aid prompts / dialogs, heat warning) a
    /// head-follow sheet that lags behind the gaze; the main menu and demo overlay a diegetic panel standing in front
    /// of the player; report and intro (briefing) panels are moved onto a world panel placed in front of the
    /// player when they appear. HUD widgets the wrist already shows (objective, timer, health, map, key hints) and the
    /// desktop crosshair are hidden. Every uGUI button gets a finger / ray proxy (<see cref="VRUIButtonProxy"/>).
    /// Back on Desktop everything is restored exactly.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class VRCanvasPresenter : MonoBehaviour
    {
        public enum Role { HeadSheet, Diegetic }

        struct Spec { public Role role; public float distance, width, drop; /* follows the head up and down, and comes nearer in front of a wall */ public bool tilt; }

        /// <summary>Canvas name → how it is shown in VR (unknown overlay canvases: head sheet).</summary>
        static readonly Dictionary<string, Spec> s_Specs = new Dictionary<string, Spec>
        {
            { "HUD_Screen", new Spec { role = Role.HeadSheet, distance = 1.5f, width = 1.5f, drop = 0.08f } },
            { "HUD_Guide", new Spec { role = Role.HeadSheet, distance = 1.4f, width = 2.2f, drop = 0.03f, tilt = true } },
            { "HUD_FirstAid", new Spec { role = Role.HeadSheet, distance = 1.45f, width = 1.45f, drop = 0.1f } },
            // Behind the world panel (1.6 m): the damage vignette never covers the report.
            { "HUD_Health", new Spec { role = Role.HeadSheet, distance = 2.4f, width = 2.4f, drop = 0.08f } },
            { "DemoOverlay", new Spec { role = Role.HeadSheet, distance = 1.6f, width = 1.6f, drop = 0.05f } },
            { "MainMenu", new Spec { role = Role.Diegetic, distance = 1.4f, width = 1.8f, drop = 0.2f } },
        };

        /// <summary>Widgets hidden in VR (the wrist panel shows them, or they are desktop-only): no HUD bar floats in the view.</summary>
        public static readonly string[] Hidden = { "Crosshair", "Keys", "Objective", "Timer", "Health", "HealthBar", "Map", "Tooltip" };

        /// <summary>Full-screen effects scaled up so they still fill the view from the sheet.</summary>
        static readonly string[] Overfill = { "DamageVignette" };

        /// <summary>Panels that leave the head sheet for a world panel placed in front of the player when shown.</summary>
        public static readonly string[] WorldPanels = { "Report", "Briefing" };

        const float RefWidth = 1920f, RefHeight = 1080f;

        class Converted
        {
            public Canvas canvas;
            public Spec spec;
            public RenderMode mode;
            public Transform parent;
            public Vector3 pos, scale;
            public Quaternion rot;
            public Vector2 size;
            public CanvasScaler.ScaleMode scaleMode;
            public readonly List<(Transform t, Vector3 scale)> hidden = new List<(Transform, Vector3)>();
            public readonly List<(Transform t, Vector3 scale)> grown = new List<(Transform, Vector3)>();
            public readonly List<(RectTransform t, Transform parent, int index)> moved = new List<(RectTransform, Transform, int)>();
            public GameObject board;
            public Component rayCaster;
            public bool placed;
            public float pitch, near = 1f;
            public float since;
        }

        static VRCanvasPresenter s_Instance;
        readonly Dictionary<Canvas, Converted> _done = new Dictionary<Canvas, Converted>();
        readonly List<Canvas> _scratch = new List<Canvas>();
        Canvas _world;          // the world panel (report, briefing)
        bool _worldWasVisible;
        Transform _worldShown;
        float _nextScan;

        public static VRCanvasPresenter Instance => s_Instance;

        static readonly Dictionary<string, (Pose pose, Object owner)> s_Anchors = new Dictionary<string, (Pose, Object)>();

        /// <summary>
        /// Stands a diegetic canvas at a fixed world pose (the menu board in front of the menu spawn) instead of in
        /// front of wherever the head happens to be while the headset pose settles.
        /// </summary>
        public static void Anchor(string canvasName, Pose pose, Object owner) => s_Anchors[canvasName] = (pose, owner);

        /// <summary>
        /// Back to head-relative, only if <paramref name="owner"/> still owns the anchor: on a scene reload the new
        /// scene's owner anchors before the old one is destroyed.
        /// </summary>
        public static void Unanchor(string canvasName, Object owner)
        {
            if (s_Anchors.TryGetValue(canvasName, out var a) && (a.owner == owner || a.owner == null)) s_Anchors.Remove(canvasName);
        }
        public Canvas WorldPanel => _world;
        public int ConvertedCount => _done.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_Instance != null) return;
            var go = new GameObject("VRCanvasPresenter");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<VRCanvasPresenter>();
            // UI buttons (world panels, wrist menu, phone keys) are physical colliders for the hand ray: never walls for the body.
            int ui = LayerMask.NameToLayer("UI"), player = LayerMask.NameToLayer("Player");
            if (ui >= 0 && player >= 0) Physics.IgnoreLayerCollision(ui, player, true);
        }

        /// <summary>True when the canvas is shown as a world sheet in VR now.</summary>
        public bool IsConverted(Canvas c) => c != null && _done.ContainsKey(c);

        static Transform Head => Camera.main != null ? Camera.main.transform : null;

        void LateUpdate()
        {
            bool vr = PlayerLocator.IsVR && Head != null;
            if (!vr) { if (_done.Count > 0) RestoreAll(); return; }
            if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 0.25f; Scan(); }
            var head = Head;
            foreach (var kv in _done)
            {
                var c = kv.Value;
                if (c.canvas == null) continue;
                if (!c.canvas.gameObject.activeInHierarchy) { c.placed = false; continue; }
                Place(c, head, c.spec.role == Role.HeadSheet);
                // Hidden widgets stay hidden even when their HUD re-enables them.
                foreach (var h in c.hidden) if (h.t != null && h.t.localScale != Vector3.zero) h.t.localScale = Vector3.zero;
            }
            UpdateWorldPanel(head);
        }

        // ------------------------------------------------------------------ conversion

        void Scan()
        {
            _scratch.Clear();
            // The simulator's own overlays (its device panel, our cheat sheet) are for the flat Game view of a desk
            // session: left on the screen, never turned into sheets floating in front of the menu board.
            foreach (var c in FindObjectsByType<Canvas>())
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay
                    && c.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRInteractionSimulator>(true) == null)
                    _scratch.Add(c);
            foreach (var c in _scratch) Convert(c);
            // Buttons of converted canvases (new pages, report buttons...) get proxies.
            foreach (var kv in _done) if (kv.Key != null) VRUIButtonProxy.EnsureFor(kv.Key);
            if (_world != null) VRUIButtonProxy.EnsureFor(_world);
            // Forget destroyed canvases.
            List<Canvas> gone = null;
            foreach (var kv in _done) if (kv.Key == null) (gone ??= new List<Canvas>()).Add(kv.Key);
            if (gone != null) foreach (var g in gone) _done.Remove(g);
            if (_world == null) { _order.Clear(); _worldWasVisible = false; }
        }

        void Convert(Canvas canvas)
        {
            if (_done.ContainsKey(canvas)) return;
            if (!s_Specs.TryGetValue(canvas.name, out var spec)) spec = new Spec { role = Role.HeadSheet, distance = 1.5f, width = 1.4f, drop = 0.05f };
            var rt = (RectTransform)canvas.transform;
            var scaler = canvas.GetComponent<CanvasScaler>();
            var c = new Converted
            {
                canvas = canvas, spec = spec, mode = canvas.renderMode, parent = rt.parent,
                pos = rt.localPosition, rot = rt.localRotation, scale = rt.localScale, size = rt.sizeDelta,
                scaleMode = scaler != null ? scaler.uiScaleMode : CanvasScaler.ScaleMode.ConstantPixelSize,
            };
            canvas.renderMode = RenderMode.WorldSpace;
            if (scaler != null) { scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.dynamicPixelsPerUnit = 10f; }
            canvas.worldCamera = Camera.main;
            rt.sizeDelta = new Vector2(RefWidth, RefHeight);
            rt.localScale = Vector3.one * (spec.width / RefWidth);
            int ui = LayerMask.NameToLayer("UI");
            foreach (var t in canvas.GetComponentsInChildren<Transform>(true))
            {
                if (ui >= 0) t.gameObject.layer = ui;
                if (System.Array.IndexOf(Hidden, t.name) >= 0 && IsHudWidget(t, canvas)) { c.hidden.Add((t, t.localScale)); t.localScale = Vector3.zero; }
                else if (System.Array.IndexOf(Overfill, t.name) >= 0) { c.grown.Add((t, t.localScale)); t.localScale = t.localScale * 3f; }
            }
            if (spec.role == Role.Diegetic) MakeBoard(c);
            foreach (var t in canvas.GetComponentsInChildren<RectTransform>(true))
                if (System.Array.IndexOf(WorldPanels, t.name) >= 0 && t.parent != null && t.parent.GetComponentInParent<Canvas>() == canvas && !IsInside(t, c.moved))
                    MoveToWorld(t, c);
            _done[canvas] = c;
            c.placed = false;
            c.since = Time.unscaledTime;
        }

        /// <summary>Only top-level HUD widgets (direct children of the canvas or its safe area), not a "Timer" inside the report.</summary>
        static bool IsHudWidget(Transform t, Canvas canvas) =>
            t.parent == canvas.transform || (t.parent != null && t.parent.name == "SafeArea" && t.parent.parent == canvas.transform);

        static bool IsInside(Transform t, List<(RectTransform t, Transform parent, int index)> moved)
        {
            foreach (var m in moved) if (m.t != null && t.IsChildOf(m.t)) return true;
            return false;
        }

        readonly Dictionary<Transform, int> _order = new Dictionary<Transform, int>();

        void MoveToWorld(RectTransform panel, Converted from)
        {
            EnsureWorld();
            from.moved.Add((panel, panel.parent, panel.GetSiblingIndex()));
            panel.SetParent(_world.transform, false);
            // Keep the source canvases' draw order, then the order inside a canvas (panels are moved in hierarchy order).
            _order[panel] = from.canvas.sortingOrder * 10000 + (_moveSeq++);
            SortWorld();
        }

        int _moveSeq;
        readonly List<Transform> _kids = new List<Transform>();

        /// <summary>Re-applies the draw order (a HUD may bring its panel to the front with SetAsLastSibling).</summary>
        void SortWorld()
        {
            _kids.Clear();
            foreach (Transform t in _world.transform) _kids.Add(t);
            bool sorted = true;
            for (int i = 1; i < _kids.Count && sorted; i++) sorted = Key(_kids[i - 1]) <= Key(_kids[i]);
            if (sorted) return;
            _kids.Sort((a, b) => Key(a).CompareTo(Key(b)));
            for (int i = 0; i < _kids.Count; i++) _kids[i].SetSiblingIndex(i);
        }

        /// <summary>
        /// A diegetic panel is a board the hand rays land on anywhere (not only on its few buttons): a tracked-device
        /// raycaster and a dark backing behind the page. The rays then end on the board instead of going on to the
        /// wall or to infinity; buttons are still pressed through their proxies (finger, ray + trigger).
        /// </summary>
        static void MakeBoard(Converted c)
        {
            var canvas = c.canvas;
            if (canvas.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>() == null)
                c.rayCaster = canvas.gameObject.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
            var go = new GameObject("VR_Board", typeof(RectTransform), typeof(Image));
            go.layer = canvas.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(canvas.transform, false);
            rt.SetAsFirstSibling();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-40f, -40f); rt.offsetMax = new Vector2(40f, 40f);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.06f, 0.08f, 0.11f, 0.82f);
            img.raycastTarget = true;
            c.board = go;
        }

        int Key(Transform t) => _order.TryGetValue(t, out int k) ? k : 0;

        void EnsureWorld()
        {
            if (_world != null) return;
            var go = new GameObject("VR_WorldPanel", typeof(RectTransform));
            _world = go.AddComponent<Canvas>();
            _world.renderMode = RenderMode.WorldSpace;
            _world.sortingOrder = 60;
            _world.worldCamera = Camera.main;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;
            go.AddComponent<GraphicRaycaster>();
            int ui = LayerMask.NameToLayer("UI");
            if (ui >= 0) go.layer = ui;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(RefWidth, RefHeight);
            rt.localScale = Vector3.one * (WorldWidth / RefWidth);
        }

        /// <summary>Report and briefing sheet: large enough to read its lists from where the player stands (~65° wide, the sheet itself ~50°).</summary>
        const float WorldWidth = 2.15f, WorldDistance = 1.35f;

        // ------------------------------------------------------------------ placement

        static void Place(Converted c, Transform head, bool follow)
        {
            var rt = c.canvas.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            fwd.Normalize();
            if (c.spec.role == Role.Diegetic && s_Anchors.TryGetValue(c.canvas.name, out var anchor))
            {
                rt.SetPositionAndRotation(anchor.pose.position, anchor.pose.rotation);
                c.placed = true;
                return;
            }
            if (c.spec.tilt) { PlaceTilted(c, head, fwd); return; }
            Vector3 want = head.position + fwd * c.spec.distance - Vector3.up * c.spec.drop;
            // A diegetic panel is stood once, in front of the player (re-stood during its first second, while the
            // headset pose settles); a head sheet follows.
            if (!c.placed || (!follow && Time.unscaledTime - c.since < 1f))
            {
                rt.position = want;
                rt.rotation = Quaternion.LookRotation(rt.position - head.position, Vector3.up);
                c.placed = true;
                return;
            }
            if (!follow) return;
            // Lazy follow: the sheet stays put for small head turns, then glides back in front, around the head at its
            // own distance (a straight-line glide could cut through the camera) and always facing the eyes (never
            // seen from behind or edge-on). A teleport or a turn of more than ~100° brings it straight back in front.
            Vector3 cur = rt.position - head.position; cur.y = 0f;
            if (cur.sqrMagnitude < 1e-4f || (rt.position - want).magnitude > c.spec.distance * 1.5f) cur = fwd;
            cur.Normalize();
            float angle = Vector3.Angle(cur, fwd);
            float k = angle > 22f ? 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime) : 1f - Mathf.Exp(-0.6f * Time.unscaledDeltaTime);
            Vector3 dir = Vector3.Slerp(cur, fwd, k);
            rt.position = head.position + dir * c.spec.distance - Vector3.up * c.spec.drop;
            rt.rotation = Quaternion.LookRotation(rt.position - head.position, Vector3.up);
        }

        /// <summary>
        /// The guide sheet: like the others, but it also follows the look up and down (its card stays readable while
        /// looking at the base of a fire) and it comes nearer, at the same apparent size, when a wall is in front.
        /// </summary>
        static void PlaceTilted(Converted c, Transform head, Vector3 fwd)
        {
            var rt = c.canvas.transform;
            float dt = Time.unscaledDeltaTime;
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, head.eulerAngles.x), -30f, 50f);
            Vector3 cur = c.placed ? Vector3.ProjectOnPlane(rt.position - head.position, Vector3.up) : fwd;
            if (cur.sqrMagnitude < 1e-4f || Vector3.Angle(cur, fwd) > 100f) { cur = fwd; c.pitch = pitch; }
            if (!c.placed) c.pitch = pitch;
            cur.Normalize();
            float yawOff = Vector3.Angle(cur, fwd), pitchOff = Mathf.Abs(pitch - c.pitch);
            Vector3 dir = Vector3.Slerp(cur, fwd, 1f - Mathf.Exp(-(yawOff > 14f ? 5f : 1f) * dt));
            c.pitch = Mathf.Lerp(c.pitch, pitch, 1f - Mathf.Exp(-(pitchOff > 9f ? 5f : 1f) * dt));
            Vector3 look = Quaternion.AngleAxis(c.pitch, Vector3.Cross(Vector3.up, dir)) * dir;
            // The card is in the upper middle of the sheet: none of its corners may enter a wall.
            Quaternion face = Quaternion.LookRotation(look, Vector3.up);
            float near = 1f;
            int mask = LayerMask.GetMask("Default", "Environment");
            for (int i = 0; i < 6; i++)
            {
                float x = (i % 3 - 1) * 0.23f * c.spec.width, y = (i < 3 ? 0.28f : 0.1f) * c.spec.width;
                Vector3 to = look * c.spec.distance - Vector3.up * c.spec.drop + face * new Vector3(x, y, 0f);
                float full = to.magnitude;
                if (Physics.Raycast(head.position, to, out var hit, full + 0.08f, mask, QueryTriggerInteraction.Ignore))
                    near = Mathf.Min(near, (hit.distance - 0.08f) / full);
            }
            near = Mathf.Max(near, 0.3f);
            c.near = !c.placed || near < c.near ? near : Mathf.Lerp(c.near, near, 1f - Mathf.Exp(-3f * dt));
            c.placed = true;
            rt.position = head.position + look * (c.spec.distance * c.near) - Vector3.up * (c.spec.drop * c.near);
            rt.rotation = Quaternion.LookRotation(rt.position - head.position, Vector3.up);
            rt.localScale = Vector3.one * (c.spec.width / RefWidth * c.near);
        }

        void UpdateWorldPanel(Transform head)
        {
            if (_world == null) return;
            SortWorld();
            Transform shown = null;
            foreach (Transform t in _world.transform) if (t.gameObject.activeSelf) shown = t; // the last one is on top
            bool visible = shown != null;
            // Another panel (the report after the briefing) comes up where the player is now, not where the first one was.
            if (visible && (!_worldWasVisible || shown != _worldShown))
            {
                // Appears: stand it in front of the player, at eye height, facing them (then it stays there).
                Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                fwd.Normalize();
                // In front of a wall: nearer and smaller, so it looks the same and is not inside the wall.
                float k = 1f;
                if (Physics.Raycast(head.position, fwd, out var wall, WorldDistance + 0.1f, LayerMask.GetMask("Default", "Environment"), QueryTriggerInteraction.Ignore))
                    k = Mathf.Clamp((wall.distance - 0.1f) / WorldDistance, 0.4f, 1f);
                _world.transform.localScale = Vector3.one * (WorldWidth / RefWidth * k);
                _world.transform.position = head.position + (fwd * WorldDistance - Vector3.up * 0.1f) * k;
                _world.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            }
            _worldWasVisible = visible;
            _worldShown = shown;
        }

        // ------------------------------------------------------------------ restore (back to Desktop)

        void RestoreAll()
        {
            foreach (var kv in _done)
            {
                var c = kv.Value;
                if (c.canvas == null) continue;
                foreach (var m in c.moved) if (m.t != null && m.parent != null) { m.t.SetParent(m.parent, false); m.t.SetSiblingIndex(Mathf.Min(m.index, m.parent.childCount - 1)); }
                foreach (var h in c.hidden) if (h.t != null) h.t.localScale = h.scale;
                foreach (var g in c.grown) if (g.t != null) g.t.localScale = g.scale;
                var rt = (RectTransform)c.canvas.transform;
                c.canvas.renderMode = c.mode;
                var scaler = c.canvas.GetComponent<CanvasScaler>();
                if (scaler != null) scaler.uiScaleMode = c.scaleMode;
                rt.localPosition = c.pos; rt.localRotation = c.rot; rt.localScale = c.scale; rt.sizeDelta = c.size;
                VRUIButtonProxy.RemoveFor(c.canvas);
                if (c.board != null) Destroy(c.board);
                if (c.rayCaster != null) Destroy(c.rayCaster);
            }
            _done.Clear();
            if (_world != null) { VRUIButtonProxy.RemoveFor(_world); Destroy(_world.gameObject); _world = null; }
            _order.Clear();
            _worldWasVisible = false;
        }
    }
}
