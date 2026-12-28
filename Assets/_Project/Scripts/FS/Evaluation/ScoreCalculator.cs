using System;
using System.Collections.Generic;
using Project.Core;

namespace Project.FS.Evaluation
{
    /// <summary>Result of one scenario step for scoring.</summary>
    [Serializable]
    public struct StepResult
    {
        public string Id, Title;
        public bool Done, Optional;
        public float ExpectedSeconds, ActualSeconds; // actual = time spent on the step (since previous step)
        public int Points;
    }

    /// <summary>Category scores (0-100 each) and the weighted total.</summary>
    public struct ScoreBreakdown
    {
        public float Procedure;  // mandatory steps done (weighted by points) + order
        public float Safety;     // critical / error decisions (wrong agent, hot door, lift, re-entry, smoke...)
        public float Technique;  // PASS scores, blanket use
        public float Evacuation; // evacuated, assembly, headcount
        public float Time;       // steps within their expected time
        public float Total;
        public string Grade;
        public int Errors, Criticals, Warnings;
    }

    /// <summary>
    /// FS-T3 performance calculation (pure C#, unit tested). Weights: procedure 30 %, safety 30 %,
    /// technique 15 %, evacuation 15 %, time 10 %. Each Critical decision costs 25 safety points, each
    /// Error 12, each Warning 4 (floored at 0). The total is capped by the share of the mandatory steps done. Grade A ≥ 90, B ≥ 80, C ≥ 70, D ≥ 60, E ≥ 50, else F;
    /// any Critical caps the grade at D (a dangerous action cannot be "good").
    /// </summary>
    public static class ScoreCalculator
    {
        public const float WProcedure = 0.30f, WSafety = 0.30f, WTechnique = 0.15f, WEvacuation = 0.15f, WTime = 0.10f;

        /// <summary>Penalty codes that count against safety even if logged as Info/Warning by the sources.</summary>
        static readonly Dictionary<string, DecisionSeverity> s_Override = new Dictionary<string, DecisionSeverity>(StringComparer.Ordinal)
        {
            { "FIRE_FLAREUP", DecisionSeverity.Error },
            { "FIRE_ELECTRICAL_HAZARD", DecisionSeverity.Critical },
            { "FIRE_GAS_HAZARD", DecisionSeverity.Critical },
            { "FIRE_BACKDRAFT", DecisionSeverity.Critical },
            { "EXT_WRONG_AGENT", DecisionSeverity.Error },
            { "DOOR_OPENED_HOT_UNCHECKED", DecisionSeverity.Critical },
            { "DOOR_OPENED_HOT", DecisionSeverity.Error },
            { "ELEVATOR_USED", DecisionSeverity.Critical },
            { "EVAC_LIFT", DecisionSeverity.Critical },
            { "EVAC_REENTRY", DecisionSeverity.Critical },
            { "HEADCOUNT_MISSING", DecisionSeverity.Error },
            { "BLANKET_LIFTED_EARLY", DecisionSeverity.Warning },
            { "EXT_SQUEEZE_PIN_IN", DecisionSeverity.Warning },
            { "ORDER_VIOLATION", DecisionSeverity.Warning },
            { "ORDER_ALARM_FIRST", DecisionSeverity.Warning },
            { "HAZARD_TOO_CLOSE", DecisionSeverity.Warning },
            { "HAZARD_SMOKE", DecisionSeverity.Warning },
            // Not safety mistakes: the time is already in the time category, the rest is listed as "not done".
            { "STEP_TOO_SLOW", DecisionSeverity.Info },
            { "HEADCOUNT_REPORTED", DecisionSeverity.Info },
            { "FIRE_ALREADY_OUT", DecisionSeverity.Info },
            { "NPC_AT_LIFT", DecisionSeverity.Info }, // a colleague's mistake, not the player's
        };

        /// <summary>Effective severity of a decision for scoring (null = not scored).</summary>
        public static DecisionSeverity? Scored(in DecisionEntry e)
        {
            if (e.Code != null && s_Override.TryGetValue(e.Code, out var s)) return s;
            return e.Severity >= DecisionSeverity.Warning ? e.Severity : (DecisionSeverity?)null;
        }

        public static ScoreBreakdown Compute(IReadOnlyList<StepResult> steps, IReadOnlyList<DecisionEntry> decisions,
            IReadOnlyList<int> passScores, bool evacuated, bool atAssembly, int headcountOk, int headcountTotal, bool requireEvacuation)
        {
            var b = new ScoreBreakdown();
            // Procedure: points of mandatory steps done, minus 5 per order violation.
            float got = 0f, max = 0f;
            int order = 0;
            float timeOk = 0f, timeMax = 0f;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (!s.Optional) max += s.Points;
                if (s.Done) got += s.Points;
                if (s.Done && s.ExpectedSeconds > 0f)
                {
                    timeMax += 1f;
                    float ratio = s.ActualSeconds / s.ExpectedSeconds;
                    timeOk += ratio <= 1f ? 1f : ratio >= 3f ? 0f : 1f - (ratio - 1f) / 2f;
                }
            }
            for (int i = 0; i < decisions.Count; i++)
            {
                var e = decisions[i];
                if (e.Code == "ORDER_VIOLATION" || e.Code == "ORDER_ALARM_FIRST") order++;
                var sev = Scored(e);
                if (!sev.HasValue) continue;
                if (sev == DecisionSeverity.Critical) b.Criticals++;
                else if (sev == DecisionSeverity.Error) b.Errors++;
                else if (sev == DecisionSeverity.Warning) b.Warnings++;
            }
            b.Procedure = Clamp(max > 0f ? Math.Min(100f, got / max * 100f) - order * 5f : 100f);
            b.Safety = Clamp(100f - b.Criticals * 25f - b.Errors * 12f - b.Warnings * 4f);
            // Technique: mean PASS score (no extinguisher use = neutral 75: avoiding a fight can be right).
            float pass = 75f;
            if (passScores != null && passScores.Count > 0)
            {
                float sum = 0f;
                for (int i = 0; i < passScores.Count; i++) sum += passScores[i];
                pass = sum / passScores.Count;
            }
            b.Technique = Clamp(pass);
            if (requireEvacuation)
            {
                float ev = (evacuated ? 40f : 0f) + (atAssembly ? 30f : 0f);
                ev += headcountTotal > 0 ? 30f * headcountOk / headcountTotal : 30f;
                b.Evacuation = Clamp(ev);
            }
            else b.Evacuation = 100f;
            b.Time = timeMax > 0f ? Clamp(timeOk / timeMax * 100f) : 50f;
            b.Total = (float)Math.Round(b.Procedure * WProcedure + b.Safety * WSafety + b.Technique * WTechnique + b.Evacuation * WEvacuation + b.Time * WTime, 1);
            // Never more than the share of the exercise that was done: doing nothing, safely, is not 37 out of 100.
            if (max > 0f) b.Total = Math.Min(b.Total, (float)Math.Round(Clamp(got / max * 100f), 1));
            b.Grade = Grade(b.Total, b.Criticals);
            return b;
        }

        public static string Grade(float total, int criticals)
        {
            string g = total >= 90f ? "A" : total >= 80f ? "B" : total >= 70f ? "C" : total >= 60f ? "D" : total >= 50f ? "E" : "F";
            if (criticals > 0 && (g == "A" || g == "B" || g == "C")) g = "D";
            return g;
        }

        static float Clamp(float v) => v < 0f ? 0f : v > 100f ? 100f : v;
    }
}
