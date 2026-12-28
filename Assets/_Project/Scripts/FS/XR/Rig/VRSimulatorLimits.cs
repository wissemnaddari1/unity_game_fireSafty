using Project.Core;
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
    /// Also sets the simulator's walking speed for the frame (as shipped 0.2 x 5 = 1 m/s, slower than a stroll):
    /// <see cref="Project.Core.ComfortSettings.moveSpeed"/>, or its run speed while <see cref="VRSimulatorHands.RunHeld"/>
    /// and standing.
    /// Works with the XR Interaction Simulator and the legacy XR Device Simulator (height limits only).
    /// </summary>
    [DefaultExecutionOrder((XRInteractionUpdateOrder.k_InteractionSimulator < XRInteractionUpdateOrder.k_DeviceSimulator
        ? XRInteractionUpdateOrder.k_InteractionSimulator : XRInteractionUpdateOrder.k_DeviceSimulator) - 1)]
    public sealed class VRSimulatorLimits : MonoBehaviour
    {
        /// <summary>Eye height above the rig floor: crawl (below the 0.45 m crawl eye) to tiptoe.</summary>
        public const float MinEye = 0.35f, MaxEye = 1.9f;

        /// <summary>
        /// Longest walking step in one frame, shorter than the body's 0.18 m radius: at a low frame rate a run slows down
        /// instead of jumping through a wall or a door leaf (the simulator moves the headset, nothing sweeps it).
        /// </summary>
        public const float MaxStep = 0.15f;
        const float SpeedResponse = 8f; // walk <-> run blend, 1/s

        XRInteractionSimulator _sim;
#pragma warning disable CS0618 // the legacy simulator is obsolete but still the rig's fallback
        XRDeviceSimulator _legacy;
#pragma warning restore CS0618
        float _speed, _walk;

        /// <summary>Last measured eye height above the rig floor (tests, debug).</summary>
        public float EyeHeight { get; private set; }
        public bool Blocked { get; private set; }
        /// <summary>Walking speed of this frame at full input (m/s).</summary>
        public float WalkSpeed { get; private set; }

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
            Walk(body);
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

        void Walk(VRBodyController body)
        {
            if (_sim == null) return;
            var s = ComfortSettings.Current;
            var hands = VRSimulatorHands.Instance;
            bool run = hands != null && hands.RunHeld && (body == null || StanceRules.CanSprint(body.Stance));
            float target = run ? s.RunSpeed : s.moveSpeed;
            float dt = Time.deltaTime;
            _walk = _walk <= 0f ? target : Mathf.Lerp(_walk, target, 1f - Mathf.Exp(-SpeedResponse * dt));
            WalkSpeed = dt > 0f ? Mathf.Min(_walk, MaxStep / dt) : _walk;
            _sim.translateXSpeed = _sim.translateZSpeed = WalkSpeed / Mathf.Max(0.01f, _sim.bodyTranslateMultiplier);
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
