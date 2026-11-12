using System;
using Project.Core;
using UnityEngine;
using UnityEngine.XR.Management;

namespace Project.FS.XR
{
    public enum StartupPlatform { Auto, Desktop, VR, VRSimulator }

    /// <summary>
    /// Chooses VR (headset or XR Device Simulator) or desktop at startup and enables only the
    /// matching rig. Command line: -desktop, -vr, -xrsim. VR is always first person.
    /// Also offers Warp() used by Demo Mode to jump to any segment's spawn point.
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

        GameObject _simulatorInstance;

        public static PlayerModeController Instance { get; private set; }
        public PlatformMode Platform { get; private set; }
        public bool UsingSimulator { get; private set; }
        public string ActiveLoaderName { get; private set; } = "none";
        public GameObject XRRoot => xrRoot;
        public DesktopPlayerController Desktop => desktopController;

        public event Action<PlatformMode> PlatformChanged;

        /// <summary>Set before scene load (e.g. from the main menu) to force a platform.</summary>
        public static StartupPlatform? Override { get; set; }

        void Awake()
        {
            Instance = this;
            Apply(Resolve());
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        StartupPlatform Resolve()
        {
            if (Override.HasValue) return Override.Value;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "-desktop", StringComparison.OrdinalIgnoreCase)) return StartupPlatform.Desktop;
                if (string.Equals(a, "-vr", StringComparison.OrdinalIgnoreCase)) return StartupPlatform.VR;
                if (string.Equals(a, "-xrsim", StringComparison.OrdinalIgnoreCase)) return StartupPlatform.VRSimulator;
            }
            if (startup != StartupPlatform.Auto) return startup;
            return HeadsetActive() ? StartupPlatform.VR : StartupPlatform.Desktop;
        }

        bool HeadsetActive()
        {
            var gs = XRGeneralSettings.Instance;
            var loader = gs != null && gs.Manager != null ? gs.Manager.activeLoader : null;
            if (loader != null) ActiveLoaderName = loader.name;
            return loader != null;
        }

        public void Apply(StartupPlatform mode)
        {
            bool vr = mode == StartupPlatform.VR || mode == StartupPlatform.VRSimulator;
            UsingSimulator = mode == StartupPlatform.VRSimulator;
            Platform = vr ? PlatformMode.VR : PlatformMode.Desktop;

            if (xrRoot != null) xrRoot.SetActive(vr);
            if (desktopRoot != null) desktopRoot.SetActive(!vr);
            if (desktopCameraRoot != null) desktopCameraRoot.SetActive(!vr);
            if (cameraSwitcher != null) cameraSwitcher.SetPlatform(Platform);

            if (UsingSimulator && _simulatorInstance == null && xrDeviceSimulatorPrefab != null)
                _simulatorInstance = Instantiate(xrDeviceSimulatorPrefab);
            if (!UsingSimulator && _simulatorInstance != null)
            {
                Destroy(_simulatorInstance);
                _simulatorInstance = null;
            }

            PlayerLocator.IsVR = vr;
            PlayerLocator.Head = Head;
            PlayerLocator.Body = vr ? (xrRoot != null ? xrRoot.transform : transform)
                                    : (desktopController != null ? desktopController.transform : transform);

            DecisionLog.Shared.Add("PLATFORM", vr ? (UsingSimulator ? "VR-Simulator" : "VR") : "Desktop");
            PlatformChanged?.Invoke(Platform);
        }

        /// <summary>Moves whichever rig is active to a world position/yaw (Demo Mode, level start).</summary>
        public void Warp(Vector3 position, float yaw)
        {
            if (Platform == PlatformMode.VR && xrRoot != null)
            {
                xrRoot.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            }
            else if (desktopController != null)
            {
                desktopController.Warp(position, yaw);
            }
        }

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
                    var cam = xrRoot != null ? xrRoot.GetComponentInChildren<Camera>() : null;
                    return cam != null ? cam.transform : transform;
                }
                return desktopController != null && desktopController.LookPivot != null ? desktopController.LookPivot : transform;
            }
        }
    }
}
