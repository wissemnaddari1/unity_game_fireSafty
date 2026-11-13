using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    public enum EquipmentKind { Extinguisher, FireBlanket, CallPoint, FireDoor, PowerIsolator, GasValve, HoseReel, FirstAidKit, AED, Gloves, Other }

    /// <summary>
    /// Data-driven equipment definition (names FR/EN/AR, Guided tooltip, extinguisher performance).
    /// One asset per item in Data/Equipment, created by Tools > Equipment > Build Equipment.
    /// </summary>
    [CreateAssetMenu(menuName = "Project/Equipment Definition", fileName = "Equip_")]
    public sealed class EquipmentDefinition : ScriptableObject
    {
        public string id = "water";
        public EquipmentKind kind = EquipmentKind.Extinguisher;
        public string displayName = "Water extinguisher";
        public string displayNameFR = "Extincteur à eau";
        public string displayNameAR = "مطفأة مائية";
        [TextArea(2, 4)] public string tooltip = "Class A only (paper, wood, fabric). Never on oil or live electrics.";
        [TextArea(2, 4)] public string tooltipFR = "Classe A uniquement (papier, bois, tissu). Jamais sur l'huile ni sur l'électricité.";
        [TextArea(2, 4)] public string tooltipAR = "للحرائق من الفئة أ فقط (ورق، خشب، قماش). لا تستعمل على الزيت أو الكهرباء.";
        public string logCode = "EQUIP_EXT_WATER";

        [Header("Extinguisher")]
        public ExtinguishingAgent agent = ExtinguishingAgent.Water;
        [Tooltip("Agent mass (kg) or volume (L) of a full unit.")]
        public float charge = 6f;
        [Tooltip("Full discharge time at full pressure (s).")]
        public float dischargeSeconds = 30f;
        [Tooltip("Effective throw (m).")]
        public float range = 4f;
        [Tooltip("Jet cone half angle (deg).")]
        public float coneHalfAngle = 9f;
        [Tooltip("Minimum safe distance from the fire (m).")]
        public float minSafeDistance = 1.2f;
        [Tooltip("Gauge pressure when full (bar). CO2 has no gauge: 0.")]
        public float pressureBar = 15f;
        [Tooltip("Hose reels: unlimited water, tethered to the reel.")]
        public bool unlimited;
        [Tooltip("Classes printed on the label, e.g. \"A\" or \"B C\".")]
        public string classesLabel = "A";
        public Color bandColor = new Color(0.95f, 0.95f, 0.95f);
    }
}
