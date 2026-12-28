using System;
using Project.Fire;
using UnityEngine;

namespace Project.FS.Scenario
{
    /// <summary>What completes a step (evaluated by the ScenarioRunner, event-driven + 10 Hz polling).</summary>
    public enum StepCondition
    {
        None,
        AlarmRaised,          // any source
        CallPointUsed,        // manual call point
        PowerCut,             // intParam = circuit (-1 any)
        GasIsolated,
        FuelOut,              // target = fuel object name: not burning (and not re-igniting for 5 s)
        AllFiresOut,
        DoorChecked,          // target = door name or "" (any)
        DoorKeptClosed,       // target = door: still closed when the step is evaluated
        ColleaguesInstructed, // at least intParam instructed, and nobody left waiting for a word
        PlayerOutside,
        PlayerAtAssembly,
        HeadcountComplete,    // every NPC (not victims) at the assembly point
        ExtinguisherTaken,    // target = agent name ("CO2", "Water"...) or "" any
        BlanketApplied,
        EventCode,            // target = decision log code (e.g. "FIRSTAID_COOLING_DONE")
        TimeElapsed           // floatParam seconds
    }

    [Serializable]
    public sealed class StepDefinition
    {
        public string id = "S1";
        public string titleFR, titleEN, titleAR;
        [TextArea(2, 4)] public string instructionFR, instructionEN, instructionAR;
        public StepCondition condition;
        public string target;
        public int intParam = -1;
        public float floatParam;
        [Tooltip("Steps with a lower order should be done first; doing this one earlier is an order error.")]
        public int order;
        [Tooltip("Step may be skipped without failing (scored if done).")]
        public bool optional;
        [Tooltip("Guided mode highlights this object (anchor / door / equipment name).")]
        public string highlight;
        public float expectedSeconds = 60f;
        public int points = 10;
    }

    [Serializable]
    public sealed class FireSetup
    {
        [Tooltip("FuelObject name in the building (e.g. Fire_F1_WasteBin).")]
        public string fuel;
        public float delay;
        [Range(0.05f, 1f)] public float intensity = 0.3f;
    }

    /// <summary>
    /// Data-driven fire scenario (FS-T2): briefing, spawn, fires to light, building state (blocked exits,
    /// sprinklers, gas/power) and the ordered steps the trainee must complete, with action-order rules and
    /// evacuation validation flags. F1 office fire, F2 kitchen oil + electrical, F3 smoke evacuation.
    /// </summary>
    [CreateAssetMenu(menuName = "Project/Fire Scenario", fileName = "Scenario_")]
    public sealed class ScenarioDefinition : ScriptableObject
    {
        public string id = "F1";
        public string titleFR, titleEN, titleAR;
        [TextArea(3, 6)] public string briefingFR, briefingEN, briefingAR;
        public string spawnAnchor = "Spawn_Office";
        public FireSetup[] fires = Array.Empty<FireSetup>();
        public string[] blockedExits = Array.Empty<string>();
        public bool sprinklers;
        [Tooltip("Seconds after start before the automatic detectors may trigger the alarm (gives the trainee time to raise it).")]
        public float detectorDelay = 25f;
        public StepDefinition[] steps = Array.Empty<StepDefinition>();
        [Header("Evacuation validation")]
        public bool requireEvacuation = true;
        public bool requireHeadcount = true;
        [Tooltip("Reference duration (s) of a good run, for the author. Nothing ends when it is over: the training has no time limit.")]
        public float timeLimit = 480f;
        [Tooltip("Fire classes that make water/foam a critical error in this scenario (scoring).")]
        public FireClass[] criticalClasses = Array.Empty<FireClass>();
    }
}
