using Project.Core;
using Project.Fire;
using UnityEngine;

namespace Project.FS.XR
{
    /// <summary>
    /// Break-glass manual call point. Press (VR poke/grip, desktop E) breaks the glass element and
    /// raises the alarm chain (bells → beacons → exit signs → emergency lighting).
    /// </summary>
    public sealed class CallPoint : InteractableBehaviour
    {
        [SerializeField] Transform glassElement;
        [SerializeField] GameObject glassIntact;
        [SerializeField] GameObject glassBroken;
        [SerializeField] Renderer led;
        [SerializeField] AudioSource audioSource;
        [SerializeField] AudioClip breakClip;

        static readonly int s_Emission = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock _mpb;

        public bool Activated { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            _mpb = new MaterialPropertyBlock();
            if (glassBroken != null) glassBroken.SetActive(false);
        }

        public override bool CanInteract(IInteractor interactor) => base.CanInteract(interactor) && !Activated;
        public override bool AcceptsPunch => true;

        protected override void OnUseStarted(IInteractor interactor)
        {
            if (Activated) return;
            Activated = true;
            if (glassIntact != null) glassIntact.SetActive(false);
            if (glassBroken != null) glassBroken.SetActive(true);
            if (glassElement != null) glassElement.localPosition += Vector3.forward * 0.006f;
            if (audioSource != null && breakClip != null) audioSource.PlayOneShot(breakClip);
            if (led != null)
            {
                led.GetPropertyBlock(_mpb);
                _mpb.SetColor(s_Emission, new Color(3f, 0.4f, 0.2f));
                led.SetPropertyBlock(_mpb);
            }
            interactor.SendHaptic(0.8f, 0.12f);
            DecisionLog.Shared.Add(EquipCodes.CallPoint, DisplayName, DecisionSeverity.Good, InteractionNames.Of(interactor.Kind));
            EquipmentEvents.Raise(EquipCodes.CallPoint, DisplayName, transform.position);
            if (AlarmSystem.Instance != null) AlarmSystem.Instance.Trigger(AlarmSource.ManualCallPoint, name);
        }

        public void ResetPoint()
        {
            Activated = false;
            if (glassIntact != null) glassIntact.SetActive(true);
            if (glassBroken != null) glassBroken.SetActive(false);
            if (led != null) led.SetPropertyBlock(null);
        }
    }
}
