using System.Collections.Generic;
using System.Text;
using Project.Core;
using Project.FS.Scenario;
using TMPro;
using UnityEngine;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// End screen of an exercise: the score out of 100, then two plain lists, "what you did" and "what you did not do",
    /// and a few pieces of advice for next time. A training: no win, no lose, no grade letter on screen (the letter
    /// stays in the exported file for the instructor). Built into the "Report" panel of the HUD; the HUD adds the buttons.
    /// </summary>
    public static class TrainingReportView
    {
        static readonly Color Ink = new Color(0.93f, 0.95f, 0.97f);
        static readonly Color Card = new Color(0.1f, 0.14f, 0.2f, 0.95f);
        static readonly Color Todo = new Color(1f, 0.68f, 0.3f);
        public const int MaxTips = 3;

        public static void Build(RectTransform panel, TrainingReport r, ScenarioDefinition def)
        {
            // Score.
            var box = UiKit.Round(UiKit.Box(panel, "Score", new Vector2(0.03f, 0.72f), new Vector2(0.24f, 0.96f), Vector2.zero, Vector2.zero, UiKit.Accent)).transform;
            var dark = new Color(0.03f, 0.06f, 0.09f);
            var n = Text(box, "Value", 0f, 0.24f, 1f, 1f, 110f, TextAlignmentOptions.Center, dark, true);
            n.text = Mathf.RoundToInt(r.total).ToString();
            Text(box, "Of", 0f, 0.02f, 1f, 0.3f, 28f, TextAlignmentOptions.Center, dark, true).text = UiKit.Pick("sur 100", "out of 100", "من 100");
            // Heading.
            Split(r, def, out var done, out var todo);
            var head = Text(panel, "Head", 0.265f, 0.72f, 0.97f, 0.96f, 28f, TextAlignmentOptions.Left, Ink, false);
            string title = def != null ? UiKit.Pick(def.titleFR, def.titleEN, def.titleAR) : r.scenarioTitle;
            head.text = "<size=140%><b>" + UiKit.Pick("Exercice terminé", "Exercise finished", "انتهى التمرين") + "</b></size>\n" + title + "\n<color=#9fb3c4>" +
                        UiKit.Pick("Étapes faites", "Steps done", "الخطوات المنجزة") + " : " + done.Count + " / " + (done.Count + todo.Count) + "     " +
                        UiKit.Pick("Durée", "Time", "المدة") + " : " + Clock(r.durationSeconds) + "</color>";
            UiKit.Dir(head, TextAlignmentOptions.Left);
            // The two lists.
            List(panel, "Done", 0.03f, 0.495f, UiKit.Pick("Ce que vous avez fait", "What you did", "ما قمت به"), "✓", UiKit.Good, done,
                UiKit.Pick("Rien pour cette fois.", "Nothing this time.", "لا شيء هذه المرة."));
            List(panel, "NotDone", 0.505f, 0.97f, UiKit.Pick("Ce que vous n'avez pas fait", "What you did not do", "ما لم تقم به"), "✗", Todo, todo,
                UiKit.Pick("Rien : vous avez tout fait.", "Nothing: you did everything.", "لا شيء: قمت بكل الخطوات."));
            // Advice.
            var tips = Tips(r);
            var tb = UiKit.Round(UiKit.Box(panel, "Advice", new Vector2(0.03f, 0.145f), new Vector2(0.97f, 0.305f), Vector2.zero, Vector2.zero, Card)).transform;
            var t = Text(tb, "Text", 0.015f, 0.04f, 0.985f, 0.96f, 21f, TextAlignmentOptions.Left, Ink, false);
            var sb = new StringBuilder(256);
            sb.Append("<b><color=#5cd>").Append(UiKit.Pick("À retenir pour la prochaine fois", "To remember for next time", "للتذكر في المرة القادمة")).Append("</color></b>");
            if (tips.Count == 0) sb.Append('\n').Append(todo.Count > 0
                ? UiKit.Pick("Refaites l'exercice en mode guidé : la carte vous montre chaque étape.", "Do the exercise again in guided mode: the card shows you each step.", "أعد التمرين في الوضع الموجه: البطاقة تريك كل خطوة.")
                : UiKit.Pick("Vos gestes étaient sûrs, continuez ainsi.", "Your actions were safe, keep it up.", "كانت تصرفاتك آمنة، واصل هكذا."));
            foreach (var s in tips) sb.Append("\n• ").Append(s);
            t.text = sb.ToString();
            UiKit.Dir(t, TextAlignmentOptions.Left);
        }

        /// <summary>Steps done / not done, in the player's language. An optional step that was not needed is not listed.</summary>
        public static void Split(TrainingReport r, ScenarioDefinition def, out List<string> done, out List<string> todo)
        {
            done = new List<string>(); todo = new List<string>();
            for (int i = 0; i < r.steps.Count; i++)
            {
                var s = r.steps[i];
                string title = s.Title;
                if (def != null && i < def.steps.Length) title = UiKit.Pick(def.steps[i].titleFR, def.steps[i].titleEN, def.steps[i].titleAR);
                if (s.Done) done.Add(title);
                else if (!s.Optional) todo.Add(title);
            }
        }

        /// <summary>The most important pieces of advice of this run, each one once, the most serious first.</summary>
        public static List<string> Tips(TrainingReport r)
        {
            var found = new List<(int weight, int order, string code)>();
            var seen = new HashSet<object>();
            var sorted = new List<(int weight, int order, string code)>();
            for (int i = 0; i < r.timeline.Count; i++)
            {
                var e = r.timeline[i];
                if (!SafetyTips.Has(e.code) || !System.Enum.TryParse(e.severity, out DecisionSeverity own)) continue;
                var sev = ScoreCalculator.Scored(new DecisionEntry { Code = e.code, Severity = own });
                int w = sev.HasValue ? (int)sev.Value : -1;
                if (w < (int)DecisionSeverity.Warning && e.code != "HEADCOUNT_REPORTED" && e.code != "FIRE_BURNED_OUT") continue;
                sorted.Add((w, i, e.code));
            }
            sorted.Sort((a, b) => a.weight != b.weight ? b.weight.CompareTo(a.weight) : a.order.CompareTo(b.order));
            foreach (var s in sorted) if (found.Count < MaxTips && seen.Add(SafetyTips.Key(s.code))) found.Add(s);
            var l = new List<string>(found.Count);
            foreach (var s in found) l.Add(SafetyTips.For(s.code));
            return l;
        }

        static void List(RectTransform panel, string name, float x0, float x1, string title, string mark, Color color, List<string> items, string none)
        {
            var card = UiKit.Round(UiKit.Box(panel, name, new Vector2(x0, 0.32f), new Vector2(x1, 0.7f), Vector2.zero, Vector2.zero, Card)).transform;
            var h = Text(card, "Title", 0.03f, 0.84f, 0.97f, 0.98f, 26f, TextAlignmentOptions.Left, color, true);
            h.text = title;
            UiKit.Dir(h, TextAlignmentOptions.Left);
            var sb = new StringBuilder(256);
            string hex = ColorUtility.ToHtmlStringRGB(color);
            foreach (var s in items) sb.Append("<color=#").Append(hex).Append('>').Append(mark).Append("</color>  ").Append(s).Append('\n');
            if (items.Count == 0) sb.Append(none);
            var t = Text(card, "Items", 0.03f, 0.03f, 0.97f, 0.83f, 22f, TextAlignmentOptions.TopLeft, Ink, false);
            t.text = sb.ToString().TrimEnd('\n');
            UiKit.Dir(t, TextAlignmentOptions.TopLeft);
        }

        static TextMeshProUGUI Text(Transform parent, string name, float x0, float y0, float x1, float y1, float size, TextAlignmentOptions align, Color c, bool bold)
        {
            var t = UiKit.Text(UiKit.Rect(parent, name, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero), "Text", size, align, c, bold);
            t.rectTransform.offsetMin = Vector2.zero; t.rectTransform.offsetMax = Vector2.zero;
            t.enableAutoSizing = true; t.fontSizeMin = Mathf.Min(14f, size); t.fontSizeMax = size;
            return t;
        }

        static string Clock(float s)
        {
            int t = Mathf.Max(0, Mathf.RoundToInt(s));
            return (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
        }
    }
}
