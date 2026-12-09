using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Project.FS.XR
{
    /// <summary>
    /// Keeps the simulated headset at human eye heights. The simulators' up/down keys (Q/E, which are A/E on an AZERTY
    /// keyboard) would otherwise lift the head metres above the floor: "flying". Going up stops at tiptoe height,
    /// going down at crawl height, so crouching under smoke still works. Runs just before the simulator and scales
    /// its vertical speed for this frame so the step lands exactly on the limit (zero once there); releasing or
    /// reversing responds at once.
    /// Works with the XR Interaction Simulator and the legacy XR Device Simulator.
    /// </summary>
    [DefaultExecutionOrder((XRInteractionUpdateOrder.k_InteractionSimulator < XRInteractionUpdateOrder.k_DeviceSimulator
        ? XRInteractionUpdateOrder.k_InteractionSimulator : XRInteractionUpdateOrder.k_DeviceSimulator) - 1)]
    public sealed class VRSimulatorLimits : MonoBehaviour
    {
        /// <summary>Eye height above the rig floor: crawl (below the 0.45 m crawl eye) to tiptoe.</summary>
        public const float MinEye = 0.35f, MaxEye = 1.9f;

        XRInteractionSimulator _sim;
#pragma warning disable CS0618 // the legacy simulator is obsolete but still the rig's fallback
        XRDeviceSimulator _legacy;
#pragma warning restore CS0618
        float _speed;

        /// <summary>Last measured eye height above the rig floor (tests, debug).</summary>
        public float EyeHeight { get; private set; }
        public bool Blocked { get; private set; }

        void Awake()
        {
            _sim = GetComponentInChildren<XRInteractionSimulator>(true);
#pragma warning disable CS0618
            _legacy = _sim == null ? GetComponentInChildren<XRDeviceSimulator>(true) : null;
            _speed = _sim != null ? _sim.translateYSpeed : _legacy != null ? _legacy.keyboardYTranslateSpeed : 0f;
#pragma warning restore CS0618
        }

        void Update()
        {
            if (_sim == null && _legacy == null) return;
            var pmc = PlayerModeController.Instance;
            var body = pmc != null ? pmc.VRBody : null;
            Blocked = false;
            float speed = _speed;
            if (body != null && body.Head != null)
            {
                EyeHeight = body.Head.position.y - body.transform.position.y;
                float input = ReadVertical();
                float perSpeed = Mathf.Abs(input) * Multiplier() * Time.deltaTime; // metres per unit of speed this frame
                if (input != 0f && perSpeed > 0f)
                {
                    float room = Mathf.Max(0f, input > 0f ? MaxEye - EyeHeight : EyeHeight - MinEye);
                    if (_speed * perSpeed > room) { speed = room / perSpeed; Blocked = room <= 0f; }
                }
            }
            SetSpeed(speed);
        }

        void OnDestroy() => SetSpeed(_speed);

        float ReadVertical()
        {
            if (_sim != null) return _sim.translateYInput.ReadValue();
#pragma warning disable CS0618
            var action = _legacy.keyboardYTranslateAction != null ? _legacy.keyboardYTranslateAction.action : null;
#pragma warning restore CS0618
            return action != null ? action.ReadValue<float>() : 0f;
        }

        float Multiplier()
        {
            if (_sim != null) return _sim.bodyTranslateMultiplier;
#pragma warning disable CS0618
            return _legacy != null ? _legacy.keyboardBodyTranslateMultiplier : 1f;
#pragma warning restore CS0618
        }

        void SetSpeed(float v)
        {
            if (_sim != null) _sim.translateYSpeed = v;
#pragma warning disable CS0618
            else if (_legacy != null) _legacy.keyboardYTranslateSpeed = v;
#pragma warning restore CS0618
        }
    }
}
