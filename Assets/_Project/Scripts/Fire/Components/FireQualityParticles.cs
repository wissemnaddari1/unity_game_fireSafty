using UnityEngine;

namespace Project.Fire
{
    /// <summary>Scales a particle system's emission and max particles down on the Quest tier.</summary>
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class FireQualityParticles : MonoBehaviour
    {
        [Range(0.1f, 1f)] public float questRateScale = 0.45f;

        void Awake()
        {
            if (FireQuality.HighTier) return;
            var ps = GetComponent<ParticleSystem>();
            var em = ps.emission;
            em.rateOverTimeMultiplier *= questRateScale;
            var main = ps.main;
            main.maxParticles = Mathf.Max(16, (int)(main.maxParticles * questRateScale));
        }
    }
}
