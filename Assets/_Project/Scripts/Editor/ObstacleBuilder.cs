using System.Collections.Generic;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.XR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.EditorTools
{
    /// <summary>
    /// Burning debris that comes down on the evacuation routes (<see cref="DebrisSpot"/>): the piece prefabs (charred
    /// beam, box, jacket) and the six spots of the building. Three are in the corridor in front of the office and kitchen
    /// doors (middle of a level), three inside the final exits (end of a level).
    /// </summary>
    public static class ObstacleBuilder
    {
        const string Dir = "Assets/_Project/Prefabs/Obstacles";
        const string Sfx = "Assets/_Project/Audio/Imported/Kenney/ImpactSounds/Audio/";
        const string ScenePath = "Assets/_Project/Scenes/FireBuilding.unity";
        const float BeamLength = 1.6f, BeamThick = 0.09f, BeamWide = 0.13f, BoxHeight = 0.4f, BoxSide = 0.42f;

        /// <summary>Adds (or replaces) the obstacles in the existing building scene, nothing else is rebuilt.</summary>
        public static void BuildAndRefreshScene()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Transform root = null;
            foreach (var go in scene.GetRootGameObjects()) if (go.name == "FireBuilding") root = go.transform;
            if (root == null) throw new System.Exception("[Obstacles] FireBuilding root not found in " + ScenePath);
            Place(root);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        public static void Place(Transform root)
        {
            var old = root.Find("Obstacles");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            FireAssetsBuilder.BuildDebrisFuel();
            EditorKit.EnsureFolder(Dir);
            var beam = BuildBeam();
            var box = BuildBox();
            var jacket = BuildJacket();
            var parent = EditorKit.Pivot("Obstacles", root, Vector3.zero);

            // Middle of the level: in the corridor, right outside the doors people come out of.
            var route = new Vector3(1.5f, 2f, 0.9f);
            Spot(parent, "Debris_OfficeDoorA", DebrisSpot.Kind.Route, new Vector3(14.4f, 0f, 7.75f), 0f, route, 4.5f, beam, box, null, ("F1", 1, 40f), ("F3", 1, 40f));
            Spot(parent, "Debris_OfficeDoorB", DebrisSpot.Kind.Route, new Vector3(20.4f, 0f, 7.75f), 0f, route, 4.5f, beam, box, null, ("F1", 1, 40f), ("F3", 1, 40f));
            Spot(parent, "Debris_KitchenDoor", DebrisSpot.Kind.Route, new Vector3(23.9f, 0f, 7.75f), 0f, route, 4.5f, beam, box, null, ("F1", 1, 40f), ("F2", 2, 60f), ("F3", 1, 40f));
            // End of the level: inside the final exits (the main entrance is the fire itself in F3).
            Spot(parent, "Debris_ExitEast", DebrisSpot.Kind.Exit, new Vector3(28.7f, 0f, 8.2f), 90f, new Vector3(2.2f, 2f, 1.1f), 6f, beam, box, jacket, ("F1", 2, 60f), ("F2", 4, 90f), ("F3", 2, 60f));
            Spot(parent, "Debris_ExitNorth", DebrisSpot.Kind.Exit, new Vector3(23.6f, 0f, 14.9f), 0f, new Vector3(1.9f, 2f, 1.1f), 6f, beam, box, jacket, ("F1", 2, 60f), ("F2", 4, 90f), ("F3", 2, 60f));
            Spot(parent, "Debris_ExitMain", DebrisSpot.Kind.Exit, new Vector3(3f, 0f, 1.2f), 0f, new Vector3(2.2f, 2f, 1.1f), 6f, beam, box, jacket, ("F1", 2, 60f), ("F2", 4, 90f));
            Debug.Log("[Obstacles] 6 debris spots placed.");
        }

        // ------------------------------------------------------------------ spots

        static void Spot(Transform parent, string name, DebrisSpot.Kind kind, Vector3 pos, float yaw, Vector3 zone, float trigger,
            GameObject beam, GameObject box, GameObject jacket, params (string scenario, int steps, float orAfter)[] arming)
        {
            var t = EditorKit.Pivot(name, parent, pos, new Vector3(0f, yaw, 0f));
            var spot = t.gameObject.AddComponent<DebrisSpot>();
            var pieces = new List<Object>();
            float half = zone.x * 0.5f;

            // A pile that holds: the box on the floor, one beam from the floor over its edge, the other across that beam.
            // Wider passages push the two beams apart so that the whole width is taken.
            float spread = half - 0.75f;
            var boxAt = new Vector3(0.25f + spread * 0.5f, BoxHeight * 0.5f, 0f);
            pieces.Add(Piece(box, t, "Box", boxAt, Quaternion.identity, 0.12f, new Vector3(25f, 40f, 15f)));
            pieces.Add(Beam(beam, t, "BeamA", new Vector3(-0.75f + spread * 0.5f, 0.05f, -0.28f), new Vector3(0.79f, 0.4f, 0.24f), 0.3f));
            pieces.Add(Beam(beam, t, "BeamB", new Vector3(0.74f - spread * 0.2f, 0.05f, -0.36f), new Vector3(-1.02f, 0.33f, 0.14f), 0.55f));
            if (jacket != null)
                pieces.Add(Piece(jacket, t, "Jacket", new Vector3(-half * 0.45f, 0.07f, 0.3f), Quaternion.Euler(0f, 14f, 0f), 0.85f, new Vector3(35f, 50f, 20f)));

            var obs = t.gameObject.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, 1f, 0f);
            // Up to the walls: nobody is led through the gap beside the pile.
            obs.size = new Vector3(zone.x + 0.3f, 2f, zone.z);
            obs.carving = true;
            obs.enabled = false;

            var src = t.gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 1f; src.minDistance = 2f; src.maxDistance = 25f;

            var so = new SerializedObject(spot);
            so.FindProperty("kind").enumValueIndex = (int)kind;
            so.FindProperty("zone").vector3Value = zone;
            so.FindProperty("triggerDistance").floatValue = trigger;
            var a = so.FindProperty("arming");
            a.arraySize = arming.Length;
            for (int i = 0; i < arming.Length; i++)
            {
                a.GetArrayElementAtIndex(i).FindPropertyRelative("scenario").stringValue = arming[i].scenario;
                a.GetArrayElementAtIndex(i).FindPropertyRelative("afterSteps").intValue = arming[i].steps;
                a.GetArrayElementAtIndex(i).FindPropertyRelative("orAfterSeconds").floatValue = arming[i].orAfter;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorKit.WireArray(spot, "pieces", pieces.ToArray());
            EditorKit.Wire(spot, "blocker", obs);
            EditorKit.Wire(spot, "dust", Dust(t, zone));
            EditorKit.Wire(spot, "audioSource", src);
            EditorKit.Wire(spot, "creakClip", Clip("impactPlank_medium_000"));
            EditorKit.Wire(spot, "crashClip", Clip("impactWood_heavy_000"));
        }

        static AudioClip Clip(string id)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + id + ".ogg");
            if (c == null) Debug.LogWarning("[Obstacles] missing sound " + id);
            return c;
        }

        /// <summary>A beam whose low end lies at <paramref name="low"/> and that points along <paramref name="dir"/>.</summary>
        static DebrisPiece Beam(GameObject prefab, Transform spot, string name, Vector3 low, Vector3 dir, float delay)
        {
            dir.Normalize();
            Vector3 fwd = Vector3.Cross(dir, Vector3.up).normalized;
            return Piece(prefab, spot, name, low + dir * (BeamLength * 0.5f), Quaternion.LookRotation(fwd, Vector3.Cross(fwd, dir)), delay, new Vector3(10f, 15f, 30f));
        }

        static DebrisPiece Piece(GameObject prefab, Transform spot, string name, Vector3 restPos, Quaternion restRot, float delay, Vector3 tilt)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, spot);
            go.name = spot.name + "_" + name;
            go.transform.localPosition = restPos + Vector3.down * DebrisPiece.ParkDepth; // out of sight in the editor as well
            go.transform.localRotation = restRot;
            var p = go.GetComponent<DebrisPiece>();
            var so = new SerializedObject(p);
            so.FindProperty("restPosition").vector3Value = restPos;
            so.FindProperty("restEuler").vector3Value = restRot.eulerAngles;
            so.FindProperty("dropDelay").floatValue = delay;
            so.FindProperty("dropTilt").vector3Value = tilt;
            so.ApplyModifiedPropertiesWithoutUndo();
            return p;
        }

        static ParticleSystem Dust(Transform spot, Vector3 zone)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ProceduralMedia.TextureDir + "/T_SmokePuff.png");
            var ps = FireAssetsBuilder.MakePS("Dust", spot, FireAssetsBuilder.ParticleMat("FX_DebrisDust", tex, false, true, new Color(0.62f, 0.58f, 0.52f, 0.45f)));
            var main = ps.main;
            main.playOnAwake = true; main.loop = true; main.maxParticles = 160;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.gravityModifier = 0.05f;
            var em = ps.emission; em.rateOverTime = 0f; // only what the spot emits
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.position = new Vector3(0f, 1.3f, 0f);
            sh.scale = new Vector3(zone.x, 2.2f, zone.z);
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = FireAssetsBuilder.Grad(Color.white, Color.white, 0f, 0.8f, 0.4f, 0f);
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.5f));
            return ps;
        }

        // ------------------------------------------------------------------ pieces

        static GameObject BuildBeam()
        {
            var root = new GameObject("Debris_Beam");
            var wood = EditorKit.Mat("Debris_CharredWood", new Color(0.2f, 0.13f, 0.085f), 0.12f);
            Mesh("Wood", root.transform, ProcMesh.Save(ProcMesh.RoundedBox(new Vector3(BeamLength, BeamThick, BeamWide), 0.012f), "M_DebrisBeam"), wood);
            // Splintered ends and a broken batten: reads as part of the ceiling frame.
            EditorKit.Part("SplinterL", PrimitiveType.Cube, root.transform, new Vector3(-BeamLength * 0.5f, 0.012f, 0.02f), new Vector3(0.14f, 0.035f, 0.045f), wood, new Vector3(0f, 14f, 9f));
            EditorKit.Part("SplinterR", PrimitiveType.Cube, root.transform, new Vector3(BeamLength * 0.5f, -0.01f, -0.025f), new Vector3(0.18f, 0.03f, 0.04f), wood, new Vector3(0f, -10f, -7f));
            EditorKit.Part("Batten", PrimitiveType.Cube, root.transform, new Vector3(0.32f, BeamThick * 0.5f + 0.012f, 0f), new Vector3(0.05f, 0.025f, 0.34f), wood, new Vector3(0f, 12f, 0f));
            var col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(BeamLength, BeamThick, BeamWide);
            return Finish(root, 3.5f, "Poutre brûlée", "Burnt beam", "عارضة محترقة", new[] { "impactWood_heavy_001", "impactWood_heavy_002", "impactPlank_medium_001" },
                new Vector3(-0.45f, BeamThick * 0.5f, 0f), new Vector3(0.4f, BeamThick * 0.5f, 0f));
        }

        static GameObject BuildBox()
        {
            var root = new GameObject("Debris_Box");
            var model = RoomKit.Prop(root.transform, RoomKit.KenneyPath("cardboardBoxClosed"), Vector3.zero, 0f, BoxHeight, false, false, false, false);
            if (model != null)
            {
                var b = RoomKit.Bounds(model);
                var s = model.transform.localScale;
                model.transform.localScale = new Vector3(s.x * BoxSide / b.size.x, s.y, s.z * BoxSide / b.size.z);
                b = RoomKit.Bounds(model);
                model.transform.position -= b.center;
            }
            else EditorKit.Part("Cardboard", PrimitiveType.Cube, root.transform, Vector3.zero, new Vector3(BoxSide, BoxHeight, BoxSide), EditorKit.Mat("Debris_Cardboard", new Color(0.6f, 0.43f, 0.26f), 0.1f));
            var col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(BoxSide, BoxHeight, BoxSide);
            return Finish(root, 2f, "Carton en feu", "Burning box", "صندوق مشتعل", new[] { "impactSoft_heavy_000", "impactSoft_heavy_001" }, new Vector3(0.05f, BoxHeight * 0.5f, 0.02f));
        }

        /// <summary>The jacket of the suit character, baked lying flat (no hands, no shirt collar skin).</summary>
        static GameObject BuildJacket()
        {
            var root = new GameObject("Debris_Jacket");
            Bounds b = new Bounds(Vector3.zero, new Vector3(0.6f, 0.1f, 0.7f));
            var mesh = BakeJacket(out var mats);
            if (mesh != null)
            {
                mesh = ProcMesh.Save(mesh, "M_DebrisJacket");
                b = mesh.bounds;
                var go = Mesh("Cloth", root.transform, mesh, mats[0]);
                go.GetComponent<MeshRenderer>().sharedMaterials = mats;
            }
            else EditorKit.Part("Cloth", PrimitiveType.Cube, root.transform, Vector3.zero, b.size, EditorKit.Mat("Debris_Cloth", new Color(0.1f, 0.12f, 0.2f), 0.05f));
            var col = root.AddComponent<BoxCollider>();
            // The body of the jacket; the sleeves hang free.
            col.center = b.center;
            col.size = new Vector3(Mathf.Min(b.size.x, 0.6f), Mathf.Max(0.08f, b.size.y), b.size.z);
            return Finish(root, 1f, "Veste en feu", "Burning jacket", "سترة مشتعلة", new[] { "impactSoft_heavy_002", "impactSoft_heavy_003" }, new Vector3(0f, b.max.y * 0.6f, 0.1f));
        }

        static Mesh BakeJacket(out Material[] mats)
        {
            mats = null;
            var model = RoomKit.Model(RoomKit.QuaterniusPath("UltimateModularMen", "Man_Suit"));
            if (model == null) return null;
            var inst = Object.Instantiate(model);
            try
            {
                inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    Debug.Log("[Obstacles] suit part " + smr.name + " " + smr.bounds.size.ToString("F2") + " mats " + string.Join(",", System.Array.ConvertAll(smr.sharedMaterials, m => m != null ? m.name : "-")));
                    if (smr.name.IndexOf("Body", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var baked = new Mesh();
                    smr.BakeMesh(baked, true);
                    var keep = new List<int>();
                    var keepMats = new List<Material>();
                    for (int i = 0; i < smr.sharedMaterials.Length && i < baked.subMeshCount; i++)
                    {
                        var m = smr.sharedMaterials[i];
                        if (m == null || m.name.IndexOf("Skin", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        keep.Add(i); keepMats.Add(m);
                    }
                    if (keep.Count == 0) return null;
                    var mesh = ProcMesh.Slice(baked, (p, q, r, sm) => true, keep.ToArray());
                    // Standing -> lying on its back, flattened (an empty jacket).
                    var v = mesh.vertices;
                    var used = new Bounds(); bool any = false;
                    var l2w = smr.transform.localToWorldMatrix;
                    for (int i = 0; i < v.Length; i++) { var w = l2w.MultiplyPoint3x4(v[i]); v[i] = new Vector3(w.x, w.z * 0.4f, -w.y); }
                    for (int k = 0; k < mesh.subMeshCount; k++)
                        foreach (int i in mesh.GetTriangles(k)) { if (!any) { used = new Bounds(v[i], Vector3.zero); any = true; } else used.Encapsulate(v[i]); }
                    for (int i = 0; i < v.Length; i++) v[i] -= used.center;
                    mesh.vertices = v;
                    mesh.RecalculateNormals();
                    mesh.RecalculateTangents();
                    mesh.bounds = new Bounds(Vector3.zero, used.size);
                    mats = keepMats.ToArray();
                    Debug.Log("[Obstacles] jacket baked " + used.size.ToString("F2") + " " + string.Join(",", keepMats.ConvertAll(m => m.name)));
                    return mesh;
                }
                return null;
            }
            finally { Object.DestroyImmediate(inst); }
        }

        static GameObject Mesh(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject Finish(GameObject root, float kg, string fr, string en, string ar, string[] sounds, params Vector3[] firePoints)
        {
            try
            {
                var fuel = root.AddComponent<FuelObject>();
                fuel.fuelType = FireAssetsBuilder.Fuel("Debris");
                fuel.fuelMassKg = 0.6f;
                fuel.firePoints = new Transform[firePoints.Length];
                for (int i = 0; i < firePoints.Length; i++) fuel.firePoints[i] = EditorKit.Pivot("FirePoint" + i, root.transform, firePoints[i]);
                fuel.charRenderers = root.GetComponentsInChildren<Renderer>();

                var rb = root.AddComponent<Rigidbody>();
                rb.mass = kg; rb.isKinematic = true; rb.useGravity = false;
                rb.linearDamping = 0.1f; rb.angularDamping = 0.6f;
                var grip = EditorKit.Pivot("GripPoint", root.transform, Vector3.zero);
                var src = root.AddComponent<AudioSource>();
                src.playOnAwake = false; src.spatialBlend = 1f; src.minDistance = 1.5f; src.maxDistance = 20f;

                var piece = root.AddComponent<DebrisPiece>();
                EditorKit.SetString(piece, "displayName", fr);
                EditorKit.SetString(piece, "nameFR", fr);
                EditorKit.SetString(piece, "nameEN", en);
                EditorKit.SetString(piece, "nameAR", ar);
                EditorKit.SetString(piece, "logCode", "DEBRIS_TAKEN");
                EditorKit.SetBool(piece, "snapToBrackets", false);
                EditorKit.Wire(piece, "gripPoint", grip);
                EditorKit.Wire(piece, "fuel", fuel);
                EditorKit.Wire(piece, "audioSource", src);
                EditorKit.WireArray(piece, "impactClips", System.Array.ConvertAll(sounds, s => (Object)Clip(s)));
                EditorKit.WireArray(piece, "highlightRenderers", root.GetComponentsInChildren<MeshRenderer>());

                var xr = root.AddComponent<XRGrabInteractable>();
                xr.attachTransform = grip;
                xr.colliders.Clear();
                xr.colliders.Add(root.GetComponent<Collider>());
                root.AddComponent<XRInteractableBridge>();
                EditorKit.SetLayerRecursive(root, LayerMask.NameToLayer("Interactable"));
                return PrefabUtility.SaveAsPrefabAsset(root, Dir + "/" + root.name + ".prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
