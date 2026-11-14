using Project.Core;
using UnityEngine;

namespace Project.FS.Evaluation
{
    /// <summary>Moves the player dot on an evacuation map widget (both screen and wrist maps).</summary>
    public sealed class MapDotFollower : MonoBehaviour
    {
        RectTransform _dot;
        Bounds _f;
        float _sx, _sz;

        public void Init(RectTransform dot, Bounds footprint, float sx, float sz) { _dot = dot; _f = footprint; _sx = sx; _sz = sz; }

        void LateUpdate()
        {
            var body = PlayerLocator.Body;
            if (_dot == null || body == null) return;
            Vector3 p = body.position;
            _dot.anchoredPosition = new Vector2((Mathf.Clamp(p.x, _f.min.x, _f.max.x) - _f.min.x) * _sx, (Mathf.Clamp(p.z, _f.min.z, _f.max.z) - _f.min.z) * _sz); // outside: the dot stays on the map edge
        }
    }
}
