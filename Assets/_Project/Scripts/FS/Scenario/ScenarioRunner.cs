using System;
using System.Collections.Generic;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.XR;
using UnityEngine;

namespace Project.FS.Scenario
{
    public enum ScenarioPhase { Idle, Briefing, Running, Completed, Stopped }

    /// <summary>
    /// FS-T2 scenario logic: loads a ScenarioDefinition into the building (spawn, fires on a timeline,
    /// blocked exits, sprinklers, delayed detectors), runs the step state machine (event-driven + 10 Hz
    /// polling), enforces action order, detects hazard zones (fire proximity, smoke at head height,
    /// authored HazardZones) and validates the evacuation (player outside, at the assembly point, full
    /// headcount, no lift, no re-entry). Everything is logged to the shared DecisionLog for FS-T3.
    /// It is a training: nothing is won or lost. No time limit and no failure end the run; it ends when every step is
    /// done or closed (a step that became impossible is closed as "not done" and the run goes on), or when the player
    /// asks for the score (<see cref="Stop"/>). The report then lists what was done and what was not.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class ScenarioRunner : MonoBehaviour, ITickable
    {
        [SerializeField] ScenarioDefinition[] library;
        [SerializeField] bool autoStart = true;
        [SerializeField] float briefingSeconds = 6f;

        public static ScenarioRunner Instance { get; private set; }

        public ScenarioDefinition Current { get; private set; }
        public ScenarioPhase Phase { get; private set; } = ScenarioPhase.Idle;
        public float Elapsed { get; private set; }
        /// <summary>Why the run was stopped before its last step (null otherwise).</summary>
        public string StopReason { get; private set; }
        /// <summary>The run is over and its report is out.</summary>
        public bool Ended => Phase == ScenarioPhase.Completed || Phase == ScenarioPhase.Stopped;
        public int StepCount => Current != null ? Current.steps.Length : 0;
        public bool IsDone(int i) => _done != null && i >= 0 && i < _done.Length && _done[i];
        /// <summary>Step closed without being done (became impossible, e.g. the fire burnt itself out).</summary>
        public bool IsMissed(int i) => _missed != null && i >= 0 && i < _missed.Length && _missed[i];
        public int StepTimeouts { get; private set; }
        /// <summary>Seconds spent on the current objective.</summary>
        public float StepElapsed => Elapsed - _stepStart;
        public float DoneAt(int i) => _doneAt != null && i >= 0 && i < _doneAt.Length ? _doneAt[i] : -1f;
        public int OrderViolations { get; private set; }
        public int HazardWarnings { get; private set; }
        public bool PlayerReentered { get; private set; }
        public float EvacuatedAt { get; private set; } = -1f;
        public IReadOnlyList<ScenarioDefinition> Library => library;

        /// <summary>Index of the first step not yet done (the "current objective").</summary>
        public int CurrentStep
        {
            get
            {
                if (_done == null) return -1;
                for (int i = 0; i < _done.Length; i++) if (!_done[i] && !_missed[i] && !Current.steps[i].optional) return i;
                for (int i = 0; i < _done.Length; i++) if (!_done[i] && !_missed[i]) return i;
                return -1;
            }
        }

        public event Action<ScenarioDefinition> Started;
        public event Action<int> StepCompleted;
        public event Action<ScenarioPhase> PhaseChanged;
        /// <summary>(code, message, severity) rule/hazard violations for the cue system.</summary>
        public event Action<string, string, DecisionSeverity> Violation;

        bool[] _done, _missed, _early, _late;
        int _timedStep = -2;
        float _stepStart;
        float[] _doneAt;
        float[] _outSince;
        bool[] _fired;
        readonly HashSet<string> _codes = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, FuelObject> _fuels = new Dictionary<string, FuelObject>(StringComparer.Ordinal);
        readonly Dictionary<string, FireDoorLink> _doors = new Dictionary<string, FireDoorLink>(StringComparer.Ordinal);
        SmokeDetector[] _detectors = Array.Empty<SmokeDetector>();
        bool _detectorsArmed;
        bool _wasOutside;
        bool _firstDischargeChecked;
        float _nextHazard;
        float _briefingEnd;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; Unsubscribe(); }
        void OnEnable() => TickHub.Register(this);
        void OnDisable() => TickHub.Unregister(this);

