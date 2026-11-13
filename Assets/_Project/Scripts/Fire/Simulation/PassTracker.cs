using System;

namespace Project.Fire
{
    [Flags]
    public enum PassFlags
    {
        None = 0,
        Pull = 1,      // pin pulled before the first squeeze
        Aim = 2,       // most of the discharge aimed at the base of the flames
        Squeeze = 4,   // steady discharge (not just short bursts)
        Sweep = 8,     // side-to-side sweep across the base
        SafeDistance = 16, // stayed between the minimum safe distance and the effective range
        All = Pull | Aim | Squeeze | Sweep | SafeDistance
    }

    /// <summary>
    /// Pure-C# PASS technique detector (Pull, Aim, Squeeze, Sweep + safe distance), fed by the
    /// extinguisher every frame it is held. Allocation-free, unit tested. Used by FS-T1 (live feedback),
    /// FS-T3 (score) and the report.
    /// </summary>
    public sealed class PassTracker
    {
        public float MinSafeDistance = 1.0f;
        public float MaxEffectiveDistance = 3.5f;
        /// <summary>Aim height (0 = base, 1 = flame tip) at or below which a sample counts as "at the base".</summary>
        public float BaseAimThreshold = 0.35f;
        /// <summary>Lateral swing (deg) a direction change must exceed to count as a sweep.</summary>
        public float SweepAmplitudeDeg = 6f;

        public bool PinPulled { get; private set; }
        public bool SqueezedWithPinIn { get; private set; }
        public bool PinPulledBeforeSqueeze { get; private set; }
        public float DischargeTime { get; private set; }
        public float OnTargetTime { get; private set; }
        public float BaseAimTime { get; private set; }
        public float TooCloseTime { get; private set; }
        public float TooFarTime { get; private set; }
        public int SweepReversals { get; private set; }
        public int Squeezes { get; private set; }

        bool _wasSqueezing;
        float _extreme;
        int _dir;
        bool _haveAngle;

        public void Reset()
        {
            PinPulled = SqueezedWithPinIn = PinPulledBeforeSqueeze = false;
            DischargeTime = OnTargetTime = BaseAimTime = TooCloseTime = TooFarTime = 0f;
            SweepReversals = Squeezes = 0;
            _wasSqueezing = false;
            _extreme = 0f;
            _dir = 0;
            _haveAngle = false;
        }

        public void PullPin()
        {
            if (PinPulled) return;
            PinPulled = true;
            if (Squeezes == 0) PinPulledBeforeSqueeze = true;
        }

        /// <summary>The lever was squeezed while the pin was still in (nothing comes out).</summary>
        public void SqueezeBlocked() => SqueezedWithPinIn = true;

        /// <summary>
        /// One sample. distance = to the nearest burning target (or negative if none in front),
        /// aimHeight01 = where the jet crosses the flames (0 base .. 1 tip), lateralDeg = signed yaw of
        /// the jet relative to the direction of the fire.
        /// </summary>
        public void Sample(float dt, bool discharging, bool onTarget, float distance, float aimHeight01, float lateralDeg)
        {
            if (discharging && !_wasSqueezing) Squeezes++;
            _wasSqueezing = discharging;
            if (!discharging || dt <= 0f) return;

            DischargeTime += dt;
            if (distance >= 0f)
            {
                if (distance < MinSafeDistance) TooCloseTime += dt;
                else if (distance > MaxEffectiveDistance) TooFarTime += dt;
            }
            if (!onTarget) return;
            OnTargetTime += dt;
            if (aimHeight01 <= BaseAimThreshold) BaseAimTime += dt;

            // Sweep: count direction reversals whose swing exceeds the amplitude threshold.
            if (!_haveAngle) { _haveAngle = true; _extreme = lateralDeg; _dir = 0; return; }
            if (_dir >= 0)
            {
                if (lateralDeg > _extreme) { _extreme = lateralDeg; _dir = 1; }
                else if (_extreme - lateralDeg > SweepAmplitudeDeg)
                {
                    if (_dir == 1) SweepReversals++;
                    _dir = -1; _extreme = lateralDeg;
                }
            }
            else
            {
                if (lateralDeg < _extreme) _extreme = lateralDeg;
                else if (lateralDeg - _extreme > SweepAmplitudeDeg)
                {
                    SweepReversals++;
                    _dir = 1; _extreme = lateralDeg;
                }
            }
        }

        public float BaseAimRatio => OnTargetTime > 0f ? BaseAimTime / OnTargetTime : 0f;
        public float SafeDistanceRatio => DischargeTime > 0f ? 1f - (TooCloseTime + TooFarTime) / DischargeTime : 0f;

        public PassFlags Flags
        {
            get
            {
                var f = PassFlags.None;
                if (PinPulledBeforeSqueeze && !SqueezedWithPinIn) f |= PassFlags.Pull;
                if (OnTargetTime >= 1f && BaseAimRatio >= 0.6f) f |= PassFlags.Aim;
                if (DischargeTime >= 2f && Squeezes <= Math.Max(3, (int)(DischargeTime / 3f) + 2)) f |= PassFlags.Squeeze;
                if (SweepReversals >= 2) f |= PassFlags.Sweep;
                if (DischargeTime >= 1f && SafeDistanceRatio >= 0.75f) f |= PassFlags.SafeDistance;
                return f;
            }
        }

        /// <summary>0..100 technique score: 20 points per PASS element.</summary>
        public int Score
        {
            get
            {
                var f = Flags;
                int s = 0;
                if ((f & PassFlags.Pull) != 0) s += 20;
                if ((f & PassFlags.Aim) != 0) s += 20;
                if ((f & PassFlags.Squeeze) != 0) s += 20;
                if ((f & PassFlags.Sweep) != 0) s += 20;
                if ((f & PassFlags.SafeDistance) != 0) s += 20;
                return s;
            }
        }
    }
}
