using NUnit.Framework;
using Project.FirstAid;

namespace Project.Tests
{
    /// <summary>ST2/ST3 vitals model: airway, recovery position, cooling rule, CPR + AED.</summary>
    public class FirstAidTests
    {
        static void Run(VitalSigns v, CareContext c, float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.1f) v.Tick(0.1f, c);
        }

        [Test]
        public void UnconsciousOnBack_ArrestsWithinMinutes_ButNotImmediately()
        {
            var v = VitalSigns.SmokeVictim(0.7f);
            Assert.AreEqual(Avpu.Unresponsive, v.Consciousness);
            Run(v, new CareContext { FreshAir = true }, 30f);
            Assert.IsFalse(v.InArrest, "must leave time to act (> 30 s)");
            Run(v, new CareContext { FreshAir = true }, 270f);
            Assert.IsTrue(v.InArrest, "untreated obstructed airway must deteriorate");
        }

        [Test]
        public void RecoveryPosition_KeepsBreathingVictimAlive()
        {
            var v = VitalSigns.SmokeVictim(0.7f);
            Run(v, new CareContext { FreshAir = true, RecoveryPosition = true }, 300f);
            Assert.IsFalse(v.InArrest);
            Assert.IsTrue(v.Breathing);
            Assert.Greater(v.SpO2, 80f);
        }

        [Test]
        public void Cooling_TwentyMinutesRule_WithCompression()
        {
            var v = VitalSigns.BurnVictim(4.5f, 2);
            Run(v, new CareContext { FreshAir = true, Cooling = true }, 1200f / v.CoolingCompression - 1f);
            Assert.IsFalse(v.CoolingComplete);
            Run(v, new CareContext { FreshAir = true, Cooling = true }, 2f);
            Assert.IsTrue(v.CoolingComplete);
            Assert.Less(v.PainLevel, 8f);
        }

        [Test]
        public void Shock_OnlyForShockableRhythm()
        {
            var v = new VitalSigns { Rhythm = Rhythm.Asystole };
            Assert.IsFalse(v.Shock());
            var vf = new VitalSigns { Rhythm = Rhythm.VentricularFibrillation, ArrestSeconds = 30f };
            bool rosc = false;
            for (int i = 0; i < 5 && !rosc; i++) { vf.ArrestSeconds += 7f; rosc = vf.Shock(); }
            Assert.IsTrue(rosc, "early shocks on VF should restore circulation in this model");
            Assert.AreEqual(Rhythm.Sinus, vf.Rhythm);
        }

        [Test]
        public void RuleOfNines()
        {
            Assert.AreEqual(9f, VitalSigns.RuleOfNines(false, 1, 0, false, false, 0));
            Assert.AreEqual(36f, VitalSigns.RuleOfNines(true, 1, 1, false, false, 0));
        }
    }
}
