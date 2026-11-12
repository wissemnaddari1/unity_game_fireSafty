using System.Collections.Generic;
using Project.Core;
using Project.FS.XR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Project.EditorTools
{
    /// <summary>
    /// FS-T1 sandbox: a lit training room to demonstrate the VR setup in 60 s (move, teleport,
    /// snap turn, crouch/crawl, first/third person, grab and press). The full fire building
    /// comes in phase B4; this scene stays as the FS-T1 demo segment target.
    /// </summary>
    public static class SandboxSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox_FS-T1.unity";
        public const string SegmentPath = "Assets/_Project/Data/Demo/Demo_FS-T1.asset";

        [MenuItem("Tools/Demo/Build FS-T1 Sandbox Scene", priority = 20)]
        public static void Build()
        {
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigBuilder.PrefabPath);
            if (rigPrefab == null) rigPrefab = PlayerRigBuilder.Build();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var concrete = EditorKit.Mat("Floor_PolishedConcrete", new Color(0.52f, 0.53f, 0.54f), 0.55f);
            var wall = EditorKit.Mat("Wall_Paint_Warm", new Color(0.86f, 0.84f, 0.80f), 0.2f);
            var accent = EditorKit.Mat("Wall_Paint_Red", new Color(0.62f, 0.10f, 0.09f), 0.25f);
            var skirting = EditorKit.Mat("Skirting_Grey", new Color(0.30f, 0.31f, 0.33f), 0.3f);
            var wood = EditorKit.Mat("Wood_Oak", new Color(0.55f, 0.38f, 0.22f), 0.4f);
            var steel = EditorKit.Mat("Metal_Steel", new Color(0.62f, 0.64f, 0.66f), 0.7f, 1f);
            var ceiling = EditorKit.Mat("Ceiling_Tile", new Color(0.93f, 0.93f, 0.92f), 0.1f);
            var lampMat = EditorKit.Mat("Lamp_Emissive", Color.white, 0.2f, 0f, new Color(2.2f, 2.1f, 1.9f));
            var coneMat = EditorKit.Mat("Plastic_Orange", new Color(0.95f, 0.40f, 0.05f), 0.5f);
            var whiteStripe = EditorKit.Mat("Plastic_White", new Color(0.94f, 0.94f, 0.94f), 0.5f);
            var buttonMat = EditorKit.Mat("Button_Green", new Color(0.10f, 0.62f, 0.25f), 0.6f, 0f, new Color(0.05f, 0.3f, 0.1f));
            var plate = EditorKit.Mat("Plastic_Dark", new Color(0.15f, 0.15f, 0.16f), 0.5f);
            var signMat = EditorKit.Mat("Sign_Green_Emissive", new Color(0.05f, 0.55f, 0.25f), 0.4f, 0f, new Color(0.1f, 1.2f, 0.45f));

            int envLayer = ProjectSetup.Layer("Environment");
            int interLayer = ProjectSetup.Layer("Interactable");
            int teleLayer = ProjectSetup.Layer("Teleport");

            var env = new GameObject("Environment").transform;
            const float W = 14f, D = 12f, H = 3f;

            var floor = EditorKit.Part("Floor", PrimitiveType.Cube, env, new Vector3(0f, -0.1f, 0f), new Vector3(W, 0.2f, D), concrete, keepCollider: true);
            var area = floor.AddComponent<TeleportationArea>();
            int teleMask = InteractionLayerMask.GetMask("Teleport");
            if (teleMask != 0) area.interactionLayers = teleMask;
            if (teleLayer >= 0) floor.layer = teleLayer;
            EditorKit.Part("Ceiling", PrimitiveType.Cube, env, new Vector3(0f, H + 0.05f, 0f), new Vector3(W, 0.1f, D), ceiling, keepCollider: true);
            Wall(env, "Wall_N", new Vector3(0f, H / 2f, D / 2f), new Vector3(W, H, 0.2f), wall, skirting);
            Wall(env, "Wall_S", new Vector3(0f, H / 2f, -D / 2f), new Vector3(W, H, 0.2f), wall, skirting);
            Wall(env, "Wall_E", new Vector3(W / 2f, H / 2f, 0f), new Vector3(0.2f, H, D), wall, skirting);
            Wall(env, "Wall_W", new Vector3(-W / 2f, H / 2f, 0f), new Vector3(0.2f, H, D), accent, skirting);

            // Ceiling lamps (emissive panels) + real lights.
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var pos = new Vector3(x * 3.5f, H - 0.02f, z * 2.8f);
                EditorKit.Part("LampPanel", PrimitiveType.Cube, env, pos, new Vector3(1.2f, 0.03f, 0.6f), lampMat);
                var lgo = new GameObject("Light_Ceiling");
                lgo.transform.SetParent(env, false);
                lgo.transform.position = pos + Vector3.down * 0.1f;
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 8f;
                l.intensity = 2.2f;
                l.color = new Color(1f, 0.96f, 0.9f);
                l.shadows = x < 0 && z < 0 ? LightShadows.Soft : LightShadows.None;
            }

            // Table with props.
            var table = new GameObject("Table").transform;
            table.SetParent(env, false);
            table.position = new Vector3(0f, 0f, 1.5f);
            EditorKit.Part("Top", PrimitiveType.Cube, table, new Vector3(0f, 0.74f, 0f), new Vector3(1.8f, 0.05f, 0.8f), wood, keepCollider: true);
            for (int i = 0; i < 4; i++)
            {
                float lx = (i % 2 == 0 ? -1f : 1f) * 0.82f, lz = (i < 2 ? -1f : 1f) * 0.34f;
                EditorKit.Part("Leg", PrimitiveType.Cube, table, new Vector3(lx, 0.36f, lz), new Vector3(0.05f, 0.72f, 0.05f), steel, keepCollider: true);
            }

            // Grabbable training cones (FS-T1 grab demo).
            for (int i = 0; i < 3; i++)
            {
                var cone = BuildCone(new Vector3(-0.55f + i * 0.55f, 0.77f, 1.45f), coneMat, whiteStripe);
                cone.transform.SetParent(env, true);
                if (interLayer >= 0) EditorKit.SetLayerRecursive(cone, interLayer);
            }

            // Wall press button (FS-T1 press demo) -> toggles the green sign light.
            var signLightGo = new GameObject("Light_Sign");
            signLightGo.transform.SetParent(env, false);
            signLightGo.transform.position = new Vector3(W / 2f - 0.4f, 2.3f, 0f);
            var signLight = signLightGo.AddComponent<Light>();
            signLight.type = LightType.Point; signLight.range = 3f; signLight.intensity = 1.2f; signLight.color = new Color(0.2f, 1f, 0.5f);
            EditorKit.Part("ExitSign_Placeholder", PrimitiveType.Cube, env, new Vector3(W / 2f - 0.12f, 2.3f, 0f), new Vector3(0.04f, 0.18f, 0.42f), signMat);
            var button = BuildButton(new Vector3(W / 2f - 0.11f, 1.25f, 0f), Quaternion.Euler(0f, -90f, 0f), buttonMat, plate);
            button.transform.SetParent(env, true);
            if (interLayer >= 0) EditorKit.SetLayerRecursive(button, interLayer);
            var press = button.GetComponent<PressControl>();
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(press.OnPressed, signLightGo.SetActive, false);

            // Low obstacle to practise crouch / crawl (bar at 1.1 m).
            var bar = new GameObject("CrawlBar").transform;
            bar.SetParent(env, false);
            bar.position = new Vector3(-4f, 0f, -2f);
            EditorKit.Part("PostA", PrimitiveType.Cylinder, bar, new Vector3(-1f, 0.55f, 0f), new Vector3(0.08f, 0.55f, 0.08f), steel, keepCollider: true);
            EditorKit.Part("PostB", PrimitiveType.Cylinder, bar, new Vector3(1f, 0.55f, 0f), new Vector3(0.08f, 0.55f, 0.08f), steel, keepCollider: true);
            EditorKit.Part("Bar", PrimitiveType.Cube, bar, new Vector3(0f, 1.05f, 0f), new Vector3(2.1f, 0.1f, 0.5f), accent, keepCollider: true);

            if (envLayer >= 0)
                foreach (Transform t in env)
                    if (t.gameObject.layer == 0) EditorKit.SetLayerRecursive(t.gameObject, envLayer);

            // Lighting + post.
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.6f;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.58f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.40f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.21f, 0.2f);

            var volGo = new GameObject("Global Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Settings/SampleSceneProfile.asset");

            var probeGo = new GameObject("ReflectionProbe");
            probeGo.transform.position = new Vector3(0f, 1.5f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(W, H, D);

            // Spawn + player.
            var spawn = new GameObject("Spawn_FS-T1");
            spawn.transform.SetPositionAndRotation(new Vector3(0f, 0f, -3.5f), Quaternion.identity);
            if (TagExists("SpawnPoint")) spawn.tag = "SpawnPoint";
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.transform.SetPositionAndRotation(spawn.transform.position, spawn.transform.rotation);

            // Capture points for Tools > Capture Screens.
            CapturePoint("CapturePoint_Overview", new Vector3(-5.8f, 2.6f, -5.2f), new Vector3(22f, 42f, 0f));
            CapturePoint("CapturePoint_Table", new Vector3(0.4f, 1.5f, -0.6f), new Vector3(28f, -8f, 0f));

            EditorKit.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            EnsureDemoSegment();
            Debug.Log("[SandboxSceneBuilder] Saved " + ScenePath);
        }

        static void Wall(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, Material skirting)
        {
            EditorKit.Part(name, PrimitiveType.Cube, parent, pos, size, mat, keepCollider: true);
            Vector3 sk = size; sk.y = 0.1f;
            if (sk.x > sk.z) sk.z += 0.02f; else sk.x += 0.02f;
            EditorKit.Part(name + "_Skirting", PrimitiveType.Cube, parent, new Vector3(pos.x, 0.05f, pos.z), sk, skirting);
        }

        static GameObject BuildCone(Vector3 pos, Material orange, Material white)
        {
            var go = new GameObject("TrainingCone");
            go.transform.position = pos;
            EditorKit.Part("Base", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.01f, 0f), new Vector3(0.2f, 0.02f, 0.2f), orange);
            EditorKit.Part("Body", PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.13f, 0f), new Vector3(0.12f, 0.12f, 0.12f), orange);
            EditorKit.Part("Stripe", PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.15f, 0f), new Vector3(0.105f, 0.025f, 0.105f), white);
            EditorKit.Part("Tip", PrimitiveType.Sphere, go.transform, new Vector3(0f, 0.25f, 0f), new Vector3(0.05f, 0.05f, 0.05f), orange);
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.13f, 0f);
            col.size = new Vector3(0.2f, 0.26f, 0.2f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var grip = EditorKit.Pivot("GripPoint", go.transform, new Vector3(0f, 0.22f, 0f));
            var g = go.AddComponent<GenericGrabbable>();
            EditorKit.SetString(g, "displayName", "Training cone");
            EditorKit.SetString(g, "guidedTooltip", "Grab: grip button (VR) or E (desktop).");
            EditorKit.SetString(g, "logCode", "GRAB_CONE");
            EditorKit.Wire(g, "gripPoint", grip);
            var xr = go.AddComponent<XRGrabInteractable>();
            xr.attachTransform = grip;
            xr.useDynamicAttach = true;
            go.AddComponent<XRInteractableBridge>();
            return go;
        }

        static GameObject BuildButton(Vector3 pos, Quaternion rot, Material buttonMat, Material plateMat)
        {
            var go = new GameObject("WallButton");
            go.transform.SetPositionAndRotation(pos, rot);
            EditorKit.Part("Plate", PrimitiveType.Cube, go.transform, Vector3.zero, new Vector3(0.14f, 0.14f, 0.02f), plateMat);
            var cap = EditorKit.Part("Cap", PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0f, 0.02f), new Vector3(0.07f, 0.012f, 0.07f), buttonMat, new Vector3(90f, 0f, 0f));
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(0.14f, 0.14f, 0.06f);
            col.center = new Vector3(0f, 0f, 0.02f);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            var p = go.AddComponent<PressControl>();
            EditorKit.SetString(p, "displayName", "Test button");
            EditorKit.SetString(p, "guidedTooltip", "Press: trigger/grip (VR) or E (desktop).");
            EditorKit.SetString(p, "logCode", "PRESS_TEST");
            EditorKit.SetBool(p, "grabbable", false);
            EditorKit.Wire(p, "cap", cap.transform);
            EditorKit.Wire(p, "audioSource", src);
            go.AddComponent<XRSimpleInteractable>();
            go.AddComponent<XRInteractableBridge>();
            return go;
        }

        static void CapturePoint(string name, Vector3 pos, Vector3 euler)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
        }

        static bool TagExists(string tag)
        {
            foreach (var t in UnityEditorInternal.InternalEditorUtility.tags) if (t == tag) return true;
            return false;
        }

        public static void AddToBuildSettings(string path)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in list) if (s.path == path) return;
            list.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        static void EnsureDemoSegment()
        {
            EditorKit.EnsureFolder("Assets/_Project/Data/Demo");
            var seg = AssetDatabase.LoadAssetAtPath<DemoSegmentDefinition>(SegmentPath);
            if (seg == null)
            {
                seg = ScriptableObject.CreateInstance<DemoSegmentDefinition>();
                AssetDatabase.CreateAsset(seg, SegmentPath);
            }
            seg.taskCode = "FS-T1";
            seg.title = "VR setup: OpenXR, XR Origin, locomotion, grab";
            seg.summary = "OpenXR + XR Interaction Toolkit rig. Teleport, snap turn, smooth move, crouch/crawl, " +
                          "grab and press equipment. Same interaction code in VR, first and third person.";
            seg.sceneName = "Sandbox_FS-T1";
            seg.spawnPointName = "Spawn_FS-T1";
            seg.durationSeconds = 60f;
            seg.beats = new[]
            {
                "0-10 s: F1 debug panel - platform, XR loader, comfort settings",
                "10-25 s: teleport + snap turn (VR) / WASD + mouse (desktop)",
                "25-35 s: crouch (C) and crawl (X) under the bar",
                "35-50 s: grab a cone (grip / E), press the wall button (trigger / E)",
                "50-60 s: V toggles first <-> third person; same grab still works"
            };
            EditorUtility.SetDirty(seg);
            AssetDatabase.SaveAssets();
        }
    }
}
