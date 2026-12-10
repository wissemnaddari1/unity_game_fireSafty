using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Project.Core;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

namespace Project.Tests
{
    /// <summary>
    /// V1 grounding (section 8.1 a/b): head pitch ±85°, roll, physical crouch/crawl/stand never move the rig or lift it
    /// off the floor; stick movement is yaw-only; walking physically into walls and desks never puts the player inside
    /// geometry. Driven with scripted head poses (no headset in batch mode).
    /// </summary>
    public class VRGroundingTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            VRTestRig.Cleanup();
            yield return null;
        }

        IEnumerator Settle()
        {
            yield return VRTestRig.Until(() => ScenarioRunner.Instance != null && ScenarioRunner.Instance.Phase != ScenarioPhase.Idle, 3f);
            yield return VRTestRig.Wait(0.6f);
        }

        [UnityTest]
        public IEnumerator HeadPitchRollAndPosture_NeverMoveOrLiftTheRig()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            var body = VRTestRig.Body;
            Transform rig = body.transform;
            Vector3 start = rig.position;
            float floor = VRTestRig.FloorUnder(start);
            Assert.That(Mathf.Abs(start.y - floor), Is.LessThan(0.01f), "rig not on the floor at start");

            // (pose, eye height, expected stance) for ~10 s in total.
            var poses = new (Vector3 euler, float eye, Stance stance)[]
            {
                (new Vector3(85f, 0f, 0f), 1.65f, Stance.Stand),
                (new Vector3(-85f, 0f, 0f), 1.65f, Stance.Stand),
                (new Vector3(30f, 120f, 35f), 1.7f, Stance.Stand),
                (new Vector3(-85f, -60f, -20f), 0.9f, Stance.Crouch),
                (new Vector3(85f, 200f, 0f), 0.5f, Stance.Crawl),
                (new Vector3(0f, 0f, 0f), 1.8f, Stance.Stand),
            };
            float maxXZ = 0f, maxY = 0f;
            foreach (var p in poses)
            {
                VRTestRig.SetHead(new Vector3(0f, p.eye, 0f), p.euler);
                float t = 0f;
                while (t < 1.7f)
                {
                    t += Time.deltaTime;
                    yield return null;
                    Vector3 d = rig.position - start;
                    maxXZ = Mathf.Max(maxXZ, new Vector2(d.x, d.z).magnitude);
                    maxY = Mathf.Max(maxY, Mathf.Abs(rig.position.y - floor));
                }
                Assert.AreEqual(p.stance, body.Stance, "stance at eye height " + p.eye);
                Assert.AreEqual(p.stance, PlayerLocator.Stance, "published stance");
                Assert.That(body.Capsule.height, Is.EqualTo(Mathf.Clamp(p.eye, VRBodyController.MinHeight, VRBodyController.MaxHeight)).Within(0.01f));
            }
            Assert.That(maxXZ, Is.LessThan(0.01f), "rig drifted horizontally");
            Assert.That(maxY, Is.LessThan(0.01f), "rig left the floor");
            Assert.IsTrue(body.Grounded);
        }

        [UnityTest]
        public IEnumerator StickMovement_IsYawOnly_EvenLookingStraightUpOrDown()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            var move = Object.FindAnyObjectByType<ContinuousMoveProvider>();
            Assert.IsNotNull(move, "no continuous move provider");
            Assert.IsFalse(move.enableFly, "fly must be off");
            var compute = typeof(ContinuousMoveProvider).GetMethod("ComputeDesiredMove", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(compute);
            foreach (float pitch in new[] { 85f, -85f, 0f })
            {
                VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), new Vector3(pitch, 37f, 0f));
                yield return null;
                var v = (Vector3)compute.Invoke(move, new object[] { new Vector2(0f, 1f) });
                Assert.That(Mathf.Abs(v.y), Is.LessThan(1e-4f), "vertical move at pitch " + pitch);
                Assert.That(new Vector2(v.x, v.z).sqrMagnitude, Is.GreaterThan(0f), "no forward move at pitch " + pitch);
            }
        }

        [UnityTest]
        public IEnumerator SeatedStickClick_LowersOnlyTheCamera()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            var body = VRTestRig.Body;
            float y0 = body.transform.position.y;
            VRInputMap.Instance.Simulate(VRButton.CrouchToggle, Handedness.Left);
            yield return VRTestRig.Wait(0.3f);
            Assert.AreEqual(Stance.Crouch, body.Stance);
            VRInputMap.Instance.Simulate(VRButton.CrawlToggle, Handedness.Right);
            yield return VRTestRig.Wait(0.3f);
            Assert.AreEqual(Stance.Crawl, body.Stance);
            VRInputMap.Instance.Simulate(VRButton.CrawlToggle, Handedness.Right);
            yield return VRTestRig.Wait(0.3f);
            Assert.AreEqual(Stance.Crouch, body.Stance, "leaving crawl goes to crouch");
            VRInputMap.Instance.Simulate(VRButton.CrouchToggle, Handedness.Left);
            yield return VRTestRig.Wait(0.3f);
            Assert.AreEqual(Stance.Stand, body.Stance);
            Assert.That(Mathf.Abs(body.transform.position.y - y0), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator WalkingPhysicallyIntoWallsAndDesks_NeverEntersGeometry()
        {
            yield return VRTestRig.Load("F1");
            yield return Settle();
            var body = VRTestRig.Body;
            int tested = 0;
            // Nearest obstacles around the spawn (walls, desks): walk straight through each of them.
            for (int k = 0; k < 8 && tested < 3; k++)
            {
                VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
                yield return null;
                Vector3 dirLocal = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                Vector3 dirWorld = body.transform.TransformDirection(dirLocal);
                Vector3 from = VRTestRig.Head.position + Vector3.down * 0.7f; // hip height: hits desks and walls
                if (!Physics.SphereCast(from, 0.05f, dirWorld, out RaycastHit hit, 3f, body.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                var rb = hit.collider.attachedRigidbody;
                if (rb != null && !rb.isKinematic) continue;
                tested++;
                Vector3 rigStart = body.transform.position;
                Vector3 local = new Vector3(0f, 1.65f, 0f);
                int frames = Mathf.CeilToInt((hit.distance + 1.2f) / 0.01f);
                for (int f = 0; f < frames; f++)
                {
                    local += dirLocal * 0.01f;
                    VRTestRig.SetHead(local, new Vector3(10f, k * 45f, 0f));
                    yield return null;
                    AssertOutside(body, hit.collider.name);
                }
                Assert.That(body.LastPushBack.y, Is.EqualTo(0f), "push-back must be horizontal");
                // Back to the start for the next obstacle.
                body.transform.position = rigStart;
                Physics.SyncTransforms();
            }
            Assert.That(tested, Is.GreaterThan(0), "no obstacle found near the spawn");
        }

        static void AssertOutside(VRBodyController body, string obstacle)
        {
            var head = VRTestRig.Head;
            Vector3 local = body.transform.InverseTransformPoint(head.position);
            float h = Mathf.Clamp(local.y, VRBodyController.MinHeight, VRBodyController.MaxHeight);
            const float r = 0.16f; // slightly inside the 0.18 m capsule: contact is fine, penetration is not
            Vector3 a = body.transform.TransformPoint(new Vector3(local.x, 0.35f + 0.18f, local.z));
            Vector3 b = body.transform.TransformPoint(new Vector3(local.x, Mathf.Max(0.53f, h - 0.18f), local.z));
            foreach (var c in Physics.OverlapCapsule(a, b, r, body.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(body.transform)) continue;
                var rb = c.attachedRigidbody;
                if (rb != null && !rb.isKinematic) continue;
                // Carried in a hand or a body socket (phone in the chest pocket, belt items): rides with the player,
                // as VRBodyController.Blocks treats it.
                var xi = c.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
                if (xi != null && xi.isSelected) continue;
                Assert.Fail("body inside " + c.name + " while walking into " + obstacle + " (head " + head.position + ")");
            }
            foreach (var c in Physics.OverlapSphere(head.position, 0.08f, body.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(body.transform)) continue;
                var rb = c.attachedRigidbody;
                if (rb != null && !rb.isKinematic) continue;
                // Carried in a hand or a body socket (phone in the chest pocket, belt items): rides with the player,
                // as VRBodyController.Blocks treats it.
                var xi = c.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
                if (xi != null && xi.isSelected) continue;
                if (body.HeadBlocked) continue; // vertical overlap (desk top / ceiling) is faded to black, not pushed
                Assert.Fail("head inside " + c.name + " while walking into " + obstacle);
            }
        }
    }
}
