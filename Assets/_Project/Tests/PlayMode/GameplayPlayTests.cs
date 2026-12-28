using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Evaluation;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Project.Tests
{
    /// <summary>
    /// Gameplay rules in the real F1 level:
    /// a) nothing completes without the player (idle 180 s: still on step 1, "too slow" errors logged);
    /// b) correct play with the real water extinguisher (grab, pin, aim at the base, squeeze, sweep) puts the
    ///    class A fire out and completes every step in order;
    /// c) a later step done early completes nothing;  d) a timeout never advances a step;
    /// e) heat hurts (0.5 m), not at 5 m, and standing in the fire never ends the run (a training: nobody dies); the report lists done / not done, Retry restores the level;
    /// f) an extinguished fire deals no damage.
    /// </summary>
    public class GameplayPlayTests
    {
        static readonly Vector3 BinSide = new Vector3(13.7f, 0f, 0.75f); // south aisle, 2.2 m east of the bin

        IEnumerator Load(TrainingMode mode)
        {
            GameSession.PendingScenario = "F1";
            GameSession.Mode = mode;
            GameSession.PendingDemoTask = null;
            Time.timeScale = 1f;
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            foreach (var an in Object.FindObjectsByType<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var sk in Object.FindObjectsByType<SkinnedMeshRenderer>()) sk.updateWhenOffscreen = true;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        static IEnumerator Until(System.Func<bool> c, float seconds)
        {
            float t = 0f;
            while (t < seconds && !c()) { t += Time.deltaTime; yield return null; }
        }

        static bool Logged(string code)
        {
            var log = DecisionLog.Shared;
            for (int i = 0; i < log.Count; i++) if (log[i].Code == code) return true;
            return false;
        }

        static string LogDump()
        {
            var sb = new System.Text.StringBuilder();
            var log = DecisionLog.Shared;
            for (int i = 0; i < log.Count; i++) sb.Append(log[i].Code).Append(' ');
            return sb.ToString();
        }

        static int DoneCount(ScenarioRunner r)
        {
            int n = 0;
            for (int i = 0; i < r.StepCount; i++) if (r.IsDone(i)) n++;
            return n;
        }

        static FuelObject Bin() => GameObject.Find("Fire_F1_WasteBin").GetComponent<FuelObject>();

        static IEnumerator StartAndIgnite(ScenarioRunner r)
        {
            Time.timeScale = 4f;
            yield return Until(() => r.Phase == ScenarioPhase.Running, 20f);
            var fs = FireSystem.Instance;
            yield return Until(() => fs.Sim.State(Bin().FirstNode) == NodeState.Burning, 15f);
            Time.timeScale = 1f;
            Assert.AreEqual(NodeState.Burning, fs.Sim.State(Bin().FirstNode), "the bin did not ignite");
        }

        static void Look(Vector3 from, Vector3 at, float eye = 1.65f)
        {
            PlayerModeController.Instance.Warp(from, 0f);
            Vector3 d = at - (from + Vector3.up * eye);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            Object.FindAnyObjectByType<DesktopPlayerController>().SetLook(yaw, pitch);
        }

        // ------------------------------------------------------------------ a) idle

        [UnityTest, Timeout(240000)]
        public IEnumerator Idle_NoInput_NoStepCompletes()
        {
            yield return Load(TrainingMode.Guided);
            var r = ScenarioRunner.Instance;
            Time.timeScale = 4f;
            yield return Until(() => r.Phase == ScenarioPhase.Running, 20f);
            Time.timeScale = 1f;
            yield return ScenarioPlayTests.Shot("Idle_t000");
            Assert.AreEqual(0, r.CurrentStep);
            float start = r.Elapsed;
            foreach (float mark in new[] { 30f, 90f, 180f })
            {
                Time.timeScale = 4f;
                yield return Until(() => r.Elapsed - start >= mark || r.Phase != ScenarioPhase.Running, 200f);
                Time.timeScale = 1f;
                var fs = FireSystem.Instance;
                var hp = PlayerHealth.Instance;
                Debug.Log($"[Idle] t={r.Elapsed - start:0}s phase={r.Phase} step={r.CurrentStep} done={DoneCount(r)} burning={fs.Sim.BurningCount} health={hp.Health:0} heat={hp.HeatDamage:0} smoke={hp.SmokeDamage:0} alarm={AlarmSystem.Instance.IsRaised}");
                Assert.AreEqual(0, DoneCount(r), "a step completed without any player input at t=" + mark + ": " + LogDump());
                if (r.Phase == ScenarioPhase.Running) Assert.AreEqual(0, r.CurrentStep, "objective moved without input");
                if (mark < 180f) yield return ScenarioPlayTests.Shot("Idle_t" + ((int)mark).ToString("000"));
                if (r.Phase != ScenarioPhase.Running) break;
            }
            Assert.IsTrue(Logged("STEP_TOO_SLOW"), "the timeout must be logged as an error: " + LogDump());
        }

        // ------------------------------------------------------------------ d) timeout

        [UnityTest]
        public IEnumerator Timeout_KeepsTheStepActive_AndLogsAnError()
        {
            yield return Load(TrainingMode.Evaluation);
            var r = ScenarioRunner.Instance;
            Time.timeScale = 4f;
            yield return Until(() => r.Phase == ScenarioPhase.Running, 20f);
            float limit = r.Current.steps[0].expectedSeconds;
            yield return Until(() => r.StepElapsed > limit + 3f, limit + 30f);
            Time.timeScale = 1f;
            Assert.IsTrue(Logged("STEP_TOO_SLOW"), "timeout not recorded");
            Assert.AreEqual(1, r.StepTimeouts);
            Assert.IsFalse(r.IsDone(0), "a timeout must never complete the step");
            Assert.IsFalse(r.IsMissed(0), "a timeout must never skip the step");
            Assert.AreEqual(0, r.CurrentStep);
        }

        // ------------------------------------------------------------------ c) wrong order

        [UnityTest]
        public IEnumerator WrongOrder_CompletesNothing_UntilTheEarlierStepIsDone()
        {
            yield return Load(TrainingMode.Evaluation);
            var r = ScenarioRunner.Instance;
            yield return StartAndIgnite(r);
            var fs = FireSystem.Instance;
            var bin = Bin();
            // Step 3 (put the fire out) before step 1 (alarm) and step 2 (extinguisher).
            DecisionLog.Shared.Add(EquipCodes.Discharge, "test", DecisionSeverity.Info, "test");
            for (int i = 0; i < 80 && fs.Sim.State(bin.FirstNode) == NodeState.Burning; i++)
            {
                fs.ApplyAgent(bin.FirstNode, ExtinguishingAgent.Water, 0.15f, 1f);
                yield return new WaitForSeconds(0.05f);
            }
            Assert.AreEqual(NodeState.Extinguished, fs.Sim.State(bin.FirstNode));
            yield return new WaitForSeconds(7f);
            Assert.AreEqual(0, DoneCount(r), "doing step 3 first must complete nothing: " + LogDump());
            Assert.AreEqual(0, r.CurrentStep);
            Assert.IsTrue(Logged("ORDER_VIOLATION"), "the early action must be logged as an order error");
            // Now the earlier steps, in order: each one completes in turn.
            DecisionLog.Shared.Add(EquipCodes.CallPoint, "test", DecisionSeverity.Good, "test");
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(r.IsDone(0));
            Assert.IsFalse(r.IsDone(2), "step 3 cannot complete before step 2");
            DecisionLog.Shared.Add("EQUIP_EXT_WATER", "test", DecisionSeverity.Info, "test");
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(r.IsDone(1) && r.IsDone(2));
            Assert.Less(r.DoneAt(0), r.DoneAt(1) + 0.001f);
        }

        // ------------------------------------------------------------------ b) correct play, real extinguisher

        [UnityTest, Timeout(300000)]
        public IEnumerator CorrectPlay_WaterExtinguisher_PutsOutTheFire_AllStepsInOrder()
        {
            yield return Load(TrainingMode.Evaluation);
            var r = ScenarioRunner.Instance;
            yield return StartAndIgnite(r);
            var fs = FireSystem.Instance;
            var bin = Bin();
            var di = DesktopInteractor.Active;
            Assert.IsNotNull(di, "no desktop interactor");

            // 1. Break the glass of a call point.
            var cp = Object.FindAnyObjectByType<CallPoint>();
            cp.UseStarted(di); cp.UseEnded(di);
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(r.IsDone(0), "call point did not complete 'raise the alarm': " + LogDump());

            // 2. Take the water extinguisher (same Grab the E key does).
            Extinguisher ext = null;
            foreach (var e in Object.FindObjectsByType<Extinguisher>())
                if (e.Agent == ExtinguishingAgent.Water && e.Definition != null && !e.Definition.unlimited) { ext = e; break; }
            Assert.IsNotNull(ext, "no water extinguisher in the building");
            typeof(DesktopInteractor).GetMethod("Grab", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(di, new object[] { ext });
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(r.IsDone(1), "taking the extinguisher did not complete step 2");

            // 3. PASS from 2.2 m: Pull the pin, Aim at the base, Squeeze, Sweep.
            Vector3 fire = bin.transform.position + Vector3.up * 0.15f;
            Look(BinSide, fire);
            yield return new WaitForSeconds(1.0f);
            ext.PullPin(di);
            ext.UseStarted(di);
            float t = 0f, startIntensity = fs.Sim.Intensity(bin.FirstNode);
            var ctl = Object.FindAnyObjectByType<DesktopPlayerController>();
            float yaw0 = ctl.Yaw, pitch0 = ctl.Pitch;
            while (t < 40f && fs.Sim.State(bin.FirstNode) == NodeState.Burning)
            {
                ctl.SetLook(yaw0 + Mathf.Sin(t * 3f) * 5f, pitch0); // sweep
                if (Mathf.Abs(t - 2f) < Time.deltaTime) yield return ScenarioPlayTests.Shot("Extinguishing");
                t += Time.deltaTime;
                yield return null;
            }
            Debug.Log($"[CorrectPlay] discharge {t:0.0}s  intensity {startIntensity:0.00} -> {fs.Sim.Intensity(bin.FirstNode):0.00}  state {fs.Sim.State(bin.FirstNode)}  hasTarget {ext.HasTarget} dist {ext.TargetDistance:0.0} aimH {ext.TargetAimHeight01:0.00} charge {ext.Charge01:0.00} discharging {ext.IsDischarging} pin {ext.PinPulled} nozzle {ext.Nozzle.position} fwd {ext.Nozzle.forward} fire {fs.Sim.Position(bin.FirstNode)}");
            ext.UseEnded(di);
            Assert.AreEqual(NodeState.Extinguished, fs.Sim.State(bin.FirstNode), "the water extinguisher with correct PASS did not put out the class A fire");
            Assert.Greater(ext.Charge01, 0.2f, "a bin fire must not need the whole extinguisher");
            yield return new WaitForSeconds(6f);
            Assert.IsTrue(r.IsDone(2), "fire out did not complete step 3: " + LogDump());
            di.Release();

            // 4. Tell colleagues, 5-7. leave, assembly point, headcount.
            foreach (var a in EvacuationRegistry.All) a.Instruct(di, false);
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(r.IsDone(3));
            var ap = AssemblyPoint.Instance;
            PlayerModeController.Instance.Warp(ap.transform.position + new Vector3(0f, 0f, 2.5f), 180f);
            Time.timeScale = 3f;
            yield return Until(() => r.Ended, 200f);
            Time.timeScale = 1f;
            Assert.AreEqual(ScenarioPhase.Completed, r.Phase, "not completed: " + r.StopReason + " step " + r.CurrentStep);
            for (int i = 0; i < r.StepCount; i++) Assert.IsTrue(r.IsDone(i), "step " + i + " not done");
            for (int i = 1; i < r.StepCount; i++) Assert.GreaterOrEqual(r.DoneAt(i), r.DoneAt(i - 1), "steps out of order");
            Assert.IsFalse(Logged("ORDER_VIOLATION"), "correct play must not log order errors");
        }

        // ------------------------------------------------------------------ e) heat, no death, report, retry

        [UnityTest, Timeout(240000)]
        public IEnumerator Heat_HurtsNearTheFire_NeverKills_ReportListsDoneAndNotDone_RetryRestoresTheLevel()
        {
            yield return Load(TrainingMode.Evaluation);
            var r = ScenarioRunner.Instance;
            yield return StartAndIgnite(r);
            var hp = PlayerHealth.Instance;
            Assert.IsNotNull(hp, "no PlayerHealth");
            Vector3 bin = Bin().transform.position; bin.y = 0f;
            // 5 m away: no heat damage.
            PlayerModeController.Instance.Warp(bin + new Vector3(5f, 0f, 0f), 270f);
            yield return new WaitForSeconds(3f);
            Assert.AreEqual(0f, hp.HeatDamage, 0.001f, "no heat damage at 5 m");
            // 0.5 m: radiant heat.
            Look(bin + new Vector3(0.5f, 0f, 0f), bin + Vector3.up * 0.3f);
            yield return new WaitForSeconds(2.5f);
            Assert.Greater(hp.HeatDamage, 0.5f, "0.5 m from the fire must hurt");
            Assert.Greater(hp.HeatRate, 0f);
            var hud = Object.FindAnyObjectByType<HealthHUD>();
            Assert.IsNotNull(hud, "no health HUD");
            Assert.Greater(hud.VignetteAlpha, 0.02f, "damage vignette not shown");
            yield return ScenarioPlayTests.Shot("Damage_Vignette");
            Assert.IsTrue(Logged("HEAT_DAMAGE"));
            // In the flames for a long time: health stops at its floor, the run goes on, nothing covers the screen.
            for (float t = 0f; t < 15f; t += Time.deltaTime)
            {
                PlayerModeController.Instance.Warp(bin, 270f);
                yield return null;
            }
            Assert.Greater(hp.HeatDamage, 50f, "standing in the fire must be recorded");
            Assert.AreEqual(PlayerHealth.Floor, hp.Health, 0.01f, "health must stop at its floor");
            Assert.AreEqual(ScenarioPhase.Running, r.Phase, "the exercise must go on");
            Assert.IsNull(EvaluationController.Instance.LastReport, "no report before the end");
            // Clear of the fire: burns heal, the red edges go.
            PlayerModeController.Instance.Warp(bin + new Vector3(6f, 0f, 0f), 270f);
            yield return new WaitForSeconds(PlayerHealth.HealDelay + 4f);
            Assert.Greater(hp.Health, PlayerHealth.Floor + 5f, "health does not come back away from the fire");
            Assert.Less(hud.VignetteAlpha, 0.05f, "the red vignette stays");
            // The player asks for the score: a report with what was done and what was not, no failure.
            r.Stop("test");
            yield return null; yield return null;
            Assert.AreEqual(ScenarioPhase.Stopped, r.Phase);
            var rep = EvaluationController.Instance.LastReport;
            Assert.IsNotNull(rep, "no report");
            TrainingReportView.Split(rep, r.Current, out var did, out var didNot);
            Assert.AreEqual(DoneCount(r), did.Count);
            Assert.AreEqual(r.StepCount - DoneCount(r), didNot.Count, "every step not done must be listed");
            Assert.IsTrue(TrainingReportView.Tips(rep).Count > 0, "standing in the fire must give an advice");
            foreach (var t in Object.FindObjectsByType<TMPro.TextMeshProUGUI>())
                StringAssert.DoesNotMatch("(?i)failed|game over|perdu|échec|gagné", t.text);
            yield return ScenarioPlayTests.Shot("F1_Report_Stopped");
            // Retry: clean level.
            Button retry = null;
            foreach (var b in Object.FindObjectsByType<Button>()) if (b.name == "Retry" && b.transform.parent.name == "Report") retry = b;
            Assert.IsNotNull(retry, "no Retry button on the report");
            retry.onClick.Invoke();
            yield return null;
            yield return null;
            var r2 = ScenarioRunner.Instance;
            Assert.AreNotSame(r, r2);
            Assert.AreEqual("F1", r2.Current.id);
            Assert.Less(r2.Elapsed, 2f, "timers not reset");
            Assert.AreEqual(0, DoneCount(r2));
            Assert.AreEqual(100f, PlayerHealth.Instance.Health, 0.01f, "health not reset");
            Assert.AreEqual(0, FireSystem.Instance.Sim.BurningCount, "fire not reset");
            Assert.IsFalse(Logged("HEAT_DAMAGE"), "log not reset");
        }

        // ------------------------------------------------------------------ f) extinguished fire is harmless

        [UnityTest]
        public IEnumerator ExtinguishedFire_DealsNoDamage()
        {
            yield return Load(TrainingMode.Evaluation);
            var r = ScenarioRunner.Instance;
            yield return StartAndIgnite(r);
            var fs = FireSystem.Instance;
            var bin = Bin();
            for (int i = 0; i < 80 && fs.Sim.State(bin.FirstNode) == NodeState.Burning; i++)
            {
                fs.ApplyAgent(bin.FirstNode, ExtinguishingAgent.Water, 0.15f, 1f);
                yield return new WaitForSeconds(0.05f);
            }
            Assert.AreEqual(0, fs.Sim.BurningCount, "fire still burning");
            var hp = PlayerHealth.Instance;
            float before = hp.HeatDamage;
            Vector3 p = bin.transform.position; p.y = 0f;
            PlayerModeController.Instance.Warp(p + new Vector3(0.3f, 0f, 0f), 270f);
            yield return new WaitForSeconds(3f);
            Assert.AreEqual(before, hp.HeatDamage, 0.001f, "an extinguished fire must not hurt");
            Assert.AreEqual(0f, hp.HeatRate);
        }
    }
}
