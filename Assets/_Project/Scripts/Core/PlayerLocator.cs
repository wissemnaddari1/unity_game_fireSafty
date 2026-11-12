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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Head = null;
            Body = null;
            IsVR = false;
        }
    }
}
