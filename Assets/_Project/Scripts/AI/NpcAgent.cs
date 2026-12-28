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
    /// - Guideable: waits at the desk until the player tells them (use / talk), then follows the player to the assembly point.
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
        readonly Collider[] _overlap = new Collider[32];
        readonly Vector3[] _ahead = new Vector3[5];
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
                    else if (PlayerIsGone(dt))
                    {
                        // Nobody goes back in for them, and the headcount must be able to end: they leave by themselves.
                        DecisionLog.Shared.Add("NPC_NOT_TOLD", displayName + " was left waiting inside", DecisionSeverity.Warning, "Evacuation");
                        Enter(NpcState.Evacuating);
                    }
                    break;
                case NpcState.Evacuating:
                case NpcState.Panicking:
                    if (!HeldByObstacle()) Evacuate();
                    break;
                case NpcState.Following:
                    if (!HeldByObstacle()) Follow(dt);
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
            if (State == NpcState.Following && !_trailing && _agent.enabled && _agent.velocity.sqrMagnitude < 0.04f) FacePlayer(Time.deltaTime);
            // Look-at: the player when close (being talked to / waiting), otherwise the fire when alerted.
            var head = PlayerLocator.Head;
            Vector3? look = null;
            if (head != null && (WaitingAt != null || State == NpcState.Waiting || State == NpcState.Frozen || State == NpcState.Following || State == NpcState.AtAssembly)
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
            if (WaitingAt != null) { WaitingAt = null; _anim?.SetUpper(UpperAction.None); }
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
                    _trailing = true;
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

        /// <summary>The fallen debris this person is standing at, waiting for the passage to be cleared (null = free).</summary>
        public DebrisSpot WaitingAt { get; private set; }
        DebrisSpot _reported;
        Vector3 _playerWhenHeld;
        int _passages;

        /// <summary>
        /// Burning debris across the way: stop in front of it and wait for help instead of walking through. Once the
        /// passage is cleared (or everybody has given up on it: the NavMesh then leads round it) they plan a new path.
        /// </summary>
        bool HeldByObstacle()
        {
            if (!_agent.enabled) { WaitingAt = null; return false; }
            var spot = _agent.hasPath ? DebrisSpot.InTheWay(transform.position, _agent.steeringTarget, 1.4f) : null;
            // A follower goes along again when the player leads them somewhere else.
            var player = PlayerLocator.Body;
            if (spot != null && WaitingAt != null && State == NpcState.Following && player != null &&
                (player.position - _playerWhenHeld).sqrMagnitude > 1f && DebrisSpot.InTheWay(transform.position, player.position, 1.4f) == null) spot = null;
            if (spot != null)
            {
                if (WaitingAt == null)
                {
                    _agent.isStopped = true;
                    if (player != null) _playerWhenHeld = player.position;
                    _anim?.SetUpper(UpperAction.Point);
                    if (_reported != spot) DecisionLog.Shared.Add("NPC_BLOCKED", displayName + " is stuck behind fallen debris", DecisionSeverity.Info, "Evacuation");
                    _reported = spot;
                }
                WaitingAt = spot;
                return true;
            }
            if (WaitingAt != null)
            {
                WaitingAt = null;
                _agent.isStopped = false;
                _anim?.SetUpper(UpperAction.None);
                _dest = new Vector3(float.NaN, 0f, 0f);
            }
            if (_passages != DebrisSpot.Version) { _passages = DebrisSpot.Version; _dest = new Vector3(float.NaN, 0f, 0f); }
            return false;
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
                // Everybody gave up on a blocked passage and this exit lies behind it: take another one.
                else if (DebrisSpot.AnyGivenUp && !_agent.pathPending && _agent.hasPath && _agent.pathStatus == NavMeshPathStatus.PathPartial)
                    _targetExit = NextExit(dir);
            }
            else if (ap != null)
            {
                // One place each: two people sent to the same spot push each other off it, one of them never "arrives"
                // and the level cannot be completed.
                if (_slot < 0) _slot = EvacuationRegistry.IndexOf(this);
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

        /// <summary>The player has been out of the building for a while.</summary>
        bool PlayerIsGone(float dt)
        {
            var body = PlayerLocator.Body; var dir = BuildingDirectory.Instance;
            _playerAway = body != null && dir != null && dir.IsOutside(body.position) ? _playerAway + dt : 0f;
            return _playerAway > PlayerGoneAfter;
        }

        /// <summary>Colleagues still waiting for a word leave by themselves this long after the player went out.</summary>
        public const float PlayerGoneAfter = 12f;
        float _playerAway, _playerBackIn;

        /// <summary>
        /// Outside, a follower stays with the player up to the assembly point (they used to leave the player at the door and
        /// walk round the building alone). They take their own place once there, or when the player goes back in.
        /// </summary>
        bool StillLed(Transform player, bool playerInside, float dt)
        {
            _playerBackIn = playerInside ? _playerBackIn + dt : 0f;
            var ap = AssemblyPoint.Instance;
            if (ap == null || _playerBackIn > 4f || ap.Contains(transform.position)) return false;
            Vector3 d = transform.position - ap.transform.position; d.y = 0f;
            return !(ap.Contains(player.position) && d.magnitude < ap.radius + 3f);
        }

        /// <summary>
        /// Where to walk to get from one outdoor point to another without crossing the building: the goal itself when the
        /// way is clear, else the first corner of the shorter way round.
        /// </summary>
        public static Vector3 AroundTheBuilding(Bounds f, Vector3 from, Vector3 to, float margin = 2.6f)
        {
            if (!CrossesBuilding(f, from, to)) return to;
            var c = new[]
            {
                new Vector3(f.min.x - margin, 0f, f.min.z - margin), new Vector3(f.max.x + margin, 0f, f.min.z - margin),
                new Vector3(f.max.x + margin, 0f, f.max.z + margin), new Vector3(f.min.x - margin, 0f, f.max.z + margin),
            };
            float best = float.MaxValue; Vector3 next = to;
            for (int i = 0; i < 4; i++)
            {
                // Reached (within the stopping distance): on to the next one, or they would stand at the corner for good.
                if (Flat(c[i] - from) < 1.5f || CrossesBuilding(f, from, c[i])) continue;
                for (int turn = 1; turn <= 3; turn += 2)
                {
                    float len = Flat(c[i] - from);
                    for (int n = 0, k = i; n < 4; n++)
                    {
                        if (!CrossesBuilding(f, c[k], to)) { len += Flat(to - c[k]); if (len < best) { best = len; next = c[i]; } break; }
                        int j = (k + turn) % 4;
                        len += Flat(c[j] - c[k]);
                        k = j;
                    }
                }
            }
            return next;
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        /// <summary>Seen from above, does the straight line go through the building (30 cm of tolerance along the walls)?</summary>
        static bool CrossesBuilding(Bounds f, Vector3 a, Vector3 b)
        {
            const float skin = 0.3f;
            float t0 = 0f, t1 = 1f;
            for (int axis = 0; axis < 3; axis += 2)
            {
                float p = a[axis], d = b[axis] - p, lo = f.min[axis] + skin, hi = f.max[axis] - skin;
                if (Mathf.Abs(d) < 1e-5f) { if (p < lo || p > hi) return false; continue; }
                float u = (lo - p) / d, v = (hi - p) / d;
                t0 = Mathf.Max(t0, Mathf.Min(u, v)); t1 = Mathf.Min(t1, Mathf.Max(u, v));
            }
            return t0 < t1;
        }

        void Follow(float dt)
        {
            if (!_agent.enabled) return;
            var body = PlayerLocator.Body;
            if (body == null) { Enter(NpcState.Evacuating); return; }
            var dir = BuildingDirectory.Instance;
            bool out_ = IsOutside, apart = out_ && dir != null && !dir.IsOutside(body.position);
            if (out_ && !StillLed(body, apart, dt)) { Enter(NpcState.Evacuating); return; }
            // Walk towards the player, not towards a point behind their back: that point swings round with them, so
            // turning to face the colleague sent them circling out of sight again. Close enough = stand still.
            Vector3 to = body.position - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (_trailing) { if (d < FollowStop && InSameSpace(body.position, d)) _trailing = false; }
            else if (d > FollowResume || !InSameSpace(body.position, d)) _trailing = true;
            // The player went back in: wait for them outside.
            if (_trailing && !apart)
            {
                // Walks as fast as needed to keep up (the player walks at 2.5 m/s), slower again when close; low under the smoke.
                if (!_low) _agent.speed = Mathf.Lerp(walkSpeed, runSpeed, Mathf.InverseLerp(FollowStop, 4f, d));
                _agent.stoppingDistance = FollowStop * 0.8f;
                Vector3 goal = out_ && dir != null ? AroundTheBuilding(dir.Footprint, transform.position, body.position) : body.position;
                GoTo(goal, Mathf.Max(0.6f, d * 0.12f));
                return;
            }
            if (_agent.hasPath || _agent.pathPending) { _agent.ResetPath(); _dest = new Vector3(float.NaN, 0f, 0f); }
        }

        /// <summary>A follower stops this close to the player, and sets off again beyond the second distance.</summary>
        public const float FollowStop = 1.35f, FollowResume = 2.4f;
        bool _trailing;

        /// <summary>Nothing (a wall) between this person and the player: a colleague on the other side of a wall is not "close".</summary>
        bool InSameSpace(Vector3 p, float distance) => !_agent.isOnNavMesh || !_agent.Raycast(p, out var hit) || hit.distance > distance - 0.7f;

        /// <summary>Standing next to the player: turn to face them (walking, the NavMesh agent turns the body).</summary>
        void FacePlayer(float dt)
        {
            var head = PlayerLocator.Head;
            if (head == null) return;
            Vector3 to = head.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.04f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 200f * dt);
        }

        readonly int[] _heatNodes = new int[16];
        public float Burn { get; private set; }
        bool _low; // stooping or crawling under the smoke
        bool _burnLogged;

        /// <summary>Heat (same model as the player): anybody near the flames gets away; too much of it is recorded for the report.</summary>
        void UpdateHeat(float dt)
        {
            if (State == NpcState.Incapacitated || personality == NpcPersonality.Victim) return;
            float rate = HeatModel.RateAt(FireSystem.Instance, transform.position, _heatNodes);
            if (rate <= 0f) return;
            Burn += rate * dt;
            if (Burn >= 100f)
            {
                // A training: nobody collapses. It is recorded once and the person runs out of the heat.
                Burn = 0f;
                if (!_burnLogged) DecisionLog.Shared.Add("NPC_BURNED", displayName + " stayed too close to the fire", DecisionSeverity.Error, "Evacuation");
                _burnLogged = true;
                if (State != NpcState.AtAssembly && State != NpcState.Evacuating) Enter(NpcState.Evacuating);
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
            if (fs == null || IsOutside) { _low = false; if (_anim != null && State != NpcState.Frozen && State != NpcState.Incapacitated) _anim.SetStance(0); return; }
            int room = fs.RoomIndexAt(transform.position);
            if (room < 0) return;
            float bottom = fs.Sim.RoomLayerBottom(room);
            float density = fs.Sim.RoomDensity(room);
            bool moving = State == NpcState.Evacuating || State == NpcState.Following || State == NpcState.Panicking;
            // Stoop under the layer: crouch when it reaches head height, crawl when it is below 1 m.
            int stance = 0;
            if (density > 0.05f && moving) stance = bottom < 1.0f ? 2 : bottom < 1.7f ? 1 : 0;
            _anim?.SetStance(stance);
            _low = stance > 0;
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
            if (!_agent.enabled || (_agent.isStopped && WaitingAt == null)) return;
            // The next 2.4 m of the way: only the doors it leads through open. Everybody used to open each door they passed
            // in the corridor as well, and those swung out into the people walking there.
            _ahead[0] = transform.position;
            for (int i = 1; i < _ahead.Length; i++)
            {
                _agent.SamplePathPosition(NavMesh.AllAreas, 0.6f * i, out var on);
                _ahead[i] = on.position;
            }
            int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, 2.8f, _overlap, _interactableMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var door = _overlap[i].GetComponentInParent<FireDoor>();
                if (door == null) continue;
                bool through = WaitingAt != null && (door.transform.position - transform.position).sqrMagnitude < 1.7f;
                for (int k = 1; k < _ahead.Length && !through; k++) through = door.LeadsThrough(_ahead[k - 1], _ahead[k]);
                if (!through) continue;
                // Held open for the next in line, and while waiting in the doorway for debris to be cleared.
                if (!door.IsOpen || door.OpenedForPassage || WaitingAt != null) door.OpenFor(3f);
            }
        }
    }
}
