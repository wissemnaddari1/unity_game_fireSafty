namespace Project.Fire
{
    public readonly struct AgentEffect
    {
        public readonly AgentOutcome Outcome;
        /// <summary>Knock-down strength for Effective/Weak, flare strength for FlareUp.</summary>
        public readonly float Strength;

        public AgentEffect(AgentOutcome outcome, float strength)
        {
            Outcome = outcome;
            Strength = strength;
        }

        public bool Reduces => Outcome == AgentOutcome.Effective || Outcome == AgentOutcome.Weak || Outcome == AgentOutcome.GasHazard;
    }

    /// <summary>
    /// Which agent works on which fire (training rules, see Docs/FireSafetySources.md):
    /// A: water/foam best, powder OK, CO2 weak (no cooling -> re-ignition).
    /// B: foam/powder/CO2; water spreads burning liquid (flare-up).
    /// C/Electrical (live): CO2 or powder only; water/foam/wet chemical = shock hazard. Power cut -> treated as A.
    /// F (cooking oil): wet chemical or fire blanket; water = violent flare-up.
    /// Gas: isolate the gas first; putting the flame out while gas flows = explosion hazard.
    /// Fire blanket: only on small (smotherable) fires.
    /// </summary>
    public static class ExtinguishRules
    {
        public static AgentEffect Evaluate(ExtinguishingAgent agent, FireClass fireClass, bool powerLive, bool gasFlowing, bool smotherable)
        {
            if (fireClass == FireClass.C_Electrical && !powerLive) fireClass = FireClass.A;

            if (agent == ExtinguishingAgent.FireBlanket)
            {
                if (!smotherable) return new AgentEffect(AgentOutcome.Ineffective, 0f);
                if (fireClass == FireClass.Gas && gasFlowing) return new AgentEffect(AgentOutcome.Ineffective, 0f);
                if (fireClass == FireClass.C_Electrical) return new AgentEffect(AgentOutcome.Weak, 0.5f);
                return new AgentEffect(AgentOutcome.Effective, fireClass == FireClass.B ? 0.8f : 1f);
            }

            switch (fireClass)
            {
                case FireClass.A:
                    switch (agent)
                    {
                        case ExtinguishingAgent.Water: return new AgentEffect(AgentOutcome.Effective, 1f);
                        case ExtinguishingAgent.Foam: return new AgentEffect(AgentOutcome.Effective, 0.9f);
                        case ExtinguishingAgent.WetChemical: return new AgentEffect(AgentOutcome.Effective, 0.8f);
                        case ExtinguishingAgent.DryPowder: return new AgentEffect(AgentOutcome.Effective, 0.7f);
                        case ExtinguishingAgent.CO2: return new AgentEffect(AgentOutcome.Weak, 0.3f);
                    }
                    break;

                case FireClass.B:
                    switch (agent)
                    {
                        case ExtinguishingAgent.Foam: return new AgentEffect(AgentOutcome.Effective, 1f);
                        case ExtinguishingAgent.DryPowder: return new AgentEffect(AgentOutcome.Effective, 0.9f);
                        case ExtinguishingAgent.CO2: return new AgentEffect(AgentOutcome.Effective, 0.7f);
                        case ExtinguishingAgent.WetChemical: return new AgentEffect(AgentOutcome.Weak, 0.3f);
                        case ExtinguishingAgent.Water: return new AgentEffect(AgentOutcome.FlareUp, 0.6f);
                    }
                    break;

                case FireClass.C_Electrical:
                    switch (agent)
                    {
                        case ExtinguishingAgent.CO2: return new AgentEffect(AgentOutcome.Effective, 1f);
                        case ExtinguishingAgent.DryPowder: return new AgentEffect(AgentOutcome.Effective, 0.8f);
                        default: return new AgentEffect(AgentOutcome.ElectricalHazard, 0f);
                    }

                case FireClass.F_Kitchen:
                    switch (agent)
                    {
                        case ExtinguishingAgent.WetChemical: return new AgentEffect(AgentOutcome.Effective, 1f);
                        case ExtinguishingAgent.Water: return new AgentEffect(AgentOutcome.FlareUp, 1f);
                        case ExtinguishingAgent.Foam: return new AgentEffect(AgentOutcome.FlareUp, 0.4f);
                        case ExtinguishingAgent.DryPowder: return new AgentEffect(AgentOutcome.Weak, 0.4f);
                        case ExtinguishingAgent.CO2: return new AgentEffect(AgentOutcome.Weak, 0.3f);
                    }
                    break;

                case FireClass.Gas:
                    if (gasFlowing)
                        return agent == ExtinguishingAgent.DryPowder
                            ? new AgentEffect(AgentOutcome.GasHazard, 1f)
                            : new AgentEffect(AgentOutcome.Ineffective, 0f);
                    // gas isolated: residual flame, any dry agent finishes it
                    return agent == ExtinguishingAgent.Water
                        ? new AgentEffect(AgentOutcome.Weak, 0.5f)
                        : new AgentEffect(AgentOutcome.Effective, 0.9f);
            }
            return new AgentEffect(AgentOutcome.Ineffective, 0f);
        }

        /// <summary>How much the agent cools the fuel (prevents re-ignition). CO2 barely cools.</summary>
        public static float Cooling(ExtinguishingAgent agent)
        {
            switch (agent)
            {
                case ExtinguishingAgent.Water: return 1f;
                case ExtinguishingAgent.Foam: return 0.8f;
                case ExtinguishingAgent.WetChemical: return 0.7f;
                case ExtinguishingAgent.DryPowder: return 0.1f;
                case ExtinguishingAgent.CO2: return 0.02f;
                case ExtinguishingAgent.FireBlanket: return 0.3f;
            }
            return 0f;
        }

        /// <summary>Recommended agent per class (used by Guided hints and the report).</summary>
        public static ExtinguishingAgent Recommended(FireClass c)
        {
            switch (c)
            {
                case FireClass.B: return ExtinguishingAgent.Foam;
                case FireClass.C_Electrical: return ExtinguishingAgent.CO2;
                case FireClass.F_Kitchen: return ExtinguishingAgent.FireBlanket;
                case FireClass.Gas: return ExtinguishingAgent.DryPowder;
                default: return ExtinguishingAgent.Water;
            }
        }
    }
}
