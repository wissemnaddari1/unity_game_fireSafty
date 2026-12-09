using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// The hose / nozzle (or CO2 horn) of an extinguisher, held by the second VR hand: while held, the nozzle follows that
    /// hand (real orientation = real aim, sweep = real movement), limited by the hose length; released, it returns to its
    /// holder. The trigger on this hand squeezes too (forwarded to the extinguisher), and the jet's recoil is felt in it.
    /// Desktop never grabs it: the desktop hose follows the camera aim point (Extinguisher.AimNozzle), same PASS code.
    /// </summary>
    public sealed class ExtinguisherHose : InteractableBehaviour
    {
        [SerializeField] Extinguisher owner;
        [SerializeField] Transform hoseRoot;
        [SerializeField] float hoseLength = 0.75f;

        Transform _hand;

        public Extinguisher Owner => owner;
        public bool HeldByHand => IsHeld && _hand != null;
        /// <summary>The holding hand's attach transform (null when not held).</summary>
        public Transform HandAttach => _hand;
        public Transform HoseRoot => hoseRoot;

        public void Bind(Extinguisher ext, Transform root, float length)
        {
            owner = ext; hoseRoot = root; hoseLength = length;
        }

        protected override void Awake()
        {
            base.Awake();
            MarkAsAttachedPart();
            if (owner == null) owner = GetComponentInParent<Extinguisher>();
        }

        // VR only: the desktop hand aims with the camera.
        public override bool CanInteract(IInteractor interactor) =>
            interactor != null && interactor.Kind == InteractorKind.XRController && base.CanInteract(interactor);

        protected override void OnGrabbed(IInteractor interactor)
        {
            _hand = interactor.AttachPoint;
        }

        protected override void OnReleased(IInteractor interactor)
        {
            _hand = null;
            if (owner != null && owner.IsUsing && !owner.IsHeld) owner.UseEnded(interactor);
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            if (owner != null) owner.UseStarted(interactor);
        }

        protected override void OnUseEnded(IInteractor interactor)
        {
            if (owner != null) owner.UseEnded(interactor);
        }

        /// <summary>
        /// Where the nozzle pivot goes so the hand's grip lands on the nozzle (pose = hand attach in nozzle frame),
        /// clamped to the hose length from the hose outlet. Returns false when not held by a hand.
        /// </summary>
        public bool TryGetNozzlePose(Transform nozzlePivot, out Vector3 position, out Quaternion rotation)
        {
            position = nozzlePivot.position; rotation = nozzlePivot.rotation;
            if (!HeldByHand) return false;
            var gp = GetComponent<VRGrabPose>();
            Quaternion localRot = Quaternion.identity; Vector3 localPos = Vector3.zero;
            if (gp != null && gp.Pose != null)
            {
                bool right = Holder == null || Holder.Hand != Handedness.Left;
                Transform a = gp.AttachFor(right);
                // Attach expressed in the nozzle pivot's frame.
                localRot = Quaternion.Inverse(nozzlePivot.rotation) * a.rotation;
                localPos = nozzlePivot.InverseTransformPoint(a.position);
            }
            rotation = _hand.rotation * Quaternion.Inverse(localRot);
            position = _hand.position - rotation * Vector3.Scale(localPos, nozzlePivot.lossyScale);
            if (hoseRoot != null)
            {
                Vector3 d = position - hoseRoot.position;
                if (d.sqrMagnitude > hoseLength * hoseLength) position = hoseRoot.position + d.normalized * hoseLength;
            }
            return true;
        }
    }
}
