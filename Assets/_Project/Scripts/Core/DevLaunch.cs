using UnityEngine;

namespace Project.Core
{
    /// <summary>
    /// Editor-only handoff for Tools > Demo > Jump to Level N / Play Demo segment: the menu item stores the
    /// request in EditorPrefs and enters Play mode; this reads it before the first scene loads.
    /// </summary>
    public static class DevLaunch
    {
        public const string ScenarioKey = "ER_JumpScenario";
        public const string DemoKey = "ER_JumpDemo";
        public const string ModeKey = "ER_JumpMode";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
#if UNITY_EDITOR
            string s = UnityEditor.EditorPrefs.GetString(ScenarioKey, "");
            if (!string.IsNullOrEmpty(s)) GameSession.PendingScenario = s;
            string d = UnityEditor.EditorPrefs.GetString(DemoKey, "");
            if (!string.IsNullOrEmpty(d)) GameSession.PendingDemoTask = d;
            int m = UnityEditor.EditorPrefs.GetInt(ModeKey, -1);
            if (m >= 0) GameSession.Mode = (TrainingMode)m;
            UnityEditor.EditorPrefs.DeleteKey(ScenarioKey);
            UnityEditor.EditorPrefs.DeleteKey(DemoKey);
            UnityEditor.EditorPrefs.DeleteKey(ModeKey);
#endif
        }
    }
}
