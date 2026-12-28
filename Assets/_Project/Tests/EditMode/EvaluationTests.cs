using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Project.Core;
using Project.FS.Evaluation;

namespace Project.Tests
{
    /// <summary>FS-T3: performance calculation, grade bands, report content and export.</summary>
    public class EvaluationTests
    {
        static List<StepResult> Steps(bool allDone, float timeFactor = 0.8f)
        {
            var l = new List<StepResult>();
            for (int i = 0; i < 6; i++)
                l.Add(new StepResult { Id = "S" + i, Title = "Step " + i, Done = allDone || i < 3, Optional = false, ExpectedSeconds = 40f, ActualSeconds = 40f * timeFactor, Points = 10 });
            return l;
        }

        static DecisionEntry E(string code, DecisionSeverity s) => new DecisionEntry { Code = code, Severity = s, Time = 10, Detail = "d" };

        [Test]
        public void PerfectRun_GradeA()
        {
            var b = ScoreCalculator.Compute(Steps(true), new List<DecisionEntry>(), new List<int> { 100 }, true, true, 8, 8, true);
            Assert.AreEqual("A", b.Grade);
            Assert.Greater(b.Total, 95f);
        }

        [Test]
        public void CriticalMistake_CapsGradeAtD()
        {
            var d = new List<DecisionEntry> { E("FIRE_ELECTRICAL_HAZARD", DecisionSeverity.Critical) };
            var b = ScoreCalculator.Compute(Steps(true), d, new List<int> { 100 }, true, true, 8, 8, true);
            Assert.AreEqual(1, b.Criticals);
            Assert.AreEqual("D", b.Grade);
        }

        [Test]
        public void WrongAgentAndOrder_LowerSafetyAndProcedure()
        {
            var d = new List<DecisionEntry> { E("EXT_WRONG_AGENT", DecisionSeverity.Error), E("ORDER_VIOLATION", DecisionSeverity.Warning) };
            var b = ScoreCalculator.Compute(Steps(true), d, new List<int> { 80 }, true, true, 8, 8, true);
            Assert.AreEqual(100f - 12f - 4f, b.Safety, 0.01f);
            Assert.AreEqual(95f, b.Procedure, 0.01f);
        }

        [Test]
        public void MissingColleagues_LowerEvacuation()
        {
            var full = ScoreCalculator.Compute(Steps(true), new List<DecisionEntry>(), null, true, true, 8, 8, true);
            var partial = ScoreCalculator.Compute(Steps(true), new List<DecisionEntry>(), null, true, true, 4, 8, true);
            Assert.Less(partial.Evacuation, full.Evacuation);
            Assert.AreEqual(85f, partial.Evacuation, 0.01f);
        }

        [Test]
        public void IncompleteAndSlow_GradeDropsBelowC()
        {
            var b = ScoreCalculator.Compute(Steps(false, 3f), new List<DecisionEntry> { E("HAZARD_SMOKE", DecisionSeverity.Warning) }, null, false, false, 2, 8, true);
            Assert.Less(b.Total, 70f);
            Assert.That(b.Grade, Is.Not.EqualTo("A").And.Not.EqualTo("B").And.Not.EqualTo("C"));
        }

        [Test]
        public void GradeBands()
        {
            Assert.AreEqual("A", ScoreCalculator.Grade(90f, 0));
            Assert.AreEqual("B", ScoreCalculator.Grade(85f, 0));
            Assert.AreEqual("C", ScoreCalculator.Grade(70f, 0));
            Assert.AreEqual("D", ScoreCalculator.Grade(60f, 0));
            Assert.AreEqual("E", ScoreCalculator.Grade(55f, 0));
            Assert.AreEqual("F", ScoreCalculator.Grade(10f, 0));
            Assert.AreEqual("D", ScoreCalculator.Grade(99f, 2));
        }

        [Test]
        public void NothingDone_ScoresZero_HalfDone_NeverMoreThanHalf()
        {
            var none = Steps(true);
            for (int i = 0; i < none.Count; i++) { var s = none[i]; s.Done = false; none[i] = s; }
            Assert.AreEqual(0f, ScoreCalculator.Compute(none, new List<DecisionEntry>(), null, false, false, 0, 8, true).Total);
            var half = Steps(true);
            float got = 0f, max = 0f;
            for (int i = 0; i < half.Count; i++)
            {
                var s = half[i]; s.Optional = false; s.Done = i % 2 == 0; half[i] = s;
                max += s.Points; if (s.Done) got += s.Points;
            }
            Assert.LessOrEqual(ScoreCalculator.Compute(half, new List<DecisionEntry>(), new List<int> { 100 }, true, true, 8, 8, true).Total, got / max * 100f + 0.1f);
        }

        [Test]
        public void Report_TextAndJsonContainResults_AndExport()
        {
            var steps = Steps(true);
            var decisions = new List<DecisionEntry> { E("ALARM_MANUAL", DecisionSeverity.Good), E("DOOR_OPENED_HOT_UNCHECKED", DecisionSeverity.Critical) };
            var b = ScoreCalculator.Compute(steps, decisions, new List<int> { 60 }, true, true, 7, 8, true);
            var r = new TrainingReport { scenarioId = "F3", scenarioTitle = "Smoke evacuation", mode = "Evaluation", language = "FR", date = "2026-11-13", outcome = "Completed", durationSeconds = 185f, headcountOk = 7, headcountTotal = 8, missing = "Ines" };
            r.Fill(b);
            r.steps.AddRange(steps);
            r.AddDecisions(decisions);
            string txt = r.ToText();
            StringAssert.Contains("NOTE / GRADE : " + b.Grade, txt);
            StringAssert.Contains("DOOR_OPENED_HOT_UNCHECKED", txt);
            StringAssert.Contains("Ines", txt);
            string json = r.ToJson();
            StringAssert.Contains("\"scenarioId\": \"F3\"", json);
            Assert.AreEqual(1, r.errorList.Count);
            string dir = Path.Combine(Path.GetTempPath(), "er_report_test");
            string path = r.Export(dir);
            Assert.IsTrue(File.Exists(path));
            Assert.IsTrue(File.Exists(Path.ChangeExtension(path, ".json")));
            Directory.Delete(dir, true);
        }
    }
}