        void Start()
        {
            if (!autoStart) return;
            var def = Find(GameSession.PendingScenario) ?? (library != null && library.Length > 0 ? library[0] : null);
            if (def != null) Begin(def);
        }

        public ScenarioDefinition Find(string id)
        {
            if (library == null || id == null) return null;
            foreach (var d in library) if (d != null && d.id == id) return d;
            return null;
        }

        // ------------------------------------------------------------------ lifecycle

        public void Begin(ScenarioDefinition def)
        {
            Unsubscribe();
            Current = def;
            Elapsed = 0f;
            StopReason = null;
            OrderViolations = 0;
            HazardWarnings = 0;
            PlayerReentered = false;
            EvacuatedAt = -1f;
            _wasOutside = false;
            _firstDischargeChecked = false;
            _codes.Clear();
            int n = def.steps.Length;
            _done = new bool[n];
            _missed = new bool[n]; _early = new bool[n]; _late = new bool[n];
            _timedStep = -2; _stepStart = 0f; StepTimeouts = 0;
            _doneAt = new float[n];
            _outSince = new float[n];
            for (int i = 0; i < n; i++) { _doneAt[i] = -1f; _outSince[i] = -1f; }
            _fired = new bool[def.fires.Length];

            DecisionLog.Shared.Clear();
            DecisionLog.Shared.Clock = () => Elapsed;
            DecisionLog.Shared.Add("SCENARIO_START", def.id + " " + def.titleEN, DecisionSeverity.Info, "Scenario");

            CacheScene();
            var dir = BuildingDirectory.Instance;
            if (dir != null)
            {
                var spawn = dir.Anchor(def.spawnAnchor);
                if (spawn != null && PlayerModeController.Instance != null) PlayerModeController.Instance.Warp(spawn);
                foreach (var e in dir.Exits) e.SetBlocked(Array.IndexOf(def.blockedExits, e.exitId) >= 0, "scenario");
            }
            foreach (var s in FindObjectsByType<Sprinkler>()) s.enabled = def.sprinklers;
            // Detectors stay quiet for a while so the trainee has to raise the alarm.
            _detectors = FindObjectsByType<SmokeDetector>();
            SetDetectors(def.detectorDelay <= 0f);

            // Burning debris that will come down on the evacuation route of this level.
            DebrisSpot.ArmAll(def.id);

            DecisionLog.Shared.EntryAdded += OnEntry;
            if (FireSystem.Instance != null) FireSystem.Instance.FireEventRaised += OnFireEvent;

            _briefingEnd = briefingSeconds;
            SetPhase(ScenarioPhase.Briefing);
            Started?.Invoke(def);
        }

        void CacheScene()
        {
            _fuels.Clear();
            foreach (var f in FindObjectsByType<FuelObject>()) _fuels[f.name] = f;
            _doors.Clear();
            foreach (var d in FindObjectsByType<FireDoorLink>()) _doors[d.name] = d;
        }

        void SetDetectors(bool armed)
        {
            _detectorsArmed = armed;
            foreach (var d in _detectors) if (d != null) d.enabled = armed;
        }

        void Unsubscribe()
        {
            DecisionLog.Shared.EntryAdded -= OnEntry;
            if (FireSystem.Instance != null) FireSystem.Instance.FireEventRaised -= OnFireEvent;
        }

        void SetPhase(ScenarioPhase p)
        {
            if (Phase == p) return;
            Phase = p;
            if (Ended) DebrisSpot.DisarmAll();
            PhaseChanged?.Invoke(p);
        }

        /// <summary>Ends the run here and shows the score: what is not done yet is listed as not done (not a failure).</summary>
        public void Stop(string reason)
        {
            if (Current == null || Phase == ScenarioPhase.Idle || Ended) return;
            StopReason = reason;
            DecisionLog.Shared.Add("SCENARIO_STOPPED", reason, DecisionSeverity.Info, "Scenario");
            SetPhase(ScenarioPhase.Stopped);
        }

