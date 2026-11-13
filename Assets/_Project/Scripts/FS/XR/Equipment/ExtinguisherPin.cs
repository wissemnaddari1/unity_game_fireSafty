using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Safety pin + ring of an extinguisher. Grabbing the ring (VR other hand, or desktop E aimed at the
    /// ring) pulls it out: it detaches, becomes a small physics object and the extinguisher is armed.
    /// </summary>
    public sealed class ExtinguisherPin : InteractableBehaviour
    {
        Extinguisher _owner;
        Transform _restParent;
        Vector3 _restPos;
        Quaternion _restRot;

        public bool Pulled { get; private set; }

        public void Bind(Extinguisher owner)
        {
            _owner = owner;
            _restParent = transform.parent;
            _restPos = transform.localPosition;
            _restRot = transform.localRotation;
        }

        public override bool CanInteract(IInteractor interactor) =>
            base.CanInteract(interactor) && (Pulled || _owner == null || !ReferenceEquals(_owner.Holder, interactor) || interactor.Kind == InteractorKind.DesktopHand);

        protected override void OnGrabbed(IInteractor interactor)
        {
            if (!Pulled && _owner != null) _owner.PullPin(interactor);
        }

        public void Detach()
        {
            if (Pulled) return;
            Pulled = true;
            transform.SetParent(null, true);
            var rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = 0.05f;
            rb.isKinematic = IsHeld;
            rb.useGravity = !IsHeld;
            if (!IsHeld) rb.AddForce((transform.right + Vector3.up) * 0.6f, ForceMode.VelocityChange);
            RefreshBody();
        }

        public void Reattach()
        {
            if (!Pulled || _restParent == null) return;
            var rb = GetComponent<Rigidbody>();
            if (rb != null) Destroy(rb);
            transform.SetParent(_restParent, false);
            transform.localPosition = _restPos;
            transform.localRotation = _restRot;
            Pulled = false;
        }
    }
}
