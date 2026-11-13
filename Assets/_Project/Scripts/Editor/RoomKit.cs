using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Project.EditorTools
{
    /// <summary>
    /// Interior construction kit (FS-T4): world-UV slabs (walls, floors, ceilings keep a constant texel
    /// density with the Poly Haven PBR sets), walls with door/window openings, suspended ceiling tiles,
    /// LED panel lights, skirting, and Kenney / Quaternius / Poly Haven props auto-scaled to real-world size
    /// and dropped onto the surface below them (nothing floats).
    /// </summary>
    public static class RoomKit
    {
        const string Kenney = EditorUtil.ImportedRoot + "/Kenney/FurnitureKit/";
        const string Quaternius = EditorUtil.ImportedRoot + "/Quaternius/";
        const string PolyHavenModels = EditorUtil.ImportedRoot + "/PolyHaven/Models/";

        public struct Opening
        {
            public float start, width, bottom, height;
            public Opening(float start, float width, float bottom, float height) { this.start = start; this.width = width; this.bottom = bottom; this.height = height; }
            public static Opening Door(float start, float width = 1.0f, float height = 2.15f) => new Opening(start, width, 0f, height);
            public static Opening Window(float start, float width, float sill = 0.9f, float height = 1.4f) => new Opening(start, width, sill, height);
        }

        // ------------------------------------------------------------------ slabs

        /// <summary>Axis-aligned box with world-space UVs (uvMeters = texture repeat size). Collider included.</summary>
        public static GameObject Slab(Transform parent, string name, Vector3 center, Vector3 size, Material mat, float uvMeters = 2f, bool collider = true, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var mesh = BoxMesh(size, uvMeters, center);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider) { var bc = go.AddComponent<BoxCollider>(); bc.size = size; }
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                                                       StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
            int env = LayerMask.NameToLayer("Environment");
            if (env >= 0) go.layer = env;
            return go;
        }

        static Mesh BoxMesh(Vector3 s, float uvm, Vector3 worldCenter)
        {
            var v = new List<Vector3>(24); var n = new List<Vector3>(24); var uv = new List<Vector2>(24); var t = new List<int>(36);
            Vector3 h = s * 0.5f;
            void Face(Vector3 normal, Vector3 u, Vector3 w, float du, float dw)
            {
                int i = v.Count;
                Vector3 c = Vector3.Scale(normal, h);
                Vector3 hu = u * du * 0.5f, hw = w * dw * 0.5f;
                Vector3[] p = { c - hu - hw, c + hu - hw, c + hu + hw, c - hu + hw };
                foreach (var q in p)
                {
                    v.Add(q); n.Add(normal);
                    Vector3 wp = q + worldCenter;
                    uv.Add(new Vector2(Vector3.Dot(wp, u), Vector3.Dot(wp, w)) / uvm);
                }
                // winding: front face must be clockwise seen from the normal side
                if (Vector3.Dot(Vector3.Cross(u, w), normal) > 0f) { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
                else { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
            }
            Face(Vector3.up, Vector3.right, Vector3.forward, s.x, s.z);
            Face(Vector3.down, Vector3.right, Vector3.forward, s.x, s.z);
            Face(Vector3.right, Vector3.forward, Vector3.up, s.z, s.y);
            Face(Vector3.left, Vector3.forward, Vector3.up, s.z, s.y);
            Face(Vector3.forward, Vector3.right, Vector3.up, s.x, s.y);
            Face(Vector3.back, Vector3.right, Vector3.up, s.x, s.y);
            var m = new Mesh { name = "Slab" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
            Unwrapping.GenerateSecondaryUVSet(m);
            return m;
        }

        /// <summary>
        /// Straight wall from a to b (on the floor at y=floorY), thickness t, height h, with openings measured
        /// along the wall from a. Each side can have its own material (sideA = left of a→b).
        /// </summary>
        public static Transform Wall(Transform parent, string name, Vector3 a, Vector3 b, float h, float t, Material sideA, Material sideB,
            params Opening[] openings)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            Vector3 dir = b - a; dir.y = 0f;
            float len = dir.magnitude;
            dir /= Mathf.Max(0.0001f, len);
            bool alongX = Mathf.Abs(dir.x) > Mathf.Abs(dir.z);
            // Build segments in wall space (x along wall, y up), then place axis-aligned (walls are X or Z aligned).
            var segs = new List<(float x0, float x1, float y0, float y1)>();
            var sorted = new List<Opening>(openings);
            sorted.Sort((p, q) => p.start.CompareTo(q.start));
            float cursor = 0f;
            foreach (var o in sorted)
            {
                if (o.start > cursor) segs.Add((cursor, o.start, 0f, h));
                if (o.bottom > 0f) segs.Add((o.start, o.start + o.width, 0f, o.bottom));
                if (o.bottom + o.height < h) segs.Add((o.start, o.start + o.width, o.bottom + o.height, h));
                cursor = o.start + o.width;
            }
            if (cursor < len) segs.Add((cursor, len, 0f, h));
            int k = 0;
            foreach (var s in segs)
            {
                float cx = (s.x0 + s.x1) * 0.5f, cy = (s.y0 + s.y1) * 0.5f;
                Vector3 c = a + dir * cx + Vector3.up * cy;
                Vector3 size = alongX ? new Vector3(s.x1 - s.x0, s.y1 - s.y0, t) : new Vector3(t, s.y1 - s.y0, s.x1 - s.x0);
                var go = Slab(root, name + "_" + k++, c, size, sideA, 2f);
                if (sideB != null && sideB != sideA)
                {
                    // Two materials: split the slab into two half-thickness skins.
                    Object.DestroyImmediate(go);
                    Vector3 side = Vector3.Cross(Vector3.up, dir).normalized; // left of a->b is -side... keep consistent
                    Vector3 half = alongX ? new Vector3(size.x, size.y, t * 0.5f) : new Vector3(t * 0.5f, size.y, size.z);
                    Slab(root, name + "_" + k + "A", c - side * t * 0.25f, half, sideA, 2f);
                    Slab(root, name + "_" + k + "B", c + side * t * 0.25f, half, sideB, 2f);
                }
            }
            return root;
        }

        /// <summary>Skirting board along a wall face (offset is the wall face position, normal points into the room).</summary>
        public static void Skirting(Transform parent, Vector3 from, Vector3 to, Vector3 normal, Material mat)
        {
            Vector3 c = (from + to) * 0.5f + normal * 0.008f + Vector3.up * 0.05f;
            Vector3 d = to - from;
            Vector3 size = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector3(Mathf.Abs(d.x), 0.1f, 0.016f) : new Vector3(0.016f, 0.1f, Mathf.Abs(d.z));
            Slab(parent, "Skirting", c, size, mat, 1f, false, false);
        }

        // ------------------------------------------------------------------ ceiling + lights

        static Material s_CeilingTile;

        public static Material CeilingTileMat()
        {
            if (s_CeilingTile != null) return s_CeilingTile;
            const int S = 512;
            var px = new Color[S * S];
            var rnd = new System.Random(3);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    bool edge = x < 6 || y < 6 || x > S - 7 || y > S - 7;
                    float speck = (float)rnd.NextDouble() * 0.05f;
                    float c = edge ? 0.62f : 0.93f - speck;
                    px[y * S + x] = new Color(c, c, c * 0.98f, 1f);
                }
            EditorKit.EnsureFolder(SignArt.Dir);
            string path = SignArt.Dir + "/T_CeilingTile.png";
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true);
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            s_CeilingTile = EquipmentBuilder.TexMat("Ceiling_Tile", AssetDatabase.LoadAssetAtPath<Texture2D>(path), 0.15f);
            return s_CeilingTile;
        }

        /// <summary>Suspended ceiling (600 mm tiles) over a rectangle, with LED panels every few tiles. Returns the panel lights.</summary>
        public static List<Light> Ceiling(Transform parent, string name, Rect xz, float y, float lightSpacing = 2.4f, float lux = 1f, bool panels = true)
        {
            var lights = new List<Light>();
            var c = new Vector3(xz.center.x, y + 0.01f, xz.center.y);
            Slab(parent, name, c, new Vector3(xz.width, 0.02f, xz.height), CeilingTileMat(), 0.6f, true, false);
            if (!panels) return lights;
            var panelMat = EditorKit.Mat("Ceiling_LEDPanel", new Color(0.95f, 0.96f, 1f), 0.5f, 0f, new Color(2.4f, 2.35f, 2.2f));
            int nx = Mathf.Max(1, Mathf.RoundToInt(xz.width / lightSpacing));
            int nz = Mathf.Max(1, Mathf.RoundToInt(xz.height / lightSpacing));
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float px = xz.xMin + (i + 0.5f) * xz.width / nx;
                    float pz = xz.yMin + (j + 0.5f) * xz.height / nz;
                    var panel = EditorKit.Part("LEDPanel", PrimitiveType.Cube, parent, new Vector3(px, y - 0.005f, pz), new Vector3(0.6f, 0.012f, 0.6f), panelMat, null, false, false);
                    panel.name = name + "_Panel";
                    var l = new GameObject(name + "_Light").AddComponent<Light>();
                    l.transform.SetParent(parent, false);
                    l.transform.position = new Vector3(px, y - 0.25f, pz);
                    l.type = LightType.Point;
                    l.range = lightSpacing * 2.2f;
                    l.intensity = 1.6f * lux;
                    l.color = new Color(1f, 0.97f, 0.92f);
                    l.shadows = LightShadows.None;
                    l.lightmapBakeType = LightmapBakeType.Mixed;
                    lights.Add(l);
                }
            return lights;
        }

        // ------------------------------------------------------------------ props

        static readonly Dictionary<string, GameObject> s_Models = new Dictionary<string, GameObject>();

        public static GameObject Model(string path)
        {
            if (s_Models.TryGetValue(path, out var m) && m != null) return m;
            m = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            s_Models[path] = m;
            return m;
        }

        public static string KenneyPath(string id) => Kenney + id + ".fbx";
        public static string QuaterniusPath(string pack, string id) => Quaternius + pack + "/" + id + ".fbx";
        public static string PolyHavenPath(string id) => PolyHavenModels + id + "/" + id + ".fbx";

        /// <summary>
        /// Instantiates a model, scales it uniformly so its height (or longest side if byLength) equals size,
        /// rotates it, and drops it so its base rests on the first collider below (desk top, floor).
        /// </summary>
        public static GameObject Prop(Transform parent, string modelPath, Vector3 pos, float yaw, float size, bool byLength = false,
            bool drop = true, bool collider = true, bool isStatic = true)
        {
            var model = Model(modelPath);
            if (model == null) { Debug.LogWarning("[RoomKit] missing model " + modelPath); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one;
            go.transform.position = Vector3.zero;
            var b = Bounds(go);
            float measure = byLength ? Mathf.Max(b.size.x, b.size.z) : b.size.y;
            float scale = measure > 0.0001f ? size / measure : 1f;
            go.transform.localScale = Vector3.one * scale;
            b = Bounds(go);
            // Sanity: a model whose axis convention differs (lying down) would explode in size. Reject it.
            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (!byLength && maxDim > size * 5f + 1f)
            {
                Debug.LogWarning($"[RoomKit] {modelPath}: implausible proportions after scaling ({b.size}), skipped.");
                Object.DestroyImmediate(go);
                return null;
            }
            Vector3 offset = new Vector3(go.transform.position.x - b.center.x, go.transform.position.y - b.min.y, go.transform.position.z - b.center.z);
            float floor = pos.y;
            Physics.SyncTransforms();
            if (drop && Physics.Raycast(pos + Vector3.up * 0.05f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) floor = hit.point.y;
            go.transform.position = new Vector3(pos.x, floor, pos.z) + offset;
            if (collider)
            {
                var bc = go.AddComponent<BoxCollider>();
                b = Bounds(go);
                bc.center = go.transform.InverseTransformPoint(b.center);
                var ls = go.transform.lossyScale;
                bc.size = new Vector3(b.size.x / ls.x, b.size.y / ls.y, b.size.z / ls.z);
                // rotated props: approximate (bounds are world aligned)
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, 0f)) % 90f > 1f) bc.size *= 0.85f;
                else if (Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, -90f)) < 1f)
                    bc.size = new Vector3(bc.size.z, bc.size.y, bc.size.x);
            }
            if (isStatic)
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        public static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        public static void SyncTransforms() => Physics.SyncTransforms();
    }
}
