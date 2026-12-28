using UnityEngine;

namespace Project.Core
{
    public enum LocomotionStyle { Teleport, Smooth }
    public enum TurnStyle { Snap, Smooth }

    /// <summary>
    /// VR comfort defaults: teleport + snap turn, tunnelling vignette, standing, max 3 Hz flashing.
    /// Loaded from Resources/ComfortSettings (created by Tools > Setup > Configure Project).
    /// </summary>
    [CreateAssetMenu(menuName = "Project/Comfort Settings", fileName = "ComfortSettings")]
    public sealed class ComfortSettings : ScriptableObject
    {
        public LocomotionStyle locomotion = LocomotionStyle.Teleport;
        public TurnStyle turn = TurnStyle.Snap;
        [Range(15f, 90f)] public float snapTurnDegrees = 45f;
        [Tooltip("VR walking speed (m/s): left stick in smooth mode, W/A/S/D in the simulator.")]
        [Range(1f, 4f)] public float moveSpeed = 2.5f;
        public bool vignette = true;
        public bool seated;
        [Tooltip("Extra virtual height added when playing seated (metres).")]
        public float seatedHeightOffset = 0.45f;
        [Tooltip("Photosensitivity rule: no light/alarm flashing above this frequency.")]
        public float maxFlashHz = 3f;
        public float desktopMouseSensitivity = 0.08f;

        /// <summary>Walking speeds offered on the wrist menu's comfort page (m/s).</summary>
        public static readonly float[] MoveSpeeds = { 1.6f, 2.5f, 3.5f };

        /// <summary>VR running speed (m/s): 4 at the default walk, like on Desktop.</summary>
        public float RunSpeed => Mathf.Min(moveSpeed * 1.6f, 5f);

        /// <summary>The next offered walking speed, back to the slowest after the fastest.</summary>
        public static float NextMoveSpeed(float current)
        {
            foreach (float v in MoveSpeeds) if (v > current + 0.01f) return v;
            return MoveSpeeds[0];
        }

        static ComfortSettings s_Current;

        public static ComfortSettings Current
        {
            get
            {
                if (s_Current == null)
                {
                    s_Current = Resources.Load<ComfortSettings>("ComfortSettings");
                    if (s_Current == null) s_Current = CreateInstance<ComfortSettings>();
                }
                return s_Current;
            }
        }

        /// <summary>Clamps a requested flash frequency to the photosensitivity limit.</summary>
        public static float ClampFlashHz(float requestedHz, float maxHz) =>
            requestedHz < 0f ? 0f : (requestedHz > maxHz ? maxHz : requestedHz);
    }
}