        /// <summary>Ends the run (all mandatory steps done) and checks evacuation completeness.</summary>
        void Complete()
        {
            if (Current.requireHeadcount)
            {
                string missing = EvacuationRegistry.MissingNames();
                bool everyone = true;
                foreach (var a in EvacuationRegistry.All)
                    if (a.Personality != NpcPersonality.Victim && a.State != NpcState.AtAssembly) everyone = false;
                foreach (var a in EvacuationRegistry.All)
                    if (a.Personality != NpcPersonality.Victim && a.State == NpcState.Incapacitated)
                        DecisionLog.Shared.Add("NPC_CASUALTY", a.DisplayName + " was caught by the fire", DecisionSeverity.Critical, "Evacuation");
                if (!everyone) DecisionLog.Shared.Add("HEADCOUNT_MISSING", missing, DecisionSeverity.Error, "Evacuation");
                else DecisionLog.Shared.Add("HEADCOUNT_OK", EvacuationRegistry.CountAtAssembly() + " / " + EvacuationRegistry.Total, DecisionSeverity.Good, "Evacuation");
            }
            DecisionLog.Shared.Add("SCENARIO_COMPLETE", Current.id + " in " + Mathf.RoundToInt(Elapsed) + " s", DecisionSeverity.Good, "Scenario");
            SetPhase(ScenarioPhase.Completed);
        }

        // ------------------------------------------------------------------ events

        void OnEntry(DecisionEntry e)
        {
            if (e.Code == null) return;
            _codes.Add(e.Code);
            // Door checks are tracked per door ("DOOR_CHECKED:Door_Archive").
            if (e.Code == EquipCodes.DoorChecked && e.Detail != null)
            {
                int sp = e.Detail.IndexOf(' ');
                _codes.Add(EquipCodes.DoorChecked + ":" + (sp > 0 ? e.Detail.Substring(0, sp) : e.Detail));
            }
            // Rule: raise the alarm (or have it raised) before fighting the fire.
            if (!_firstDischargeChecked && e.Code == EquipCodes.Discharge)
            {
                _firstDischargeChecked = true;
                if (AlarmSystem.Instance == null || !AlarmSystem.Instance.IsRaised)
                    Violate("ORDER_ALARM_FIRST", "Fighting the fire before the alarm was raised", DecisionSeverity.Warning);
            }
            if (e.Code == EquipCodes.Elevator) Violate("EVAC_LIFT", "Lift used during the fire alarm", DecisionSeverity.Critical);
        }

        void OnFireEvent(FireEvent e)
        {
            if (e.Type == FireEventType.Backdraft && Phase == ScenarioPhase.Running)
                Violate("HAZARD_BACKDRAFT", "Backdraft: a hot door was opened", DecisionSeverity.Critical);
        }

        void Violate(string code, string msg, DecisionSeverity sev)
        {
            if (code.StartsWith("ORDER")) OrderViolations++;
            else HazardWarnings++;
            DecisionLog.Shared.Add(code, msg, sev, "Scenario");
            Violation?.Invoke(code, msg, sev);
        }

        // ------------------------------------------------------------------ 10 Hz tick

        public void Tick(float dt)
        {
            if (Current == null || Phase == ScenarioPhase.Idle || Ended) return;
            Elapsed += dt;
            if (Phase == ScenarioPhase.Briefing)
            {
                if (Elapsed >= _briefingEnd) SetPhase(ScenarioPhase.Running);
                else return;
            }
            float t = Elapsed - _briefingEnd;
            // Fire timeline.
            var fs = FireSystem.Instance;
            for (int i = 0; i < Current.fires.Length; i++)
            {
                if (_fired[i] || t < Current.fires[i].delay) continue;
                _fired[i] = true;
                if (fs != null && _fuels.TryGetValue(Current.fires[i].fuel, out var fuel)) fs.IgniteFuel(fuel, Current.fires[i].intensity);
            }
            if (!_detectorsArmed && t >= Current.detectorDelay) SetDetectors(true);

            HoldFires();
            EvaluateSteps(dt);
            Evacuation();
            Hazards();
        }

