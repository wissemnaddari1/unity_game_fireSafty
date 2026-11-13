using System;
using System.Collections.Generic;
using System.IO;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// FS-T3 evaluation: per-step timers, PASS scores, error detection (from the shared decision log),
    /// performance calculation (ScoreCalculator) and the final report (grade A-F, timeline, errors, fire
    /// statistics, evacuation) exported to JSON + TXT when the scenario ends. Guided vs Evaluation mode
    /// comes from GameSession (hints are shown only in Guided mode by the HUD / guidance).
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class EvaluationController : MonoBehaviour
    {
        public static EvaluationController Instance { get; private set; }

        public TrainingReport LastReport { get; private set; }
        public string LastExportPath { get; private set; }
        public ScoreBreakdown Live { get; private set; }
        public IReadOnlyList<int> PassScores => _pass;

        public event Action<TrainingReport> ReportReady;

        readonly List<int> _pass = new List<int>(8);
        readonly List<DecisionEntry> _entries = new List<DecisionEntry>(256);
        readonly List<StepResult> _steps = new List<StepResult>(16);
        ScenarioRunner _runner;
        float _nextLive;

        public static string ReportFolder => Path.Combine(Application.persistentDataPath, "Reports");

        void Awake() => Instance = this;

        void OnEnable()
        {
            Extinguisher.PassCompleted += OnPass;
        }

        void OnDisable()
        {
            Extinguisher.PassCompleted -= OnPass;
            if (_runner != null) { _runner.PhaseChanged -= OnPhase; _runner.Started -= OnStarted; }
        }

        void Start()
        {
            _runner = ScenarioRunner.Instance;
            if (_runner != null)
            {
                _runner.PhaseChanged += OnPhase;
                _runner.Started += OnStarted;
            }
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void OnStarted(ScenarioDefinition def)
        {
            _pass.Clear();
            LastReport = null;
            LastExportPath = null;
        }

        void OnPass(Extinguisher e, int score, PassFlags flags) => _pass.Add(score);

        void Update()
        {
            if (_runner == null || _runner.Current == null || Time.unscaledTime < _nextLive) return;
            _nextLive = Time.unscaledTime + 1f;
            if (_runner.Phase == ScenarioPhase.Running) Live = Compute(out _, out _, out _, out _);
        }

        void OnPhase(ScenarioPhase p)
        {
            if (p != ScenarioPhase.Completed && p != ScenarioPhase.Failed) return;
            var b = Compute(out bool evacuated, out bool atAssembly, out int ok, out int total);
            var def = _runner.Current;
            var r = new TrainingReport
            {
                scenarioId = def.id,
                scenarioTitle = def.titleEN + " / " + def.titleFR,
                mode = GameSession.Mode.ToString(),
                language = Loc.Current.ToString(),
                date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                outcome = p == ScenarioPhase.Completed ? "Completed" : "Failed: " + _runner.FailReason,
                durationSeconds = _runner.Elapsed,
                evacuated = evacuated,
                atAssembly = atAssembly,
                evacuationSeconds = _runner.EvacuatedAt,
                headcountOk = ok,
                headcountTotal = total,
                missing = EvacuationRegistry.MissingNames(),
            };
            r.Fill(b);
            r.steps.AddRange(_steps);
            r.passScores.AddRange(_pass);
            r.AddDecisions(_entries);
            var fs = FireSystem.Instance;
            if (fs != null && fs.Sim != null)
            {
                var st = fs.Sim.Stats;
                r.fire = new FireStatsSummary
                {
                    nodesIgnited = st.NodesIgnited, flareUps = st.FlareUps, hazards = st.Hazards, reignitions = st.Reignitions, backdrafts = st.Backdrafts,
                    peakIntensity = st.PeakIntensity, firstIgnition = (float)st.FirstIgnitionTime, lastExtinguish = (float)st.LastExtinguishTime,
                    waterKg = st.AgentWater, foamKg = st.AgentFoam, co2Kg = st.AgentCO2, powderKg = st.AgentPowder, blankets = st.BlanketUses
                };
            }
            LastReport = r;
            GameSession.Scores[def.id] = Mathf.RoundToInt(b.Total);
            try { LastExportPath = r.Export(ReportFolder); }
            catch (Exception ex) { Debug.LogWarning("[Evaluation] report export failed: " + ex.Message); }
            DecisionLog.Shared.Add("REPORT", r.grade + " " + r.total.ToString("0.0"), DecisionSeverity.Info, "Evaluation");
            ReportReady?.Invoke(r);
        }

        /// <summary>Builds step results (time per step) + decision copy, then scores.</summary>
        ScoreBreakdown Compute(out bool evacuated, out bool atAssembly, out int ok, out int total)
        {
            _entries.Clear();
            var log = DecisionLog.Shared;
            for (int i = 0; i < log.Count; i++) _entries.Add(log[i]);
            _steps.Clear();
            var def = _runner.Current;
            float prev = 0f;
            // Time on a step = from the previous completion (in completion order) to this one.
            var order = new List<int>(def.steps.Length);
            for (int i = 0; i < def.steps.Length; i++) if (_runner.IsDone(i)) order.Add(i);
            order.Sort((a, c) => _runner.DoneAt(a).CompareTo(_runner.DoneAt(c)));
            var spent = new float[def.steps.Length];
            foreach (int i in order) { spent[i] = _runner.DoneAt(i) - prev; prev = _runner.DoneAt(i); }
            for (int i = 0; i < def.steps.Length; i++)
            {
                var s = def.steps[i];
                _steps.Add(new StepResult
                {
                    Id = s.id, Title = s.titleEN, Done = _runner.IsDone(i), Optional = s.optional,
                    ExpectedSeconds = s.expectedSeconds, ActualSeconds = spent[i], Points = s.points
                });
            }
            var body = PlayerLocator.Body;
            var dir = BuildingDirectory.Instance;
            evacuated = _runner.EvacuatedAt >= 0f || (body != null && dir != null && dir.IsOutside(body.position));
            atAssembly = body != null && AssemblyPoint.Instance != null && AssemblyPoint.Instance.Contains(body.position);
            ok = 0; total = 0;
            foreach (var a in EvacuationRegistry.All)
            {
                if (a.Personality == NpcPersonality.Victim) continue;
                total++;
                if (a.State == NpcState.AtAssembly) ok++;
            }
            return ScoreCalculator.Compute(_steps, _entries, _pass, evacuated, atAssembly, ok, total, def.requireEvacuation);
        }
    }
}
