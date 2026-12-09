using NUnit.Framework;
using Project.Fire;

namespace Project.Tests
{
    /// <summary>Heat damage model: contact burns, radiant zone falling off with distance, nothing beyond it.</summary>
    public class HeatModelTests
    {
        [Test]
        public void Contact_Radiant_None()
        {
            float r = HeatModel.FlameRadius(0.3f, 0.6f);
            Assert.Greater(HeatModel.DamageRate(0.1f, r, 0.6f), 25f, "inside the flames");
            float near = HeatModel.DamageRate(r + 0.3f, r, 0.6f), far = HeatModel.DamageRate(r + 1.2f, r, 0.6f);
            Assert.Greater(near, far);
            Assert.Greater(far, 0f);
            Assert.AreEqual(0f, HeatModel.DamageRate(5f, r, 1f), "5 m away");
            Assert.AreEqual(0f, HeatModel.DamageRate(0.1f, r, 0f), "an extinguished source");
            Assert.Greater(HeatModel.DamageRate(r + 0.5f, r, 1f), HeatModel.DamageRate(r + 0.5f, r, 0.3f), "scales with intensity");
        }
    }
}
