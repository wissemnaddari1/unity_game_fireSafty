using System;
using System.Collections.Generic;
using Project.Core;
using Project.Fire;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.AI;

namespace Project.FS.Environment
{
    /// <summary>
    /// A place on the evacuation route where part of the burning ceiling comes down in front of the player and blocks the
    /// passage. The pieces have to be carried out of the way by hand; until then nobody gets through.
    /// <list type="bullet">
    /// <item>Armed by the scenario; falls once the level has got far enough (steps done, or some time into the level) and the
    /// player comes near, never on somebody: it waits until the place is empty.</item>
    /// <item>One spot on the way (door to the corridor) and one at a final exit per run, whichever the player walks up to
    /// first, so every route has its obstacle and no run has more than two.</item>
    /// <item>Colleagues who reach it stop and wait for help. After <see cref="PatienceSeconds"/> the passage is carved out
    /// of the NavMesh and they look for another way out.</item>
    /// </list>
    /// </summary>
    public sealed class DebrisSpot : MonoBehaviour, ITickable
    {
        public enum Kind { Route, Exit }
        public enum Phase { Idle, Armed, Warning, Falling, Blocking, Cleared }

        [Serializable]
        public struct Arming
        {
            [Tooltip("Scenario id (F1, F2, F3).")] public string scenario;
            [Tooltip("Mandatory steps done before it may fall.")] public int afterSteps;
            [Tooltip("Or this long into the level, whatever has been done (a trainee who just walks out).")] public float orAfterSeconds;
        }

        [SerializeField] Kind kind;
        [SerializeField] Arming[] arming = Array.Empty<Arming>();
        [Tooltip("Blocked volume on the floor: width (local X), height, depth (local Z).")]
        [SerializeField] Vector3 zone = new Vector3(1.5f, 2f, 0.9f);
        [SerializeField] float triggerDistance = 5f;
        [SerializeField] DebrisPiece[] pieces = Array.Empty<DebrisPiece>();
        [SerializeField] NavMeshObstacle blocker;
        [SerializeField] ParticleSystem dust;
        [SerializeField] AudioSource audioSource;
        [SerializeField] AudioClip creakClip, crashClip;

        public const float WarningSeconds = 1.2f, PatienceSeconds = 20f, ExtraSeconds = 45f;

        static readonly List<DebrisSpot> s_All = new List<DebrisSpot>();
        static readonly int[] s_FellOf = new int[2];
        static readonly Collider[] s_Hits = new Collider[48];

        public static IReadOnlyList<DebrisSpot> All => s_All;
        /// <summary>Mandatory steps done so far (written by the scenario runner).</summary>
        public static int StepsDone { get; set; }
        /// <summary>Changes each time a passage closes or opens (walkers plan a new path).</summary>
        public static int Version { get; private set; }

        public static event Action<DebrisSpot> Fell;
        public static event Action<DebrisSpot> Cleared;

        public Kind Type => kind;
        public Phase State { get; private set; } = Phase.Idle;
        public int AfterSteps { get; private set; }
        public float OrAfterSeconds { get; private set; }
        public IReadOnlyList<DebrisPiece> Pieces => pieces;
        /// <summary>Pieces still lying in the passage.</summary>
        public int Remaining { get; private set; }
        public Vector3 Zone => zone;
        public bool IsBlocking => State == Phase.Blocking;
        /// <summary>People have given up waiting here: the NavMesh leads them round it.</summary>
        public bool GivenUp => blocker != null && blocker.enabled;

        /// <summary>Passages that came down in this run (each one gives the level some more time).</summary>
        public static int FellCount => s_FellOf[0] + s_FellOf[1];
        public static bool AnyGivenUp
        {
            get { foreach (var s in s_All) if (s.GivenUp) return true; return false; }
        }

        /// <summary>Seconds this spot has been waiting for the player.</summary>
        public float ArmedFor => _armed;

        float _time, _armed, _clear, _nextCreak;
        int _pieceMask, _peopleMask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            s_All.Clear();
            s_FellOf[0] = s_FellOf[1] = 0;
            StepsDone = 0; Version = 0;
            Fell = null; Cleared = null;
        }

        void Awake()
        {
            _pieceMask = 1 << Mathf.Max(0, LayerMask.NameToLayer("Interactable"));
            int npc = LayerMask.NameToLayer("NPC");
            _peopleMask = npc >= 0 ? 1 << npc : 0;
            if (blocker != null) { blocker.carving = true; blocker.carveOnlyStationary = false; blocker.enabled = false; }
        }

        void OnEnable() { s_All.Add(this); TickHub.Register(this); }
        void OnDisable() { s_All.Remove(this); TickHub.Unregister(this); }

