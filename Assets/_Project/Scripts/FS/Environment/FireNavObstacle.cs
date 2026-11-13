using Project.Core;
using Project.Fire;
using UnityEngine;
using UnityEngine.AI;

namespace Project.FS.Environment
{
    /// <summary>
    /// Dynamic NavMesh obstacle on a fuel object: carves the NavMesh while it burns, so NPC evacuation
    /// routes go around the fire (or to another exit if a corridor is blocked). 10 Hz, allocation-free.
    /// </summary>
    [RequireComponent(typeof(FuelObject))]
    public sealed class FireNavObstacle : MonoBehaviour, ITickable
    {
        [SerializeField] float radius = 1.2f;
        FuelObject _fuel;
        NavMeshObstacle _obstacle;

        void Awake()
        {
            _fuel = GetComponent<FuelObject>();
            _obstacle = GetComponent<NavMeshObstacle>();
            if (_obstacle == null) _obstacle = gameObject.AddComponent<NavMeshObstacle>();
            float s = Mathf.Max(0.01f, transform.lossyScale.x);
            _obstacle.shape = NavMeshObstacleShape.Capsule;
            _obstacle.radius = radius / s;
            _obstacle.height = 2f / Mathf.Max(0.01f, transform.lossyScale.y);
            _obstacle.carving = true;
            _obstacle.carveOnlyStationary = false;
            _obstacle.enabled = false;
        }

        void OnEnable() => TickHub.Register(this);
        void OnDisable() => TickHub.Unregister(this);

        public void Tick(float dt)
        {
            var fs = FireSystem.Instance;
            if (fs == null || _fuel.FirstNode < 0) return;
            bool burning = false;
            for (int k = 0; k < _fuel.NodeCount; k++)
            {
                int n = _fuel.FirstNode + k;
                if (fs.Sim.State(n) == NodeState.Burning && fs.Sim.Intensity(n) > 0.2f) { burning = true; break; }
            }
            if (_obstacle.enabled != burning) _obstacle.enabled = burning;
        }
    }
}
