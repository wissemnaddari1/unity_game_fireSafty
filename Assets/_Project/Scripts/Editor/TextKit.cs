using System.Collections.Generic;
using Project.Core;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Project.EditorTools
{
    /// <summary>
    /// TextMeshPro font assets (Inter for Latin, Noto Sans Arabic as fallback) created from the OFL fonts
    /// and pre-populated so labels, signage and UI render in FR / EN / AR without manual setup; plus a
    /// helper that places 3D labels on equipment and signs.
    /// </summary>
    public static class TextKit
    {
        public const string Dir = "Assets/_Project/Art/Generated/Fonts";
        public const string ResourcesDir = "Assets/_Project/Resources/Fonts";
        const string LatinChars =
            " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
            "ÀÂÄÇÉÈÊËÎÏÔÖÙÛÜŸàâäçéèêëîïôöùûüÿœŒ«»°±²³µ€£•…–—‘’“”·×→←↑↓✓✗▲▼■□●○";

        static TMP_FontAsset s_Latin, s_LatinBold, s_Arabic, s_Noto;

        public static TMP_FontAsset Latin { get { Ensure(); return s_Latin; } }
        public static TMP_FontAsset LatinBold { get { Ensure(); return s_LatinBold; } }

        [MenuItem("Tools/Setup/3. Build Font Assets (FR/EN/AR)", priority = 3)]
        public static void BuildFonts()
        {
            s_Latin = s_LatinBold = s_Arabic = null;
            Ensure(true);
            Debug.Log("[Fonts] TMP font assets ready: Inter Medium / Bold + Noto Sans Arabic fallback.");
        }

        static void Ensure(bool rebuild = false)
        {
            if (!rebuild && s_Latin != null && s_LatinBold != null && s_Noto != null) return;
            var ar = new System.Text.StringBuilder();
            for (char c = 'ﹰ'; c <= 'ﻼ'; c++) ar.Append(c);
            for (char c = 'ء'; c <= 'ي'; c++) ar.Append(c);
            ar.Append("0123456789 .,:()-%");
            s_Arabic = Make("Assets/_Project/Art/Fonts/Noto/NotoSansArabic-Bold.ttf", "TMP_NotoArabic_Bold", ar.ToString(), rebuild);
            s_Latin = Make("Assets/_Project/Art/Fonts/Inter/Inter-Medium.ttf", "TMP_Inter_Medium", LatinChars, rebuild);
            s_LatinBold = Make("Assets/_Project/Art/Fonts/Inter/Inter-Bold.ttf", "TMP_Inter_Bold", LatinChars, rebuild);
            NoPairSpacing(s_Arabic);
            // Fallback chain on every font asset: Noto Sans (wide Latin / symbols coverage), then Noto Sans Arabic.
            s_Noto = Make("Assets/_Project/Art/Fonts/Noto/NotoSans-Bold.ttf", "TMP_NotoSans_Bold", LatinChars, rebuild);
            foreach (var fa in new[] { s_Latin, s_LatinBold, s_Noto, s_Arabic })
            {
                if (fa == null) continue;
                var chain = new List<TMP_FontAsset>();
                foreach (var fb in new[] { s_Noto, s_Arabic }) if (fb != null && fb != fa) chain.Add(fb);
                fa.fallbackFontAssetTable = chain;
                EditorUtility.SetDirty(fa);
            }
            ConfigureTmpSettings();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// The Arabic font's pair spacing is meant for right-to-left layout. Our Arabic is shaped into visual order and laid
        /// out left to right, so it pushed letters (ra, mostly) on top of their neighbour: off for that font.
        /// </summary>
        static bool NoPairSpacing(TMP_FontAsset arabic)
        {
            if (arabic == null) return false;
            var pairs = arabic.fontFeatureTable.glyphPairAdjustmentRecords;
            if (!arabic.getFontFeatures && pairs.Count == 0) return false;
            arabic.getFontFeatures = false;
            pairs.Clear();
            arabic.ReadFontAssetDefinition();
            EditorUtility.SetDirty(arabic);
            return true;
        }

        /// <summary>Applies <see cref="NoPairSpacing"/> to the saved Arabic font asset.</summary>
        public static bool FixArabicSpacing()
        {
            var arabic = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ResourcesDir + "/TMP_NotoArabic_Bold.asset");
            if (!NoPairSpacing(arabic)) return false;
            AssetDatabase.SaveAssetIfDirty(arabic);
            return true;
        }

        static TMP_FontAsset Make(string fontPath, string name, string chars, bool rebuild)
        {
            EditorKit.EnsureFolder(ResourcesDir);
            string path = ResourcesDir + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null && !rebuild) return existing;
            if (existing != null) AssetDatabase.DeleteAsset(path);
            var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null) { Debug.LogWarning("[Fonts] missing " + fontPath); return null; }
            var fa = TMP_FontAsset.CreateFontAsset(font, 72, 8, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, false);
            fa.name = name;
            AssetDatabase.CreateAsset(fa, path);
            fa.material.name = name + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            if (fa.atlasTextures != null && fa.atlasTextures.Length > 0 && fa.atlasTextures[0] != null)
            {
                fa.atlasTextures[0].name = name + " Atlas";
                AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            }
            fa.TryAddCharacters(chars, out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.Log($"[Fonts] {name}: {missing.Length} glyphs not in font");
            EditorUtility.SetDirty(fa);
            return fa;
        }

        /// <summary>Points TMP Settings (imported with the TMP Essential Resources) at our font.</summary>
        static void ConfigureTmpSettings()
        {
            var settings = Resources.Load<TMP_Settings>("TMP Settings");
            if (settings == null || s_Latin == null) return;
            var so = new SerializedObject(settings);
            var p = so.FindProperty("m_defaultFontAsset");
            if (p != null) { p.objectReferenceValue = s_Latin; so.ApplyModifiedPropertiesWithoutUndo(); }
        }

        /// <summary>World-space 3D label (signage, equipment labels). size = font size in metres-ish units (0.05 = 5 cm cap height).</summary>
        public static TextMeshPro Label(Transform parent, string name, string text, Vector3 localPos, Vector3 localEuler,
            float size, Color color, float width = 0.5f, float height = 0.2f, bool bold = true,
            TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = localEuler;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.font = bold ? LatinBold : Latin;
            tmp.text = text;
            tmp.fontSize = size * 10f;
            tmp.color = color;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Truncate;
            tmp.rectTransform.sizeDelta = new Vector2(width, height);
            tmp.isOrthographic = false;
            var r = tmp.GetComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return tmp;
        }

        /// <summary>FR / EN / AR text block (Arabic shaped) for signs and labels.</summary>
        public static string Tri(string fr, string en, string ar) => fr + "\n" + en + "\n" + ArabicShaper.Shape(ar);
    }
}
