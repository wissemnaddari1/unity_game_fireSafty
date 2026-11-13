using System.Text;
using Project.Core;
using UnityEngine;

namespace Project.FirstAid
{
    /// <summary>
    /// First-aid sub-task debug panels (F5-F8): ST1 scene safety and situation, ST2 examination + vitals,
    /// ST3 gestures + objects + validation, ST4 alert, Protection civile, hand-over.
    /// </summary>
    public sealed class FirstAidDebugPanel : DebugPanel
    {
        public enum Task { ST1, ST2, ST3, ST4 }
        [SerializeField] Task task;

        protected override void BuildText(StringBuilder sb)
        {
            var d = FirstAidDirector.Instance;
            var a = d != null ? d.BurnVictim : null;
            var b = d != null ? d.SmokeVictim : null;
            switch (task)
            {
                case Task.ST1:
                    sb.Append("Gloves: ").Append(Project.FS.XR.Gloves.Worn ? "on" : "NOT on").Append('\n');
                    sb.Append("Victims: ").Append((a != null ? 1 : 0) + (b != null ? 1 : 0)).Append("  scene: outside, fresh air\n");
                    sb.Append("Alarm: ").Append(Project.Fire.AlarmSystem.Instance != null && Project.Fire.AlarmSystem.Instance.IsRaised ? "raised" : "-").Append('\n');
                    break;
                case Task.ST2:
                    Vitals(sb, a); Vitals(sb, b);
                    break;
                case Task.ST3:
                    Gestures(sb, a); Gestures(sb, b);
                    break;
                case Task.ST4:
                    var c = EmergencyCall.Instance;
                    sb.Append("Call: ").Append(c == null ? "-" : c.Completed ? c.Dialled + " (" + c.ItemsGiven + "/6 items)" : c.Connected ? "in progress" : "not called").Append('\n');
                    var amb = Ambulance.Instance;
                    sb.Append("Ambulance: ").Append(amb == null ? "-" : amb.HandedOver ? "handed over" : amb.Arrived ? "on scene" : amb.Dispatched ? "ETA " + Mathf.RoundToInt(amb.Eta) + " s" : "-").Append('\n');
                    break;
            }
            int good = 0, bad = 0;
            var log = DecisionLog.Shared;
            for (int i = 0; i < log.Count; i++)
            {
                var e = log[i];
                if (e.Code == null || !e.Code.StartsWith("FA_")) continue;
                if (e.Severity == DecisionSeverity.Good) good++;
                else if (e.Severity >= DecisionSeverity.Error) bad++;
            }
            sb.Append("First-aid decisions: ").Append(good).Append(" good, ").Append(bad).Append(" errors\n");
        }

        static void Vitals(StringBuilder sb, Victim v)
        {
            if (v == null) return;
            var s = v.Vitals;
            sb.Append(v.displayName).Append(": AVPU ").Append(s.Consciousness).Append("  RR ").Append(Mathf.RoundToInt(s.RespRate))
              .Append("  HR ").Append(Mathf.RoundToInt(s.HeartRate)).Append("  SpO2 ").Append(Mathf.RoundToInt(s.SpO2)).Append("%  CO ").Append(s.SmokeDose.ToString("0.00"))
              .Append(s.InArrest ? "  ARREST " + s.Rhythm : "").Append('\n');
        }

        static void Gestures(StringBuilder sb, Victim v)
        {
            if (v == null) return;
            sb.Append(v.displayName).Append(": PLS ").Append(v.InRecoveryPosition ? "✓" : "-").Append("  cool ").Append(Mathf.RoundToInt(v.Vitals.CooledSeconds / 60f)).Append("/20 min")
              .Append("  dressing ").Append(v.Covered ? "✓" : "-").Append("  CPR ").Append(v.CprActive ? Mathf.RoundToInt(v.CompressionRate) + "/min" : "-")
              .Append("  AED ").Append(v.AedAttached ? "✓" : "-").Append('\n');
        }
    }
}
