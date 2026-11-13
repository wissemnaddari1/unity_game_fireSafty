using System;

namespace Project.FirstAid
{
    public enum Avpu { Alert, Voice, Pain, Unresponsive }
    public enum Rhythm { Sinus, VentricularFibrillation, Asystole }

    /// <summary>Inputs from the scene/actions for one vitals update.</summary>
    public struct CareContext
    {
        public bool FreshAir;           // outside / away from smoke
        public bool RecoveryPosition;   // lateral safe position (airway open)
        public bool AirwayOpened;       // head tilt / chin lift done
        public bool Cooling;            // burn under cool running water
        public bool Covered;            // burn covered with clean dressing / cling film
        public float CompressionRate;   // CPR compressions per minute (0 = none)
        public bool KeptWarm;           // foil blanket
    }

    /// <summary>
    /// Victim physiology for the fire → first-aid link (ST2 vitals): consciousness (AVPU), breathing rate,
    /// pulse, SpO2, smoke inhalation, burn (% body surface, depth) with the 20-minute cooling rule, airway
    /// obstruction when unconscious on the back, cardiac arrest and recovery with CPR + AED.
    /// Simplified training model (see Docs/FireSafetySources.md: instructor to validate). Pure C#, tested.
    /// </summary>
    public sealed class VitalSigns
    {
        /// <summary>Cooling target: 20 minutes of cool running water (real time). Training plays it compressed.</summary>
        public const float CoolingTargetSeconds = 20f * 60f;

        public Avpu Consciousness = Avpu.Alert;
        public Rhythm Rhythm = Rhythm.Sinus;
        public float RespRate = 16f;      // /min
        public float HeartRate = 80f;     // /min
        public float SpO2 = 98f;          // %
        public float SmokeDose;           // 0..1 (carbon monoxide / irritants)
        public float BurnPercent;         // % TBSA (rule of nines / palm = 1 %)
        public int BurnDegree;            // 1 superficial, 2 partial thickness (blisters), 3 full thickness
        public float CooledSeconds;       // effective cooling time (real-time equivalent)
        public float PainLevel;           // 0..10
        public bool ClothesOnFire;
        public float ArrestSeconds;       // time in cardiac arrest
        public bool Rosc;                 // return of spontaneous circulation after resuscitation
        public float Hypothermia;         // 0..1 (over-cooling large burns)

        /// <summary>Training time compression applied to the cooling clock (1 real second = n simulated seconds).</summary>
        public float CoolingCompression = 15f;

        public bool InArrest => Rhythm != Rhythm.Sinus;
        public bool Breathing => !InArrest && RespRate > 4f;
        public bool CoolingComplete => CooledSeconds >= CoolingTargetSeconds;
        public bool Shockable => Rhythm == Rhythm.VentricularFibrillation;

        public static VitalSigns BurnVictim(float percent, int degree) => new VitalSigns
        {
            BurnPercent = percent, BurnDegree = degree, PainLevel = degree >= 3 ? 4f : 8f, HeartRate = 105f, RespRate = 22f, SpO2 = 95f, SmokeDose = 0.15f
        };

        public static VitalSigns SmokeVictim(float dose) => new VitalSigns
        {
            SmokeDose = dose, Consciousness = dose > 0.6f ? Avpu.Unresponsive : dose > 0.4f ? Avpu.Pain : Avpu.Voice,
            SpO2 = 98f - dose * 25f, RespRate = 10f + dose * 18f, HeartRate = 95f + dose * 30f
        };

