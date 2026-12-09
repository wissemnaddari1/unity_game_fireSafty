using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Grab pose for one kind of grip (extinguisher handle, hose, pin ring, blanket corner, kit handle, AED handle,
    /// door handle, phone...): finger curls and where the hand sits on the item. Authored for the RIGHT hand in the
    /// item's grip frame (the item's attach / grip point: +Z along the fingers' wrap axis, +Y up); the left hand is
    /// the mirror image across the grip frame's YZ plane (x → -x, rotation mirrored), so one asset serves both hands.
    /// </summary>
    [CreateAssetMenu(menuName = "Project/Hand Pose", fileName = "HandPose")]
    public sealed class HandPoseAsset : ScriptableObject
    {
        [Range(0f, 1f)] public float thumb = 0.6f;
        [Range(0f, 1f)] public float index = 0.75f;
        [Range(0f, 1f)] public float middle = 0.8f;
        [Range(0f, 1f)] public float ring = 0.8f;
        [Range(0f, 1f)] public float little = 0.8f;
        [Tooltip("Extra curl added by the trigger while held (squeeze lever / pressure).")]
        [Range(0f, 1f)] public float squeeze = 0.15f;
        [Tooltip("Right-hand controller (palm) position relative to the grip frame (metres).")]
        public Vector3 rightPosition = new Vector3(0f, 0f, 0f);
        [Tooltip("Right-hand controller rotation relative to the grip frame.")]
        public Vector3 rightEuler = Vector3.zero;

        public float Curl(int finger)
        {
            switch (finger) { case 0: return thumb; case 1: return index; case 2: return middle; case 3: return ring; default: return little; }
        }

        /// <summary>Hand attach pose in the grip frame for the given hand (left = mirrored).</summary>
        public void AttachPose(bool right, out Vector3 position, out Quaternion rotation)
        {
            position = rightPosition;
            rotation = Quaternion.Euler(rightEuler);
            if (right) return;
            position = Mirror(position);
            rotation = Mirror(rotation);
        }

        /// <summary>Mirror across the YZ plane (x flips).</summary>
        public static Vector3 Mirror(Vector3 p) => new Vector3(-p.x, p.y, p.z);

        /// <summary>Rotation mirrored across the YZ plane: (x, y, z, w) → (x, -y, -z, w).</summary>
        public static Quaternion Mirror(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);

        public static HandPoseAsset Create(string name, float thumb, float index, float middle, float ring, float little, Vector3 pos, Vector3 euler, float squeeze = 0.15f)
        {
            var a = CreateInstance<HandPoseAsset>();
            a.name = name;
            a.thumb = thumb; a.index = index; a.middle = middle; a.ring = ring; a.little = little;
            a.rightPosition = pos; a.rightEuler = euler; a.squeeze = squeeze;
            return a;
        }
    }
}
