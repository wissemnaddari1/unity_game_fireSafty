using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Effect budget per quality tier. Quality level 0 = "Mobile" (Quest tier), 1 = "PC".
    /// Quest: ~45% particles, no sparks, no light shadows, hard-edged smoke material.
    /// </summary>
    public static class FireQuality
    {
        public static bool HighTier => QualitySettings.GetQualityLevel() >= 1;
        public static float ParticleScale => HighTier ? 1f : 0.45f;
        public static bool Sparks => HighTier;
        public static bool LightShadows => HighTier;
        public static int MaxShadowedFireLights => HighTier ? 2 : 0;
    }
}
