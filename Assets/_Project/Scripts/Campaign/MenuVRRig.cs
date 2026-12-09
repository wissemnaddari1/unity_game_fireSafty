using System;
using Project.Core;
using Project.FS.XR;
using UnityEngine;

namespace Project.Campaign
{
    /// <summary>
    /// The main menu in a headset: when the startup platform is VR (same rule as the game scene, see
    /// <see cref="HeadsetDetector.Decide"/>), the player rig is spawned standing in front of the menu wall and the flat
    /// menu camera is switched off; the menu itself becomes a diegetic panel (<see cref="VRCanvasPresenter"/>) pressed
    /// with a fingertip or the hand ray. Desktop keeps the fixed menu camera and the mouse.
    /// </summary>
    public sealed class MenuVRRig : MonoBehaviour
    {
        [SerializeField] GameObject rigPrefab;
        [SerializeField] Camera menuCamera;
        [SerializeField] Vector3 standAt = new Vector3(0f, 0f, -1.6f);
        [SerializeField] float yaw;

        public GameObject Rig { get; private set; }

        void Awake()
        {
            var forced = PlayerModeController.Override ?? HeadsetDetector.MenuChoice;
            var mode = HeadsetDetector.Decide(forced, Environment.GetCommandLineArgs(), StartupPlatform.Auto, HeadsetDetector.HeadsetRunning(), HeadsetDetector.DevSimulatorFlag);
            if (mode != StartupPlatform.VR && mode != StartupPlatform.VRSimulator) return;
            if (rigPrefab == null) { Debug.LogWarning("[Menu] VR startup but no rig prefab: menu stays flat."); return; }
            if (menuCamera != null) menuCamera.gameObject.SetActive(false);
            Rig = Instantiate(rigPrefab, standAt, Quaternion.Euler(0f, yaw, 0f));
            Rig.name = "PlayerRig";
            var pmc = Rig.GetComponentInChildren<PlayerModeController>(true);
            if (pmc != null && pmc.Platform == PlatformMode.VR) pmc.Warp(standAt, yaw);
        }
    }
}
