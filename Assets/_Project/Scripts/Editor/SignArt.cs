using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Generated safety-sign artwork (ISO 7010 style pictograms): emergency exit, fire extinguisher,
    /// manual call point, fire blanket, first aid, AED, assembly point, no lift in case of fire,
    /// extinguisher class labels and gauge dials. Anti-aliased shape rasteriser, saved as PNG.
    /// Text (FR / EN / AR) is layered on top with TextMeshPro by the builders.
    /// </summary>
    public static class SignArt
    {
        public const string Dir = "Assets/_Project/Art/Generated/Signs";

        public static readonly Color SafetyGreen = new Color(0f, 0.53f, 0.32f);
        public static readonly Color FireRed = new Color(0.78f, 0.06f, 0.08f);
        public static readonly Color Blue = new Color(0f, 0.35f, 0.62f);

        sealed class Canvas
        {
            public readonly int W, H;
            public readonly Color[] Px;
            public Canvas(int w, int h, Color bg) { W = w; H = h; Px = new Color[w * h]; for (int i = 0; i < Px.Length; i++) Px[i] = bg; }

            void Blend(int x, int y, Color c, float a)
            {
                if (x < 0 || y < 0 || x >= W || y >= H || a <= 0f) return;
                int i = y * W + x;
                Px[i] = Color.Lerp(Px[i], c, Mathf.Clamp01(a) * c.a);
            }

            /// <summary>Generic SDF fill: d(px,py) in pixels, negative inside.</summary>
            public void Fill(Func<float, float, float> sdf, Color c, Rect bounds)
            {
                int x0 = Mathf.Max(0, (int)bounds.xMin - 2), x1 = Mathf.Min(W - 1, (int)bounds.xMax + 2);
                int y0 = Mathf.Max(0, (int)bounds.yMin - 2), y1 = Mathf.Min(H - 1, (int)bounds.yMax + 2);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float d = sdf(x + 0.5f, y + 0.5f);
                        if (d < 0.75f) Blend(x, y, c, 0.5f - d / 1.5f);
                    }
            }

            // Coordinates are normalised 0..1 (u right, v up) to keep pictograms resolution independent.
            Vector2 P(float u, float v) => new Vector2(u * W, v * H);
            float S(float s) => s * Mathf.Min(W, H);

            public void Circle(float u, float v, float r, Color c)
            {
                var p = P(u, v); float rr = S(r);
                Fill((x, y) => Vector2.Distance(new Vector2(x, y), p) - rr, c, new Rect(p.x - rr, p.y - rr, rr * 2f, rr * 2f));
            }

            public void Ring(float u, float v, float r, float w, Color c)
            {
                var p = P(u, v); float rr = S(r), ww = S(w) * 0.5f;
                Fill((x, y) => Mathf.Abs(Vector2.Distance(new Vector2(x, y), p) - rr) - ww, c, new Rect(p.x - rr - ww, p.y - rr - ww, (rr + ww) * 2f, (rr + ww) * 2f));
            }

            /// <summary>Thick line with round caps (limbs, arrows).</summary>
            public void Line(float u0, float v0, float u1, float v1, float w, Color c)
            {
                var a = P(u0, v0); var b = P(u1, v1); float r = S(w) * 0.5f;
                var ab = b - a; float len2 = Mathf.Max(1e-4f, ab.sqrMagnitude);
                var bounds = Rect.MinMaxRect(Mathf.Min(a.x, b.x) - r, Mathf.Min(a.y, b.y) - r, Mathf.Max(a.x, b.x) + r, Mathf.Max(a.y, b.y) + r);
                Fill((x, y) =>
                {
                    var p = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    return Vector2.Distance(p, a + ab * t) - r;
                }, c, bounds);
            }

            public void Box(float u0, float v0, float u1, float v1, Color c, float round = 0f)
            {
                var a = P(u0, v0); var b = P(u1, v1); float rr = S(round);
                var center = (a + b) * 0.5f; var half = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)) * 0.5f - new Vector2(rr, rr);
                Fill((x, y) =>
                {
                    var q = new Vector2(Mathf.Abs(x - center.x), Mathf.Abs(y - center.y)) - half;
                    return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - rr;
                }, c, Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            }

            public void Poly(Color c, params float[] uv)
            {
                int n = uv.Length / 2;
                var pts = new Vector2[n];
                float minx = float.MaxValue, miny = float.MaxValue, maxx = float.MinValue, maxy = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    pts[i] = P(uv[i * 2], uv[i * 2 + 1]);
                    minx = Mathf.Min(minx, pts[i].x); maxx = Mathf.Max(maxx, pts[i].x);
                    miny = Mathf.Min(miny, pts[i].y); maxy = Mathf.Max(maxy, pts[i].y);
                }
                Fill((x, y) =>
                {
                    var p = new Vector2(x, y);
                    float d = float.MaxValue; bool inside = false;
                    for (int i = 0, j = n - 1; i < n; j = i++)
                    {
                        var e = pts[j] - pts[i]; var w = p - pts[i];
                        var b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(1e-4f, e.sqrMagnitude));
                        d = Mathf.Min(d, b.magnitude);
                        if ((pts[i].y > y) != (pts[j].y > y) && x < (pts[j].x - pts[i].x) * (y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x) inside = !inside;
                    }
                    return inside ? -d : d;
                }, c, Rect.MinMaxRect(minx, miny, maxx, maxy));
            }
        }

        static Texture2D Save(Canvas c, string name, bool mip = true)
        {
            EditorKit.EnsureFolder(Dir);
            string path = Dir + "/" + name + ".png";
            var tex = new Texture2D(c.W, c.H, TextureFormat.RGBA32, false);
            tex.SetPixels(c.Px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = mip;
            imp.anisoLevel = 4;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static readonly Color W = Color.white;

        static void RunningMan(Canvas c, float ox, float oy, float s, Color col)
        {
            // ISO 7010 E001 inspired: head, leaning torso, bent arms, striding legs.
            c.Circle(ox + 0.08f * s, oy + 0.78f * s, 0.075f * s, col);
            c.Line(ox + 0.03f * s, oy + 0.62f * s, ox - 0.06f * s, oy + 0.3f * s, 0.11f * s, col);
            c.Line(ox + 0.02f * s, oy + 0.6f * s, ox + 0.17f * s, oy + 0.5f * s, 0.06f * s, col);
            c.Line(ox + 0.17f * s, oy + 0.5f * s, ox + 0.27f * s, oy + 0.62f * s, 0.06f * s, col);
            c.Line(ox + 0.0f * s, oy + 0.58f * s, ox - 0.15f * s, oy + 0.5f * s, 0.06f * s, col);
            c.Line(ox - 0.15f * s, oy + 0.5f * s, ox - 0.2f * s, oy + 0.36f * s, 0.06f * s, col);
            c.Line(ox - 0.06f * s, oy + 0.3f * s, ox + 0.12f * s, oy + 0.18f * s, 0.075f * s, col);
            c.Line(ox + 0.12f * s, oy + 0.18f * s, ox + 0.14f * s, oy - 0.02f * s, 0.075f * s, col);
            c.Line(ox - 0.06f * s, oy + 0.3f * s, ox - 0.16f * s, oy + 0.12f * s, 0.075f * s, col);
            c.Line(ox - 0.16f * s, oy + 0.12f * s, ox - 0.33f * s, oy + 0.08f * s, 0.075f * s, col);
        }

        static void Arrow(Canvas c, float u0, float v, float u1, float w, Color col)
        {
            float dir = Mathf.Sign(u1 - u0);
            c.Line(u0, v, u1 - dir * w * 0.8f, v, w, col);
            c.Poly(col, u1, v, u1 - dir * w * 2.2f, v + w * 1.6f, u1 - dir * w * 2.2f, v - w * 1.6f);
        }

        /// <summary>Green exit sign: running man + door + arrow (arrowLeft mirrors).</summary>
        public static Texture2D Exit(bool arrowLeft)
        {
            var c = new Canvas(1024, 512, SafetyGreen);
            c.Box(0.02f, 0.04f, 0.98f, 0.96f, new Color(1f, 1f, 1f, 0.12f), 0.01f);
            c.Box(0.035f, 0.07f, 0.965f, 0.93f, SafetyGreen, 0.01f);
            float manX = arrowLeft ? 0.62f : 0.3f;
            // door
            float dx = arrowLeft ? 0.76f : 0.08f;
            c.Box(dx, 0.14f, dx + 0.16f, 0.86f, W);
            c.Box(dx + 0.025f, 0.2f, dx + 0.135f, 0.82f, SafetyGreen);
            RunningMan(c, manX - (arrowLeft ? 0f : 0f), 0.08f, 0.9f, W);
            if (arrowLeft) Arrow(c, 0.48f, 0.5f, 0.06f, 0.07f, W);
            else Arrow(c, 0.52f, 0.5f, 0.94f, 0.07f, W);
            return Save(c, arrowLeft ? "Sign_Exit_Left" : "Sign_Exit_Right");
        }

        public static Texture2D ExitDown()
        {
            var c = new Canvas(1024, 512, SafetyGreen);
            c.Box(0.08f, 0.14f, 0.24f, 0.86f, W);
            c.Box(0.105f, 0.2f, 0.215f, 0.82f, SafetyGreen);
            RunningMan(c, 0.42f, 0.08f, 0.9f, W);
            c.Line(0.78f, 0.82f, 0.78f, 0.32f, 0.07f, W);
            c.Poly(W, 0.78f, 0.12f, 0.68f, 0.36f, 0.88f, 0.36f);
            return Save(c, "Sign_Exit_Down");
        }

        static Canvas RedSquare(out Canvas c)
        {
            c = new Canvas(512, 512, FireRed);
            c.Box(0.03f, 0.03f, 0.97f, 0.97f, new Color(1f, 1f, 1f, 0.15f), 0.02f);
            c.Box(0.05f, 0.05f, 0.95f, 0.95f, FireRed, 0.02f);
            return c;
        }

        static void Flame(Canvas c, float u, float v, float s, Color col)
        {
            c.Poly(col, u, v + 0.42f * s, u - 0.16f * s, v + 0.12f * s, u - 0.12f * s, v - 0.05f * s, u, v - 0.12f * s,
                u + 0.12f * s, v - 0.05f * s, u + 0.17f * s, v + 0.15f * s, u + 0.06f * s, v + 0.08f * s);
        }

        public static Texture2D ExtinguisherSign()
        {
            RedSquare(out var c);
            c.Box(0.22f, 0.12f, 0.42f, 0.66f, W, 0.07f);
            c.Box(0.27f, 0.66f, 0.37f, 0.76f, W);
            c.Line(0.32f, 0.78f, 0.52f, 0.82f, 0.05f, W);
            c.Line(0.37f, 0.72f, 0.58f, 0.62f, 0.035f, W);
            c.Line(0.58f, 0.62f, 0.66f, 0.42f, 0.035f, W);
            Flame(c, 0.75f, 0.28f, 0.75f, W);
            return Save(c, "Sign_Extinguisher");
        }

        public static Texture2D CallPointSign()
        {
            RedSquare(out var c);
            c.Box(0.18f, 0.2f, 0.62f, 0.8f, W, 0.03f);
            c.Box(0.25f, 0.28f, 0.55f, 0.72f, FireRed, 0.01f);
            c.Circle(0.4f, 0.5f, 0.08f, W);
            Flame(c, 0.78f, 0.36f, 0.6f, W);
            c.Line(0.66f, 0.72f, 0.76f, 0.8f, 0.03f, W);
            c.Line(0.68f, 0.64f, 0.82f, 0.66f, 0.03f, W);
            return Save(c, "Sign_CallPoint");
        }

        public static Texture2D BlanketSign()
        {
            RedSquare(out var c);
            c.Box(0.2f, 0.22f, 0.6f, 0.82f, W, 0.02f);
            c.Box(0.24f, 0.26f, 0.56f, 0.7f, FireRed);
            c.Line(0.3f, 0.82f, 0.3f, 0.95f, 0.04f, W);
            c.Line(0.5f, 0.82f, 0.5f, 0.95f, 0.04f, W);
            Flame(c, 0.78f, 0.25f, 0.55f, W);
            return Save(c, "Sign_FireBlanket");
        }

        public static Texture2D FirstAidSign()
        {
            var c = new Canvas(512, 512, SafetyGreen);
            c.Box(0.38f, 0.14f, 0.62f, 0.86f, W);
            c.Box(0.14f, 0.38f, 0.86f, 0.62f, W);
            return Save(c, "Sign_FirstAid");
        }

        public static Texture2D AedSign()
        {
            var c = new Canvas(512, 512, SafetyGreen);
            c.Circle(0.37f, 0.6f, 0.17f, W);
            c.Circle(0.63f, 0.6f, 0.17f, W);
            c.Poly(W, 0.21f, 0.55f, 0.79f, 0.55f, 0.5f, 0.16f);
            c.Poly(SafetyGreen, 0.53f, 0.76f, 0.42f, 0.5f, 0.5f, 0.5f, 0.45f, 0.26f, 0.6f, 0.56f, 0.52f, 0.56f, 0.58f, 0.76f);
            c.Box(0.78f, 0.72f, 0.92f, 0.76f, W);
            c.Box(0.83f, 0.67f, 0.87f, 0.81f, W);
            return Save(c, "Sign_AED");
        }

        public static Texture2D AssemblyPointSign()
        {
            var c = new Canvas(512, 512, SafetyGreen);
            c.Box(0.06f, 0.06f, 0.94f, 0.94f, W, 0.02f);
            c.Box(0.09f, 0.09f, 0.91f, 0.91f, SafetyGreen, 0.02f);
            // four people in the centre
            for (int i = 0; i < 4; i++)
            {
                float u = 0.36f + (i % 2) * 0.14f, v = 0.4f + (i / 2) * 0.16f;
                c.Circle(u, v + 0.07f, 0.03f, W);
                c.Box(u - 0.035f, v - 0.06f, u + 0.035f, v + 0.03f, W, 0.015f);
            }
            // arrows pointing inward from the corners
            c.Line(0.15f, 0.15f, 0.26f, 0.26f, 0.04f, W); c.Poly(W, 0.3f, 0.3f, 0.21f, 0.29f, 0.29f, 0.21f);
            c.Line(0.85f, 0.15f, 0.74f, 0.26f, 0.04f, W); c.Poly(W, 0.7f, 0.3f, 0.71f, 0.21f, 0.79f, 0.29f);
            c.Line(0.15f, 0.85f, 0.26f, 0.74f, 0.04f, W); c.Poly(W, 0.3f, 0.7f, 0.29f, 0.79f, 0.21f, 0.71f);
            c.Line(0.85f, 0.85f, 0.74f, 0.74f, 0.04f, W); c.Poly(W, 0.7f, 0.7f, 0.79f, 0.71f, 0.71f, 0.79f);
            return Save(c, "Sign_AssemblyPoint");
        }

        public static Texture2D NoLiftSign()
        {
            var c = new Canvas(512, 512, W);
            c.Box(0.3f, 0.2f, 0.7f, 0.8f, new Color(0.1f, 0.1f, 0.1f), 0.02f);
            c.Box(0.34f, 0.24f, 0.66f, 0.76f, W);
            c.Poly(new Color(0.1f, 0.1f, 0.1f), 0.5f, 0.68f, 0.42f, 0.56f, 0.58f, 0.56f);
            c.Poly(new Color(0.1f, 0.1f, 0.1f), 0.5f, 0.32f, 0.42f, 0.44f, 0.58f, 0.44f);
            Flame(c, 0.24f, 0.18f, 0.35f, FireRed);
            c.Ring(0.5f, 0.5f, 0.4f, 0.08f, FireRed);
            c.Line(0.22f, 0.78f, 0.78f, 0.22f, 0.08f, FireRed);
            return Save(c, "Sign_NoLift");
        }

        /// <summary>Extinguisher body label: colour band, agent, class pictogram squares (A/B/C/F), usage strip.</summary>
        public static Texture2D ExtinguisherLabel(string id, Color band, string classes)
        {
            var c = new Canvas(512, 768, new Color(0.96f, 0.95f, 0.92f));
            c.Box(0f, 0.86f, 1f, 1f, band);
            c.Box(0f, 0.84f, 1f, 0.86f, new Color(0.2f, 0.2f, 0.2f));
            // class pictogram squares at the bottom
            string[] all = { "A", "B", "C", "F" };
            for (int i = 0; i < 4; i++)
            {
                bool on = classes.Contains(all[i]);
                float u0 = 0.06f + i * 0.23f;
                var bg = on ? new Color(0.12f, 0.12f, 0.12f) : new Color(0.75f, 0.75f, 0.75f);
                c.Box(u0, 0.06f, u0 + 0.2f, 0.2f, bg, 0.01f);
                if (!on) c.Line(u0 + 0.02f, 0.08f, u0 + 0.18f, 0.18f, 0.012f, FireRed);
            }
            // operating instructions strip (pictogram hints: pin / aim / squeeze / sweep)
            for (int i = 0; i < 4; i++)
            {
                float u = 0.15f + i * 0.235f;
                c.Ring(u, 0.32f, 0.07f, 0.012f, new Color(0.15f, 0.15f, 0.15f));
            }
            c.Line(0.1f, 0.32f, 0.2f, 0.32f, 0.015f, new Color(0.15f, 0.15f, 0.15f));
            c.Poly(new Color(0.15f, 0.15f, 0.15f), 0.36f, 0.36f, 0.42f, 0.28f, 0.36f, 0.28f);
            c.Box(0.6f, 0.29f, 0.66f, 0.35f, new Color(0.15f, 0.15f, 0.15f));
            c.Line(0.8f, 0.3f, 0.9f, 0.34f, 0.012f, new Color(0.15f, 0.15f, 0.15f));
            return Save(c, "Label_Ext_" + id);
        }

        /// <summary>Pressure gauge dial: red / green / red arcs.</summary>
        public static Texture2D GaugeDial()
        {
            var c = new Canvas(256, 256, new Color(0.95f, 0.95f, 0.93f));
            for (int i = 0; i <= 40; i++)
            {
                float a = Mathf.Lerp(200f, -20f, i / 40f) * Mathf.Deg2Rad;
                Color col = i < 10 ? FireRed : i < 30 ? new Color(0.1f, 0.65f, 0.25f) : FireRed;
                c.Circle(0.5f + Mathf.Cos(a) * 0.36f, 0.5f + Mathf.Sin(a) * 0.36f, 0.045f, col);
            }
            c.Ring(0.5f, 0.5f, 0.47f, 0.03f, new Color(0.2f, 0.2f, 0.2f));
            c.Circle(0.5f, 0.5f, 0.05f, new Color(0.15f, 0.15f, 0.15f));
            return Save(c, "T_GaugeDial");
        }

        /// <summary>Evacuation plan base (floor plan drawn by the building builder on top via TMP and quads).</summary>
        public static Texture2D PlanPaper()
        {
            var c = new Canvas(512, 384, new Color(0.97f, 0.97f, 0.95f));
            c.Box(0f, 0.9f, 1f, 1f, SafetyGreen);
            c.Box(0.02f, 0.03f, 0.98f, 0.88f, new Color(0.2f, 0.2f, 0.2f, 0.9f), 0.005f);
            c.Box(0.025f, 0.035f, 0.975f, 0.875f, new Color(0.97f, 0.97f, 0.95f), 0.005f);
            return Save(c, "T_PlanPaper");
        }
    }
}
