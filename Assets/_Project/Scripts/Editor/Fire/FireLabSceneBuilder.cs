using System.Collections.Generic;
using Project.Core;
using Project.Fire;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools > Fire > Build Fire Lab Scene: an office and a kitchen joined by an open door, plus an exit
    /// corridor. Real fuel loads (bin, desk, sofa, shelves, PC, pan of oil, gas hob, solvent can),
    /// detectors + alarm chain, two lighting circuits, smoke layers, optional sprinklers and the player.
    /// Used to test and demonstrate the fire system before the full building of phase B4.
    /// </summary>
    public static class FireLabSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/FireLab_B2.unity";

        static Material _wall, _floorOffice, _floorKitchen, _ceiling, _wood, _woodDark, _fabric, _metal, _plasticDark, _paper,
            _tile, _counter, _red, _steel, _lamp, _detector, _led, _exitSign, _beacon, _screen, _skirting, _doorMat;

        static readonly List<Renderer> s_ExitSigns = new List<Renderer>();
        static readonly List<Renderer> s_Beacons = new List<Renderer>();
        static readonly List<Light> s_BeaconLights = new List<Light>();
        static readonly List<AudioSource> s_Bells = new List<AudioSource>();

        [MenuItem("Tools/Fire/Build Fire Lab Scene", priority = 31)]
        public static void Build()
        {
            var visualGo = AssetDatabase.LoadAssetAtPath<GameObject>(FireAssetsBuilder.VisualPrefabPath);
            if (visualGo == null)
            {
                FireAssetsBuilder.BuildAll();
                visualGo = AssetDatabase.LoadAssetAtPath<GameObject>(FireAssetsBuilder.VisualPrefabPath);
            }
            var visualPrefab = visualGo != null ? visualGo.GetComponent<FireVisual>() : null;
            if (visualPrefab == null)
                throw new System.InvalidOperationException("[FireLabSceneBuilder] FireVisual prefab missing at " + FireAssetsBuilder.VisualPrefabPath);
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigBuilder.PrefabPath);
            if (rigPrefab == null) rigPrefab = PlayerRigBuilder.Build();
            var bell = AssetDatabase.LoadAssetAtPath<AudioClip>(ProceduralMedia.AudioDir + "/SFX_FireAlarmBell_Loop.wav");
            var hiss = AssetDatabase.LoadAssetAtPath<AudioClip>(ProceduralMedia.AudioDir + "/SFX_Water_Sizzle_Loop.wav");
            s_ExitSigns.Clear(); s_Beacons.Clear(); s_BeaconLights.Clear(); s_Bells.Clear();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Materials();

            var env = new GameObject("Environment").transform;
            int envLayer = ProjectSetup.Layer("Environment");

            // ---------------- rooms (floor y = 0, ceiling 3 m) ----------------
            var office = Room("Office", new Vector3(-4f, 1.5f, 0f), new Vector3(8f, 3f, 8f), false);
            var kitchen = Room("Kitchen", new Vector3(3f, 1.5f, -1f), new Vector3(6f, 3f, 6f), false);
            var corridor = Room("Corridor", new Vector3(-1f, 1.5f, 5.25f), new Vector3(14f, 3f, 2.5f), true);

            // floors / ceilings
            EditorKit.Part("Floor_Office", PrimitiveType.Cube, env, new Vector3(-4f, -0.05f, 0f), new Vector3(8f, 0.1f, 8f), _floorOffice, keepCollider: true);
            EditorKit.Part("Floor_Kitchen", PrimitiveType.Cube, env, new Vector3(3f, -0.05f, -1f), new Vector3(6f, 0.1f, 6f), _tile, keepCollider: true);
            EditorKit.Part("Floor_KitchenFill", PrimitiveType.Cube, env, new Vector3(3f, -0.05f, 3f), new Vector3(6f, 0.1f, 2f), _floorKitchen, keepCollider: true);
            EditorKit.Part("Floor_Corridor", PrimitiveType.Cube, env, new Vector3(-1f, -0.05f, 5.25f), new Vector3(14f, 0.1f, 2.5f), _floorOffice, keepCollider: true);
            EditorKit.Part("Ceiling", PrimitiveType.Cube, env, new Vector3(-1f, 3.05f, 1.25f), new Vector3(14f, 0.1f, 10.5f), _ceiling, keepCollider: true);

            // walls (doors: office->corridor at x=-4,z=4 ; office->kitchen at x=0,z=-1 ; corridor exit at x=6,z=5.25)
            WallX(env, "Wall_Office_S", -8f, 0f, -4f);
            WallX(env, "Wall_Kitchen_S", 0f, 6f, -4f);
            WallXDoor(env, "Wall_Office_N", -8f, 0f, 4f, -4f);
            WallX(env, "Wall_Kitchen_N", 0f, 6f, 2f);
            WallX(env, "Wall_KitchenStore", 0f, 6f, 4f);
            WallX(env, "Wall_Corridor_N", -8f, 6f, 6.5f);
            WallZ(env, "Wall_Office_W", -8f, -4f, 6.5f);
            WallZDoor(env, "Wall_Office_Kitchen", 0f, -4f, 4f, -1f);
            WallZ(env, "Wall_Kitchen_E", 6f, -4f, 4f);
            WallZDoor(env, "Wall_Corridor_E", 6f, 4f, 6.5f, 5.25f);

            var doorCorr = Door(env, "Door_Office_Corridor", new Vector3(-4.5f, 0f, 4f), 0f, 0f, office, corridor, true);
            var doorKitchen = Door(env, "Door_Office_Kitchen", new Vector3(0f, 0f, -1.5f), -90f, 75f, office, kitchen, true);
            var doorExit = Door(env, "Door_Exit", new Vector3(6f, 0f, 4.75f), -90f, 0f, corridor, null, false);

            // ---------------- lighting / power ----------------
            var officeLights = new List<Light>(); var officeLamps = new List<Renderer>();
            var kitchenLights = new List<Light>(); var kitchenLamps = new List<Renderer>();
            for (int x = 0; x < 2; x++) for (int z = 0; z < 2; z++)
                    CeilingLamp(env, new Vector3(-6f + x * 4f, 2.98f, -2f + z * 4f), officeLights, officeLamps);
            CeilingLamp(env, new Vector3(3f, 2.98f, -2.5f), kitchenLights, kitchenLamps);
            CeilingLamp(env, new Vector3(3f, 2.98f, 0.5f), kitchenLights, kitchenLamps);
            var corrLights = new List<Light>(); var corrLamps = new List<Renderer>();
            for (int x = 0; x < 3; x++) CeilingLamp(env, new Vector3(-6f + x * 5f, 2.98f, 5.25f), corrLights, corrLamps);

            var emergency = new List<Light>();
            foreach (var p in new[] { new Vector3(-4f, 2.7f, 3.8f), new Vector3(0.2f, 2.7f, -1f), new Vector3(5.8f, 2.7f, 5.25f) })
            {
                var eg = new GameObject("EmergencyLight");
                eg.transform.SetParent(env, false);
                eg.transform.position = p;
                var l = eg.AddComponent<Light>();
                l.type = LightType.Point; l.range = 6f; l.intensity = 1.2f; l.color = new Color(0.85f, 0.95f, 1f);
                emergency.Add(l);
                EditorKit.Part("EmergencyLight_Box", PrimitiveType.Cube, eg.transform, Vector3.zero, new Vector3(0.3f, 0.08f, 0.1f), _lamp);
            }

            var systems = new GameObject("FireSystems").transform;
            var powerGo = new GameObject("PowerSystem");
            powerGo.transform.SetParent(systems, false);
            var power = powerGo.AddComponent<PowerSystem>();
            var pso = new SerializedObject(power);
            var circuits = pso.FindProperty("circuits");
            circuits.arraySize = 3;
            SetCircuit(circuits.GetArrayElementAtIndex(0), "Office sockets + lights", officeLights, officeLamps);
            SetCircuit(circuits.GetArrayElementAtIndex(1), "Kitchen", kitchenLights, kitchenLamps);
            SetCircuit(circuits.GetArrayElementAtIndex(2), "Corridor lighting", corrLights, corrLamps);
            var em = pso.FindProperty("emergencyLights");
            em.arraySize = emergency.Count;
            for (int i = 0; i < emergency.Count; i++) em.GetArrayElementAtIndex(i).objectReferenceValue = emergency[i];
            pso.ApplyModifiedPropertiesWithoutUndo();

            // ---------------- furniture + fuel ----------------
            var furniture = new GameObject("Furniture").transform;
            var bin = WasteBin(furniture, new Vector3(-2.6f, 0f, -2.9f), office);
            Desk(furniture, new Vector3(-3.5f, 0f, -3.1f), office);
            Chair(furniture, new Vector3(-3.4f, 0f, -2.2f), office);
            Sofa(furniture, new Vector3(-7.1f, 0f, 0.5f), office);
            Bookshelf(furniture, new Vector3(-5.8f, 0f, -3.7f), office);
            Boxes(furniture, new Vector3(-1.2f, 0f, -3.4f), office);
            Computer(furniture, new Vector3(-3.9f, 0.76f, -3.35f), office);

            Counter(furniture, new Vector3(3f, 0f, -3.55f), new Vector3(5.6f, 0.9f, 0.7f), kitchen);
            var pan = Stove(furniture, new Vector3(4.2f, 0.9f, -3.55f), kitchen);
            Microwave(furniture, new Vector3(1.8f, 0.9f, -3.6f), kitchen);
            SolventCan(furniture, new Vector3(5.5f, 0f, 1.5f), kitchen);
            Fridge(furniture, new Vector3(5.5f, 0f, -0.4f));
            Table(furniture, new Vector3(2.5f, 0f, 0f));

            // ---------------- detectors / alarm / sprinklers ----------------
            Detector(env, new Vector3(-4f, 2.98f, 0f), office);
            Detector(env, new Vector3(3f, 2.98f, -1f), kitchen);
            Detector(env, new Vector3(-1f, 2.98f, 5.25f), corridor);
            Sprinkler(env, new Vector3(-4f, 2.97f, -2f), office, hiss);
            Sprinkler(env, new Vector3(3f, 2.97f, -2.5f), kitchen, hiss);
            AlarmBell(env, new Vector3(-6f, 2.4f, 6.4f), bell);
            AlarmBell(env, new Vector3(-7.9f, 2.4f, -1f), bell);
            Beacon(env, new Vector3(-2f, 2.6f, 3.9f));
            Beacon(env, new Vector3(1.5f, 2.6f, 1.9f));
            ExitSign(env, new Vector3(-4f, 2.35f, 3.88f), Quaternion.identity);
            ExitSign(env, new Vector3(5.88f, 2.35f, 5.25f), Quaternion.Euler(0f, 90f, 0f));
            ExitSign(env, new Vector3(-0.12f, 2.35f, -1f), Quaternion.Euler(0f, -90f, 0f));

            var alarmGo = new GameObject("AlarmSystem");
            alarmGo.transform.SetParent(systems, false);
            var alarm = alarmGo.AddComponent<AlarmSystem>();
            EditorKit.WireArray(alarm, "bells", s_Bells.ToArray());
            EditorKit.WireArray(alarm, "beaconLights", s_BeaconLights.ToArray());
            EditorKit.WireArray(alarm, "beaconRenderers", s_Beacons.ToArray());
            EditorKit.WireArray(alarm, "exitSigns", s_ExitSigns.ToArray());
            EditorKit.Wire(alarm, "power", power);

            var fsGo = new GameObject("FireSystem");
            fsGo.transform.SetParent(systems, false);
            var fs = fsGo.AddComponent<FireSystem>();
            EditorKit.Wire(fs, "visualPrefab", VisualPrefab());

            var sensorGo = new GameObject("PlayerSmokeSensor");
            sensorGo.transform.SetParent(systems, false);
            var sensor = sensorGo.AddComponent<PlayerSmokeSensor>();
            var smokeVol = sensorGo.AddComponent<Volume>();
            smokeVol.isGlobal = true;
            smokeVol.priority = 10f;
            smokeVol.weight = 0f;
            smokeVol.sharedProfile = SmokeProfile();
            EditorKit.Wire(sensor, "smokeVolume", smokeVol);

            var dbgGo = new GameObject("Debug_Fire");
            dbgGo.transform.SetParent(systems, false);
            var dbg = dbgGo.AddComponent<FireDebugPanel>();
            EditorKit.SetString(dbg, "taskCode", "FIRE");
            EditorKit.SetString(dbg, "title", "Fire simulation");
            var dso = new SerializedObject(dbg);
            dso.FindProperty("toggleKey").intValue = (int)Key.F9;
            dso.FindProperty("visible").boolValue = true;
            dso.ApplyModifiedPropertiesWithoutUndo();

            // ---------------- smoke layers ----------------
            var smokeLayerMat = AssetDatabase.LoadAssetAtPath<Material>(FireAssetsBuilder.MatDir + "/FX_SmokeLayer.mat");
            var smokeMat = AssetDatabase.LoadAssetAtPath<Material>(FireAssetsBuilder.MatDir + "/FX_Smoke_Soft.mat");
            var officeSmoke = SmokeLayer(office, smokeLayerMat, smokeMat);
            var kitchenSmoke = SmokeLayer(kitchen, smokeLayerMat, smokeMat);
            SmokeLayer(corridor, smokeLayerMat, smokeMat);

            // ---------------- lighting / post ----------------
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 0.25f; sun.color = new Color(0.85f, 0.9f, 1f); sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.32f, 0.33f, 0.36f);
            RenderSettings.ambientEquatorColor = new Color(0.24f, 0.22f, 0.2f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.11f, 0.1f);
            var volGo = new GameObject("Global Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Settings/SampleSceneProfile.asset");
            foreach (var c in new[] { new Vector3(-4f, 1.5f, 0f), new Vector3(3f, 1.5f, -1f), new Vector3(-1f, 1.5f, 5.25f) })
            {
                var pg = new GameObject("ReflectionProbe");
                pg.transform.position = c;
                var probe = pg.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime;
                probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                probe.size = new Vector3(8f, 3f, 8f);
            }

            if (envLayer >= 0)
                foreach (Transform t in env) if (t.gameObject.layer == 0) EditorKit.SetLayerRecursive(t.gameObject, envLayer);

            // ---------------- player ----------------
            var spawn = new GameObject("Spawn_FireLab");
            spawn.transform.SetPositionAndRotation(new Vector3(-4f, 0f, 5.3f), Quaternion.Euler(0f, 180f, 0f));
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.transform.SetPositionAndRotation(spawn.transform.position, spawn.transform.rotation);

            // ---------------- edit-mode preview for screenshots ----------------
            Preview(VisualPrefab(), bin, 0.9f);
            Preview(VisualPrefab(), pan, 0.8f);
            officeSmoke.SetPreview(0.85f, 0.6f);
            officeSmoke.Apply(0.85f, 0.6f);
            kitchenSmoke.SetPreview(0.55f, 0.45f);
            kitchenSmoke.Apply(0.55f, 0.45f);

            CapturePoint("CapturePoint_Office", new Vector3(-6.9f, 1.65f, 3.2f), new Vector3(14f, 140f, 0f));
            CapturePoint("CapturePoint_BinFire", new Vector3(-1.4f, 1.3f, -1.2f), new Vector3(22f, -128f, 0f));
            CapturePoint("CapturePoint_Kitchen", new Vector3(1.2f, 1.6f, 1.4f), new Vector3(18f, 145f, 0f));

            EditorKit.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            SandboxSceneBuilder.AddToBuildSettings(ScenePath);
            Debug.Log("[FireLabSceneBuilder] Saved " + ScenePath + $" (doors: {doorCorr.name}, {doorKitchen.name}, {doorExit.name})");
        }

        // =================================================================== materials

        static void Materials()
        {
            _wall = EditorKit.Mat("Wall_Paint_Office", new Color(0.82f, 0.81f, 0.78f), 0.18f);
            _floorOffice = EditorKit.Mat("Floor_Carpet_Grey", new Color(0.33f, 0.35f, 0.38f), 0.08f);
            _floorKitchen = EditorKit.Mat("Floor_Vinyl", new Color(0.55f, 0.52f, 0.47f), 0.45f);
            _tile = EditorKit.Mat("Floor_Tile_Kitchen", new Color(0.72f, 0.72f, 0.7f), 0.6f);
            _ceiling = EditorKit.Mat("Ceiling_Tile", new Color(0.93f, 0.93f, 0.92f), 0.1f);
            _wood = EditorKit.Mat("Wood_Oak_Fuel", new Color(0.56f, 0.39f, 0.22f), 0.4f, 0f, Color.black);
            _woodDark = EditorKit.Mat("Wood_Walnut_Fuel", new Color(0.32f, 0.21f, 0.13f), 0.45f, 0f, Color.black);
            _fabric = EditorKit.Mat("Fabric_Sofa_Fuel", new Color(0.24f, 0.33f, 0.45f), 0.05f, 0f, Color.black);
            _paper = EditorKit.Mat("Cardboard_Fuel", new Color(0.66f, 0.52f, 0.34f), 0.1f, 0f, Color.black);
            _metal = EditorKit.Mat("Metal_Steel", new Color(0.62f, 0.64f, 0.66f), 0.7f, 1f);
            _steel = EditorKit.Mat("Metal_Brushed", new Color(0.75f, 0.76f, 0.78f), 0.55f, 1f);
            _plasticDark = EditorKit.Mat("Plastic_Dark_Fuel", new Color(0.12f, 0.12f, 0.13f), 0.5f, 0f, Color.black);
            _counter = EditorKit.Mat("Counter_Laminate_Fuel", new Color(0.86f, 0.86f, 0.84f), 0.5f, 0f, Color.black);
            _red = EditorKit.Mat("Plastic_Red_Fuel", new Color(0.75f, 0.08f, 0.06f), 0.5f, 0f, Color.black);
            _lamp = EditorKit.Mat("Lamp_Emissive", Color.white, 0.2f, 0f, new Color(2.2f, 2.1f, 1.9f));
            _detector = EditorKit.Mat("Plastic_White", new Color(0.94f, 0.94f, 0.94f), 0.5f);
            _led = EditorKit.Mat("LED_Status", new Color(0.1f, 0.1f, 0.1f), 0.5f, 0f, Color.black);
            _exitSign = EditorKit.Mat("ExitSign_Green", new Color(0.05f, 0.5f, 0.22f), 0.4f, 0f, new Color(0.1f, 1.2f, 0.45f));
            _beacon = EditorKit.Mat("Beacon_Red", new Color(0.8f, 0.05f, 0.03f), 0.6f, 0f, new Color(0.05f, 0f, 0f));
            _screen = EditorKit.Mat("Screen_Dark", new Color(0.03f, 0.04f, 0.06f), 0.9f, 0f, new Color(0.05f, 0.12f, 0.2f));
            _skirting = EditorKit.Mat("Skirting_Grey", new Color(0.30f, 0.31f, 0.33f), 0.3f);
            _doorMat = EditorKit.Mat("Door_FireRated", new Color(0.62f, 0.45f, 0.3f), 0.35f);
        }

        // =================================================================== architecture

        static FireRoom Room(string name, Vector3 center, Vector3 size, bool escape)
        {
            var go = new GameObject("Room_" + name);
            go.transform.position = center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var r = go.AddComponent<FireRoom>();
            r.roomName = name;
            r.isEscapeRoute = escape;
            int l = LayerMask.NameToLayer("Ignore Raycast");
            if (l >= 0) go.layer = l;
            return r;
        }

        static void WallX(Transform p, string name, float x0, float x1, float z)
        {
            float len = x1 - x0;
            EditorKit.Part(name, PrimitiveType.Cube, p, new Vector3((x0 + x1) * 0.5f, 1.5f, z), new Vector3(len, 3f, 0.15f), _wall, keepCollider: true);
            EditorKit.Part(name + "_Skirt", PrimitiveType.Cube, p, new Vector3((x0 + x1) * 0.5f, 0.05f, z), new Vector3(len, 0.1f, 0.17f), _skirting);
        }

        static void WallZ(Transform p, string name, float x, float z0, float z1)
        {
            float len = z1 - z0;
            EditorKit.Part(name, PrimitiveType.Cube, p, new Vector3(x, 1.5f, (z0 + z1) * 0.5f), new Vector3(0.15f, 3f, len), _wall, keepCollider: true);
            EditorKit.Part(name + "_Skirt", PrimitiveType.Cube, p, new Vector3(x, 0.05f, (z0 + z1) * 0.5f), new Vector3(0.17f, 0.1f, len), _skirting);
        }

        static void WallXDoor(Transform p, string name, float x0, float x1, float z, float doorX)
        {
            WallX(p, name + "_A", x0, doorX - 0.5f, z);
            WallX(p, name + "_B", doorX + 0.5f, x1, z);
            EditorKit.Part(name + "_Head", PrimitiveType.Cube, p, new Vector3(doorX, 2.55f, z), new Vector3(1f, 0.9f, 0.15f), _wall, keepCollider: true);
        }

        static void WallZDoor(Transform p, string name, float x, float z0, float z1, float doorZ)
        {
            WallZ(p, name + "_A", x, z0, doorZ - 0.5f);
            WallZ(p, name + "_B", x, doorZ + 0.5f, z1);
            EditorKit.Part(name + "_Head", PrimitiveType.Cube, p, new Vector3(x, 2.55f, doorZ), new Vector3(0.15f, 0.9f, 1f), _wall, keepCollider: true);
        }

        /// <summary>Door leaf on a hinge at hingePos; yaw = closed orientation, openYaw = current opening.</summary>
        static FireDoorLink Door(Transform p, string name, Vector3 hingePos, float yaw, float openDeg, FireRoom a, FireRoom b, bool fireDoor)
        {
            var root = new GameObject(name);
            root.transform.SetParent(p, false);
            root.transform.position = hingePos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var hinge = EditorKit.Pivot("Hinge", root.transform, Vector3.zero, new Vector3(0f, openDeg, 0f));
            EditorKit.Part("Leaf", PrimitiveType.Cube, hinge, new Vector3(0.48f, 1.03f, 0f), new Vector3(0.94f, 2.05f, 0.05f), _doorMat, keepCollider: true);
            EditorKit.Part("Handle", PrimitiveType.Cube, hinge, new Vector3(0.85f, 1.0f, 0.04f), new Vector3(0.12f, 0.02f, 0.03f), _steel);
            EditorKit.Part("Handle2", PrimitiveType.Cube, hinge, new Vector3(0.85f, 1.0f, -0.04f), new Vector3(0.12f, 0.02f, 0.03f), _steel);
            if (fireDoor)
            {
                EditorKit.Part("Closer", PrimitiveType.Cube, hinge, new Vector3(0.22f, 2.0f, 0.05f), new Vector3(0.3f, 0.05f, 0.05f), _metal);
                EditorKit.Part("VisionPanel", PrimitiveType.Cube, hinge, new Vector3(0.48f, 1.45f, 0f), new Vector3(0.2f, 0.6f, 0.055f), _screen);
            }
            var link = root.AddComponent<FireDoorLink>();
            link.roomA = a;
            link.roomB = b;
            link.hinge = hinge;
            link.closedYaw = 0f;
            link.isFireDoor = fireDoor;
            return link;
        }

        static void CeilingLamp(Transform p, Vector3 pos, List<Light> lights, List<Renderer> lamps)
        {
            var panel = EditorKit.Part("LampPanel", PrimitiveType.Cube, p, pos, new Vector3(1.2f, 0.03f, 0.6f), _lamp);
            lamps.Add(panel.GetComponent<Renderer>());
            var lgo = new GameObject("Light_Ceiling");
            lgo.transform.SetParent(p, false);
            lgo.transform.position = pos + Vector3.down * 0.12f;
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point; l.range = 7f; l.intensity = 1.8f; l.color = new Color(1f, 0.96f, 0.9f);
            l.shadows = LightShadows.None;
            lights.Add(l);
        }

        public static void SetCircuit(SerializedProperty c, string name, List<Light> lights, List<Renderer> lamps)
        {
            c.FindPropertyRelative("name").stringValue = name;
            var l = c.FindPropertyRelative("lights");
            l.arraySize = lights.Count;
            for (int i = 0; i < lights.Count; i++) l.GetArrayElementAtIndex(i).objectReferenceValue = lights[i];
            var r = c.FindPropertyRelative("lampRenderers");
            r.arraySize = lamps.Count;
            for (int i = 0; i < lamps.Count; i++) r.GetArrayElementAtIndex(i).objectReferenceValue = lamps[i];
        }

        // =================================================================== fuel furniture

        public static FuelObject Fuel(GameObject go, string fuelId, float kg, FireRoom room, int circuit = -1, int gasLine = -1, params Vector3[] points)
        {
            var f = go.AddComponent<FuelObject>();
            f.fuelType = FireAssetsBuilder.Fuel(fuelId);
            f.fuelMassKg = kg;
            f.room = room;
            f.circuit = circuit;
            f.gasLine = gasLine;
            if (points != null && points.Length > 0)
            {
                f.firePoints = new Transform[points.Length];
                for (int i = 0; i < points.Length; i++) f.firePoints[i] = EditorKit.Pivot("FirePoint" + i, go.transform, points[i]);
            }
            int fireLayer = ProjectSetup.Layer("Fire");
            if (fireLayer >= 0) go.layer = fireLayer;
            return f;
        }

        static FuelObject WasteBin(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("WasteBin_Paper");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Bin", PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.18f, 0f), new Vector3(0.3f, 0.18f, 0.3f), _plasticDark, keepCollider: true);
            EditorKit.Part("PaperTop", PrimitiveType.Sphere, go.transform, new Vector3(0f, 0.34f, 0f), new Vector3(0.26f, 0.1f, 0.26f), _paper);
            var f = Fuel(go, "Paper", 1.5f, room, -1, -1, new Vector3(0f, 0.36f, 0f));
            f.startsBurning = true;
            f.startIntensity = 0.5f;
            return f;
        }

        static void Desk(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("Desk_Wood");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Top", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.74f, 0f), new Vector3(1.6f, 0.04f, 0.8f), _wood, keepCollider: true);
            EditorKit.Part("Pedestal", PrimitiveType.Cube, go.transform, new Vector3(0.55f, 0.36f, 0f), new Vector3(0.45f, 0.72f, 0.7f), _wood, keepCollider: true);
            EditorKit.Part("LegL", PrimitiveType.Cube, go.transform, new Vector3(-0.76f, 0.36f, 0f), new Vector3(0.04f, 0.72f, 0.7f), _wood, keepCollider: true);
            EditorKit.Part("Modesty", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.5f, -0.36f), new Vector3(1.5f, 0.4f, 0.02f), _wood);
            for (int d = 0; d < 3; d++)
                EditorKit.Part("DrawerHandle", PrimitiveType.Cube, go.transform, new Vector3(0.55f, 0.15f + d * 0.22f, 0.36f), new Vector3(0.14f, 0.015f, 0.02f), _steel);
            EditorKit.Part("Papers", PrimitiveType.Cube, go.transform, new Vector3(-0.35f, 0.775f, 0.12f), new Vector3(0.3f, 0.03f, 0.22f), _detector);
            Fuel(go, "Wood", 25f, room, -1, -1, new Vector3(0.55f, 0.4f, 0.2f), new Vector3(-0.4f, 0.76f, 0f));
        }

        static void Chair(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("OfficeChair");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, 160f, 0f);
            EditorKit.Part("Seat", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.47f, 0f), new Vector3(0.5f, 0.08f, 0.5f), _fabric, keepCollider: true);
            EditorKit.Part("Back", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.85f, -0.23f), new Vector3(0.46f, 0.6f, 0.07f), _fabric, keepCollider: true);
            EditorKit.Part("Column", PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.25f, 0f), new Vector3(0.06f, 0.2f, 0.06f), _metal);
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f;
                var leg = EditorKit.Part("Star", PrimitiveType.Cube, go.transform, Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.06f, 0.2f), new Vector3(0.05f, 0.04f, 0.38f), _plasticDark, new Vector3(0f, a, 0f));
                leg.name = "StarLeg" + i;
            }
            Fuel(go, "Upholstery", 6f, room, -1, -1, new Vector3(0f, 0.55f, 0f));
        }

        static void Sofa(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("Sofa_Upholstery");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            EditorKit.Part("Base", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.22f, 0f), new Vector3(2.1f, 0.3f, 0.9f), _fabric, keepCollider: true);
            for (int i = 0; i < 3; i++)
                EditorKit.Part("Cushion" + i, PrimitiveType.Cube, go.transform, new Vector3(-0.66f + i * 0.66f, 0.43f, 0.05f), new Vector3(0.64f, 0.14f, 0.72f), _fabric);
            EditorKit.Part("Back", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.65f, -0.36f), new Vector3(2.1f, 0.6f, 0.2f), _fabric, keepCollider: true);
            EditorKit.Part("ArmL", PrimitiveType.Cube, go.transform, new Vector3(-1.0f, 0.45f, 0f), new Vector3(0.16f, 0.5f, 0.9f), _fabric);
            EditorKit.Part("ArmR", PrimitiveType.Cube, go.transform, new Vector3(1.0f, 0.45f, 0f), new Vector3(0.16f, 0.5f, 0.9f), _fabric);
            Fuel(go, "Upholstery", 30f, room, -1, -1, new Vector3(-0.7f, 0.5f, 0f), new Vector3(0f, 0.5f, 0f), new Vector3(0.7f, 0.5f, 0f));
        }

        static void Bookshelf(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("Bookshelf");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Back", PrimitiveType.Cube, go.transform, new Vector3(0f, 1f, -0.14f), new Vector3(1.2f, 2f, 0.02f), _woodDark, keepCollider: true);
            EditorKit.Part("SideL", PrimitiveType.Cube, go.transform, new Vector3(-0.59f, 1f, 0f), new Vector3(0.03f, 2f, 0.3f), _woodDark, keepCollider: true);
            EditorKit.Part("SideR", PrimitiveType.Cube, go.transform, new Vector3(0.59f, 1f, 0f), new Vector3(0.03f, 2f, 0.3f), _woodDark, keepCollider: true);
            var rnd = new System.Random(3);
            for (int s = 0; s < 5; s++)
            {
                float y = 0.05f + s * 0.45f;
                EditorKit.Part("Shelf" + s, PrimitiveType.Cube, go.transform, new Vector3(0f, y, 0f), new Vector3(1.16f, 0.03f, 0.28f), _woodDark);
                if (s == 4) continue;
                float x = -0.52f;
                while (x < 0.5f)
                {
                    float w = 0.03f + (float)rnd.NextDouble() * 0.04f;
                    float h = 0.24f + (float)rnd.NextDouble() * 0.12f;
                    var m = rnd.NextDouble() < 0.3 ? _red : (rnd.NextDouble() < 0.5 ? _paper : _fabric);
                    EditorKit.Part("Book", PrimitiveType.Cube, go.transform, new Vector3(x + w * 0.5f, y + 0.015f + h * 0.5f, 0f), new Vector3(w, h, 0.22f), m);
                    x += w + 0.004f;
                }
            }
            Fuel(go, "Paper", 30f, room, -1, -1, new Vector3(0f, 0.5f, 0.1f), new Vector3(0f, 1.4f, 0.1f));
        }

        static void Boxes(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("CardboardBoxes");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Box0", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.2f, 0f), new Vector3(0.5f, 0.4f, 0.4f), _paper, keepCollider: true);
            EditorKit.Part("Box1", PrimitiveType.Cube, go.transform, new Vector3(0.05f, 0.55f, 0.02f), new Vector3(0.4f, 0.3f, 0.35f), _paper, new Vector3(0f, 12f, 0f), true);
            EditorKit.Part("Box2", PrimitiveType.Cube, go.transform, new Vector3(0.55f, 0.15f, 0.05f), new Vector3(0.4f, 0.3f, 0.4f), _paper, new Vector3(0f, -8f, 0f), true);
            Fuel(go, "Paper", 6f, room, -1, -1, new Vector3(0.2f, 0.4f, 0f));
        }

        static void Computer(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("Computer_Electrical");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("MonitorStand", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.05f, 0.24f, 0.05f), _plasticDark);
            EditorKit.Part("MonitorBase", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.01f, 0f), new Vector3(0.22f, 0.02f, 0.16f), _plasticDark);
            EditorKit.Part("Monitor", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.38f, 0f), new Vector3(0.6f, 0.36f, 0.04f), _plasticDark, keepCollider: true);
            EditorKit.Part("Screen", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.38f, 0.021f), new Vector3(0.56f, 0.32f, 0.005f), _screen);
            EditorKit.Part("Keyboard", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.01f, 0.28f), new Vector3(0.44f, 0.02f, 0.14f), _plasticDark);
            EditorKit.Part("PowerStrip", PrimitiveType.Cube, go.transform, new Vector3(0.45f, -0.7f, -0.1f), new Vector3(0.3f, 0.04f, 0.06f), _detector);
            Fuel(go, "Electrical", 4f, room, 0, -1, new Vector3(0f, 0.2f, 0f));
        }

        static void Counter(Transform p, Vector3 pos, Vector3 size, FireRoom room)
        {
            var go = new GameObject("KitchenCounter");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Cabinets", PrimitiveType.Cube, go.transform, new Vector3(0f, size.y * 0.5f - 0.02f, 0f), new Vector3(size.x, size.y - 0.04f, size.z), _wood, keepCollider: true);
            EditorKit.Part("Worktop", PrimitiveType.Cube, go.transform, new Vector3(0f, size.y - 0.02f, 0.02f), new Vector3(size.x + 0.02f, 0.04f, size.z + 0.04f), _counter, keepCollider: true);
            int doors = Mathf.FloorToInt(size.x / 0.6f);
            for (int i = 0; i < doors; i++)
                EditorKit.Part("CabHandle", PrimitiveType.Cube, go.transform, new Vector3(-size.x * 0.5f + 0.3f + i * 0.6f, size.y - 0.2f, size.z * 0.5f + 0.01f), new Vector3(0.12f, 0.015f, 0.02f), _steel);
            EditorKit.Part("Splashback", PrimitiveType.Cube, go.transform, new Vector3(0f, size.y + 0.3f, -size.z * 0.5f + 0.01f), new Vector3(size.x, 0.6f, 0.02f), _tile);
            Fuel(go, "Wood", 40f, room, -1, -1, new Vector3(-1.8f, 0.5f, 0.3f), new Vector3(0f, 0.5f, 0.3f), new Vector3(1.8f, 0.5f, 0.3f));
        }

        static FuelObject Stove(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("Stove");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Hob", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.01f, 0f), new Vector3(0.6f, 0.02f, 0.55f), _plasticDark);
            for (int i = 0; i < 4; i++)
                EditorKit.Part("Burner", PrimitiveType.Cylinder, go.transform, new Vector3(i % 2 == 0 ? -0.14f : 0.14f, 0.025f, i < 2 ? -0.12f : 0.12f), new Vector3(0.12f, 0.006f, 0.12f), _metal);
            EditorKit.Part("Hood", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.85f, -0.1f), new Vector3(0.7f, 0.15f, 0.45f), _steel, keepCollider: true);

            // Pan of oil (class F, smotherable) on the front-left burner.
            var pan = new GameObject("FryingPan_Oil");
            pan.transform.SetParent(go.transform, false);
            pan.transform.localPosition = new Vector3(-0.14f, 0.03f, 0.12f);
            EditorKit.Part("Pan", PrimitiveType.Cylinder, pan.transform, new Vector3(0f, 0.03f, 0f), new Vector3(0.28f, 0.03f, 0.28f), _plasticDark, keepCollider: true);
            EditorKit.Part("Oil", PrimitiveType.Cylinder, pan.transform, new Vector3(0f, 0.05f, 0f), new Vector3(0.25f, 0.005f, 0.25f), EditorKit.Mat("Oil_Hot", new Color(0.55f, 0.35f, 0.05f), 0.95f, 0f, Color.black));
            EditorKit.Part("PanHandle", PrimitiveType.Cube, pan.transform, new Vector3(0.24f, 0.05f, 0f), new Vector3(0.2f, 0.02f, 0.03f), _plasticDark);
            var f = Fuel(pan, "CookingOil", 1f, room, -1, -1, new Vector3(0f, 0.06f, 0f));
            f.startsBurning = true;
            f.startIntensity = 0.6f;

            // Gas burner (back-right) fed by gas line 0 - not burning at start.
            var gas = new GameObject("GasBurner");
            gas.transform.SetParent(go.transform, false);
            gas.transform.localPosition = new Vector3(0.14f, 0.03f, -0.12f);
            Fuel(gas, "Gas", 5f, room, -1, 0, new Vector3(0f, 0.01f, 0f));
            return f;
        }

        static void Microwave(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("Microwave_Electrical");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Body", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.15f, 0f), new Vector3(0.5f, 0.3f, 0.38f), _steel, keepCollider: true);
            EditorKit.Part("Door", PrimitiveType.Cube, go.transform, new Vector3(-0.05f, 0.15f, 0.19f), new Vector3(0.36f, 0.24f, 0.01f), _screen);
            Fuel(go, "Electrical", 3f, room, 1, -1, new Vector3(0f, 0.2f, 0f));
        }

        static void SolventCan(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("Jerrycan_Solvent");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Can", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.22f, 0f), new Vector3(0.18f, 0.44f, 0.32f), _red, keepCollider: true);
            EditorKit.Part("Spout", PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.47f, 0.1f), new Vector3(0.05f, 0.04f, 0.05f), _plasticDark);
            EditorKit.Part("Handle", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.47f, -0.05f), new Vector3(0.04f, 0.04f, 0.16f), _red);
            Fuel(go, "Solvent", 5f, room, -1, -1, new Vector3(0f, 0.1f, 0f));
        }

        static void Fridge(Transform p, Vector3 pos)
        {
            var go = new GameObject("Fridge");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Body", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.9f, 0f), new Vector3(0.65f, 1.8f, 0.65f), _detector, keepCollider: true);
            EditorKit.Part("Handle", PrimitiveType.Cube, go.transform, new Vector3(-0.34f, 1.1f, 0.2f), new Vector3(0.03f, 0.5f, 0.03f), _steel, new Vector3(0f, 90f, 0f));
        }

        static void Table(Transform p, Vector3 pos)
        {
            var go = new GameObject("KitchenTable");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Top", PrimitiveType.Cube, go.transform, new Vector3(0f, 0.74f, 0f), new Vector3(1.2f, 0.04f, 0.8f), _wood, keepCollider: true);
            for (int i = 0; i < 4; i++)
                EditorKit.Part("Leg", PrimitiveType.Cube, go.transform, new Vector3((i % 2 == 0 ? -1 : 1) * 0.55f, 0.36f, (i < 2 ? -1 : 1) * 0.35f), new Vector3(0.05f, 0.72f, 0.05f), _metal, keepCollider: true);
        }

        // =================================================================== safety systems

        static void Detector(Transform p, Vector3 pos, FireRoom room)
        {
            var go = new GameObject("SmokeDetector");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Base", PrimitiveType.Cylinder, go.transform, new Vector3(0f, -0.015f, 0f), new Vector3(0.12f, 0.015f, 0.12f), _detector);
            EditorKit.Part("Dome", PrimitiveType.Sphere, go.transform, new Vector3(0f, -0.03f, 0f), new Vector3(0.1f, 0.035f, 0.1f), _detector);
            var led = EditorKit.Part("LED", PrimitiveType.Sphere, go.transform, new Vector3(0.035f, -0.045f, 0f), new Vector3(0.012f, 0.012f, 0.012f), _led);
            var d = go.AddComponent<SmokeDetector>();
            EditorKit.Wire(d, "room", room);
            EditorKit.Wire(d, "led", led.GetComponent<Renderer>());
        }

        static void Sprinkler(Transform p, Vector3 pos, FireRoom room, AudioClip clip)
        {
            var go = new GameObject("SprinklerHead");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Body", PrimitiveType.Cylinder, go.transform, new Vector3(0f, -0.02f, 0f), new Vector3(0.025f, 0.02f, 0.025f), _steel);
            EditorKit.Part("Deflector", PrimitiveType.Cylinder, go.transform, new Vector3(0f, -0.05f, 0f), new Vector3(0.05f, 0.003f, 0.05f), _steel);
            EditorKit.Part("Bulb", PrimitiveType.Capsule, go.transform, new Vector3(0f, -0.035f, 0f), new Vector3(0.008f, 0.012f, 0.008f), _beacon);
            var steam = AssetDatabase.LoadAssetAtPath<Material>(FireAssetsBuilder.MatDir + "/FX_Steam.mat");
            var spray = FireAssetsBuilder.MakePS("Spray", go.transform, steam);
            var main = spray.main;
            main.playOnAwake = false;
            main.startLifetime = 0.8f; main.startSpeed = 3.5f; main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.gravityModifier = 1f; main.maxParticles = 400;
            var em = spray.emission; em.rateOverTime = 250f;
            var sh = spray.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 70f; sh.radius = 0.02f; sh.rotation = new Vector3(90f, 0f, 0f);
            spray.Stop();
            var src = go.AddComponent<AudioSource>();
            src.clip = clip; src.loop = true; src.playOnAwake = false; src.spatialBlend = 1f; src.maxDistance = 15f;
            var s = go.AddComponent<Project.Fire.Sprinkler>();
            EditorKit.Wire(s, "room", room);
            EditorKit.Wire(s, "spray", spray);
            EditorKit.Wire(s, "sprayAudio", src);
            EditorKit.SetBool(s, "enabledInScenario", false); // optional; scenarios switch them on
        }

        static void AlarmBell(Transform p, Vector3 pos, AudioClip clip)
        {
            var go = new GameObject("AlarmBell");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Gong", PrimitiveType.Cylinder, go.transform, Vector3.zero, new Vector3(0.22f, 0.03f, 0.22f), _red, new Vector3(90f, 0f, 0f));
            EditorKit.Part("Striker", PrimitiveType.Cube, go.transform, new Vector3(0f, -0.06f, 0.03f), new Vector3(0.05f, 0.08f, 0.04f), _metal);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip; src.loop = true; src.playOnAwake = false; src.spatialBlend = 0.85f;
            src.minDistance = 3f; src.maxDistance = 40f; src.volume = 0.8f;
            s_Bells.Add(src);
        }

        static void Beacon(Transform p, Vector3 pos)
        {
            var go = new GameObject("AlarmBeacon");
            go.transform.SetParent(p, false);
            go.transform.position = pos;
            EditorKit.Part("Base", PrimitiveType.Cube, go.transform, new Vector3(0f, 0f, 0f), new Vector3(0.1f, 0.06f, 0.06f), _detector);
            var lens = EditorKit.Part("Lens", PrimitiveType.Sphere, go.transform, new Vector3(0f, -0.05f, 0f), new Vector3(0.08f, 0.06f, 0.08f), _beacon);
            s_Beacons.Add(lens.GetComponent<Renderer>());
            var l = new GameObject("BeaconLight").AddComponent<Light>();
            l.transform.SetParent(go.transform, false);
            l.transform.localPosition = new Vector3(0f, -0.15f, 0f);
            l.type = LightType.Point; l.range = 5f; l.intensity = 2.5f; l.color = new Color(1f, 0.15f, 0.08f); l.enabled = false;
            s_BeaconLights.Add(l);
        }

        static void ExitSign(Transform p, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("ExitSign");
            go.transform.SetParent(p, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var panel = EditorKit.Part("Panel", PrimitiveType.Cube, go.transform, Vector3.zero, new Vector3(0.42f, 0.16f, 0.03f), _exitSign);
            s_ExitSigns.Add(panel.GetComponent<Renderer>());
            // Running-man pictogram (white, simplified) facing -Z (into the room).
            var white = EditorKit.Mat("Sign_White_Emissive", Color.white, 0.4f, 0f, new Color(1.6f, 1.6f, 1.6f));
            EditorKit.Part("Head", PrimitiveType.Sphere, go.transform, new Vector3(-0.08f, 0.045f, -0.017f), new Vector3(0.025f, 0.025f, 0.004f), white);
            EditorKit.Part("Body", PrimitiveType.Cube, go.transform, new Vector3(-0.09f, 0.005f, -0.017f), new Vector3(0.015f, 0.05f, 0.004f), white, new Vector3(0f, 0f, -20f));
            EditorKit.Part("LegA", PrimitiveType.Cube, go.transform, new Vector3(-0.07f, -0.035f, -0.017f), new Vector3(0.012f, 0.045f, 0.004f), white, new Vector3(0f, 0f, 35f));
            EditorKit.Part("LegB", PrimitiveType.Cube, go.transform, new Vector3(-0.105f, -0.035f, -0.017f), new Vector3(0.012f, 0.045f, 0.004f), white, new Vector3(0f, 0f, -30f));
            EditorKit.Part("Arrow", PrimitiveType.Cube, go.transform, new Vector3(0.08f, 0f, -0.017f), new Vector3(0.12f, 0.02f, 0.004f), white);
            EditorKit.Part("ArrowTip", PrimitiveType.Cube, go.transform, new Vector3(0.135f, 0f, -0.017f), new Vector3(0.04f, 0.04f, 0.004f), white, new Vector3(0f, 0f, 45f));
            EditorKit.Part("Door", PrimitiveType.Cube, go.transform, new Vector3(-0.15f, 0f, -0.017f), new Vector3(0.04f, 0.11f, 0.004f), white);
        }

        public static SmokeLayerVisual SmokeLayer(FireRoom room, Material layerMat, Material puffMat)
        {
            var puffs = FireAssetsBuilder.MakePS("SmokePuffs", room.transform, puffMat);
            var main = puffs.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.11f, 0.1f, 0.095f), new Color(0.18f, 0.17f, 0.16f));
            main.maxParticles = 140;
            var em = puffs.emission; em.rateOverTime = 0f;
            var sh = puffs.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = Vector3.one;
            var col = puffs.colorOverLifetime; col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(FireAssetsBuilder.Grad(Color.white, Color.white, 0f, 0.55f, 0.5f, 0f));
            var rot = puffs.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            var noise = puffs.noise; noise.enabled = true; noise.strength = 0.15f; noise.frequency = 0.2f; noise.scrollSpeed = 0.1f;
            room.gameObject.SetActive(false); // wire before OnEnable builds the planes
            var vis = room.gameObject.AddComponent<SmokeLayerVisual>();
            EditorKit.Wire(vis, "layerMaterial", layerMat);
            EditorKit.Wire(vis, "puffs", puffs);
            room.gameObject.SetActive(true);
            return vis;
        }

        public static VolumeProfile SmokeProfile()
        {
            const string path = "Assets/_Project/Settings/SmokeExposureProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.5f);
            vig.smoothness.Override(0.8f);
            vig.color.Override(new Color(0.08f, 0.05f, 0.03f));
            var ca = profile.Add<ColorAdjustments>(true);
            ca.saturation.Override(-45f);
            ca.postExposure.Override(-0.6f);
            ca.colorFilter.Override(new Color(0.85f, 0.8f, 0.72f));
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>Loaded on demand: references to assets go stale when other assets are (re)imported mid-build.</summary>
        public static FireVisual VisualPrefab()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(FireAssetsBuilder.VisualPrefabPath);
            return go != null ? go.GetComponent<FireVisual>() : null;
        }

        public static void Preview(FireVisual prefab, FuelObject fuel, float intensity)
        {
            if (prefab == null || fuel == null) throw new System.InvalidOperationException("Preview needs a FireVisual prefab and a fuel");
            var v = ((GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject)).GetComponent<FireVisual>();
            var pt = fuel.PointTransform(0);
            v.transform.SetParent(pt, false);
            v.transform.localPosition = Vector3.zero;
            var p = v.gameObject.AddComponent<FirePreview>();
            p.fuel = fuel.fuelType;
            p.intensity = intensity;
            v.ApplyImmediate(fuel.fuelType, intensity);
            v.name = "FirePreview";
        }

        static void CapturePoint(string name, Vector3 pos, Vector3 euler)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
        }
    }
}
