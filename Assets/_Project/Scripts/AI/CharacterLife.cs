using UnityEngine;

namespace Project.AI
{
    /// <summary>
    /// Procedural secondary motion on top of the clips (LateUpdate, bone-space, allocation-free):
    /// breathing (chest), slow weight shift (hips), micro head motion so idle characters are never frozen,
    /// crawl (hips lowered + torso pitched forward from the crouch-walk), CPR compressions (arms/torso bob
    /// at 110/min while kneeling), coughing jolts and smoke stoop.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterLife : MonoBehaviour
    {
        [SerializeField] float breathRate = 0.25f;     // Hz (15 breaths/min)
        [SerializeField] float breathAmount = 1.2f;    // degrees
        [SerializeField] float swayAmount = 0.012f;    // metres

        Animator _anim;
        CharacterAnimator _ca;
        Transform _hips, _spine, _chest, _head;
        float _phase, _swayPhase, _coughT = -1f;
        float _crawl;

        /// <summary>Breathing faster when stressed (smoke, panic).</summary>
        public float Stress { get; set; }

        void Awake()
        {
            _anim = GetComponent<Animator>();
            _ca = GetComponent<CharacterAnimator>();
            if (_anim.isHuman)
            {
                _hips = _anim.GetBoneTransform(HumanBodyBones.Hips);
                _spine = _anim.GetBoneTransform(HumanBodyBones.Spine);
                _chest = _anim.GetBoneTransform(HumanBodyBones.Chest) ?? _spine;
                _head = _anim.GetBoneTransform(HumanBodyBones.Head);
            }
            _phase = Random.value * 10f;
            _swayPhase = Random.value * 10f;
        }

        public void Cough() => _coughT = 0f;

        void LateUpdate()
        {
            if (_hips == null) return;
            float dt = Time.deltaTime;
            _phase += dt * breathRate * (1f + Stress * 1.5f) * Mathf.PI * 2f;
            _swayPhase += dt * 0.13f * Mathf.PI * 2f;
            float breath = Mathf.Sin(_phase);

            if (_chest != null) _chest.localRotation *= Quaternion.Euler(-breath * breathAmount * (1f + Stress), 0f, 0f);
            bool idle = _ca == null || (_ca.Speed < 0.2f && _ca.Action == CharAction.None);
            if (idle) _hips.position += transform.right * Mathf.Sin(_swayPhase) * swayAmount;
            if (_head != null && idle) _head.localRotation *= Quaternion.Euler(Mathf.Sin(_swayPhase * 1.7f) * 2f, Mathf.Sin(_swayPhase * 0.9f) * 4f, 0f);

            // Crawl: from the crouch-walk, drop the hips and pitch the torso forward (hands near the floor).
            float wantCrawl = _ca != null && _ca.Stance == 2 ? 1f : 0f;
            _crawl = Mathf.MoveTowards(_crawl, wantCrawl, dt * 3f);
            if (_crawl > 0f)
            {
                _hips.position += Vector3.down * 0.32f * _crawl;
                if (_spine != null) _spine.rotation = Quaternion.AngleAxis(55f * _crawl, transform.right) * _spine.rotation;
                if (_head != null) _head.rotation = Quaternion.AngleAxis(-40f * _crawl, transform.right) * _head.rotation;
            }

            // Chest compressions (CPR): torso bobs 5 cm at 110/min with arms locked.
            if (_ca != null && _ca.Action == CharAction.CPR && _spine != null)
            {
                float c = Mathf.Max(0f, Mathf.Sin(Time.time * 110f / 60f * Mathf.PI * 2f));
                _spine.rotation = Quaternion.AngleAxis(10f + 8f * c, transform.right) * _spine.rotation;
                _hips.position += Vector3.down * 0.03f * c;
            }

            // Cough: two quick forward jolts.
            if (_coughT >= 0f)
            {
                _coughT += dt;
                float k = _coughT < 0.9f ? Mathf.Abs(Mathf.Sin(_coughT * 7f)) * (1f - _coughT / 0.9f) : 0f;
                if (_chest != null) _chest.rotation = Quaternion.AngleAxis(18f * k, transform.right) * _chest.rotation;
                if (_coughT > 0.9f) _coughT = -1f;
            }
        }
    }
}
