using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Project.FS.XR
{
    /// <summary>
    /// A uGUI button on a VR world canvas, made pressable like every other VR control: a <see cref="VRPokeButton"/>
    /// that follows the button's rectangle (fingertip from the front, or hand ray + trigger from afar) and invokes the
    /// button's onClick. Disabled while the button is hidden or not interactable.
    /// </summary>
    public sealed class VRUIButtonProxy : MonoBehaviour
    {
        static readonly Dictionary<Button, VRUIButtonProxy> s_ByButton = new Dictionary<Button, VRUIButtonProxy>();
        static Transform s_Root;

        Button _button;
        RectTransform _rect;
        Canvas _canvas;
        BoxCollider _box;
        VRPokeButton _poke;
        bool _lit;
        readonly Vector3[] _corners = new Vector3[4];

        public Button Button => _button;
        public VRPokeButton Poke => _poke;
        public static IReadOnlyDictionary<Button, VRUIButtonProxy> All => s_ByButton;

        /// <summary>Adds a proxy to every button of the canvas that has none yet.</summary>
        public static void EnsureFor(Canvas canvas)
        {
            if (canvas == null) return;
            foreach (var b in canvas.GetComponentsInChildren<Button>(true))
                if (!s_ByButton.TryGetValue(b, out var p) || p == null) Create(b, canvas);
        }

        public static void RemoveFor(Canvas canvas)
        {
            var dead = new List<Button>();
            foreach (var kv in s_ByButton)
                if (kv.Key == null || kv.Value == null || kv.Value._canvas == canvas)
                {
                    if (kv.Value != null) Destroy(kv.Value.gameObject);
                    dead.Add(kv.Key);
                }
            foreach (var b in dead) s_ByButton.Remove(b);
        }

        public static VRUIButtonProxy For(Button b) => b != null && s_ByButton.TryGetValue(b, out var p) ? p : null;

        static void Create(Button b, Canvas canvas)
        {
            if (s_Root == null)
            {
                s_Root = new GameObject("VR_UIProxies").transform;
                Object.DontDestroyOnLoad(s_Root.gameObject);
            }
            var go = new GameObject("Proxy_" + b.name);
            int ui = LayerMask.NameToLayer("UI");
            if (ui >= 0) go.layer = ui;
            go.transform.SetParent(s_Root, false);
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = false;
            box.size = new Vector3(0.1f, 0.05f, 0.02f);
            var proxy = go.AddComponent<VRUIButtonProxy>();
            proxy._button = b; proxy._rect = (RectTransform)b.transform; proxy._canvas = canvas; proxy._box = box;
            proxy._poke = go.AddComponent<VRPokeButton>();
            proxy._poke.Label = b.name;
            proxy._poke.Enabled = () => proxy._button != null && proxy._button.IsActive() && proxy._button.IsInteractable();
            proxy._poke.Pressed += (_, __) => { if (proxy._button != null) proxy._button.onClick.Invoke(); };
            s_ByButton[b] = proxy;
            proxy.Follow();
        }

        void LateUpdate()
        {
            if (_button == null || _canvas == null) { s_ByButton.Remove(_button); Destroy(gameObject); return; }
            Follow();
            // Ray hover highlight (the uGUI button's own highlighted colour), as with the XR UI module.
            bool lit = _box.enabled && _poke.Hovered && _button.IsInteractable();
            if (lit != _lit && _button.targetGraphic != null)
            {
                _lit = lit;
                _button.targetGraphic.CrossFadeColor(lit ? _button.colors.highlightedColor : _button.colors.normalColor, 0.08f, true, true);
            }
        }

        /// <summary>Sits on the button's rectangle, its +Z (press side) toward the viewer.</summary>
        void Follow()
        {
            bool on = _button.IsActive() && _canvas.renderMode == RenderMode.WorldSpace && _rect.lossyScale.x > 1e-6f;
            if (_box.enabled != on) _box.enabled = on;
            if (!on) return;
            _rect.GetWorldCorners(_corners); // bl, tl, tr, br
            Vector3 c = (_corners[0] + _corners[2]) * 0.5f;
            float w = Vector3.Distance(_corners[0], _corners[3]), h = Vector3.Distance(_corners[0], _corners[1]);
            // A canvas is seen along its +Z: the face toward the viewer is -Z, so the proxy turns round.
            transform.SetPositionAndRotation(c, _rect.rotation * Quaternion.Euler(0f, 180f, 0f));
            _box.size = new Vector3(Mathf.Max(0.01f, w), Mathf.Max(0.01f, h), 0.02f);
            _box.center = new Vector3(0f, 0f, -0.01f); // front face flush with the button, depth behind it
        }

        void OnDestroy()
        {
            if (_button != null && s_ByButton.TryGetValue(_button, out var p) && p == this) s_ByButton.Remove(_button);
        }
    }
}
