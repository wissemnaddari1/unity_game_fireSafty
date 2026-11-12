using NUnit.Framework;
using Project.Fire;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using AllocIs = UnityEngine.TestTools.Constraints.Is;

namespace Project.Tests
{
    static class FireFixtures
    {
        public static FuelParams ClassA(float heat = 1f) => new FuelParams
        {
            fireClass = FireClass.A, ignitionTemp = 260f, growthRate = 0.12f, burnRate = 0.02f, heatOutput = heat,
            smokeYield = 0.6f, sootYield = 0.4f, spreadRadius = 1.6f, smotherable = false
        };

        public static FuelParams Oil() => new FuelParams
        {
            fireClass = FireClass.F_Kitchen, ignitionTemp = 330f, growthRate = 0.2f, burnRate = 0.005f, heatOutput = 1.2f,
            smokeYield = 0.5f, sootYield = 0.6f, spreadRadius = 1.2f, smotherable = true
        };

        public static FuelParams Electrical() => new FuelParams
        {
            fireClass = FireClass.C_Electrical, ignitionTemp = 300f, growthRate = 0.1f, burnRate = 0.01f, heatOutput = 0.8f,
            smokeYield = 0.6f, sootYield = 0.7f, spreadRadius = 1.2f, smotherable = false
        };

        public static FuelParams Gas() => new FuelParams
        {
            fireClass = FireClass.Gas, ignitionTemp = 450f, growthRate = 0.5f, burnRate = 0.01f, heatOutput = 1f,
            smokeYield = 0.1f, sootYield = 0.05f, spreadRadius = 1.5f, smotherable = false
        };

        public static void Run(FireSimulation sim, float seconds)
        {
            int ticks = Mathf.RoundToInt(seconds / 0.1f);
            for (int i = 0; i < ticks; i++) sim.Tick(0.1f);
        }

        /// <summary>Grows a single fire to a steady state.</summary>
        public static FireSimulation SingleFire(FuelParams fuel, float fuelMass, out int node, int circuit = -1, int gasLine = -1)
        {
            var sim = new FireSimulation();
            int room = sim.AddRoom(60f, 3f);
            sim.AddDoor(room, -1, 0.9f, 2.05f, 1f);
            node = sim.AddNode(Vector3.zero, fuel, fuelMass, room, circuit, gasLine);
            sim.Build();
            sim.Ignite(node);
            Run(sim, 20f);
            return sim;
        }
    }

    public class FireSpreadTests
    {
        [Test]
        public void Spread_ReachesNeighbourInRange_NotDistantFuel()
        {
            var sim = new FireSimulation();
            int room = sim.AddRoom(80f, 3f);
            sim.AddDoor(room, -1, 0.9f, 2.05f, 1f);
            int a = sim.AddNode(new Vector3(0, 0.5f, 0), FireFixtures.ClassA(), 20f, room);
            int b = sim.AddNode(new Vector3(1f, 0.5f, 0), FireFixtures.ClassA(), 20f, room);
            int far = sim.AddNode(new Vector3(10f, 0.5f, 0), FireFixtures.ClassA(), 20f, room);
            sim.Build();
            sim.Ignite(a);
            FireFixtures.Run(sim, 60f);
            Assert.AreEqual(NodeState.Burning, sim.State(b), "neighbour 1 m away should ignite within 60 s");
            Assert.AreEqual(NodeState.Unlit, sim.State(far), "fuel 10 m away must not ignite");
            Assert.Greater(sim.Stats.NodesIgnited, 1);
        }

        [Test]
        public void ClosedDoor_SlowsSpreadBetweenRooms()
        {
            NodeState Spread(float doorOpen)
            {
                var sim = new FireSimulation();
                int r1 = sim.AddRoom(20f, 3f);
                int r2 = sim.AddRoom(20f, 3f);
                sim.AddDoor(r1, r2, 0.9f, 2.05f, doorOpen);
                sim.AddDoor(r1, -1, 0.9f, 2.05f, 1f);
                int a = sim.AddNode(new Vector3(0, 1f, 0), FireFixtures.ClassA(1.5f), 20f, r1);
                int b = sim.AddNode(new Vector3(1f, 1f, 0), FireFixtures.ClassA(), 20f, r2);
                sim.Build();
                sim.Ignite(a);
                FireFixtures.Run(sim, 60f);
                return sim.State(b);
            }
            Assert.AreEqual(NodeState.Burning, Spread(1f), "open door: fire spreads to the next room");
            Assert.AreEqual(NodeState.Unlit, Spread(0f), "closed door: spread contained for at least 60 s");
        }

