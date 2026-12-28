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
            Time.captureFramerate = 0;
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

        // ------------------------------------------------------------------ walking speed

        IEnumerator LoadSimulator()
        {
            PlayerModeController.Override = StartupPlatform.VRSimulator;
            GameSession.PendingScenario = "F1";
            GameSession.Mode = TrainingMode.Guided;
            GameSession.PendingDemoTask = null;
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            yield return VRTestRig.Wait(1.5f);
            Assert.IsNotNull(Object.FindAnyObjectByType<VRSimulatorLimits>(), "no simulator");
            _kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
        }

        /// <summary>Holds keys, lets the speed settle, then measures the headset's speed through the rig (walls push the rig, not this).</summary>
        IEnumerator Speed(System.Action<float> done, params Key[] keys)
        {
            InputSystem.QueueStateEvent(_kb, new KeyboardState(keys));
            yield return VRTestRig.Wait(1f);
            var head = VRTestRig.Head;
            Vector3 from = head.localPosition;
            float t = 0f;
            while (t < 0.5f) { yield return null; t += Time.deltaTime; }
            Vector3 d = head.localPosition - from; d.y = 0f;
            done(d.magnitude / t);
            foreach (var h in VRHand.Both)
                Assert.Less(h.TrackedVelocity.magnitude, 0.5f, h.name + ": walking counts as an arm movement (an item let go would be thrown)");
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return VRTestRig.Wait(0.8f);
        }

        /// <summary>Recorded complaint: the player was very slow (1 m/s, no run). Walk and run speeds, diagonal, crouched, and it stops.</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator Walk_And_Run_Speeds()
        {
            yield return LoadSimulator();
            var s = ComfortSettings.Current;
            float walk = 0f, run = 0f, diagonal = 0f, withHand = 0f, crouched = 0f, still = 0f;
            yield return Speed(v => walk = v, Key.W);
            yield return Speed(v => run = v, Key.W, Key.LeftShift);
            yield return Speed(v => diagonal = v, Key.W, Key.D);
            yield return Speed(v => still = v);
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.Y)); // right hand selected: the body still walks
            yield return VRTestRig.Wait(0.1f);
            yield return Speed(v => withHand = v, Key.W, Key.LeftShift);
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.Y));
            yield return VRTestRig.Wait(0.1f);
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return VRTestRig.Wait(0.1f);
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.Q));
            yield return VRTestRig.Until(() => VRTestRig.Body.Stance == Stance.Crouch, 3f);
            Assert.AreEqual(Stance.Crouch, VRTestRig.Body.Stance);
            yield return Speed(v => crouched = v, Key.W, Key.LeftShift);
            Debug.Log($"[SIM] speeds: walk {walk:0.00}, run {run:0.00}, diagonal {diagonal:0.00}, run with a hand selected {withHand:0.00}, crouched + run key {crouched:0.00}, no key {still:0.00} m/s");
            Assert.That(walk, Is.EqualTo(s.moveSpeed).Within(0.2f), "walk");
            Assert.That(run, Is.EqualTo(s.RunSpeed).Within(0.3f), "run (left Shift)");
            Assert.That(diagonal, Is.EqualTo(s.moveSpeed).Within(0.2f), "the diagonal must not be faster");
            Assert.That(withHand, Is.EqualTo(s.RunSpeed).Within(0.3f), "run with a hand selected");
            Assert.That(crouched, Is.EqualTo(s.moveSpeed).Within(0.2f), "no running while crouched");
            Assert.Less(still, 0.01f, "the body moves with no key held");
        }

        /// <summary>Running straight into a wall at 12 fps (4 m/s would be 33 cm a frame): never through it.</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator Run_IntoAWall_AtALowFrameRate_StaysOnThisSide()
        {
            yield return LoadSimulator();
            var body = VRTestRig.Body;
            Vector3 eye = body.Head.position, dir = Vector3.zero;
            RaycastHit wall = default;
            for (int k = 0; k < 24 && dir == Vector3.zero; k++)
            {
                var ray = new Ray(new Vector3(eye.x, body.transform.position.y + 1.2f, eye.z), Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward);
                if (!Physics.Raycast(ray, out var hit, 12f, body.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider.attachedRigidbody != null || hit.collider.bounds.size.y < 2f || Mathf.Abs(hit.normal.y) > 0.01f) continue;
                if (Physics.Raycast(ray.origin, -hit.normal, out var straight, 12f, body.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && straight.collider == hit.collider && straight.distance > 0.5f) { wall = straight; dir = -hit.normal; }
            }
            Assert.AreNotEqual(Vector3.zero, dir, "no wall in sight of the spawn");
            body.WarpHeadTo(new Vector3(eye.x, body.transform.position.y, eye.z), Quaternion.LookRotation(dir).eulerAngles.y);
            yield return null;
            Time.captureFramerate = 12;
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W, Key.LeftShift));
            float t = 0f, nearest = float.MaxValue;
            while (t < 4f)
            {
                yield return null;
                t += Time.deltaTime;
                float gap = Vector3.Dot(wall.point - body.Head.position, dir);
                nearest = Mathf.Min(nearest, gap);
                Assert.Greater(gap, 0f, "ran through " + wall.collider.name + " after " + t.ToString("0.0") + " s");
            }
            Debug.Log($"[SIM] run into {wall.collider.name} from {wall.distance:0.0} m at 12 fps: nearest {nearest:0.00} m from it");
            Assert.Less(nearest, 0.6f, "the run never reached the wall: nothing was tested");
        }
    }
}
