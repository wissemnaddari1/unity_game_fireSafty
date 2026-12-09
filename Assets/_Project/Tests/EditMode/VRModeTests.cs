using NUnit.Framework;
using Project.FS.XR;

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
    }
}
