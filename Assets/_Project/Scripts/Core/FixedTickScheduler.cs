namespace Project.Core
{
    /// <summary>
    /// Pure accumulator that converts variable frame time into fixed simulation ticks
    /// (fire spread / smoke run at 10 Hz). Caps catch-up ticks so a hitch never spirals.
    /// </summary>
    public sealed class FixedTickScheduler
    {
        float _accumulator;

        public float Interval { get; }
        public int MaxTicksPerAdvance { get; }

        /// <summary>0..1 progress toward the next tick, for visual interpolation.</summary>
        public float Alpha => _accumulator / Interval;

        public FixedTickScheduler(float interval = 0.1f, int maxTicksPerAdvance = 3)
        {
            Interval = interval > 0f ? interval : 0.1f;
            MaxTicksPerAdvance = maxTicksPerAdvance > 0 ? maxTicksPerAdvance : 1;
        }

        /// <summary>Adds frame time and returns how many fixed ticks must run now.</summary>
        public int Advance(float deltaTime)
        {
            if (deltaTime <= 0f) return 0;
            _accumulator += deltaTime;
            int ticks = 0;
            while (_accumulator >= Interval && ticks < MaxTicksPerAdvance)
            {
                _accumulator -= Interval;
                ticks++;
            }
            // Drop the backlog beyond the cap (keeps only the fractional remainder).
            if (_accumulator >= Interval)
                _accumulator %= Interval;
            return ticks;
        }

        public void Reset() => _accumulator = 0f;
    }
}
