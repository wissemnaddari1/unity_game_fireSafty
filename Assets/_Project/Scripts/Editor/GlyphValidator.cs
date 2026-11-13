using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools > Validate > Text Glyphs: every character of every text the game can show must exist in its font
    /// asset or that asset's fallbacks (otherwise TMP draws a square and warns). Scans the TMP texts of the build
    /// scenes and project prefabs, the string fields of the data assets (scenarios, demo segments, equipment),
    /// and the string literals of the runtime scripts (HUD / menu texts are built in code).
    /// </summary>
    public static class GlyphValidator
    {
        [MenuItem("Tools/Validate/Text Glyphs", priority = 60)]
        static void Menu()
        {
            var fails = Validate();
            if (fails.Count == 0) Debug.Log("[Glyphs] every text character is covered by its font assets.");
            else foreach (var f in fails) Debug.LogError("[Glyphs] " + f);
        }

        public static List<string> Validate()
        {
            var fails = new List<string>();
            var ui = new[] { Resources.Load<TMP_FontAsset>("Fonts/TMP_Inter_Medium"), Resources.Load<TMP_FontAsset>("Fonts/TMP_Inter_Bold") };
            if (ui[0] == null || ui[1] == null) { fails.Add("UI font assets missing (Tools > Setup > 3. Build Font Assets)"); return fails; }
            foreach (var f in ui)
                if (f.fallbackFontAssetTable == null || f.fallbackFontAssetTable.Count < 2) fails.Add(f.name + ": needs the Noto Sans + Noto Sans Arabic fallbacks");

            // 1. Runtime script literals (anything a HUD, menu, subtitle or report can print).
            var literal = new Regex("\"((?:[^\"\\\\]|\\\\.)*)\"");
            foreach (var path in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories))
            {
                string p = path.Replace('\\', '/');
                if (p.Contains("/Editor/")) continue;
                int n = 0;
                foreach (var line in File.ReadAllLines(path))
                {
                    n++;
                    string code = line.TrimStart();
                    if (code.StartsWith("//") || code.Contains("Debug.Log") || code.Contains("DecisionLog.")) continue;
                    foreach (Match m in literal.Matches(line))
                        Check(Regex.Unescape(SafeUnescape(m.Groups[1].Value)), ui, p + ":" + n, fails);
                }
            }

            // 2. Data assets: every string field.
            foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/_Project/Data", "Assets/_Project/Resources" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var obj = AssetDatabase.LoadAssetAtPath<ScriptableObject>(p);
                if (obj == null || obj is TMP_FontAsset) continue;
                var it = new SerializedObject(obj).GetIterator();
                while (it.NextVisible(true))
                    if (it.propertyType == SerializedPropertyType.String && it.name != "m_Name" && it.name != "m_Script")
                        Check(it.stringValue, ui, p + " (" + it.propertyPath + ")", fails);
            }

            // 3. Prefabs and build scenes: each TMP text with its own font.
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) continue;
                foreach (var t in go.GetComponentsInChildren<TMP_Text>(true)) Check(t.text, new[] { t.font != null ? t.font : ui[0] }, p + " [" + t.name + "]", fails);
            }
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                foreach (var s in EditorBuildSettings.scenes)
                {
                    if (!s.enabled || !File.Exists(s.path)) continue;
                    var scene = EditorSceneManager.OpenScene(s.path, OpenSceneMode.Single);
                    foreach (var rootGo in scene.GetRootGameObjects())
                        foreach (var t in rootGo.GetComponentsInChildren<TMP_Text>(true))
                            Check(t.text, new[] { t.font != null ? t.font : ui[0] }, s.path + " [" + t.name + "]", fails);
                }
            }
            finally
            {
                if (setup != null && setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
            return fails;
        }

        static string SafeUnescape(string s) => s.Replace("\\\"", "\"");

        static readonly HashSet<string> s_Reported = new HashSet<string>();

        static void Check(string text, TMP_FontAsset[] fonts, string where, List<string> fails)
        {
            if (string.IsNullOrEmpty(text)) return;
            // Rich-text tags are markup, not glyphs.
            text = Regex.Replace(text, "<[^<>]{1,40}>", "");
            foreach (char c in text)
            {
                if (c < 32 || char.IsSurrogate(c) || c == '​' || c == ' ') continue;
                foreach (var f in fonts)
                {
                    if (f.HasCharacter(c, true, true)) continue;
                    string key = f.name + c;
                    string msg = $"U+{(int)c:X4} '{c}' is not in {f.name} or its fallbacks: {where}";
                    if (s_Reported.Add(key + where)) fails.Add(msg);
                }
            }
        }
    }
}
