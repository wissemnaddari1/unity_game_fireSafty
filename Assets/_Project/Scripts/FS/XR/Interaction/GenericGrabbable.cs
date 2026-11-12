using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>Grabbable prop with no special behaviour (training cone, kit, tools).</summary>
    public sealed class GenericGrabbable : InteractableBehaviour
    {
        [SerializeField] AudioClip grabClip;
        [SerializeField] AudioSource audioSource;

        protected override void OnGrabbed(IInteractor interactor)
        {
            if (audioSource != null && grabClip != null) audioSource.PlayOneShot(grabClip);
        }
    }
}
