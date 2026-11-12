using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Something that can burn. One simulation node per fire point (large objects such as a sofa or a
    /// desk get several points so the fire visibly creeps across them). Drives charring on its
    /// renderers (darkening + glowing embers) from the simulation.
    /// </summary>
    public sealed class FuelObject : MonoBehaviour
    {
        static readonly int s_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int s_EmissionColor = Shader.PropertyToID("_EmissionColor");

        public FuelType fuelType;
        [Min(0.05f)] public float fuelMassKg = 10f;
        [Tooltip("Room override; empty = found from FireRoom bounds.")]
        public FireRoom room;
        [Tooltip("Electrical circuit feeding this object (-1 = none).")]
        public int circuit = -1;
        [Tooltip("Gas line feeding this object (-1 = none).")]
        public int gasLine = -1;
        public bool startsBurning;
        [Range(0.05f, 1f)] public float startIntensity = 0.35f;
        [Tooltip("Points where flames sit (base of flames). Empty = this transform.")]
        public Transform[] firePoints;
        [Tooltip("Renderers that char (darken) and glow as the object burns.")]
        public Renderer[] charRenderers;

        MaterialPropertyBlock _mpb;
        Color[] _base;
        float _lastChar = -1f, _lastGlow = -1f;

        public int FirstNode { get; internal set; } = -1;
        public int NodeCount { get; internal set; }
        public int PointCount => firePoints != null && firePoints.Length > 0 ? firePoints.Length : 1;

        public Vector3 PointPosition(int k)
        {
            if (firePoints != null && k < firePoints.Length && firePoints[k] != null) return firePoints[k].position;
            return transform.position;
        }

        public Transform PointTransform(int k)
        {
            if (firePoints != null && k < firePoints.Length && firePoints[k] != null) return firePoints[k];
            return transform;
        }

        void Awake()
        {
            if (charRenderers == null || charRenderers.Length == 0) charRenderers = GetComponentsInChildren<Renderer>();
            _mpb = new MaterialPropertyBlock();
            _base = new Color[charRenderers.Length];
            for (int i = 0; i < charRenderers.Length; i++)
            {
                var m = charRenderers[i] != null ? charRenderers[i].sharedMaterial : null;
                _base[i] = m != null && m.HasProperty(s_BaseColor) ? m.GetColor(s_BaseColor) : Color.white;
            }
        }

        /// <summary>char01 = how burnt (0 new, 1 charred); glow01 = ember glow (burning now).</summary>
        public void ApplyBurnVisual(float char01, float glow01)
        {
            if (Mathf.Abs(char01 - _lastChar) < 0.01f && Mathf.Abs(glow01 - _lastGlow) < 0.02f) return;
            _lastChar = char01;
            _lastGlow = glow01;
            var charCol = new Color(0.05f, 0.045f, 0.04f, 1f);
            var ember = new Color(1.6f, 0.35f, 0.05f, 1f) * (glow01 * char01);
            for (int i = 0; i < charRenderers.Length; i++)
            {
                var r = charRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(s_BaseColor, Color.Lerp(_base[i], charCol, char01 * 0.92f));
                _mpb.SetColor(s_EmissionColor, ember);
                r.SetPropertyBlock(_mpb);
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0f, 0.8f);
            for (int k = 0; k < PointCount; k++) Gizmos.DrawWireSphere(PointPosition(k), 0.1f);
            if (fuelType != null)
            {
                Gizmos.color = new Color(1f, 0.4f, 0f, 0.15f);
                Gizmos.DrawWireSphere(PointPosition(0), fuelType.parameters.spreadRadius);
            }
        }
    }
}
