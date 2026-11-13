using UnityEngine;

namespace Project.FS.Environment
{
    /// <summary>Outside assembly point: area where everybody must gather for the headcount.</summary>
    public sealed class AssemblyPoint : MonoBehaviour
    {
        public float radius = 6f;
        public Transform[] standSlots;

        public static AssemblyPoint Instance { get; private set; }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        public bool Contains(Vector3 p)
        {
            Vector3 d = p - transform.position; d.y = 0f;
            return d.sqrMagnitude <= radius * radius;
        }

        /// <summary>Spot for NPC i (deterministic sunflower spread around the sign).</summary>
        public Vector3 Slot(int i)
        {
            if (standSlots != null && standSlots.Length > 0) return standSlots[i % standSlots.Length].position;
            float a = i * 2.39996f;
            float r = 1.2f + 0.55f * Mathf.Sqrt(i);
            return transform.position + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0f, 0.8f, 0.3f, 0.4f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
