using UnityEngine;

namespace Project.Fire
{
    /// <summary>Data-driven fuel definition (paper, wood, upholstery, cooking oil, electrical, solvent, gas...).</summary>
    [CreateAssetMenu(menuName = "Project/Fire/Fuel Type", fileName = "Fuel_")]
    public sealed class FuelType : ScriptableObject
    {
        public string displayName = "Wood";
        public string displayNameFR = "Bois";
        public string displayNameAR = "خشب";
        public FuelParams parameters = FuelParams.Default(FireClass.A);
        [Tooltip("Smoke tint: light grey for wood/paper, black for plastics/oil.")]
        public Color smokeColor = new Color(0.25f, 0.24f, 0.23f, 1f);
        [Tooltip("Flame tint multiplier (gas = bluish base).")]
        public Color flameTint = Color.white;
        [Tooltip("Visual flame height at intensity 1 (m).")]
        public float flameHeight = 1.0f;
        [Tooltip("Visual flame footprint radius (m).")]
        public float flameRadius = 0.3f;
        [Tooltip("Strength of the light the flames cast.")]
        [Range(0f, 1f)] public float lightScale = 1f;
        [Tooltip("Share of the heat that hurts people nearby (0 = small flames that can be handled).")]
        [Range(0f, 1f)] public float heatToPeople = 1f;

        public FireClass FireClass => parameters.fireClass;
    }
}