        [Test]
        public void SmallFuel_BurnsOut()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.ClassA(), 0.6f, out int n);
            FireFixtures.Run(sim, 120f);
            Assert.AreEqual(NodeState.BurntOut, sim.State(n));
            Assert.AreEqual(0, sim.BurningCount);
        }

        [Test]
        public void Tick_DoesNotAllocate()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.ClassA(), 20f, out _);
            sim.Event += _ => { };
            Assert.That(() => { for (int i = 0; i < 50; i++) sim.Tick(0.1f); }, AllocIs.Not.AllocatingGCMemory());
        }
    }

    public class ExtinguishTests
    {
        static void Spray(FireSimulation sim, int node, ExtinguishingAgent agent, float kgPerSecond, float seconds, float aim = 1f)
        {
            int ticks = Mathf.RoundToInt(seconds / 0.1f);
            for (int i = 0; i < ticks; i++)
            {
                sim.ApplyAgent(node, agent, kgPerSecond * 0.1f, aim);
                sim.Tick(0.1f);
            }
        }

        [Test]
        public void Water_OnClassA_PutsItOut_AndCoolingPreventsReignition()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.ClassA(), 20f, out int n);
            Assert.AreEqual(NodeState.Burning, sim.State(n));
            Spray(sim, n, ExtinguishingAgent.Water, 0.5f, 8f);
            Assert.AreEqual(NodeState.Extinguished, sim.State(n));
            FireFixtures.Run(sim, 30f);
            Assert.AreEqual(NodeState.Extinguished, sim.State(n), "water cools the fuel bed: no re-ignition");
        }

        [Test]
        public void PoorAim_IsMuchSlowerThanAimingAtTheBase()
        {
            var good = FireFixtures.SingleFire(FireFixtures.ClassA(), 20f, out int n1);
            var bad = FireFixtures.SingleFire(FireFixtures.ClassA(), 20f, out int n2);
            Spray(good, n1, ExtinguishingAgent.Water, 0.5f, 3f, 1f);
            Spray(bad, n2, ExtinguishingAgent.Water, 0.5f, 3f, 0.15f);
            Assert.Less(good.Intensity(n1), bad.Intensity(n2));
            Assert.AreEqual(NodeState.Burning, bad.State(n2));
        }

        [Test]
        public void CO2_OnClassA_KnocksDownButReignites()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.ClassA(), 20f, out int n);
            for (int i = 0; i < 150 && sim.State(n) == NodeState.Burning; i++)
            {
                sim.ApplyAgent(n, ExtinguishingAgent.CO2, 0.1f, 1f);
                sim.Tick(0.1f);
            }
            Assert.AreNotEqual(NodeState.Burning, sim.State(n), "CO2 knocks the flames down");
            FireFixtures.Run(sim, 15f);
            Assert.GreaterOrEqual(sim.Stats.Reignitions, 1, "no cooling: paper/wood re-ignites");
        }

        [Test]
        public void Water_OnCookingOil_FlaresUp()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.Oil(), 2f, out int n);
            float before = sim.Intensity(n);
            var outcome = sim.ApplyAgent(n, ExtinguishingAgent.Water, 0.05f, 1f);
            Assert.AreEqual(AgentOutcome.FlareUp, outcome);
            Assert.AreEqual(1, sim.Stats.FlareUps);
            Assert.Greater(sim.Intensity(n), before);
        }

        [Test]
        public void FireBlanket_OnPan_Smothers_AndStaysOut()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.Oil(), 2f, out int n);
            Assert.AreEqual(AgentOutcome.Effective, sim.SetSmothered(n, true));
            FireFixtures.Run(sim, 30f);
            Assert.AreEqual(NodeState.Extinguished, sim.State(n));
            sim.SetSmothered(n, false);
            FireFixtures.Run(sim, 20f);
            Assert.AreEqual(NodeState.Extinguished, sim.State(n), "oil cooled under the blanket");
        }

        [Test]
        public void FireBlanket_RemovedTooEarly_FireComesBack()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.Oil(), 2f, out int n);
            sim.SetSmothered(n, true);
            FireFixtures.Run(sim, 2f);
            sim.SetSmothered(n, false);
            FireFixtures.Run(sim, 15f);
            Assert.AreEqual(NodeState.Burning, sim.State(n));
        }

        [Test]
        public void FireBlanket_OnLargeFire_IsIneffective()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.ClassA(), 20f, out int n);
            Assert.AreEqual(AgentOutcome.Ineffective, sim.SetSmothered(n, true));
            Assert.IsFalse(sim.IsSmothered(n));
        }

        [Test]
        public void Water_OnLiveElectrical_IsShockHazard_UntilPowerIsCut()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.Electrical(), 10f, out int n, circuit: 0);
            float before = sim.Intensity(n);
            Assert.AreEqual(AgentOutcome.ElectricalHazard, sim.ApplyAgent(n, ExtinguishingAgent.Water, 0.05f, 1f));
            Assert.AreEqual(before, sim.Intensity(n), 1e-5f, "no effect on the fire");
            Assert.AreEqual(1, sim.Stats.Hazards);
            sim.SetCircuitLive(0, false);
            Assert.AreEqual(AgentOutcome.Effective, sim.ApplyAgent(n, ExtinguishingAgent.Water, 0.05f, 1f));
        }

        [Test]
        public void CO2_OnLiveElectrical_Works_ButArcingReignitesWhilePowered()
        {
            var live = FireFixtures.SingleFire(FireFixtures.Electrical(), 10f, out int n1, circuit: 0);
            Spray(live, n1, ExtinguishingAgent.CO2, 1f, 6f);
            Assert.AreNotEqual(NodeState.Burning, live.State(n1));
            FireFixtures.Run(live, 30f);
            Assert.AreEqual(NodeState.Burning, live.State(n1), "power still on: arcing re-ignites");

            var cut = FireFixtures.SingleFire(FireFixtures.Electrical(), 10f, out int n2, circuit: 0);
            cut.SetCircuitLive(0, false);
            Spray(cut, n2, ExtinguishingAgent.CO2, 1f, 6f);
            Spray(cut, n2, ExtinguishingAgent.Water, 0.5f, 4f); // cool down once dead
            FireFixtures.Run(cut, 30f);
            Assert.AreEqual(NodeState.Extinguished, cut.State(n2));
        }

        [Test]
        public void Gas_PowderWhileFlowing_IsHazard_IsolatingGasEndsFire()
        {
            var sim = FireFixtures.SingleFire(FireFixtures.Gas(), 5f, out int n, gasLine: 0);
            int hazards = 0, flares = 0;
            sim.Event += e =>
            {
                if (e.Type == FireEventType.GasHazard) hazards++;
                if (e.Type == FireEventType.FlareUp) flares++;
            };
            Spray(sim, n, ExtinguishingAgent.DryPowder, 1f, 4f);
            Assert.GreaterOrEqual(hazards, 1);
            FireFixtures.Run(sim, 8f);
            Assert.GreaterOrEqual(flares, 1, "gas cloud re-ignites violently");

            var ok = FireFixtures.SingleFire(FireFixtures.Gas(), 5f, out int m, gasLine: 0);
            ok.SetGasFlowing(0, false);
            FireFixtures.Run(ok, 60f);
            Assert.AreNotEqual(NodeState.Burning, ok.State(m), "gas isolated: flame dies on its own");
        }
    }

    public class SmokeTests
    {
        [Test]
        public void SmokeLayer_DescendsFromCeiling_CrawlingStaysBelowIt()
        {
            var sim = new FireSimulation();
            int room = sim.AddRoom(20f, 3f);
            int n = sim.AddNode(new Vector3(0, 0.5f, 0), FireFixtures.ClassA(), 30f, room);
            sim.AddDoor(room, -1, 0.9f, 2.05f, 0.05f);
            sim.Build();
            sim.Ignite(n);
            float start = sim.RoomLayerBottom(room);
            FireFixtures.Run(sim, 90f);
            float bottom = sim.RoomLayerBottom(room);
            Assert.Less(bottom, start, "layer moves down");
            Assert.Less(bottom, 1.65f, "standing head is in smoke after 90 s");
            Assert.Greater(bottom, 0.45f, "crawling head is still below the layer");

            float density = sim.RoomDensity(room);
            float temp = sim.RoomUpperTemp(room);
            float standing = SmokeModel.ExposureRate(1.65f, bottom, density, temp);
            float crawling = SmokeModel.ExposureRate(0.45f, bottom, density, temp);
            Assert.Greater(standing, 0f);
            Assert.Less(crawling, standing * 0.25f);
        }

        [Test]
        public void ExposureDose_ReducesHealth_AndRecoversSlowly()
        {
            var e = new SmokeExposure();
            for (int i = 0; i < 100; i++) e.Step(0.1f, 0.05f);
            Assert.AreEqual(0.5f, e.Dose, 1e-3f);
            Assert.AreEqual(0.5f, e.Health01, 1e-3f);
            for (int i = 0; i < 100; i++) e.Step(0.1f, 0f);
            Assert.Less(e.Dose, 0.5f);
            Assert.IsFalse(e.Incapacitated);
        }

        [Test]
        public void ClosedRoom_StarvesFire_AndOpeningCausesBackdraft()
        {
            var sim = new FireSimulation();
            int room = sim.AddRoom(12f, 2.6f);
            int door = sim.AddDoor(room, -1, 0.9f, 2.05f, 0f);
            int a = sim.AddNode(new Vector3(0, 0.5f, 0), FireFixtures.ClassA(1.5f), 30f, room);
            sim.AddNode(new Vector3(0.8f, 0.5f, 0), FireFixtures.ClassA(1.5f), 30f, room);
            sim.Build();
            sim.Ignite(a);
            bool risk = false;
            for (int t = 0; t < 3000 && !risk; t++)
            {
                sim.Tick(0.1f);
                risk = sim.BackdraftRisk(door);
            }
            Assert.IsTrue(risk, "closed room: oxygen drops while hot smoke builds up");
            Assert.Less(sim.RoomOxygen(room), 0.5f);
            int backdrafts = 0;
            sim.Event += e => { if (e.Type == FireEventType.Backdraft) backdrafts++; };
            sim.SetDoorOpen(door, 1f);
            Assert.AreEqual(1, backdrafts);
            Assert.AreEqual(1, sim.Stats.Backdrafts);
        }

        [Test]
        public void HotDoor_IsDetectable()
        {
            var sim = new FireSimulation();
            int r1 = sim.AddRoom(15f, 3f);
            int r2 = sim.AddRoom(15f, 3f);
            int door = sim.AddDoor(r1, r2, 0.9f, 2.05f, 0f);
            sim.AddDoor(r1, -1, 0.9f, 2.05f, 1f);
            int a = sim.AddNode(Vector3.zero, FireFixtures.ClassA(1.5f), 30f, r1);
            sim.Build();
            float cold = sim.DoorHotSideTemp(door);
            sim.Ignite(a);
            FireFixtures.Run(sim, 30f);
            Assert.Greater(sim.DoorHotSideTemp(door), cold + 40f);
        }
    }

    public class ExtinguishRulesTests
    {
        [TestCase(ExtinguishingAgent.Water, FireClass.A, AgentOutcome.Effective)]
        [TestCase(ExtinguishingAgent.Foam, FireClass.A, AgentOutcome.Effective)]
        [TestCase(ExtinguishingAgent.CO2, FireClass.A, AgentOutcome.Weak)]
        [TestCase(ExtinguishingAgent.Water, FireClass.B, AgentOutcome.FlareUp)]
        [TestCase(ExtinguishingAgent.Foam, FireClass.B, AgentOutcome.Effective)]
        [TestCase(ExtinguishingAgent.DryPowder, FireClass.B, AgentOutcome.Effective)]
        [TestCase(ExtinguishingAgent.Water, FireClass.C_Electrical, AgentOutcome.ElectricalHazard)]
        [TestCase(ExtinguishingAgent.Foam, FireClass.C_Electrical, AgentOutcome.ElectricalHazard)]
        [TestCase(ExtinguishingAgent.CO2, FireClass.C_Electrical, AgentOutcome.Effective)]
        [TestCase(ExtinguishingAgent.DryPowder, FireClass.C_Electrical, AgentOutcome.Effective)]
        [TestCase(ExtinguishingAgent.Water, FireClass.F_Kitchen, AgentOutcome.FlareUp)]
        [TestCase(ExtinguishingAgent.WetChemical, FireClass.F_Kitchen, AgentOutcome.Effective)]
        [TestCase(ExtinguishingAgent.DryPowder, FireClass.Gas, AgentOutcome.GasHazard)]
        public void LivePowerAndGas_Matrix(ExtinguishingAgent agent, FireClass cls, AgentOutcome expected)
        {
            Assert.AreEqual(expected, ExtinguishRules.Evaluate(agent, cls, true, true, false).Outcome);
        }

        [Test]
        public void PowerCut_ElectricalBehavesLikeClassA()
        {
            Assert.AreEqual(AgentOutcome.Effective, ExtinguishRules.Evaluate(ExtinguishingAgent.Water, FireClass.C_Electrical, false, true, false).Outcome);
        }

        [Test]
        public void Blanket_OnlyOnSmallFires()
        {
            Assert.AreEqual(AgentOutcome.Effective, ExtinguishRules.Evaluate(ExtinguishingAgent.FireBlanket, FireClass.F_Kitchen, true, true, true).Outcome);
            Assert.AreEqual(AgentOutcome.Ineffective, ExtinguishRules.Evaluate(ExtinguishingAgent.FireBlanket, FireClass.A, true, true, false).Outcome);
        }

        [Test]
        public void RecommendedAgents()
        {
            Assert.AreEqual(ExtinguishingAgent.Water, ExtinguishRules.Recommended(FireClass.A));
            Assert.AreEqual(ExtinguishingAgent.CO2, ExtinguishRules.Recommended(FireClass.C_Electrical));
            Assert.AreEqual(ExtinguishingAgent.FireBlanket, ExtinguishRules.Recommended(FireClass.F_Kitchen));
        }
    }
}
