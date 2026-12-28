using System;
using Project.Core;
using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Scene entry point of the fire simulation. Builds a FireSimulation from FireRoom / FireDoorLink /
    /// FuelObject components, ticks it at 10 Hz through TickHub, keeps pooled FireVisuals on burning
    /// nodes, drives charring, logs fire decisions (wrong extinguisher, flare-up, hazards...) to the
    /// shared DecisionLog and exposes NonAlloc queries for the extinguisher / blanket (FS-T1).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class FireSystem : MonoBehaviour, ITickable
    {
        [SerializeField] FireVisual visualPrefab;
        [SerializeField] int prewarmVisuals = 12;
        [SerializeField] bool igniteStartingFuels = true;

        public static FireSystem Instance { get; private set; }

        FireSimulation _sim;
        FireRoom[] _rooms = Array.Empty<FireRoom>();
        FireDoorLink[] _doors = Array.Empty<FireDoorLink>();
        FuelObject[] _fuels = Array.Empty<FuelObject>();
        int[] _nodeOwner = Array.Empty<int>();
        FireVisual[] _visualOf = Array.Empty<FireVisual>();
        float[] _lastDoorOpen = Array.Empty<float>();
        Pool<FireVisual> _pool;
        Transform _poolRoot;
        Action<FireVisual> _releaseVisual;
        int _shadowedLights;

        public FireSimulation Sim => _sim;
        public int RoomCount => _rooms.Length;
        public FireRoom Room(int i) => _rooms[i];
        public FireDoorLink Door(int i) => _doors[i];
        public int DoorCount => _doors.Length;
        public FuelObject OwnerOf(int node) => _fuels[_nodeOwner[node]];

        /// <summary>Re-raised simulation events (scenario, evaluation, audio, NPCs listen here).</summary>
        public event Action<FireEvent> FireEventRaised;
        /// <summary>Raised after each 10 Hz simulation step (detectors, sprinklers).</summary>
        public event Action<float> Ticked;

        void Awake()
        {
            Instance = this;
            BuildSimulation();
            _releaseVisual = ReleaseVisual;
            _poolRoot = new GameObject("[FireVisualPool]").transform;
            _poolRoot.SetParent(transform, false);
            if (visualPrefab != null)
            {
                _pool = new Pool<FireVisual>(CreateVisual,
                    v => v.gameObject.SetActive(true),
                    v => { v.transform.SetParent(_poolRoot, false); v.gameObject.SetActive(false); v.Node = -1; },
                    prewarmVisuals);
            }
            // Edit-mode preview flames (placed by the builders for screenshots) are replaced by the live system.
            var previews = FindObjectsByType<FirePreview>(FindObjectsInactive.Include);
            for (int i = 0; i < previews.Length; i++) Destroy(previews[i].gameObject);
        }

        void Start()
        {
            TickHub.Register(this);
            if (!igniteStartingFuels) return;
            for (int f = 0; f < _fuels.Length; f++)
            {
                var fo = _fuels[f];
                if (!fo.startsBurning || fo.FirstNode < 0) continue;
                _sim.Ignite(fo.FirstNode, fo.startIntensity);
            }
        }

        void OnDestroy()
        {
            TickHub.Unregister(this);
            if (_sim != null) _sim.Event -= OnSimEvent;
            if (Instance == this) Instance = null;
        }

        FireVisual CreateVisual()
        {
            var v = Instantiate(visualPrefab, _poolRoot);
            v.gameObject.SetActive(false);
            return v;
        }

        void BuildSimulation()
        {
            _rooms = FindObjectsByType<FireRoom>();
            _doors = FindObjectsByType<FireDoorLink>();
            _fuels = FindObjectsByType<FuelObject>();

            int nodes = 0;
            for (int i = 0; i < _fuels.Length; i++) if (_fuels[i].fuelType != null) nodes += _fuels[i].PointCount;
            _sim = new FireSimulation(Mathf.Max(8, nodes), Mathf.Max(4, _rooms.Length), Mathf.Max(4, _doors.Length));

            for (int r = 0; r < _rooms.Length; r++)
            {
                _rooms[r].Index = _sim.AddRoom(_rooms[r].FloorArea, _rooms[r].CeilingHeight);
            }
            _lastDoorOpen = new float[_doors.Length];
            for (int d = 0; d < _doors.Length; d++)
            {
                var dl = _doors[d];
                int a = dl.roomA != null ? dl.roomA.Index : -1;
                int b = dl.roomB != null && !dl.roomB.isOutside ? dl.roomB.Index : -1;
                if (a < 0 && b >= 0) { a = b; b = -1; }
                dl.Index = _sim.AddDoor(a, b, dl.width, dl.headHeight, dl.OpenFraction);
                _lastDoorOpen[d] = dl.OpenFraction;
            }

            _nodeOwner = new int[Mathf.Max(1, nodes)];
            for (int f = 0; f < _fuels.Length; f++)
            {
                var fo = _fuels[f];
                if (fo.fuelType == null) { fo.FirstNode = -1; continue; }
                int count = fo.PointCount;
                float massPer = fo.fuelMassKg / count;
                fo.FirstNode = -1;
                for (int k = 0; k < count; k++)
                {
                    Vector3 p = fo.PointPosition(k);
                    var room = fo.room != null ? fo.room : RoomContaining(p);
                    int n = _sim.AddNode(p, fo.fuelType.parameters, massPer, room != null ? room.Index : -1, fo.circuit, fo.gasLine);
                    if (fo.FirstNode < 0) fo.FirstNode = n;
                    _nodeOwner[n] = f;
                }
                fo.NodeCount = count;
            }
            _visualOf = new FireVisual[Mathf.Max(1, nodes)];
            _sim.Build();
            _sim.Event += OnSimEvent;
        }

        // =====================================================================
        // Tick
        // =====================================================================

        public void Tick(float dt)
        {
            for (int d = 0; d < _doors.Length; d++)
            {
                float open = _doors[d].OpenFraction;
                if (Mathf.Abs(open - _lastDoorOpen[d]) > 0.01f)
                {
                    _lastDoorOpen[d] = open;
                    _sim.SetDoorOpen(_doors[d].Index, open);
                }
            }

            _sim.Tick(dt);
            SyncVisuals();
            Ticked?.Invoke(dt);
        }

        void SyncVisuals()
        {
            _shadowedLights = 0;
            int n = _sim.NodeCount;
            for (int i = 0; i < n; i++)
            {
                var st = _sim.State(i);
                var v = _visualOf[i];
                if (st == NodeState.Burning)
                {
                    if (v == null && _pool != null)
                    {
                        v = _pool.Get();
                        var fo = _fuels[_nodeOwner[i]];
                        int k = i - fo.FirstNode;
                        Transform pt = fo.PointTransform(k);
                        v.transform.SetParent(pt, false);
                        v.transform.position = _sim.Position(i);
                        v.transform.rotation = Quaternion.identity;
                        v.Node = i;
                        v.Begin(fo.fuelType, _sim.Intensity(i));
                        _visualOf[i] = v;
                    }
                    if (v != null)
                    {
                        v.SetTarget(_sim.Intensity(i));
                        bool shadow = _shadowedLights < FireQuality.MaxShadowedFireLights && _sim.Intensity(i) > 0.4f;
                        if (shadow) _shadowedLights++;
                        v.SetShadows(shadow);
                    }
                }
                else if (v != null)
                {
                    _visualOf[i] = null;
                    v.FadeOut(_releaseVisual);
                }
            }

            // Charring per fuel object (max over its nodes).
            for (int f = 0; f < _fuels.Length; f++)
            {
                var fo = _fuels[f];
                if (fo.FirstNode < 0) continue;
                float charAmt = 0f, glow = 0f;
                for (int k = 0; k < fo.NodeCount; k++)
                {
                    int node = fo.FirstNode + k;
                    float burnt = 1f - _sim.FuelFraction(node);
                    float c = Mathf.Clamp01(_sim.BurnTime(node) / 45f) * 0.7f + burnt * 0.3f;
                    if (c > charAmt) charAmt = c;
                    float g = _sim.State(node) == NodeState.Burning ? _sim.Intensity(node) : Mathf.Clamp01((_sim.Temperature(node) - 150f) / 400f);
                    if (g > glow) glow = g;
                }
                fo.ApplyBurnVisual(charAmt, glow);
            }
        }

        void ReleaseVisual(FireVisual v)
        {
            if (_pool != null) _pool.Release(v);
        }

        void OnSimEvent(FireEvent e)
        {
            var log = DecisionLog.Shared;
            string what = e.Node >= 0 && e.Node < _nodeOwner.Length && _fuels.Length > 0 ? _fuels[_nodeOwner[e.Node]].name : "room";
            switch (e.Type)
            {
                case FireEventType.FlareUp:
                    log.Add("FIRE_FLAREUP", what, DecisionSeverity.Error, "Fire");
                    if (e.Node >= 0 && _visualOf[e.Node] != null) _visualOf[e.Node].Flare(Mathf.Max(0.5f, e.Value));
                    break;
                case FireEventType.ElectricalHazard:
                    log.Add("FIRE_ELECTRICAL_HAZARD", what, DecisionSeverity.Critical, "Fire");
                    break;
                case FireEventType.GasHazard:
                    log.Add("FIRE_GAS_HAZARD", what, DecisionSeverity.Critical, "Fire");
                    break;
                case FireEventType.Extinguished:
                    log.Add("FIRE_EXTINGUISHED", what, DecisionSeverity.Good, "Fire");
                    break;
                case FireEventType.Smothered:
                    log.Add("FIRE_SMOTHERED", what, DecisionSeverity.Good, "Fire");
                    break;
                case FireEventType.Reignited:
                    log.Add("FIRE_REIGNITED", what, DecisionSeverity.Warning, "Fire");
                    break;
                case FireEventType.Backdraft:
                    log.Add("FIRE_BACKDRAFT", e.Room >= 0 && e.Room < _rooms.Length ? _rooms[e.Room].roomName : "room", DecisionSeverity.Critical, "Fire");
                    for (int i = 0; i < _sim.NodeCount; i++)
                        if (_sim.RoomOf(i) == e.Room && _visualOf[i] != null) _visualOf[i].Flare(1f);
                    break;
                case FireEventType.Ignited:
                    if (_sim.Stats.NodesIgnited == 1) log.Add("FIRE_STARTED", what, DecisionSeverity.Info, "Fire");
                    break;
            }
            FireEventRaised?.Invoke(e);
        }

        // =====================================================================
        // Queries / actions for equipment (no allocations)
        // =====================================================================

        public FireRoom RoomContaining(Vector3 p)
        {
            for (int i = 0; i < _rooms.Length; i++) if (_rooms[i].Contains(p)) return _rooms[i];
            return null;
        }

        public int RoomIndexAt(Vector3 p)
        {
            var r = RoomContaining(p);
            return r != null ? r.Index : -1;
        }

        /// <summary>Burning nodes inside a cone (extinguisher jet). Returns the count written to results.</summary>
        public int BurningNodesInCone(Vector3 origin, Vector3 direction, float range, float halfAngleDeg, int[] results)
        {
            if (_sim == null || results == null) return 0;
            float cos = Mathf.Cos(halfAngleDeg * Mathf.Deg2Rad);
            direction.Normalize();
            int count = 0;
            for (int i = 0; i < _sim.NodeCount && count < results.Length; i++)
            {
                if (_sim.State(i) != NodeState.Burning) continue;
                Vector3 to = _sim.Position(i) - origin;
                float d = to.magnitude;
                if (d > range || d < 0.01f) continue;
                if (Vector3.Dot(to / d, direction) < cos) continue;
                results[count++] = i;
            }
            return count;
        }

        public int NearestBurningNode(Vector3 p, float maxDistance)
        {
            int best = -1;
            float bestSq = maxDistance * maxDistance;
            for (int i = 0; i < _sim.NodeCount; i++)
            {
                if (_sim.State(i) != NodeState.Burning) continue;
                float sq = (_sim.Position(i) - p).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            return best;
        }

        /// <summary>Visual flame height of a node (m) - used to tell "aiming at the base" from "aiming at the flames".</summary>
        public float FlameHeight(int node)
        {
            var fo = _fuels[_nodeOwner[node]];
            float h = fo.fuelType != null ? fo.fuelType.flameHeight : 1f;
            return h * Mathf.Lerp(0.35f, 1f, _sim.Intensity(node));
        }

        public FireClass ClassOf(int node) => _sim.Fuel(node).fireClass;

        public AgentOutcome ApplyAgent(int node, ExtinguishingAgent agent, float amountKg, float aimQuality) =>
            _sim.ApplyAgent(node, agent, amountKg, aimQuality);

        public AgentOutcome Smother(int node, bool on) => _sim.SetSmothered(node, on);

        public void SetCircuitLive(int circuit, bool live) => _sim.SetCircuitLive(circuit, live);

        public void SetGasFlowing(int line, bool flowing) => _sim.SetGasFlowing(line, flowing);

        /// <summary>A fuel object that moved (fallen or carried): its flames, heat and extinguisher targets follow it.</summary>
        public void FollowFuel(FuelObject fuel)
        {
            if (fuel == null || fuel.FirstNode < 0 || _sim == null) return;
            for (int k = 0; k < fuel.NodeCount; k++) _sim.SetNodePosition(fuel.FirstNode + k, fuel.PointPosition(k));
        }

        /// <summary>Starts a fire on a fuel object (scenario scripting / demo).</summary>
        public void IgniteFuel(FuelObject fuel, float intensity = 0.3f)
        {
            if (fuel != null && fuel.FirstNode >= 0) _sim.Ignite(fuel.FirstNode, intensity);
        }
    }
}
