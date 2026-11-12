using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// A room/zone for the smoke and oxygen model. Bounds come from the BoxCollider (trigger);
    /// the collider's bottom is the floor, its height the ceiling.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class FireRoom : MonoBehaviour
    {
        public string roomName = "Room";
        [Tooltip("Hazard zone label shown in the debug/evaluation (FS-T2).")]
        public bool isEscapeRoute;
        public bool isOutside;

        BoxCollider _box;

        public int Index { get; internal set; } = -1;

        public BoxCollider Box
        {
            get
            {
                if (_box == null) _box = GetComponent<BoxCollider>();
                return _box;
            }
        }

        public Bounds WorldBounds => Box.bounds;
        public float FloorY => WorldBounds.min.y;
        public float CeilingHeight => WorldBounds.size.y;
        public float FloorArea => WorldBounds.size.x * WorldBounds.size.z;

        public bool Contains(Vector3 p)
        {
            var b = WorldBounds;
            return p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z && p.y >= b.min.y - 0.2f && p.y <= b.max.y + 0.2f;
        }

        void Reset()
        {
            Box.isTrigger = true;
        }

        void OnDrawGizmos()
        {
            var b = Box.bounds;
            Gizmos.color = isEscapeRoute ? new Color(0.2f, 1f, 0.4f, 0.25f) : new Color(1f, 0.5f, 0.1f, 0.15f);
            Gizmos.DrawWireCube(b.center, b.size);
        }
    }
}
