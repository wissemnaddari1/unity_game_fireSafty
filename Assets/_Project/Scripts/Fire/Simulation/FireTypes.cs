using System;

namespace Project.Fire
{
    /// <summary>
    /// Fire classes used in the training (European letters; electrical is shown as "C/Electrical" as in
    /// the course brief - see Docs/FireSafetySources.md for the EN 2 note).
    /// </summary>
    public enum FireClass { A, B, C_Electrical, F_Kitchen, Gas }

    public enum ExtinguishingAgent { Water, Foam, CO2, DryPowder, WetChemical, FireBlanket }

    public enum AgentOutcome
    {
        Ineffective,
        /// <summary>Works but slowly / with re-ignition risk (e.g. CO2 on paper).</summary>
        Weak,
        Effective,
        /// <summary>Wrong agent made it worse (water on oil or flammable liquid).</summary>
        FlareUp,
        /// <summary>Conductive agent on live equipment: shock risk, no effect.</summary>
        ElectricalHazard,
        /// <summary>Gas flame put out while gas still flows: explosive cloud risk.</summary>
        GasHazard
    }

    public enum NodeState : byte { Unlit, Burning, Extinguished, BurntOut }

    public enum FireEventType : byte
    {
        Ignited, Reignited, FlareUp, ElectricalHazard, GasHazard, Extinguished, BurntOut, Backdraft, Smothered
    }

    public struct FireEvent
    {
        public FireEventType Type;
        public int Node;
        public int Room;
        public float Value;
        public double Time;
    }

    /// <summary>Burn parameters of a fuel (filled from a FuelType asset or directly in tests).</summary>
    [Serializable]
    public struct FuelParams
    {
        public FireClass fireClass;
        /// <summary>Piloted ignition temperature of the surface (deg C).</summary>
        public float ignitionTemp;
        /// <summary>How fast intensity grows toward its cap (1/s).</summary>
        public float growthRate;
        /// <summary>Fuel consumed per second at intensity 1 (kg/s).</summary>
        public float burnRate;
        /// <summary>Relative heat output at intensity 1 (drives spread, room heating, oxygen use).</summary>
        public float heatOutput;
        /// <summary>Smoke produced at intensity 1 (m3/s of hot layer).</summary>
        public float smokeYield;
        /// <summary>Soot / opacity produced at intensity 1 (black smoke from plastics/oil is higher).</summary>
        public float sootYield;
        /// <summary>Distance (m) over which this fire heats neighbours.</summary>
        public float spreadRadius;
        /// <summary>Small enough to smother with a fire blanket (pan, bin, clothes).</summary>
        public bool smotherable;

        public static FuelParams Default(FireClass c) => new FuelParams
        {
            fireClass = c, ignitionTemp = 260f, growthRate = 0.12f, burnRate = 0.02f, heatOutput = 1f,
            smokeYield = 0.6f, sootYield = 0.5f, spreadRadius = 1.6f, smotherable = false
        };
    }

    public struct FireStats
    {
        public int NodesIgnited;
        public int FlareUps;
        public int Hazards;
        public int Reignitions;
        public int Backdrafts;
        public double FirstIgnitionTime;
        public double LastExtinguishTime;
        public float PeakIntensity;
        public float AgentWater, AgentFoam, AgentCO2, AgentPowder, AgentWetChemical, BlanketUses;

        public void AddAgent(ExtinguishingAgent a, float amount)
        {
            switch (a)
            {
                case ExtinguishingAgent.Water: AgentWater += amount; break;
                case ExtinguishingAgent.Foam: AgentFoam += amount; break;
                case ExtinguishingAgent.CO2: AgentCO2 += amount; break;
                case ExtinguishingAgent.DryPowder: AgentPowder += amount; break;
                case ExtinguishingAgent.WetChemical: AgentWetChemical += amount; break;
                case ExtinguishingAgent.FireBlanket: BlanketUses += amount; break;
            }
        }
    }
}
