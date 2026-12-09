using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit;

namespace Project.FS.XR
{
    /// <summary>
    /// Makes every walkable floor of the loaded level a teleport target (one TeleportationArea holding all floor
    /// colliders: Floor_*, Ground_*, Slab, Street_*, Step_*, Landing). Done at runtime in VR so every level and
    /// scene gets it without a rebuild. Teleport rays hit walls (blocked) but only land on floors; the landing Y
    /// is the floor's, and stairs steps are their own targets. Also aims the teleport rays at the level layers.
    /// </summary>
    public sealed class VRTeleportSurfaces : MonoBehaviour
    {
        static readonly string[] s_Prefixes = { "Floor_", "Ground_", "Slab", "Street_", "Step_", "Landing", "TeleportFloor" };

        [SerializeField] LayerMask teleportRaycastMask = ~0;

        GameObject _areaGo;

        public TeleportationArea Area { get; private set; }
        public int ColliderCount => Area != null ? Area.colliders.Count : 0;

        public static bool IsFloorName(string n)
        {
            for (int i = 0; i < s_Prefixes.Length; i++) if (n.StartsWith(s_Prefixes[i], System.StringComparison.Ordinal)) return true;
            return false;
        }

        void Start() => Build();

        public void Build()
        {
            if (_areaGo != null) Destroy(_areaGo);
            var list = new List<Collider>(64);
            foreach (var c in FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
                if (!c.isTrigger && IsFloorName(c.gameObject.name)) list.Add(c);

            _areaGo = new GameObject("VR_TeleportFloors");
            _areaGo.SetActive(false); // colliders must be listed before the interactable registers
            var area = _areaGo.AddComponent<TeleportationArea>();
            area.colliders.Clear();
            area.colliders.AddRange(list);
            int layers = InteractionLayerMask.GetMask("Teleport");
            area.interactionLayers = layers != 0 ? layers : 1 << 31; // XRI reserves layer 31 for teleport
            area.matchOrientation = MatchOrientation.None;
            _areaGo.SetActive(true);
            Area = area;

            int mask = teleportRaycastMask;
            foreach (var ray in GetComponentsInChildren<XRRayInteractor>(true))
                if (ray.name.Contains("Teleport")) ray.raycastMask = mask;
        }

        void OnDestroy()
        {
            if (_areaGo != null) Destroy(_areaGo);
        }
    }
}
