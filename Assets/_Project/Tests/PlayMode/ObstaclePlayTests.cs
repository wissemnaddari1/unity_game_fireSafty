using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.TestTools;

namespace Project.Tests
{
    /// <summary>
    /// Burning debris on the evacuation route, in every level: it falls in front of the player, really blocks the
    /// passage, holds the colleagues back, and is carried away piece by piece with the VR hand.
    /// </summary>
    public class ObstaclePlayTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null) { h.GripOverride = -1f; h.TriggerOverride = -1f; }
            VRTestRig.Cleanup();
            yield return null;
        }

        static DebrisSpot Spot(string name)
        {
            foreach (var s in DebrisSpot.All) if (s.name == name) return s;
            Assert.Fail("no debris spot " + name);
            return null;
        }

        static IEnumerator Level(string id)
        {
            yield return VRTestRig.Load(id, TrainingMode.Guided);
            yield return VRTestRig.Until(() => ScenarioRunner.Instance.Phase == ScenarioPhase.Running, 15f);
            Assert.AreEqual(ScenarioPhase.Running, ScenarioRunner.Instance.Phase, id + " did not start");
        }

        /// <summary>Player in front of the spot (side of the spot's local Z), alarm on, steps done: it comes down.</summary>
        static IEnumerator Bring(DebrisSpot s, float side, float distance)
        {
            foreach (var p in s.Pieces)
            {
                Assert.AreEqual(DebrisPiece.Phase.Dormant, p.State);
                Assert.Less(p.transform.position.y, -10f, p.name + " must wait out of sight");
            }
            AlarmSystem.Instance.Trigger(AlarmSource.Scenario, "test");
            Vector3 n = s.transform.forward * side;
            yield return VRTestRig.StandAt(s.transform.position + n * distance, -n);
            yield return VRTestRig.Wait(0.5f);
            if (s.ArmedFor < s.OrAfterSeconds - 0.5f) Assert.AreEqual(DebrisSpot.Phase.Armed, s.State, s.name + " must not fall before the level has got that far");
            DebrisSpot.StepsDone = 20;
            bool warned = s.State == DebrisSpot.Phase.Warning;
            yield return VRTestRig.Until(() => warned |= s.State == DebrisSpot.Phase.Warning, 1f);
            Assert.IsTrue(warned, s.name + " gives no warning: " + s.State);
            yield return VRTestRig.Until(() => s.IsBlocking, 5f);
            Assert.IsTrue(s.IsBlocking, s.name + " did not fall: " + s.State);
            DebrisSpot.StepsDone = 0; // only this one
            Assert.AreEqual(s.Pieces.Count, s.Remaining, s.name + ": every piece lies in the passage");
            foreach (var p in s.Pieces) Assert.IsTrue(p.IsBurning, p.name + " does not burn");
        }

        /// <summary>No way through: a body-wide capsule crossing the passage hits a piece in every lane.</summary>
        static void AssertBlocksPassage(DebrisSpot s)
        {
            Physics.SyncTransforms();
            int mask = 1 << LayerMask.NameToLayer("Interactable");
            var free = new List<string>();
            for (float x = -s.Zone.x * 0.5f + 0.2f; x <= s.Zone.x * 0.5f - 0.2f; x += 0.1f)
            {
                Vector3 a = s.transform.TransformPoint(new Vector3(x, 0.55f, s.Zone.z));
                if (!Physics.CapsuleCast(a, a + Vector3.up * 0.9f, 0.18f, -s.transform.forward, s.Zone.z * 2f, mask)) free.Add(x.ToString("F1"));
            }
            Assert.IsEmpty(free, s.name + " leaves a gap at x = " + string.Join(", ", free));
        }

        /// <summary>Takes every piece with the right hand, steps back with it and lets it go beside the way.</summary>
        static IEnumerator Clear(DebrisSpot s, float side)
        {
            Vector3 n = s.transform.forward * side;
            var hand = VRHand.Right;
            int k = 0;
            foreach (var p in s.Pieces)
            {
                Assert.IsTrue(s.IsBlocking, s.name + " counted as clear with " + p.name + " still there");
                Vector3 at = p.GetComponent<Collider>().bounds.center;
                Vector3 stand = at + n * 0.75f; stand.y = s.transform.position.y;
                yield return VRTestRig.StandAt(stand, -n);
                yield return VRTestRig.GrabWith(hand, p, p.GripPoint);
                Assert.IsTrue(p.IsHeld);
                bool route = s.Type == DebrisSpot.Kind.Route; // along the corridor / back into the building
                yield return VRTestRig.StandAt(s.transform.position + (route ? s.transform.right * (1.6f + 0.25f * k) + n * 0.5f : n * (2.3f + 0.25f * k)), route ? s.transform.right : n);
                VRTestRig.PlaceHand(hand, new Vector3(0.1f, -0.7f, 0.5f), Vector3.zero);
                yield return VRTestRig.Wait(0.4f);
                VRTestRig.Grip(hand, false);
                yield return VRTestRig.Wait(0.8f);
                Assert.IsFalse(p.IsHeld);
                Assert.Greater(p.transform.position.y, s.transform.position.y - 0.05f, p.name + " fell through the floor");
                k++;
            }
            yield return VRTestRig.Until(() => s.State == DebrisSpot.Phase.Cleared, 2f);
            Assert.AreEqual(DebrisSpot.Phase.Cleared, s.State, s.name + " still blocked, " + s.Remaining + " left");
        }

        static IEnumerator FallAndClear(string spot, float side, string shot)
        {
            var s = Spot(spot);
            // The corridor is 2.4 m wide: right in front of the doors, further away at the exits.
            yield return Bring(s, side, s.Type == DebrisSpot.Kind.Route ? 1.35f : 2.4f);
            VRTestRig.SetHead(VRTestRig.Head.localPosition, new Vector3(22f, 0f, 0f));
            yield return VRTestRig.Wait(0.8f);
            yield return ScenarioPlayTests.Shot("Obstacle_" + shot);
            AssertBlocksPassage(s);
            float heat = PlayerHealth.Instance != null ? PlayerHealth.Instance.HeatDamage : 0f;
            yield return Clear(s, side);
            if (PlayerHealth.Instance != null) Assert.AreEqual(heat, PlayerHealth.Instance.HeatDamage, 0.5f, "carrying the pieces away must not burn the player");
            yield return ScenarioPlayTests.Shot("Obstacle_" + shot + "_Cleared");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator F1_OfficeDoor_AndMainExit_FallAndAreClearedByHand()
        {
            yield return Level("F1");
            yield return FallAndClear("Debris_OfficeDoorA", 1f, "F1_OfficeDoor");
            yield return FallAndClear("Debris_ExitMain", 1f, "F1_MainExit");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator F2_KitchenDoor_AndEastExit_FallAndAreClearedByHand()
        {
            yield return Level("F2");
            yield return FallAndClear("Debris_KitchenDoor", 1f, "F2_KitchenDoor");
            yield return FallAndClear("Debris_ExitEast", -1f, "F2_EastExit");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator F3_OfficeDoor_AndNorthExit_FallAndAreClearedByHand()
        {
            yield return Level("F3");
            yield return FallAndClear("Debris_OfficeDoorB", 1f, "F3_OfficeDoor");
            yield return FallAndClear("Debris_ExitNorth", -1f, "F3_NorthExit");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator EveryLevel_ArmsAnObstacleOnTheWayAndAtTheEnd()
        {
            foreach (string id in new[] { "F1", "F2", "F3" })
            {
                yield return Level(id);
                int route = 0, exit = 0;
                foreach (var s in DebrisSpot.All)
                    if (s.State == DebrisSpot.Phase.Armed) { if (s.Type == DebrisSpot.Kind.Route) route++; else exit++; }
                Assert.Greater(route, 0, id + ": nothing on the way");
                Assert.Greater(exit, 1, id + ": nothing at the exits");
                foreach (var e in BuildingDirectory.Instance.Exits)
                {
                    if (e.Blocked) continue;
                    bool has = false;
                    foreach (var s in DebrisSpot.All) has |= s.State == DebrisSpot.Phase.Armed && s.Type == DebrisSpot.Kind.Exit && Vector3.Distance(s.transform.position, e.transform.position) < 2.5f;
                    Assert.IsTrue(has, id + ": no obstacle at the open exit " + e.name);
                }
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Desktop_DebrisIsAimedAt_Taken_AndDroppedAside()
        {
            PlayerModeController.Override = StartupPlatform.Desktop;
            GameSession.PendingScenario = "F1";
            GameSession.Mode = TrainingMode.Guided;
            GameSession.PendingDemoTask = null;
            UnityEngine.SceneManagement.SceneManager.LoadScene("FireBuilding");
            yield return null;
            yield return VRTestRig.Until(() => ScenarioRunner.Instance.Phase == ScenarioPhase.Running, 15f);
            Assert.IsFalse(PlayerLocator.IsVR);
            var s = Spot("Debris_OfficeDoorA");
            AlarmSystem.Instance.Trigger(AlarmSource.Scenario, "test");
            Vector3 front = s.transform.position + new Vector3(0f, 0f, 1.3f);
            PlayerModeController.Instance.Warp(front, 180f);
            yield return null;
            DebrisSpot.StepsDone = 20;
            yield return VRTestRig.Until(() => s.IsBlocking, 7f);
            Assert.IsTrue(s.IsBlocking, "did not fall: " + s.State);
            DebrisSpot.StepsDone = 0;
            yield return VRTestRig.Wait(0.6f);

            var di = DesktopInteractor.Active;
            var eye = new GameObject("TestEye").transform;
            var oldEye = di.ViewOrigin;
            var grab = typeof(DesktopInteractor).GetMethod("Grab", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            for (int k = 0; k < s.Pieces.Count; k++)
            {
                PlayerModeController.Instance.Warp(front, 180f);
                yield return VRTestRig.Wait(1.7f); // the pile has settled
                DebrisPiece aimed = null;
                foreach (var p in s.Pieces) if (p.State == DebrisPiece.Phase.Resting) { aimed = p; break; }
                Assert.IsNotNull(aimed);
                eye.position = front + Vector3.up * 1.6f;
                eye.LookAt(aimed.GetComponent<Collider>().bounds.center);
                di.SetViewOrigin(eye);
                yield return VRTestRig.Until(() => di.Hovered is DebrisPiece, 1f);
                var piece = di.Hovered as DebrisPiece;
                Assert.IsNotNull(piece, "aiming at " + aimed.name + " does not offer it (E)");
                grab.Invoke(di, new object[] { piece });
                Assert.IsTrue(piece.IsHeld);
                di.SetViewOrigin(oldEye);
                PlayerModeController.Instance.Warp(s.transform.position + new Vector3(2.4f + 0.3f * k, 0f, 0.5f), 90f);
                yield return VRTestRig.Wait(0.4f);
                di.Release();
                yield return VRTestRig.Wait(0.8f);
                Assert.Greater(piece.transform.position.y, -0.05f, piece.name + " fell through the floor");
            }
            Object.Destroy(eye.gameObject);
            yield return VRTestRig.Until(() => s.State == DebrisSpot.Phase.Cleared, 2f);
            Assert.AreEqual(DebrisSpot.Phase.Cleared, s.State, s.Remaining + " left");
        }

        static NpcAgent Colleague()
        {
            NpcAgent best = null; // always the same one, whatever order Unity lists them in
            foreach (var n in Object.FindObjectsByType<NpcAgent>())
                if (n.Personality == NpcPersonality.Cooperative && n.State != NpcState.Incapacitated && (best == null || string.CompareOrdinal(n.name, best.name) < 0)) best = n;
            Assert.IsNotNull(best, "no colleague");
            return best;
        }

        /// <summary>Sends a colleague off from a given place (first up from the chair, if they sit).</summary>
        static IEnumerator SendFrom(NpcAgent npc, Vector3 from, float yaw, bool follow)
        {
            npc.Instruct(null, !follow);
            yield return VRTestRig.Until(() => npc.Seating == null || !npc.Seating.IsSeated && !npc.Seating.Busy, 8f);
            yield return VRTestRig.Wait(0.3f);
            npc.TeleportTo(from, yaw);
            yield return null;
            npc.Instruct(null, follow);
        }

        /// <summary>Waits until the colleague stands at the debris; on failure says where they went.</summary>
        static IEnumerator Reaches(NpcAgent npc, DebrisSpot s, float seconds)
        {
            var agent = npc.GetComponent<UnityEngine.AI.NavMeshAgent>();
            var trace = new System.Text.StringBuilder();
            for (float t = 0f, next = 0f; t < seconds && npc.WaitingAt != s; t += Time.deltaTime)
            {
                if (t >= next)
                {
                    next += 1f;
                    trace.Append("\n  ").Append(t.ToString("F1")).Append("s ").Append(npc.State).Append(" at ").Append(npc.transform.position.ToString("F2"));
                    if (agent.enabled) trace.Append(" path=").Append(agent.hasPath).Append('/').Append(agent.pathStatus).Append(" to ").Append(agent.destination.ToString("F2"))
                        .Append(" next ").Append(agent.steeringTarget.ToString("F2")).Append(" v=").Append(agent.velocity.magnitude.ToString("F2")).Append(agent.isStopped ? " stopped" : "");
                }
                yield return null;
            }
            Assert.AreEqual(s, npc.WaitingAt, npc.name + " did not stop at the debris (" + s.State + ", given up " + s.GivenUp + ", player " + PlayerLocator.Body.position.ToString("F2") + "):" + trace);
        }

        /// <summary>Everybody else out of the way of the test.</summary>
        static void Alone(NpcAgent npc)
        {
            foreach (var n in Object.FindObjectsByType<NpcAgent>()) if (n != npc) n.gameObject.SetActive(false);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Colleague_WaitsAtTheDebris_ThenWalksThroughOnceCleared()
        {
            yield return Level("F1");
            var npc = Colleague();
            Alone(npc);
            var s = Spot("Debris_OfficeDoorA");
            yield return Bring(s, 1f, 1.35f);
            yield return SendFrom(npc, new Vector3(14.4f, 0f, 5.0f), 0f, false);
            yield return Reaches(npc, s, 10f);
            // They brake first (a quarter of a metre from walking speed), then stand still, clear of the debris.
            Vector3 seen = npc.transform.position;
            float speed = npc.GetComponent<UnityEngine.AI.NavMeshAgent>().velocity.magnitude;
            yield return VRTestRig.Wait(0.6f);
            Vector3 stop = npc.transform.position;
            yield return VRTestRig.Wait(1.5f);
            Vector3 local = s.transform.InverseTransformPoint(npc.transform.position);
            float gap = Mathf.Max(Mathf.Abs(local.x) - s.Zone.x * 0.5f, Mathf.Abs(local.z) - s.Zone.z * 0.5f);
            Debug.Log($"[Waiting] speed {speed:F2} braked {Vector3.Distance(seen, stop):F3} m, then moved {Vector3.Distance(stop, npc.transform.position):F3} m, {gap:F2} m from the debris");
            Assert.Less(Vector3.Distance(stop, npc.transform.position), 0.05f, "keeps walking into the debris");
            Assert.Greater(gap, 0.4f, "stands in the debris");
            yield return ScenarioPlayTests.Shot("Obstacle_ColleagueWaiting");
            yield return Clear(s, 1f);
            yield return VRTestRig.StandAt(new Vector3(10f, 0f, 8.2f), Vector3.right);
            yield return VRTestRig.Until(() => npc.transform.position.z > 8f || npc.transform.position.x < 12.5f, 12f);
            Assert.IsNull(npc.WaitingAt);
            Assert.Greater(npc.transform.position.z, 7.3f, "did not come out through the cleared door: " + npc.transform.position.ToString("F2"));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Follower_HeldAtTheDebris_ComesAlongWhenLedAnotherWay()
        {
            yield return Level("F1");
            var npc = Colleague();
            Alone(npc);
            var s = Spot("Debris_OfficeDoorA");
            yield return Bring(s, 1f, 1.35f);
            yield return SendFrom(npc, new Vector3(14.4f, 0f, 4.2f), 0f, true);
            yield return Reaches(npc, s, 10f);
            yield return VRTestRig.StandAt(new Vector3(18.5f, 0f, 5.6f), Vector3.left); // the player goes back in by the other door
            yield return VRTestRig.Until(() => Vector3.Distance(npc.transform.position, new Vector3(18.5f, 0f, 5.6f)) < 1.8f, 10f);
            Assert.Less(Vector3.Distance(npc.transform.position, new Vector3(18.5f, 0f, 5.6f)), 1.8f, "still held at the debris: " + npc.transform.position.ToString("F2"));
            Assert.IsNull(npc.WaitingAt);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Colleague_TakesAnotherExit_WhenNobodyClearsTheDebris()
        {
            yield return Level("F3");
            var npc = Colleague();
            Alone(npc);
            var s = Spot("Debris_ExitEast");
            yield return Bring(s, -1f, 2.6f);
            yield return VRTestRig.StandAt(new Vector3(17f, 0f, 8.8f), Vector3.right);
            yield return SendFrom(npc, new Vector3(26.5f, 0f, 8.2f), 90f, false);
            yield return Reaches(npc, s, 8f);
            yield return VRTestRig.Until(() => npc.IsOutside, DebrisSpot.PatienceSeconds + 25f);
            Assert.IsTrue(npc.IsOutside, "still inside at " + npc.transform.position.ToString("F2") + " " + npc.State + " waiting=" + npc.WaitingAt);
            Assert.AreEqual(DebrisSpot.Phase.Blocking, s.State);
        }
    }
}
