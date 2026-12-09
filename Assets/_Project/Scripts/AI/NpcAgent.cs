using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.AI;

namespace Project.AI
{
    public enum NpcPersonality { Cooperative, Guideable, Panicker, Freezer, Victim }

    public enum NpcState { Working, Alerted, Waiting, Evacuating, Following, Panicking, Frozen, AtAssembly, Incapacitated }

    /// <summary>
    /// Office colleague during a fire (FS-T2 evacuation + B5 behaviour). 10 Hz decisions, NavMesh motion:
    /// - Cooperative: reacts to the alarm and walks to the nearest open exit, then to the assembly point.
    /// - Guideable: waits at the desk until the player tells them (use / talk), then follows the player.
    /// - Panicker: runs, heads for the lift first (critical error the player can stop), then an exit.
    /// - Freezer: freezes until the player reassures them, then evacuates.
    /// - Victim: injured / unconscious (first-aid link), stays put.
    /// In smoke they stoop/crawl and cough; blocked exits make them re-route; doors are opened and let
    /// close behind them; they look at the player when spoken to and at the fire when they see it.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class NpcAgent : MonoBehaviour, ITickable
    {
        [SerializeField] string displayName = "Colleague";
        [SerializeField] NpcPersonality personality = NpcPersonality.Cooperative;
        [SerializeField] CharAction workAction = CharAction.Sit;
        [SerializeField] float walkSpeed = 1.35f;
        [SerializeField] float runSpeed = 3.6f;
        [SerializeField] float crouchSpeed = 0.9f;
        [SerializeField] float reactionDelay = 1.5f;
        [SerializeField] Transform liftLobby;
        [SerializeField] SeatAnchor seat;

        NavMeshAgent _agent;
        CharacterAnimator _anim;
        CharacterLife _life;
        Seating _seating;
        float _stateTime;
        float _nextCough;
        int _slot = -1;
        EmergencyExit _targetExit;
        bool _visitedLift;
        readonly Collider[] _overlap = new Collider[8];
        Vector3 _home;
        Vector3 _dest = new Vector3(float.NaN, 0f, 0f);
        readonly System.Collections.Generic.List<Vector3> _route = new System.Collections.Generic.List<Vector3>(4);
        bool _routePlanned;
        Quaternion _homeRot;
        int _interactableMask;

        public string DisplayName => displayName;
        public NpcPersonality Personality => personality;
        public NpcState State { get; private set; } = NpcState.Working;
        public bool IsOutside { get; private set; }
        public bool InSmoke { get; private set; }
        public float SmokeDose { get; private set; }
        public bool WasInstructed { get; private set; }

        public static event System.Action<NpcAgent, NpcState> StateChanged;

        void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _anim = GetComponent<CharacterAnimator>();
            _life = GetComponent<CharacterLife>();
            _seating = GetComponent<Seating>();
            _home = transform.position;
            _homeRot = transform.rotation;
            _interactableMask = 1 << Mathf.Max(0, LayerMask.NameToLayer("Interactable"));
            _agent.speed = walkSpeed;
            _agent.angularSpeed = 360f;
            _agent.acceleration = 6f;
            _agent.stoppingDistance = 0.3f;
            _agent.autoBraking = true;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            _agent.avoidancePriority = Random.Range(30, 70);
        }

        void OnEnable()
        {
            TickHub.Register(this);
            EvacuationRegistry.Register(this);
            NavAgentRegistry.Count++;
        }

        void OnDisable()
        {
            TickHub.Unregister(this);
            EvacuationRegistry.Unregister(this);
            NavAgentRegistry.Count--;
        }

        bool _scripted;

        void Start()
        {
            // A scenario may already have placed this person (victim, already at the assembly point).
            if (_scripted) return;
            if (personality == NpcPersonality.Victim) Enter(NpcState.Incapacitated);
            else SetWorking();
        }

