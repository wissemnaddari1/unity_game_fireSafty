using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// VR fire blanket: enables the corner grips only while it is unfolded and in a hand, and shapes the cloth from the
    /// hands (two hands: spread between them; one hand: hanging centred under it).
    /// </summary>
    public sealed class VRCornerGrips : MonoBehaviour
    {
        FireBlanket _blanket;
        Collider[] _grips;

        public void Bind(FireBlanket b, Collider[] grips) { _blanket = b; _grips = grips; }

        void LateUpdate()
        {
            if (_grips == null) return;
            bool on = _blanket != null && _blanket.IsDeployed && _blanket.IsHeld;
            foreach (var c in _grips) if (c != null && c.enabled != on) c.enabled = on;
            // The folded pack's collider sits at the pivot, which can be a metre from the hand holding a corner:
            // off while the cloth is out in the hands, back for the dropped / folded blanket.
            if (_pack == null) { _pack = GetComponent<Collider>(); }
            if (_pack != null && _pack.enabled == on) _pack.enabled = !on;
            // Two hands on it: the cloth spans between them.
            if (_grab == null) _grab = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            if (_blanket != null && _grab != null && _grab.interactorsSelecting.Count >= 2)
            {
                var a = HandPoint(_grab.interactorsSelecting[0]);
                var b = HandPoint(_grab.interactorsSelecting[1]);
                if (_grab.interactorsSelecting[0].handedness == UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Right) (a, b) = (b, a);
                _blanket.HoldEdge(a, b);
            }
            else if (_blanket != null && _grab != null && _grab.interactorsSelecting.Count == 1 && _blanket.IsDeployed)
            {
                // One hand (VR): it hangs centred under that hand, its top edge level across the hand.
                Vector3 h = HandPoint(_grab.interactorsSelecting[0]);
                Vector3 across = Vector3.ProjectOnPlane(_grab.interactorsSelecting[0].transform.right, Vector3.up);
                if (across.sqrMagnitude < 1e-4f) across = Vector3.right;
                across = across.normalized * 0.3f;
                _blanket.HoldEdge(h - across, h + across);
            }
            else if (_blanket != null) _blanket.ReleaseEdge();
        }

        UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable _grab;
        Collider _pack;

        Vector3 HandPoint(UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor i)
        {
            foreach (var h in new[] { VRHand.Left, VRHand.Right })
                if (h != null && ReferenceEquals(h.GrabInteractor, i)) return h.PalmPosition;
            return i.GetAttachTransform(_grab).position;
        }
    }
}