        /// <summary>
        /// Strict step sequence. Only the current objective (the first mandatory step still open) can complete,
        /// and only through its own condition; optional steps can complete at any time. A later mandatory step
        /// whose condition is met early is an order error and completes nothing. Exceeding a step's time is an
        /// error ("too slow") and never advances it. A step that has become impossible (the fire burnt itself
        /// out) is closed as missed: not done, not scored, and the sequence moves on.
        /// </summary>
        void EvaluateSteps(float dt)
        {
            int cur = CurrentStep;
            if (cur >= 0 && Current.steps[cur].optional) cur = -1; // only optional steps left
            if (cur != _timedStep) { _timedStep = cur; _stepStart = Elapsed; }
            for (int i = 0; i < _done.Length; i++)
            {
                if (_done[i] || _missed[i]) continue;
                var s = Current.steps[i];
                bool met = Evaluate(s, i, dt);
                if (_missed[i] || !met) continue;
                if (i == cur || s.optional) { CompleteStep(i); if (i == cur) break; }
                else if (!_early[i])
                {
                    _early[i] = true;
                    Violate("ORDER_VIOLATION", "\"" + s.titleEN + "\" done before \"" + (cur >= 0 ? Current.steps[cur].titleEN : "?") + "\"", DecisionSeverity.Error);
                }
            }
            if (cur < 0) { Complete(); return; }
            if (!_late[cur] && Current.steps[cur].expectedSeconds > 0f && Elapsed - _stepStart > Current.steps[cur].expectedSeconds)
            {
                _late[cur] = true;
                StepTimeouts++;
                Violate("STEP_TOO_SLOW", "\"" + Current.steps[cur].titleEN + "\" not done after " + Mathf.RoundToInt(Current.steps[cur].expectedSeconds) + " s", DecisionSeverity.Error);
            }
        }

        /// <summary>
        /// Guided mode: the fire of a step waits for the trainee. Once most of its fuel is gone it stays a small steady
        /// fire (no spread, little smoke) until it is put out, instead of burning itself out while they are still
        /// reading what to do or looking for the extinguisher. Evaluation mode: real time.
        /// </summary>
        void HoldFires()
        {
            var fs = FireSystem.Instance;
            if (fs == null || fs.Sim == null) return;
            bool guided = GameSession.Mode == TrainingMode.Guided;
            for (int i = 0; i < Current.steps.Length; i++)
            {
                var s = Current.steps[i];
                if (s.condition != StepCondition.FuelOut || !_fuels.TryGetValue(s.target, out var fuel) || fuel.FirstNode < 0) continue;
                bool hold = guided && !_done[i] && !_missed[i];
                for (int k = 0; k < fuel.NodeCount; k++) fs.Sim.SetHeld(fuel.FirstNode + k, hold);
            }
        }

        /// <summary>Seconds the player waits at the assembly point before the missing are reported to the fire brigade.</summary>
        public float HeadcountWait(int step) => Mathf.Max(60f, Current.steps[step].expectedSeconds);

        /// <summary>Colleagues still in the building that the player can talk to.</summary>
        static int LeftToInstruct()
        {
            int n = 0;
            foreach (var a in EvacuationRegistry.All)
                if (!a.WasInstructed && !a.IsOutside && a.Personality != NpcPersonality.Victim && a.State != NpcState.AtAssembly && a.State != NpcState.Incapacitated) n++;
            return n;
        }

        /// <summary>Colleagues who do not leave until the player speaks to them (they wait at their desk or are frozen).</summary>
        public static int WaitingForWord()
        {
            int n = 0;
            foreach (var a in EvacuationRegistry.All)
                if (!a.WasInstructed && !a.IsOutside && (a.Personality == NpcPersonality.Guideable || a.Personality == NpcPersonality.Freezer)
                    && (a.State == NpcState.Working || a.State == NpcState.Alerted || a.State == NpcState.Waiting || a.State == NpcState.Frozen)) n++;
            return n;
        }

        void CompleteStep(int i)
        {
            var s = Current.steps[i];
            _done[i] = true;
            _doneAt[i] = Elapsed;
            if (!s.optional) DebrisSpot.StepsDone++;
            DecisionLog.Shared.Add("STEP_DONE", s.id + " " + s.titleEN, DecisionSeverity.Good, "Scenario");
            StepCompleted?.Invoke(i);
        }

        void MissStep(int i, string code, string why)
        {
            _missed[i] = true;
            if (!Current.steps[i].optional) DebrisSpot.StepsDone++; // the level moves on all the same
            Violate(code, "\"" + Current.steps[i].titleEN + "\": " + why, DecisionSeverity.Error);
        }

