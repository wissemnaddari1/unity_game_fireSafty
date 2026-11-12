using Project.Core;
using UnityEngine;
using UnityEngine.Events;

namespace Project.FS.XR
{
    /// <summary>
    /// Press-only control (wall button, AED shock button, call point in B3). Logs the decision,
    /// gives a haptic click and raises an event the scenario layer can listen to.
    /// </summary>
    public sealed class PressControl : InteractableBehaviour
    {
        [SerializeField] Transform cap;
        [SerializeField] float pressDepth = 0.012f;
        [SerializeField] UnityEvent onPressed = new UnityEvent();
        [SerializeField] AudioSource audioSource;

        Vector3 _capRest;
        public int PressCount { get; private set; }
        public UnityEvent OnPressed => onPressed;

        protected override void Awake()
        {
            base.Awake();
            if (cap != null) _capRest = cap.localPosition;
        }

        protected override void OnUseStarted(IInteractor interactor)
        {
            PressCount++;
            if (cap != null) cap.localPosition = _capRest - Vector3.forward * pressDepth;
            interactor.SendHaptic(0.6f, 0.08f);
            if (audioSource != null) audioSource.Play();
            DecisionLog.Shared.Add("PRESS", DisplayName, DecisionSeverity.Info, InteractionNames.Of(interactor.Kind));
            onPressed.Invoke();
        }

        protected override void OnUseEnded(IInteractor interactor)
        {
            if (cap != null) cap.localPosition = _capRest;
        }
    }
}
