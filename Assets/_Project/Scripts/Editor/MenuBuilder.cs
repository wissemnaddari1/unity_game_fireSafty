using System.Collections.Generic;
using Project.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Project.EditorTools
{
    /// <summary>
    /// B8: the eight 60-second demo segments (FS-T1..FS-T4, ST1..ST4) in Resources/Demo, the MainMenu scene
    /// (HDRI sky, equipment showcase behind the menu), build order MainMenu → FireBuilding, and the
    /// Tools > Demo menu (Jump to Level N, Play demo segment).
    /// </summary>
    public static class MenuBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        const string SegDir = "Assets/_Project/Resources/Demo";

        static DemoSegmentDefinition Seg(string code, string title, string scenario, string summary, params string[] beats)
        {
            EditorKit.EnsureFolder(SegDir);
            string path = SegDir + "/Demo_" + code + ".asset";
            var s = AssetDatabase.LoadAssetAtPath<DemoSegmentDefinition>(path);
            if (s == null) { s = ScriptableObject.CreateInstance<DemoSegmentDefinition>(); AssetDatabase.CreateAsset(s, path); }
            s.taskCode = code; s.title = title; s.summary = summary; s.sceneName = "FireBuilding"; s.startStepId = scenario;
            s.durationSeconds = 60f; s.beats = beats;
            EditorUtility.SetDirty(s);
            return s;
        }

        [MenuItem("Tools/Demo/Build Demo Segments + Main Menu", priority = 50)]
        public static void Build()
        {
            var segs = new List<DemoSegmentDefinition>
            {
                Seg("FS-T1", "VR setup + equipment", "F1", "OpenXR / XR Origin, locomotion, grab: extinguisher PASS, blanket, call point, door check.",
                    "XR Origin + controllers, teleport / snap turn (VR) — WASD, C crouch, X crawl, V 3rd person (desktop)",
                    "Grab the water extinguisher on its bracket (E / grip): outline + tooltip",
                    "Pull the pin (Q / other hand), aim at the BASE, squeeze (click / trigger), sweep",
                    "F1 panel: live PASS score, charge, pressure, distance — haptics on every action",
                    "Same code path for VR, 1st and 3rd person (IInteractable / IInteractor)"),
                Seg("FS-T2", "Scenario logic", "F3", "State machine, ordered steps, hazard zones, evacuation validation.",
                    "Scenario F3: archive fire behind a closed door, main entrance blocked",
                    "Alarm → NPCs react by personality: cooperative, waiting, frozen, panicking (lift!)",
                    "F2 panel: steps, order violations, hazards, headcount",
                    "Blocked exit → NavMesh re-routing to the stair exit, no re-entry",
                    "Hazard zones: hot door, smoke at head height, lift lobby"),
                Seg("FS-T3", "Guidance + evaluation", "F1", "Guided vs Evaluation, cues, timers, errors, score, A-F report, JSON/TXT export.",
                    "Evaluation mode: objective + timers only, no hints (M toggles in F3 panel)",
                    "Errors detected live: wrong agent, order, hazards, lift, re-entry",
                    "F3 panel: live score by category (procedure, safety, technique, evacuation, time)",
                    "At the end: report screen, grade A-F, timeline, fire statistics",
                    "Exported to persistentDataPath/Reports as JSON + TXT"),
                Seg("FS-T4", "Simulation environment", "F3", "Building, signage, equipment placement, NavMesh, VFX, VR UI, optimisation.",
                    "Office building: reception, open office, kitchen, TGBT, archive, stairwell, 3 exits",
                    "Fire + layered smoke filling the archive, then the corridor (F4: per-room smoke / temperature / O2)",
                    "Exit signs, evacuation plans with 'vous êtes ici', extinguisher every ≤ 15 m",
                    "Evacuation map + wrist panel (VR), NavMesh with carving fire obstacles",
                    "Outside: assembly point in the car park"),
                Seg("ST1", "Scene safety + situation", "FA", "First aid after the fire: protect, assess the scene, count victims.",
                    "Fire → First Aid: two colleagues brought out to the first-aid point",
                    "Protect yourself first: gloves (glove box on the table)",
                    "Scene: outside, fresh air, no smoke — two victims",
                    "F5 panel: gloves, victims, scene"),
                Seg("ST2", "Examination + vital signs", "FA", "Response (AVPU), breathing check 10 s, burn assessment.",
                    "Ines: tap and call → AVPU revealed",
                    "Open the airway, look-listen-feel 10 s → breathing rate",
                    "Mehdi: burn size with the palm rule, depth (blisters = 2nd degree)",
                    "F6 panel: live vitals model (SpO2, HR, RR, smoke dose)"),
                Seg("ST3", "Gestures + objects + validation", "FA", "Recovery position, burn cooling 20 min, dressing, CPR + AED if arrest.",
                    "Unconscious + breathing → recovery position",
                    "Burn: cool running water 20 min (accelerated), never ice / butter / popping blisters",
                    "Cover with a clean dressing, foil blanket",
                    "If breathing stops: CPR 100-120/min (Space / push) + AED voice prompts, shock",
                    "F7 panel: every gesture validated + logged"),
                Seg("ST4", "Alert + Protection civile", "FA", "Call 198, message items, ambulance, MIST handover.",
                    "P: dial 198 (Protection civile) — 190 SAMU also accepted",
                    "Give the 6 message items: address, what, how many, state, actions, call-back",
                    "Ambulance dispatched: arrives with beacons (≤ 3 Hz) and siren",
                    "H: MIST handover to the team leader → report",
                    "F8 panel: call, ambulance ETA, handover"),
            };
            AssetDatabase.SaveAssets();
            var paths = new string[segs.Count];
            for (int i = 0; i < paths.Length; i++) paths[i] = AssetDatabase.GetAssetPath(segs[i]);
            BuildScene(paths);
        }

        static void BuildScene(string[] segPaths)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("MenuCamera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.transform.SetPositionAndRotation(new Vector3(0f, 1.25f, -2.6f), Quaternion.Euler(6f, 0f, 0f));
            cam.fieldOfView = 50f;
            cam.gameObject.AddComponent<AudioListener>();
            var data = cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.8f; sun.shadows = LightShadows.Soft; sun.color = new Color(1f, 0.93f, 0.82f);
            sun.transform.rotation = Quaternion.Euler(35f, -40f, 0f);
            var sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Generated/Materials/Sky_Kloppenheim.mat");
            if (sky != null) { RenderSettings.skybox = sky; RenderSettings.ambientMode = AmbientMode.Skybox; }
            var vol = new GameObject("Global Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Settings/BuildingPostProfile.asset");
            // Showcase behind the menu: pavement, the four extinguishers, AED, kit, blanket station.
            var root = new GameObject("Showcase").transform;
            var pav = MaterialLibraryBuilder.Surface("pavement_02");
            RoomKit.Slab(root, "Ground", new Vector3(0f, -0.05f, 2f), new Vector3(14f, 0.1f, 10f), pav != null ? pav : EditorKit.Mat("Menu_Ground", Color.gray, 0.3f), 2f);
            var wall = MaterialLibraryBuilder.Surface("beige_wall_001");
            RoomKit.Slab(root, "Wall", new Vector3(0f, 1.6f, 1.6f), new Vector3(8f, 3.2f, 0.2f), wall != null ? wall : EditorKit.Mat("Menu_Wall", Color.white, 0.3f), 2f);
            string[] items = { "EXT_Water", "EXT_Foam", "EXT_CO2", "EXT_Powder" };
            for (int i = 0; i < items.Length; i++)
            {
                var p = EquipmentBuilder.Prefab(items[i]);
                if (p == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(p, root);
                go.transform.SetPositionAndRotation(new Vector3(-2.6f + i * 0.5f, 0f, 0.9f), Quaternion.Euler(0f, 195f, 0f));
            }
            foreach (var (name, pos, yaw) in new[] { ("AED", new Vector3(1.4f, 0f, 0.8f), 200f), ("FirstAidKit", new Vector3(2.1f, 0f, 0.9f), 170f) })
            {
                var p = EquipmentBuilder.Prefab(name);
                if (p == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(p, root);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            }
            var bl = EquipmentBuilder.Prefab("FireBlanketStation");
            if (bl != null) { var go = (GameObject)PrefabUtility.InstantiatePrefab(bl, root); go.transform.SetPositionAndRotation(new Vector3(2.8f, 0f, 1.5f), Quaternion.Euler(0f, 180f, 0f)); }
            FacilityKit.ResetCollections();
            FacilityKit.WallSign(root, "Exit", FacilityKit.SignKind.ExitRight, new Vector3(-2f, 2.05f, 1.49f), Quaternion.Euler(0f, 180f, 0f), 0.25f, false);
            // Static display: the interactable prefabs carry rigidbodies that would topple them at runtime.
            foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.useGravity = false; }
            var menu = new GameObject("MainMenu").AddComponent<Project.Campaign.MainMenu>();
            // VR: the player rig stands in front of the menu wall (spawned only when the platform is VR).
            var vrRig = menu.gameObject.AddComponent<Project.Campaign.MenuVRRig>();
            EditorKit.Wire(vrRig, "rigPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigBuilder.PrefabPath));
            EditorKit.Wire(vrRig, "menuCamera", cam);
            // NewScene(Single) unloads unused assets: re-resolve the segments from disk before wiring them,
            // or the scene would serialize destroyed (null) references.
            var live = new DemoSegmentDefinition[segPaths.Length];
            for (int i = 0; i < live.Length; i++) live[i] = AssetDatabase.LoadAssetAtPath<DemoSegmentDefinition>(segPaths[i]);
            EditorKit.WireArray(menu, "segments", live);
            new GameObject("CapturePoint_Menu").transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            EditorKit.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            // Build order: menu first, then the game scene, then the gallery.
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.RemoveAll(s => s.path == ScenePath);
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[Menu] MainMenu scene + 8 demo segments built.");
        }

        // ------------------------------------------------------------------ Tools > Demo > Jump to ...

        static void Jump(string scenario, string demo, TrainingMode mode)
        {
            EditorPrefs.SetString(DevLaunch.ScenarioKey, scenario);
            EditorPrefs.SetString(DevLaunch.DemoKey, demo ?? "");
            EditorPrefs.SetInt(DevLaunch.ModeKey, (int)mode);
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(BuildingBuilder.ScenePath);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("Tools/Demo/Jump to Level 1 (F1 office fire)", priority = 60)] static void J1() => Jump("F1", null, GameSession.Mode);
        [MenuItem("Tools/Demo/Jump to Level 2 (F2 kitchen)", priority = 61)] static void J2() => Jump("F2", null, GameSession.Mode);
        [MenuItem("Tools/Demo/Jump to Level 3 (F3 smoke evacuation)", priority = 62)] static void J3() => Jump("F3", null, GameSession.Mode);
        [MenuItem("Tools/Demo/Jump to Level 4 (FA first aid)", priority = 63)] static void J4() => Jump("FA", null, GameSession.Mode);
        [MenuItem("Tools/Demo/Play Demo FS-T1", priority = 70)] static void D1() => Jump("F1", "FS-T1", TrainingMode.Guided);
        [MenuItem("Tools/Demo/Play Demo FS-T2", priority = 71)] static void D2() => Jump("F3", "FS-T2", TrainingMode.Guided);
        [MenuItem("Tools/Demo/Play Demo FS-T3", priority = 72)] static void D3() => Jump("F1", "FS-T3", TrainingMode.Evaluation);
        [MenuItem("Tools/Demo/Play Demo FS-T4", priority = 73)] static void D4() => Jump("F3", "FS-T4", TrainingMode.Guided);
        [MenuItem("Tools/Demo/Play Demo ST1", priority = 74)] static void D5() => Jump("FA", "ST1", TrainingMode.Guided);
        [MenuItem("Tools/Demo/Play Demo ST2", priority = 75)] static void D6() => Jump("FA", "ST2", TrainingMode.Guided);
        [MenuItem("Tools/Demo/Play Demo ST3", priority = 76)] static void D7() => Jump("FA", "ST3", TrainingMode.Guided);
        [MenuItem("Tools/Demo/Play Demo ST4", priority = 77)] static void D8() => Jump("FA", "ST4", TrainingMode.Guided);
    }
}