        bool Evaluate(StepDefinition s, int i, float dt)
        {
            var fs = FireSystem.Instance;
            var dir = BuildingDirectory.Instance;
            var body = PlayerLocator.Body;
            switch (s.condition)
            {
                // The trainee must raise it: a detector going off by itself does not complete the step.
                case StepCondition.AlarmRaised: return _codes.Contains(EquipCodes.CallPoint);
                case StepCondition.CallPointUsed: return _codes.Contains(EquipCodes.CallPoint);
                case StepCondition.PowerCut:
                    var ps = PowerSystem.Instance;
                    if (ps == null) return false;
                    if (s.intParam >= 0) return !ps.IsLive(s.intParam);
                    for (int c = 0; c < ps.CircuitCount; c++) if (!ps.IsLive(c)) return true;
                    return false;
                case StepCondition.GasIsolated: return fs != null && !fs.Sim.GasFlowing(Mathf.Max(0, s.intParam));
                case StepCondition.FuelOut:
                    if (fs == null || !_fuels.TryGetValue(s.target, out var fuel) || fuel.FirstNode < 0) return false;
                    if (!FuelEverLit(fs, fuel)) return false;
                    if (Burning(fs, fuel)) { _outSince[i] = -1f; return false; }
                    if (!PutOut(fs, fuel)) { if (Stable(i, true, 5f)) MissStep(i, "FIRE_BURNED_OUT", "the fire burnt itself out, nobody put it out"); return false; }
                    return Stable(i, true, 5f);
                case StepCondition.AllFiresOut:
                    if (fs == null || fs.Sim.Stats.NodesIgnited == 0) return false;
                    if (fs.Sim.BurningCount > 0) { _outSince[i] = -1f; return false; }
                    if (!_codes.Contains(EquipCodes.Discharge) && !_codes.Contains(EquipCodes.BlanketApplied)) { if (Stable(i, true, 5f)) MissStep(i, "FIRE_BURNED_OUT", "the fires burnt themselves out, nobody put them out"); return false; }
                    return Stable(i, true, 5f);
                case StepCondition.DoorChecked:
                    return string.IsNullOrEmpty(s.target) ? _codes.Contains(EquipCodes.DoorChecked) : _codes.Contains(EquipCodes.DoorChecked + ":" + s.target);
                case StepCondition.DoorKeptClosed:
                    return _doors.TryGetValue(s.target, out var door) && door.OpenFraction < 0.1f && Stable(i, true, s.floatParam > 0f ? s.floatParam : 0f);
                case StepCondition.ColleaguesInstructed:
                    int n = 0;
                    foreach (var a in EvacuationRegistry.All) if (a.WasInstructed) n++;
                    // All those who wait for a word, not only the first one: the others stayed at their desks and the headcount never came right.
                    if (n >= Mathf.Max(1, s.intParam) && WaitingForWord() == 0) return true;
                    // Everybody is already on the way out by themselves: nobody left to talk to, the step is over.
                    return i == CurrentStep && LeftToInstruct() == 0;
                case StepCondition.PlayerOutside: return body != null && dir != null && dir.IsOutside(body.position);
                case StepCondition.PlayerAtAssembly: return body != null && AssemblyPoint.Instance != null && AssemblyPoint.Instance.Contains(body.position);
                case StepCondition.HeadcountComplete:
                    // Casualties (burnt, incapacitated) cannot come: they are reported, they do not block the count.
                    foreach (var a in EvacuationRegistry.All)
                    {
                        if (a.Personality == NpcPersonality.Victim || a.State == NpcState.AtAssembly || a.State == NpcState.Incapacitated) continue;
                        // Nobody goes back in for the missing: after a while they are reported to the fire brigade and the run ends.
                        if (i == CurrentStep && StepElapsed > HeadcountWait(i) && _timedStep == i) MissStep(i, "HEADCOUNT_REPORTED", "missing colleagues reported to the fire brigade");
                        return false;
                    }
                    return EvacuationRegistry.Total > 0;
                case StepCondition.ExtinguisherTaken:
                    return string.IsNullOrEmpty(s.target) ? HasCodePrefix("EQUIP_EXT_") : _codes.Contains("EQUIP_EXT_" + s.target.ToUpperInvariant());
                case StepCondition.BlanketApplied:
                    if (_codes.Contains(EquipCodes.BlanketApplied)) return true;
                    // The fire it is for is already out (another agent, or burnt out): nothing left to cover.
                    for (int k = i + 1; i == CurrentStep && k < Current.steps.Length; k++)
                    {
                        if (Current.steps[k].condition != StepCondition.FuelOut) continue;
                        if (fs != null && _fuels.TryGetValue(Current.steps[k].target, out var pan) && pan.FirstNode >= 0 && FuelEverLit(fs, pan) && Stable(i, !Burning(fs, pan), 5f))
                            MissStep(i, "FIRE_ALREADY_OUT", "the fire was already out");
                        break;
                    }
                    return false;
                case StepCondition.EventCode: return _codes.Contains(s.target);
                case StepCondition.TimeElapsed: return Elapsed >= s.floatParam;
            }
            return false;
        }

