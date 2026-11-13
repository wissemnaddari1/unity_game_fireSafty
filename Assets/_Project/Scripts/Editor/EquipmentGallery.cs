using Project.Fire;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools > Equipment > Build Gallery Scene: every equipment prefab on a turntable-style studio floor,
    /// lit by key/fill/rim lights, with close-up capture points. Used to review models before they go
    /// into the building (screenshots in Docs/Screens).
    /// </summary>
    public static class EquipmentGallery
    {
        public const string ScenePath = "Assets/_Project/Scenes/Gallery_Equipment.unity";

        [MenuItem("Tools/Equipment/Build Gallery Scene", priority = 11)]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var floorMat = MaterialLibraryBuilder.Surface("concrete_floor_02");
            if (floorMat == null) floorMat = EditorKit.Mat("Gallery_Floor", new Color(0.5f, 0.5f, 0.52f), 0.3f);
            var wallMat = MaterialLibraryBuilder.Surface("plastered_wall");
            if (wallMat == null) wallMat = EditorKit.Mat("Gallery_Wall", new Color(0.8f, 0.8f, 0.78f), 0.2f);
            var root = new GameObject("Gallery").transform;
            RoomKit.Slab(root, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(8f, 0.1f, 5f), floorMat, 2f);
            RoomKit.Slab(root, "BackWall", new Vector3(0f, 1.5f, 2.55f), new Vector3(8f, 3f, 0.1f), wallMat, 2f);

            var sun = new GameObject("Key").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.6f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.type = LightType.Point; fill.range = 8f; fill.intensity = 2.5f; fill.transform.position = new Vector3(-2f, 2f, -2f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.58f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.4f, 0.4f, 0.4f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.2f, 0.2f);

            string[] items = { "EXT_Water", "EXT_Foam", "EXT_CO2", "EXT_Powder", "FirstAidKit", "GlovesBox" };
            for (int i = 0; i < items.Length; i++)
            {
                var p = EquipmentBuilder.Prefab(items[i]);
                if (p == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(p, root);
                go.transform.position = new Vector3(-2.5f + i * 0.75f, 0f, 0.2f);
                go.transform.rotation = Quaternion.Euler(0f, 200f, 0f);
                var rb = go.GetComponent<Rigidbody>();
                if (rb != null) rb.isKinematic = true;
            }
            // Wall-mounted items on the back wall.
            var wall = new GameObject("WallItems").transform;
            wall.SetParent(root, false);
            wall.position = new Vector3(0f, 0f, 2.5f);
            wall.rotation = Quaternion.Euler(0f, 180f, 0f);
            FacilityKit.ResetCollections();
            EquipmentBuilder.PlaceExtinguisherStation(wall, "EXT_CO2", wall.position + new Vector3(2.8f, 0f, 0f), wall.rotation);
            Place("FireBlanketStation", wall, new Vector3(1.8f, 0f, 0f));
            Place("CallPoint", wall, new Vector3(1.0f, 1.4f, 0f));
            Place("DistributionBoard", wall, new Vector3(-0.4f, -0.2f, 0f));
            Place("GasValve", wall, new Vector3(-1.5f, 0f, 0f));
            Place("HoseReel", wall, new Vector3(-2.7f, 0f, 0f));
            FacilityKit.WallSign(wall, "ExitSign", FacilityKit.SignKind.ExitRight, new Vector3(0.5f, 2.5f, 0.0f), Quaternion.identity, 0.2f);
            FacilityKit.WallSign(wall, "AedSign", FacilityKit.SignKind.AED, new Vector3(-0.9f, 2.4f, 0.0f), Quaternion.identity, 0.2f);
            FacilityKit.WallSign(wall, "AssemblySign", FacilityKit.SignKind.Assembly, new Vector3(-2.0f, 2.5f, 0.0f), Quaternion.identity, 0.25f);
            FacilityKit.WallSign(wall, "NoLift", FacilityKit.SignKind.NoLift, new Vector3(2.3f, 2.5f, 0.0f), Quaternion.identity, 0.2f);
            FacilityKit.AlarmSounder(wall, wall.position + new Vector3(-3.3f, 2.4f, -0.02f), wall.rotation);
            FacilityKit.Door(root, "TestDoor", new Vector3(3.2f, 0f, -1.2f), 90f, 0.93f, null, null, true, true, 2.1f, 25f);

            // Orientation test: Kenney props at yaw 0 with a +Z arrow (top-down capture).
            string[] k = { "desk", "chairDesk", "computerScreen", "loungeSofa", "kitchenStove", "toilet", "bookcaseClosed", "chair" };
            var red = EditorKit.Mat("Gallery_ArrowRed", Color.red, 0.3f, 0f, new Color(1f, 0f, 0f));
            for (int i = 0; i < k.Length; i++)
            {
                var pos = new Vector3(-3.5f + i * 1.0f, 0f, -1.8f);
                RoomKit.Prop(root, RoomKit.KenneyPath(k[i]), pos, 0f, k[i] == "desk" || k[i] == "loungeSofa" ? 0.8f : 0.6f, k[i] == "desk" || k[i] == "loungeSofa");
                EditorKit.Part("ArrowZ", PrimitiveType.Cube, root, pos + new Vector3(0f, 0.02f, 0.55f), new Vector3(0.05f, 0.02f, 0.3f), red);
            }
            Cap("KenneyTopDown", new Vector3(0f, 5.5f, -1.8f), new Vector3(90f, 0f, 0f));
            Cap("Extinguishers", new Vector3(-1.1f, 0.75f, -1.6f), new Vector3(12f, 0f, 0f));
            Cap("ExtCloseUp", new Vector3(-2.2f, 0.62f, -0.45f), new Vector3(8f, 25f, 0f));
            Cap("WallRight", new Vector3(1.4f, 1.55f, 0.4f), new Vector3(8f, 0f, 0f));
            Cap("WallLeft", new Vector3(-1.6f, 1.5f, 0.2f), new Vector3(8f, 0f, 0f));
            Cap("Door", new Vector3(1.4f, 1.4f, -2.4f), new Vector3(5f, 55f, 0f));

            EditorKit.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            SandboxSceneBuilder.AddToBuildSettings(ScenePath);
        }

        static void Place(string prefab, Transform wall, Vector3 local)
        {
            var p = EquipmentBuilder.Prefab(prefab);
            if (p == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(p, wall);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.identity;
        }

        static void Cap(string name, Vector3 pos, Vector3 euler)
        {
            var go = new GameObject("CapturePoint_" + name);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
        }
    }
}
