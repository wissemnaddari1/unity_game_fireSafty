using UnityEngine.InputSystem;
using System.Text;
using Project.Core;
using UnityEngine;

namespace Project.FS.Evaluation
{
    /// <summary>FS-T3 debug panel (F3): mode, live score by category, PASS scores, decision counts, last report.</summary>
    public sealed class EvaluationDebugPanel : DebugPanel
    {
        protected override void Update()
        {
            // M toggles Guided / Evaluation (dev shortcut for the demo).
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (KeyInput.Down(Key.M) && Visible)
                GameSession.Mode = GameSession.Mode == TrainingMode.Guided ? TrainingMode.Evaluation : TrainingMode.Guided;
            base.Update();
        }

        protected override void BuildText(StringBuilder sb)
        {
            sb.Append("Mode ").Append(GameSession.Mode).Append("  [M]   lang ").Append(Loc.Current).Append('\n');
            var ev = EvaluationController.Instance;
            if (ev == null) { sb.Append("no evaluation controller"); return; }
            var b = ev.Live;
            sb.Append("Live ").Append(b.Total.ToString("0.0")).Append("  (").Append(b.Grade).Append(")\n");
            sb.Append("Proc ").Append(Mathf.RoundToInt(b.Procedure)).Append("  Safety ").Append(Mathf.RoundToInt(b.Safety))
              .Append("  Tech ").Append(Mathf.RoundToInt(b.Technique)).Append("  Evac ").Append(Mathf.RoundToInt(b.Evacuation))
              .Append("  Time ").Append(Mathf.RoundToInt(b.Time)).Append('\n');
            sb.Append("Critical ").Append(b.Criticals).Append("  Errors ").Append(b.Errors).Append("  Warnings ").Append(b.Warnings).Append('\n');
            sb.Append("PASS: ");
            for (int i = 0; i < ev.PassScores.Count; i++) sb.Append(ev.PassScores[i]).Append(' ');
            sb.Append('\n');
            var log = DecisionLog.Shared;
            for (int i = Mathf.Max(0, log.Count - 6); i < log.Count; i++)
            {
                var e = log[i];
                sb.Append(((int)e.Time).ToString("000")).Append("s ").Append(e.Code).Append(' ').Append(e.Detail).Append('\n');
            }
            if (ev.LastReport != null) sb.Append("Report: ").Append(ev.LastReport.grade).Append(' ').Append(ev.LastExportPath).Append('\n');
        }
    }
}
