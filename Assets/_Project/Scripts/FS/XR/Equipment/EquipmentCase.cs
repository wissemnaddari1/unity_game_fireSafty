using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>First-aid kit / AED cabinet style container: grab it; secondary (Q / other hand) opens the lid.</summary>
    public sealed class EquipmentCase : InteractableBehaviour, ISecondaryAction, ILidOwner
    {
        [SerializeField] Transform lid;
        [SerializeField] Vector3 openEuler = new Vector3(-110f, 0f, 0f);
        [SerializeField] GameObject contents;
        [SerializeField] string openCode = EquipCodes.KitOpened;
        float _t;

        public bool IsOpen { get; private set; }
        public Transform Lid => lid;
        public GameObject Contents => contents;
        public string SecondaryLabel => IsOpen ? "Close" : "Open";

        public void Secondary(IInteractor interactor)
        {
            IsOpen = !IsOpen;
            interactor?.SendHaptic(0.3f, 0.05f);
            if (contents != null) contents.SetActive(IsOpen);
            if (IsOpen)
            {
                DecisionLog.Shared.Add(openCode, DisplayName, DecisionSeverity.Info, interactor != null ? InteractionNames.Of(interactor.Kind) : "auto");
                EquipmentEvents.Raise(openCode, DisplayName, transform.position);
            }
        }

        protected override void Awake()
        {
            base.Awake();
            if (contents != null) contents.SetActive(false);
        }

        void Update()
        {
            if (lid == null) return;
            _t = Mathf.MoveTowards(_t, IsOpen ? 1f : 0f, Time.deltaTime * 4f);
            lid.localRotation = Quaternion.Euler(openEuler * _t);
        }
    }
}
