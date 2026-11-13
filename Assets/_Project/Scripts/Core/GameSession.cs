using System;
using UnityEngine;

namespace Project.Core
{
    public enum TrainingMode { Guided, Evaluation }

    /// <summary>
    /// Session state shared by every scene (no scene references): selected scenario/level, Guided vs
    /// Evaluation mode, demo segment, campaign progress and results of each level for the final report.
    /// </summary>
    public static class GameSession
    {
        public static TrainingMode Mode = TrainingMode.Guided;
        public static string PendingScenario = "F1";
        public static string PendingDemoTask;
        public static bool CampaignActive;
        public static int CampaignIndex;
        public static readonly string[] CampaignOrder = { "F1", "F2", "F3", "FA" };

        public static event Action<string> ScenarioRequested;

        /// <summary>Score (0-100) per completed level, filled by FS-T3.</summary>
        public static readonly System.Collections.Generic.Dictionary<string, int> Scores =
            new System.Collections.Generic.Dictionary<string, int>();

        public static void Request(string scenarioId)
        {
            PendingScenario = scenarioId;
            ScenarioRequested?.Invoke(scenarioId);
        }

        public static string NextInCampaign()
        {
            if (!CampaignActive) return null;
            CampaignIndex++;
            return CampaignIndex < CampaignOrder.Length ? CampaignOrder[CampaignIndex] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetEvents() => ScenarioRequested = null;
    }
}
