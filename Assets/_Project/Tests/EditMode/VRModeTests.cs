using NUnit.Framework;
using Project.FS.XR;
using UnityEngine;

namespace Project.Tests
{
    /// <summary>V1: VR / Desktop startup rule and teleport floor naming.</summary>
    public class VRModeTests
    {
        [Test]
        public void Auto_PicksVR_OnlyWhenAHeadsetRuns()
        {
            Assert.AreEqual(StartupPlatform.VR, HeadsetDetector.Decide(null, new string[0], StartupPlatform.Auto, true, false));
            Assert.AreEqual(StartupPlatform.Desktop, HeadsetDetector.Decide(null, new string[0], StartupPlatform.Auto, false, false));
        }

        [Test]
        public void Auto_WithoutHeadset_UsesSimulator_WhenDevFlagOn()
        {
            Assert.AreEqual(StartupPlatform.VRSimulator, HeadsetDetector.Decide(null, new string[0], StartupPlatform.Auto, false, true));
            Assert.AreEqual(StartupPlatform.VR, HeadsetDetector.Decide(null, new string[0], StartupPlatform.Auto, true, true));
        }

        [Test]
        public void SimulatorDefault_OnlyInTheInteractiveEditor()
        {
            // Batch runs (tests, CI) and builds keep Desktop as the no-headset default; Play in the editor simulates VR.
            Assert.IsFalse(HeadsetDetector.SimulatorByDefault, "batch mode must not default to the simulator");
        }

        [Test]
        public void SimulatorKeyboard_KeepsOnlyEscapeEnterAndFunctionKeysForTheGame()
        {
            var sim = new[] { UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.E,
                UnityEngine.InputSystem.Key.Space, UnityEngine.InputSystem.Key.Digit1, UnityEngine.InputSystem.Key.H,
                UnityEngine.InputSystem.Key.M, UnityEngine.InputSystem.Key.P, UnityEngine.InputSystem.Key.G, UnityEngine.InputSystem.Key.T };
            foreach (var k in sim) Assert.IsFalse(Project.Core.KeyInput.PassesWhileSimulating(k), k + " belongs to the simulator");
            var game = new[] { UnityEngine.InputSystem.Key.Escape, UnityEngine.InputSystem.Key.Enter, UnityEngine.InputSystem.Key.F1,
                UnityEngine.InputSystem.Key.F3, UnityEngine.InputSystem.Key.F10, UnityEngine.InputSystem.Key.F12 };
            foreach (var k in game) Assert.IsTrue(Project.Core.KeyInput.PassesWhileSimulating(k), k + " must still reach the game");
        }

        [Test]
        public void MenuChoice_WinsOverHeadsetAndCommandLine()
        {
            Assert.AreEqual(StartupPlatform.Desktop, HeadsetDetector.Decide(StartupPlatform.Desktop, new[] { "-vr" }, StartupPlatform.Auto, true, false));
            Assert.AreEqual(StartupPlatform.VR, HeadsetDetector.Decide(StartupPlatform.VR, new[] { "-desktop" }, StartupPlatform.Auto, false, false));
        }

        [Test]
        public void CommandLine_WinsOverInspectorAndDetection()
        {
            Assert.AreEqual(StartupPlatform.Desktop, HeadsetDetector.Decide(null, new[] { "-desktop" }, StartupPlatform.VR, true, false));
            Assert.AreEqual(StartupPlatform.VRSimulator, HeadsetDetector.Decide(null, new[] { "-XRSIM" }, StartupPlatform.Auto, false, false));
        }

        [Test]
        public void TeleportFloors_AreFloorsGroundsAndSteps_NotFurniture()
        {
            foreach (var n in new[] { "Floor_Office", "Ground_Asphalt", "Slab", "Street_EW", "Step_A3", "Landing" }) Assert.IsTrue(VRTeleportSurfaces.IsFloorName(n), n);
            foreach (var n in new[] { "Desk_01", "Wall_North", "Door_Stairwell", "StairSign", "Table" }) Assert.IsFalse(VRTeleportSurfaces.IsFloorName(n), n);
        }
    
        [Test]
        public void HandPoseMirror_ReflectsAcrossYZ()
        {
            var q = Quaternion.Euler(20f, 35f, -50f);
            var m = HandPoseAsset.Mirror(q);
            // Reflection M = diag(-1,1,1): mirrored up/forward axes are the reflected originals.
            Vector3 Reflect(Vector3 v) => new Vector3(-v.x, v.y, v.z);
            Assert.That(Vector3.Distance(m * Vector3.up, Reflect(q * Vector3.up)), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(m * Vector3.forward, Reflect(q * Vector3.forward)), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(HandPoseAsset.Mirror(m), q), Is.LessThan(1e-3f));
            Assert.AreEqual(new Vector3(-0.1f, 0.2f, 0.3f), HandPoseAsset.Mirror(new Vector3(0.1f, 0.2f, 0.3f)));
            var a = HandPoseAsset.Create("t", 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, new Vector3(0.03f, -0.01f, 0.02f), new Vector3(10f, 20f, 30f));
            a.AttachPose(false, out var lp, out var lr);
            a.AttachPose(true, out var rp, out var rr);
            Assert.AreEqual(HandPoseAsset.Mirror(rp), lp);
            Assert.That(Quaternion.Angle(HandPoseAsset.Mirror(rr), lr), Is.LessThan(1e-3f));
            Object.DestroyImmediate(a);
        }

        [Test]
        public void HandPoser_CurlAngle_OpenToFist()
        {
            float total = 0f;
            for (int j = 0; j < 15; j++)
            {
                float open = HandPoser.CurlAngle(j, 0f), fist = HandPoser.CurlAngle(j, 1f), half = HandPoser.CurlAngle(j, 0.5f);
                Assert.That(half, Is.InRange(Mathf.Min(open, fist) - 1e-3f, Mathf.Max(open, fist) + 1e-3f), "joint " + j);
                total += Mathf.Abs(fist - open);
            }
            Assert.Greater(total, 400f, "a fist must bend the fingers a lot");
        }
    }
}
