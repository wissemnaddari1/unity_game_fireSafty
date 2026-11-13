using Project.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Project.FS.Environment
{
    /// <summary>
    /// A final exit of the building (main entrance, emergency exits). Scenarios can block it (fire,
    /// locked); a blocked exit carves the NavMesh so NPC routes change, and its exit signs switch off.
    /// </summary>
    public sealed class EmergencyExit : MonoBehaviour
    {
        public string exitId = "EXIT_1";
        public string displayNameFR = "Sortie de secours";
        public bool isMainEntrance;
        [Tooltip("Point just outside the door (NPCs and headcount use it).")]
        public Transform outsidePoint;
        [SerializeField] NavMeshObstacle blocker;
        [SerializeField] Renderer[] signRenderers;

        public bool Blocked { get; private set; }

        public static event System.Action<EmergencyExit, bool> BlockedChanged;

        void Awake()
        {
            if (blocker != null) { blocker.carving = true; blocker.enabled = false; }
        }

        public void SetBlocked(bool blocked, string reason = null)
        {
            if (Blocked == blocked) return;
            Blocked = blocked;
            if (blocker != null) blocker.enabled = blocked;
            if (signRenderers != null)
                foreach (var r in signRenderers) if (r != null) r.enabled = !blocked;
            DecisionLog.Shared.Add(blocked ? "EXIT_BLOCKED" : "EXIT_CLEARED", exitId + (reason != null ? " (" + reason + ")" : ""), DecisionSeverity.Info, "Building");
            BlockedChanged?.Invoke(this, blocked);
        }

        public Vector3 OutsidePosition => outsidePoint != null ? outsidePoint.position : transform.position + transform.forward * 2f;
    }
}
