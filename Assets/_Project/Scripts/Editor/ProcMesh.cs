using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Procedural meshes for detailed multi-part builds (only where no imported model exists):
    /// lathe (bodies, nozzles, horns), torus (pin ring), tube along a path (hoses, cables), rounded box
    /// (AED case, call point), and mesh slicing of imported models. Saved as assets so prefabs keep them.
    /// </summary>
    public static class ProcMesh
    {
        public const string Dir = "Assets/_Project/Art/Generated/Meshes";

        public static Mesh Save(Mesh m, string name)
        {
            EditorKit.EnsureFolder(Dir);
            string path = Dir + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            m.name = name;
            m.RecalculateBounds();
            if (existing != null)
            {
                EditorUtility.CopySerialized(m, existing);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Revolves a (radius, height) profile around Y. Profile from bottom to top.</summary>
        public static Mesh Lathe(Vector2[] profile, int segments = 32, bool capBottom = true, bool capTop = true)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            int rings = profile.Length;
            float total = 0f;
            var acc = new float[rings];
            for (int i = 1; i < rings; i++) { total += Vector2.Distance(profile[i], profile[i - 1]); acc[i] = total; }
            for (int s = 0; s <= segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                for (int i = 0; i < rings; i++)
                {
                    var p = profile[i];
                    v.Add(new Vector3(ca * p.x, p.y, sa * p.x));
                    Vector2 d = i < rings - 1 ? profile[i + 1] - p : p - profile[i - 1];
                    if (i > 0 && i < rings - 1) d = profile[i + 1] - profile[i - 1];
                    var nn = new Vector2(d.y, -d.x).normalized;
                    n.Add(new Vector3(ca * nn.x, nn.y, sa * nn.x));
                    uv.Add(new Vector2(s / (float)segments, total > 0f ? acc[i] / total : 0f));
                }
            }
            for (int s = 0; s < segments; s++)
                for (int i = 0; i < rings - 1; i++)
                {
                    int a = s * rings + i, b = (s + 1) * rings + i;
                    t.Add(a); t.Add(a + 1); t.Add(b);
                    t.Add(b); t.Add(a + 1); t.Add(b + 1);
                }
            if (capBottom && profile[0].x > 0.0001f) Cap(v, n, uv, t, profile[0], segments, false);
            if (capTop && profile[rings - 1].x > 0.0001f) Cap(v, n, uv, t, profile[rings - 1], segments, true);
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateTangents();
            return m;
        }

        static void Cap(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector2 p, int seg, bool top)
        {
            int c = v.Count;
            Vector3 normal = top ? Vector3.up : Vector3.down;
            v.Add(new Vector3(0f, p.y, 0f)); n.Add(normal); uv.Add(new Vector2(0.5f, 0.5f));
            for (int s = 0; s <= seg; s++)
            {
                float a = s / (float)seg * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * p.x, p.y, Mathf.Sin(a) * p.x)); n.Add(normal);
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int s = 0; s < seg; s++)
            {
                if (top) { t.Add(c); t.Add(c + 2 + s); t.Add(c + 1 + s); }
                else { t.Add(c); t.Add(c + 1 + s); t.Add(c + 2 + s); }
            }
        }

        public static Mesh Torus(float radius, float tube, int seg = 24, int sides = 10)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                var c = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f);
                var dir = c.normalized;
                for (int j = 0; j <= sides; j++)
                {
                    float b = j / (float)sides * Mathf.PI * 2f;
                    var nn = dir * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                    v.Add(c + nn * tube); n.Add(nn); uv.Add(new Vector2(i / (float)seg, j / (float)sides));
                }
            }
            int row = sides + 1;
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = i * row + j, b = (i + 1) * row + j;
                    t.Add(a); t.Add(b); t.Add(a + 1);
                    t.Add(a + 1); t.Add(b); t.Add(b + 1);
                }
            var m = new Mesh(); m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateTangents();
            return m;
        }

        /// <summary>Tube along a polyline (Catmull-Rom smoothed).</summary>
        public static Mesh Tube(Vector3[] path, float radius, int sides = 10, int subdiv = 6)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i < path.Length - 1; i++)
            {
                Vector3 p0 = path[Mathf.Max(0, i - 1)], p1 = path[i], p2 = path[i + 1], p3 = path[Mathf.Min(path.Length - 1, i + 2)];
                for (int k = 0; k < subdiv; k++)
                {
                    float u = k / (float)subdiv;
                    pts.Add(0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u * u + (-p0 + 3f * p1 - 3f * p2 + p3) * u * u * u));
                }
            }
            pts.Add(path[path.Length - 1]);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 prevUp = Vector3.up;
            float len = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 fwd = (i < pts.Count - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1]).normalized;
                if (i > 0) len += Vector3.Distance(pts[i], pts[i - 1]);
                Vector3 right = Vector3.Cross(prevUp, fwd);
                if (right.sqrMagnitude < 1e-6f) right = Vector3.Cross(Vector3.forward, fwd);
                right.Normalize();
                Vector3 up = Vector3.Cross(fwd, right);
                prevUp = up;
                for (int j = 0; j <= sides; j++)
                {
                    float a = j / (float)sides * Mathf.PI * 2f;
                    var nn = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                    v.Add(pts[i] + nn * radius); n.Add(nn); uv.Add(new Vector2(j / (float)sides, len * 4f));
                }
            }
            int row = sides + 1;
            for (int i = 0; i < pts.Count - 1; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = i * row + j, b = (i + 1) * row + j;
                    t.Add(a); t.Add(a + 1); t.Add(b);
                    t.Add(a + 1); t.Add(b + 1); t.Add(b);
                }
            var m = new Mesh(); m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateTangents();
            return m;
        }

        /// <summary>Box with rounded vertical edges and bevelled top/bottom (case shells, cabinets).</summary>
        public static Mesh RoundedBox(Vector3 size, float radius, int cornerSeg = 4)
        {
            radius = Mathf.Min(radius, Mathf.Min(size.x, size.z) * 0.5f - 0.001f);
            float hx = size.x * 0.5f - radius, hz = size.z * 0.5f - radius;
            // Outline of the rounded rectangle (XZ), then a lathe-like extrusion with a small bevel.
            var outline = new List<Vector2>();
            Vector2[] centers = { new Vector2(hx, hz), new Vector2(-hx, hz), new Vector2(-hx, -hz), new Vector2(hx, -hz) };
            for (int c = 0; c < 4; c++)
                for (int k = 0; k <= cornerSeg; k++)
                {
                    float a = (c * 90f + k * 90f / cornerSeg) * Mathf.Deg2Rad;
                    outline.Add(centers[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
                }
            float bevel = Mathf.Min(radius * 0.6f, size.y * 0.15f);
            float[] heights = { 0f, bevel, size.y - bevel, size.y };
            float[] insets = { bevel, 0f, 0f, bevel };
            var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            int count = outline.Count;
            for (int h = 0; h < 4; h++)
                for (int i = 0; i < count; i++)
                {
                    Vector2 o = outline[i];
                    Vector2 dir = o.normalized;
                    Vector2 p = o - dir * insets[h];
                    v.Add(new Vector3(p.x, heights[h] - size.y * 0.5f, p.y));
                    uv.Add(new Vector2(i / (float)count, heights[h] / size.y));
                }
            for (int h = 0; h < 3; h++)
                for (int i = 0; i < count; i++)
                {
                    int a = h * count + i, b = h * count + (i + 1) % count;
                    int c = a + count, d = b + count;
                    t.Add(a); t.Add(c); t.Add(b);
                    t.Add(b); t.Add(c); t.Add(d);
                }
            // caps
            int bc = v.Count; v.Add(new Vector3(0f, -size.y * 0.5f, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            int tc = v.Count; v.Add(new Vector3(0f, size.y * 0.5f, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                t.Add(bc); t.Add(i); t.Add(j);
                t.Add(tc); t.Add(3 * count + j); t.Add(3 * count + i);
            }
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents();
            return m;
        }

        /// <summary>
        /// Copy of a mesh keeping only the triangles accepted by the filter (centroid, submesh) and only the
        /// listed submeshes. Used to cut stands / baked hoses / foreign labels off imported models.
        /// </summary>
        public static Mesh Slice(Mesh src, System.Func<Vector3, Vector3, Vector3, int, bool> keep, int[] keepSubmeshes)
        {
            var verts = src.vertices;
            var m = new Mesh { indexFormat = src.indexFormat };
            m.vertices = verts;
            m.normals = src.normals;
            m.tangents = src.tangents;
            m.uv = src.uv;
            if (src.uv2 != null && src.uv2.Length == verts.Length) m.uv2 = src.uv2;
            m.subMeshCount = keepSubmeshes.Length;
            for (int k = 0; k < keepSubmeshes.Length; k++)
            {
                int sm = keepSubmeshes[k];
                var tris = src.GetTriangles(sm);
                var kept = new List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    if (!keep(verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]], sm)) continue;
                    kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]);
                }
                m.SetTriangles(kept, k);
            }
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Curved label: a cylinder segment of the given arc (deg) and height, facing +Z.</summary>
        public static Mesh CylinderPatch(float radius, float height, float arcDeg, int seg = 16)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int s = 0; s <= seg; s++)
            {
                float u = s / (float)seg;
                float a = (90f + arcDeg * 0.5f - u * arcDeg) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                // facing +Z: rotate so the patch centre points to +Z
                dir = new Vector3(dir.x, 0f, dir.z);
                v.Add(dir * radius + Vector3.up * -height * 0.5f); n.Add(dir); uv.Add(new Vector2(1f - u, 0f));
                v.Add(dir * radius + Vector3.up * height * 0.5f); n.Add(dir); uv.Add(new Vector2(1f - u, 1f));
            }
            for (int s = 0; s < seg; s++)
            {
                int a = s * 2;
                t.Add(a); t.Add(a + 2); t.Add(a + 1);
                t.Add(a + 2); t.Add(a + 3); t.Add(a + 1);
            }
            var m = new Mesh(); m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateTangents();
            return m;
        }
    }
}