        // ------------------------------------------------------------------ scenario

        /// <summary>A level starts: arms the spots it uses.</summary>
        public static void ArmAll(string scenario)
        {
            s_FellOf[0] = s_FellOf[1] = 0;
            StepsDone = 0;
            foreach (var s in s_All)
            {
                if (s.State != Phase.Idle && s.State != Phase.Armed) continue;
                s.State = Phase.Idle;
                s._armed = 0f;
                foreach (var a in s.arming)
                    if (a.scenario == scenario) { s.State = Phase.Armed; s.AfterSteps = a.afterSteps; s.OrAfterSeconds = a.orAfterSeconds; }
            }
        }

        /// <summary>Nothing falls any more (level over, demo).</summary>
        public static void DisarmAll()
        {
            foreach (var s in s_All) if (s.State == Phase.Armed || s.State == Phase.Warning) s.State = Phase.Idle;
        }

        // ------------------------------------------------------------------ 10 Hz

        public void Tick(float dt)
        {
            _time += dt;
            switch (State)
            {
                case Phase.Armed:
                    _armed += dt;
                    if (s_FellOf[(int)kind] > 0 || (StepsDone < AfterSteps && _armed < OrAfterSeconds) || AnotherInHand()) return;
                    if (PlayerComes()) { State = Phase.Warning; _time = 0f; _nextCreak = 0f; s_FellOf[(int)kind]++; }
                    break;
                case Phase.Warning:
                    if (_time >= _nextCreak) { _nextCreak = _time + 0.5f; Creak(); }
                    if (_time >= WarningSeconds && !Occupied()) LetGo();
                    break;
                case Phase.Falling:
                    if (_time >= 0f) Block();
                    break;
                case Phase.Blocking:
                    Remaining = CountInZone();
                    _clear = Remaining == 0 ? _clear + dt : 0f;
                    if (_clear >= 0.3f) { Open(); return; }
                    if (blocker != null && !blocker.enabled && _time > PatienceSeconds) { blocker.enabled = true; Version++; }
                    break;
            }
        }

        /// <summary>One at a time: nothing else comes down while the player still has a passage to clear.</summary>
        bool AnotherInHand()
        {
            foreach (var s in s_All)
                if (s != this && (s.State == Phase.Warning || s.State == Phase.Falling || s.State == Phase.Blocking && !s.GivenUp)) return true;
            return false;
        }

        /// <summary>The player is inside, close, and has it in view (or is right by it).</summary>
        bool PlayerComes()
        {
            var body = PlayerLocator.Body;
            var head = PlayerLocator.Head;
            if (body == null || head == null) return false;
            var dir = BuildingDirectory.Instance;
            if (dir != null && dir.IsOutside(body.position)) return false;
            Vector3 to = transform.position - body.position; to.y = 0f;
            float d = to.magnitude;
            if (d > triggerDistance || Inside(body.position, 0.7f)) return false;
            Vector3 f = head.forward; f.y = 0f;
            return d < 1.6f || Vector3.Angle(f, to) < 65f; // in front of the player, not behind the back
        }

        void Creak()
        {
            if (audioSource != null && creakClip != null) { audioSource.pitch = UnityEngine.Random.Range(0.55f, 0.75f); audioSource.PlayOneShot(creakClip, 0.9f); }
            if (dust != null) dust.Emit(8);
        }

        /// <summary>Somebody stands where it would land.</summary>
        bool Occupied()
        {
            var body = PlayerLocator.Body;
            if (body != null && Inside(body.position, 0.7f)) return true;
            if (_peopleMask == 0) return false;
            Vector3 half = new Vector3(zone.x * 0.5f + 0.3f, zone.y * 0.5f, zone.z * 0.5f + 0.3f);
            return Physics.CheckBox(transform.position + Vector3.up * (half.y + 0.05f), half, transform.rotation, _peopleMask, QueryTriggerInteraction.Collide);
        }

        bool Inside(Vector3 world, float margin)
        {
            Vector3 l = transform.InverseTransformPoint(world);
            return Mathf.Abs(l.x) < zone.x * 0.5f + margin && Mathf.Abs(l.z) < zone.z * 0.5f + margin && Mathf.Abs(l.y) < 2.5f;
        }

        void LetGo()
        {
            State = Phase.Falling;
            float last = 0f;
            foreach (var p in pieces) if (p != null) last = Mathf.Max(last, p.Fall());
            _time = -last - 0.05f;
            Remaining = pieces.Length;
            if (dust != null) dust.Emit(25);
        }