        void SetWorking()
        {
            // Seated / standing at the workstation: the agent is parked so chairs do not push it around.
            _agent.enabled = false;
            if (seat != null && workAction == CharAction.Sit && _seating != null)
            {
                _seating.SnapSeated(seat, true);
                return;
            }
            transform.SetPositionAndRotation(_home, _homeRot);
            _anim?.SetAction(workAction);
        }

        /// <summary>The chair this person works at (null when standing / not at a desk).</summary>
        public SeatAnchor Seat => seat;
        public Seating Seating => _seating;

        // ------------------------------------------------------------------ external commands

        /// <summary>The player spoke to / guided this person (NpcInteraction, scenario).</summary>
        public void Instruct(IInteractor by, bool follow)
        {
            if (State == NpcState.AtAssembly || State == NpcState.Incapacitated || IsOutside) return;
            WasInstructed = true;
            DecisionLog.Shared.Add("NPC_INSTRUCTED", displayName + (follow ? " → follow me" : " → go to the exit"), DecisionSeverity.Good, by != null ? InteractionNames.Of(by.Kind) : "scenario");
            EquipmentEvents.Raise("NPC_INSTRUCTED", displayName, transform.position);
            Enter(follow ? NpcState.Following : NpcState.Evacuating);
        }

        /// <summary>Scenario: force the evacuation (e.g. demo, after the alarm without delay).</summary>
        public void StartEvacuation() { if (State == NpcState.Working || State == NpcState.Alerted) Enter(NpcState.Evacuating); }

        /// <summary>Scenario setup (first-aid level): already evacuated, standing at the assembly point.</summary>
        public void ForceAtAssembly()
        {
            _scripted = true;
            _seating?.Release();
            if (_agent.enabled) _agent.enabled = false;
            IsOutside = true;
            Enter(NpcState.AtAssembly);
        }

        public void SetVictim(bool lyingDown)
        {
            _scripted = true;
            _seating?.Release();
            personality = NpcPersonality.Victim;
            Enter(NpcState.Incapacitated);
            _anim?.SnapTo(lyingDown ? CharAction.LieDown : CharAction.Sit);
        }

        public void TeleportTo(Vector3 p, float yaw)
        {
            _seating?.Release();
            _home = p; _homeRot = Quaternion.Euler(0f, yaw, 0f);
            if (_agent.enabled) _agent.Warp(p);
            transform.SetPositionAndRotation(p, _homeRot);
        }

        // ------------------------------------------------------------------ 10 Hz brain

        public void Tick(float dt)
        {
            _stateTime += dt;
            var alarm = AlarmSystem.Instance;
            var dir = BuildingDirectory.Instance;
            IsOutside = dir != null && dir.IsOutside(transform.position);
            UpdateSmoke(dt);
            UpdateHeat(dt);

            switch (State)
            {
                case NpcState.Working:
                    if ((alarm != null && alarm.IsRaised) || SeesFire()) Enter(NpcState.Alerted);
                    break;
                case NpcState.Alerted:
                    if (_stateTime < reactionDelay) break;
                    switch (personality)
                    {
                        case NpcPersonality.Cooperative: Enter(NpcState.Evacuating); break;
                        case NpcPersonality.Guideable: Enter(NpcState.Waiting); break;
                        case NpcPersonality.Panicker: Enter(NpcState.Panicking); break;
                        case NpcPersonality.Freezer: Enter(NpcState.Frozen); break;
                    }
                    break;
                case NpcState.Waiting:
                case NpcState.Frozen:
                    // Smoke reaching them overrides: they get up and go on their own (late, scored).
                    if (InSmoke && _stateTime > 20f) Enter(NpcState.Evacuating);
                    break;
                case NpcState.Evacuating:
                case NpcState.Panicking:
                    Evacuate();
                    break;
                case NpcState.Following:
                    Follow();
                    break;
            }
            OpenDoorsAhead();
        }

