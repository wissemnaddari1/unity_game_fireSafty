using UnityEngine;

namespace Project.Core
{
    static class CoreBootstrap
    {
        static double Now() => Time.timeAsDouble;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Init()
        {
            DecisionLog.Shared.Clear();
            DecisionLog.Shared.Clock = Now;
            TickHub.TimeScaleMultiplier = 1f;
        }
    }
}
