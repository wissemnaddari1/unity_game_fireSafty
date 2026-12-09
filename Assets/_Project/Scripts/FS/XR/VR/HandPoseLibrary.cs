using System.Collections.Generic;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// The grab poses (Resources/HandPoses/*.asset, written by Tools &gt; VR &gt; Build Hand Poses). Each grabbable gets the
    /// pose of its kind: Extinguisher (carry handle), Hose (nozzle, pistol aim), PinRing (pinch), BlanketCorner,
    /// Case (kit handle), AED (handle), Phone, DoorHandle, SmallItem (gloves, dressings, pads), Default.
    /// </summary>
    public static class HandPoseLibrary
    {
        public static readonly string[] Kinds = { "Default", "Extinguisher", "Hose", "PinRing", "BlanketCorner", "Case", "AED", "Phone", "DoorHandle", "SmallItem" };

        static readonly Dictionary<string, HandPoseAsset> s_Cache = new Dictionary<string, HandPoseAsset>(16);

        public static HandPoseAsset Get(string kind)
        {
            if (string.IsNullOrEmpty(kind)) kind = "Default";
            if (s_Cache.TryGetValue(kind, out var a) && a != null) return a;
            a = Resources.Load<HandPoseAsset>("HandPoses/" + kind);
            if (a == null && kind != "Default") a = Get("Default");
            if (a == null) a = HandPoseAsset.Create("Default", 0.55f, 0.8f, 0.85f, 0.85f, 0.85f, Vector3.zero, Vector3.zero);
            s_Cache[kind] = a;
            return a;
        }

        /// <summary>The pose kind of an item from its components (or a VRPoseKind override).</summary>
        public static string KindOf(GameObject go)
        {
            var k = go.GetComponent<VRPoseKind>();
            if (k != null && !string.IsNullOrEmpty(k.kind)) return k.kind;
            if (go.GetComponent<ExtinguisherPin>() != null) return "PinRing";
            if (go.GetComponent<ExtinguisherHose>() != null) return "Hose";
            if (go.GetComponent<Extinguisher>() != null) return "Extinguisher";
            if (go.GetComponent<FireBlanket>() != null) return "BlanketCorner";
            if (go.GetComponent<EquipmentCase>() != null) return "Case";
            if (go.GetComponent<Gloves>() != null) return "SmallItem";
            string n = go.name.ToLowerInvariant();
            if (n.Contains("aed") || n.Contains("dae")) return "AED";
            if (n.Contains("phone")) return "Phone";
            if (n.Contains("pad") || n.Contains("dressing") || n.Contains("bandage") || n.Contains("scissor")) return "SmallItem";
            return "Default";
        }
    }
}
