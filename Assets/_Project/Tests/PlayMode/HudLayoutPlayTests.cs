using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Project.Core;
using Project.FS.Scenario;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Project.Tests
{
    /// <summary>
    /// Responsive HUD: at 1920x1080, 1280x720, 1366x768, 1600x1000, 2560x1080 and 1024x768 every visible UI
    /// rectangle (fire HUD in F1, first-aid HUD in FA, with the toast and the interaction prompt shown) stays
    /// inside the screen, and the interaction prompt never covers the crosshair. Screenshots of the two extreme
    /// aspect ratios are saved (Screenshots/Play_Hud_*.png).
    /// </summary>
    public class HudLayoutPlayTests
    {
        static readonly (int w, int h)[] s_Sizes = { (1920, 1080), (1280, 720), (1366, 768), (1600, 1000), (2560, 1080), (1024, 768) };

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r != null) return r; }
            return null;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Hud_StaysInsideTheScreen_AtAllResolutions()
        {
            var fails = new List<string>();
            foreach (string scenario in new[] { "F1", "FA" })
            {
                GameSession.PendingScenario = scenario;
                GameSession.Mode = TrainingMode.Guided;
                GameSession.PendingDemoTask = null;
                SceneManager.LoadScene("FireBuilding");
                yield return null;
                yield return null;
                var r = ScenarioRunner.Instance;
                Time.timeScale = 3f;
                for (float t = 0f; t < 20f && r.Phase != ScenarioPhase.Running; t += Time.deltaTime) yield return null;
                Time.timeScale = 1f;
                Assert.AreEqual(ScenarioPhase.Running, r.Phase, scenario + " did not start");
                yield return null;

                var canvases = new List<Canvas>();
                foreach (var c in Object.FindObjectsByType<Canvas>())
                    if (c.renderMode == RenderMode.ScreenSpaceOverlay && c.gameObject.activeInHierarchy) canvases.Add(c);
                Assert.Greater(canvases.Count, 0);
                // Show the transient elements with long texts: toast and interaction prompt.
                Transform prompt = null;
                foreach (var c in canvases)
                {
                    var toast = FindDeep(c.transform, "Toast");
                    if (toast != null)
                    {
                        toast.gameObject.SetActive(true);
                        toast.GetComponentInChildren<TMPro.TextMeshProUGUI>(true).text = "Étape réussie : Dire aux collègues d'évacuer par la sortie de secours la plus proche et de rejoindre le point de rassemblement";
                    }
                    var tip = FindDeep(c.transform, "Tooltip");
                    if (tip != null)
                    {
                        prompt = tip;
                        tip.gameObject.SetActive(true);
                        tip.GetComponentInChildren<TMPro.TextMeshProUGUI>(true).text = "<b>Leila</b>\n<size=80%>Use: \"Follow me!\"   Secondary: \"Go to the nearest exit!\"</size>\n<size=75%>[Q] Go to the exit</size>";
                    }
                }

                var camGo = new GameObject("~HudCam");
                var cam = camGo.AddComponent<Camera>();
                if (Camera.main != null) cam.CopyFrom(Camera.main);
                camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                cam.enabled = false;
                foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
                var corners = new Vector3[4];
                foreach (var (w, h) in s_Sizes)
                {
                    var rt = new RenderTexture(w, h, 24);
                    cam.targetTexture = rt;
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    foreach (var c in canvases)
                        foreach (var g in c.GetComponentsInChildren<Graphic>(false))
                        {
                            if (!g.isActiveAndEnabled || g.color.a <= 0.01f) continue;
                            g.rectTransform.GetWorldCorners(corners);
                            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                            foreach (var p in corners)
                            {
                                Vector3 s = cam.WorldToScreenPoint(p);
                                minX = Mathf.Min(minX, s.x); maxX = Mathf.Max(maxX, s.x); minY = Mathf.Min(minY, s.y); maxY = Mathf.Max(maxY, s.y);
                            }
                            if (minX < -1f || minY < -1f || maxX > w + 1f || maxY > h + 1f)
                                fails.Add($"{scenario} {w}x{h}: {Path(g.transform)} leaves the screen ({minX:0},{minY:0})-({maxX:0},{maxY:0})");
                        }
                    if (prompt != null)
                    {
                        ((RectTransform)prompt).GetWorldCorners(corners);
                        Vector3 a = cam.WorldToScreenPoint(corners[0]), b = cam.WorldToScreenPoint(corners[2]);
                        if (a.x <= w * 0.5f && b.x >= w * 0.5f && a.y <= h * 0.5f && b.y >= h * 0.5f) fails.Add($"{scenario} {w}x{h}: the interaction prompt covers the crosshair");
                    }
                    if ((w == 1024 && h == 768) || (w == 2560 && h == 1080) || (w == 1920 && h == 1080))
                    {
                        cam.Render();
                        cam.Render();
                        RenderTexture.active = rt;
                        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                        tex.Apply();
                        RenderTexture.active = null;
                        Directory.CreateDirectory("Screenshots");
                        File.WriteAllBytes(System.IO.Path.Combine("Screenshots", $"Play_Hud_{scenario}_{w}x{h}.png"), tex.EncodeToPNG());
                        Object.Destroy(tex);
                    }
                    cam.targetTexture = null;
                    rt.Release();
                }
                foreach (var c in canvases) if (c != null) c.renderMode = RenderMode.ScreenSpaceOverlay;
                Object.Destroy(camGo);
            }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        static string Path(Transform t)
        {
            string s = t.name;
            for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
