using Project.Core;
using Project.FS.XR;
using Unity.Cinemachine;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Project.EditorTools
{
    /// <summary>
    /// Builds Assets/_Project/Prefabs/Player/PlayerRig.prefab:
    ///  - XR Origin (XRI Starter Assets rig: controllers, teleport, snap turn, grab) + ComfortApplier
    ///  - Desktop player: CharacterController, first-person arms, placeholder humanoid avatar,
    ///    Cinemachine first-person and third-person (shoulder, collision) cameras
    ///  - PlayerModeController picking VR / XR Interaction Simulator / desktop at runtime
    ///  - FS-T1 debug panel (F1)
    /// </summary>
    public static class PlayerRigBuilder
    {
        public const string PrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";

        struct AvatarParts
        {
            public Transform Root, Hips, Spine, Head, LShoulder, RShoulder, LElbow, RElbow, LHip, RHip, LKnee, RKnee, HandMount;
            public Renderer[] Renderers;
        }

        [MenuItem("Tools/Characters/Build Player Rig", priority = 10)]
        public static GameObject Build()
        {
            var root = new GameObject("PlayerRig");
            var mode = root.AddComponent<PlayerModeController>();

            // ---------- XR ----------
            GameObject xr = BuildXR(root.transform);
            var simulator = FindPrefab("XR Interaction Simulator") ?? FindPrefab("XR Device Simulator");

            // ---------- desktop camera (driven by Cinemachine) ----------
            var camGo = new GameObject("DesktopCamera");
            camGo.transform.SetParent(root.transform, false);
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 300f;
            cam.fieldOfView = 70f;
            camGo.AddComponent<AudioListener>();
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var brain = camGo.AddComponent<CinemachineBrain>();
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.35f);

            // ---------- desktop player ----------
            var player = new GameObject("DesktopPlayer");
            player.transform.SetParent(root.transform, false);
            int playerLayer = ProjectSetup.Layer("Player");
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.28f; cc.center = new Vector3(0f, 0.92f, 0f);
            cc.stepOffset = 0.35f; cc.slopeLimit = 45f; cc.skinWidth = 0.03f;
            var input = player.AddComponent<DesktopInput>();
            var controller = player.AddComponent<DesktopPlayerController>();
            var interactor = player.AddComponent<DesktopInteractor>();
            var switcher = player.AddComponent<CameraModeSwitcher>();

            var lookPivot = EditorKit.Pivot("LookPivot", player.transform, new Vector3(0f, 1.65f, 0f));

            // First-person Cinemachine camera: no procedural components, rides the look pivot.
            var fpCamGo = new GameObject("CM_FirstPerson");
            fpCamGo.transform.SetParent(lookPivot, false);
            var fpCam = fpCamGo.AddComponent<CinemachineCamera>();
            fpCam.Lens.FieldOfView = 72f;
            fpCam.Lens.NearClipPlane = 0.03f;

            // Third-person shoulder camera with obstacle avoidance.
            var tpCamGo = new GameObject("CM_ThirdPerson");
            tpCamGo.transform.SetParent(root.transform, false);
            var tpCam = tpCamGo.AddComponent<CinemachineCamera>();
            tpCam.Lens.FieldOfView = 62f;
            tpCam.Lens.NearClipPlane = 0.05f;
            tpCam.Follow = lookPivot;
            var tpf = tpCamGo.AddComponent<CinemachineThirdPersonFollow>();
            tpf.ShoulderOffset = new Vector3(0.6f, 0.1f, 0f);
            tpf.VerticalArmLength = 0.3f;
            tpf.CameraSide = 1f;
            tpf.CameraDistance = 3.0f;
            tpf.Damping = new Vector3(0.05f, 0.15f, 0.15f);
            var avoid = tpf.AvoidObstacles;
            avoid.Enabled = true;
            avoid.CameraRadius = 0.15f;
            int envMask = ~0;
            if (playerLayer >= 0) envMask &= ~(1 << playerLayer);
            int interactable = ProjectSetup.Layer("Interactable");
            if (interactable >= 0) envMask &= ~(1 << interactable);
            avoid.CollisionFilter = envMask;
            tpf.AvoidObstacles = avoid;
            tpCamGo.SetActive(false);

            // First-person arms.
            var arms = BuildFirstPersonArms(lookPivot, out Transform rightArm, out Transform leftArm, out Transform fpHandMount, out HandPoser rightHand, out HandPoser leftHand);
            var fpArms = arms.AddComponent<FirstPersonArms>();
            arms.SetActive(false); // CameraModeSwitcher enables it in first person

            // Avatar (third person body / first person shadow).
            // Humanoid character (B5) when built, else the B1 multi-part placeholder.
            var avatar = BuildHumanoidAvatar(player.transform, out bool humanoid);
            if (!humanoid) avatar = BuildAvatar(player.transform);
            var facing = avatar.Root.gameObject.AddComponent<AvatarFacing>();
            var proc = humanoid ? null : avatar.Root.gameObject.AddComponent<ProceduralAvatarAnimator>();
            if (humanoid)
            {
                var pa = avatar.Root.GetComponent<Project.AI.PlayerAvatarAnimator>();
                EditorKit.Wire(pa, "controller", controller);
                EditorKit.Wire(pa, "interactor", interactor);
            }

            var handAnchor = EditorKit.Pivot("HandAnchor", fpHandMount, Vector3.zero);

            // ---------- wiring ----------
            EditorKit.Wire(controller, "input", input);
            EditorKit.Wire(controller, "lookPivot", lookPivot);
            if (playerLayer >= 0) EditorKit.SetLayerRecursive(player, playerLayer);
            var headroom = new SerializedObject(controller);
            headroom.FindProperty("headroomMask").intValue = envMask;
            headroom.ApplyModifiedPropertiesWithoutUndo();

            EditorKit.Wire(interactor, "input", input);
            EditorKit.Wire(interactor, "viewOrigin", camGo.transform);
            EditorKit.Wire(interactor, "attachPoint", handAnchor);
            EditorKit.Wire(interactor, "reachOrigin", avatar.Spine);
            var im = new SerializedObject(interactor);
            im.FindProperty("mask").intValue = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;
            im.ApplyModifiedPropertiesWithoutUndo();

            EditorKit.Wire(switcher, "input", input);
            EditorKit.Wire(switcher, "firstPersonCamera", fpCamGo);
            EditorKit.Wire(switcher, "thirdPersonCamera", tpCamGo);
            EditorKit.WireArray(switcher, "avatarRenderers", avatar.Renderers);
            EditorKit.Wire(switcher, "firstPersonArms", arms);
            EditorKit.Wire(switcher, "handAnchor", handAnchor);
            EditorKit.Wire(switcher, "firstPersonHandMount", fpHandMount);
            EditorKit.Wire(switcher, "thirdPersonHandMount", avatar.HandMount);

            EditorKit.Wire(fpArms, "controller", controller);
            EditorKit.Wire(fpArms, "interactor", interactor);
            EditorKit.Wire(fpArms, "input", input);
            EditorKit.Wire(fpArms, "rightArm", rightArm);
            EditorKit.Wire(fpArms, "leftArm", leftArm);
            EditorKit.Wire(fpArms, "rightHand", rightHand);
            EditorKit.Wire(fpArms, "leftHand", leftHand);

            EditorKit.Wire(facing, "controller", controller);
            EditorKit.Wire(facing, "cameraMode", switcher);
            EditorKit.Wire(facing, "interactor", interactor);

            if (proc != null) EditorKit.Wire(proc, "controller", controller);
            if (proc != null) EditorKit.Wire(proc, "facing", facing);
            if (proc != null) EditorKit.Wire(proc, "interactor", interactor);
            if (proc != null) EditorKit.Wire(proc, "hips", avatar.Hips);
            if (proc != null) EditorKit.Wire(proc, "spine", avatar.Spine);
            if (proc != null) EditorKit.Wire(proc, "head", avatar.Head);
            if (proc != null) EditorKit.Wire(proc, "leftShoulder", avatar.LShoulder);
            if (proc != null) EditorKit.Wire(proc, "rightShoulder", avatar.RShoulder);
            if (proc != null) EditorKit.Wire(proc, "leftElbow", avatar.LElbow);
            if (proc != null) EditorKit.Wire(proc, "rightElbow", avatar.RElbow);
            if (proc != null) EditorKit.Wire(proc, "leftHip", avatar.LHip);
            if (proc != null) EditorKit.Wire(proc, "rightHip", avatar.RHip);
            if (proc != null) EditorKit.Wire(proc, "leftKnee", avatar.LKnee);
            if (proc != null) EditorKit.Wire(proc, "rightKnee", avatar.RKnee);

            EditorKit.Wire(mode, "xrRoot", xr);
            EditorKit.Wire(mode, "desktopRoot", player);
            EditorKit.Wire(mode, "desktopCameraRoot", camGo);
            EditorKit.Wire(mode, "xrDeviceSimulatorPrefab", simulator);
            EditorKit.Wire(mode, "cameraSwitcher", switcher);
            EditorKit.Wire(mode, "desktopController", controller);

            // FS-T1 debug panel.
            var dbgGo = new GameObject("Debug_FS-T1");
            dbgGo.transform.SetParent(root.transform, false);
            var dbg = dbgGo.AddComponent<XRDebugPanel>();
            EditorKit.SetString(dbg, "taskCode", "FS-T1");
            EditorKit.SetString(dbg, "title", "VR setup / interaction");
            var dso = new SerializedObject(dbg);
            dso.FindProperty("toggleKey").intValue = (int)Key.F1;
            dso.ApplyModifiedPropertiesWithoutUndo();
            EditorKit.Wire(dbg, "mode", mode);
            EditorKit.Wire(dbg, "desktop", controller);
            EditorKit.Wire(dbg, "cameraMode", switcher);
            EditorKit.Wire(dbg, "interactor", interactor);

            EditorKit.EnsureFolder("Assets/_Project/Prefabs/Player");
            bool hasOrigin = xr.GetComponentInChildren<XROrigin>(true) != null;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("[PlayerRigBuilder] Saved " + PrefabPath + (hasOrigin ? " (XR Origin OK)" : " (no XR Origin!)") +
                      (simulator != null ? " (" + simulator.name + " OK)" : " (no simulator)"));
            return prefab;
        }

        /// <summary>Rebuilds the rig prefab, then makes sure the game scene holds exactly one instance at the office spawn.</summary>
        [MenuItem("Tools/Characters/Build Player Rig + Refresh Scene", priority = 11)]
        public static void BuildAndRefreshScene()
        {
            var prefab = Build();
            const string scenePath = "Assets/_Project/Scenes/FireBuilding.unity";
            if (!System.IO.File.Exists(scenePath)) return;
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            Vector3 pos = Vector3.zero; Quaternion rot = Quaternion.identity; bool found = false;
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == "Spawn_Office" || go.transform.Find("Spawn_Office") != null)
                {
                    var t = go.name == "Spawn_Office" ? go.transform : go.transform.Find("Spawn_Office");
                    pos = t.position; rot = t.rotation; found = true;
                }
            }
            if (!found)
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                    if (t.name == "Spawn_Office") { pos = t.position; rot = t.rotation; found = true; break; }
            foreach (var go in scene.GetRootGameObjects())
                if (PrefabUtility.GetCorrespondingObjectFromSource(go) == prefab || go.name == "PlayerRig") Object.DestroyImmediate(go);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            rig.transform.SetPositionAndRotation(pos, rot);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[PlayerRigBuilder] FireBuilding refreshed with the new rig" + (found ? " at Spawn_Office" : " (no Spawn_Office found!)"));
        }

        static GameObject FindPrefab(string name)
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == name)
                    return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            return null;
        }

        static GameObject BuildXR(Transform parent)
        {
            var starter = FindPrefab("XR Origin (XR Rig)");
            GameObject xr;
            if (starter != null)
            {
                xr = (GameObject)PrefabUtility.InstantiatePrefab(starter, parent);
                xr.name = "XR Origin (XR Rig)";
            }
            else
            {
                Debug.LogWarning("[PlayerRigBuilder] XRI Starter Assets not imported: building a minimal XR Origin " +
                                 "(head tracking only). Run Tools > Setup > 2 then rebuild for controllers/teleport.");
                xr = new GameObject("XR Origin (minimal)");
                xr.transform.SetParent(parent, false);
                var origin = xr.AddComponent<XROrigin>();
                var offset = EditorKit.Pivot("Camera Offset", xr.transform, Vector3.zero);
                var camGo = new GameObject("Main Camera");
                camGo.transform.SetParent(offset, false);
                camGo.tag = "MainCamera";
                var cam = camGo.AddComponent<Camera>();
                cam.nearClipPlane = 0.02f;
                camGo.AddComponent<AudioListener>();
                camGo.AddComponent<UniversalAdditionalCameraData>();
                var tpd = camGo.AddComponent<TrackedPoseDriver>();
                tpd.positionInput = new InputActionProperty(new InputAction("HeadPos", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
                tpd.rotationInput = new InputActionProperty(new InputAction("HeadRot", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
                origin.Camera = cam;
                origin.CameraFloorOffsetObject = offset.gameObject;
            }
            var applier = xr.AddComponent<ComfortApplier>();
            EditorKit.Wire(applier, "origin", xr.GetComponentInChildren<XROrigin>(true));
            ConfigureGrounding(xr);
            xr.SetActive(false); // PlayerModeController enables it in VR
            return xr;
        }

        /// <summary>
        /// V1 grounding: Floor tracking origin, an invisible capsule that follows the head (VRBodyController),
        /// yaw-only stick movement (no flying), our own gravity/ground snap instead of XRI's gravity/jump/climb/
        /// grab-move (those could lift the rig), teleport onto every floor, a head-locked fade sphere.
        /// </summary>
        static void ConfigureGrounding(GameObject xr)
        {
            var origin = xr.GetComponentInChildren<XROrigin>(true);
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            origin.CameraYOffset = 0f;
            var cc = origin.GetComponent<CharacterController>();
            if (cc == null) cc = origin.gameObject.AddComponent<CharacterController>();
            cc.radius = 0.18f; cc.stepOffset = 0.35f; cc.slopeLimit = 45f; cc.skinWidth = 0.02f; cc.height = 1.65f;
            cc.center = new Vector3(0f, 0.845f, 0f);

            foreach (var t in xr.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n == "Gravity" || n == "Jump" || n == "Climb" || n == "Grab Move" || n == "Climb Teleport") t.gameObject.SetActive(false);
            }
            foreach (var move in xr.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement.ContinuousMoveProvider>(true))
            {
                move.enableFly = false;
                move.forwardSource = origin.Camera != null ? origin.Camera.transform : null;
                EditorUtility.SetDirty(move);
            }

            int envMask = ~0;
            foreach (var l in new[] { "Player", "NPC", "Fire", "Smoke", "UI", "Ignore Raycast", "TransparentFX" })
            {
                int li = LayerMask.NameToLayer(l);
                if (li >= 0) envMask &= ~(1 << li);
            }
            var body = origin.gameObject.AddComponent<VRBodyController>();
            EditorKit.Wire(body, "origin", origin);
            var bso = new SerializedObject(body);
            bso.FindProperty("environmentMask").intValue = envMask;
            bso.ApplyModifiedPropertiesWithoutUndo();

            int teleMask = envMask; // walls, furniture and doors (Interactable) block the arc
            var tele = origin.gameObject.AddComponent<VRTeleportSurfaces>();
            var tso = new SerializedObject(tele);
            tso.FindProperty("teleportRaycastMask").intValue = teleMask;
            tso.ApplyModifiedPropertiesWithoutUndo();

            // Fade sphere around the eyes.
            if (origin.Camera != null)
            {
                var fadeGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                fadeGo.name = "ScreenFade";
                Object.DestroyImmediate(fadeGo.GetComponent<Collider>());
                fadeGo.transform.SetParent(origin.Camera.transform, false);
                fadeGo.transform.localScale = Vector3.one * 0.3f;
                var mr = fadeGo.GetComponent<MeshRenderer>();
                mr.sharedMaterial = FadeMaterial();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.enabled = false;
                var fade = fadeGo.AddComponent<ScreenFade>();
                EditorKit.Wire(fade, "sphere", mr);
                EditorKit.Wire(body, "fade", fade);
                origin.Camera.nearClipPlane = 0.02f;
            }
            xr.AddComponent<VRInputMap>();
            BuildHandPoses();
            BuildVRHands(xr, origin);
            xr.AddComponent<VRRigSetup>();
            xr.AddComponent<VRActionRouter>();
            origin.gameObject.AddComponent<VRBeltSockets>();
        }

        // ------------------------------------------------------------------ V2: VR hands

        const string HandPoseDir = "Assets/_Project/Resources/HandPoses";

        /// <summary>
        /// Grab poses (right hand, in the item's grip frame: +Y up, +Z item forward). Controller convention (OpenXR grip):
        /// +Z where the straightened index points, +Y toward the thumb, +X to the right (back of the right hand / palm
        /// of the left), origin = palm centre. Left hands use the mirror image (HandPoseAsset.Mirror).
        /// </summary>
        [MenuItem("Tools/VR/Build Hand Poses", priority = 30)]
        public static void BuildHandPoses()
        {
            EditorKit.EnsureFolder(HandPoseDir);
            //      kind              thumb index middle ring little  palm position (m)              rotation (deg)        squeeze
            Pose("Default",           0.55f, 0.80f, 0.85f, 0.85f, 0.85f, new Vector3(0.025f, 0f, 0f), Vector3.zero, 0.15f);
            Pose("Extinguisher",      0.60f, 0.85f, 0.92f, 0.92f, 0.92f, new Vector3(0.028f, -0.005f, 0f), Vector3.zero, 0.10f);
            Pose("Hose",              0.55f, 0.45f, 0.88f, 0.92f, 0.92f, new Vector3(0.022f, -0.035f, -0.03f), new Vector3(-12f, 0f, 0f), 0.45f);
            Pose("PinRing",           0.62f, 0.62f, 0.85f, 0.88f, 0.88f, new Vector3(0.02f, -0.015f, -0.045f), Vector3.zero, 0.05f);
            // Corners of the top edge (x = +-0.6 m of the 1.2 m blanket, grip frame 6 cm under the edge): right hand on the
            // right corner, left hand (mirror) on the left one, whatever the order they grab it.
            Pose("BlanketCorner",     0.58f, 0.70f, 0.78f, 0.82f, 0.82f, new Vector3(0.6f, 0.04f, 0.1f), Vector3.zero, 0.10f);
            Pose("Case",              0.62f, 0.90f, 0.95f, 0.95f, 0.95f, new Vector3(0.028f, -0.01f, 0f), Vector3.zero, 0.05f);
            Pose("AED",               0.62f, 0.90f, 0.95f, 0.95f, 0.95f, new Vector3(0.028f, -0.01f, 0f), Vector3.zero, 0.05f);
            Pose("Phone",             0.45f, 0.50f, 0.65f, 0.75f, 0.80f, new Vector3(0.025f, 0f, -0.01f), Vector3.zero, 0.05f);
            Pose("DoorHandle",        0.58f, 0.80f, 0.86f, 0.88f, 0.88f, new Vector3(0.025f, -0.01f, 0f), Vector3.zero, 0.10f);
            Pose("SmallItem",         0.52f, 0.62f, 0.68f, 0.72f, 0.76f, new Vector3(0.022f, -0.01f, -0.01f), Vector3.zero, 0.10f);
            AssetDatabase.SaveAssets();
        }

        static void Pose(string kind, float t, float i, float m, float r, float l, Vector3 pos, Vector3 euler, float squeeze)
        {
            string path = HandPoseDir + "/" + kind + ".asset";
            var a = AssetDatabase.LoadAssetAtPath<HandPoseAsset>(path);
            bool create = a == null;
            if (create) a = ScriptableObject.CreateInstance<HandPoseAsset>();
            a.thumb = t; a.index = i; a.middle = m; a.ring = r; a.little = l;
            a.rightPosition = pos; a.rightEuler = euler; a.squeeze = squeeze;
            if (create) AssetDatabase.CreateAsset(a, path); else EditorUtility.SetDirty(a);
        }

        /// <summary>
        /// The starter casters only see Default (near: mask 1) / Default|UI|31 (far), but every piece of equipment, door
        /// and victim lives on the Interactable / NPC layers: nothing was grabbable in VR. Near grab, poke and far ray now
        /// see Interactable + NPC; the far ray also hits Environment so walls occlude it. Teleport keeps its own mask.
        /// </summary>
        static void WidenInteractionMasks(Transform ctrl)
        {
            int add = 0;
            foreach (var l in new[] { "Interactable", "NPC" }) { int li = LayerMask.NameToLayer(l); if (li >= 0) add |= 1 << li; }
            int env = LayerMask.NameToLayer("Environment");
            foreach (var mb in ctrl.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation.TeleportationProvider>() != null) continue;
                if (mb.gameObject.name.Contains("Teleport")) continue;
                var so = new SerializedObject(mb);
                bool changed = false;
                foreach (var name in new[] { "m_PhysicsLayerMask", "m_RaycastMask" })
                {
                    var prop = so.FindProperty(name);
                    if (prop == null || prop.propertyType != SerializedPropertyType.LayerMask) continue;
                    int v = prop.intValue | add;
                    if (name == "m_RaycastMask" && env >= 0) v |= 1 << env;
                    if (v != prop.intValue) { prop.intValue = v; changed = true; }
                }
                if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        /// <summary>
        /// Realistic hands replace the controller models: a VRHand per side under Camera Offset (follows the tracked
        /// controller, stopped by geometry), the rigged XR Hands model with skin ending at the wrist (floating hands:
        /// no forearm, sleeve, cuff or watch; the open wrist is closed by a cap mesh),
        /// the grab attach (the near-far interactor's attach controller follows it), the poke point on the index tip,
        /// and XR Hands skeleton driving when hand tracking is active.
        /// </summary>
        static void BuildVRHands(GameObject xr, XROrigin origin)
        {
            var skin = EditorKit.Mat("Skin_Medium", new Color(0.80f, 0.60f, 0.46f), 0.45f);
            Transform space = origin.CameraFloorOffsetObject != null ? origin.CameraFloorOffsetObject.transform : origin.transform;
            // The starter modality manager deactivates the controllers when no controller is tracked and has no hand
            // objects: with hand tracking (Hand Interaction profile drives the same controllers) nothing could grab.
            foreach (var mm in xr.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager>(true))
                mm.enabled = false;
            int playerLayer = ProjectSetup.Layer("Player");
            int block = ~0;
            foreach (var l in new[] { "Player", "Fire", "Smoke", "UI", "Ignore Raycast", "TransparentFX", "Teleport" })
            {
                int li = LayerMask.NameToLayer(l);
                if (li >= 0) block &= ~(1 << li);
            }
            foreach (bool right in new[] { false, true })
            {
                string side = right ? "Right" : "Left", s = right ? "R" : "L";
                Transform ctrl = FindDeep(xr.transform, side + " Controller");
                if (ctrl == null) { Debug.LogWarning("[PlayerRigBuilder] no " + side + " Controller: VR hand skipped"); continue; }
                ctrl.gameObject.SetActive(true);
                var nearFar = ctrl.GetComponentInChildren<NearFarInteractor>(true);
                var poke = ctrl.GetComponentInChildren<XRPokeInteractor>(true);
                if (poke != null) foreach (var r in poke.GetComponentsInChildren<Renderer>(true)) r.enabled = false; // the index fingertip is the poke visual
                WidenInteractionMasks(ctrl);

                // Controller models off (interactors and their line visuals stay).
                var hidden = new System.Text.StringBuilder();
                foreach (var t in ctrl.GetComponentsInChildren<Transform>(true))
                {
                    if (t == ctrl || !t.name.Contains("Controller") || t.name.Contains("Stabilized")) continue;
                    if (t.GetComponentInChildren<XRBaseInteractor>(true) != null) continue;
                    if (t.GetComponentInChildren<Renderer>(true) == null) continue;
                    t.gameObject.SetActive(false);
                    hidden.Append(t.name).Append(' ');
                }

                var handGo = new GameObject("VRHand_" + s);
                handGo.transform.SetParent(space, false);
                var rb = handGo.AddComponent<Rigidbody>();
                rb.isKinematic = true; rb.useGravity = false;
                var palm = handGo.AddComponent<SphereCollider>();
                palm.radius = 0.05f; // > sweep radius 0.04: touching / punching a control overlaps it palm.center = new Vector3(right ? -0.01f : 0.01f, 0f, 0.01f);
                palm.isTrigger = true; // touch volume; walls stop the hand by its sweep, it never shoves props it releases

                // Wrist pivot: fingers along +Z (controller forward), back of the hand toward +X (right) / -X (left).
                var wrist = EditorKit.Pivot("Wrist", handGo.transform, new Vector3(right ? 0.022f : -0.022f, -0.012f, -0.075f), new Vector3(0f, 0f, right ? -90f : 90f));
                var poser = HandModel(wrist, s, right, skin); // floating hand: ends at the wrist (capped)
                var grip = EditorKit.Pivot("GripAttach", handGo.transform, Vector3.zero);

                var events = handGo.AddComponent<XRHandTrackingEvents>();
                events.handedness = right ? UnityEngine.XR.Hands.Handedness.Right : UnityEngine.XR.Hands.Handedness.Left;
                XRHandSkeletonDriver driver = null;
                if (poser != null)
                {
                    driver = poser.gameObject.AddComponent<XRHandSkeletonDriver>();
                    var dso = new SerializedObject(driver);
                    dso.FindProperty("m_XRHandTrackingEvents").objectReferenceValue = events;
                    dso.FindProperty("m_RootTransform").objectReferenceValue = poser.transform;
                    dso.ApplyModifiedPropertiesWithoutUndo();
                    var missing = new System.Collections.Generic.List<string>();
                    XRHandSkeletonDriverUtility.FindJointsFromRoot(driver, missing);
                    if (missing.Count > 0) Debug.LogWarning("[PlayerRigBuilder] hand joints not found: " + string.Join(",", missing));
                    driver.enabled = false; // VRHand enables it while the hand is tracked
                }

                Transform pokePoint = null;
                if (poser != null && poser.IndexTip != null)
                {
                    pokePoint = new GameObject("PokePoint").transform;
                    pokePoint.SetParent(poser.IndexTip, false);
                }

                var vrHand = handGo.AddComponent<VRHand>();
                var so = new SerializedObject(vrHand);
                so.FindProperty("hand").enumValueIndex = (int)(right ? Project.Core.Handedness.Right : Project.Core.Handedness.Left);
                so.FindProperty("blockMask").intValue = block;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorKit.Wire(vrHand, "tracked", ctrl);
                EditorKit.Wire(vrHand, "poser", poser);
                EditorKit.Wire(vrHand, "grabInteractor", nearFar);
                EditorKit.Wire(vrHand, "pokeInteractor", poke);
                EditorKit.Wire(vrHand, "gripAttach", grip);
                EditorKit.Wire(vrHand, "skeletonDriver", driver);
                EditorKit.Wire(vrHand, "trackingEvents", events);
                if (playerLayer >= 0) EditorKit.SetLayerRecursive(handGo, playerLayer);

                if (nearFar != null)
                {
                    var iac = nearFar.GetComponent<InteractionAttachController>();
                    if (iac != null) EditorKit.Wire(iac, "m_TransformToFollow", grip);
                    else Debug.LogWarning("[PlayerRigBuilder] " + side + " near-far interactor has no InteractionAttachController");
                }
                if (poke != null && pokePoint != null)
                {
                    var pso = new SerializedObject(poke);
                    pso.FindProperty("m_AttachTransform").objectReferenceValue = pokePoint;
                    pso.ApplyModifiedPropertiesWithoutUndo();
                }
                Debug.Log("[PlayerRigBuilder] VR hand " + s + ": nearFar=" + (nearFar != null) + " poke=" + (poke != null) + " poser=" + (poser != null) + " hidden: " + hidden);
            }
        }

        static Material FadeMaterial()
        {
            const string path = "Assets/_Project/Art/Generated/Materials/VR_ScreenFade.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            EditorKit.EnsureFolder("Assets/_Project/Art/Generated/Materials");
            m = new Material(Shader.Find("Project/ScreenFade")) { name = "VR_ScreenFade" };
            m.SetColor("_Color", new Color(0f, 0f, 0f, 0f));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static GameObject BuildFirstPersonArms(Transform lookPivot, out Transform rightArm, out Transform leftArm, out Transform handMount, out HandPoser rightHand, out HandPoser leftHand)
        {
            var skin = EditorKit.Mat("Skin_Medium", new Color(0.80f, 0.60f, 0.46f), 0.45f);

            var arms = new GameObject("FPArms");
            arms.transform.SetParent(lookPivot, false);
            arms.transform.localPosition = new Vector3(0f, -0.02f, 0f);

            rightArm = ArmChain(arms.transform, "R", new Vector3(0.2f, -0.24f, 0.06f), new Vector3(-6f, -10f, 0f), skin, true, out handMount, out rightHand);
            leftArm = ArmChain(arms.transform, "L", new Vector3(-0.22f, -0.27f, 0.02f), new Vector3(-4f, 14f, 0f), skin, false, out _, out leftHand);
            return arms;
        }

        /// <summary>
        /// Desktop first-person hand: an animated pivot (the arm swing stays) carrying only the rigged hand, which ends
        /// at a capped wrist; no forearm, sleeve, cuff or watch geometry.
        /// </summary>
        static Transform ArmChain(Transform parent, string side, Vector3 pos, Vector3 euler, Material skin,
            bool right, out Transform handMount, out HandPoser poser)
        {
            float sx = right ? 1f : -1f;
            var arm = EditorKit.Pivot(side + "_Arm", parent, pos, euler);
            var hand = EditorKit.Pivot(side + "_Hand", arm, new Vector3(0f, 0f, 0.42f));
            // Rigged hand (XR Hands sample model: skinned mesh, 4 joints per finger) with finger poses.
            poser = HandModel(hand, side, right, skin);
            if (poser == null)
            {
                // Fallback when the XR Hands package models are unavailable: simple blocks.
                EditorKit.Part(side + "_Palm", PrimitiveType.Cube, hand, new Vector3(0f, 0f, 0.035f), new Vector3(0.085f, 0.03f, 0.09f), skin, castShadows: false);
                for (int f = 0; f < 4; f++)
                {
                    float x = (-0.03f + f * 0.02f) * sx;
                    EditorKit.Part(side + "_Finger" + f, PrimitiveType.Capsule, hand, new Vector3(x, -0.012f, 0.095f), new Vector3(0.017f, 0.028f, 0.017f), skin, new Vector3(70f, 0f, 0f), castShadows: false);
                }
                EditorKit.Part(side + "_Thumb", PrimitiveType.Capsule, hand, new Vector3(-0.05f * sx, -0.005f, 0.05f), new Vector3(0.02f, 0.03f, 0.02f), skin, new Vector3(60f, 0f, 35f * sx), castShadows: false);
            }
            handMount = EditorKit.Pivot(side + "_HandMount", hand, new Vector3(0f, -0.03f, 0.06f));
            return arm;
        }

        const string HandsDir = "Assets/_Project/Art/Hands";

        /// <summary>The XR Hands package's hand models, copied into the project once (Samples~ is not imported).</summary>
        static GameObject HandAsset(bool right)
        {
            string name = right ? "RightHand" : "LeftHand";
            string dst = HandsDir + "/" + name + ".fbx";
            if (!System.IO.File.Exists(dst))
            {
                var pkg = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.xr.hands");
                if (pkg == null) return null;
                string src = System.IO.Path.Combine(pkg.resolvedPath, "Samples~", "HandVisualizer", "Models", name + ".fbx");
                if (!System.IO.File.Exists(src)) return null;
                EditorKit.EnsureFolder(HandsDir);
                System.IO.File.Copy(src, dst);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(dst);
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r != null) return r; }
            return null;
        }

        /// <summary>
        /// Places the rigged hand on the wrist pivot: fingers along the forearm (+Z), back of the hand up, real
        /// size (<see cref="HandLength"/> wrist to middle fingertip), whatever the model's own axes and scale. Adds the
        /// HandPoser and closes the open wrist (<see cref="WristCap"/>).
        /// </summary>
        /// <summary>Adult hand, wrist crease to middle fingertip (m).</summary>
        public const float HandLength = 0.18f;

        /// <summary>
        /// Closes the hand mesh where it ends at the wrist: finds the open boundary loop nearest the wrist joint (in
        /// the bind pose) and fills it with a shallow dome, rigid on the wrist bone (hand tracking moves it with the
        /// wrist). Both faces are built, so no hole shows from any wrist angle.
        /// </summary>
        static void WristCap(GameObject model, Transform wristBone, Vector3 towardFingers, Material skin, string side)
        {
            var smr = model.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = smr != null ? smr.sharedMesh : null;
            if (mesh == null || wristBone == null) return;
            var verts = mesh.vertices;
            var bw = mesh.boneWeights;
            var bind = mesh.bindposes;
            var bones = smr.bones;
            var world = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                if (bw.Length != verts.Length || bones == null || bones.Length == 0) { world[i] = smr.transform.TransformPoint(verts[i]); continue; }
                var w = bw[i];
                Vector3 p = Vector3.zero;
                void Add(int b, float wt) { if (wt > 0f && b < bones.Length && bones[b] != null) p += wt * (bones[b].localToWorldMatrix * bind[b]).MultiplyPoint3x4(verts[i]); }
                Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                world[i] = p;
            }
            // Weld UV / normal seams (same position, different vertex) so only real openings are boundaries.
            float tol = Mathf.Max(1e-6f, mesh.bounds.size.magnitude * 1e-4f);
            var weld = new int[verts.Length];
            var cells = new System.Collections.Generic.Dictionary<Vector3Int, int>();
            for (int i = 0; i < verts.Length; i++)
            {
                var k = Vector3Int.RoundToInt(verts[i] / tol);
                if (!cells.TryGetValue(k, out int id)) { id = i; cells[k] = i; }
                weld[i] = id;
            }
            var edges = new System.Collections.Generic.Dictionary<long, int>();
            var tris = mesh.triangles;
            long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            for (int t = 0; t < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = weld[tris[t + e]], b = weld[tris[t + (e + 1) % 3]];
                    if (a == b) continue;
                    long key = Key(a, b);
                    edges[key] = edges.TryGetValue(key, out int n) ? n + 1 : 1;
                }
            var next = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<int>>();
            foreach (var kv in edges)
            {
                if (kv.Value != 1) continue;
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffffL);
                if (!next.TryGetValue(a, out var la)) next[a] = la = new System.Collections.Generic.List<int>();
                if (!next.TryGetValue(b, out var lb)) next[b] = lb = new System.Collections.Generic.List<int>();
                la.Add(b); lb.Add(a);
            }
            // Walk the boundary loops; keep the one whose centre is nearest the wrist joint.
            var seen = new System.Collections.Generic.HashSet<int>();
            System.Collections.Generic.List<int> best = null;
            float bestD = float.MaxValue;
            int loops = 0;
            foreach (int start in next.Keys)
            {
                if (seen.Contains(start)) continue;
                var loop = new System.Collections.Generic.List<int>();
                int prev = -1, cur = start;
                while (cur >= 0 && seen.Add(cur))
                {
                    loop.Add(cur);
                    int nx = -1;
                    foreach (int c in next[cur]) if (c != prev && !seen.Contains(c)) { nx = c; break; }
                    prev = cur; cur = nx;
                }
                loops++;
                if (loop.Count < 6) continue;
                Vector3 c0 = Vector3.zero;
                foreach (int i in loop) c0 += world[i];
                c0 /= loop.Count;
                float d = Vector3.Distance(c0, wristBone.position);
                if (d < bestD) { bestD = d; best = loop; }
            }
            if (best == null || bestD > 0.05f)
            {
                Debug.Log($"[PlayerRigBuilder] {side} hand mesh closed at the wrist ({tris.Length / 3} triangles, {edges.Count} edges, {loops} open loops): no cap needed");
                return;
            }
            // Cap in wrist-bone space: rim = the loop, centre pushed 5 mm out of the hand (a rounded end, not a flat cut).
            var cap = new GameObject(side + "_WristCap");
            cap.transform.SetParent(wristBone, false);
            Vector3 centre = Vector3.zero;
            foreach (int i in best) centre += world[i];
            centre /= best.Count;
            Vector3 outward = -towardFingers.normalized;
            Vector3 dome = centre + outward * 0.005f;
            int n2 = best.Count;
            var v = new Vector3[(n2 + 1) * 2];
            var tri = new int[n2 * 6];
            for (int s2 = 0; s2 < 2; s2++)
            {
                int o = s2 * (n2 + 1);
                v[o] = cap.transform.InverseTransformPoint(dome);
                for (int i = 0; i < n2; i++) v[o + 1 + i] = cap.transform.InverseTransformPoint(world[best[i]]);
            }
            // Outer face winding: its normal must point out of the hand.
            Vector3 nrm = Vector3.Cross(world[best[0]] - dome, world[best[1]] - dome);
            bool flip = Vector3.Dot(nrm, outward) < 0f;
            for (int i = 0; i < n2; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % n2;
                int[] outer = flip ? new[] { 0, b, a } : new[] { 0, a, b };
                tri[i * 6 + 0] = outer[0]; tri[i * 6 + 1] = outer[1]; tri[i * 6 + 2] = outer[2];
                int o = n2 + 1; // inner face: same rim, reversed
                tri[i * 6 + 3] = o + outer[0]; tri[i * 6 + 4] = o + outer[2]; tri[i * 6 + 5] = o + outer[1];
            }
            var m = new Mesh { name = "WristCap_" + side, vertices = v, triangles = tri };
            m.RecalculateNormals();
            m.RecalculateBounds();
            cap.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Save(m, "WristCap_" + side);
            var mr = cap.AddComponent<MeshRenderer>();
            mr.sharedMaterial = skin;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Debug.Log($"[PlayerRigBuilder] {side} wrist capped: rim {n2} vertices, {bestD * 100f:0.0} cm from the wrist joint ({loops} boundary loops)");
        }

        static HandPoser HandModel(Transform hand, string side, bool right, Material skin)
        {
            var asset = HandAsset(right);
            if (asset == null) { Debug.LogWarning("[PlayerRig] XR Hands models not found: block hands used."); return null; }
            var go = Object.Instantiate(asset);
            go.name = side + "_HandModel";
            go.transform.SetParent(hand, false);
            string p = right ? "R_" : "L_";
            Transform F(string n) => FindDeep(go.transform, p + n);
            Transform wrist = F("Wrist"), midTip = F("MiddleTip"), idx = F("IndexProximal"), lit = F("LittleProximal");
            if (wrist == null || midTip == null || idx == null || lit == null) { Object.DestroyImmediate(go); return null; }
            Vector3 fwd = midTip.position - wrist.position;
            float len = fwd.magnitude;
            fwd /= len;
            Vector3 across = (lit.position - idx.position).normalized;               // index -> little finger
            Vector3 up = Vector3.Cross(fwd, across).normalized * (right ? 1f : -1f); // back of the hand
            go.transform.rotation = Quaternion.LookRotation(hand.forward, hand.up) * Quaternion.Inverse(Quaternion.LookRotation(fwd, up)) * go.transform.rotation;
            go.transform.localScale *= HandLength / len;
            go.transform.position += hand.position - wrist.position;
            WristCap(go, wrist, fwd, skin, side);
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.sharedMaterial = skin;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                smr.updateWhenOffscreen = true; // always in view, right in front of the camera
            }
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>()) mr.sharedMaterial = skin;
            Transform[] J(string finger, params string[] parts)
            {
                var a = new Transform[parts.Length];
                for (int i = 0; i < parts.Length; i++) a[i] = F(finger + parts[i]);
                return a;
            }
            var poser = go.AddComponent<HandPoser>();
            poser.Configure(hand, right,
                J("Thumb", "Metacarpal", "Proximal", "Distal"),
                J("Index", "Proximal", "Intermediate", "Distal"),
                J("Middle", "Proximal", "Intermediate", "Distal"),
                J("Ring", "Proximal", "Intermediate", "Distal"),
                J("Little", "Proximal", "Intermediate", "Distal"));
            EditorUtility.SetDirty(poser);
            return poser;
        }

        static AvatarParts BuildHumanoidAvatar(Transform parent, out bool ok)
        {
            var p = new AvatarParts();
            ok = false;
            var prefab = CharacterBuilder.PlayerAvatar();
            if (prefab == null) return p;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = "Avatar";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            var anim = go.GetComponent<Animator>();
            if (anim == null || !anim.isHuman) { Object.DestroyImmediate(go); return p; }
            p.Root = go.transform;
            p.Hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            p.Spine = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine);
            p.Head = anim.GetBoneTransform(HumanBodyBones.Head);
            p.HandMount = anim.GetBoneTransform(HumanBodyBones.RightHand).Find("HandMount");
            p.Renderers = go.GetComponentsInChildren<Renderer>(true);
            ok = p.HandMount != null && p.Spine != null;
            return p;
        }

        static AvatarParts BuildAvatar(Transform parent)
        {
            var skin = EditorKit.Mat("Skin_Medium", new Color(0.80f, 0.60f, 0.46f), 0.45f);
            var shirt = EditorKit.Mat("Player_Shirt", new Color(0.58f, 0.70f, 0.86f), 0.3f);
            var trousers = EditorKit.Mat("Player_Trousers", new Color(0.13f, 0.16f, 0.24f), 0.25f);
            var shoes = EditorKit.Mat("Player_Shoes", new Color(0.07f, 0.06f, 0.06f), 0.55f);
            var hair = EditorKit.Mat("Hair_Dark", new Color(0.12f, 0.08f, 0.06f), 0.35f);
            var belt = EditorKit.Mat("Leather_Belt", new Color(0.18f, 0.11f, 0.07f), 0.45f);
            var badge = EditorKit.Mat("Badge_White", new Color(0.95f, 0.95f, 0.95f), 0.5f);

            var p = new AvatarParts();
            p.Root = EditorKit.Pivot("Avatar", parent, Vector3.zero);
            p.Hips = EditorKit.Pivot("Hips", p.Root, new Vector3(0f, 0.95f, 0f));
            EditorKit.Part("Pelvis", PrimitiveType.Capsule, p.Hips, new Vector3(0f, -0.02f, 0f), new Vector3(0.34f, 0.11f, 0.22f), trousers);
            EditorKit.Part("Belt", PrimitiveType.Cylinder, p.Hips, new Vector3(0f, 0.06f, 0f), new Vector3(0.33f, 0.02f, 0.22f), belt);

            p.Spine = EditorKit.Pivot("Spine", p.Hips, new Vector3(0f, 0.08f, 0f));
            EditorKit.Part("Torso", PrimitiveType.Capsule, p.Spine, new Vector3(0f, 0.24f, 0f), new Vector3(0.38f, 0.27f, 0.23f), shirt);
            EditorKit.Part("Collar", PrimitiveType.Cylinder, p.Spine, new Vector3(0f, 0.5f, 0f), new Vector3(0.16f, 0.03f, 0.15f), shirt);
            EditorKit.Part("IDBadge", PrimitiveType.Cube, p.Spine, new Vector3(-0.09f, 0.33f, 0.115f), new Vector3(0.05f, 0.07f, 0.005f), badge);
            EditorKit.Part("Neck", PrimitiveType.Cylinder, p.Spine, new Vector3(0f, 0.55f, 0f), new Vector3(0.1f, 0.05f, 0.1f), skin);

            p.Head = EditorKit.Pivot("Head", p.Spine, new Vector3(0f, 0.6f, 0f));
            EditorKit.Part("Skull", PrimitiveType.Sphere, p.Head, new Vector3(0f, 0.12f, 0.01f), new Vector3(0.2f, 0.245f, 0.22f), skin);
            EditorKit.Part("Hair", PrimitiveType.Sphere, p.Head, new Vector3(0f, 0.18f, -0.01f), new Vector3(0.215f, 0.17f, 0.23f), hair);
            EditorKit.Part("Nose", PrimitiveType.Cube, p.Head, new Vector3(0f, 0.11f, 0.115f), new Vector3(0.025f, 0.04f, 0.03f), skin);
            EditorKit.Part("Ear_L", PrimitiveType.Sphere, p.Head, new Vector3(-0.1f, 0.12f, 0f), new Vector3(0.025f, 0.05f, 0.035f), skin);
            EditorKit.Part("Ear_R", PrimitiveType.Sphere, p.Head, new Vector3(0.1f, 0.12f, 0f), new Vector3(0.025f, 0.05f, 0.035f), skin);

            p.LShoulder = Arm(p.Spine, "L", -1f, shirt, skin, out p.LElbow, out _);
            p.RShoulder = Arm(p.Spine, "R", 1f, shirt, skin, out p.RElbow, out p.HandMount);

            p.LHip = Leg(p.Hips, "L", -1f, trousers, shoes, out p.LKnee);
            p.RHip = Leg(p.Hips, "R", 1f, trousers, shoes, out p.RKnee);

            p.Renderers = p.Root.GetComponentsInChildren<Renderer>(true);
            return p;
        }

        static Transform Arm(Transform spine, string s, float side, Material shirt, Material skin, out Transform elbow, out Transform handMount)
        {
            var shoulder = EditorKit.Pivot(s + "_Shoulder", spine, new Vector3(0.22f * side, 0.45f, 0f));
            EditorKit.Part(s + "_Deltoid", PrimitiveType.Sphere, shoulder, Vector3.zero, new Vector3(0.12f, 0.12f, 0.12f), shirt);
            EditorKit.Part(s + "_UpperArm", PrimitiveType.Capsule, shoulder, new Vector3(0f, -0.15f, 0f), new Vector3(0.1f, 0.15f, 0.1f), shirt);
            elbow = EditorKit.Pivot(s + "_Elbow", shoulder, new Vector3(0f, -0.3f, 0f));
            EditorKit.Part(s + "_Forearm", PrimitiveType.Capsule, elbow, new Vector3(0f, -0.13f, 0f), new Vector3(0.08f, 0.13f, 0.08f), skin);
            EditorKit.Part(s + "_Hand", PrimitiveType.Cube, elbow, new Vector3(0f, -0.31f, 0.01f), new Vector3(0.07f, 0.1f, 0.035f), skin);
            handMount = EditorKit.Pivot(s + "_HandMount", elbow, new Vector3(0f, -0.33f, 0.03f), new Vector3(90f, 0f, 0f));
            return shoulder;
        }

        static Transform Leg(Transform hips, string s, float side, Material trousers, Material shoes, out Transform knee)
        {
            var hip = EditorKit.Pivot(s + "_Hip", hips, new Vector3(0.1f * side, -0.05f, 0f));
            EditorKit.Part(s + "_Thigh", PrimitiveType.Capsule, hip, new Vector3(0f, -0.22f, 0f), new Vector3(0.15f, 0.22f, 0.15f), trousers);
            knee = EditorKit.Pivot(s + "_Knee", hip, new Vector3(0f, -0.44f, 0f));
            EditorKit.Part(s + "_Shin", PrimitiveType.Capsule, knee, new Vector3(0f, -0.2f, 0f), new Vector3(0.12f, 0.2f, 0.12f), trousers);
            EditorKit.Part(s + "_Shoe", PrimitiveType.Cube, knee, new Vector3(0f, -0.42f, 0.05f), new Vector3(0.11f, 0.07f, 0.26f), shoes);
            return hip;
        }
    }
}
