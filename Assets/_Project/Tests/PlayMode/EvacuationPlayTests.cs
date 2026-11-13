using System.Collections;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Project.Tests
{
    /// <summary>
    /// Runs the real FireBuilding scene (NavMesh, NPCs, alarm chain) at 4x speed and checks the B5 / FS-T2
    /// evacuation behaviour end to end.
    /// </summary>
    public class EvacuationPlayTests
    {
        const float Speed = 4f;

        [UnitySetUp]
        public IEnumerator LoadBuilding()
        {
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            yield return null;
            // Behaviour tests run without the training scenario (no scheduled fire, no player warp).
            if (Project.FS.Scenario.ScenarioRunner.Instance != null) Project.FS.Scenario.ScenarioRunner.Instance.enabled = false;
            Time.timeScale = Speed;
        }

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        static IEnumerator WaitUntil(System.Func<bool> cond, float simulatedSeconds)
        {
            float t = 0f;
            while (t < simulatedSeconds && !cond()) { t += Time.deltaTime; yield return null; }
        }

        static string Status()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var a in EvacuationRegistry.All)
            {
                if (a.State == NpcState.AtAssembly) continue;
                var ag = a.GetComponent<UnityEngine.AI.NavMeshAgent>();
                sb.Append(a.DisplayName).Append('(').Append(a.Personality).Append(' ').Append(a.State).Append(" @").Append(a.transform.position.ToString("F1"));
                if (ag != null && ag.enabled) sb.Append(" path=").Append(ag.pathStatus).Append(" rem=").Append(ag.remainingDistance.ToString("F1"));
                sb.Append(") ");
            }
            return sb.ToString();
        }

        [UnityTest]
        public IEnumerator NavMesh_AllExitsReachableFromCorridor()
        {
            var dir = BuildingDirectory.Instance;
            var path = new UnityEngine.AI.NavMeshPath();
            UnityEngine.AI.NavMesh.SamplePosition(new Vector3(15f, 0f, 8.2f), out var start, 2f, UnityEngine.AI.NavMesh.AllAreas);
            var sb = new System.Text.StringBuilder();
            bool ok = true;
            foreach (var e in dir.Exits)
            {
                UnityEngine.AI.NavMesh.SamplePosition(e.OutsidePosition, out var end, 3f, UnityEngine.AI.NavMesh.AllAreas);
                UnityEngine.AI.NavMesh.CalculatePath(start.position, end.position, UnityEngine.AI.NavMesh.AllAreas, path);
                sb.Append(e.exitId).Append(": ").Append(path.status).Append("  ");
                ok &= path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
                UnityEngine.AI.NavMesh.SamplePosition(AssemblyPoint.Instance.transform.position, out var ap, 3f, UnityEngine.AI.NavMesh.AllAreas);
                UnityEngine.AI.NavMesh.CalculatePath(end.position, ap.position, UnityEngine.AI.NavMesh.AllAreas, path);
                sb.Append("->AP ").Append(path.status).Append(" | ");
                ok &= path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
            }
            Debug.Log("[NavDiag] " + sb);
            yield return null;
            Assert.IsTrue(ok, sb.ToString());
        }

        [UnityTest]
        public IEnumerator NavDiag_AgentFromNorthExitReachesAssembly()
        {
            NpcAgent a = null;
            foreach (var n in EvacuationRegistry.All) if (n.Personality == NpcPersonality.Cooperative) { a = n; break; }
            var ag = a.GetComponent<UnityEngine.AI.NavMeshAgent>();
            a.enabled = false;
            ag.enabled = true;
            ag.Warp(new Vector3(23.6f, 0f, 18.0f));
            ag.SetDestination(AssemblyPoint.Instance.transform.position);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 8; i++)
            {
                yield return new WaitForSeconds(5f);
                sb.Append($"t{i * 5 + 5}: pos={ag.transform.position:F1} onMesh={ag.isOnNavMesh} pending={ag.pathPending} status={ag.pathStatus} corners={ag.path.corners.Length} rem={ag.remainingDistance:F1} vel={ag.velocity.magnitude:F2} next={ag.nextPosition:F1} steer={ag.steeringTarget:F1}\n");
            }
            Debug.Log("[NavDiag2] " + sb);
            Assert.Less((ag.transform.position - AssemblyPoint.Instance.transform.position).magnitude, 8f, sb.ToString());
        }

        static int Count(NpcPersonality p)
        {
            int n = 0;
            foreach (var a in EvacuationRegistry.All) if (a.Personality == p) n++;
            return n;
        }

        [UnityTest]
        public IEnumerator Alarm_CooperativeColleaguesReachTheAssemblyPoint()
        {
            Assert.IsNotNull(AlarmSystem.Instance, "AlarmSystem missing");
            Assert.Greater(EvacuationRegistry.Total, 0, "no NPCs registered");
            int coop = Count(NpcPersonality.Cooperative);
            AlarmSystem.Instance.Trigger(AlarmSource.Scenario, "test");
            yield return WaitUntil(() => EvacuationRegistry.CountAtAssembly() >= coop, 120f);
            Assert.GreaterOrEqual(EvacuationRegistry.CountAtAssembly(), coop,
                "Not at the assembly point: " + Status());
        }

        [UnityTest]
        public IEnumerator Freezer_WaitsUntilInstructed_ThenEvacuates()
        {
            NpcAgent freezer = null;
            foreach (var a in EvacuationRegistry.All) if (a.Personality == NpcPersonality.Freezer) freezer = a;
            Assert.IsNotNull(freezer, "no freezer in the building");
            AlarmSystem.Instance.Trigger(AlarmSource.Scenario, "test");
            yield return WaitUntil(() => freezer.State == NpcState.Frozen, 10f);
            Assert.AreEqual(NpcState.Frozen, freezer.State);
            yield return WaitUntil(() => false, 4f);
            Assert.AreEqual(NpcState.Frozen, freezer.State, "a freezer must not leave on their own while there is no smoke");
            freezer.Instruct(null, false);
            yield return WaitUntil(() => freezer.State == NpcState.AtAssembly, 120f);
            Assert.AreEqual(NpcState.AtAssembly, freezer.State);
            Assert.IsTrue(freezer.WasInstructed);
        }

        [UnityTest]
        public IEnumerator BlockedExit_NpcsUseAnotherExit()
        {
            var dir = BuildingDirectory.Instance;
            Assert.IsNotNull(dir);
            dir.Exit("EXIT_MAIN").SetBlocked(true, "test");
            dir.Exit("EXIT_EAST").SetBlocked(true, "test");
            int coop = Count(NpcPersonality.Cooperative);
            AlarmSystem.Instance.Trigger(AlarmSource.Scenario, "test");
            yield return WaitUntil(() => EvacuationRegistry.CountAtAssembly() >= coop, 160f);
            Assert.GreaterOrEqual(EvacuationRegistry.CountAtAssembly(), coop, "Missing: " + Status());
        }
    }
}
