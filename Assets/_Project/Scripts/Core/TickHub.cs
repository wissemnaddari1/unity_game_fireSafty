using System.Collections.Generic;
using UnityEngine;

namespace Project.Core
{
    public interface ITickable
    {
        /// <summary>Called at a fixed rate (default 10 Hz) with the fixed interval.</summary>
        void Tick(float fixedDelta);
    }

    /// <summary>
    /// Single MonoBehaviour driving every low-frequency simulation system (fire, smoke, NPC
    /// decisions). Iteration uses a plain List and index loop: zero allocations per frame.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class TickHub : MonoBehaviour
    {
        static TickHub s_Instance;
        readonly List<ITickable> _tickables = new List<ITickable>(64);
        readonly FixedTickScheduler _scheduler = new FixedTickScheduler(0.1f, 3);

        public static float Interval => 0.1f;
        public static float Alpha => s_Instance != null ? s_Instance._scheduler.Alpha : 0f;
        public static float TimeScaleMultiplier { get; set; } = 1f;

        static TickHub Instance
        {
            get
            {
                if (s_Instance == null)
                {
                    var go = new GameObject("[TickHub]");
                    DontDestroyOnLoad(go);
                    s_Instance = go.AddComponent<TickHub>();
                }
                return s_Instance;
            }
        }

        public static void Register(ITickable t)
        {
            if (t == null || !Application.isPlaying) return;
            var list = Instance._tickables;
            if (!list.Contains(t)) list.Add(t);
        }

        public static void Unregister(ITickable t)
        {
            if (s_Instance == null || t == null) return;
            s_Instance._tickables.Remove(t);
        }

        void Update()
        {
            int ticks = _scheduler.Advance(Time.deltaTime * TimeScaleMultiplier);
            for (int k = 0; k < ticks; k++)
            {
                // Backwards so systems may unregister themselves during Tick.
                for (int i = _tickables.Count - 1; i >= 0; i--)
                {
                    if (i < _tickables.Count) _tickables[i].Tick(_scheduler.Interval);
                }
            }
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }
    }
}
