using Project.Core;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Base class for every piece of safety equipment. Holds the shared logic once; it is driven
    /// either by XRInteractableBridge (VR controllers) or DesktopInteractor (first/third person).
    /// Subclasses override the On* hooks (extinguisher PASS, blanket, call point, door...).
    /// Hover shows an outline (inverted-hull shader) and the Guided tooltip.
    /// </summary>
    [DisallowMultipleComponent]
    public abstract class InteractableBehaviour : MonoBehaviour, IInteractable
    {
        static Material s_Outline;
        static bool s_OutlineLoaded;

        [SerializeField] string displayName = "Equipment";
        [SerializeField, TextArea(1, 3)] string guidedTooltip;
        [SerializeField] bool grabbable = true;
        [SerializeField] Transform gripPoint;
        [SerializeField] Renderer[] highlightRenderers;
        [SerializeField] string logCode = "EQUIP";
        [SerializeField] bool snapToBrackets = true;
        [SerializeField] bool dropWithPhysics = true;
        [SerializeField] EquipmentDefinition definition;

        Material[][] _normalMats;
        Material[][] _outlinedMats;
        int _hoverCount;

        public string DisplayName => displayName;
        public string GuidedTooltip => guidedTooltip;
        public bool IsGrabbable => grabbable;
        /// <summary>VR: a fast hand (fist / palm) hitting it presses it (break-glass call point).</summary>
        public virtual bool AcceptsPunch => false;
        public bool IsHeld => Holder != null;
        public IInteractor Holder { get; private set; }
        public IInteractor HoverInteractor { get; private set; }
        public bool IsHovered => _hoverCount > 0;
        public bool IsUsing { get; private set; }
        public Transform GripPoint => gripPoint != null ? gripPoint : transform;
        public Rigidbody Body { get; private set; }
        public string LogCode => logCode;

        /// <summary>The object currently hovered by the desktop hand (for the Guided tooltip UI).</summary>
        public static InteractableBehaviour Focused { get; private set; }

        protected virtual void Awake()
        {
            Body = GetComponent<Rigidbody>();
            if (definition != null) SetDefinition(definition);
            if (highlightRenderers == null || highlightRenderers.Length == 0)
                highlightRenderers = GetComponentsInChildren<Renderer>();
            BuildOutlineMaterials();
        }

        void BuildOutlineMaterials()
        {
            if (!s_OutlineLoaded)
            {
                s_OutlineLoaded = true;
                s_Outline = Resources.Load<Material>("OutlineMaterial");
            }
            _normalMats = new Material[highlightRenderers.Length][];
            _outlinedMats = new Material[highlightRenderers.Length][];
            for (int i = 0; i < highlightRenderers.Length; i++)
            {
                var r = highlightRenderers[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                _normalMats[i] = mats;
                if (s_Outline == null) continue;
                var o = new Material[mats.Length + 1];
                for (int k = 0; k < mats.Length; k++) o[k] = mats[k];
                o[mats.Length] = s_Outline;
                _outlinedMats[i] = o;
            }
        }

        public virtual bool CanInteract(IInteractor interactor) => isActiveAndEnabled && (Holder == null || Holder == interactor);

        public void GrabStarted(IInteractor interactor)
        {
            Holder = interactor;
            DecisionLog.Shared.Add(logCode, displayName, DecisionSeverity.Info, InteractionNames.Of(interactor.Kind));
            interactor.SendHaptic(0.25f, 0.06f);
            ShowOutline(false);
            OnGrabbed(interactor);
        }

        /// <summary>Two-hand items: the first hand let go, the other hand keeps holding it.</summary>
        public void TransferHolder(IInteractor to)
        {
            if (IsUsing && Holder != null) UseEnded(Holder);
            Holder = to;
        }

        public void GrabEnded(IInteractor interactor)
        {
            if (IsUsing) UseEnded(interactor);
            OnReleased(interactor);
            Holder = null;
            bool docked = snapToBrackets && EquipmentBracket.TrySnap(this);
            // Items taken from a bracket were kinematic: when dropped elsewhere they must fall.
            if (!docked && grabbable && Body != null && dropWithPhysics)
            {
                Body.isKinematic = false;
                Body.useGravity = true;
            }
            OnAfterRelease(docked);
        }

        protected virtual void OnAfterRelease(bool docked) { }

        /// <summary>Parts of another item (hose, pin): never dock in a bracket nor drop on their own.</summary>
        protected void MarkAsAttachedPart()
        {
            snapToBrackets = false;
            dropWithPhysics = false;
        }

        /// <summary>Runtime label for items created in code (victims, NPC helpers).</summary>
        public void SetLabel(string name, string tooltip)
        {
            displayName = name;
            guidedTooltip = tooltip;
        }

        /// <summary>Re-reads the Rigidbody after one was added or removed at runtime.</summary>
        protected void RefreshBody() => Body = GetComponent<Rigidbody>();

        /// <summary>Equipment definition (names, tooltip, extinguisher data) if this item has one.</summary>
        public EquipmentDefinition Definition => definition;

        public void SetDefinition(EquipmentDefinition def)
        {
            definition = def;
            if (def == null) return;
            displayName = def.displayName;
            guidedTooltip = def.tooltip;
            logCode = def.logCode;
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

        public void SetHovered(IInteractor interactor, bool hovered)
        {
            _hoverCount = Mathf.Max(0, _hoverCount + (hovered ? 1 : -1));
            bool on = _hoverCount > 0;
            HoverInteractor = on ? interactor : null;
            if (on && interactor != null && interactor.Kind == InteractorKind.DesktopHand) Focused = this;
            else if (!on && Focused == this) Focused = null;
            ShowOutline((on && Holder == null) || _guided);
            OnHoverChanged(interactor, on);
        }

        void ShowOutline(bool on)
        {
            if (_normalMats == null) return;
            for (int i = 0; i < highlightRenderers.Length; i++)
            {
                var r = highlightRenderers[i];
                if (r == null) continue;
                var set = on ? _outlinedMats[i] : _normalMats[i];
                if (set != null) r.sharedMaterials = set;
            }
        }

        /// <summary>Guided-mode highlight (FS-T3): outline the object the current step is about.</summary>
        public void SetGuideHighlight(bool on)
        {
            _guided = on;
            ShowOutline(on || (_hoverCount > 0 && Holder == null));
        }

        bool _guided;
        public bool IsGuideHighlighted => _guided;

        protected virtual void OnDisable()
        {
            ShowOutline(false);
            if (Focused == this) Focused = null;
        }

        protected virtual void OnGrabbed(IInteractor interactor) { }
        protected virtual void OnReleased(IInteractor interactor) { }
        protected virtual void OnUseStarted(IInteractor interactor) { }
        protected virtual void OnUseEnded(IInteractor interactor) { }
        protected virtual void OnHoverChanged(IInteractor interactor, bool hovered) { }
    }
}
