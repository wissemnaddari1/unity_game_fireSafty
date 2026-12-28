using System.Collections;
using NUnit.Framework;
using Project.Core;
using Project.FS.XR;
using Unity.Profiling;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace Project.Tests
{
    /// <summary>
    /// V6 comfort and performance: VR render settings (MSAA, no post AA, no lens vignette) undone on Desktop, comfort
    /// defaults and the wrist comfort page acting on the rig, and no per-frame garbage added by the VR layer.
    /// </summary>
    public class VRComfortPerformanceTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            VRWristMenu.ForceVisible = false;
            foreach (var h in VRHand.Both)
                if (h != null) { h.GripOverride = -1f; h.TriggerOverride = -1f; }
            VRTestRig.Cleanup();
            yield return null;
        }

        static UniversalRenderPipelineAsset Urp => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

        [UnityTest, Timeout(120000)]
        public IEnumerator RenderSettings_MsaaAndNoLensVignetteInVR_RestoredOnDesktop()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(1f);
            var rs = VRRenderSettings.Instance;
            Assert.IsNotNull(rs, "no VR render settings");
            Assert.IsTrue(rs.Applied, "VR render settings not applied in VR");
            Assert.AreEqual(VRRenderSettings.VrMsaa, Urp.msaaSampleCount, "VR must render with MSAA");
            var eye = VRTestRig.Origin.Camera.GetUniversalAdditionalCameraData();
            Assert.AreEqual(AntialiasingMode.None, eye.antialiasing, "post-process AA smears text in a headset");
            Assert.IsNotNull(rs.Volume, "no VR post override volume");
            Assert.IsTrue(rs.Volume.sharedProfile.TryGet(out Vignette v) && v.intensity.overrideState && v.intensity.value == 0f,
                "the screen lens vignette must be off in VR");

            int desktopMsaa = rs.DesktopMsaa;
            Assert.Greater(desktopMsaa, 0, "desktop MSAA not recorded");
            PlayerModeController.Instance.Apply(StartupPlatform.Desktop);
            yield return null; yield return null;
            Assert.IsFalse(rs.Applied, "VR render settings still on in Desktop");
            Assert.AreEqual(desktopMsaa, Urp.msaaSampleCount, "desktop MSAA not restored");
            Assert.IsNull(rs.Volume, "VR post overrides still active on Desktop");
            var cam = Camera.main;
            Assert.IsNotNull(cam);
            Assert.AreNotEqual(AntialiasingMode.None, cam.GetUniversalAdditionalCameraData().antialiasing, "desktop SMAA not kept");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Comfort_DefaultsAndWristPage_ActOnTheRig()
        {
            var s = ComfortSettings.Current;
            Assert.AreEqual(LocomotionStyle.Teleport, s.locomotion, "teleport by default");
            Assert.AreEqual(TurnStyle.Snap, s.turn, "snap turn by default");
            Assert.IsTrue(s.vignette, "tunnelling vignette on by default");
            Assert.LessOrEqual(s.maxFlashHz, 3f, "flashes capped at 3 Hz");
            float angle = s.snapTurnDegrees, moveSpeed = s.moveSpeed;
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(0.5f);
            var origin = VRTestRig.Origin;
            var snap = origin.GetComponentInChildren<SnapTurnProvider>(true);
            Assert.IsNotNull(snap, "no snap turn on the rig");
            Assert.AreEqual(angle, snap.turnAmount, 0.01f);
            var move = origin.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement.ContinuousMoveProvider>(true);
            Assert.AreEqual(moveSpeed, move.moveSpeed, 0.01f, "the stick does not walk at the comfort speed");
            try
            {
                var menu = VRWristMenu.Instance;
                VRWristMenu.ForceVisible = true;
                yield return null;
                menu.Show("comfort");
                yield return null;
                Assert.AreEqual("comfort", menu.CurrentPage);
                VRPokeButton angleButton = null, vignette = null;
                foreach (var b in menu.Buttons)
                {
                    if (b.Label.StartsWith("Angle")) angleButton = b;
                    if (b.Label.StartsWith("Vignette")) vignette = b;
                }
                Assert.IsNotNull(angleButton, "no snap angle on the comfort page");
                Assert.IsNotNull(vignette, "no vignette toggle on the comfort page");
                yield return VRUITests.Poke(VRHand.Right, angleButton);
                yield return null;
                float expect = angle >= 90f ? 15f : angle + 15f;
                Assert.AreEqual(expect, snap.turnAmount, 0.01f, "the wrist angle did not reach the snap turn provider");
                VRPokeButton speed = null;
                foreach (var b in menu.Buttons) if (b.Label.StartsWith("Vitesse")) speed = b;
                Assert.IsNotNull(speed, "no walking speed on the comfort page");
                yield return VRUITests.Poke(VRHand.Right, speed);
                yield return null;
                Assert.AreEqual(ComfortSettings.NextMoveSpeed(moveSpeed), move.moveSpeed, 0.01f, "the wrist speed did not reach the stick");
                foreach (var b in menu.Buttons) if (b.Label.StartsWith("Vignette")) vignette = b;
                yield return VRUITests.Poke(VRHand.Right, vignette);
                yield return null;
                foreach (var t in origin.GetComponentsInChildren<TunnelingVignetteController>(true))
                    Assert.IsFalse(t.gameObject.activeSelf, "vignette still on after the wrist toggle");
                yield return VRTestRig.Wait(0.2f);
                // Watch check for the picture: left wrist raised in front of the face, right hand ready to press.
                VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.05f, -0.25f, 0.35f), new Vector3(-60f, 20f, 90f));
                VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.15f, -0.3f, 0.3f), new Vector3(0f, -30f, -90f));
                yield return VRTestRig.Wait(0.3f);
                // Turn the wrist until the buttons face the eyes (what a real watch check does).
                if (menu.Buttons.Count > 0)
                {
                    var b0 = menu.Buttons[0];
                    var lh = VRHand.Left;
                    Quaternion turn = Quaternion.FromToRotation(b0.transform.forward, (VRTestRig.Head.position - b0.transform.position).normalized);
                    lh.Tracked.rotation = turn * lh.Tracked.rotation;
                    lh.SnapToTracked();
                    yield return VRTestRig.Wait(0.2f);
                }
                Vector3 page = Vector3.zero; int count = 0;
                foreach (var b in menu.Buttons) { page += b.transform.position; count++; }
                yield return VRInteractionTests.ShotLooking("VR_ComfortPage", count > 0 ? page / count : menu.transform.position);
            }
            finally
            {
                s.snapTurnDegrees = angle;
                s.moveSpeed = moveSpeed;
                s.vignette = true;
                foreach (var a in Object.FindObjectsByType<ComfortApplier>()) a.Apply(s);
            }
        }

        /// <summary>Average managed allocation per frame over <paramref name="frames"/> frames (after the level settles).</summary>
        static IEnumerator MeasureAlloc(int frames, System.Action<double> done)
        {
            using var rec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", frames + 4);
            long start = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < frames; i++) yield return null;
            long total = System.GC.GetAllocatedBytesForCurrentThread() - start;
            double perFrame = total / (double)frames;
            if (rec.Valid && rec.Count > 0)
            {
                double sum = 0; int n = 0;
                for (int i = 0; i < rec.Count; i++) { sum += rec.GetSample(i).Value; n++; }
                perFrame = System.Math.Max(perFrame, sum / n);
            }
            done(perFrame);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator VRLayer_AddsNoPerFrameGarbage()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(2f);
            // Both hands in view and near the wrist menu / buttons: the per-frame hand loops run.
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.2f, -0.3f, 0.35f), new Vector3(0f, 0f, 90f));
            VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.2f, -0.3f, 0.35f), new Vector3(0f, 0f, -90f));
            yield return VRTestRig.Wait(0.5f);
            double vr = 0;
            yield return MeasureAlloc(120, x => vr = x);

            PlayerModeController.Instance.Apply(StartupPlatform.Desktop);
            yield return VRTestRig.Wait(1f);
            double desk = 0;
            yield return MeasureAlloc(120, x => desk = x);
            Debug.Log("[PERF] managed allocation per frame: VR " + vr.ToString("F0") + " B, Desktop " + desk.ToString("F0") + " B");
            Assert.LessOrEqual(vr, desk + 1024, "the VR layer allocates " + (vr - desk).ToString("F0") + " B/frame more than Desktop");
        }
    }
}
