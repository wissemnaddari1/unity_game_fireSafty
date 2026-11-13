using UnityEngine;

namespace Project.AI
{
    /// <summary>Full-body actions of the shared humanoid controller (Base layer).</summary>
    public enum CharAction { None = 0, Sit = 1, Kneel = 2, LieDown = 3, Frozen = 4, Talk = 5, Phone = 6, Carry = 7, CPR = 8, Interact = 9, Cough = 10, FoldArms = 11, SitDown = 12, StandUp = 13 }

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

        [SerializeField] float lookWeight = 0.7f;
        [SerializeField] float lookBodyWeight = 0.15f;
        [Tooltip("Leg length relative to the 1.78 m reference character: shorter people take more steps for the same speed.")]
        [SerializeField] float strideScale = 1f;


        Animator _anim;
        float _speed;
        Vector3 _lookTarget;
        float _lookBlend;
        bool _hasLook;
        Vector3? _leftHandTarget, _rightHandTarget;
        float _handIkWeight;
        float? _floorY;
        float _ankleL = 0.08f, _ankleR = 0.08f;

        public Animator Animator => _anim;
        public CharAction Action { get; private set; }
        public UpperAction Upper { get; private set; }
        public int Stance { get; private set; }
        public float Speed => _speed;

        void Awake()
        {
            _anim = GetComponent<Animator>();
            _anim.applyRootMotion = false;
            // Crowd variation by cycle phase only: a random playback tempo made strides disagree with the agent
            // speed (feet sliding up to ~10 cm/s), so the Speed blend tree runs at the real clip speeds.
            _anim.SetFloat(s_Variant, Random.value);
            // Bind pose (before the first evaluation): ankle heights above the soles, for planting the feet.
            if (_anim.isHuman)
            {
                var lf = _anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                var rf = _anim.GetBoneTransform(HumanBodyBones.RightFoot);
                if (lf != null) _ankleL = Mathf.Clamp(lf.position.y - transform.position.y, 0.03f, 0.2f);
                if (rf != null) _ankleR = Mathf.Clamp(rf.position.y - transform.position.y, 0.03f, 0.2f);
            }
        }

        public void SetSpeed(float metresPerSecond)
        {
            _speed = Mathf.Lerp(_speed, metresPerSecond, 0.35f);
            _anim.SetFloat(s_Speed, _speed / Mathf.Max(0.5f, strideScale));
        }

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

        /// <summary>Plant both feet on a floor height (seated); null = animation only.</summary>
        public void PlantFeet(float? floorY) => _floorY = floorY;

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
            SetFoot(AvatarIKGoal.LeftFoot, _ankleL);
            SetFoot(AvatarIKGoal.RightFoot, _ankleR);
        }

        void SetFoot(AvatarIKGoal goal, float ankle)
        {
            if (!_floorY.HasValue) { _anim.SetIKPositionWeight(goal, 0f); return; }
            Vector3 p = _anim.GetIKPosition(goal);
            p.y = _floorY.Value + ankle;
            _anim.SetIKPosition(goal, p);
            _anim.SetIKPositionWeight(goal, 1f);
        }

        void SetHand(AvatarIKGoal goal, Vector3? target)
        {
            float w = target.HasValue ? _handIkWeight : 0f;
            _anim.SetIKPositionWeight(goal, w);
            if (target.HasValue) _anim.SetIKPosition(goal, target.Value);
        }
    }
}
