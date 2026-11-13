using System.Collections.Generic;
using UnityEngine;

namespace Project.FirstAid
{
    /// <summary>Cool running water within reach (tap, hose, bottled-water station) for burn cooling.</summary>
    public sealed class WaterSource : MonoBehaviour
    {
        public float radius = 3f;
        static readonly List<WaterSource> s_All = new List<WaterSource>(8);

        void OnEnable() { if (!s_All.Contains(this)) s_All.Add(this); }
        void OnDisable() => s_All.Remove(this);

        public static bool Near(Vector3 p)
        {
            for (int i = 0; i < s_All.Count; i++)
                if ((s_All[i].transform.position - p).sqrMagnitude < s_All[i].radius * s_All[i].radius) return true;
            return false;
        }
    }
}
