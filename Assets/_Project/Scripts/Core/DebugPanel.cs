using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Project.Core
{
    /// <summary>
    /// Base for the per-task debug panels (FS-T1..FS-T4, ST1..ST4). Toggle with its key (F1..F8).
    /// Text is rebuilt 4x per second into a reused StringBuilder; hidden panels cost nothing.
    /// </summary>
    public abstract class DebugPanel : MonoBehaviour
    {
        [SerializeField] string taskCode = "FS-T1";
        [SerializeField] string title = "Debug";
        [SerializeField] Key toggleKey = Key.F1;
        [SerializeField] bool visible;

        static readonly List<DebugPanel> s_All = new List<DebugPanel>(8);
        public static IReadOnlyList<DebugPanel> All => s_All;

        readonly StringBuilder _sb = new StringBuilder(1024);
        string _text;
        string _header;
        float _nextRefresh;
        GUIStyle _box;
        GUIStyle _label;

        public string TaskCode => taskCode;
        public string Title => title;
        public bool Visible { get => visible; set => visible = value; }

        protected virtual void OnEnable() { if (!s_All.Contains(this)) s_All.Add(this); }
        protected virtual void OnDisable() { s_All.Remove(this); }

        protected virtual void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && toggleKey != Key.None && kb[toggleKey].wasPressedThisFrame) visible = !visible;
            if (!visible || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.25f;
            _sb.Clear();
            BuildText(_sb);
            _text = _sb.ToString();
        }

        protected abstract void BuildText(StringBuilder sb);

        void OnGUI()
        {
            if (!visible || _text == null) return;
            if (_box == null)
            {
                _box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 14, fontStyle = FontStyle.Bold };
                _label = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true, wordWrap = true };
                _label.normal.textColor = new Color(0.92f, 0.95f, 1f);
            }
            int slot = s_All.IndexOf(this);
            const float w = 360f, h = 300f, pad = 10f;
            float x = pad + (slot % 2) * (w + pad);
            float y = pad + (slot / 2) * (h + pad);
            GUI.color = new Color(1f, 1f, 1f, 0.92f);
            if (_header == null) _header = taskCode + "  " + title;
            GUI.Box(new Rect(x, y, w, h), _header, _box);
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 8f, y + 24f, w - 16f, h - 30f), _text, _label);
        }
    }
}
