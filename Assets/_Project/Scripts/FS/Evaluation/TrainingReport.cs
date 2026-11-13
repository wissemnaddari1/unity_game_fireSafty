using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Project.Core;

namespace Project.FS.Evaluation
{
    /// <summary>One line of the report timeline.</summary>
    [Serializable]
    public struct TimelineItem
    {
        public float t;
        public string code;
        public string detail;
        public string severity;
        public string source;
    }

    [Serializable]
    public struct FireStatsSummary
    {
        public int nodesIgnited, flareUps, hazards, reignitions, backdrafts;
        public float peakIntensity, firstIgnition, lastExtinguish;
        public float waterKg, foamKg, co2Kg, powderKg, blankets;
    }

    /// <summary>
    /// FS-T3 final report: scenario, mode, date, grade, category scores, steps with timers, error list,
    /// full decision timeline, fire statistics, evacuation summary. Serialises to JSON and to a readable
    /// TXT (FR / EN headings), exported to persistentDataPath/Reports.
    /// </summary>
    [Serializable]
    public sealed class TrainingReport
    {
        public string scenarioId, scenarioTitle, mode, language, date, outcome;
        public float durationSeconds;
        public string grade;
        public float total, procedure, safety, technique, evacuation, time;
        public int criticals, errors, warnings;
        public List<StepResult> steps = new List<StepResult>();
        public List<TimelineItem> timeline = new List<TimelineItem>();
        public List<string> errorList = new List<string>();
        public List<int> passScores = new List<int>();
        public FireStatsSummary fire;
        public bool evacuated, atAssembly;
        public float evacuationSeconds = -1f;
        public int headcountOk, headcountTotal;
        public string missing;
        public string disclaimer = "Training simulation - not a certificate. Protocols to be validated by the instructor.";

        public void Fill(ScoreBreakdown b)
        {
            grade = b.Grade; total = b.Total; procedure = b.Procedure; safety = b.Safety; technique = b.Technique;
            evacuation = b.Evacuation; time = b.Time; criticals = b.Criticals; errors = b.Errors; warnings = b.Warnings;
        }

        public void AddDecisions(IReadOnlyList<DecisionEntry> entries)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                timeline.Add(new TimelineItem { t = (float)e.Time, code = e.Code, detail = e.Detail, severity = e.Severity.ToString(), source = e.Source });
                var s = ScoreCalculator.Scored(e);
                if (s.HasValue && s.Value >= DecisionSeverity.Warning)
                    errorList.Add(Fmt(e.Time) + "  [" + s.Value + "] " + e.Code + (string.IsNullOrEmpty(e.Detail) ? "" : " – " + e.Detail));
            }
        }

        static string Fmt(double t)
        {
            int s = (int)Math.Max(0, t);
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        public string ToJson() => UnityEngine.JsonUtility.ToJson(this, true);

        public string ToText()
        {
            var sb = new StringBuilder(4096);
            var inv = CultureInfo.InvariantCulture;
            sb.AppendLine("EMERGENCY RESPONSE: Fire + First Aid — RAPPORT D'ÉVALUATION / EVALUATION REPORT");
            sb.AppendLine(new string('=', 72));
            sb.AppendLine($"Scénario / Scenario : {scenarioId} – {scenarioTitle}");
            sb.AppendLine($"Mode : {mode}    Langue : {language}    Date : {date}");
            sb.AppendLine($"Résultat / Outcome : {outcome}    Durée / Duration : {Fmt(durationSeconds)}");
            sb.AppendLine();
            sb.AppendLine($"NOTE / GRADE : {grade}    SCORE : {total.ToString("0.0", inv)} / 100");
            sb.AppendLine($"  Procédure {procedure:0}  |  Sécurité {safety:0}  |  Technique {technique:0}  |  Évacuation {evacuation:0}  |  Temps {time:0}");
            sb.AppendLine($"  Critiques {criticals}   Erreurs {errors}   Avertissements {warnings}");
            sb.AppendLine();
            sb.AppendLine("ÉTAPES / STEPS");
            foreach (var s in steps)
                sb.AppendLine($"  [{(s.Done ? "x" : " ")}] {s.Id,-6} {s.Title,-48} {(s.Done ? Fmt(s.ActualSeconds) : "--:--")} (attendu {Fmt(s.ExpectedSeconds)}){(s.Optional ? " opt" : "")}");
            sb.AppendLine();
            sb.AppendLine("ERREURS / ERRORS");
            if (errorList.Count == 0) sb.AppendLine("  aucune / none");
            foreach (var e in errorList) sb.AppendLine("  " + e);
            sb.AppendLine();
            sb.AppendLine("FEU / FIRE");
            sb.AppendLine($"  Foyers allumés {fire.nodesIgnited}, reprises {fire.reignitions}, embrasements {fire.flareUps}, dangers {fire.hazards}, backdrafts {fire.backdrafts}, intensité max {fire.peakIntensity:0.00}");
            sb.AppendLine($"  Agents : eau {fire.waterKg:0.0} kg, mousse {fire.foamKg:0.0}, CO2 {fire.co2Kg:0.0}, poudre {fire.powderKg:0.0}, couvertures {fire.blankets:0}");
            if (passScores.Count > 0) sb.AppendLine("  PASS : " + string.Join(", ", passScores));
            sb.AppendLine();
            sb.AppendLine("ÉVACUATION / EVACUATION");
            sb.AppendLine($"  Sorti / out : {(evacuated ? "oui" : "non")} {(evacuationSeconds >= 0f ? Fmt(evacuationSeconds) : "")}   Point de rassemblement : {(atAssembly ? "oui" : "non")}");
            sb.AppendLine($"  Appel / headcount : {headcountOk} / {headcountTotal}{(string.IsNullOrEmpty(missing) ? "" : "   manquants : " + missing)}");
            sb.AppendLine();
            sb.AppendLine("CHRONOLOGIE / TIMELINE");
            foreach (var t in timeline) sb.AppendLine($"  {Fmt(t.t)}  {t.severity,-8} {t.code,-26} {t.detail}");
            sb.AppendLine();
            sb.AppendLine(disclaimer);
            return sb.ToString();
        }

        /// <summary>Writes JSON + TXT; returns the TXT path.</summary>
        public string Export(string folder)
        {
            Directory.CreateDirectory(folder);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string baseName = Path.Combine(folder, $"Report_{scenarioId}_{stamp}");
            File.WriteAllText(baseName + ".json", ToJson(), Encoding.UTF8);
            File.WriteAllText(baseName + ".txt", ToText(), Encoding.UTF8);
            return baseName + ".txt";
        }
    }
}
