using System.Text;
using Project.Core;
using UnityEngine;

namespace Project.Fire
{
    /// <summary>Fire simulation debug panel (F9): nodes, rooms (O2, temperature, smoke layer), agents, events.</summary>
    public sealed class FireDebugPanel : DebugPanel
    {
        protected override void BuildText(StringBuilder sb)
        {
            var fs = FireSystem.Instance;
            if (fs == null || fs.Sim == null) { sb.Append("No FireSystem in scene"); return; }
            var sim = fs.Sim;
            var st = sim.Stats;
            sb.Append("t=").Append(sim.Time.ToString("0.0")).Append("s  burning ").Append(sim.BurningCount).Append('/').Append(sim.NodeCount)
              .Append("  total I ").Append(sim.TotalIntensity.ToString("0.00")).Append('\n');
            sb.Append("ignited ").Append(st.NodesIgnited).Append("  flare-ups ").Append(st.FlareUps).Append("  hazards ").Append(st.Hazards)
              .Append("  reignite ").Append(st.Reignitions).Append("  backdraft ").Append(st.Backdrafts).Append('\n');
            sb.Append("agents kg: W ").Append(st.AgentWater.ToString("0.0")).Append(" F ").Append(st.AgentFoam.ToString("0.0"))
              .Append(" CO2 ").Append(st.AgentCO2.ToString("0.0")).Append(" P ").Append(st.AgentPowder.ToString("0.0"))
              .Append(" blanket ").Append(st.BlanketUses.ToString("0")).Append('\n');
            for (int r = 0; r < fs.RoomCount && r < 8; r++)
            {
                var room = fs.Room(r);
                sb.Append(room.roomName).Append(": O2 ").Append((sim.RoomOxygen(r) * 21f).ToString("0.0")).Append("% ")
                  .Append(sim.RoomUpperTemp(r).ToString("0")).Append("C layer@").Append(sim.RoomLayerBottom(r).ToString("0.00"))
                  .Append("m dens ").Append(sim.RoomDensity(r).ToString("0.00")).Append('\n');
            }
            for (int d = 0; d < fs.DoorCount && d < 6; d++)
            {
                var door = fs.Door(d);
                sb.Append("door ").Append(door.name).Append(" open ").Append(door.OpenFraction.ToString("0.00"))
                  .Append(" hot ").Append(sim.DoorHotSideTemp(door.Index).ToString("0")).Append('C')
                  .Append(sim.BackdraftRisk(door.Index) ? " BACKDRAFT RISK" : string.Empty).Append('\n');
            }
            var sensor = PlayerSmokeSensor.Instance;
            if (sensor != null)
                sb.Append("player eye ").Append(sensor.EyeHeight.ToString("0.00")).Append("m in smoke ").Append(sensor.HeadInSmoke ? "YES" : "no")
                  .Append(" health ").Append((sensor.Health01 * 100f).ToString("0")).Append("%\n");
            var alarm = AlarmSystem.Instance;
            if (alarm != null) sb.Append("alarm: ").Append(alarm.IsRaised ? alarm.RaisedBy.ToString() : "-").Append('\n');
        }
    }
}
