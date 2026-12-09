using System.Collections;
using NUnit.Framework;
using Project.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Project.Tests
{
    /// <summary>B8 main menu: warning → home → Demo Mode page with the 8 "Show me" buttons (screenshots of each).</summary>
    public class MenuPlayTests
    {
        static Button Find(string contains)
        {
            foreach (var b in Object.FindObjectsByType<Button>())
                if (b.isActiveAndEnabled && b.name.IndexOf(contains, System.StringComparison.OrdinalIgnoreCase) >= 0) return b;
            return null;
        }

        static int CountShowMe()
        {
            int n = 0;
            foreach (var b in Object.FindObjectsByType<Button>())
                if (b.isActiveAndEnabled && b.name == "Show") n++;
            return n;
        }

        [UnityTest]
        public IEnumerator MainMenu_WarningHomeAndDemoPages()
        {
            Loc.Current = Lang.FR;
            SceneManager.LoadScene("MainMenu");
            yield return null;
            yield return null;
            yield return ScenarioPlayTests.Shot("Menu_Warning");
            var ok = Find("Ok");
            Assert.IsNotNull(ok, "warning page must have an OK button");
            ok.onClick.Invoke();
            yield return null;
            yield return null;
            yield return ScenarioPlayTests.Shot("Menu_Home");
            var demo = Find("Démo") ?? Find("Demo");
            Assert.IsNotNull(demo, "home page must offer Demo Mode");
            demo.onClick.Invoke();
            yield return null;
            yield return null;
            Assert.AreEqual(8, CountShowMe(), "Demo Mode must list the 8 task segments");
            yield return ScenarioPlayTests.Shot("Menu_Demo");
        }

        [UnityTest]
        public IEnumerator MainMenu_PlatformButton_AppliesAtOnce()
        {
            Loc.Current = Lang.FR;
            int saved = PlayerPrefs.GetInt(Project.FS.XR.HeadsetDetector.PrefKey, 0);
            Project.FS.XR.HeadsetDetector.MenuChoice = null;
            try
            {
                SceneManager.LoadScene("MainMenu");
                yield return null;
                yield return null;
                Find("Ok").onClick.Invoke();
                yield return null;

                // Auto → PC: the menu reloads, straight to the home page (no second warning).
                Find("Plateforme").onClick.Invoke();
                yield return null;
                yield return null;
                Assert.IsNull(Find("Ok"), "the reload must skip the safety warning");
                var platform = Find("Plateforme");
                Assert.IsNotNull(platform, "home page after the reload");
                StringAssert.Contains("PC", platform.name);
                Assert.IsNull(GameObject.Find("PlayerRig"), "PC keeps the flat menu");

                // PC → VR: the reloaded menu stands the player rig in front of the wall at once.
                platform.onClick.Invoke();
                yield return null;
                yield return null;
                platform = Find("Plateforme");
                Assert.IsNotNull(platform);
                StringAssert.Contains("VR", platform.name);
                Assert.IsNotNull(GameObject.Find("PlayerRig"), "VR must spawn the rig without a restart");

                // VR → Auto: back to the flat menu (no headset in batch mode).
                platform.onClick.Invoke();
                yield return null;
                yield return null;
                StringAssert.Contains("Auto", Find("Plateforme").name);
                Assert.IsNull(GameObject.Find("PlayerRig"));
            }
            finally
            {
                PlayerPrefs.SetInt(Project.FS.XR.HeadsetDetector.PrefKey, saved);
                PlayerPrefs.Save();
            }
        }
    }
}
