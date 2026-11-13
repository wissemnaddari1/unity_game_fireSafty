using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Grip pose hint for hands: which pose the hand takes on this grip point (used by the
    /// first-person arms, the avatar IK targets and XR hand visuals).
    /// </summary>
    public sealed class HandPoseHint : MonoBehaviour
    {
        public enum Pose { PowerGrip, Pinch, Press, FlatPalm, Ring }
        public Pose pose = Pose.PowerGrip;
        [Range(0f, 1f)] public float curl = 0.8f;
        [Tooltip("Optional second-hand grip (hose nozzle, blanket corner).")]
        public Transform offHandTarget;
    }
}
