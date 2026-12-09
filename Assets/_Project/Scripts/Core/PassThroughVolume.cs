using UnityEngine;

namespace Project.Core
{
    /// <summary>
    /// Marks a coarse interaction volume (e.g. the box around a lying victim) that the VR player passes into: the hands
    /// reach the body inside it (chest, shoulders, wrist) and the VR body may stand / kneel beside the body within it —
    /// neither stops on the box nor stands on top of it.
    /// </summary>
    public sealed class PassThroughVolume : MonoBehaviour { }
}
