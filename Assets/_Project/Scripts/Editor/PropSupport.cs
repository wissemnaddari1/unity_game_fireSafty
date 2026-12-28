using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Nothing hangs in the air: things that stand on a desk, a table, a counter or a shelf are lowered onto the real
    /// surface under them (their heights were typed in by hand, up to 38 cm too high).
    /// </summary>
    public static class PropSupport
    {
        /// <summary>Furniture things stand on; what hangs on a wall or from the ceiling is never moved.</summary>
        static readonly string[] Surfaces = { "desk", "table", "kitchenCabinet", "kitchenStove", "kitchenSink", "bookcase", "Fire_F3_ArchiveShelf" };
        const float Touching = 0.004f, MaxDrop = 0.45f;

        static bool Hangs(string n) => n.Contains("Upper") || n.Contains("Artwork") || n.Contains("Sign") || n.Contains("Station") || n.Contains("television")
                                       || n.Contains("Whiteboard") || n.Contains("Detector") || n.Contains("Sprinkler") || n.Contains("Tray") || n.Contains("hood");

        /// <summary>Lowers every floating item; returns what was moved.</summary>
        public static List<string> Settle(Transform building)
        {
            var moved = new List<string>();
            foreach (var (item, gap, on) in Floating(building))
            {
                item.position += Vector3.down * gap;
                moved.Add(item.name + " " + item.position.ToString("F2") + " down " + (gap * 100f).ToString("F0") + " cm onto " + on);
            }
            Physics.SyncTransforms();
            Debug.Log("[Props] " + moved.Count + " item(s) lowered onto the surface below:\n" + string.Join("\n", moved));
            return moved;
        }

        /// <summary>Items with air between them and the furniture below.</summary>
        public static List<(Transform item, float gap, string on)> Floating(Transform building)
        {
            var res = new List<(Transform, float, string)>();
            var temps = new List<GameObject>();
            var owner = new Dictionary<Collider, Transform>();
            var surfaces = new List<MeshCollider>();
            try
            {
                foreach (var group in new[] { "Furniture", "SafetyEquipment" })
                {
                    var root = building.Find(group);
                    if (root == null) continue;
                    foreach (Transform p in root)
                    {
                        if (Hangs(p.name) || System.Array.FindIndex(Surfaces, s => p.name.StartsWith(s)) < 0) continue;
                        foreach (var mf in p.GetComponentsInChildren<MeshFilter>())
                        {
                            if (mf.sharedMesh == null) continue;
                            var go = new GameObject("SupportCheck") { hideFlags = HideFlags.HideAndDontSave };
                            go.transform.SetParent(mf.transform, false);
                            var mc = go.AddComponent<MeshCollider>();
                            mc.sharedMesh = mf.sharedMesh;
                            temps.Add(go); surfaces.Add(mc); owner[mc] = p;
                        }
                    }
                }
                Physics.SyncTransforms();
                foreach (var group in new[] { "Furniture", "SafetyEquipment" })
                {
                    var root = building.Find(group);
                    if (root == null) continue;
                    foreach (Transform p in root)
                    {
                        if (Hangs(p.name) || p.GetComponentInChildren<MeshRenderer>() == null) continue;
                        var b = RoomKit.Bounds(p.gameObject);
                        if (b.min.y < 0.2f || b.size.y > 0.7f || Mathf.Max(b.size.x, b.size.z) > 0.8f) continue; // on the floor / not a thing on a table
                        float gap = float.MaxValue; string on = null;
                        const int N = 7;
                        for (int i = 0; i < N; i++)
                            for (int j = 0; j < N; j++)
                            {
                                var ray = new Ray(new Vector3(Mathf.Lerp(b.min.x, b.max.x, (i + 0.5f) / N), b.min.y + 0.03f, Mathf.Lerp(b.min.z, b.max.z, (j + 0.5f) / N)), Vector3.down);
                                foreach (var c in surfaces)
                                {
                                    if (owner[c] == p || !c.Raycast(ray, out var hit, MaxDrop + 0.03f)) continue;
                                    float g = hit.distance - 0.03f;
                                    if (g < gap) { gap = g; on = owner[c].name; }
                                }
                            }
                        if (on != null && gap > Touching) res.Add((p, gap, on));
                    }
                }
            }
            finally { foreach (var t in temps) Object.DestroyImmediate(t); }
            return res;
        }

        /// <summary>
        /// Things in the air: neither on the floor, nor on something, nor against a wall, nor under a ceiling. A sign or a
        /// shelf in a wall opening has nothing behind it and shows up here.
        /// </summary>
        public static List<(Transform item, float held)> Hanging(Transform building)
        {
            var res = new List<(Transform, float)>();
            var temps = new List<GameObject>();
            var owner = new Dictionary<Collider, Transform>();
            var layer = 31; // only the temporary colliders of this check
            try
            {
                foreach (var group in new[] { "Architecture", "Furniture", "SafetyEquipment", "FirstAid" })
                {
                    var g = building.Find(group);
                    if (g == null) continue;
                    foreach (Transform p in g)
                        foreach (var mf in p.GetComponentsInChildren<MeshFilter>())
                        {
                            if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null || mf.GetComponent<TMPro.TMP_Text>() != null) continue;
                            var go = new GameObject("HoldCheck") { hideFlags = HideFlags.HideAndDontSave, layer = layer };
                            go.transform.SetParent(mf.transform, false);
                            var mc = go.AddComponent<MeshCollider>();
                            mc.sharedMesh = mf.sharedMesh;
                            temps.Add(go); owner[mc] = p;
                        }
                }
                Physics.SyncTransforms();
                var scene = building.gameObject.scene.GetPhysicsScene();
                var hits = new RaycastHit[16];
                foreach (var group in new[] { "Furniture", "SafetyEquipment", "FirstAid" })
                {
                    var g = building.Find(group);
                    if (g == null) continue;
                    foreach (Transform p in g)
                    {
                        bool any = false; var b = new Bounds();
                        foreach (var text in p.GetComponentsInChildren<TMPro.TMP_Text>())
                        {
                            text.ForceMeshUpdate(true, true);
                            var l = text.textBounds;
                            if (l.size.x < 0.01f || l.size.x > 50f) continue;
                            for (int k = 0; k < 4; k++)
                            {
                                Vector3 q = text.transform.TransformPoint(l.center + new Vector3(k % 2 == 0 ? -l.extents.x : l.extents.x, k < 2 ? -l.extents.y : l.extents.y, 0f));
                                if (any) b.Encapsulate(q); else { b = new Bounds(q, Vector3.zero); any = true; }
                            }
                        }
                        foreach (var r in p.GetComponentsInChildren<MeshRenderer>())
                        {
                            if (r.GetComponent<TMPro.TMP_Text>() != null) continue;
                            if (r.bounds.size.sqrMagnitude < 1e-6f) continue;
                            if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
                        }
                        if (!any || b.min.y < 0.12f) continue;
                        float held = 0f;
                        bool flat = Mathf.Min(b.size.x, b.size.z) < 0.05f; // signs, pictures, lettering: only a wall holds them
                        for (int axis = 0; axis < 3; axis++)
                            foreach (float sign in new[] { -1f, 1f })
                            {
                                if (flat && axis == 1) continue;
                                Vector3 dir = Vector3.zero; dir[axis] = sign;
                                int u = (axis + 1) % 3, v = (axis + 2) % 3, n = 0;
                                const int N = 6;
                                for (int i = 0; i < N; i++)
                                    for (int j = 0; j < N; j++)
                                    {
                                        Vector3 o = b.center;
                                        o[axis] -= sign * b.extents[axis]; // through the item: what is fixed on a wall often reaches into it
                                        o[u] = Mathf.Lerp(b.min[u], b.max[u], (i + 0.5f) / N);
                                        o[v] = Mathf.Lerp(b.min[v], b.max[v], (j + 0.5f) / N);
                                        int c = scene.Raycast(o, dir, hits, b.size[axis] + 0.08f, 1 << layer, QueryTriggerInteraction.Ignore);
                                        for (int k = 0; k < c; k++) if (owner.TryGetValue(hits[k].collider, out var w) && w != p) { n++; break; }
                                    }
                                // Against a wall most of the back must be covered; standing or hanging, a part is enough.
                                held = Mathf.Max(held, n / (float)(N * N) / (axis == 1 ? 0.3f : 0.75f));
                            }
                        if (held < 1f) res.Add((p, held));
                    }
                }
            }
            finally { foreach (var t in temps) Object.DestroyImmediate(t); }
            return res;
        }

        /// <summary>Arabic letters drawn on top of the letter beside them.</summary>
        public static List<string> CrowdedLetters(Transform building)
        {
            var res = new List<string>();
            foreach (var t in building.GetComponentsInChildren<TMPro.TextMeshPro>())
            {
                t.ForceMeshUpdate(true, true);
                var info = t.textInfo;
                for (int i = 1; i < info.characterCount; i++)
                {
                    var a = info.characterInfo[i - 1]; var b = info.characterInfo[i];
                    if (a.character < 0xFB50 || b.character < 0xFB50 || a.lineNumber != b.lineNumber || !a.isVisible || !b.isVisible) continue;
                    if (b.bottomLeft.x < (a.bottomLeft.x + a.bottomRight.x) * 0.5f)
                        res.Add(t.transform.parent.name + "/" + t.name + " U+" + ((int)a.character).ToString("X4") + " U+" + ((int)b.character).ToString("X4"));
                }
            }
            return res;
        }

        /// <summary>Lettering cut off by its box (Arabic letters are taller than the Latin ones the box was made for).</summary>
        public static List<Transform> CutOff(Transform building)
        {
            var res = new List<Transform>();
            foreach (var t in building.GetComponentsInChildren<TMPro.TextMeshPro>())
            {
                if (string.IsNullOrEmpty(t.text)) continue;
                t.ForceMeshUpdate(true, true);
                if (t.isTextTruncated) res.Add(t.transform);
            }
            return res;
        }

        /// <summary>Lists what hangs in the air in the saved building (changes nothing).</summary>
        public static void ReportHanging()
        {
            var scene = EditorSceneManager.OpenScene(StartSceneOpener.FireBuildingPath, OpenSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "FireBuilding")
                    foreach (var (item, held) in Hanging(go.transform))
                    {
                        Debug.Log("[Hanging] " + item.parent.name + "/" + item.name + " held " + held.ToString("F2") + " at " + item.position.ToString("F2"));
                    }
        }

        // ------------------------------------------------------------------ the existing scene

        /// <summary>
        /// The same corrections in the saved building, without rebuilding it: items lowered onto their tables, wall
        /// items away from the windows, walkable floor around the furniture, debris spots.
        /// </summary>
        public static void RepairScene()
        {
            if (TextKit.FixArabicSpacing()) Debug.Log("[Props] Arabic letters no longer pushed onto their neighbour");
            var scene = EditorSceneManager.OpenScene(StartSceneOpener.FireBuildingPath, OpenSceneMode.Single);
            Transform root = null;
            foreach (var go in scene.GetRootGameObjects()) if (go.name == "FireBuilding") root = go.transform;
            if (root == null) throw new System.Exception("[Props] FireBuilding root not found");
            var log = new StringBuilder();
            var furniture = root.Find("Furniture");
            Rehang(furniture, "televisionModern", new Vector3(0.25f, 1.90f, 4.40f), new Vector2(2.9f, 6.81f), 90f, log);
            Rehang(furniture, "televisionModern", new Vector3(3.50f, 1.86f, 15.80f), new Vector2(6.80f, 12.7f), 90f, log);
            Rehang(furniture, "speakerSmall", new Vector3(29.60f, 2.30f, 4.00f), new Vector2(29.80f, 6.4f), 0f, log);
            Rehang(furniture, "Artwork", new Vector3(7.90f, 1.60f, 5.60f), new Vector2(1.4f, 6.90f), -90f, log);
            Rehang(furniture, "Artwork", new Vector3(8.10f, 1.60f, 0.90f), new Vector2(8.095f, 0.66f), 0f, log);
            Rehang(furniture, "Artwork", new Vector3(29.80f, 1.60f, 4.40f), new Vector2(29.83f, 5.6f), 0f, log);
            Rehang(furniture, "Artwork", new Vector3(6.86f, 1.60f, 12.70f), new Vector2(5.3f, 9.50f), 90f, log);
            Rehang(furniture, "Whiteboard", new Vector3(0.22f, 1.49f, 12.70f), new Vector2(0.22f, 14.75f), 0f, log);
            // Hung on the glass of the west window: to the wall beside the main entrance.
            foreach (Transform t in root.Find("SafetyEquipment"))
                if (t.name == "Station_EXT_Water" && (t.position - new Vector3(0.16f, 0f, 3.3f)).magnitude < 0.2f)
                { t.SetPositionAndRotation(new Vector3(4.4f, 0f, 0.16f), Quaternion.identity); log.Append("\n  extinguisher beside the entrance"); }
            // Out of the west aisle: the first chair could not be left on that side.
            foreach (Transform t in furniture)
                if (t.name == "Printer" && Mathf.Abs(t.position.z - 1.0f) < 0.05f)
                { t.position += Vector3.back * 0.45f; log.Append("\n  printer"); }
            if (furniture.Find("CableTrayRods") == null) CableTrayRods(furniture);
            if (furniture.Find("TelevisionShelf") == null)
            {
                var tvs = new List<GameObject>();
                foreach (Transform t in furniture) if (t.name == "televisionModern") tvs.Add(t.gameObject);
                foreach (var tv in tvs)
                {
                    var c = RoomKit.Bounds(tv).center;
                    if ((c - new Vector3(2.9f, c.y, 6.81f)).magnitude < 0.2f) TvShelf(furniture, tv, Vector3.forward, 6.925f);
                    else if ((c - new Vector3(6.8f, c.y, 12.7f)).magnitude < 0.2f) TvShelf(furniture, tv, Vector3.right, 6.925f);
                }
            }
            foreach (Transform t in furniture) if (t.name == "tableCross") SetHeight(t.gameObject, 0.8f);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                // The passage to the corridor (x 5 to 7.2, up to 2.4 m) has no wall: the AED, its sign and the lettering hung in it.
                if (t.name == "FirstAidSign") t.position = new Vector3(4.0f, 2.05f, t.position.z);
                else if (t.name == "AedSign") t.position = new Vector3(7.6f, t.position.y, t.position.z);
                else if (t.name == "ReceptionSign" && t is RectTransform lettering) { lettering.anchoredPosition3D = new Vector3(6.1f, 2.65f, 6.91f); t.GetComponent<TMPro.TMP_Text>().overflowMode = TMPro.TextOverflowModes.Overflow; EditorUtility.SetDirty(lettering); }
                else if (t.name == "AedShelf") t.position = new Vector3(7.6f, t.position.y, t.position.z);
                else if (t.name == "AED" && Mathf.Abs(t.position.z - 6.78f) < 0.1f && Mathf.Abs(t.position.x - 6.8f) < 0.1f) t.position += Vector3.right * 0.8f;
                else if (t.name == "coatRackStanding" && Mathf.Abs(RoomKit.Bounds(t.gameObject).center.x - 7.5f) < 0.3f) t.position += new Vector3(-2.88f, 0f, 0.1f);
                else if (t.name == "kitchenBlender" && t.position.x < 25f) t.position += Vector3.right * 0.85f;
            }
            foreach (var t in CutOff(root))
            {
                var text = t.GetComponent<TMPro.TMP_Text>();
                text.overflowMode = TMPro.TextOverflowModes.Overflow;
                EditorUtility.SetDirty(text);
                log.Append("\n  lettering was cut off: ").Append(t.parent.name).Append('/').Append(t.name).Append(' ').Append(t.position.ToString("F1"));
            }
            Rehang(furniture, "Artwork", new Vector3(4.50f, 1.60f, 6.90f), new Vector2(7.90f, 5.98f), 90f, log);
            Debug.Log("[Props] rehung:" + log);
            BuildingBuilder.OpenPlinths(root);
            Settle(root);

            var surface = Object.FindAnyObjectByType<NavMeshSurface>();
            if (surface == null) throw new System.Exception("[Props] no NavMeshSurface");
            BuildingBuilder.Bake(surface);
            EditorUtility.SetDirty(surface);
            ObstacleBuilder.Place(root);
            // The walkable floor is smaller now: whoever would get up into a corner stands up behind the chair instead.
            foreach (var s in Object.FindObjectsByType<Project.AI.SeatAnchor>())
            {
                if (s.Stand == null || s.Chair == null || SeatBuilder.OnNavMesh(s.Stand.position)) continue;
                Vector3 behind = s.transform.position - s.transform.forward * SeatBuilder.StandBehind;
                behind.y = s.Stand.position.y;
                if (SeatBuilder.SideClear(behind, s.Chair.gameObject, 0.3f) && SeatBuilder.OnNavMesh(behind)) s.Stand.position = behind;
            }
            var seats = SeatValidator.ValidateChairs(true);
            foreach (var f in seats) Debug.Log("[Seats] WRONG " + f);
            Debug.Log("[Seats] " + seats.Count + " wrong; still floating: " + Floating(root).Count);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Only the façade band across the outside doorways of the saved building; everything else stays as it is.</summary>
        public static void OpenDoorways()
        {
            var scene = EditorSceneManager.OpenScene(StartSceneOpener.FireBuildingPath, OpenSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "FireBuilding") Debug.Log("[Props] doorways opened: " + BuildingBuilder.OpenPlinths(go.transform));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>A television with a foot stands on a shelf on the wall.</summary>
        public static void TvShelf(Transform furniture, GameObject tv, Vector3 toWall, float wall)
        {
            if (tv == null) return;
            var b = RoomKit.Bounds(tv);
            bool x = Mathf.Abs(toWall.x) > 0.5f;
            float at = x ? b.center.x : b.center.z, front = at - 0.17f, depth = wall - front;
            var size = x ? new Vector3(depth, 0.03f, 0.75f) : new Vector3(0.75f, 0.03f, depth);
            var centre = new Vector3(x ? front + depth * 0.5f : b.center.x, b.min.y - 0.015f, x ? b.center.z : front + depth * 0.5f);
            RoomKit.Slab(furniture, "TelevisionShelf", centre, size, EditorKit.Mat("Bld_Shelf", new Color(0.16f, 0.17f, 0.19f), 0.4f), 1f, false);
        }

        /// <summary>Same length and width, another height (feet stay on the floor).</summary>
        public static void SetHeight(GameObject go, float height)
        {
            if (go == null) return;
            var b = RoomKit.Bounds(go);
            if (Mathf.Abs(b.size.y - height) < 0.005f) return;
            var s = go.transform.localScale;
            go.transform.localScale = new Vector3(s.x, s.y * height / b.size.y, s.z);
            go.transform.position += Vector3.up * (b.min.y - RoomKit.Bounds(go).min.y);
        }

        /// <summary>The cable tray hangs from the ceiling by threaded rods (it had nothing holding it).</summary>
        public static void CableTrayRods(Transform furniture)
        {
            var rods = EditorKit.Pivot("CableTrayRods", furniture, Vector3.zero);
            var steel = EditorKit.Mat("Bld_CableTray", new Color(0.6f, 0.6f, 0.62f), 0.5f, 0.8f);
            foreach (float z in new[] { 10.2f, 12.6f, 15.0f })
                foreach (float x in new[] { 8.86f, 9.14f })
                    EditorKit.Part("Rod", PrimitiveType.Cylinder, rods, new Vector3(x, 2.66f, z), new Vector3(0.012f, 0.14f, 0.012f), steel, null, false, false);
        }

        static void Rehang(Transform group, string name, Vector3 centre, Vector2 to, float turn, StringBuilder log)
        {
            foreach (Transform t in group)
            {
                if (t.name != name) continue;
                var b = RoomKit.Bounds(t.gameObject);
                if ((b.center - centre).magnitude > 0.12f) continue;
                if (turn != 0f) t.RotateAround(b.center, Vector3.up, turn);
                b = RoomKit.Bounds(t.gameObject);
                t.position += new Vector3(to.x - b.center.x, 0f, to.y - b.center.z);
                log.Append("\n  ").Append(name).Append(' ').Append(centre.ToString("F1")).Append(" -> ").Append(RoomKit.Bounds(t.gameObject).center.ToString("F2"));
                return;
            }
            log.Append("\n  (").Append(name).Append(" at ").Append(centre.ToString("F1")).Append(" already moved)");
        }
    }
}