        public void Tick(float dt, in CareContext c)
        {
            if (dt <= 0f) return;
            // Smoke: fresh air washes it out slowly; staying in smoke makes it worse.
            SmokeDose = Clamp01(SmokeDose + (c.FreshAir ? -0.004f : 0.01f) * dt);

            if (InArrest)
            {
                ArrestSeconds += dt;
                // Good CPR (100-120/min) keeps the heart in VF (shockable) longer; without CPR it decays to asystole.
                bool goodCpr = c.CompressionRate >= 100f && c.CompressionRate <= 120f;
                bool someCpr = c.CompressionRate >= 60f;
                float decay = goodCpr ? 0f : someCpr ? 0.004f : 0.012f;
                if (Rhythm == Rhythm.VentricularFibrillation && Rand01(ArrestSeconds) < decay * dt * 10f) Rhythm = Rhythm.Asystole;
                RespRate = 0f; HeartRate = 0f;
                SpO2 = Math.Max(goodCpr ? 70f : 40f, SpO2 - (goodCpr ? 0.2f : 1.2f) * dt);
                Consciousness = Avpu.Unresponsive;
                return;
            }

            // Airway: an unresponsive person on their back can obstruct the airway (tongue / vomit).
            bool unconscious = Consciousness == Avpu.Unresponsive || Consciousness == Avpu.Pain;
            bool airwayAtRisk = unconscious && !c.RecoveryPosition && !c.AirwayOpened;
            float targetSpO2 = 98f - SmokeDose * 30f - (airwayAtRisk ? 35f : 0f);
            // Slow drift (time constant ~100 s): an untreated obstructed airway leads to arrest in ~2 minutes.
            SpO2 += (targetSpO2 - SpO2) * Math.Min(1f, dt * (targetSpO2 > SpO2 ? 0.05f : 0.006f));
            RespRate += ((airwayAtRisk ? 6f : 14f + SmokeDose * 14f) - RespRate) * Math.Min(1f, dt * 0.1f);
            HeartRate += ((80f + SmokeDose * 40f + PainLevel * 2f + (SpO2 < 88f ? 25f : 0f)) - HeartRate) * Math.Min(1f, dt * 0.1f);
            if (SpO2 < 65f) { Rhythm = Rhythm.VentricularFibrillation; ArrestSeconds = 0f; return; }

            // Consciousness improves with oxygen, worsens with hypoxia.
            if (SpO2 > 93f && SmokeDose < 0.35f && Consciousness != Avpu.Alert && Rand01(SpO2 + SmokeDose) < 0.02f * dt * 10f)
                Consciousness = (Avpu)Math.Max(0, (int)Consciousness - 1);
            if (SpO2 < 85f && Consciousness != Avpu.Unresponsive && Rand01(SpO2) < 0.03f * dt * 10f)
                Consciousness = (Avpu)Math.Min(3, (int)Consciousness + 1);

            // Burns: cooling (compressed training clock), pain relief, over-cooling risk on large burns.
            if (BurnPercent > 0f)
            {
                if (c.Cooling)
                {
                    CooledSeconds += dt * CoolingCompression;
                    PainLevel = Math.Max(2f, PainLevel - 0.08f * dt);
                    if (BurnPercent > 20f && !c.KeptWarm) Hypothermia = Clamp01(Hypothermia + 0.004f * dt);
                }
                if (c.Covered) PainLevel = Math.Max(1f, PainLevel - 0.03f * dt);
            }
            if (c.KeptWarm) Hypothermia = Clamp01(Hypothermia - 0.01f * dt);
        }

        /// <summary>CPR without a shock cannot restart a VF heart in this model; it buys time.</summary>
        public bool Shock()
        {
            if (Rhythm != Rhythm.VentricularFibrillation) return false;
            // Early shock (< 4 min) with CPR before it: high chance of ROSC; later: lower.
            float p = ArrestSeconds < 240f ? 0.75f : ArrestSeconds < 480f ? 0.45f : 0.2f;
            if (Rand01(ArrestSeconds * 3.1f) < p)
            {
                Rhythm = Rhythm.Sinus;
                Rosc = true;
                HeartRate = 110f; RespRate = 8f; SpO2 = 85f;
                Consciousness = Avpu.Unresponsive;
                return true;
            }
            return false;
        }

        /// <summary>Burn area estimate from the rule of nines (adult): arm 9 %, palm 1 %...</summary>
        public static float RuleOfNines(bool head, int arms, int legs, bool frontTrunk, bool backTrunk, int palms) =>
            (head ? 9f : 0f) + arms * 9f + legs * 18f + (frontTrunk ? 18f : 0f) + (backTrunk ? 18f : 0f) + palms;

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        /// <summary>Deterministic pseudo-random in [0,1) from a seed (tests reproducible, no allocation).</summary>
        static float Rand01(float seed)
        {
            double x = Math.Sin(seed * 12.9898 + 78.233) * 43758.5453;
            return (float)(x - Math.Floor(x));
        }
    }
}
