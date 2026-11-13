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
    }
}
