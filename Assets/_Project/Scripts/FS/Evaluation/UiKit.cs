using Project.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// Tiny runtime UI kit (uGUI + TextMeshPro) used by the HUD, wrist menu and report screen so the
    /// interface is built from code (no fragile prefab wiring). Inter font with Noto Arabic fallback;
    /// Arabic text arrives pre-shaped from Loc and is right-aligned.
    /// </summary>
    public static class UiKit
    {
        public static readonly Color Panel = new Color(0.05f, 0.08f, 0.12f, 0.82f);
        public static readonly Color PanelLight = new Color(0.1f, 0.15f, 0.22f, 0.9f);
        public static readonly Color Accent = new Color(0.1f, 0.75f, 0.95f, 1f);
        public static readonly Color Good = new Color(0.2f, 0.85f, 0.4f, 1f);
        public static readonly Color Warn = new Color(1f, 0.75f, 0.15f, 1f);
        public static readonly Color Bad = new Color(1f, 0.3f, 0.25f, 1f);

        static TMP_FontAsset s_Font, s_Bold;

        public static TMP_FontAsset Font => s_Font != null ? s_Font : (s_Font = Resources.Load<TMP_FontAsset>("Fonts/TMP_Inter_Medium"));
        public static TMP_FontAsset Bold => s_Bold != null ? s_Bold : (s_Bold = Resources.Load<TMP_FontAsset>("Fonts/TMP_Inter_Bold"));

        public static Canvas Canvas(string name, bool worldSpace, int sortingOrder = 10)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var c = go.AddComponent<Canvas>();
            c.renderMode = worldSpace ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            if (!worldSpace)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
            }
            else scaler.dynamicPixelsPerUnit = 10f;
            go.AddComponent<GraphicRaycaster>();
            if (!worldSpace) EnsureEventSystem();
            return c;
        }

        /// <summary>5 % safe-area margin: every screen HUD element is parented under this (never clipped by the
        /// window edge, a TV overscan or a notch).</summary>
        public const float SafeMargin = 0.05f;

        public static RectTransform SafeRoot(Canvas canvas) =>
            Rect(canvas.transform, "SafeArea", new Vector2(SafeMargin, SafeMargin), new Vector2(1f - SafeMargin, 1f - SafeMargin), Vector2.zero, Vector2.zero);

        /// <summary>uGUI buttons need an EventSystem; game scenes are built without one.</summary>
        public static void EnsureEventSystem()
        {
            if (UnityEngine.EventSystems.EventSystem.current != null || Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem));
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }

        static Sprite s_Round;

        /// <summary>White rounded rectangle, 9-sliced (cards, chips, key caps). Tinted by Image.color.</summary>
        public static Sprite Rounded
        {
            get
            {
                if (s_Round != null) return s_Round;
                const int N = 64; const float R = 24f;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "UiRounded" };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float dx = Mathf.Max(0f, Mathf.Max(R - (x + 0.5f), x + 0.5f - (N - R)));
                        float dy = Mathf.Max(0f, Mathf.Max(R - (y + 0.5f), y + 0.5f - (N - R)));
                        float a = Mathf.Clamp01(R - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                        px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                s_Round = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R));
                return s_Round;
            }
        }

        static Sprite s_Chevron, s_Arrow;

        /// <summary>White "^" (floor trail), pointing up.</summary>
        public static Sprite Chevron => s_Chevron != null ? s_Chevron : (s_Chevron = Shape("UiChevron", (x, y) =>
        {
            float v = 0.78f - Mathf.Abs(x - 0.5f) * 1.1f - y;              // height under the top edge of the V
            return Mathf.Min(Mathf.Min(v, 0.26f - v), 0.42f - Mathf.Abs(x - 0.5f));
        }));

        /// <summary>White direction arrow, pointing up.</summary>
        public static Sprite Arrow => s_Arrow != null ? s_Arrow : (s_Arrow = Shape("UiArrow", (x, y) =>
        {
            float ax = Mathf.Abs(x - 0.5f);
            float tip = Mathf.Min((0.97f - y) * 0.85f - ax, y - 0.48f);      // head
            float stem = Mathf.Min(Mathf.Min(0.13f - ax, y - 0.04f), 0.5f - y);
            return Mathf.Max(tip, stem);
        }));

        /// <summary>Sprite of the points where <paramref name="inside"/> is positive (0..1 square), soft edge.</summary>
        static Sprite Shape(string name, System.Func<float, float, float> inside)
        {
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = name };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(inside((x + 0.5f) / N, (y + 0.5f) / N) * N * 0.7f + 0.5f) * 255f));
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N, 0, SpriteMeshType.FullRect);
        }

        /// <summary>Gives a box rounded corners of about <paramref name="radius"/> px.</summary>
        public static Image Round(Image img, float radius = 18f)
        {
            img.sprite = Rounded;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 24f / Mathf.Max(1f, radius);
            return img;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
            return rt;
        }

        public static Image Box(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var rt = Rect(parent, name, anchorMin, anchorMax, offsetMin, offsetMax);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static TextMeshProUGUI Text(Transform parent, string name, float size, TextAlignmentOptions align, Color color, bool bold = false)
        {
            var rt = Rect(parent, name, Vector2.zero, Vector2.one, new Vector2(12f, 8f), new Vector2(-12f, -8f));
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = bold ? Bold : Font;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            t.richText = true;
            return t;
        }

        public static Button Button(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, System.Action onClick, Color? color = null)
        {
            var img = Box(parent, name, anchorMin, anchorMax, Vector2.zero, Vector2.zero, color ?? Accent);
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.85f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            b.colors = colors;
            b.onClick.AddListener(() => onClick());
            Color bg = color ?? Accent;
            bool darkBg = bg.r * 0.3f + bg.g * 0.59f + bg.b * 0.11f < 0.45f;
            var t = Text(img.transform, "Label", 26f, TextAlignmentOptions.Center, darkBg ? Color.white : new Color(0.03f, 0.05f, 0.08f), true);
            t.text = label;
            return b;
        }

        /// <summary>Applies the current language direction to a text (Arabic right-aligned).</summary>
        public static void Dir(TextMeshProUGUI t, TextAlignmentOptions ltr)
        {
            if (t == null) return;
            if (!Loc.IsRtl) { t.alignment = ltr; return; }
            switch (ltr)
            {
                case TextAlignmentOptions.TopLeft: t.alignment = TextAlignmentOptions.TopRight; break;
                case TextAlignmentOptions.Left: t.alignment = TextAlignmentOptions.Right; break;
                case TextAlignmentOptions.BottomLeft: t.alignment = TextAlignmentOptions.BottomRight; break;
                default: t.alignment = ltr; break;
            }
        }

        /// <summary>Scenario text in the current language (Arabic shaped).</summary>
        public static string Pick(string fr, string en, string ar)
        {
            switch (Loc.Current)
            {
                case Lang.EN: return string.IsNullOrEmpty(en) ? fr : en;
                case Lang.AR: return string.IsNullOrEmpty(ar) ? (string.IsNullOrEmpty(fr) ? en : fr) : ArabicShaper.Shape(ar);
                default: return string.IsNullOrEmpty(fr) ? en : fr;
            }
        }
    }
}
