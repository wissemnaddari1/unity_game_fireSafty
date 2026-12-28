using System;
using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Allocation-free fire simulation (ticked at 10 Hz). Fuel nodes on a precomputed neighbour graph:
    /// burning nodes heat neighbours by distance (weight = 1 - d / spreadRadius); a neighbour ignites
    /// when it reaches its ignition temperature. Rooms hold oxygen, a ceiling smoke layer and hot-gas
    /// temperature; doors couple rooms (closed door = only wall leakage, which slows spread and
    /// starves the fire of oxygen - and sets up a backdraft if opened carelessly).
    /// All state lives in arrays sized at construction; no allocations after Build().
    /// </summary>
    public sealed class FireSimulation
    {
        // ---- tuning (public for the debug panel / tests) ----
        public float AmbientTemp = 20f;
        public float HeatTransfer = 60f;          // deg C / s at weight 1, intensity 1, heatOutput 1
        public float NodeCooling = 0.05f;         // 1/s relaxation of unlit nodes toward local ambient
        public float BurnHeatUpRate = 0.15f;      // 1/s burning fuel bed heating
        public float BedCoolRate = 0.08f;         // 1/s fuel bed cooling once knocked down (embers keep heat)
        public float WallLeak = 0.05f;            // cross-room coupling with all doors shut
        public float RoomHeatGain = 150f;         // upper-layer heating per heatOutput*intensity (deg C*m3/s)
        public float RoomHeatLoss = 0.02f;        // 1/s
        public float OxygenUse = 0.15f;           // fraction*m3/s per heatOutput*intensity
        public float RoomLeakVent = 0.002f;       // 1/s oxygen recovery with all doors shut
        public float DoorVent = 0.04f;            // 1/s oxygen recovery per fully open door
        public float SmokeVentRate = 0.5f;        // m3/s per m of layer below door head per m of door width
        public float SmokeLeak = 0.002f;          // 1/s
        public float DensityScale = 2.5f;
        // Per kg of agent on a small fire. Was 0.9: at a real extinguisher flow (0.15 kg/s) that removed less than
        // paper regrows, so no technique could put a bin fire out. Now a jet held on the base wins in a few seconds;
        // aimed high (quality 0.25) it still loses to the regrowth.
        public float KnockdownPerKg = 3.5f;
        public float TempDropPerKg = 500f;
        public float ReigniteDelay = 4f;
        public float ArcHeating = 30f;            // deg C / s on extinguished electrical nodes while powered
        public float GasCloudDelay = 5f;
        public float EventCooldown = 1f;

        public const int MaxNeighbours = 10;

        // ---- nodes ----
        readonly int _maxNodes;
        int _nodeCount;
        readonly Vector3[] _pos;
        readonly FuelParams[] _fuel;
        readonly float[] _fuelMass;
        readonly float[] _fuelMass0;
        readonly float[] _intensity;
        readonly float[] _temp;
        readonly NodeState[] _state;
        readonly int[] _room;
        readonly int[] _circuit;
        readonly int[] _gasLine;
        readonly bool[] _smothered;
        readonly bool[] _held;
        readonly float[] _reigniteTimer;
        readonly float[] _gasCloudTimer;
        readonly float[] _burnTime;
        readonly double[] _lastEventTime;

        readonly int[] _nbrCount;
        readonly int[] _nbrIndex;   // node * MaxNeighbours + k
        readonly float[] _nbrWeight;

        // ---- rooms ----
        readonly int _maxRooms;
        int _roomCount;
        readonly float[] _floorArea;
        readonly float[] _ceiling;
        readonly float[] _oxygen;
        readonly float[] _upperTemp;
        readonly float[] _smokeVolume;
        readonly float[] _soot;
        readonly float[] _ventFactor;

        // ---- doors ----
        readonly int _maxDoors;
        int _doorCount;
        readonly int[] _doorA;
        readonly int[] _doorB;
        readonly float[] _doorWidth;
        readonly float[] _doorHead;
        readonly float[] _doorOpen;

        // ---- circuits / gas ----
        readonly bool[] _circuitLive;
        readonly bool[] _gasFlowing;

        bool _built;
        bool _anyIgnited;
        public FireStats Stats;

        public event Action<FireEvent> Event;

        public double Time { get; private set; }
        public int NodeCount => _nodeCount;
        public int RoomCount => _roomCount;
        public int DoorCount => _doorCount;
        public int BurningCount { get; private set; }
        public float TotalIntensity { get; private set; }

        public FireSimulation(int maxNodes = 256, int maxRooms = 32, int maxDoors = 48, int maxCircuits = 16, int maxGasLines = 8)
        {
            _maxNodes = maxNodes;
            _pos = new Vector3[maxNodes];
            _fuel = new FuelParams[maxNodes];
            _fuelMass = new float[maxNodes];
            _fuelMass0 = new float[maxNodes];
            _intensity = new float[maxNodes];
            _temp = new float[maxNodes];
            _state = new NodeState[maxNodes];
            _room = new int[maxNodes];
            _circuit = new int[maxNodes];
            _gasLine = new int[maxNodes];
            _smothered = new bool[maxNodes];
            _held = new bool[maxNodes];
            _reigniteTimer = new float[maxNodes];
            _gasCloudTimer = new float[maxNodes];
            _burnTime = new float[maxNodes];
            _lastEventTime = new double[maxNodes];
            _nbrCount = new int[maxNodes];
            _nbrIndex = new int[maxNodes * MaxNeighbours];
            _nbrWeight = new float[maxNodes * MaxNeighbours];

            _maxRooms = maxRooms;
            _floorArea = new float[maxRooms];
            _ceiling = new float[maxRooms];
            _oxygen = new float[maxRooms];
            _upperTemp = new float[maxRooms];
            _smokeVolume = new float[maxRooms];
            _soot = new float[maxRooms];
            _ventFactor = new float[maxRooms];

            _maxDoors = maxDoors;
            _doorA = new int[maxDoors];
            _doorB = new int[maxDoors];
            _doorWidth = new float[maxDoors];
            _doorHead = new float[maxDoors];
            _doorOpen = new float[maxDoors];

            _circuitLive = new bool[maxCircuits];
            for (int i = 0; i < maxCircuits; i++) _circuitLive[i] = true;
            _gasFlowing = new bool[maxGasLines];
            for (int i = 0; i < maxGasLines; i++) _gasFlowing[i] = true;
        }

        // =====================================================================
        // Construction
        // =====================================================================

        public int AddRoom(float floorArea, float ceilingHeight)
        {
            if (_roomCount >= _maxRooms) throw new InvalidOperationException("FireSimulation: too many rooms");
            int r = _roomCount++;
            _floorArea[r] = Mathf.Max(1f, floorArea);
            _ceiling[r] = Mathf.Max(2f, ceilingHeight);
            _oxygen[r] = 1f;
            _upperTemp[r] = AmbientTemp;
            return r;
        }

        /// <summary>roomB = -1 means the outside.</summary>
        public int AddDoor(int roomA, int roomB, float width = 0.9f, float headHeight = 2.05f, float open = 0f)
        {
            if (_doorCount >= _maxDoors) throw new InvalidOperationException("FireSimulation: too many doors");
            int d = _doorCount++;
            _doorA[d] = roomA;
            _doorB[d] = roomB;
            _doorWidth[d] = width;
            _doorHead[d] = headHeight;
            _doorOpen[d] = Mathf.Clamp01(open);
            return d;
        }

        public int AddNode(Vector3 position, in FuelParams fuel, float fuelMass, int room, int circuit = -1, int gasLine = -1)
        {
            if (_nodeCount >= _maxNodes) throw new InvalidOperationException("FireSimulation: too many fuel nodes");
            if (_built) throw new InvalidOperationException("FireSimulation: AddNode after Build");
            int i = _nodeCount++;
            _pos[i] = position;
            _fuel[i] = fuel;
            _fuelMass[i] = fuelMass;
            _fuelMass0[i] = fuelMass;
            _temp[i] = AmbientTemp;
            _state[i] = NodeState.Unlit;
            _room[i] = room;
            _circuit[i] = circuit;
            _gasLine[i] = gasLine;
            _lastEventTime[i] = -100.0;
            return i;
        }

        /// <summary>Builds the neighbour graph (closest MaxNeighbours within spread radius). Call once.</summary>
        public void Build()
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                int count = 0;
                int baseIdx = i * MaxNeighbours;
                for (int j = 0; j < _nodeCount; j++)
                {
                    if (j == i) continue;
                    float r = Mathf.Max(_fuel[i].spreadRadius, 0.01f);
                    float d = Vector3.Distance(_pos[i], _pos[j]);
                    if (d >= r) continue;
                    float w = 1f - d / r;
                    if (count < MaxNeighbours)
                    {
                        _nbrIndex[baseIdx + count] = j;
                        _nbrWeight[baseIdx + count] = w;
                        count++;
                    }
                    else
                    {
                        // replace the weakest link
                        int weakest = 0;
                        for (int k = 1; k < MaxNeighbours; k++)
                            if (_nbrWeight[baseIdx + k] < _nbrWeight[baseIdx + weakest]) weakest = k;
                        if (w > _nbrWeight[baseIdx + weakest])
                        {
                            _nbrIndex[baseIdx + weakest] = j;
                            _nbrWeight[baseIdx + weakest] = w;
                        }
                    }
                }
                _nbrCount[i] = count;
            }
            _built = true;
        }

        // =====================================================================
        // Control API (scenario, equipment)
        // =====================================================================

        /// <summary>A held fire keeps its last <see cref="HeldFuel"/> of fuel and burns at <see cref="HeldIntensity"/> until put out.</summary>
        public const float HeldFuel = 0.35f, HeldIntensity = 0.55f;

        /// <summary>Guided training: this fire waits for the trainee instead of burning itself out (no spread meanwhile).</summary>
        public void SetHeld(int node, bool held) { if ((uint)node < (uint)_nodeCount) _held[node] = held; }
        public bool IsHeld(int node) => (uint)node < (uint)_nodeCount && _held[node];

        public void Ignite(int node, float intensity = 0.15f)
        {
            if ((uint)node >= (uint)_nodeCount || _fuelMass[node] <= 0f) return;
            bool re = _state[node] == NodeState.Extinguished;
            _state[node] = NodeState.Burning;
            _intensity[node] = Mathf.Max(_intensity[node], intensity);
            _temp[node] = Mathf.Max(_temp[node], _fuel[node].ignitionTemp);
            _reigniteTimer[node] = 0f;
            _smothered[node] = false;
            Stats.NodesIgnited++;
            if (re) Stats.Reignitions++;
            if (!_anyIgnited) { _anyIgnited = true; Stats.FirstIgnitionTime = Time; }
            Raise(re ? FireEventType.Reignited : FireEventType.Ignited, node, _intensity[node]);
        }

        /// <summary>Moves a node (a burning object being carried). Its heat links stay those of <see cref="Build"/>.</summary>
        public void SetNodePosition(int node, Vector3 position)
        {
            if ((uint)node < (uint)_nodeCount) _pos[node] = position;
        }

        public void SetDoorOpen(int door, float open01)
        {
            if ((uint)door >= (uint)_doorCount) return;
            float prev = _doorOpen[door];
            open01 = Mathf.Clamp01(open01);
            _doorOpen[door] = open01;
            if (prev < 0.05f && open01 > 0.2f)
            {
                CheckBackdraft(_doorA[door]);
                CheckBackdraft(_doorB[door]);
            }
        }

        public float DoorOpen(int door) => (uint)door < (uint)_doorCount ? _doorOpen[door] : 0f;

        /// <summary>Hot side temperature felt on the door (for the "feel the door" check).</summary>
        public float DoorHotSideTemp(int door)
        {
            if ((uint)door >= (uint)_doorCount) return AmbientTemp;
            float a = _doorA[door] >= 0 ? _upperTemp[_doorA[door]] : AmbientTemp;
            float b = _doorB[door] >= 0 ? _upperTemp[_doorB[door]] : AmbientTemp;
            return Mathf.Max(a, b);
        }

        /// <summary>True when opening this door now would cause a backdraft.</summary>
        public bool BackdraftRisk(int door)
        {
            if ((uint)door >= (uint)_doorCount) return false;
            return RoomBackdraftRisk(_doorA[door]) || RoomBackdraftRisk(_doorB[door]);
        }

        public void SetCircuitLive(int circuit, bool live)
        {
            if ((uint)circuit < (uint)_circuitLive.Length) _circuitLive[circuit] = live;
        }

        public bool CircuitLive(int circuit) => circuit < 0 || circuit >= _circuitLive.Length || _circuitLive[circuit];

        public void SetGasFlowing(int line, bool flowing)
        {
            if ((uint)line >= (uint)_gasFlowing.Length) return;
            _gasFlowing[line] = flowing;
            if (flowing) return;
            for (int i = 0; i < _nodeCount; i++)
            {
                if (_gasLine[i] != line) continue;
                _gasCloudTimer[i] = 0f;
                if (_fuelMass[i] > 0.2f) _fuelMass[i] = 0.2f; // only what is left in the pipe
            }
        }

        public bool GasFlowing(int line) => line < 0 || line >= _gasFlowing.Length || _gasFlowing[line];

        /// <summary>
        /// Applies an extinguishing agent to a node. amountKg = agent discharged onto it this step.
        /// aimQuality 0..1 (1 = aimed at the base, sweeping, at a safe distance - computed by the
        /// extinguisher's PASS detectors in FS-T1/FS-T3).
        /// </summary>
        public AgentOutcome ApplyAgent(int node, ExtinguishingAgent agent, float amountKg, float aimQuality)
        {
            if ((uint)node >= (uint)_nodeCount || amountKg <= 0f) return AgentOutcome.Ineffective;
            Stats.AddAgent(agent, amountKg);
            var st = _state[node];
            float cooling = ExtinguishRules.Cooling(agent);

            if (st != NodeState.Burning)
            {
                // cooling a hot extinguished/unlit fuel bed (prevents re-ignition)
                if (st != NodeState.BurntOut) _temp[node] = Mathf.Max(AmbientTemp, _temp[node] - cooling * amountKg * TempDropPerKg);
                return AgentOutcome.Ineffective;
            }

            var fp = _fuel[node];
            var eff = ExtinguishRules.Evaluate(agent, fp.fireClass, CircuitLive(_circuit[node]), GasFlowing(_gasLine[node]), fp.smotherable);
            switch (eff.Outcome)
            {
                case AgentOutcome.Effective:
                case AgentOutcome.Weak:
                case AgentOutcome.GasHazard:
                {
                    float size = 0.5f + 0.5f * Mathf.Clamp01(_fuelMass0[node] / 20f);
                    float knock = eff.Strength * amountKg * Mathf.Clamp01(aimQuality) * KnockdownPerKg / size;
                    _intensity[node] -= knock;
                    _temp[node] = Mathf.Max(AmbientTemp, _temp[node] - cooling * amountKg * TempDropPerKg * Mathf.Max(0.3f, aimQuality));
                    if (_intensity[node] <= 0.02f)
                    {
                        Extinguish(node);
                        if (eff.Outcome == AgentOutcome.GasHazard)
                        {
                            _gasCloudTimer[node] = GasCloudDelay;
                            Stats.Hazards++;
                            Raise(FireEventType.GasHazard, node, 1f, force: true);
                        }
                    }
                    else if (eff.Outcome == AgentOutcome.GasHazard)
                    {
                        if (RaiseThrottled(FireEventType.GasHazard, node, 0.5f)) Stats.Hazards++;
                    }
                    break;
                }
                case AgentOutcome.FlareUp:
                {
                    _intensity[node] = Mathf.Min(1f, _intensity[node] + 0.12f * eff.Strength * amountKg + 0.05f * eff.Strength);
                    if (RaiseThrottled(FireEventType.FlareUp, node, eff.Strength))
                    {
                        Stats.FlareUps++;
                        _intensity[node] = Mathf.Min(1f, _intensity[node] + 0.3f * eff.Strength);
                        HeatBurst(node, 140f * eff.Strength);
                    }
                    break;
                }
                case AgentOutcome.ElectricalHazard:
                    if (RaiseThrottled(FireEventType.ElectricalHazard, node, 1f)) Stats.Hazards++;
                    break;
            }
            if (_intensity[node] > Stats.PeakIntensity) Stats.PeakIntensity = _intensity[node];
            return eff.Outcome;
        }

        /// <summary>Places or removes a fire blanket. Returns the outcome of placing it.</summary>
        public AgentOutcome SetSmothered(int node, bool smothered)
        {
            if ((uint)node >= (uint)_nodeCount) return AgentOutcome.Ineffective;
            if (!smothered)
            {
                _smothered[node] = false;
                return AgentOutcome.Ineffective;
            }
            var fp = _fuel[node];
            var eff = ExtinguishRules.Evaluate(ExtinguishingAgent.FireBlanket, fp.fireClass, CircuitLive(_circuit[node]), GasFlowing(_gasLine[node]), fp.smotherable);
            if (eff.Outcome == AgentOutcome.Ineffective) return eff.Outcome;
            Stats.AddAgent(ExtinguishingAgent.FireBlanket, 1f);
            _smothered[node] = true;
            Raise(FireEventType.Smothered, node, eff.Strength, force: true);
            return eff.Outcome;
        }

        public bool IsSmothered(int node) => (uint)node < (uint)_nodeCount && _smothered[node];

        // =====================================================================
        // Tick
        // =====================================================================

        public void Tick(float dt)
        {
            if (!_built) Build();
            Time += dt;
            UpdateRoomVentFactors();

            int burning = 0;
            float total = 0f;

            for (int i = 0; i < _nodeCount; i++)
            {
                switch (_state[i])
                {
                    case NodeState.Burning:
                        TickBurning(i, dt);
                        if (_state[i] == NodeState.Burning) { burning++; total += _intensity[i]; }
                        break;
                    case NodeState.Unlit:
                    case NodeState.Extinguished:
                        TickIdle(i, dt);
                        break;
                }
            }

            TickRooms(dt);

            if (BurningCount > 0 && burning == 0) Stats.LastExtinguishTime = Time;
            BurningCount = burning;
            TotalIntensity = total;
        }

        void TickBurning(int i, float dt)
        {
            var fp = _fuel[i];
            int r = _room[i];
            float oxygen = r >= 0 ? _oxygen[r] : 1f;
            float cap = _smothered[i] ? 0f : SmoothStep(0.35f, 0.75f, oxygen);
            bool waiting = _held[i] && !_smothered[i] && _fuelMass[i] <= _fuelMass0[i] * HeldFuel;
            if (waiting) cap = HeldIntensity; // small, steady, whatever the oxygen: it waits to be put out
            bool gasFed = _gasLine[i] >= 0 && GasFlowing(_gasLine[i]);

            float I = _intensity[i];
            if (I < cap) I += (cap - I) * fp.growthRate * dt * 3f * (0.35f + I);
            else I -= (I - cap) * (_smothered[i] ? 0.6f : 0.25f) * dt;
            _intensity[i] = I;
            if (I > Stats.PeakIntensity) Stats.PeakIntensity = I;

            if (!gasFed && !waiting)
            {
                _fuelMass[i] -= fp.burnRate * I * dt;
                if (_fuelMass[i] <= 0f)
                {
                    _fuelMass[i] = 0f;
                    _state[i] = NodeState.BurntOut;
                    _intensity[i] = 0f;
                    Raise(FireEventType.BurntOut, i, 0f, force: true);
                    return;
                }
            }

            float target = AmbientTemp + 880f * I;
            float rate = _temp[i] < target ? BurnHeatUpRate : BedCoolRate;
            _temp[i] += (target - _temp[i]) * rate * dt;
            _burnTime[i] += dt;

            if (I <= 0.02f)
            {
                if (_smothered[i]) Raise(FireEventType.Extinguished, i, 0f, force: true);
                Extinguish(i, raise: !_smothered[i]);
                return;
            }

            if (waiting) return; // no more heat for the room or the furniture around it, no more smoke

            float heat = I * fp.heatOutput;
            if (r >= 0)
            {
                float vol = _floorArea[r] * _ceiling[r];
                _upperTemp[r] += heat * RoomHeatGain / vol * dt;
                _oxygen[r] = Mathf.Max(0f, _oxygen[r] - heat * OxygenUse / vol * dt);
                _smokeVolume[r] += fp.smokeYield * I * dt;
                _soot[r] += fp.sootYield * I * dt;
            }

            int b = i * MaxNeighbours;
            for (int k = 0; k < _nbrCount[i]; k++)
            {
                int j = _nbrIndex[b + k];
                var sj = _state[j];
                if (sj == NodeState.Burning || sj == NodeState.BurntOut) continue;
                if (_held[i] && !_held[j]) continue; // the exercise's fire does not take the furniture around it
                float coupling = RoomCoupling(r, _room[j]);
                _temp[j] += HeatTransfer * heat * _nbrWeight[b + k] * coupling * dt;
            }
        }

        void TickIdle(int i, float dt)
        {
            int r = _room[i];
            float local = AmbientTemp + (r >= 0 ? (_upperTemp[r] - AmbientTemp) * 0.35f : 0f);
            bool extinguished = _state[i] == NodeState.Extinguished;

            // Live electrical equipment keeps arcing after being knocked down.
            if (extinguished && _fuel[i].fireClass == FireClass.C_Electrical && CircuitLive(_circuit[i]))
                _temp[i] += ArcHeating * dt;

            float coolRate = extinguished ? BedCoolRate : NodeCooling;
            if (_temp[i] > local) _temp[i] += (local - _temp[i]) * coolRate * dt;

            // Gas still flowing after the flame was blown out: explosive re-ignition.
            if (_gasCloudTimer[i] > 0f)
            {
                _gasCloudTimer[i] -= dt;
                if (_gasCloudTimer[i] <= 0f && GasFlowing(_gasLine[i]))
                {
                    Ignite(i, 1f);
                    Stats.FlareUps++;
                    Raise(FireEventType.FlareUp, i, 1f, force: true);
                    HeatBurst(i, 200f);
                }
                return;
            }

            if (_smothered[i] || _fuelMass[i] <= 0f) return;
            float oxygen = r >= 0 ? _oxygen[r] : 1f;
            if (oxygen < 0.4f || _temp[i] < _fuel[i].ignitionTemp)
            {
                _reigniteTimer[i] = 0f;
                return;
            }
            if (extinguished)
            {
                _reigniteTimer[i] += dt;
                if (_reigniteTimer[i] < ReigniteDelay) return;
            }
            Ignite(i);
        }

        void TickRooms(float dt)
        {
            for (int r = 0; r < _roomCount; r++)
            {
                _oxygen[r] += (1f - _oxygen[r]) * _ventFactor[r] * dt;
                if (_oxygen[r] > 1f) _oxygen[r] = 1f;
                _upperTemp[r] += (AmbientTemp - _upperTemp[r]) * (RoomHeatLoss + _ventFactor[r] * 0.5f) * dt;
                float leak = SmokeLeak * dt;
                _smokeVolume[r] -= _smokeVolume[r] * leak;
                _soot[r] -= _soot[r] * leak;
                float maxVol = _floorArea[r] * _ceiling[r];
                if (_smokeVolume[r] > maxVol) _smokeVolume[r] = maxVol;
            }

            // Smoke and heat flow through open doors (layer below the door head spills out).
            for (int d = 0; d < _doorCount; d++)
            {
                float open = Mathf.Max(_doorOpen[d], 0.01f); // gaps under/around a closed door
                VentThroughDoor(d, _doorA[d], _doorB[d], open, dt);
                VentThroughDoor(d, _doorB[d], _doorA[d], open, dt);
            }
        }

        void VentThroughDoor(int d, int from, int to, float open, float dt)
        {
            if (from < 0) return;
            float bottom = SmokeModel.LayerBottom(_ceiling[from], _smokeVolume[from], _floorArea[from]);
            float below = _doorHead[d] - bottom;
            if (below <= 0f || _smokeVolume[from] <= 0f) return;
            float flow = SmokeVentRate * _doorWidth[d] * open * below * dt;
            if (flow > _smokeVolume[from] * 0.5f) flow = _smokeVolume[from] * 0.5f;
            float frac = flow / _smokeVolume[from];
            float soot = _soot[from] * frac;
            _smokeVolume[from] -= flow;
            _soot[from] -= soot;
            if (to >= 0)
            {
                _smokeVolume[to] += flow;
                _soot[to] += soot;
                float mix = Mathf.Clamp01(flow / (_floorArea[to] * _ceiling[to]));
                _upperTemp[to] += (_upperTemp[from] - _upperTemp[to]) * mix;
            }
        }

        void UpdateRoomVentFactors()
        {
            for (int r = 0; r < _roomCount; r++) _ventFactor[r] = RoomLeakVent;
            for (int d = 0; d < _doorCount; d++)
            {
                float v = DoorVent * _doorOpen[d];
                if (_doorA[d] >= 0) _ventFactor[_doorA[d]] += v;
                if (_doorB[d] >= 0) _ventFactor[_doorB[d]] += v;
            }
        }

        float RoomCoupling(int a, int b)
        {
            if (a == b) return 1f;
            float best = 0f;
            for (int d = 0; d < _doorCount; d++)
            {
                if ((_doorA[d] == a && _doorB[d] == b) || (_doorA[d] == b && _doorB[d] == a))
                    if (_doorOpen[d] > best) best = _doorOpen[d];
            }
            return WallLeak + (1f - WallLeak) * best;
        }

        bool RoomBackdraftRisk(int r)
        {
            if (r < 0) return false;
            return _oxygen[r] < 0.5f && _upperTemp[r] > 150f && RoomDensity(r) > 0.4f;
        }

        void CheckBackdraft(int r)
        {
            if (!RoomBackdraftRisk(r)) return;
            Stats.Backdrafts++;
            _oxygen[r] = 1f;
            int any = -1;
            for (int i = 0; i < _nodeCount; i++)
            {
                if (_room[i] != r || _fuelMass[i] <= 0f || _state[i] == NodeState.BurntOut) continue;
                if (_state[i] != NodeState.Burning) Ignite(i, 1f);
                _intensity[i] = 1f;
                any = i;
            }
            var e = new FireEvent { Type = FireEventType.Backdraft, Node = any, Room = r, Value = 1f, Time = Time };
            Event?.Invoke(e);
        }

        void HeatBurst(int node, float degrees)
        {
            int b = node * MaxNeighbours;
            int r = _room[node];
            for (int k = 0; k < _nbrCount[node]; k++)
            {
                int j = _nbrIndex[b + k];
                if (_state[j] == NodeState.BurntOut) continue;
                _temp[j] += degrees * _nbrWeight[b + k] * RoomCoupling(r, _room[j]);
            }
            if (r >= 0) _upperTemp[r] += degrees * 0.2f;
        }

        void Extinguish(int i, bool raise = true)
        {
            _state[i] = NodeState.Extinguished;
            _intensity[i] = 0f;
            _reigniteTimer[i] = 0f;
            if (raise) Raise(FireEventType.Extinguished, i, 0f, force: true);
        }

        bool RaiseThrottled(FireEventType type, int node, float value)
        {
            if (Time - _lastEventTime[node] < EventCooldown) return false;
            Raise(type, node, value, force: true);
            return true;
        }

        // 'force' documents intent at call sites (throttled events go through RaiseThrottled).
        void Raise(FireEventType type, int node, float value, bool force = false)
        {
            _ = force;
            _lastEventTime[node] = Time;
            var e = new FireEvent { Type = type, Node = node, Room = _room[node], Value = value, Time = Time };
            Event?.Invoke(e);
        }

        static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // =====================================================================
        // Read API
        // =====================================================================

        public NodeState State(int i) => _state[i];
        public float Intensity(int i) => _intensity[i];
        public float Temperature(int i) => _temp[i];
        public Vector3 Position(int i) => _pos[i];
        public float FuelRemaining(int i) => _fuelMass[i];
        public float FuelFraction(int i) => _fuelMass0[i] > 0f ? _fuelMass[i] / _fuelMass0[i] : 0f;
        public float BurnTime(int i) => _burnTime[i];
        public int RoomOf(int i) => _room[i];
        public int CircuitOf(int i) => _circuit[i];
        public int GasLineOf(int i) => _gasLine[i];
        public FuelParams Fuel(int i) => _fuel[i];

        public float RoomOxygen(int r) => _oxygen[r];
        public float RoomUpperTemp(int r) => _upperTemp[r];
        public float RoomCeiling(int r) => _ceiling[r];
        public float RoomFloorArea(int r) => _floorArea[r];
        public float RoomSmokeVolume(int r) => _smokeVolume[r];
        public float RoomLayerBottom(int r) => SmokeModel.LayerBottom(_ceiling[r], _smokeVolume[r], _floorArea[r]);
        public float RoomLayerDepth(int r) => _ceiling[r] - RoomLayerBottom(r);
        public float RoomDensity(int r)
        {
            if (r < 0) return 0f;
            float vol = _floorArea[r] * _ceiling[r];
            return Mathf.Clamp01(_soot[r] / vol * DensityScale);
        }
    }
}
