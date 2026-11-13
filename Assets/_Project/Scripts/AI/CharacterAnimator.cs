using UnityEngine;

namespace Project.AI
{
    /// <summary>Full-body actions of the shared humanoid controller (Base layer).</summary>
    public enum CharAction { None = 0, Sit = 1, Kneel = 2, LieDown = 3, Frozen = 4, Talk = 5, Phone = 6, Carry = 7, CPR = 8, Interact = 9, Cough = 10, FoldArms = 11 }

    /// <summary>Upper-body overlays (masked layer): arms/torso while the legs keep walking.</summary>
    public enum UpperAction { None = 0, AimExtinguisher = 1, Carry = 2, Cough = 3, Phone = 4, Point = 5 }

    /// <summary>
    /// One animation API for every humanoid (player avatar, NPC colleagues, victims, rescuers) on the
    /// generated controller: Speed (m/s, blend tree idle/walk/jog/sprint), Stance (stand/crouch/crawl),
    /// Action and Upper. Also owns the built-in humanoid look-at and the procedural crawl/CPR/breathing
    /// layer (<see cref="CharacterLife"/>). Parameter IDs are hashed once (no per-frame strings).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterAnimator : MonoBehaviour
    {
        static readonly int s_Speed = Animator.StringToHash("Speed");
        static readonly int s_Stance = Animator.StringToHash("Stance");
        static readonly int s_Action = Animator.StringToHash("Action");
        static readonly int s_Upper = Animator.StringToHash("Upper");
        static readonly int s_Variant = Animator.StringToHash("Variant");
        static readonly int s_MoveDir = Animator.StringToHash("MoveDir");

        [SerializeField] float lookWeight = 0.7f;
        [SerializeField] float lookBodyWeight = 0.15f;

        Animator _anim;
        float _speed;
        Vector3 _lookTarget;
        float _lookBlend;
        bool _hasLook;
        Vector3? _leftHandTarget, _rightHandTarget;
        float _handIkWeight;

        public Animator Animator => _anim;
        public CharAction Action { get; private set; }
        public UpperAction Upper { get; private set; }
        public int Stance { get; private set; }
        public float Speed => _speed;

        void Awake()
        {
            _anim = GetComponent<Animator>();
            _anim.applyRootMotion = false;
            // Crowd variation: tiny tempo + phase differences so nobody moves in lockstep.
            _anim.speed = Random.Range(0.93f, 1.07f);
            _anim.SetFloat(s_Variant, Random.value);
        }

        public void SetSpeed(float metresPerSecond)
        {
            _speed = Mathf.Lerp(_speed, metresPerSecond, 0.35f);
            _anim.SetFloat(s_Speed, _speed);
        }

        /// <summary>1 = forward, -1 = walking backwards (locomotion cycles play in reverse).</summary>
        public void SetMoveDirection(float dir) => _anim.SetFloat(s_MoveDir, dir);

        public void SetStance(int stance)
        {
            if (Stance == stance) return;
            Stance = stance;
            _anim.SetInteger(s_Stance, stance);
        }

        public void SetAction(CharAction a)
        {
            if (Action == a) return;
            Action = a;
            _anim.SetInteger(s_Action, (int)a);
        }

        /// <summary>Jump straight to the end pose of a full-body action (victim found lying, not falling).</summary>
        public void SnapTo(CharAction a)
        {
            SetAction(a);
            if (_anim != null && _anim.isActiveAndEnabled) _anim.Play(a.ToString(), 0, 1f);
        }

        public void SetUpper(UpperAction u)
        {
            if (Upper == u) return;
            Upper = u;
            _anim.SetInteger(s_Upper, (int)u);
        }

        /// <summary>Look at a world point (smoothly blends in); pass null to release.</summary>
        public void LookAt(Vector3? target)
        {
            _hasLook = target.HasValue;
            if (target.HasValue) _lookTarget = Vector3.Lerp(_lookTarget == Vector3.zero ? target.Value : _lookTarget, target.Value, 0.25f);
        }

        /// <summary>Built-in two-bone hand IK (victim CPR, carrying, door handle). null = animation only.</summary>
        public void SetHandTargets(Vector3? left, Vector3? right)
        {
            _leftHandTarget = left;
            _rightHandTarget = right;
        }

        void Update()
        {
            _lookBlend = Mathf.MoveTowards(_lookBlend, _hasLook ? 1f : 0f, Time.deltaTime * 2f);
            _handIkWeight = Mathf.MoveTowards(_handIkWeight, _leftHandTarget.HasValue || _rightHandTarget.HasValue ? 1f : 0f, Time.deltaTime * 4f);
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || _anim == null || !_anim.isHuman) return;
            _anim.SetLookAtWeight(_lookBlend * lookWeight, lookBodyWeight, 1f, 0f, 0.6f);
            if (_lookBlend > 0f) _anim.SetLookAtPosition(_lookTarget);
            SetHand(AvatarIKGoal.LeftHand, _leftHandTarget);
            SetHand(AvatarIKGoal.RightHand, _rightHandTarget);
        }

        void SetHand(AvatarIKGoal goal, Vector3? target)
        {
            float w = target.HasValue ? _handIkWeight : 0f;
            _anim.SetIKPositionWeight(goal, w);
            if (target.HasValue) _anim.SetIKPosition(goal, target.Value);
        }
    }
}