        void Update()
        {
            if (_anim == null) return;
            if (_seating != null && _seating.Busy) return; // the seat drives the body while sitting down / standing up
            bool moving = _agent.enabled && !_agent.isStopped;
            _anim.SetSpeed(moving ? _agent.velocity.magnitude : 0f);
            // Look-at: the player when close (being talked to / waiting), otherwise the fire when alerted.
            var head = PlayerLocator.Head;
            Vector3? look = null;
            if (head != null && (State == NpcState.Waiting || State == NpcState.Frozen || State == NpcState.Following || State == NpcState.AtAssembly)
                && (head.position - transform.position).sqrMagnitude < 25f) look = head.position;
            else if (State == NpcState.Alerted && FireSystem.Instance != null)
            {
                int n = FireSystem.Instance.NearestBurningNode(transform.position, 15f);
                if (n >= 0) look = FireSystem.Instance.Sim.Position(n) + Vector3.up * 0.5f;
            }
            _anim.LookAt(look);
        }

        void Enter(NpcState s)
        {
            if (State == s && _stateTime > 0f) return;
            State = s;
            _stateTime = 0f;
            // Seated people get up first (stand-up clip, out to the aisle), then do what the new state asks.
            bool needsFeet = s == NpcState.Waiting || s == NpcState.Frozen || s == NpcState.Evacuating || s == NpcState.Following || s == NpcState.Panicking;
            if (needsFeet && _seating != null && (_seating.IsSeated || _seating.Busy))
            {
                if (_standing == null) _standing = StartCoroutine(StandThenApply());
            }
            else Apply(s);
            StateChanged?.Invoke(this, s);
        }

        Coroutine _standing;

        System.Collections.IEnumerator StandThenApply()
        {
            while (_seating.Busy) yield return null;
            if (_seating.IsSeated) yield return _seating.StandUp(walkSpeed);
            _standing = null;
            Apply(State);
        }

        void Apply(NpcState s)
        {
            switch (s)
            {
                case NpcState.Alerted:
                    // Seated colleagues stay in their chair while they take in the alarm.
                    if (_seating == null || !_seating.IsSeated) _anim?.SetAction(CharAction.None);
                    break;
                case NpcState.Waiting:
                    _anim?.SetAction(CharAction.FoldArms);
                    break;
                case NpcState.Frozen:
                    _anim?.SetAction(CharAction.Frozen);
                    if (_life != null) _life.Stress = 1f;
                    break;
                case NpcState.Evacuating:
                case NpcState.Following:
                case NpcState.Panicking:
                    _anim?.SetAction(CharAction.None);
                    EnableAgent();
                    _agent.speed = s == NpcState.Panicking ? runSpeed : walkSpeed;
                    if (_life != null) _life.Stress = s == NpcState.Panicking ? 1f : 0.4f;
                    _targetExit = null;
                    _routePlanned = false;
                    _dest = new Vector3(float.NaN, 0f, 0f);
                    _agent.stoppingDistance = 0.3f;
                    break;
                case NpcState.AtAssembly:
                    _anim?.SetAction(Random.value < 0.5f ? CharAction.Talk : CharAction.FoldArms);
                    if (_agent.enabled) _agent.isStopped = true;
                    if (_life != null) _life.Stress = 0.2f;
                    DecisionLog.Shared.Add("NPC_AT_ASSEMBLY", displayName, DecisionSeverity.Info, "Evacuation");
                    break;
                case NpcState.Incapacitated:
                    _agent.enabled = false;
                    _anim?.SetAction(CharAction.LieDown);
                    break;
            }
        }

        void EnableAgent()
        {
            if (_agent.enabled) { _agent.isStopped = false; return; }
            if (NavMesh.SamplePosition(transform.position, out var hit, 2f, NavMesh.AllAreas))
            {
                _agent.enabled = true;
                _agent.Warp(hit.position);
                _agent.isStopped = false;
            }
        }

