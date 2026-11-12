using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Connects two FireRooms (roomB empty = outside). Open fraction comes from the hinge angle when a
    /// hinge is assigned (the interactive door of phase B3 rotates it), otherwise from OpenFraction.
    /// Closing doors slows fire and smoke spread; opening a hot door can cause a backdraft.
    /// </summary>
    public sealed class FireDoorLink : MonoBehaviour
    {
        public FireRoom roomA;
        public FireRoom roomB;
        public float width = 0.9f;
        public float headHeight = 2.05f;
        [Range(0f, 1f)] public float startOpen;
        [Tooltip("Optional door leaf hinge; open fraction = |yaw - closedYaw| / 90.")]
        public Transform hinge;
        public float closedYaw;
        [Tooltip("Fire door with closer: swings shut by itself when released (B3).")]
        public bool isFireDoor;

        float _open;

        public int Index { get; internal set; } = -1;

        public float OpenFraction
        {
            get
            {
                if (hinge == null) return _open;
                float yaw = hinge.localEulerAngles.y;
                return Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(yaw, closedYaw)) / 90f);
            }
            set => _open = Mathf.Clamp01(value);
        }

        void Awake() => _open = startOpen;

        /// <summary>Temperature felt on the door surface (deg C) - for the back-of-hand check.</summary>
        public float SurfaceTemperature
        {
            get
            {
                var fs = FireSystem.Instance;
                return fs != null && Index >= 0 ? fs.Sim.DoorHotSideTemp(Index) : 20f;
            }
        }

        public bool BackdraftRisk
        {
            get
            {
                var fs = FireSystem.Instance;
                return fs != null && Index >= 0 && fs.Sim.BackdraftRisk(Index);
            }
        }
    }
}
