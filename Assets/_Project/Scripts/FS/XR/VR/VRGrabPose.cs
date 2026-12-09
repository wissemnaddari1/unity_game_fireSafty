using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Project.FS.XR
{
    /// <summary>
    /// Per-item grab pose: the hand pose asset (finger curls) and one attach point per hand, mirrored for the left
    /// hand, under the item's grip frame. Registered as a select filter, it picks the attach point of the hand that is
    /// grabbing just before XRI attaches the item, so fingers wrap the handle of the extinguisher, hose, pin ring,
    /// blanket corner, kit / AED handle, door handle or phone, and the hand snaps smoothly to it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VRGrabPose : MonoBehaviour, IXRSelectFilter
    {
        static readonly Dictionary<IXRSelectInteractable, VRGrabPose> s_ByInteractable = new Dictionary<IXRSelectInteractable, VRGrabPose>(64);

        [SerializeField] HandPoseAsset pose;
        [SerializeField] Transform gripFrame;

        XRGrabInteractable _grab;
        XRBaseInteractable _interactable;
        Transform _attachR, _attachL;

        public HandPoseAsset Pose => pose;
        public Transform GripFrame => gripFrame;
        public Transform AttachRight => _attachR;
        public Transform AttachLeft => _attachL;
        public bool canProcess => isActiveAndEnabled;

        public static VRGrabPose For(IXRSelectInteractable i) => i != null && s_ByInteractable.TryGetValue(i, out var p) ? p : null;

        /// <summary>Runtime setup (VR rig setup adds this to every grabbable of the level).</summary>
        public void Configure(HandPoseAsset asset, Transform frame)
        {
            pose = asset;
            gripFrame = frame;
            Build();
        }

        void Awake()
        {
            _grab = GetComponent<XRGrabInteractable>();
            _interactable = GetComponent<XRBaseInteractable>();
            if (pose != null) Build();
        }

        void OnEnable()
        {
            if (_interactable == null) _interactable = GetComponent<XRBaseInteractable>();
            if (_grab == null) _grab = GetComponent<XRGrabInteractable>();
            if (_interactable != null) s_ByInteractable[_interactable] = this;
            if (_grab != null && !ContainsSelf()) _grab.selectFilters.Add(this);
        }

        void OnDisable()
        {
            if (_interactable != null) s_ByInteractable.Remove(_interactable);
            if (_grab != null) _grab.selectFilters.Remove(this);
        }

        bool ContainsSelf()
        {
            var list = new List<IXRSelectFilter>();
            _grab.selectFilters.GetAll(list);
            return list.Contains(this);
        }

        void Build()
        {
            if (_grab == null) _grab = GetComponent<XRGrabInteractable>();
            if (_interactable == null) _interactable = GetComponent<XRBaseInteractable>();
            if (gripFrame == null) gripFrame = _grab != null && _grab.attachTransform != null ? _grab.attachTransform : transform;
            if (_attachR == null) { _attachR = new GameObject("VRAttach_R").transform; _attachR.SetParent(gripFrame, false); }
            if (_attachL == null) { _attachL = new GameObject("VRAttach_L").transform; _attachL.SetParent(gripFrame, false); }
            Apply(true, _attachR);
            Apply(false, _attachL);
        }

        void Apply(bool right, Transform t)
        {
            if (pose == null) { t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; return; }
            pose.AttachPose(right, out Vector3 p, out Quaternion r);
            t.localPosition = p;
            t.localRotation = r;
        }

        /// <summary>The attach point for a hand.</summary>
        public Transform AttachFor(bool right)
        {
            if (_attachR == null) Build();
            return right ? _attachR : _attachL;
        }

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (_grab == null || interactor == null) return true;
            bool right = interactor.handedness != InteractorHandedness.Left;
            // Only the first hand chooses the attach point (a second hand on a multi-grip item keeps it).
            if (!_grab.isSelected) _grab.attachTransform = AttachFor(right);
            else if (_grab.selectMode == InteractableSelectMode.Multiple) _grab.secondaryAttachTransform = AttachFor(right);
            return true;
        }
    }
}
