using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>Explicit grab pose kind for an item (overrides the guess from its components).</summary>
    public sealed class VRPoseKind : MonoBehaviour
    {
        public string kind = "Default";
    }
}
