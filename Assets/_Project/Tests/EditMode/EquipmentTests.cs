using NUnit.Framework;
using Project.Core;
using Project.Fire;
using UnityEngine.TestTools.Constraints;
using AllocIs = UnityEngine.TestTools.Constraints.Is;

namespace Project.Tests
{
    /// <summary>FS-T1 equipment logic: PASS technique detection and FR/EN/AR text.</summary>
    public class EquipmentTests
    {
        static void Sweep(PassTracker p, float seconds, float aimH, float distance, float amplitude = 15f)
        {
            const float dt = 0.02f;
            for (float t = 0f; t < seconds; t += dt)
                p.Sample(dt, true, true, distance, aimH, UnityEngine.Mathf.Sin(t * 3f) * amplitude);
        }

        [Test]
        public void Pass_PerfectTechnique_Scores100()
        {
            var p = new PassTracker();
            p.PullPin();
            Sweep(p, 6f, 0.1f, 2.2f);
            p.Sample(0.02f, false, false, -1f, 0f, 0f);
            Assert.AreEqual(PassFlags.All, p.Flags);
            Assert.AreEqual(100, p.Score);
            Assert.GreaterOrEqual(p.SweepReversals, 2);
        }

        [Test]
        public void Pass_SqueezeBeforePin_LosesPull()
        {
            var p = new PassTracker();
            p.SqueezeBlocked();
            p.Sample(0.02f, true, false, -1f, 0f, 0f); // squeeze counted before the pin
            p.PullPin();
            Sweep(p, 5f, 0.1f, 2f);
            Assert.AreEqual(PassFlags.None, p.Flags & PassFlags.Pull);
            Assert.AreEqual(80, p.Score);
        }

        [Test]
        public void Pass_AimingAtFlames_LosesAim()
        {
            var p = new PassTracker();
            p.PullPin();
            Sweep(p, 5f, 0.85f, 2f);
            Assert.AreEqual(PassFlags.None, p.Flags & PassFlags.Aim);
            Assert.Less(p.BaseAimRatio, 0.1f);
        }

        [Test]
        public void Pass_NoSweep_LosesSweep()
        {
            var p = new PassTracker();
            p.PullPin();
            Sweep(p, 5f, 0.1f, 2f, 1f); // jitter below the sweep amplitude
            Assert.AreEqual(PassFlags.None, p.Flags & PassFlags.Sweep);
        }

        [Test]
        public void Pass_TooClose_LosesSafeDistance()
        {
            var p = new PassTracker { MinSafeDistance = 1.2f };
            p.PullPin();
            Sweep(p, 5f, 0.1f, 0.5f);
            Assert.AreEqual(PassFlags.None, p.Flags & PassFlags.SafeDistance);
        }

        [Test]
        public void Pass_Sample_DoesNotAllocate()
        {
            var p = new PassTracker();
            p.PullPin();
            Sweep(p, 0.5f, 0.1f, 2f);
            Assert.That(() => p.Sample(0.02f, true, true, 2f, 0.1f, 3f), AllocIs.Not.AllocatingGCMemory());
        }

        [Test]
        public void Rules_RecommendedAgentIsEffective()
        {
            foreach (FireClass c in System.Enum.GetValues(typeof(FireClass)))
            {
                var agent = ExtinguishRules.Recommended(c);
                var e = ExtinguishRules.Evaluate(agent, c, c == FireClass.C_Electrical, false, true);
                Assert.IsTrue(e.Outcome == AgentOutcome.Effective, c + " -> " + agent + " = " + e.Outcome);
            }
        }

        [Test]
        public void Loc_ReturnsLanguageAndFallsBack()
        {
            Loc.Add("TEST_EXIT", "Sortie", "Exit", "مخرج");
            Assert.AreEqual("Sortie", Loc.T("TEST_EXIT", Lang.FR));
            Assert.AreEqual("Exit", Loc.T("TEST_EXIT", Lang.EN));
            Assert.AreEqual("UNKNOWN_KEY", Loc.T("UNKNOWN_KEY"));
        }

        [Test]
        public void Arabic_ShapesIntoPresentationFormsAndReverses()
        {
            // "نار" (fire): noon initial + alef final + reh isolated, then reversed for LTR rendering.
            string shaped = ArabicShaper.Shape("نار");
            Assert.AreEqual(3, shaped.Length);
            Assert.AreEqual('ﺭ', shaped[0]); // reh isolated (visually leftmost)
            Assert.AreEqual('ﺎ', shaped[1]); // alef final
            Assert.AreEqual('ﻧ', shaped[2]); // noon initial (visually rightmost)
        }

        [Test]
        public void Arabic_LamAlefLigature()
        {
            string shaped = ArabicShaper.Shape("لا");
            Assert.AreEqual(1, shaped.Length);
            Assert.AreEqual('ﻻ', shaped[0]);
        }
    }
}
