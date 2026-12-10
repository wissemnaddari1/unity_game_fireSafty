using System.Collections.Generic;
using Project.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Project.FS.XR
{
    /// <summary>
    /// Adapts XR Interaction Toolkit events (select = grip, activate = trigger) to the shared
    /// IInteractable logic. Put next to an XRGrabInteractable (grabbable) or XRSimpleInteractable
    /// (press-only: call point, door handle, AED button).
    /// </summary>
    [RequireComponent(typeof(InteractableBehaviour))]
    public sealed class XRInteractableBridge : MonoBehaviour
    {
        /// <summary>Last haptic pulse sent to a VR hand (debug overlay, tests).</summary>
        public static Handedness LastHapticHand { get; private set; }
        public static float LastHapticTime { get; private set; } = -1f;
        public static int HapticCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHaptics() { LastHapticHand = Handedness.None; LastHapticTime = -1f; HapticCount = 0; }

        sealed class Proxy : IInteractor
        {
            public IXRInteractor Source;
            public InteractorKind Kind => InteractorKind.XRController;
            public Handedness Hand
            {
                get
                {
                    switch (Source.handedness)
                    {
                        case InteractorHandedness.Left: return Handedness.Left;
                        case InteractorHandedness.Right: return Handedness.Right;
                        default: return Handedness.None;
                    }
                }
            }
            public Transform AttachPoint
            {
                get
                {
                    var a = Source.GetAttachTransform(null); // the grab attach (follows the physical VR hand)
                    return a != null ? a : Source.transform;
                }
            }
            public Transform ViewOrigin => Source.transform;
            public void SendHaptic(float amplitude, float duration)
            {
                LastHapticHand = Hand; LastHapticTime = Time.time; HapticCount++; // read by the debug overlay and tests
                if (Source is XRBaseInputInteractor input) input.SendHapticImpulse(amplitude, duration);
            }
        }

        static readonly Dictionary<IXRInteractor, Proxy> s_Proxies = new Dictionary<IXRInteractor, Proxy>(8);

        XRBaseInteractable _xr;
        InteractableBehaviour _target;
        int _hoverCount;

        void Awake()
        {
            _target = GetComponent<InteractableBehaviour>();
            _xr = GetComponent<XRBaseInteractable>();
        }

        void OnEnable()
        {
            if (_xr == null) return;
            _xr.selectEntered.AddListener(OnSelectEntered);
            _xr.selectExited.AddListener(OnSelectExited);
            _xr.activated.AddListener(OnActivated);
            _xr.deactivated.AddListener(OnDeactivated);
            _xr.hoverEntered.AddListener(OnHoverEntered);
            _xr.hoverExited.AddListener(OnHoverExited);
        }

        void OnDisable()
        {
            if (_xr == null) return;
            _xr.selectEntered.RemoveListener(OnSelectEntered);
            _xr.selectExited.RemoveListener(OnSelectExited);
            _xr.activated.RemoveListener(OnActivated);
            _xr.deactivated.RemoveListener(OnDeactivated);
            _xr.hoverEntered.RemoveListener(OnHoverEntered);
            _xr.hoverExited.RemoveListener(OnHoverExited);
        }

        static Proxy Get(IXRInteractor interactor)
        {
            if (!s_Proxies.TryGetValue(interactor, out var p))
            {
                p = new Proxy { Source = interactor };
                s_Proxies.Add(interactor, p);
            }
            return p;
        }

        /// <summary>The shared IInteractor of an XRI interactor (VR hand gestures: punch, pull, lid lift, A/X).</summary>
        public static IInteractor For(IXRInteractor interactor) => interactor != null ? Get(interactor) : null;

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            var p = Get(args.interactorObject);
            if (_target.IsGrabbable && _target.IsHeld && !ReferenceEquals(_target.Holder, p)) return; // second hand on a two-hand item
            if (!_target.CanInteract(p)) return;
            if (_target.IsGrabbable) _target.GrabStarted(p);
            else _target.UseStarted(p);
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            var p = Get(args.interactorObject);
            if (_target.IsGrabbable)
            {
                if (!ReferenceEquals(_target.Holder, p)) return; // a second hand let go: the first still holds it
                if (_xr.isSelected && _xr.interactorsSelecting.Count > 0)
                {
                    _target.TransferHolder(Get(_xr.interactorsSelecting[0])); // the other hand keeps it
                    return;
                }
                _target.GrabEnded(p);
            }
            else _target.UseEnded(p);
        }

        void OnActivated(ActivateEventArgs args)
        {
            if (_target.IsGrabbable) _target.UseStarted(Get(args.interactorObject));
        }

        void OnDeactivated(DeactivateEventArgs args)
        {
            if (_target.IsGrabbable) _target.UseEnded(Get(args.interactorObject));
        }

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            _hoverCount++;
            _target.SetHovered(Get(args.interactorObject), true);
        }

        void OnHoverExited(HoverExitEventArgs args)
        {
            if (_hoverCount == 0) return;
            _hoverCount--;
            _target.SetHovered(Get(args.interactorObject), false);
        }
    }
}
