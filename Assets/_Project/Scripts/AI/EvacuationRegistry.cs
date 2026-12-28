using System.Collections.Generic;
using System.Text;

namespace Project.AI
{
    /// <summary>
    /// Headcount source for FS-T2 evacuation validation: every NPC registers; the scenario asks how many
    /// are out, at the assembly point, missing, injured. Allocation-free queries (reused list).
    /// </summary>
    public static class EvacuationRegistry
    {
        static readonly List<NpcAgent> s_All = new List<NpcAgent>(32);
        static readonly StringBuilder s_Sb = new StringBuilder(256);

        public static IReadOnlyList<NpcAgent> All => s_All;
        public static int Total => s_All.Count;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear();

        public static void Register(NpcAgent a) { if (!s_All.Contains(a)) s_All.Add(a); }
        public static void Unregister(NpcAgent a) => s_All.Remove(a);

        /// <summary>A number of their own for everybody (standing place at the assembly point).</summary>
        public static int IndexOf(NpcAgent a) => System.Math.Max(0, s_All.IndexOf(a));

        public static int CountAtAssembly()
        {
            int n = 0;
            for (int i = 0; i < s_All.Count; i++) if (s_All[i].State == NpcState.AtAssembly) n++;
            return n;
        }

        public static int CountOutside()
        {
            int n = 0;
            for (int i = 0; i < s_All.Count; i++) if (s_All[i].IsOutside) n++;
            return n;
        }

        public static int CountInState(NpcState s)
        {
            int n = 0;
            for (int i = 0; i < s_All.Count; i++) if (s_All[i].State == s) n++;
            return n;
        }

        /// <summary>Names of people not at the assembly point (cached string, rebuilt on call).</summary>
        public static string MissingNames()
        {
            s_Sb.Clear();
            for (int i = 0; i < s_All.Count; i++)
            {
                var a = s_All[i];
                if (a.State == NpcState.AtAssembly) continue;
                if (s_Sb.Length > 0) s_Sb.Append(", ");
                s_Sb.Append(a.DisplayName);
            }
            return s_Sb.ToString();
        }
    }
}
