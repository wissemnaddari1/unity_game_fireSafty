using System;
using Project.Core;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace Project.FS.XR
{
    public enum StartupPlatform { Auto, Desktop, VR, VRSimulator }

    /// <summary>
    /// Chooses VR or Desktop at startup and enables only the matching rig. Auto = VR when an OpenXR headset is
    /// running (loader initialised + XRDisplaySubsystem running, see <see cref="HeadsetDetector"/>), Desktop
    /// otherwise; in the Unity editor, without a headset, the XR Interaction Simulator (see <see cref="HeadsetDetector.DevSimulatorFlag"/>). The main menu can force either mode;
    /// command line -desktop / -vr / -xrsim. In VR the desktop body (avatar, first-person arms, third-person
    /// camera) is disabled: the player is only the head camera, two hands and an invisible capsule.
    /// Warp() places the player for Demo Mode and level starts (VR: the head lands on the spawn, facing its yaw).
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class PlayerModeController : MonoBehaviour
    {
        [SerializeField] StartupPlatform startup = StartupPlatform.Auto;
        [SerializeField] GameObject xrRoot;
        [SerializeField] GameObject desktopRoot;
        [SerializeField] GameObject desktopCameraRoot;
        [SerializeField] GameObject xrDeviceSimulatorPrefab;
        [SerializeField] CameraModeSwitcher cameraSwitcher;
        [SerializeField] DesktopPlayerController desktopController;
        [Tooltip("Auto mode keeps looking for a headset this long after start (OpenXR sessions can start late).")]
        [SerializeField] float lateDetectSeconds = 3f;

        GameObject _simulatorInstance;
        float _lateDetectUntil;
        bool _autoChosen;

        public static PlayerModeController Instance { get; private set; }
        public PlatformMode Platform { get; private set; }
        public bool UsingSimulator { get; private set; }
        /// <summary>The keyboard / mouse XR simulator drives the rig (controllers only, no hand tracking).</summary>
        public static bool SimulatorActive { get; private set; }
        public string ActiveLoaderName => HeadsetDetector.LoaderName;
        public GameObject XRRoot => xrRoot;
        public DesktopPlayerController Desktop => desktopController;
        public XROrigin Origin => xrRoot != null ? xrRoot.GetComponentInChildren<XROrigin>(true) : null;
        public VRBodyController VRBody => xrRoot != null ? xrRoot.GetComponentInChildren<VRBodyController>(true) : null;

        public event Action<PlatformMode> PlatformChanged;
        public static event Action<PlatformMode> AnyPlatformChanged;

        /// <summary>Set before scene load (tests, demo) to force a platform; wins over the menu choice.</summary>
        public static StartupPlatform? Override { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Override = null; AnyPlatformChanged = null; SimulatorActive = false; }

        void Awake()
        {
            Instance = this;
            bool headset = HeadsetDetector.HeadsetRunning();
            var forced = Override ?? HeadsetDetector.MenuChoice;
            var mode = HeadsetDetector.Decide(forced, Environment.GetCommandLineArgs(), startup, headset, HeadsetDetector.DevSimulatorFlag);
            // A forced VR without a headset is still playable through the simulator (batch tests drive poses directly).
            if (mode == StartupPlatform.VR && !headset && !Application.isBatchMode) mode = StartupPlatform.VRSimulator;
            // Auto picked Desktop or the simulator: a headset that starts late still takes over.
            _autoChosen = !forced.HasValue && startup == StartupPlatform.Auto && (mode == StartupPlatform.Desktop || mode == StartupPlatform.VRSimulator);
            _lateDetectUntil = Time.unscaledTime + lateDetectSeconds;
            Apply(mode);
        }

        void Update()
        {
            if (!_autoChosen) return;
            if (Time.unscaledTime > _lateDetectUntil) { _autoChosen = false; return; }
            if (HeadsetDetector.HeadsetRunning())
            {
                _autoChosen = false;
                var spawnPos = PlayerLocator.Body != null ? PlayerLocator.Body.position : transform.position;
                float yaw = desktopController != null ? desktopController.Yaw : transform.eulerAngles.y;
                Apply(StartupPlatform.VR);
                Warp(spawnPos, yaw);
            }
        }

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; KeyInput.KeyboardDrivesSimulator = false; }
        }

        public void Apply(StartupPlatform mode)
        {
            bool vr = mode == StartupPlatform.VR || mode == StartupPlatform.VRSimulator;
            UsingSimulator = mode == StartupPlatform.VRSimulator;
            SimulatorActive = UsingSimulator;
            KeyInput.KeyboardDrivesSimulator = UsingSimulator;
            VRAssist.OneHand = UsingSimulator; // one controller at a time: one-hand assists
            Platform = vr ? PlatformMode.VR : PlatformMode.Desktop;

            // Desktop root holds the avatar mesh, first-person arms, CharacterController and Cinemachine cameras:
            // all of it goes in VR (no body, no floating blocks; one AudioListener).
            if (desktopRoot != null) desktopRoot.SetActive(!vr);
            if (desktopCameraRoot != null) desktopCameraRoot.SetActive(!vr);
            if (xrRoot != null) xrRoot.SetActive(vr);
            if (cameraSwitcher != null) cameraSwitcher.SetPlatform(Platform);
            // Real headset vs simulator changes where the eye height comes from (runtime floor vs camera offset).
            var body = vr ? VRBody : null;
            if (body != null) body.ApplyTrackingMode(ComfortSettings.Current.seated);

            if (UsingSimulator && _simulatorInstance == null && xrDeviceSimulatorPrefab != null)
            {
                // Built under an inactive holder so its device manager wakes with hand tracking off: the simulated
                // hand subsystem would otherwise report tracked hands and the VR hand models would follow joints the
                // controllers never move (the hand left behind in the scene), with the interactors still on the controllers.
                var holder = new GameObject("SimulatorHolder");
                holder.SetActive(false);
                _simulatorInstance = Instantiate(xrDeviceSimulatorPrefab, holder.transform);
                foreach (var lm in _simulatorInstance.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.SimulatedDeviceLifecycleManager>(true))
                    lm.handTrackingCapability = false;
                _simulatorInstance.transform.SetParent(null, false);
                Destroy(holder);
                _simulatorInstance.AddComponent<VRSimulatorLimits>(); // no flying on the up/down keys
                _simulatorInstance.AddComponent<VRSimulatorHands>(); // T / Y select each hand, latched grip per hand
                _simulatorInstance.AddComponent<VRSimulatorCheatSheet>(); // its real key bindings, on screen (F12)
            }
            if (!UsingSimulator && _simulatorInstance != null)
            {
                Destroy(_simulatorInstance);
                _simulatorInstance = null;
            }

            PlayerLocator.IsVR = vr;
            PlayerLocator.Head = Head;
            VRUIInput.Apply(vr); // VR: XR UI Input Module (rays + poke); Desktop: mouse
            PlayerLocator.Body = vr ? (xrRoot != null ? xrRoot.transform : transform)
                                    : (desktopController != null ? desktopController.transform : transform);

            DecisionLog.Shared.Add("PLATFORM", vr ? (UsingSimulator ? "VR-Simulator" : "VR") : "Desktop", DecisionSeverity.Info, HeadsetDetector.LoaderName);
            PlatformChanged?.Invoke(Platform);
            AnyPlatformChanged?.Invoke(Platform);
        }

        /// <summary>Moves whichever rig is active to a world position (floor) and yaw (Demo Mode, level start).</summary>
        public void Warp(Vector3 position, float yaw)
        {
            if (Platform == PlatformMode.VR && xrRoot != null)
            {
                var body = VRBody;
                if (body != null) body.WarpHeadTo(position, yaw);
                else xrRoot.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            }
            else if (desktopController != null)
            {
                desktopController.Warp(position, yaw);
            }
        }

        /// <summary>
        /// Stick movement and teleport on or off (snap turn and the player's own steps stay): off in the main menu,
        /// a hub with nowhere to go.
        /// </summary>
        public void SetTravel(bool on)
        {
            if (xrRoot == null) return;
            foreach (var p in xrRoot.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>(true))
                if (p is UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement.ContinuousMoveProvider
                    || p is UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation.TeleportationProvider)
                    p.enabled = on;
            TravelEnabled = on;
        }

        public bool TravelEnabled { get; private set; } = true;

        public void Warp(Transform spawn)
        {
            if (spawn != null) Warp(spawn.position, spawn.eulerAngles.y);
        }

        /// <summary>Current head transform in either platform (for hazard/smoke checks).</summary>
        public Transform Head
        {
            get
            {
                if (Platform == PlatformMode.VR)
                {
                    var origin = Origin;
                    if (origin != null && origin.Camera != null) return origin.Camera.transform;
                    var cam = xrRoot != null ? xrRoot.GetComponentInChildren<Camera>(true) : null;
                    return cam != null ? cam.transform : transform;
                }
                return desktopController != null && desktopController.LookPivot != null ? desktopController.LookPivot : transform;
            }
        }
    }
}
