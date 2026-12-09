using System.Collections;
using NUnit.Framework;
using Project.Core;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Project.Tests
{
    /// <summary>
    /// VR in the Unity editor without a headset: the XR Interaction Simulator drives the real VR rig (simulated
    /// headset at standing eye height and never above tiptoe or below crawl height, simulated controllers), owns the keyboard except Escape / Enter / F-keys, and
    /// goes away with its keyboard claim when the player switches to Desktop.
    /// </summary>
    public class VRSimulatorTests
    {
        Keyboard _kb;
        InputSettings.EditorInputBehaviorInPlayMode _editorInput;
        InputSettings.BackgroundBehavior _background;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // A batch run has no focused Game view: let keyboard input through as if it had focus.
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            _background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_kb != null) { InputSystem.QueueStateEvent(_kb, new KeyboardState()); InputSystem.Update(); }
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            InputSystem.settings.backgroundBehavior = _background;
            VRTestRig.Cleanup();
            yield return null;
        }

        static MonoBehaviour FindSimulator()
        {
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>())
                if (mb != null && mb.GetType().Name == "XRInteractionSimulator") return mb;
            return null;
        }

        static bool HasDevice(string layoutPart)
        {
            foreach (var d in InputSystem.devices)
                if (d.layout.IndexOf(layoutPart, System.StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        bool PressPhysical(Key k)
        {
            InputSystem.QueueStateEvent(_kb, new KeyboardState(k));
            InputSystem.Update();
            bool down = KeyInput.Down(k);
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            InputSystem.Update();
            return down;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator InteractionSimulator_DrivesTheVRRig_AndOwnsTheKeyboard()
        {
            PlayerModeController.Override = StartupPlatform.VRSimulator;
            GameSession.PendingScenario = "F1";
            GameSession.Mode = TrainingMode.Guided;
            GameSession.PendingDemoTask = null;
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            yield return VRTestRig.Wait(1.5f);

            var pmc = PlayerModeController.Instance;
            Assert.IsNotNull(pmc);
            Assert.IsTrue(PlayerLocator.IsVR, "the simulator must run the VR rig");
            Assert.IsTrue(pmc.UsingSimulator);
            var sim = FindSimulator();
            Assert.IsNotNull(sim, "the XR Interaction Simulator (not the legacy device simulator) must be spawned");
            Assert.IsTrue(HasDevice("XRSimulatedHMD"), "no simulated headset device");
            Assert.IsTrue(HasDevice("XRSimulatedController"), "no simulated controllers");

            // The simulated headset starts at the tracking origin: the rig must still put the eyes at standing height.
            var body = VRTestRig.Body;
            Assert.IsNotNull(body);
            float eye = body.Head.position.y - body.transform.position.y;
            Debug.Log($"[SIM] eye height above the rig floor {eye:0.00} m, head local {body.Head.localPosition}");
            Assert.That(eye, Is.InRange(1.45f, 1.85f), "simulated eyes must be at standing height");
            yield return ScenarioPlayTests.Shot("VR_InteractionSimulator");

            // No flying: holding the simulator's up key (E) stops at tiptoe height, its down key (Q; A on AZERTY) at crawl height.
            _kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            var limits = Object.FindAnyObjectByType<VRSimulatorLimits>();
            Assert.IsNotNull(limits, "no height limits on the simulator");
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.E));
            yield return VRTestRig.Wait(2.5f);
            float top = body.Head.position.y - body.transform.position.y;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.Q));
            yield return VRTestRig.Wait(3f);
            float bottom = body.Head.position.y - body.transform.position.y;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.E));
            yield return VRTestRig.Wait(0.4f);
            float back = body.Head.position.y - body.transform.position.y;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
            Debug.Log($"[SIM] held up -> eye {top:0.00} m, held down -> {bottom:0.00} m, up again -> {back:0.00} m");
            Assert.That(top, Is.InRange(VRSimulatorLimits.MaxEye - 0.1f, VRSimulatorLimits.MaxEye + 0.05f), "up key must stop at tiptoe height");
            Assert.That(bottom, Is.InRange(VRSimulatorLimits.MinEye - 0.05f, VRSimulatorLimits.MinEye + 0.1f), "down key must stop at crawl height");
            Assert.Greater(back, bottom + 0.1f, "reversing at a limit must respond at once");

            // Keyboard: simulator keys never fire game actions, Escape / Enter / F-keys still do, wrist presses always do.
            Assert.IsTrue(KeyInput.KeyboardDrivesSimulator);
            Assert.IsFalse(PressPhysical(Key.Space), "Space drives the simulator, not CPR");
            Assert.IsFalse(PressPhysical(Key.Digit1), "1 is a simulated controller button, not a victim action");
            Assert.IsTrue(PressPhysical(Key.F12), "F-keys must still reach the game");
            KeyInput.Press(Key.Digit1);
            yield return null;
            Assert.IsTrue(KeyInput.Down(Key.Digit1), "virtual (wrist menu) presses must still pass");

            // Desktop: simulator gone, keyboard back to the game.
            pmc.Apply(StartupPlatform.Desktop);
            yield return null;
            yield return null;
            Assert.IsFalse(KeyInput.KeyboardDrivesSimulator);
            Assert.IsNull(FindSimulator(), "the simulator must not outlive VR");
            Assert.IsTrue(PressPhysical(Key.Digit1), "Desktop keys work again");
        }
    }
}