        void Block()
        {
            State = Phase.Blocking;
            _time = 0f; _clear = 0f;
            Physics.SyncTransforms();
            Remaining = CountInZone();
            if (dust != null) dust.Emit(45);
            if (audioSource != null && crashClip != null) { audioSource.pitch = 0.8f; audioSource.PlayOneShot(crashClip); }
            Shake();
            Version++;
            DecisionLog.Shared.Add("OBSTACLE_FELL", name, DecisionSeverity.Info, "Building");
            Fell?.Invoke(this);
        }

        void Shake()
        {
            var body = PlayerLocator.Body;
            if (body == null) return;
            float k = Mathf.Clamp01(1.2f - (body.position - transform.position).magnitude / 8f);
            if (k <= 0f) return;
            if (PlayerLocator.IsVR) { foreach (var h in VRHand.Both) if (h != null) h.Haptic(0.7f * k, 0.25f); }
            else if (DesktopInteractor.Active != null) DesktopInteractor.Active.SendHaptic(0.7f * k, 0.25f);
        }

        void Open()
        {
            State = Phase.Cleared;
            if (blocker != null) blocker.enabled = false;
            Version++;
            DecisionLog.Shared.Add("OBSTACLE_CLEARED", name, DecisionSeverity.Good, "Building");
            EquipmentEvents.Raise("OBSTACLE_CLEARED", name, transform.position);
            Cleared?.Invoke(this);
        }

        /// <summary>A piece was pulled out of the pile: what it carried slides down and settles.</summary>
        public void Loosen(DebrisPiece taken)
        {
            foreach (var p in pieces) if (p != null && p != taken) p.Settle();
        }

        /// <summary>Pieces lying in the passage (a piece in somebody's hand is on its way out).</summary>
        int CountInZone()
        {
            Vector3 half = new Vector3(zone.x * 0.45f, zone.y * 0.5f, zone.z * 0.42f);
            int n = Physics.OverlapBoxNonAlloc(transform.position + Vector3.up * half.y, half, s_Hits, transform.rotation, _pieceMask, QueryTriggerInteraction.Ignore);
            int count = 0;
            foreach (var p in pieces)
            {
                if (p == null || p.IsHeld) continue;
                for (int i = 0; i < n; i++)
                    if (s_Hits[i] != null && s_Hits[i].transform.IsChildOf(p.transform)) { count++; break; }
            }
            return count;
        }

        // ------------------------------------------------------------------ queries

        /// <summary>The blocked passage nearest to a point (HUD).</summary>
        public static DebrisSpot NearestBlocking(Vector3 p, float range)
        {
            DebrisSpot best = null;
            float bd = range * range;
            foreach (var s in s_All)
            {
                if (s.State != Phase.Blocking) continue;
                float d = (s.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        /// <summary>
        /// The obstacle somebody walking from <paramref name="from"/> towards <paramref name="toward"/> runs into within
        /// <paramref name="lookAhead"/> metres, while it is worth waiting there; null = the way is free.
        /// </summary>
        public static DebrisSpot InTheWay(Vector3 from, Vector3 toward, float lookAhead)
        {
            Vector3 dir = toward - from; dir.y = 0f;
            float len = dir.magnitude;
            if (len < 0.01f) return null;
            Vector3 to = from + dir / len * Mathf.Min(len, lookAhead);
            foreach (var s in s_All)
            {
                if (s.State != Phase.Warning && s.State != Phase.Falling && s.State != Phase.Blocking || s.GivenUp) continue;
                if (s.Crosses(from, to)) return s;
            }
            return null;
        }

        bool Crosses(Vector3 a, Vector3 b)
        {
            Vector3 p = transform.InverseTransformPoint(a), q = transform.InverseTransformPoint(b);
            if (Mathf.Abs(p.y) > 2.5f) return false;
            float hx = zone.x * 0.5f + 0.4f, hz = zone.z * 0.5f + 0.4f;
            Vector3 d = q - p;
            if (Mathf.Abs(p.x) < hx && Mathf.Abs(p.z) < hz) return -(p.x * d.x + p.z * d.z) > 0f; // already at it: only going further in counts
            float t0 = 0f, t1 = 1f;
            return Clip(p.x, d.x, hx, ref t0, ref t1) && Clip(p.z, d.z, hz, ref t0, ref t1);
        }

        static bool Clip(float p, float d, float h, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 1e-5f) return Mathf.Abs(p) <= h;
            float a = (-h - p) / d, b = (h - p) / d;
            if (a > b) (a, b) = (b, a);
            t0 = Mathf.Max(t0, a); t1 = Mathf.Min(t1, b);
            return t0 <= t1;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.4f, 0f, 0.8f);
            Gizmos.DrawWireCube(Vector3.up * zone.y * 0.5f, zone);
        }
    }
}
