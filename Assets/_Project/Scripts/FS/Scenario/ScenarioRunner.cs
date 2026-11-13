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
    public enum ScenarioPhase { Idle, Briefing, Running, Completed, Failed }

    /// <summary>
    /// FS-T2 scenario logic: loads a ScenarioDefinition into the building (spawn, fires on a timeline,
    /// blocked exits, sprinklers, delayed detectors), runs the step state machine (event-driven + 10 Hz
    /// polling), enforces action order, detects hazard zones (fire proximity, smoke at head height,
    /// authored HazardZones) and validates the evacuation (player outside, at the assembly point, full
    /// headcount, no lift, no re-entry). Everything is logged to the shared DecisionLog for FS-T3.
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
        public string FailReason { get; private set; }
        public int StepCount => Current != null ? Current.steps.Length : 0;
        public bool IsDone(int i) => _done != null && i >= 0 && i < _done.Length && _done[i];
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
                for (int i = 0; i < _done.Length; i++) if (!_done[i] && !Current.steps[i].optional) return i;
                for (int i = 0; i < _done.Length; i++) if (!_done[i]) return i;
                return -1;
            }
        }

        public event Action<ScenarioDefinition> Started;
        public event Action<int> StepCompleted;
        public event Action<ScenarioPhase> PhaseChanged;
        /// <summary>(code, message, severity) rule/hazard violations for the cue system.</summary>
        public event Action<string, string, DecisionSeverity> Violation;

        bool[] _done;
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
            FailReason = null;
            OrderViolations = 0;
            HazardWarnings = 0;
            PlayerReentered = false;
            EvacuatedAt = -1f;
            _wasOutside = false;
            _firstDischargeChecked = false;
            _codes.Clear();
            int n = def.steps.Length;
            _done = new bool[n];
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
            PhaseChanged?.Invoke(p);
        }

        public void Fail(string reason)
        {
            if (Phase == ScenarioPhase.Completed || Phase == ScenarioPhase.Failed) return;
            FailReason = reason;
            DecisionLog.Shared.Add("SCENARIO_FAILED", reason, DecisionSeverity.Critical, "Scenario");
            SetPhase(ScenarioPhase.Failed);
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
            if (Current == null || Phase == ScenarioPhase.Idle || Phase == ScenarioPhase.Completed || Phase == ScenarioPhase.Failed) return;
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

            EvaluateSteps(dt);
            Evacuation();
            Hazards();

            var sensor = PlayerSmokeSensor.Instance;
            if (sensor != null && sensor.Health01 <= 0.01f) Fail("Overcome by smoke");
            if (Current.timeLimit > 0f && t > Current.timeLimit) Fail("Time limit exceeded");
        }

        void EvaluateSteps(float dt)
        {
            bool allMandatory = true;
            for (int i = 0; i < _done.Length; i++)
            {
                if (_done[i]) continue;
                var s = Current.steps[i];
                if (Evaluate(s, i, dt)) CompleteStep(i);
                else if (!s.optional) allMandatory = false;
            }
            if (allMandatory) Complete();
        }

        void CompleteStep(int i)
        {
            var s = Current.steps[i];
            _done[i] = true;
            _doneAt[i] = Elapsed;
            // Action-order control: a mandatory step with a lower order still open = order error.
            for (int k = 0; k < _done.Length; k++)
            {
                var o = Current.steps[k];
                if (_done[k] || o.optional || o.order >= s.order) continue;
                if (_outSince[k] >= 0f) continue; // condition already met, only confirming stability (fire stays out)
                Violate("ORDER_VIOLATION", "\"" + s.titleEN + "\" before \"" + o.titleEN + "\"", DecisionSeverity.Warning);
                break;
            }
            DecisionLog.Shared.Add("STEP_DONE", s.id + " " + s.titleEN, DecisionSeverity.Good, "Scenario");
            StepCompleted?.Invoke(i);
        }

        bool Evaluate(StepDefinition s, int i, float dt)
        {
            var fs = FireSystem.Instance;
            var dir = BuildingDirectory.Instance;
            var body = PlayerLocator.Body;
            switch (s.condition)
            {
                case StepCondition.AlarmRaised: return AlarmSystem.Instance != null && AlarmSystem.Instance.IsRaised;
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
                    return Stable(i, !Burning(fs, fuel), 5f);
                case StepCondition.AllFiresOut:
                    if (fs == null || fs.Sim.Stats.NodesIgnited == 0) return false;
                    return Stable(i, fs.Sim.BurningCount == 0, 5f);
                case StepCondition.DoorChecked:
                    return string.IsNullOrEmpty(s.target) ? _codes.Contains(EquipCodes.DoorChecked) : _codes.Contains(EquipCodes.DoorChecked + ":" + s.target);
                case StepCondition.DoorKeptClosed:
                    return _doors.TryGetValue(s.target, out var door) && door.OpenFraction < 0.1f && Stable(i, true, s.floatParam > 0f ? s.floatParam : 0f);
                case StepCondition.ColleaguesInstructed:
                    int n = 0;
                    foreach (var a in EvacuationRegistry.All) if (a.WasInstructed) n++;
                    return n >= Mathf.Max(1, s.intParam);
                case StepCondition.PlayerOutside: return body != null && dir != null && dir.IsOutside(body.position);
                case StepCondition.PlayerAtAssembly: return body != null && AssemblyPoint.Instance != null && AssemblyPoint.Instance.Contains(body.position);
                case StepCondition.HeadcountComplete:
                    foreach (var a in EvacuationRegistry.All) if (a.Personality != NpcPersonality.Victim && a.State != NpcState.AtAssembly) return false;
                    return EvacuationRegistry.Total > 0;
                case StepCondition.ExtinguisherTaken:
                    return string.IsNullOrEmpty(s.target) ? HasCodePrefix("EQUIP_EXT_") : _codes.Contains("EQUIP_EXT_" + s.target.ToUpperInvariant());
                case StepCondition.BlanketApplied: return _codes.Contains(EquipCodes.BlanketApplied);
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
