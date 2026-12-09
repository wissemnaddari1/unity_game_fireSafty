using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace Project.FS.XR
{
    /// <summary>
    /// Is a real OpenXR headset running? True only when XR Management finished initialising a loader AND the
    /// loader's XRDisplaySubsystem is running (an OpenXR runtime with no headset attached fails the second test).
    /// <see cref="Decide"/> is the pure startup rule (menu choice &gt; command line &gt; inspector &gt; headset &gt; dev flag).
    /// </summary>
    public static class HeadsetDetector
    {
        public const string PrefKey = "platform.mode";        // 0 auto, 1 desktop, 2 vr
        public const string DevSimulatorPref = "dev.xrsim";   // 1 = XR Interaction Simulator when no headset (editor default), 0 = Desktop

        static readonly List<XRDisplaySubsystem> s_Displays = new List<XRDisplaySubsystem>(2);

        public static string LoaderName { get; private set; } = "none";

        public static bool HeadsetRunning()
        {
            var gs = XRGeneralSettings.Instance;
            var manager = gs != null ? gs.Manager : null;
            var loader = manager != null ? manager.activeLoader : null;
            LoaderName = loader != null ? loader.name : "none";
            if (manager == null || !manager.isInitializationComplete || loader == null) return false;
            var display = loader.GetLoadedSubsystem<XRDisplaySubsystem>();
            if (display != null) return display.running;
            SubsystemManager.GetSubsystems(s_Displays);
            for (int i = 0; i < s_Displays.Count; i++) if (s_Displays[i].running) return true;
            return false;
        }

        /// <summary>Menu choice stored in PlayerPrefs (null = automatic).</summary>
        public static StartupPlatform? MenuChoice
        {
            get
            {
                int v = PlayerPrefs.GetInt(PrefKey, 0);
                return v == 1 ? StartupPlatform.Desktop : v == 2 ? StartupPlatform.VR : (StartupPlatform?)null;
            }
            set
            {
                PlayerPrefs.SetInt(PrefKey, value == StartupPlatform.Desktop ? 1 : value == StartupPlatform.VR ? 2 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>
        /// Auto without a headset: the XR Interaction Simulator (VR driven by mouse + keyboard) in the Unity editor,
        /// Desktop in a build and in batch tests. The "dev.xrsim" PlayerPref overrides it (0 = Desktop, 1 = simulator).
        /// </summary>
        public static bool DevSimulatorFlag => PlayerPrefs.GetInt(DevSimulatorPref, SimulatorByDefault ? 1 : 0) == 1;

        public static bool SimulatorByDefault => Application.isEditor && !Application.isBatchMode;

        /// <summary>The startup platform (PlayerModeController swaps a forced VR without a headset for the simulator outside batch mode).</summary>
        public static StartupPlatform Decide(StartupPlatform? forced, string[] args, StartupPlatform inspector, bool headset, bool devSimulator)
        {
            StartupPlatform chosen = StartupPlatform.Auto;
            if (forced.HasValue && forced.Value != StartupPlatform.Auto) chosen = forced.Value;
            if (chosen == StartupPlatform.Auto && args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "-desktop", StringComparison.OrdinalIgnoreCase)) chosen = StartupPlatform.Desktop;
                    else if (string.Equals(a, "-vr", StringComparison.OrdinalIgnoreCase)) chosen = StartupPlatform.VR;
                    else if (string.Equals(a, "-xrsim", StringComparison.OrdinalIgnoreCase)) chosen = StartupPlatform.VRSimulator;
                }
            }
            if (chosen == StartupPlatform.Auto) chosen = inspector;
            if (chosen == StartupPlatform.Auto) return headset ? StartupPlatform.VR : (devSimulator ? StartupPlatform.VRSimulator : StartupPlatform.Desktop);
            return chosen;
        }
    }
}
