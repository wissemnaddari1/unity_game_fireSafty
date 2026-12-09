using System.Collections;
using NUnit.Framework;
using Project.Core;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.Tests
{
    /// <summary>
    /// V2 hands: realistic hands replace the controller models and the desktop body, fingers follow grip / trigger,
    /// grab poses wrap the item and are mirrored for the left hand, the second hand holds the hose, items released never
    /// fall through the floor, and walls stop the visual hand. Driven by scripted controller poses and XRI manual input.
    /// </summary>
    public class VRHandsTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null) { h.GripOverride = -1f; h.TriggerOverride = -1f; }
            VRTestRig.Cleanup();
            yield return null;
        }

        static IEnumerator Settle()
        {
            yield return VRTestRig.Until(() => ScenarioRunner.Instance != null && ScenarioRunner.Instance.Phase != ScenarioPhase.Idle, 3f);
            yield return VRTestRig.Wait(0.6f);
        }

        [UnityTest]
        public IEnumerator Hands_ReplaceControllerModelsAndDesktopBody()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            foreach (var hand in new[] { VRHand.Left, VRHand.Right })
            {
                Assert.IsNotNull(hand, "VR hand missing");
                Assert.IsTrue(hand.isActiveAndEnabled);
                var skin = hand.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.IsTrue(skin != null && skin.enabled && skin.gameObject.activeInHierarchy, hand.name + ": no visible rigged hand");
                Assert.IsTrue(hand.GrabInteractor != null && hand.GrabInteractor.isActiveAndEnabled, hand.name + ": no active grab interactor");
                Assert.IsNotNull(hand.PokeInteractor, hand.name + ": no poke interactor");
                Assert.IsTrue(hand.PokeInteractor.attachTransform != null && hand.PokeInteractor.attachTransform.IsChildOf(hand.transform), "poke point not on the index tip");
                foreach (var r in hand.Tracked.GetComponentsInChildren<Renderer>())
                {
                    if (r is LineRenderer || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    Assert.Fail("controller model still visible: " + Path(r.transform));
                }
            }
            var desktop = Object.FindAnyObjectByType<DesktopPlayerController>(FindObjectsInactive.Include);
            Assert.IsFalse(desktop != null && desktop.gameObject.activeInHierarchy, "desktop body / avatar / FP arms still active in VR");
            foreach (var kind in HandPoseLibrary.Kinds)
                Assert.AreEqual(kind, HandPoseLibrary.Get(kind).name, "hand pose asset missing: " + kind);
            Assert.Greater(VRRigSetup.Prepared, 0, "no grabbable prepared for VR");
        }

        [UnityTest]
        public IEnumerator Fingers_FollowGripAndTrigger()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            var hand = VRHand.Right;
            VRTestRig.PlaceHand(hand, new Vector3(0.2f, -0.3f, 0.35f), Vector3.zero);
            hand.GripOverride = 1f; hand.TriggerOverride = 1f;
            yield return VRTestRig.Wait(0.5f);
            Assert.Greater(hand.Curl(1), 0.85f, "index does not follow the trigger");
            Assert.Greater(hand.Curl(2), 0.85f, "middle finger does not follow the grip");
            Assert.Greater(hand.Curl(4), 0.85f, "little finger does not follow the grip");
            hand.GripOverride = 0f; hand.TriggerOverride = 0f;
            yield return VRTestRig.Wait(0.5f);
            Assert.Less(hand.Curl(1), 0.3f);
            Assert.Less(hand.Curl(2), 0.3f);
            hand.GripOverride = 1f; hand.TriggerOverride = 0f; // pointing pose (grip, no trigger)
            yield return VRTestRig.Wait(0.5f);
            Assert.Less(hand.Curl(1), 0.3f, "pointing: index must stay straight");
            Assert.Greater(hand.Curl(3), 0.85f);
        }

        static string Path(Transform t)
        {
            var sb = new System.Text.StringBuilder();
            for (; t != null; t = t.parent) sb.Insert(0, "/" + t.name + (t.gameObject.activeSelf ? "" : "(off)"));
            return sb.ToString();
        }

        static Extinguisher NearestExtinguisher()
        {
            Extinguisher best = null; float bd = float.MaxValue;
            Vector3 p = VRTestRig.Head.position;
            foreach (var e in Object.FindObjectsByType<Extinguisher>())
            {
                if (!e.isActiveAndEnabled || e.GetComponent<XRGrabInteractable>() == null) continue;
                float d = (e.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        static IEnumerator StandInFrontOf(Transform item)
        {
            Vector3 f = item.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            f.Normalize();
            Vector3 p = item.position + f * 0.6f;
            float floor = VRTestRig.FloorUnder(new Vector3(p.x, item.position.y + 0.3f, p.z));
            if (float.IsNegativeInfinity(floor)) floor = item.position.y;
            yield return VRTestRig.StandAt(new Vector3(p.x, floor, p.z), -f);
            yield return VRTestRig.Wait(0.3f);
        }

        static IEnumerator GrabWith(VRHand hand, InteractableBehaviour item, Transform at)
        {
            VRTestRig.PlaceGrabPoint(hand, at.position, Quaternion.LookRotation(Vector3.ProjectOnPlane(VRTestRig.Head.forward, Vector3.up), Vector3.up));
            var xi = item.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
            yield return VRTestRig.Until(() => hand.GrabInteractor.IsHovering(xi), 1f);
            VRTestRig.Grip(hand, true);
            yield return VRTestRig.Until(() => item.IsHeld, 1.5f);
            if (!item.IsHeld)
            {
                var gi = hand.GrabInteractor;
                var hovered = new System.Text.StringBuilder();
                foreach (var h in gi.interactablesHovered) hovered.Append(((Component)h).name).Append(' ');
                Transform caster = gi is UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor nf && nf.nearInteractionCaster != null ? nf.nearInteractionCaster.castOrigin : null;
                Assert.Fail(hand.name + " could not grab " + item.name + ": hovered=[" + hovered + "] selectActive=" + gi.isSelectActive +
                            " casterDist=" + (caster != null ? Vector3.Distance(caster.position, at.position).ToString("F3") : "?") +
                            " itemLayer=" + LayerMask.LayerToName(item.gameObject.layer) + " xiEnabled=" + (xi != null && xi.isActiveAndEnabled) +
                            " interactionLayers=" + (xi != null ? xi.interactionLayers.value : -1) + "/" + gi.interactionLayers.value +
                            " colliders=" + (xi != null ? xi.colliders.Count : -1) + " handEnabled=" + gi.isActiveAndEnabled +
                            " compEnabled=" + gi.enabled + " path=" + Path(gi.transform));
            }
        }

        static IEnumerator Release(VRHand hand, InteractableBehaviour item)
        {
            VRTestRig.Grip(hand, false);
            yield return VRTestRig.Until(() => !item.IsHeld, 1f);
            Assert.IsFalse(item.IsHeld, "release failed");
        }

        static void AssertAboveFloor(Component item, float floorY)
        {
            float lowest = float.MaxValue;
            foreach (var c in item.GetComponentsInChildren<Collider>())
                if (c.enabled && !c.isTrigger) lowest = Mathf.Min(lowest, c.bounds.min.y);
            Assert.GreaterOrEqual(lowest, floorY - 0.03f, item.name + " fell through the floor");
        }

        [UnityTest]
        public IEnumerator Extinguisher_GrabMirroredBothHands_HoseSecondHand_DropNeverFallsThrough()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            var ext = NearestExtinguisher();
            Assert.IsNotNull(ext, "no extinguisher in F1");
            yield return StandInFrontOf(ext.transform);
            var grab = ext.GetComponent<XRGrabInteractable>();
            var pose = VRGrabPose.For(grab);
            Assert.IsNotNull(pose, "extinguisher has no VR grab pose");
            Assert.AreEqual("Extinguisher", pose.Pose.name);

            // Right hand: pose attach, fingers wrapped, item follows the hand.
            var right = VRHand.Right;
            yield return GrabWith(right, ext, ext.GripPoint);
            Assert.AreSame(pose.AttachRight, grab.attachTransform, "right hand did not use the right-hand attach");
            yield return VRTestRig.Wait(0.5f);
            Assert.Greater(right.Curl(2), 0.8f, "fingers do not wrap the handle");
            Assert.Less(Vector3.Distance(pose.AttachRight.position, right.GripAttach.position), 0.03f, "item not in the hand");
            // Carried into the room (away from the bracket) and dropped: it lands on the floor, never through it.
            float floor = VRTestRig.Body.transform.position.y;
            // Colleagues walking through the drop spot shove the extinguisher (real physics): park them for this check.
            foreach (var npc in Object.FindObjectsByType<Project.AI.NpcAgent>()) npc.gameObject.SetActive(false);
            yield return null;
            var spot = VRTestRig.ClearDropSpot(floor, new Vector3(0.45f, 0.75f, 0.45f), VRTestRig.BracketPoints(), 1.3f); // away from every bracket: no docking
            Assert.IsTrue(spot.HasValue, "no clear spot around the player to drop the extinguisher");
            Vector3 away = spot.Value;
            right.Tracked.position = new Vector3(away.x, floor + 0.95f, away.z); // away from the bracket: no docking
            yield return VRTestRig.Wait(0.4f);
            float released = ext.transform.position.y;
            yield return Release(right, ext);
            yield return VRTestRig.DropWatch(ext, floor, released, 2.5f);
            Assert.IsFalse(ext.GetComponent<Rigidbody>().isKinematic, "dropped extinguisher stays frozen in the air");

            // Left hand: mirrored attach.
            var left = VRHand.Left;
            yield return GrabWith(left, ext, ext.GripPoint);
            Assert.AreSame(pose.AttachLeft, grab.attachTransform, "left hand did not use the left-hand attach");
            Vector3 lp = pose.AttachLeft.localPosition, rp = pose.AttachRight.localPosition;
            Assert.That(Vector3.Distance(lp, HandPoseAsset.Mirror(rp)), Is.LessThan(1e-4f), "left attach is not the mirror of the right");
            Assert.That(Quaternion.Angle(pose.AttachLeft.localRotation, HandPoseAsset.Mirror(pose.AttachRight.localRotation)), Is.LessThan(0.1f));
            yield return Release(left, ext);
            yield return VRTestRig.Wait(0.5f);

            // Both hands: right carries, left holds the hose; nozzle follows the left hand.
            yield return GrabWith(right, ext, ext.GripPoint);
            var hose = ext.HoseGrip;
            Assert.IsNotNull(hose, "no hose grip on the extinguisher");
            VRTestRig.PlaceHand(right, new Vector3(0.2f, -0.42f, 0.32f), new Vector3(10f, 0f, 0f));
            yield return VRTestRig.Wait(0.3f);
            yield return GrabWith(left, hose, hose.transform);
            Assert.IsTrue(hose.HeldByHand, "hose not held by the hand");
            // Turn toward the room (both hands keep their items) for the screenshot.
            Vector3 standF = Vector3.ProjectOnPlane(VRTestRig.Head.forward, Vector3.up).normalized;
            Vector3 hp0 = VRTestRig.Head.position - standF * 0.3f;
            yield return VRTestRig.StandAt(new Vector3(hp0.x, VRTestRig.Body.transform.position.y, hp0.z), -standF);
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(24f, 0f, 0f));
            VRTestRig.PlaceHand(right, new Vector3(0.22f, -0.5f, 0.3f), new Vector3(10f, 0f, 0f));
            VRTestRig.PlaceHand(left, new Vector3(-0.08f, -0.3f, 0.45f), new Vector3(8f, 6f, 0f));
            yield return VRTestRig.Wait(0.6f);
            string V(Vector3 v) => v.ToString("F3");
            Assert.Less(Vector3.Distance(ext.NozzlePivot.position, left.GripAttach.position), 0.12f, "nozzle does not follow the hose hand: tracked=" +
                V(left.Tracked.position) + " hand=" + V(left.transform.position) + " grip=" + V(left.GripAttach.position) +
                " handAttach=" + (hose.HandAttach != null ? V(hose.HandAttach.position) + " " + hose.HandAttach.name : "null") +
                " nozzle=" + V(ext.NozzlePivot.position) + " hoseRoot=" + (hose.HoseRoot != null ? V(hose.HoseRoot.position) : "null") +
                " blocked=" + left.Blocked);
            yield return ScenarioPlayTests.Shot("VR_Hands_Extinguisher", VRTestRig.Origin.Camera);
            yield return Release(left, hose);
            yield return Release(right, ext);
        }

        [UnityTest]
        public IEnumerator Hand_PushedIntoWall_StaysOutside()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            var hand = VRHand.Right;
            Vector3 head = VRTestRig.Head.position;
            Vector3 dir = Vector3.zero; float wall = 0f;
            for (int i = 0; i < 16 && dir == Vector3.zero; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                if (Physics.Raycast(head - Vector3.up * 0.3f, d, out var hit, 2.5f, VRTestRig.Body.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && hit.collider.attachedRigidbody == null && hit.distance > 0.45f && Mathf.Abs(hit.normal.y) < 0.2f)
                { dir = d; wall = hit.distance; }
            }
            Assert.AreNotEqual(Vector3.zero, dir, "no wall around the spawn");
            Vector3 origin = head - Vector3.up * 0.3f;
            Quaternion rot = Quaternion.LookRotation(dir);
            hand.Tracked.SetPositionAndRotation(origin + dir * 0.2f, rot);
            hand.SnapToTracked();
            float maxDepth = float.MinValue;
            for (int f = 0; f <= 40; f++)
            {
                hand.Tracked.SetPositionAndRotation(origin + dir * Mathf.Lerp(0.2f, wall + 0.4f, f / 40f), rot);
                yield return null;
                maxDepth = Mathf.Max(maxDepth, Vector3.Dot(hand.transform.position - origin, dir) - wall);
            }
            Assert.IsTrue(hand.Blocked, "hand not reported blocked");
            Assert.LessOrEqual(maxDepth, 0.005f, "visual hand entered the wall");
            // Real hand far behind the wall: still no snap through.
            hand.Tracked.position = origin + dir * (wall + 1.2f);
            yield return null; yield return null;
            Assert.LessOrEqual(Vector3.Dot(hand.transform.position - origin, dir) - wall, 0.005f, "hand snapped through the wall");
            // Back in free space: the hand catches up at once.
            hand.Tracked.position = origin + dir * 0.25f;
            yield return null; yield return null;
            Assert.Less(Vector3.Distance(hand.transform.position, hand.Tracked.position), 0.01f, "hand did not catch up");
        }

        [UnityTest]
        public IEnumerator Screenshots_VRCamera_StandingAndCrouching()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(12f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.2f, -0.3f, 0.38f), new Vector3(-10f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.2f, -0.3f, 0.38f), new Vector3(-10f, 0f, 0f));
            VRHand.Right.GripOverride = 0.2f; VRHand.Left.GripOverride = 0.9f;
            yield return VRTestRig.Wait(0.6f);
            yield return ScenarioPlayTests.Shot("VR_Standing", VRTestRig.Origin.Camera);
            VRTestRig.SetHead(new Vector3(0f, 0.85f, 0.1f), new Vector3(8f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Right, new Vector3(0.18f, -0.25f, 0.35f), new Vector3(0f, 0f, 0f));
            VRTestRig.PlaceHand(VRHand.Left, new Vector3(-0.18f, -0.25f, 0.35f), new Vector3(0f, 0f, 0f));
            yield return VRTestRig.Wait(0.6f);
            Assert.AreEqual(Stance.Crouch, VRTestRig.Body.Stance);
            yield return ScenarioPlayTests.Shot("VR_Crouching", VRTestRig.Origin.Camera);
        }
    }
}
