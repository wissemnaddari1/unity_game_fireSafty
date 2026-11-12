using UnityEngine;

namespace Project.Core
{
    /// <summary>
    /// One 60-second demo segment for the professor (Demo Mode "Show me" button).
    /// Eight assets in total: FS-T1..FS-T4 and First Aid ST1..ST4.
    /// </summary>
    [CreateAssetMenu(menuName = "Project/Demo Segment", fileName = "DemoSegment")]
    public sealed class DemoSegmentDefinition : ScriptableObject
    {
        public string taskCode = "FS-T1";
        public string title = "VR setup";
        [TextArea(2, 5)] public string summary;
        [Tooltip("Scene to load (must be in Build Settings).")]
        public string sceneName;
        [Tooltip("Name of a Transform in the scene the player is teleported to.")]
        public string spawnPointName;
        [Tooltip("Optional scenario step id to jump to (FS-T2 / First Aid levels).")]
        public string startStepId;
        public float durationSeconds = 60f;
        [Tooltip("What to show during the segment, in order (shown as on-screen beats).")]
        public string[] beats;
    }
}
