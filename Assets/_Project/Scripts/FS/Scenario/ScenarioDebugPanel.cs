using System.Text;
using Project.AI;
using Project.Core;
using UnityEngine;

namespace Project.FS.Scenario
{
    /// <summary>FS-T2 debug panel (F2): phase, timer, steps (done / current), order + hazard violations, headcount.</summary>
    public sealed class ScenarioDebugPanel : DebugPanel
    {
        protected override void BuildText(StringBuilder sb)
        {
            var r = ScenarioRunner.Instance;
            if (r == null || r.Current == null) { sb.Append("No scenario running"); return; }
            sb.Append(r.Current.id).Append("  ").Append(r.Current.titleEN).Append('\n');
            sb.Append("Phase ").Append(r.Phase).Append("   t = ").Append(Mathf.RoundToInt(r.Elapsed)).Append(" s\n");
            int cur = r.CurrentStep;
            for (int i = 0; i < r.StepCount; i++)
            {
                var s = r.Current.steps[i];
                sb.Append(r.IsDone(i) ? "<color=#5f5>✓</color> " : i == cur ? "<color=#fd5>▶</color> " : "   ");
                sb.Append(s.titleEN);
                if (s.optional) sb.Append(" (opt)");
                if (r.IsDone(i)) sb.Append("  ").Append(Mathf.RoundToInt(r.DoneAt(i))).Append(" s");
                sb.Append('\n');
            }
            sb.Append("Order errors ").Append(r.OrderViolations).Append("   hazards ").Append(r.HazardWarnings)
              .Append(r.PlayerReentered ? "   RE-ENTRY" : "").Append('\n');
            sb.Append("Headcount ").Append(EvacuationRegistry.CountAtAssembly()).Append(" / ").Append(EvacuationRegistry.Total)
              .Append("  (waiting ").Append(EvacuationRegistry.CountInState(NpcState.Waiting))
              .Append(", frozen ").Append(EvacuationRegistry.CountInState(NpcState.Frozen)).Append(")\n");
            if (r.Phase == ScenarioPhase.Stopped) sb.Append("<color=#fb6>STOPPED: ").Append(r.StopReason).Append("</color>\n");
        }
    }
}