        void Evacuate()
        {
            if (!_agent.enabled) return;
            var dir = BuildingDirectory.Instance;
            var ap = AssemblyPoint.Instance;
            // Panicker: makes for the lift first (the player should stop them), then an exit.
            if (State == NpcState.Panicking && !_visitedLift && liftLobby != null)
            {
                GoTo(liftLobby.position);
                if (!_agent.pathPending && _agent.remainingDistance < 1.2f)
                {
                    _visitedLift = true;
                    DecisionLog.Shared.Add("NPC_AT_LIFT", displayName + " tried to take the lift", DecisionSeverity.Warning, "Evacuation");
                    _anim?.SetUpper(UpperAction.Point);
                }
                return;
            }
            if (!IsOutside)
            {
                if (_targetExit == null || _targetExit.Blocked) _targetExit = dir != null ? dir.NearestOpenExit(transform.position) : null;
                if (_targetExit == null) return;
                if (!GoTo(_targetExit.OutsidePosition) || (!_agent.pathPending && _agent.pathStatus == NavMeshPathStatus.PathInvalid))
                    _targetExit = NextExit(dir);
            }
            else if (ap != null)
            {
                if (_slot < 0) _slot = EvacuationRegistry.CountOutside() + Random.Range(0, 3);
                _agent.speed = walkSpeed;
                _anim?.SetUpper(UpperAction.None);
                Vector3 slot = ap.Slot(_slot);
                // No re-entry: once out, walk around the building (corner waypoints) instead of a shorter
                // path back through it.
                if (!_routePlanned) PlanOutsideRoute(dir, slot);
                if (_route.Count > 0)
                {
                    GoTo(_route[0], 1f);
                    Vector3 d = _route[0] - transform.position; d.y = 0f;
                    if (d.sqrMagnitude < 2.25f) { _route.RemoveAt(0); _dest = new Vector3(float.NaN, 0f, 0f); }
                    return;
                }
                GoTo(slot);
                if (!_agent.pathPending && _agent.remainingDistance < 0.6f && ap.Contains(transform.position)) Enter(NpcState.AtAssembly);
            }
        }

        /// <summary>Re-path only when the target moved (long outdoor paths are computed asynchronously:
        /// re-requesting them every tick would restart the search forever and freeze the agent).</summary>
        bool GoTo(Vector3 target, float tolerance = 0.5f)
        {
            if (!float.IsNaN(_dest.x) && (_dest - target).sqrMagnitude < tolerance * tolerance && _agent.hasPath | _agent.pathPending) return true;
            _dest = target;
            return _agent.SetDestination(target);
        }

        void PlanOutsideRoute(BuildingDirectory dir, Vector3 goal)
        {
            _routePlanned = true;
            _route.Clear();
            if (dir == null) return;
            var f = dir.Footprint;
            const float m = 2.6f;
            Vector3 p = transform.position;
            Vector3 nw = new Vector3(f.min.x - m, 0f, f.max.z + m), ne = new Vector3(f.max.x + m, 0f, f.max.z + m);
            Vector3 sw = new Vector3(f.min.x - m, 0f, f.min.z - m), se = new Vector3(f.max.x + m, 0f, f.min.z - m);
            bool goalSouth = goal.z < f.min.z, goalNorth = goal.z > f.max.z;
            if (p.z > f.max.z && !goalNorth)
            {
                // North side: go round the nearer end.
                float viaEast = (ne - p).magnitude + (se - ne).magnitude + (goal - se).magnitude;
                float viaWest = (nw - p).magnitude + (sw - nw).magnitude + (goal - sw).magnitude;
                if (viaEast < viaWest) { _route.Add(ne); _route.Add(se); } else { _route.Add(nw); _route.Add(sw); }
            }
            else if (p.x > f.max.x && goalSouth) _route.Add(se);
            else if (p.x < f.min.x && goalSouth) _route.Add(sw);
        }

