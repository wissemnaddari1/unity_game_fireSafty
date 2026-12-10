using System;
using Project.Core;
using Project.FS.XR;
using UnityEngine;

namespace Project.Campaign
{
    /// <summary>
    /// The main menu in a headset: when the startup platform is VR (same rule as the game scene, see
    /// <see cref="HeadsetDetector.Decide"/>), the player rig is spawned at a fixed spot facing the menu board on the
    /// wall (<see cref="boardDistance"/> ahead) and the flat menu camera is switched off; the menu itself becomes a
    /// diegetic panel (<see cref="VRCanvasPresenter"/>) pressed with a fingertip or the hand ray. Desktop keeps the
    /// fixed menu camera and the mouse.
    /// <para>The menu is a hub, not a level: stick movement and teleport are off (snap turn stays), and the walkable
    /// area in front of the board is closed by invisible walls and a ceiling, so neither the simulator's WASD (which
    /// moves the headset itself) nor walking for real can leave the platform and fall off it.</para>
    /// </summary>
    public sealed class MenuVRRig : MonoBehaviour
    {
        [SerializeField] GameObject rigPrefab;
        [SerializeField] Camera menuCamera;
        [SerializeField] Vector3 standAt = new Vector3(0f, 0f, 0f);
        [SerializeField] float yaw;
        [Tooltip("Distance from the spawn (eyes) to the menu board, and the board's centre height.")]
        [SerializeField] float boardDistance = 1.47f, boardHeight = 1.45f;
        [Tooltip("Walkable area around the spawn, in the spawn's frame: x = half width, y = behind, z = ahead (up to the menu wall, which closes that side).")]
        [SerializeField] Vector3 walkable = new Vector3(3.2f, 1.8f, 1.6f);
        [SerializeField] float ceiling = 2.6f;

        public GameObject Rig { get; private set; }
        /// <summary>Walkable floor rectangle (world XZ), for tests.</summary>
        public Bounds WalkableBounds { get; private set; }
        public Vector3 StandAt => standAt;
        public float Yaw => yaw;
        public Pose Board => new Pose(standAt + Rotation * Vector3.forward * boardDistance + Vector3.up * boardHeight, Rotation);
        Quaternion Rotation => Quaternion.Euler(0f, yaw, 0f);

        void Awake()
        {
            var forced = PlayerModeController.Override ?? HeadsetDetector.MenuChoice;
            var mode = HeadsetDetector.Decide(forced, Environment.GetCommandLineArgs(), StartupPlatform.Auto, HeadsetDetector.HeadsetRunning(), HeadsetDetector.DevSimulatorFlag);
            if (mode != StartupPlatform.VR && mode != StartupPlatform.VRSimulator) return;
            if (rigPrefab == null) { Debug.LogWarning("[Menu] VR startup but no rig prefab: menu stays flat."); return; }
            if (menuCamera != null) menuCamera.gameObject.SetActive(false);
            VRCanvasPresenter.Anchor("MainMenu", Board, this);
            BuildBounds();
            Rig = Instantiate(rigPrefab, standAt, Rotation);
            Rig.name = "PlayerRig";
            var pmc = Rig.GetComponentInChildren<PlayerModeController>(true);
            if (pmc != null && pmc.Platform == PlatformMode.VR) pmc.Warp(standAt, yaw);
            if (pmc != null) pmc.SetTravel(false);
        }

        void OnDestroy() => VRCanvasPresenter.Unanchor("MainMenu", this);

        /// <summary>
        /// Invisible back and side walls and a ceiling (Environment layer: they stop the body, the head and the hands).
        /// The front is the menu wall itself, so nothing invisible stands between the player and the board.
        /// </summary>
        void BuildBounds()
        {
            var root = new GameObject("VR_MenuBounds").transform;
            root.SetPositionAndRotation(standAt, Rotation);
            int env = LayerMask.NameToLayer("Environment");
            const float t = 0.3f, h = 4f;
            float w = walkable.x * 2f, depth = walkable.y + walkable.z, midZ = (walkable.z - walkable.y) * 0.5f;
            void Box(string n, Vector3 centre, Vector3 size)
            {
                var go = new GameObject(n, typeof(BoxCollider));
                if (env >= 0) go.layer = env;
                go.transform.SetParent(root, false);
                go.transform.localPosition = centre;
                go.GetComponent<BoxCollider>().size = size;
            }
            Box("Back", new Vector3(0f, h * 0.5f, -walkable.y - t * 0.5f), new Vector3(w + 2f * t, h, t));
            Box("Left", new Vector3(-walkable.x - t * 0.5f, h * 0.5f, midZ), new Vector3(t, h, depth));
            Box("Right", new Vector3(walkable.x + t * 0.5f, h * 0.5f, midZ), new Vector3(t, h, depth));
            Box("Ceiling", new Vector3(0f, ceiling + t * 0.5f, midZ), new Vector3(w, t, depth));
            Vector3 c = root.TransformPoint(new Vector3(0f, 0f, midZ));
            WalkableBounds = new Bounds(c, Rotation * new Vector3(w, 0f, depth));
            WalkableBounds = new Bounds(c, new Vector3(Mathf.Abs(WalkableBounds.size.x), ceiling, Mathf.Abs(WalkableBounds.size.z)));
        }
    }
}
