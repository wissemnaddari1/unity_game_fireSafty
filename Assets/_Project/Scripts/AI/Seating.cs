using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace Project.AI
{
    /// <summary>
    /// Sitting on a <see cref="SeatAnchor"/>: faces the anchor's forward, pelvis held on the seat (per-character
    /// pelvis height above the seat surface), feet planted on the floor and hands on the keyboard (built-in humanoid
    /// IK through CharacterAnimator). Sit-down: agent to the StandAnchor, short walk to the chair side, turn, sit-down
    /// clip. Stand-up: stand-up clip, step out to the side, walk to the StandAnchor, NavMesh agent handed back there
    /// (never from inside the chair or desk).
    /// </summary>
    [RequireComponent(typeof(CharacterAnimator))]
    public sealed class Seating : MonoBehaviour
    {
        enum Phase { None, Moving, Seated }

        /// <summary>Hip joint height above the seat surface for a 0.95 m standing hip height; scaled per character.</summary>
        const float PelvisAboveSeat = 0.10f;

        CharacterAnimator _anim;
        UnityEngine.AI.NavMeshAgent _agent;
        Transform _hips, _legL, _legR;
        float _pelvisOffset;
        Phase _phase;
        bool _working;
        float _floorY;

        public SeatAnchor Seat { get; private set; }
        public bool IsSeated => _phase == Phase.Seated && Seat != null;
        /// <summary>Sitting down / standing up: the seat drives the body, nobody else should move it.</summary>
        public bool Busy => _phase == Phase.Moving;
        public float PelvisOffset => _pelvisOffset;
        public Vector3 PelvisTarget => Seat != null ? Seat.transform.position + Vector3.up * _pelvisOffset : transform.position;
        public Transform Hips => _hips;
        /// <summary>Pelvis point: midway between the hip joints (the humanoid Hips bone is not always at the pelvis).</summary>
        public Vector3 PelvisPoint => _legL != null && _legR != null ? (_legL.position + _legR.position) * 0.5f : transform.position;
        float Pelvis => PelvisPoint.y;

        void Awake()
        {
            _anim = GetComponent<CharacterAnimator>();
            _agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            var a = GetComponent<Animator>();
            _hips = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Hips) : null;
            _legL = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.LeftUpperLeg) : null;
            _legR = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.RightUpperLeg) : null;
            // Bind pose (not yet animated): standing hip-joint height gives the character's proportions.
            float hipHeight = _legL != null ? Mathf.Max(0.5f, Pelvis - transform.position.y) : 0.95f;
            _pelvisOffset = PelvisOffsetFor(hipHeight);
        }

        /// <summary>Hip joint height above the seat surface for a character of this standing hip height.</summary>
        public static float PelvisOffsetFor(float standingHipHeight) => PelvisAboveSeat * Mathf.Max(0.5f, standingHipHeight) / 0.95f;

        /// <summary>Already seated (scenario start): no transition.</summary>
        public void SnapSeated(SeatAnchor seat, bool working)
        {
            if (seat == null) return;
            Take(seat);
            _working = working;
            var f = Flat(seat.transform.forward);
            transform.SetPositionAndRotation(new Vector3(seat.transform.position.x, _floorY, seat.transform.position.z), Quaternion.LookRotation(f));
            _anim.SnapTo(CharAction.Sit);
            _phase = Phase.Seated;
            ApplyLimbs();
        }

        /// <summary>Leave the seat without animation (scenario teleport, victim).</summary>
        public void Release()
        {
            if (Seat != null && Seat.Occupant == this) Seat.Occupant = null;
            Seat = null;
            _phase = Phase.None;
            _hasLast = false;
            _anim.PlantFeet(null);
            _anim.SetHandTargets(null, null);
        }

        public IEnumerator SitDown(SeatAnchor seat, NavMeshAgent agent, float walkSpeed)
        {
            if (seat == null) yield break;
            _phase = Phase.Moving;
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = false;
                agent.SetDestination(seat.Stand.position);
                float t = 0f;
                while (t < 20f && (agent.pathPending || agent.remainingDistance > 0.15f))
                {
                    _anim.SetSpeed(agent.velocity.magnitude);
                    t += Time.deltaTime;
                    yield return null;
                }
                agent.enabled = false;
            }
            Take(seat);
            yield return WalkTo(seat.Side.position, walkSpeed * 0.7f);
            // Turn the back to the chair, then sit while sliding onto the seat.
            var f = Flat(seat.transform.forward);
            yield return TurnTo(f, 0.35f);
            _anim.SetAction(CharAction.SitDown);
            Vector3 from = transform.position, to = new Vector3(seat.transform.position.x, _floorY, seat.transform.position.z);
            float dur = Mathf.Max(0.6f, ClipLength(CharAction.SitDown));
            for (float t = 0f; t < dur; t += Time.deltaTime)
            {
                transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / (dur * 0.6f))));
                yield return null;
            }
            transform.position = to;
            _anim.SetAction(CharAction.Sit);
            _working = true;
            _phase = Phase.Seated;
            ApplyLimbs();
        }

        public IEnumerator StandUp(float walkSpeed)
        {
            var seat = Seat;
            if (seat == null) yield break;
            _phase = Phase.Moving;
            _working = false;
            _anim.SetHandTargets(null, null);
            _anim.PlantFeet(null);
            _anim.SetAction(CharAction.StandUp);
            float dur = Mathf.Max(0.6f, ClipLength(CharAction.StandUp));
            Vector3 from = transform.position;
            Vector3 side = new Vector3(seat.Side.position.x, _floorY, seat.Side.position.z);
            for (float t = 0f; t < dur; t += Time.deltaTime)
            {
                // Rising, then a half step out to the side of the chair (clear of the desk and the chair).
                float k = Mathf.Clamp01((t / dur - 0.55f) / 0.45f);
                transform.position = Vector3.Lerp(from, side, Mathf.SmoothStep(0f, 1f, k));
                yield return null;
            }
            _anim.SetAction(CharAction.None);
            yield return WalkTo(seat.Stand.position, walkSpeed * 0.7f);
            if (seat.Occupant == this) seat.Occupant = null;
            Seat = null;
            _phase = Phase.None;
        }

        void Take(SeatAnchor seat)
        {
            _hasLast = false;
            if (Seat != null && Seat != seat && Seat.Occupant == this) Seat.Occupant = null;
            Seat = seat;
            seat.Occupant = this;
            _floorY = seat.Stand != null ? seat.Stand.position.y : transform.position.y;
        }

        IEnumerator WalkTo(Vector3 target, float speed)
        {
            target.y = _floorY;
            Vector3 d = target - transform.position; d.y = 0f;
            if (d.sqrMagnitude < 0.0004f) yield break;
            yield return TurnTo(d.normalized, 0.25f);
            while (true)
            {
                d = target - transform.position; d.y = 0f;
                float step = speed * Time.deltaTime;
                if (d.magnitude <= step) { transform.position = target; break; }
                transform.position += d.normalized * step;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 540f * Time.deltaTime);
                _anim.SetSpeed(speed);
                yield return null;
            }
            _anim.SetSpeed(0f);
        }

        IEnumerator TurnTo(Vector3 dir, float seconds)
        {
            Quaternion a = transform.rotation, b = Quaternion.LookRotation(dir);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                transform.rotation = Quaternion.Slerp(a, b, t / seconds);
                yield return null;
            }
            transform.rotation = b;
        }

        float ClipLength(CharAction action)
        {
            var a = _anim.Animator;
            if (a == null || a.runtimeAnimatorController == null) return 1f;
            string key = action == CharAction.SitDown ? "Sitting_Enter" : action == CharAction.StandUp ? "Sitting_Exit" : action.ToString();
            foreach (var c in a.runtimeAnimatorController.animationClips)
                if (c != null && c.name == key) return c.length;
            return 1f;
        }

        void ApplyLimbs()
        {
            _anim.PlantFeet(_floorY);
            if (_working && Seat != null && Seat.HandLeft != null && Seat.HandRight != null)
                _anim.SetHandTargets(Seat.HandLeft.position, Seat.HandRight.position);
            else _anim.SetHandTargets(null, null);
        }

        void LateUpdate()
        {
            if (_phase != Phase.Seated || Seat == null || _legL == null) return;
            // Taken off the chair by something else (scenario teleport, agent switched on): let go of the seat.
            bool moved = _hasLast && (transform.position - _lastRoot).sqrMagnitude > 0.04f;
            if (moved || (_agent != null && _agent.enabled)) { Release(); _anim.SetAction(CharAction.None); return; }
            // Hold the pelvis on the seat whatever the clip's own hip offset (per-character proportions).
            Vector3 err = PelvisTarget - PelvisPoint;
            transform.position += err * (1f - Mathf.Exp(-12f * Time.deltaTime));
            _lastRoot = transform.position; _hasLast = true;
        }

        Vector3 _lastRoot;
        bool _hasLast;

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
    }
}
