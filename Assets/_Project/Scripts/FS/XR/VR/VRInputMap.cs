using System;
using Project.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Project.FS.XR
{
    /// <summary>The VR buttons the game uses on top of XRI's own grab (grip), activate (trigger), move, turn and teleport.</summary>
    public enum VRButton
    {
        /// <summary>A / X: the old Q (pull pin, open case, AED shock, next victim action, NPC "go to the exit").</summary>
        Secondary,
        /// <summary>B / Y: talk / radial menu on what the hand points at.</summary>
        Primary,
        /// <summary>Left menu button: wrist menu (objectives, debug panels, comfort, calibration).</summary>
        Menu,
        /// <summary>Left stick click: crouch toggle (seated fallback for C; physical crouch otherwise).</summary>
        CrouchToggle,
        /// <summary>Right stick click: crawl toggle (seated fallback for X).</summary>
        CrawlToggle,
    }

    /// <summary>
    /// VR controller bindings, built in code like <see cref="DesktopInput"/> (OpenXR Oculus Touch / Quest Touch Pro /
    /// Touch Plus profiles all expose these usages). Raises <see cref="Pressed"/> with the hand; stick clicks drive the
    /// body's virtual crouch/crawl. <see cref="Simulate"/> lets tests and the XR Device Simulator press buttons.
    /// </summary>
    public sealed class VRInputMap : MonoBehaviour
    {
        InputAction _secL, _secR, _priL, _priR, _menu, _crouch, _crawl;
        VRBodyController _body;

        public static VRInputMap Instance { get; private set; }

        /// <summary>
        /// When true this frame, presses coming from the controllers are ignored (Simulate still passes). Used while a
        /// VR menu takes the simulator's number keys (1/2/3 choose options; the simulator also maps 1 = A/X, 2 = B/Y).
        /// </summary>
        public static Func<bool> SuppressDevice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => SuppressDevice = null;
        public event Action<VRButton, Handedness> Pressed;

        void Awake()
        {
            _secL = Btn("<XRController>{LeftHand}/{PrimaryButton}");
            _secR = Btn("<XRController>{RightHand}/{PrimaryButton}");
            _priL = Btn("<XRController>{LeftHand}/{SecondaryButton}");
            _priR = Btn("<XRController>{RightHand}/{SecondaryButton}");
            _menu = Btn("<XRController>{LeftHand}/{MenuButton}");
            _menu.AddBinding("<XRController>{LeftHand}/menu");
            _crouch = Btn("<XRController>{LeftHand}/{Primary2DAxisClick}");
            _crawl = Btn("<XRController>{RightHand}/{Primary2DAxisClick}");
            _body = GetComponentInChildren<VRBodyController>(true);
        }

        static InputAction Btn(string path) => new InputAction(null, InputActionType.Button, path);

        void OnEnable()
        {
            Instance = this;
            foreach (var a in All()) a.Enable();
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            foreach (var a in All()) a.Disable();
        }

        void OnDestroy()
        {
            foreach (var a in All()) a.Dispose();
        }

        InputAction[] All() => new[] { _secL, _secR, _priL, _priR, _menu, _crouch, _crawl };

        void Update()
        {
            if (SuppressDevice != null && SuppressDevice()) return;
            if (_secL.WasPressedThisFrame()) Simulate(VRButton.Secondary, Handedness.Left);
            if (_secR.WasPressedThisFrame()) Simulate(VRButton.Secondary, Handedness.Right);
            if (_priL.WasPressedThisFrame()) Simulate(VRButton.Primary, Handedness.Left);
            if (_priR.WasPressedThisFrame()) Simulate(VRButton.Primary, Handedness.Right);
            if (_menu.WasPressedThisFrame()) Simulate(VRButton.Menu, Handedness.Left);
            if (_crouch.WasPressedThisFrame()) Simulate(VRButton.CrouchToggle, Handedness.Left);
            if (_crawl.WasPressedThisFrame()) Simulate(VRButton.CrawlToggle, Handedness.Right);
        }

        /// <summary>Same path as a real button press.</summary>
        public void Simulate(VRButton button, Handedness hand)
        {
            if (button == VRButton.CrouchToggle && _body != null) _body.ToggleVirtualCrouch();
            if (button == VRButton.CrawlToggle && _body != null) _body.ToggleVirtualCrawl();
            Pressed?.Invoke(button, hand);
        }
    }
}
