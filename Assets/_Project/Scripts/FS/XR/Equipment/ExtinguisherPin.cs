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
        /// <summary>VR: how far the ring must be pulled out of the valve before the pin comes free (metres).</summary>
        public const float PullDistance = 0.04f;

        Extinguisher _owner;
        bool _pulling;
        Vector3 _handStart;
        Transform _restParent;
        Vector3 _restPos;
        Quaternion _restRot;

        public bool Pulled { get; private set; }
        /// <summary>VR: ring held, pin not out yet.</summary>
        public bool Pulling => _pulling;

        public void Bind(Extinguisher owner)
        {
            _owner = owner;
            _restParent = transform.parent;
            _restPos = transform.localPosition;
            _restRot = transform.localRotation;
            IgnoreOwner();
        }

        /// <summary>
        /// The pin has its own (kinematic) body and sits inside the valve head: without this the extinguisher's body
        /// is pushed out of its own pin forever once it is dropped (it floats up).
        /// </summary>
        void IgnoreOwner()
        {
            if (_owner == null) return;
            var mine = GetComponentsInChildren<Collider>(true);
            foreach (var o in _owner.GetComponentsInChildren<Collider>(true))
            {
                if (o.transform.IsChildOf(transform)) continue;
                foreach (var c in mine) Physics.IgnoreCollision(c, o, true);
            }
        }

        void OnEnable() => IgnoreOwner(); // ignore pairs are dropped when a collider is switched off and on

        public override bool CanInteract(IInteractor interactor) =>
            base.CanInteract(interactor) && (Pulled || _owner == null || !ReferenceEquals(_owner.Holder, interactor) || interactor.Kind == InteractorKind.DesktopHand);

        protected override void OnGrabbed(IInteractor interactor)
        {
            if (Pulled || _owner == null) return;
            // VR: the hand has to pull the ring out (PullDistance); desktop E / Q pulls it at once.
            if (interactor.Kind == InteractorKind.XRController) { _pulling = true; _handStart = interactor.AttachPoint.position; }
            else _owner.PullPin(interactor);
        }

        protected override void OnReleased(IInteractor interactor)
        {
            if (!_pulling) return;
            _pulling = false;
            RestorePose(); // let go before it came out: the pin stays in the valve
        }

        void LateUpdate()
        {
            if (!_pulling || Pulled || _restParent == null) return;
            if (!IsHeld) { _pulling = false; RestorePose(); return; }
            // The hand (not the pin, which XRI snaps into the palm) must move PullDistance away from where it took the ring.
            if ((Holder.AttachPoint.position - _handStart).sqrMagnitude >= PullDistance * PullDistance)
            {
                _pulling = false;
                _owner.PullPin(Holder);
            }
        }

        void RestorePose()
        {
            if (Pulled || _restParent == null) return;
            // Released because the level is being unloaded / the object switched off: Unity refuses re-parenting then.
            if (!gameObject.activeInHierarchy || !_restParent.gameObject.activeInHierarchy) return;
            transform.SetParent(_restParent, false);
            transform.localPosition = _restPos;
            transform.localRotation = _restRot;
            var rb = GetComponent<Rigidbody>();
            if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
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
