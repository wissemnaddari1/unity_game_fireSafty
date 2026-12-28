using System.Collections;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.Tests
{
    /// <summary>
    /// As reported from play: the fire blanket could not be taken, the gas lever turned the wrong way, and a colleague told
    /// "follow me" stayed behind the player's back for good (no way to tell him to go out on his own).
    /// </summary>
    public class KitchenGrabPlayTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null) { h.GripOverride = -1f; h.TriggerOverride = -1f; }
            VRTestRig.Cleanup();
            yield return null;
        }

        static IEnumerator Kitchen()
        {
            yield return VRTestRig.Load("F2", TrainingMode.Guided);
            yield return VRTestRig.Wait(0.8f);
        }

        /// <summary>Hand on a point of the wall case (offsets from the case centre, in its frame), grip, taken?</summary>
        static IEnumerator TryNear(FireBlanket b, VRHand hand, Vector3 world)
        {
            VRTestRig.PlaceGrabPoint(hand, world, Quaternion.LookRotation(Vector3.ProjectOnPlane(VRTestRig.Head.forward, Vector3.up), Vector3.up));
            yield return VRTestRig.Wait(0.3f);
            VRTestRig.Grip(hand, true);
            yield return VRTestRig.Until(() => b.IsHeld, 0.6f);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Blanket_TakenAnywhereOnItsCase_ByHandOrRay()
        {
            var fails = new System.Text.StringBuilder();
            string[] names = { "tabs", "case centre", "case top", "case left edge", "case right edge", "ray at the case, 1 m", "ray at the tabs, 1 m" };
            for (int i = 0; i < names.Length; i++)
            {
                yield return Kitchen();
                var b = Object.FindAnyObjectByType<FireBlanket>();
                Assert.IsNotNull(b);
                var box = b.transform.parent.Find("Case");
                yield return VRTestRig.StandInFrontOf(b.transform, i >= 5 ? 1.2f : 0.55f);
                var hand = VRHand.Right;
                Vector3 c = box.position + box.forward * 0.05f;
                Vector3 at = i == 0 || i == 6 ? b.GripPoint.position : i == 1 || i == 5 ? c : i == 2 ? c + Vector3.up * 0.13f : c + box.right * (i == 3 ? -0.13f : 0.13f);
                if (i < 5) yield return TryNear(b, hand, at);
                else
                {
                    Vector3 from = VRTestRig.Head.position + VRTestRig.Head.rotation * new Vector3(0.15f, -0.25f, 0.3f);
                    hand.Tracked.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
                    hand.SnapToTracked();
                    yield return VRTestRig.Wait(0.3f);
                    // The ray leaves from the interactor's own origin: aim that one.
                    yield return VRTestRig.Wait(0.2f);
                    var gi = hand.GrabInteractor;
                    fails.Append(gi.IsHovering(b.GetComponent<XRGrabInteractable>()) ? "" : "[" + names[i] + " not hovered] ");
                    VRTestRig.Grip(hand, true);
                    yield return VRTestRig.Until(() => b.IsHeld, 0.6f);
                }
                if (!b.IsHeld) fails.Append(names[i]).Append("; ");
                VRTestRig.Grip(hand, false);
                yield return null;
            }
            Assert.IsEmpty(fails.ToString(), "blanket not taken at: " + fails);
        }

        sealed class FakeHand : IInteractor
        {
            public InteractorKind Kind => InteractorKind.XRController;
            public Handedness Hand => Handedness.Right;
            public Transform AttachPoint => null;
            public Transform ViewOrigin => null;
            public void SendHaptic(float amplitude, float duration) { }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator GasLever_SweepsAcrossThePipe_FlatAgainstTheWall()
        {
            yield return Kitchen();
            var v = Object.FindAnyObjectByType<GasValve>();
            Assert.IsNotNull(v);
            // The lever: its farthest point from the axis, seen in the frame of the valve (Z = out of the wall, Y = along the pipe).
            Vector3 Tip()
            {
                Vector3 tip = Vector3.zero;
                foreach (var mf in v.Handle.GetComponentsInChildren<MeshFilter>())
                    foreach (var p in mf.sharedMesh.vertices)
                    {
                        Vector3 l = v.transform.InverseTransformVector(mf.transform.TransformPoint(p) - v.Handle.position);
                        if (new Vector2(l.x, l.y).sqrMagnitude > new Vector2(tip.x, tip.y).sqrMagnitude) tip = l;
                    }
                return tip;
            }
            Vector3 open = Tip();
            Assert.Greater(Mathf.Abs(open.y), Mathf.Abs(open.x) * 2f, "open = along the pipe, was " + open.ToString("F3"));
            var hand = new FakeHand();
            float minZ = open.z, maxZ = open.z;
            v.UseStarted(hand);
            v.UseEnded(hand);
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) { yield return null; float z = Tip().z; minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z); }
            Assert.IsTrue(v.IsClosed);
            Vector3 closed = Tip();
            Assert.Greater(Mathf.Abs(closed.x), Mathf.Abs(closed.y) * 2f, "closed = across the pipe, was " + closed.ToString("F3"));
            Assert.Less(maxZ - minZ, 0.03f, "the lever swings out of the wall plane");
            yield return VRTestRig.StandInFrontOf(v.transform, 0.9f);
            VRTestRig.SetHead(VRTestRig.Head.localPosition, new Vector3(38f, 0f, 0f));
            yield return null;
            yield return ScenarioPlayTests.Shot("GasLever_Closed");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Follower_CanBeFacedAgain_AndToldToGoOutAlone()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Guided);
            yield return VRTestRig.Wait(0.8f);
            NpcAgent npc = null;
            foreach (var n in Object.FindObjectsByType<NpcAgent>())
                if (n.Personality == NpcPersonality.Cooperative && n.State != NpcState.Incapacitated) { npc = n; break; }
            Assert.IsNotNull(npc);
            foreach (var n in Object.FindObjectsByType<NpcAgent>()) if (n != npc) n.gameObject.SetActive(false);
            AlarmSystem.Instance.Trigger(AlarmSource.Scenario, "test");
            npc.TeleportTo(new Vector3(9f, 0f, 8.2f), 90f);
            yield return VRTestRig.StandAt(new Vector3(12.5f, 0f, 8.2f), Vector3.right);
            npc.Instruct(null, true);
            float Gap() { Vector3 d = npc.transform.position - VRTestRig.Head.position; d.y = 0f; return d.magnitude; }
            yield return VRTestRig.Until(() => Gap() < NpcAgent.FollowStop + 0.25f, 10f);
            Assert.Less(Gap(), NpcAgent.FollowStop + 0.3f, "does not come to the player");
            yield return VRTestRig.Wait(0.8f);
            // The player turns round on the spot: he stays where he is instead of circling to the back.
            Vector3 stood = npc.transform.position;
            for (int yaw = 90; yaw <= 270; yaw += 15) { VRTestRig.SetHead(VRTestRig.Head.localPosition, new Vector3(0f, yaw - 90f, 0f)); yield return VRTestRig.Wait(0.1f); }
            yield return VRTestRig.Wait(0.6f);
            Assert.Less(Vector3.Distance(stood, npc.transform.position), 0.3f, "walked round to the player's back");
            Vector3 to = npc.transform.position - VRTestRig.Head.position; to.y = 0f;
            yield return VRTestRig.StandAt(new Vector3(VRTestRig.Head.position.x, 0f, VRTestRig.Head.position.z), to);
            System.Func<bool> menu = () => VRNpcRadial.Instance != null && VRNpcRadial.Instance.Visible && VRNpcRadial.Instance.Target != null && VRNpcRadial.Instance.Target.GetComponent<NpcAgent>() == npc;
            yield return VRTestRig.Until(menu, 3f);
            Assert.IsTrue(menu(), "the colleague menu does not open on the follower, " + Gap().ToString("F2") + " m away");
            Assert.Less(Vector3.Angle(npc.transform.forward, -to), 35f, "does not face the player");
            yield return ScenarioPlayTests.Shot("Follower_Menu");
            VRNpcRadial.Instance.Choose(VRNpcRadial.Option.Exit, new FakeHand());
            yield return VRTestRig.Until(() => npc.State == NpcState.Evacuating, 1f);
            Assert.AreEqual(NpcState.Evacuating, npc.State);
            stood = npc.transform.position;
            yield return VRTestRig.Wait(3f);
            Assert.Greater(Vector3.Distance(stood, npc.transform.position), 1f, "does not leave on his own");
        }

        /// <summary>
        /// As reported from play: colleagues told "follow me" left the player at the door and walked another way alone, and
        /// the headcount stopped at 9 / 12 because the others were still waiting at their desks for a word.
        /// </summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator Followers_StayWithThePlayerOutside_AndNobodyIsLeftInside()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Guided);
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => ScenarioRunner.Instance.Phase == ScenarioPhase.Running, 20f);
            Time.timeScale = 2f;
            DebrisSpot.DisarmAll();
            var dir = BuildingDirectory.Instance; var ap = AssemblyPoint.Instance;
            yield return VRTestRig.StandAt(new Vector3(12.5f, 0f, 8.2f), Vector3.right);
            AlarmSystem.Instance.Trigger(AlarmSource.ManualCallPoint, "test");
            yield return VRTestRig.Wait(6f);
            Assert.AreEqual(3, ScenarioRunner.WaitingForWord(), "colleagues who wait for a word");
            var led = new System.Collections.Generic.List<NpcAgent>();
            foreach (var n in EvacuationRegistry.All) if (n.Personality == NpcPersonality.Guideable) led.Add(n);
            Assert.AreEqual(2, led.Count);
            for (int i = 0; i < led.Count; i++) { led[i].TeleportTo(new Vector3(10f - i * 1.2f, 0f, 8.2f), 90f); led[i].Instruct(null, true); }
            Assert.AreEqual(1, ScenarioRunner.WaitingForWord(), "one word is not enough for everybody");

            // Out by the east exit, round the building and on to the assembly point, at the player's walking speed.
            var log = new System.Text.StringBuilder(); var bad = new System.Text.StringBuilder();
            var wasOut = new bool[led.Count]; var gap = new float[led.Count]; var where = new string[led.Count];
            Vector3 at = new Vector3(12.5f, 0f, 8.2f);
            var stops = new[] { new Vector3(28.6f, 0f, 8.2f), new Vector3(33f, 0f, 8.2f), new Vector3(33f, 0f, -3f), ap.transform.position + new Vector3(1f, 0f, 2f) };
            for (int s = 0; s < stops.Length; s++)
            {
                while ((stops[s] - at).magnitude > 0.05f)
                {
                    Vector3 step = Vector3.MoveTowards(at, stops[s], 2.5f * Time.deltaTime);
                    Vector3 go = stops[s] - at;
                    at = step;
                    VRTestRig.Body.WarpHeadTo(at, Quaternion.LookRotation(go).eulerAngles.y);
                    for (int i = 0; i < led.Count; i++)
                    {
                        Vector3 p = led[i].transform.position; float d = Vector3.Distance(p, at);
                        bool isOut = dir.IsOutside(p);
                        if (wasOut[i] && !isOut) bad.Append("\n").Append(led[i].name).Append(" went back in at ").Append(p.ToString("F1"));
                        wasOut[i] |= isOut;
                        if (!isOut || !dir.IsOutside(at)) continue;
                        if (d > gap[i]) { gap[i] = d; where[i] = p.ToString("F1") + " player " + at.ToString("F1"); }
                        if (led[i].State != NpcState.Following && !ap.Contains(p) && !ap.Contains(at)) bad.Append("\n").Append(led[i].name).Append(" left the player: ").Append(led[i].State).Append(" at ").Append(p.ToString("F1"));
                    }
                    if (bad.Length > 600) break;
                    yield return null;
                }
                foreach (var n in led) log.Append(" | stop ").Append(s).Append(' ').Append(n.name).Append(' ').Append(n.State).Append(' ').Append(n.transform.position.ToString("F1"));
                if (s != 2) continue;
                yield return VRTestRig.Wait(2f);
                Vector3 back = led[0].transform.position - at; back.y = 0f;
                yield return VRTestRig.StandAt(at, back);
                yield return VRTestRig.Wait(1.5f);
                yield return ScenarioPlayTests.Shot("Followers_Outside", VRTestRig.Origin.Camera);
            }
            Debug.Log("[FOLLOW] largest gap outside " + gap[0].ToString("F1") + " / " + gap[1].ToString("F1") + " m, at " + where[0] + " / " + where[1] + log);
            Assert.IsEmpty(bad.ToString(), "followers:" + bad);
            foreach (float g in gap) { Assert.Greater(g, 0f, "a follower never came out"); Assert.Less(g, 7f, "a follower is left behind"); }

            // Everybody arrives, also the one nobody spoke to.
            int all = 0;
            foreach (var n in EvacuationRegistry.All) if (n.Personality != NpcPersonality.Victim) all++;
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => EvacuationRegistry.CountAtAssembly() >= all, 150f);
            Time.timeScale = 1f;
            Assert.AreEqual(all, EvacuationRegistry.CountAtAssembly(), "missing: " + EvacuationRegistry.MissingNames());
            Assert.AreEqual(1, DecisionLog.Shared.CountByCode("NPC_NOT_TOLD"), "the colleague left without a word is not in the report");

            // The entrance from outside, both leaves open: nothing across it.
            int leaves = 0;
            foreach (var d in Object.FindObjectsByType<FireDoor>())
                if (VRTestRig.Path(d.transform).Contains("Door_MainEntrance")) { leaves++; d.OpenFor(20f); }
            Assert.AreEqual(2, leaves, "leaves of the main entrance");
            yield return VRTestRig.StandAt(new Vector3(4.6f, 0f, -2.6f), new Vector3(-0.5f, 0f, 1f));
            VRTestRig.SetHead(VRTestRig.Head.localPosition, new Vector3(30f, VRTestRig.Head.localEulerAngles.y, 0f));
            yield return VRTestRig.Wait(2.5f);
            yield return ScenarioPlayTests.Shot("Entrance_Open", VRTestRig.Origin.Camera);

            // The ambulance parked on the road, as seen (zoomed) from the assembly point: on its wheels.
            var amb = GameObject.Find("Ambulance").transform;
            float low = float.MaxValue, ground = float.MinValue;
            foreach (var mr in amb.GetComponentsInChildren<MeshRenderer>()) low = Mathf.Min(low, mr.bounds.min.y);
            foreach (var hit in Physics.RaycastAll(amb.position + Vector3.up * 6f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(amb)) ground = Mathf.Max(ground, hit.point.y);
            yield return VRTestRig.StandAt(ap.transform.position + new Vector3(0f, 0f, 1f), amb.position - ap.transform.position);
            VRTestRig.Origin.Camera.fieldOfView = 14f;
            yield return VRTestRig.Wait(1f);
            yield return ScenarioPlayTests.Shot("Ambulance_FromAssembly", VRTestRig.Origin.Camera);
            Debug.Log("[FOLLOW] ambulance on the road: lowest point " + low.ToString("F3") + " ground " + ground.ToString("F3"));
            Assert.AreEqual(ground, low, 0.06f, "the parked ambulance does not stand on the ground");
        }
    }
}
