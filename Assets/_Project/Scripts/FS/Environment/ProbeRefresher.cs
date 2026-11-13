using UnityEngine;
using UnityEngine.Rendering;

namespace Project.FS.Environment
{
    /// <summary>
    /// Renders scripted reflection probes once after load (and on demand, e.g. after a power failure),
    /// one probe per frame to avoid a hitch, instead of every frame.
    /// </summary>
    public sealed class ProbeRefresher : MonoBehaviour
    {
        [SerializeField] ReflectionProbe[] probes;
        int _next = -1;

        void Start() => RefreshAll();

        public void RefreshAll() => _next = 0;

        void Update()
        {
            if (_next < 0 || probes == null) return;
            if (_next >= probes.Length) { _next = -1; return; }
            var p = probes[_next++];
            if (p != null && p.mode == ReflectionProbeMode.Realtime) p.RenderProbe();
        }
    }
}
