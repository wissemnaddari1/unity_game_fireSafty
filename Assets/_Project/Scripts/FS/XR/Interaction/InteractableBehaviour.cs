using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Base class for every piece of safety equipment. Holds the shared logic once; it is driven
    /// either by XRInteractableBridge (VR controllers) or DesktopInteractor (first/third person).
    /// Subclasses override the On* hooks (extinguisher PASS, blanket, call point, door...).
    /// </summary>
    [DisallowMultipleComponent]
    public abstract class InteractableBehaviour : MonoBehaviour, IInteractable
    {
        static readonly int s_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int s_EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] string displayName = "Equipment";
        [SerializeField, TextArea(1, 3)] string guidedTooltip;
        [SerializeField] bool grabbable = true;
        [SerializeField] Transform gripPoint;
        [SerializeField] Renderer[] highlightRenderers;
        [SerializeField] Color highlightColor = new Color(1f, 0.72f, 0.2f, 1f);
        [SerializeField] string logCode = "EQUIP";

        MaterialPropertyBlock _mpb;
        Color[] _baseColors;
        bool _highlighted;

        public string DisplayName => displayName;
        public string GuidedTooltip => guidedTooltip;
        public bool IsGrabbable => grabbable;
        public bool IsHeld => Holder != null;
        public IInteractor Holder { get; private set; }
        public bool IsUsing { get; private set; }
        public Transform GripPoint => gripPoint != null ? gripPoint : transform;
        public Rigidbody Body { get; private set; }
        public string LogCode => logCode;

        protected virtual void Awake()
        {
            Body = GetComponent<Rigidbody>();
            if (highlightRenderers == null || highlightRenderers.Length == 0)
                highlightRenderers = GetComponentsInChildren<Renderer>();
            _mpb = new MaterialPropertyBlock();
            _baseColors = new Color[highlightRenderers.Length];
            for (int i = 0; i < highlightRenderers.Length; i++)
            {
                var r = highlightRenderers[i];
                var m = r != null ? r.sharedMaterial : null;
                _baseColors[i] = m != null && m.HasProperty(s_BaseColor) ? m.GetColor(s_BaseColor) : Color.white;
            }
        }

        public virtual bool CanInteract(IInteractor interactor) => isActiveAndEnabled && (Holder == null || Holder == interactor);

        public void GrabStarted(IInteractor interactor)
        {
            Holder = interactor;
            DecisionLog.Shared.Add(logCode, displayName, DecisionSeverity.Info, InteractionNames.Of(interactor.Kind));
            interactor.SendHaptic(0.25f, 0.06f);
            OnGrabbed(interactor);
        }

        public void GrabEnded(IInteractor interactor)
        {
            if (IsUsing) UseEnded(interactor);
            OnReleased(interactor);
            Holder = null;
        }

        public void UseStarted(IInteractor interactor)
        {
            IsUsing = true;
            OnUseStarted(interactor);
        }

        public void UseEnded(IInteractor interactor)
        {
            if (!IsUsing) return;
            IsUsing = false;
            OnUseEnded(interactor);
        }

        public void SetHighlighted(bool on)
        {
            if (_highlighted == on || highlightRenderers == null) return;
            _highlighted = on;
            for (int i = 0; i < highlightRenderers.Length; i++)
            {
                var r = highlightRenderers[i];
                if (r == null) continue;
                if (on)
                {
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(s_BaseColor, Color.Lerp(_baseColors[i], highlightColor, 0.35f));
                    _mpb.SetColor(s_EmissionColor, highlightColor * 0.35f);
                    r.SetPropertyBlock(_mpb);
                }
                else
                {
                    r.SetPropertyBlock(null);
                }
            }
            OnHighlightChanged(on);
        }

        protected virtual void OnGrabbed(IInteractor interactor) { }
        protected virtual void OnReleased(IInteractor interactor) { }
        protected virtual void OnUseStarted(IInteractor interactor) { }
        protected virtual void OnUseEnded(IInteractor interactor) { }
        protected virtual void OnHighlightChanged(bool on) { }
    }
}