        EmergencyExit NextExit(BuildingDirectory dir)
        {
            if (dir == null) return null;
            EmergencyExit best = null;
            float bestSq = float.MaxValue;
            foreach (var e in dir.Exits)
            {
                if (e == null || e.Blocked || e == _targetExit) continue;
                float sq = (e.transform.position - transform.position).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = e; }
            }
            return best;
        }

        void Follow()
        {
            if (!_agent.enabled) return;
            var body = PlayerLocator.Body;
            if (body == null) { Enter(NpcState.Evacuating); return; }
            // Once outside with the player, they go to the assembly point on their own.
            if (IsOutside) { Enter(NpcState.Evacuating); return; }
            Vector3 target = body.position - body.forward * 1.4f;
            float d = (body.position - transform.position).magnitude;
            _agent.speed = d > 4f ? walkSpeed * 1.6f : walkSpeed;
            _agent.stoppingDistance = 1.2f;
            GoTo(target, 1.0f);
        }

        readonly int[] _heatNodes = new int[16];
        public float Burn { get; private set; }

        /// <summary>Heat (same model as the player): anybody near the flames gets away; enough of it incapacitates.</summary>
        void UpdateHeat(float dt)
        {
            if (State == NpcState.Incapacitated || personality == NpcPersonality.Victim) return;
            float rate = HeatModel.RateAt(FireSystem.Instance, transform.position, _heatNodes);
            if (rate <= 0f) return;
            Burn += rate * dt;
            if (Burn >= 100f)
            {
                DecisionLog.Shared.Add("NPC_BURNED", displayName + " was caught by the fire", DecisionSeverity.Critical, "Evacuation");
                Enter(NpcState.Incapacitated);
                return;
            }
            if (State == NpcState.Working || State == NpcState.Alerted || State == NpcState.Waiting || State == NpcState.Frozen)
            {
                DecisionLog.Shared.Add("NPC_FLEES_HEAT", displayName, DecisionSeverity.Info, "Evacuation");
                Enter(NpcState.Evacuating);
            }
        }

        void UpdateSmoke(float dt)
        {
            var fs = FireSystem.Instance;
            InSmoke = false;
            if (fs == null || IsOutside) { if (_anim != null && State != NpcState.Frozen && State != NpcState.Incapacitated) _anim.SetStance(0); return; }
            int room = fs.RoomIndexAt(transform.position);
            if (room < 0) return;
            float bottom = fs.Sim.RoomLayerBottom(room);
            float density = fs.Sim.RoomDensity(room);
            bool moving = State == NpcState.Evacuating || State == NpcState.Following || State == NpcState.Panicking;
            // Stoop under the layer: crouch when it reaches head height, crawl when it is below 1 m.
            int stance = 0;
            if (density > 0.05f && moving) stance = bottom < 1.0f ? 2 : bottom < 1.7f ? 1 : 0;
            _anim?.SetStance(stance);
            if (_agent.enabled && moving) _agent.speed = stance == 2 ? crouchSpeed * 0.6f : stance == 1 ? crouchSpeed : (State == NpcState.Panicking ? runSpeed : walkSpeed);
            float eye = stance == 2 ? 0.45f : stance == 1 ? 1.05f : 1.6f;
            InSmoke = density > 0.05f && bottom < eye;
            if (InSmoke)
            {
                SmokeDose += density * dt;
                if (Time.time > _nextCough)
                {
                    _nextCough = Time.time + Random.Range(2f, 5f);
                    _life?.Cough();
                }
            }
        }

        bool SeesFire()
        {
            var fs = FireSystem.Instance;
            if (fs == null) return false;
            int n = fs.NearestBurningNode(transform.position, 8f);
            return n >= 0 && fs.Sim.Intensity(n) > 0.25f && fs.RoomIndexAt(transform.position) == fs.Sim.RoomOf(n);
        }

        void OpenDoorsAhead()
        {
            if (!_agent.enabled || _agent.isStopped) return;
            int n = Physics.OverlapSphereNonAlloc(transform.position + transform.forward * 0.8f + Vector3.up, 0.9f, _overlap, _interactableMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var door = _overlap[i].GetComponentInParent<FireDoor>();
                if (door != null && !door.IsOpen) door.OpenFor(4f);
            }
        }
    }
}
