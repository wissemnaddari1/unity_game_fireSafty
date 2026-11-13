using System.Text;
using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.Environment
{
    /// <summary>FS-T4 debug panel (F4): rooms (smoke layer, temperature, oxygen), exits, NavMesh agents, FPS.</summary>
    public sealed class EnvironmentDebugPanel : DebugPanel
    {
        float _fps;

        protected override void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt > 0f) _fps = Mathf.Lerp(_fps, 1f / dt, 0.05f);
            base.Update();
        }

        protected override void BuildText(StringBuilder sb)
        {
            sb.Append("FPS ").Append(Mathf.RoundToInt(_fps)).Append("   tier ").Append(FireQuality.HighTier ? "PC" : "Quest").Append('\n');
            var fs = FireSystem.Instance;
            if (fs != null && fs.Sim != null)
            {
                for (int r = 0; r < fs.RoomCount; r++)
                {
                    var room = fs.Room(r);
                    if (room == null || room.Index < 0) continue;
                    float bottom = fs.Sim.RoomLayerBottom(room.Index);
                    sb.Append(room.roomName).Append(": smoke ").Append(bottom < room.CeilingHeight - 0.05f ? bottom.ToString("0.0") + " m" : "-")
                      .Append("  ").Append(Mathf.RoundToInt(fs.Sim.RoomUpperTemp(room.Index))).Append(" °C  O2 ")
                      .Append(Mathf.RoundToInt(fs.Sim.RoomOxygen(room.Index) * 100f)).Append("%\n");
                }
            }
            var dir = BuildingDirectory.Instance;
            if (dir != null && dir.Exits != null)
            {
                sb.Append("Exits: ");
                for (int i = 0; i < dir.Exits.Count; i++)
                    sb.Append(dir.Exits[i].exitId).Append(dir.Exits[i].Blocked ? " BLOCKED  " : " open  ");
                sb.Append('\n');
            }
            sb.Append("Nav agents: ").Append(NavAgentRegistry.Count).Append('\n');
        }
    }

    /// <summary>Active NavMeshAgents register here (no FindObjects at runtime).</summary>
    public static class NavAgentRegistry
    {
        public static int Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Count = 0;
    }
}
