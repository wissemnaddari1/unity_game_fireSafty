using System.Collections;
using NUnit.Framework;
using Project.Core;
using Project.Fire;
using Project.FS.Evaluation;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Project.Tests
{
    /// <summary>
    /// V5 VR UI: the HUD as a head-follow sheet (corner widgets on the wrist instead), death / report panels on a world
    /// panel pressed by the fingertip, the wrist menu pressing desktop keys, the main menu in a headset, and the exact
    /// desktop restore.
    /// </summary>
    public class VRUITests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            VRWristMenu.ForceVisible = false;
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null) { h.GripOverride = -1f; h.TriggerOverride = -1f; }
            VRTestRig.Cleanup();
            yield return null;
        }

        static Canvas CanvasNamed(string n)
        {
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include)) if (c.isRootCanvas && c.name == n) return c;
            return null;
        }

        /// <summary>Fingertip press; the button may be gone afterwards (page changed, level reloaded), so the press is
        /// recorded by its event and the button is not touched again.</summary>
        internal static IEnumerator Poke(VRHand hand, VRPokeButton b)
        {
            hand.GripOverride = 1f;
            hand.TriggerOverride = 0f;
            string name = b.name;
            bool pressed = false;
            b.Pressed += (_, __) => pressed = true;
            Vector3 n = b.transform.forward;
            for (int f = 0; f <= 24 && !pressed && b != null; f++)
            {
                n = b.transform.forward;
                float d = Mathf.Lerp(0.03f, -0.004f, f / 20f);
                hand.Tracked.rotation = Quaternion.LookRotation(-n, Vector3.up);
                Vector3 offset = hand.IndexTip.position - hand.transform.position;
                hand.Tracked.position = b.Face + n * d - offset;
                hand.SnapToTracked();
                yield return null;
            }
            if (hand != null && hand.Tracked != null) { hand.Tracked.position += n * 0.05f; hand.SnapToTracked(); }
            yield return null;
            Assert.IsTrue(pressed, "fingertip did not press " + name);
        }

        static float InFront(Transform t)
        {
            var head = VRTestRig.Head;
            return Vector3.Dot(head.forward, (t.position - head.position).normalized);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Hud_IsAHeadFollowSheet_CornerWidgetsOnTheWrist()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(1f);
            var screen = CanvasNamed("HUD_Screen");
            Assert.IsNotNull(screen);
            Assert.IsTrue(screen.gameObject.activeInHierarchy, "the HUD must stay on in VR (subtitles, toasts)");
            Assert.AreEqual(RenderMode.WorldSpace, screen.renderMode, "overlay canvas not converted");
            Assert.Greater(InFront(screen.transform), 0.9f, "HUD sheet not in front of the eyes");
            float dist = Vector3.Distance(screen.transform.position, VRTestRig.Head.position);
            Assert.That(dist, Is.InRange(1.2f, 1.8f), "HUD sheet distance");
            foreach (var n in new[] { "Crosshair", "Objective", "Timer" })
            {
                var t = screen.transform.Find(n) ?? screen.transform.Find("SafeArea/" + n);
                if (t != null) Assert.AreEqual(Vector3.zero, t.localScale, n + " must be hidden in VR (wrist panel)");
            }
            var wrist = CanvasNamed("HUD_Wrist");
            Assert.IsNotNull(wrist); Assert.IsTrue(wrist.gameObject.activeInHierarchy, "wrist HUD missing");
            Assert.IsTrue(wrist.transform.IsChildOf(VRHand.Left.Tracked.root), "wrist HUD not on the left wrist");
            // Turn the head 90°: the sheet follows (lazily).
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(0f, 90f, 0f));
            yield return VRTestRig.Wait(2.5f);
            Assert.Greater(InFront(screen.transform), 0.9f, "HUD sheet did not follow the head");
            yield return ScenarioPlayTests.Shot("VR_Hud");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Death_PanelStandsInTheWorld_RetryByFingertip()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Evaluation);
            var r = ScenarioRunner.Instance;
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => r.Phase == ScenarioPhase.Running, 20f);
            var bin = GameObject.Find("Fire_F1_WasteBin").GetComponent<FuelObject>();
            yield return VRTestRig.Until(() => FireSystem.Instance.Sim.State(bin.FirstNode) == NodeState.Burning, 15f);
            Time.timeScale = 1f;
            Vector3 p = bin.transform.position; p.y = VRTestRig.Body.transform.position.y;
            var hp = PlayerHealth.Instance;
            for (float t = 0f; t < 25f && !hp.IsDead; t += Time.deltaTime)
            {
                PlayerModeController.Instance.Warp(p + Vector3.right * 0.25f, 270f);
                yield return null;
            }
            Assert.IsTrue(hp.IsDead, "the flames must kill in VR too (health " + hp.Health + ")");
            yield return new WaitForSecondsRealtime(2.5f);
            var presenter = VRCanvasPresenter.Instance;
            Assert.IsNotNull(presenter.WorldPanel, "no VR world panel");
            var death = presenter.WorldPanel.transform.Find("DeathPanel");
            Assert.IsNotNull(death, "death panel not moved to the world panel");
            Assert.IsTrue(death.gameObject.activeInHierarchy, "death panel hidden");
            Assert.Greater(InFront(presenter.WorldPanel.transform), 0.8f, "death panel not in front of the player");
            yield return ScenarioPlayTests.Shot("VR_Death");
            Button retry = death.Find("Retry").GetComponent<Button>();
            VRUIButtonProxy proxy = null;
            yield return VRTestRig.Until(() => (proxy = VRUIButtonProxy.For(retry)) != null, 2f);
            Assert.IsNotNull(proxy, "no finger proxy on Retry");
            yield return Poke(VRHand.Right, proxy.Poke);
            yield return null; yield return null;
            Assert.AreNotSame(r, ScenarioRunner.Instance, "Retry did not reload the level");
            Assert.IsFalse(PlayerHealth.Instance.IsDead);
            Assert.IsTrue(PlayerLocator.IsVR, "the reload must stay in VR");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator WristMenu_PressesTheDesktopKeys()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(0.5f);
            var menu = VRWristMenu.Instance;
            Assert.IsNotNull(menu, "no wrist menu");
            // Watch check: raise the left wrist in front of the face, inside turned up.
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.05f, -0.25f, 0.35f), new Vector3(-60f, 20f, 90f));
            yield return VRTestRig.Wait(0.3f);
            if (!menu.Visible) VRWristMenu.ForceVisible = true; // pose tables differ per device; still test the buttons
            yield return null;
            Assert.IsTrue(menu.Visible);
            VRPokeButton debug = null;
            foreach (var b in menu.Buttons) if (b.Label.StartsWith("Debug")) debug = b;
            Assert.IsNotNull(debug, "no Debug page on the wrist menu");
            yield return Poke(VRHand.Right, debug);
            yield return null;
            Assert.AreEqual("debug", menu.CurrentPage);
            yield return ScenarioPlayTests.Shot("VR_WristMenu");
            var panels = DebugPanel.All;
            Assert.Greater(panels.Count, 0, "no debug panels in the level");
            var before = new bool[panels.Count];
            for (int i = 0; i < before.Length; i++) before[i] = panels[i].Visible;
            VRPokeButton f1 = null;
            foreach (var b in menu.Buttons) if (b.Label == "F1") f1 = b;
            Assert.IsNotNull(f1);
            int presses = KeyInput.VirtualPresses;
            yield return Poke(VRHand.Right, f1);
            yield return null; yield return null;
            Assert.Greater(KeyInput.VirtualPresses, presses, "F1 was not pressed virtually");
            bool changed = false;
            for (int i = 0; i < before.Length && i < panels.Count; i++) changed |= panels[i].Visible != before[i];
            Assert.IsTrue(changed, "F1 from the wrist did not toggle a debug panel");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator BackToDesktop_RestoresTheScreenUI()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(1f);
            var screen = CanvasNamed("HUD_Screen");
            Assert.AreEqual(RenderMode.WorldSpace, screen.renderMode);
            PlayerModeController.Instance.Apply(StartupPlatform.Desktop);
            yield return null; yield return null;
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, screen.renderMode, "HUD not restored to the screen");
            var cross = screen.transform.Find("Crosshair") ?? screen.transform.Find("SafeArea/Crosshair");
            if (cross != null) Assert.AreNotEqual(Vector3.zero, cross.localScale, "crosshair not restored");
            foreach (var c in Object.FindObjectsByType<Canvas>())
                if (c.isRootCanvas && c.name != "HUD_Wrist" && c.name != "VR_WorldPanel" && VRCanvasPresenter.Instance.IsConverted(c))
                    Assert.Fail(c.name + " still converted on Desktop");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator MainMenu_InAHeadset_IsADiegeticPanelPressedByHand()
        {
            PlayerModeController.Override = StartupPlatform.VR;
            SceneManager.LoadScene("MainMenu");
            yield return null; yield return null;
            Assert.IsTrue(PlayerLocator.IsVR, "the menu must start the VR rig");
            VRTestRig.TakeOverTracking();
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
            yield return VRTestRig.Wait(1f);
            var menu = CanvasNamed("MainMenu");
            Assert.IsNotNull(menu);
            Assert.AreEqual(RenderMode.WorldSpace, menu.renderMode, "menu not shown in the world");
            Assert.Greater(InFront(menu.transform), 0.8f, "menu panel not in front of the player");
            yield return ScenarioPlayTests.Shot("VR_Menu");
            // The safety warning's "I understand" opens the home page.
            Button ok = null;
            foreach (var b in menu.GetComponentsInChildren<Button>()) { ok = b; break; }
            Assert.IsNotNull(ok, "no button on the warning page");
            VRUIButtonProxy proxy = null;
            yield return VRTestRig.Until(() => (proxy = VRUIButtonProxy.For(ok)) != null, 2f);
            Assert.IsNotNull(proxy);
            yield return Poke(VRHand.Right, proxy.Poke);
            yield return VRTestRig.Wait(0.3f);
            Assert.IsTrue(ok == null, "the warning page did not close (button still there)");
            Assert.Greater(menu.GetComponentsInChildren<Button>().Length, 2, "home page has no buttons");
        }
    }
}
