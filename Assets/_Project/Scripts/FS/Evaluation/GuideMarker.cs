using UnityEngine;

namespace Project.FS.Evaluation
{
    /// <summary>
    /// Guided-mode visual cue: a floating chevron + soft light above the object of the current step,
    /// bobbing slowly (0.8 Hz, far below the 3 Hz flash limit), always facing the player.
    /// </summary>
    public sealed class GuideMarker : MonoBehaviour
    {
        [SerializeField] Transform visual;
        [SerializeField] float height = 0.55f;
        Transform _target;
        float _top;
        Light _glow;
        float _glowFull;

        void Awake()
        {
            _glow = GetComponentInChildren<Light>(true);
            if (_glow != null) _glowFull = _glow.intensity;
        }

        public void Follow(Transform target)
        {
            _target = target;
            _top = height;
            var rs = target.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                _top = b.max.y - target.position.y + 0.35f;
            }
        }

        void LateUpdate()
        {
            if (_target == null) return;
            float bob = Mathf.Sin(Time.time * 0.8f * Mathf.PI * 2f) * 0.06f;
            transform.position = _target.position + Vector3.up * (_top + bob);
            var head = Project.Core.PlayerLocator.Head;
            if (head != null && visual != null)
            {
                Vector3 d = transform.position - head.position; d.y = 0f;
                if (d.sqrMagnitude > 0.01f) visual.rotation = Quaternion.LookRotation(d, Vector3.up);
                // Close by it would cover what it points at: smaller and dimmer.
                float near = Mathf.Clamp(d.magnitude / 4f, 0.35f, 1f);
                visual.localScale = Vector3.one * near;
                if (_glow != null) _glow.intensity = _glowFull * near * near;
            }
        }
    }
}
