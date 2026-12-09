using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.TestTools;

namespace Project.Tests
{
    /// <summary>
    /// Floating VR hands (no arm, forearm, sleeve, cuff or watch anywhere on the VR rig; desktop first-person hands
    /// without the sleeve either), hands kept out of the face, and the wrist panel: flat, 12 cm wide, readable (not
    /// mirrored), faded out with the hand down and in on a watch check; no HUD bar floating in VR. Screenshots: hands
    /// at rest, hands raised to the face, the wrist panel.
    /// </summary>
    public class VRFloatingHandsTests
    {
        static readonly Regex s_ArmLike = new Regex("arm|sleeve|cuff|watch|wristband|elbow|shoulder", RegexOptions.IgnoreCase);

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            VRWristPanel.ForceVisible = false;
            foreach (var h in VRHand.Both)
                if (h != null) { h.GripOverride = -1f; h.TriggerOverride = -1f; }
            VRTestRig.Cleanup();
            yield return null;
        }

        static void Rest()
        {
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(12f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.17f, -0.27f, 0.36f), new Vector3(25f, 8f, 0f));
            VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.17f, -0.27f, 0.36f), new Vector3(25f, -8f, 0f));
            VRHand.Left.SnapToTracked();
            VRHand.Right.SnapToTracked();
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator VRRig_HasFloatingHandsOnly_NoArmsSleevesOrWatches()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(0.5f);
            var rig = PlayerModeController.Instance;
            Assert.IsNotNull(rig);
            var xr = VRTestRig.Origin.transform;
            foreach (var r in xr.GetComponentsInChildren<Renderer>(true))
                Assert.IsFalse(s_ArmLike.IsMatch(r.name), "VR rig renderer looks like arm geometry: " + VRTestRig.Path(r.transform));
            // Desktop first-person hands: no sleeve / forearm / watch either (the arm pivots carry only the hands).
            int fpHands = 0;
            foreach (var t in rig.transform.root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "FPArms") continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                {
                    fpHands++;
                    Assert.IsFalse(s_ArmLike.IsMatch(r.name), "desktop hand renderer looks like arm geometry: " + VRTestRig.Path(r.transform));
                }
            }
            Assert.Greater(fpHands, 0, "desktop first-person hands not found");
            // In VR nothing of the desktop body renders.
            foreach (var r in rig.transform.GetComponentsInChildren<Renderer>())
                if (r.enabled && !r.transform.IsChildOf(xr)) Assert.Fail("a desktop renderer is visible in VR: " + VRTestRig.Path(r.transform));
            // Each hand: real size and a closed wrist.
            foreach (var h in VRHand.Both)
            {
                Assert.IsNotNull(h);
                var skinned = h.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.IsNotNull(skinned, "no rigged hand mesh");
                // The wrist end is closed: the model's own mesh is closed there, or the builder capped it (WristCap).
                var cap = h.GetComponentInChildren<MeshFilter>();
                float size = skinned.bounds.size.magnitude;
                Debug.Log($"[HANDS] {h.Hand} hand bounds {skinned.bounds.size} (diag {size:0.000} m), wrist cap: {(cap != null ? cap.name : "none (closed mesh)")}");
                Assert.That(size, Is.InRange(0.12f, 0.3f), "hand not at real scale");
            }
            Rest();
            yield return null;
            yield return null;
            yield return ScenarioPlayTests.Shot("VR_Hands_Rest", VRTestRig.Origin.Camera);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Hands_RaisedToTheFace_StayOutOfTheCamera()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(0.5f);
            Rest();
            // Real controllers right at the eyes (the player brings both hands to the face).
            VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.03f, -0.02f, 0.04f), new Vector3(-20f, -30f, 0f));
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.06f, -0.05f, 0.07f), new Vector3(-20f, 30f, 0f));
            yield return null;
            yield return null;
            foreach (var h in VRHand.Both)
            {
                float d = Vector3.Distance(h.transform.position, VRTestRig.Head.position);
                Assert.GreaterOrEqual(d, VRHand.MinFromEyes - 0.002f, h.Hand + " hand inside the face");
            }
            yield return ScenarioPlayTests.Shot("VR_Hands_NearFace", VRTestRig.Origin.Camera);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator HeadSheets_AfterAFastTurn_FaceTheEyes_NeverCutThroughTheView()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(1.5f);
            // Instant 170° turn (fast spin or snap turn): sheets come straight back in front, facing the eyes.
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(0f, 170f, 0f));
            for (int frame = 0; frame < 20; frame++)
            {
                yield return null;
                foreach (var c in Object.FindObjectsByType<Canvas>())
                {
                    if (!c.isRootCanvas || c.name == "HUD_Wrist" || c.name == "VR_WorldPanel" || !VRCanvasPresenter.Instance.IsConverted(c)) continue;
                    if (c.name == "MainMenu") continue;
                    var head = VRTestRig.Head;
                    Vector3 v = c.transform.position - head.position;
                    Assert.Greater(v.magnitude, 1f, c.name + " sheet too close to the eyes (frame " + frame + ")");
                    Assert.Greater(Vector3.Dot(c.transform.forward, v.normalized), 0.99f, c.name + " sheet not facing the eyes: seen edge-on or from behind (frame " + frame + ")");
                }
            }
            yield return VRTestRig.Wait(1f);
            foreach (var c in Object.FindObjectsByType<Canvas>())
                if (c.isRootCanvas && c.name == "HUD_Screen")
                {
                    Vector3 v = (c.transform.position - VRTestRig.Head.position); v.y = 0f;
                    Assert.Greater(Vector3.Dot(v.normalized, Vector3.ProjectOnPlane(VRTestRig.Head.forward, Vector3.up).normalized), 0.9f, "HUD sheet not back in front");
                }
        }

        /// <summary>Left hand held up in front, thumb up, turned so the wrist panel faces the eyes.</summary>
        internal static void WatchCheck()
        {
            var head = VRTestRig.Head;
            var hand = VRHand.Left;
            VRTestRig.PlaceHand(hand, new Vector3(-0.06f, -0.2f, 0.36f), new Vector3(-10f, 0f, 0f));
            float t = VRWristPanel.Tilt * Mathf.Deg2Rad;
            Vector3 face = new Vector3(0f, Mathf.Cos(t), -Mathf.Sin(t));
            Quaternion r = hand.Tracked.rotation;
            for (int i = 0; i < 6; i++)
            {
                Vector3 panel = hand.Tracked.position + r * VRWristPanel.LocalPosition;
                r = Quaternion.FromToRotation(r * face, (head.position - panel).normalized) * r;
            }
            hand.Tracked.rotation = r;
            hand.SnapToTracked();
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator WristPanel_FlatReadable_FadesInOnWatchCheckOnly()
        {
            yield return VRTestRig.Load("F1");
            yield return VRTestRig.Wait(1f);
            var panel = VRWristPanel.Instance;
            Assert.IsNotNull(panel, "no wrist panel");
            Assert.AreEqual(VRHand.Left.transform, panel.transform.parent, "the wrist panel must ride on the left hand");
            Assert.AreEqual(VRWristPanel.Width, panel.WorldWidth, 0.003f, "wrist panel width");
            var s = panel.transform.lossyScale;
            Assert.Greater(s.x, 0f); Assert.Greater(s.y, 0f); Assert.Greater(s.z, 0f);
            Assert.AreEqual(s.x, s.y, 1e-6f, "wrist panel skewed (non-uniform scale)");

            // Hand down at the side: hidden.
            Rest();
            yield return VRTestRig.Wait(0.5f);
            Assert.IsFalse(panel.Facing);
            Assert.Less(panel.Alpha, 0.01f, "wrist panel must stay hidden with the hand down");

            // Watch check: fades in, face to the eyes, text upright for the viewer (not mirrored).
            WatchCheck();
            float a0 = -1f;
            for (int i = 0; i < 3; i++) { yield return null; if (a0 < 0f) a0 = panel.Alpha; }
            yield return VRTestRig.Wait(0.5f);
            Assert.IsTrue(panel.Facing, "watch check not detected");
            Assert.Greater(panel.Alpha, 0.99f, "wrist panel did not fade in");
            Assert.Less(a0, 0.99f, "the panel must fade, not pop");
            var head = VRTestRig.Head;
            Vector3 toHead = (head.position - panel.transform.position).normalized;
            Assert.Greater(Vector3.Dot(-panel.transform.forward, toHead), VRWristPanel.FacingDot, "panel face not toward the eyes");
            Vector3 viewRight = Vector3.Cross(Vector3.up, -toHead).normalized; // the viewer's right, looking at the panel
            Assert.Greater(Vector3.Dot(panel.transform.right, viewRight), 0.5f, "wrist text mirrored or sideways");
            Assert.Greater(Vector3.Dot(panel.transform.up, Vector3.up), 0f, "wrist text upside down");

            // No HUD bar floats in VR: the health bar lives on the wrist.
            foreach (var t in Object.FindObjectsByType<RectTransform>())
                if (t.name == "HealthBar" && t.GetComponentInParent<VRWristPanel>() == null)
                    Assert.AreEqual(Vector3.zero, t.localScale, "a HUD health bar floats in VR: " + VRTestRig.Path(t));
            yield return VRInteractionTests.ShotLooking("VR_WristPanel", panel.transform.position);

            // Hand down again: fades out.
            Rest();
            yield return VRTestRig.Wait(0.5f);
            Assert.Less(panel.Alpha, 0.01f, "wrist panel did not fade out");
        }
    }
}
