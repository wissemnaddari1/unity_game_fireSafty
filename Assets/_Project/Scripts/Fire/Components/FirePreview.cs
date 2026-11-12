using UnityEngine;

namespace Project.Fire
{
    /// <summary>
    /// Edit-mode preview flame placed by the builders so the Scene view and screenshots show the fire.
    /// Applies itself whenever it is enabled outside Play mode; FireSystem destroys previews at runtime
    /// and spawns live pooled visuals instead.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(FireVisual))]
    public sealed class FirePreview : MonoBehaviour
    {
        public FuelType fuel;
        [Range(0f, 1f)] public float intensity = 0.8f;

        void OnEnable()
        {
            if (Application.isPlaying) return;
            GetComponent<FireVisual>().ApplyImmediate(fuel, intensity);
        }
    }
}
