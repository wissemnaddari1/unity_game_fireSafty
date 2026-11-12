namespace Project.Fire
{
    /// <summary>
    /// Two-zone smoke model per room: a hot smoke layer fills from the ceiling downward
    /// (layer bottom = ceiling - smoke volume / floor area). Exposure only happens when the
    /// eyes/nose are inside the layer, which is why crouching/crawling matters.
    /// </summary>
    public static class SmokeModel
    {
        public static float LayerBottom(float ceilingHeight, float smokeVolume, float floorArea)
        {
            if (floorArea <= 0f) return ceilingHeight;
            float depth = smokeVolume / floorArea;
            float bottom = ceilingHeight - depth;
            return bottom < 0f ? 0f : bottom;
        }

        public static bool EyeInLayer(float eyeHeight, float layerBottom) => eyeHeight >= layerBottom;

        /// <summary>
        /// Dose per second (1.0 dose = incapacitation). Inside the layer: density + heat driven.
        /// Just below the layer (30 cm) a small mixing exposure remains.
        /// </summary>
        public static float ExposureRate(float eyeHeight, float layerBottom, float density, float layerTemp)
        {
            if (density <= 0f) return 0f;
            float heat = layerTemp > 60f ? (layerTemp - 60f) / 400f : 0f;
            if (eyeHeight >= layerBottom)
            {
                float depthIn = eyeHeight - layerBottom;
                float depthFactor = 0.6f + (depthIn > 1f ? 1f : depthIn) * 0.4f;
                return (0.012f + 0.03f * density + 0.02f * heat) * depthFactor;
            }
            float gap = layerBottom - eyeHeight;
            if (gap < 0.3f) return 0.004f * density * (1f - gap / 0.3f);
            return 0f;
        }

        /// <summary>Approximate visibility (m) for the fog effect.</summary>
        public static float Visibility(bool eyeInLayer, float density)
        {
            if (!eyeInLayer) return 30f - 15f * Clamp01(density);
            float v = 12f * (1f - Clamp01(density)) + 0.8f;
            return v;
        }

        static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    /// <summary>Accumulated smoke dose -> health (pure, tested).</summary>
    public sealed class SmokeExposure
    {
        public float Dose { get; private set; }
        public float Health01 => Dose >= 1f ? 0f : 1f - Dose;
        public bool Incapacitated => Dose >= 1f;
        /// <summary>Last applied rate, for UI (cough, vignette).</summary>
        public float CurrentRate { get; private set; }

        public void Step(float dt, float rate)
        {
            CurrentRate = rate;
            if (rate > 0f) Dose += rate * dt;
            else Dose -= 0.002f * dt; // slow recovery in fresh air
            if (Dose < 0f) Dose = 0f;
        }

        public void Reset()
        {
            Dose = 0f;
            CurrentRate = 0f;
        }
    }
}