        bool HasCodePrefix(string prefix)
        {
            foreach (var c in _codes) if (c.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        bool Stable(int i, bool cond, float seconds)
        {
            if (!cond) { _outSince[i] = -1f; return false; }
            if (_outSince[i] < 0f) _outSince[i] = Elapsed;
            return Elapsed - _outSince[i] >= seconds;
        }

        static bool Burning(FireSystem fs, FuelObject f)
        {
            for (int k = 0; k < f.NodeCount; k++) if (fs.Sim.State(f.FirstNode + k) == NodeState.Burning) return true;
            return false;
        }

        /// <summary>At least one node of the fuel was extinguished with an agent (not simply burnt out).</summary>
        static bool PutOut(FireSystem fs, FuelObject f)
        {
            for (int k = 0; k < f.NodeCount; k++) if (fs.Sim.State(f.FirstNode + k) == NodeState.Extinguished) return true;
            return false;
        }

        static bool FuelEverLit(FireSystem fs, FuelObject f)
        {
            for (int k = 0; k < f.NodeCount; k++) if (fs.Sim.State(f.FirstNode + k) != NodeState.Unlit) return true;
            return false;
        }

        void Evacuation()
        {
            var dir = BuildingDirectory.Instance;
            var body = PlayerLocator.Body;
            if (dir == null || body == null) return;
            bool outside = dir.IsOutside(body.position);
            if (outside && EvacuatedAt < 0f && AlarmSystem.Instance != null && AlarmSystem.Instance.IsRaised)
            {
                EvacuatedAt = Elapsed;
                DecisionLog.Shared.Add("PLAYER_EVACUATED", Mathf.RoundToInt(Elapsed) + " s", DecisionSeverity.Good, "Evacuation");
            }
            // No re-entry once out during the alarm (firefighters' job).
            if (_wasOutside && !outside && EvacuatedAt >= 0f && !PlayerReentered)
            {
                PlayerReentered = true;
                Violate("EVAC_REENTRY", "Re-entered the building during the evacuation", DecisionSeverity.Critical);
            }
            _wasOutside = outside;
        }

        void Hazards()
        {
            if (Elapsed < _nextHazard) return;
            var body = PlayerLocator.Body;
            var head = PlayerLocator.Head;
            var fs = FireSystem.Instance;
            if (body == null || fs == null) return;
            // Dynamic hazard zones: too close to a big fire, head in hot smoke, authored zones.
            int node = fs.NearestBurningNode(body.position, 1.0f);
            if (node >= 0 && fs.Sim.Intensity(node) > 0.5f)
            {
                Violate("HAZARD_TOO_CLOSE", "Too close to the flames (< 1 m)", DecisionSeverity.Warning);
                _nextHazard = Elapsed + 6f;
                return;
            }
            var sensor = PlayerSmokeSensor.Instance;
            if (sensor != null && sensor.HeadInSmoke && sensor.Density > 0.3f)
            {
                Violate("HAZARD_SMOKE", "Head in thick smoke: crouch / crawl below the layer", DecisionSeverity.Warning);
                _nextHazard = Elapsed + 8f;
                return;
            }
            var zone = HazardZone.At(head != null ? head.position : body.position);
            if (zone != null && zone.Active)
            {
                Violate(zone.code, zone.messageEN, zone.severity);
                _nextHazard = Elapsed + 8f;
            }
        }
    }
}
