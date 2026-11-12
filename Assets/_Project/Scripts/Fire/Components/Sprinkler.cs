using Project.Core;
using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Optional sprinkler head: its glass bulb bursts at ~68 deg C hot-layer temperature, then it sprays
    /// water on burning nodes within its radius (water on an oil pan still flares up - realistic).
    /// </summary>
    public sealed class Sprinkler : MonoBehaviour
    {
        [SerializeField] FireRoom room;
        [SerializeField] float activationTemp = 68f;
        [SerializeField] float radius = 2.6f;
        [SerializeField] float flowKgPerSecond = 0.8f;
        [SerializeField] ParticleSystem spray;
        [SerializeField] AudioSource sprayAudio;
        [SerializeField] bool enabledInScenario = true;

        readonly int[] _hits = new int[16];

        public bool Active { get; private set; }

        void Start()
        {
            var fs = FireSystem.Instance;
            if (fs != null) fs.Ticked += OnTick;
            if (room == null && fs != null) room = fs.RoomContaining(transform.position + Vector3.down * 0.3f);
        }

        void OnDestroy()
        {
            var fs = FireSystem.Instance;
            if (fs != null) fs.Ticked -= OnTick;
        }

        void OnTick(float dt)
        {
            var fs = FireSystem.Instance;
            if (!enabledInScenario || room == null || room.Index < 0) return;
            if (!Active)
            {
                if (fs.Sim.RoomUpperTemp(room.Index) < activationTemp) return;
                Active = true;
                if (spray != null) spray.Play();
                if (sprayAudio != null) sprayAudio.Play();
                DecisionLog.Shared.Add("SPRINKLER", room.roomName, DecisionSeverity.Info, "Fire");
                var alarm = AlarmSystem.Instance;
                if (alarm != null) alarm.Trigger(AlarmSource.Sprinkler, room.roomName);
            }
            int n = fs.BurningNodesInCone(transform.position, Vector3.down, radius + 3f, 50f, _hits);
            for (int i = 0; i < n; i++)
                fs.ApplyAgent(_hits[i], ExtinguishingAgent.Water, flowKgPerSecond * dt / Mathf.Max(1, n), 0.6f);
        }
    }
}
