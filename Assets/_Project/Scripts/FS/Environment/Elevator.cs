using Project.Core;
using Project.Fire;
using Project.FS.XR;
using UnityEngine;

namespace Project.FS.Environment
{
    /// <summary>
    /// Lift call button. Normally the doors open; during a fire alarm using it is a critical evacuation
    /// error (FS-T2 rule "no lift") and the lift stays recalled with its doors shut.
    /// </summary>
    public sealed class Elevator : InteractableBehaviour
    {
        [SerializeField] Transform doorLeft;
        [SerializeField] Transform doorRight;
        [SerializeField] AudioSource audioSource;
        float _open;
        float _target;
        float _closeAt = -1f;

        public static int UsesDuringAlarm { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => UsesDuringAlarm = 0;

        protected override void OnUseStarted(IInteractor interactor)
        {
            bool alarm = AlarmSystem.Instance != null && AlarmSystem.Instance.IsRaised;
            interactor.SendHaptic(0.3f, 0.05f);
            if (audioSource != null) audioSource.Play();
            if (alarm)
            {
                UsesDuringAlarm++;
                DecisionLog.Shared.Add(EquipCodes.Elevator, "Lift called during fire alarm", DecisionSeverity.Critical, InteractionNames.Of(interactor.Kind));
                EquipmentEvents.Raise(EquipCodes.Elevator, DisplayName, transform.position);
                _target = 0f;
                return;
            }
            _target = 1f;
            _closeAt = Time.time + 4f;
        }

        void Update()
        {
            if (_closeAt > 0f && Time.time > _closeAt) { _closeAt = -1f; _target = 0f; }
            _open = Mathf.MoveTowards(_open, _target, Time.deltaTime * 0.8f);
            if (doorLeft != null) doorLeft.localPosition = new Vector3(-0.26f - 0.5f * _open, doorLeft.localPosition.y, doorLeft.localPosition.z);
            if (doorRight != null) doorRight.localPosition = new Vector3(0.26f + 0.5f * _open, doorRight.localPosition.y, doorRight.localPosition.z);
        }
    }
}
