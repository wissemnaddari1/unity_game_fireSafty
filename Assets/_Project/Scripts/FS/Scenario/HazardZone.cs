using System.Collections.Generic;
using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.Scenario
{
    /// <summary>
    /// Authored hazard area (FS-T2 hazard-zone detection): e.g. "in front of the burning archive door",
    /// "lift lobby during alarm", "kitchen while the oil burns". Active always, or only while its fire room
    /// burns / holds smoke / the alarm sounds. Checked by position (no physics triggers needed).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class HazardZone : MonoBehaviour
    {
        public enum When { Always, RoomBurning, RoomSmoky, AlarmRaised }

        public string code = "HAZARD_ZONE";
        public string messageEN = "Dangerous area";
        public string messageFR = "Zone dangereuse";
        public DecisionSeverity severity = DecisionSeverity.Warning;
        public When activeWhen = When.Always;
        public FireRoom room;

        static readonly List<HazardZone> s_All = new List<HazardZone>(16);
        BoxCollider _box;

        void Awake()
        {
            _box = GetComponent<BoxCollider>();
            _box.isTrigger = true;
        }

        void OnEnable() { if (!s_All.Contains(this)) s_All.Add(this); }
        void OnDisable() => s_All.Remove(this);

        public bool Active
        {
            get
            {
                var fs = FireSystem.Instance;
                switch (activeWhen)
                {
                    case When.RoomBurning:
                        if (fs == null || room == null || room.Index < 0) return false;
                        for (int i = 0; i < fs.Sim.NodeCount; i++)
                            if (fs.Sim.RoomOf(i) == room.Index && fs.Sim.State(i) == NodeState.Burning) return true;
                        return false;
                    case When.RoomSmoky:
                        return fs != null && room != null && room.Index >= 0 && fs.Sim.RoomDensity(room.Index) > 0.15f;
                    case When.AlarmRaised:
                        return AlarmSystem.Instance != null && AlarmSystem.Instance.IsRaised;
                    default: return true;
                }
            }
        }

        public bool Contains(Vector3 p) => _box != null && _box.bounds.Contains(p);

        public static HazardZone At(Vector3 p)
        {
            for (int i = 0; i < s_All.Count; i++) if (s_All[i].Contains(p)) return s_All[i];
            return null;
        }
    }
}
