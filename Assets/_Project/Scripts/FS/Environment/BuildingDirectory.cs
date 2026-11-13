using System.Collections.Generic;
using Project.Fire;
using UnityEngine;

namespace Project.FS.Environment
{
    /// <summary>
    /// Scene index of the building (FS-T4): rooms, exits, assembly point and named anchors (fire origins,
    /// NPC desks, victim positions, spawn points). Scenarios, NPCs and UI query it instead of searching.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public sealed class BuildingDirectory : MonoBehaviour
    {
        [SerializeField] EmergencyExit[] exits;
        [SerializeField] FireRoom[] rooms;
        [SerializeField] Transform[] anchors;
        [SerializeField] Bounds footprint = new Bounds(new Vector3(15f, 1.5f, 10f), new Vector3(30f, 3f, 20f));

        readonly Dictionary<string, Transform> _anchors = new Dictionary<string, Transform>();

        public static BuildingDirectory Instance { get; private set; }
        public IReadOnlyList<EmergencyExit> Exits => exits;
        public IReadOnlyList<FireRoom> Rooms => rooms;
        public AssemblyPoint Assembly => AssemblyPoint.Instance;
        public Bounds Footprint => footprint;

        void Awake()
        {
            Instance = this;
            _anchors.Clear();
            if (anchors != null) foreach (var a in anchors) if (a != null) _anchors[a.name] = a;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public Transform Anchor(string name) => name != null && _anchors.TryGetValue(name, out var t) ? t : null;

        /// <summary>All anchors whose name starts with a prefix (e.g. "Desk_").</summary>
        public void Anchors(string prefix, List<Transform> results)
        {
            results.Clear();
            if (anchors == null) return;
            foreach (var a in anchors) if (a != null && a.name.StartsWith(prefix)) results.Add(a);
        }

        public FireRoom Room(string roomName)
        {
            if (rooms == null) return null;
            foreach (var r in rooms) if (r != null && r.roomName == roomName) return r;
            return null;
        }

        public EmergencyExit Exit(string id)
        {
            if (exits == null) return null;
            foreach (var e in exits) if (e != null && e.exitId == id) return e;
            return null;
        }

        /// <summary>Nearest unblocked exit (straight line; NPCs refine with the NavMesh).</summary>
        public EmergencyExit NearestOpenExit(Vector3 from)
        {
            EmergencyExit best = null;
            float bestSq = float.MaxValue;
            if (exits == null) return null;
            foreach (var e in exits)
            {
                if (e == null || e.Blocked) continue;
                float sq = (e.transform.position - from).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = e; }
            }
            return best;
        }

        /// <summary>True when the point is outside the building footprint (evacuated).</summary>
        public bool IsOutside(Vector3 p)
        {
            var f = footprint;
            return p.x < f.min.x || p.x > f.max.x || p.z < f.min.z || p.z > f.max.z;
        }
    }
}
