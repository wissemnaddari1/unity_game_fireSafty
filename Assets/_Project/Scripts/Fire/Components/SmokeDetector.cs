using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Ceiling optical smoke detector: triggers the alarm when the room's smoke layer is present at the
    /// ceiling with enough density for a few seconds. Status LED blinks slowly, red once triggered.
    /// </summary>
    public sealed class SmokeDetector : MonoBehaviour
    {
        static readonly int s_EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] FireRoom room;
        [SerializeField] float minLayerDepth = 0.08f;
        [SerializeField] float minDensity = 0.06f;
        [SerializeField] float confirmSeconds = 3f;
        [SerializeField] Renderer led;

        float _timer;
        float _ledPhase;
        MaterialPropertyBlock _mpb;

        public bool Triggered { get; private set; }

        public static bool SeesSmoke(float layerDepth, float density, float minDepth, float minDensity) =>
            layerDepth >= minDepth && density >= minDensity;

        void OnEnable()
        {
            _mpb = new MaterialPropertyBlock();
            var fs = FireSystem.Instance;
            if (fs != null) fs.Ticked += OnTick;
        }

        void Start()
        {
            // FireSystem may wake after us.
            var fs = FireSystem.Instance;
            if (fs != null) { fs.Ticked -= OnTick; fs.Ticked += OnTick; }
            if (room == null && fs != null) room = fs.RoomContaining(transform.position + Vector3.down * 0.3f);
        }

        void OnDisable()
        {
            var fs = FireSystem.Instance;
            if (fs != null) fs.Ticked -= OnTick;
        }

        void OnTick(float dt)
        {
            if (Triggered || room == null || room.Index < 0) return;
            var sim = FireSystem.Instance.Sim;
            if (SeesSmoke(sim.RoomLayerDepth(room.Index), sim.RoomDensity(room.Index), minLayerDepth, minDensity))
            {
                _timer += dt;
                if (_timer >= confirmSeconds)
                {
                    Triggered = true;
                    var alarm = AlarmSystem.Instance;
                    if (alarm != null) alarm.Trigger(AlarmSource.SmokeDetector, room.roomName);
                }
            }
            else _timer = 0f;
        }

        void Update()
        {
            if (led == null) return;
            _ledPhase += Time.deltaTime * (Triggered ? 2f : 0.5f);
            bool on = Mathf.Repeat(_ledPhase, 1f) < 0.15f;
            led.GetPropertyBlock(_mpb);
            _mpb.SetColor(s_EmissionColor, on ? (Triggered ? new Color(3f, 0.1f, 0.05f) : new Color(0.1f, 1.5f, 0.2f)) : Color.black);
            led.SetPropertyBlock(_mpb);
        }
    }
}
