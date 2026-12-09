using Project.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.FS.XR
{
    /// <summary>Something with a hinged lid opened / closed by its secondary action (kit case, AED).</summary>
    public interface ILidOwner
    {
        bool IsOpen { get; }
        bool IsHeld { get; }
        Transform Lid { get; }
        void Secondary(IInteractor interactor);
    }

    /// <summary>
    /// VR: the lid of a kit / AED case opened by hand. Grip the lid's front edge and lift it (≥ 5 cm) to open, push it
    /// down to close; the case's own open / close logic (contents, log, events) runs, exactly as desktop Q / VR A-X.
    /// Only active while the case rests (when it is carried, A / X opens it).
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public sealed class VRLidHandle : MonoBehaviour
    {
        public const float LiftDistance = 0.05f;

        [SerializeField] MonoBehaviour ownerBehaviour;
        ILidOwner owner;

        XRSimpleInteractable _xr;
        Collider _col;
        Transform _hand;
        IInteractor _who;
        Vector3 _start;
        bool _done;

        public ILidOwner Owner => owner;

        public void Bind(ILidOwner c) { owner = c; ownerBehaviour = c as MonoBehaviour; }

        void Awake()
        {
            _xr = GetComponent<XRSimpleInteractable>();
            _col = GetComponent<Collider>();
            if (owner == null) owner = ownerBehaviour as ILidOwner;
        }

        void OnEnable()
        {
            _xr.selectEntered.AddListener(OnSelect);
            _xr.selectExited.AddListener(OnRelease);
        }

        void OnDisable()
        {
            _xr.selectEntered.RemoveListener(OnSelect);
            _xr.selectExited.RemoveListener(OnRelease);
        }

        void OnSelect(SelectEnterEventArgs a)
        {
            _who = XRInteractableBridge.For(a.interactorObject);
            _hand = a.interactorObject.GetAttachTransform(_xr);
            _start = _hand != null ? _hand.position : transform.position;
            _done = false;
        }

        void OnRelease(SelectExitEventArgs a) { _hand = null; _who = null; }

        void Update()
        {
            if (owner == null || ownerBehaviour == null) return;
            if (_col != null) _col.enabled = !owner.IsHeld; // carried: A / X opens it
            if (_hand == null || _done) return;
            float dy = _hand.position.y - _start.y;
            if (!owner.IsOpen && dy >= LiftDistance) { owner.Secondary(_who); _done = true; }
            else if (owner.IsOpen && dy <= -LiftDistance) { owner.Secondary(_who); _done = true; }
        }
    }
}
