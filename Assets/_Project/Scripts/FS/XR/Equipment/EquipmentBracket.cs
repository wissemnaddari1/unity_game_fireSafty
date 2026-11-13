using System.Collections.Generic;
using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Wall bracket / socket for equipment (extinguisher hook, blanket case, AED cabinet, kit hook).
    /// Works for VR and desktop the same way: when a held item is released within snapRadius it is
    /// docked (kinematic, aligned to snapPoint). Items match by log-code prefix ("EQUIP_EXT" = any
    /// extinguisher). In VR an XRSocketInteractor is not needed: the shared release path snaps.
    /// </summary>
    public sealed class EquipmentBracket : MonoBehaviour
    {
        static readonly List<EquipmentBracket> s_All = new List<EquipmentBracket>(32);

        [SerializeField] Transform snapPoint;
        [SerializeField] float snapRadius = 0.4f;
        [Tooltip("Accepted items: log code prefix, e.g. EQUIP_EXT, EQUIP_AED. Empty = anything.")]
        [SerializeField] string acceptPrefix = "EQUIP_EXT";
        [SerializeField] InteractableBehaviour startItem;
        [SerializeField] Renderer ghost;

        public InteractableBehaviour Occupant { get; private set; }
        public Transform SnapPoint => snapPoint != null ? snapPoint : transform;
        public static IReadOnlyList<EquipmentBracket> All => s_All;

        void OnEnable() { if (!s_All.Contains(this)) s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        void Start()
        {
            if (startItem != null) Dock(startItem, false);
        }

        void LateUpdate()
        {
            if (Occupant != null && Occupant.IsHeld) Occupant = null;
            if (ghost != null)
            {
                bool show = Occupant == null && AnyCandidateHeld();
                if (ghost.enabled != show) ghost.enabled = show;
            }
        }

        bool AnyCandidateHeld()
        {
            var focused = DesktopInteractor.Active != null ? DesktopInteractor.Active.HeldBehaviour : null;
            return focused != null && Accepts(focused) &&
                   (focused.transform.position - SnapPoint.position).sqrMagnitude < 4f;
        }

        public bool Accepts(InteractableBehaviour item) =>
            item != null && (string.IsNullOrEmpty(acceptPrefix) || (item.LogCode != null && item.LogCode.StartsWith(acceptPrefix)));

        /// <summary>Called by InteractableBehaviour on release. Returns true if the item was docked.</summary>
        public static bool TrySnap(InteractableBehaviour item)
        {
            if (item == null) return false;
            EquipmentBracket best = null;
            float bestSq = float.MaxValue;
            Vector3 p = item.transform.position;
            for (int i = 0; i < s_All.Count; i++)
            {
                var b = s_All[i];
                if (b.Occupant != null || !b.Accepts(item)) continue;
                float sq = (b.SnapPoint.position - p).sqrMagnitude;
                if (sq < b.snapRadius * b.snapRadius && sq < bestSq) { bestSq = sq; best = b; }
            }
            if (best == null) return false;
            best.Dock(item, true);
            return true;
        }

        void Dock(InteractableBehaviour item, bool log)
        {
            Occupant = item;
            var t = item.transform;
            // Align the item's mount (its "Mount" child if any) with the snap point.
            Transform mount = t.Find("Mount");
            if (mount != null)
            {
                Quaternion rot = SnapPoint.rotation * Quaternion.Inverse(Quaternion.Inverse(t.rotation) * mount.rotation);
                Vector3 offset = rot * (Quaternion.Inverse(t.rotation) * (mount.position - t.position));
                t.SetPositionAndRotation(SnapPoint.position - offset, rot);
            }
            else t.SetPositionAndRotation(SnapPoint.position, SnapPoint.rotation);
            var rb = item.Body;
            if (rb != null)
            {
                if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
                rb.isKinematic = true;
                rb.useGravity = false;
            }
            if (log)
            {
                DecisionLog.Shared.Add(EquipCodes.Docked, item.DisplayName, DecisionSeverity.Info, name);
                EquipmentEvents.Raise(EquipCodes.Docked, item.DisplayName, SnapPoint.position);
            }
        }
    }
}
