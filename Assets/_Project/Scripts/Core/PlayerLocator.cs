using UnityEngine;

namespace Project.Core
{
    /// <summary>
    /// Where the player's head and body are, whatever the platform (VR camera or desktop look pivot).
    /// Set by Project.FS.XR.PlayerModeController; read by smoke, hazard zones and NPCs.
    /// </summary>
    public static class PlayerLocator
    {
        public static Transform Head { get; set; }
        public static Transform Body { get; set; }
        public static bool IsVR { get; set; }
        /// <summary>Current body stance: desktop keys (C/X) or, in VR, the real head height (physical crouch).</summary>
        public static Stance Stance { get; set; }
        /// <summary>Eye height above the floor the player stands on (metres).</summary>
        public static float EyeHeight { get; set; } = 1.65f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Head = null;
            Body = null;
            IsVR = false;
            Stance = Stance.Stand;
            EyeHeight = 1.65f;
        }
    }
}
