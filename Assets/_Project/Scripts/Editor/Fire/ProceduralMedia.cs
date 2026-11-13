using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Generates license-free media for the fire system: flame flipbook, smoke puff and ember textures
    /// and synthesized audio (fire crackle loop, flare-up whoosh, extinguisher hiss, fire alarm bell,
    /// glass break, water sizzle). Written as PNG / WAV assets so they can be swapped for recorded or
    /// CC0 media later (Docs/Credits.md).
    /// </summary>
    public static class ProceduralMedia
    {
        public const string TextureDir = "Assets/_Project/Art/Generated/Textures";
        public const string AudioDir = "Assets/_Project/Audio/Generated";
        const int SampleRate = 44100;

        // =================================================================== textures

        public static Texture2D FlameFlipbook()
        {
            const int tiles = 4, cell = 128, size = tiles * cell;
            var px = new Color[size * size];
            for (int f = 0; f < tiles * tiles; f++)
            {
                int tx = f % tiles, ty = tiles - 1 - f / tiles; // frame 0 top-left (Unity sheet order)
                float t = f / (float)(tiles * tiles);
                float seed = 13.7f;
                for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    float u = (x + 0.5f) / cell, v = (y + 0.5f) / cell;
                    float cx = (u - 0.5f) * 2f;
                    float sway = (Fbm(v * 2.2f - t * 3.1f, seed + t * 2f, 3) - 0.5f) * 0.55f * v;
                    float xd = cx + sway;
                    float width = Mathf.Pow(Mathf.Max(0f, 1f - v), 0.75f) * 0.62f + 0.04f;
                    float body = Mathf.Clamp01(1f - Mathf.Abs(xd) / width);
                    body = Mathf.Pow(body, 1.35f);
                    float tongues = Fbm(u * 3.5f + seed, v * 4.5f - t * 6f, 4);
                    float m = body * Mathf.Clamp01(tongues * 1.6f - v * 0.95f + 0.25f);
                    m *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v / 0.08f));
                    m = Mathf.Clamp01(m * 1.6f);
                    float heat = m * (1f - v * 0.55f);
                    Color c = HeatColor(heat);
                    float a = Mathf.Clamp01(m * 1.25f);
                    px[(ty * cell + y) * size + tx * cell + x] = new Color(c.r, c.g, c.b, a);
                }
            }
            return Save("T_FlameFlipbook", size, size, px, true);
        }

        static Color HeatColor(float h)
        {
            if (h > 0.78f) return Color.Lerp(new Color(1f, 0.78f, 0.35f), new Color(1f, 0.97f, 0.85f), (h - 0.78f) / 0.22f);
            if (h > 0.45f) return Color.Lerp(new Color(1f, 0.42f, 0.07f), new Color(1f, 0.78f, 0.35f), (h - 0.45f) / 0.33f);
            if (h > 0.18f) return Color.Lerp(new Color(0.75f, 0.12f, 0.02f), new Color(1f, 0.42f, 0.07f), (h - 0.18f) / 0.27f);
            return Color.Lerp(new Color(0.25f, 0.03f, 0.01f), new Color(0.75f, 0.12f, 0.02f), h / 0.18f);
        }

        public static Texture2D SmokePuff()
        {
            const int size = 256;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float n = Fbm(x / 48f + 3.1f, y / 48f + 7.7f, 5);
                float edge = Mathf.Clamp01(1f - r * (0.85f + 0.5f * (n - 0.5f)));
                float a = Mathf.Pow(edge, 1.6f) * Mathf.Lerp(0.55f, 1f, n);
                float shade = Mathf.Lerp(0.72f, 1f, n);
                px[y * size + x] = new Color(shade, shade, shade, Mathf.Clamp01(a));
            }
            return Save("T_SmokePuff", size, size, px, true);
        }

        /// <summary>Tileable patchy smoke noise (alpha) for the ceiling smoke-layer planes.</summary>
        public static Texture2D SmokeNoiseTileable()
        {
            const int size = 256;
            const float period = 4f; // noise cells across the tile
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                // Seamless: bilinear blend of 4 offset samples (standard tiling trick).
                float n00 = Fbm(u * period, v * period, 4);
                float n10 = Fbm((u - 1f) * period, v * period, 4);
                float n01 = Fbm(u * period, (v - 1f) * period, 4);
                float n11 = Fbm((u - 1f) * period, (v - 1f) * period, 4);
                float n = Mathf.Lerp(Mathf.Lerp(n00, n10, u), Mathf.Lerp(n01, n11, u), v);
                n = Mathf.Clamp01((n - 0.3f) / 0.45f);
                float a = Mathf.Lerp(0.35f, 1f, n * n * (3f - 2f * n));
                float shade = Mathf.Lerp(0.8f, 1f, n);
                px[y * size + x] = new Color(shade, shade, shade, a);
            }
            var tex = Save("T_SmokeNoise_Tile", size, size, px, true);
            var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GetAssetPath(tex));
        }

        public static Texture2D Ember()
        {
            const int size = 64;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float r2 = u * u + v * v;
                float a = Mathf.Exp(-r2 * 9f);
                float core = Mathf.Exp(-r2 * 40f);
                px[y * size + x] = new Color(1f, Mathf.Lerp(0.55f, 1f, core), Mathf.Lerp(0.15f, 0.8f, core), a);
            }
            return Save("T_Ember", size, size, px, true);
        }

        static Texture2D Save(string name, int w, int h, Color[] px, bool alpha)
        {
            EditorKit.EnsureFolder(TextureDir);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.SetPixels(px);
            tex.Apply();
            string path = TextureDir + "/" + name + ".png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = alpha;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Fbm(float x, float y, int octaves)
        {
            float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Mathf.PerlinNoise(x * freq + i * 17.3f, y * freq + i * 9.1f) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.03f;
            }
            return sum / norm;
        }

        // =================================================================== audio

        public static AudioClip CrackleLoop()
        {
            var rnd = new System.Random(7);
            float seconds = 6f;
            var s = new float[(int)(SampleRate * seconds)];
            float lp = 0f, brown = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                brown = Mathf.Clamp(brown + ((float)rnd.NextDouble() * 2f - 1f) * 0.02f, -1f, 1f);
                lp += (brown - lp) * 0.05f;
                float t = i / (float)SampleRate;
                s[i] = lp * (0.55f + 0.25f * Mathf.Sin(t * 1.3f) + 0.2f * Mathf.Sin(t * 3.7f + 1f));
            }
            // pops: Poisson ~22/s, short decaying noise bursts, some bright, some dull
            int pops = (int)(seconds * 22f);
            for (int p = 0; p < pops; p++)
            {
                int start = rnd.Next(s.Length);
                float amp = 0.15f + (float)rnd.NextDouble() * 0.8f;
                float decay = 0.0015f + (float)rnd.NextDouble() * 0.008f;
                bool bright = rnd.NextDouble() < 0.6;
                int len = (int)(decay * 6f * SampleRate);
                float prev = 0f;
                for (int k = 0; k < len; k++)
                {
                    int idx = (start + k) % s.Length;
                    float n = (float)rnd.NextDouble() * 2f - 1f;
                    float v = bright ? n - prev : n;
                    prev = n;
                    s[idx] += v * amp * Mathf.Exp(-(k / (float)SampleRate) / decay);
                }
            }
            return WriteWav("SFX_FireCrackle_Loop", Normalize(s, 0.8f));
        }

        public static AudioClip Whoosh()
        {
            var rnd = new System.Random(11);
            int n = (int)(SampleRate * 1.6f);
            var s = new float[n];
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float env = Mathf.Clamp01(t / 0.12f) * Mathf.Pow(1f - t, 1.6f);
                float cutoff = Mathf.Lerp(0.02f, 0.25f, Mathf.Sin(Mathf.Clamp01(t * 1.4f) * Mathf.PI));
                float noise = (float)rnd.NextDouble() * 2f - 1f;
                lp += (noise - lp) * cutoff;
                lp2 += (lp - lp2) * 0.01f;
                s[i] = (lp * 0.8f + lp2 * 4f) * env;
            }
            return WriteWav("SFX_FlareUp_Whoosh", Normalize(s, 0.9f));
        }

        public static AudioClip HissLoop()
        {
            var rnd = new System.Random(3);
            var s = new float[SampleRate * 3];
            float prev = 0f, lp = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float noise = (float)rnd.NextDouble() * 2f - 1f;
                float hp = noise - prev;
                prev = noise;
                lp += (hp - lp) * 0.6f;
                float t = i / (float)SampleRate;
                s[i] = lp * (0.85f + 0.15f * Mathf.Sin(t * 2f * Mathf.PI * 7f));
            }
            return WriteWav("SFX_Extinguisher_Hiss_Loop", Normalize(Crossfade(s, SampleRate / 4), 0.7f));
        }

        public static AudioClip SizzleLoop()
        {
            var rnd = new System.Random(5);
            var s = new float[SampleRate * 2];
            float prev = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float noise = (float)rnd.NextDouble() * 2f - 1f;
                float hp = noise - prev;
                prev = noise;
                float gate = rnd.NextDouble() < 0.02 ? 1f : 0.35f;
                s[i] = hp * gate;
            }
            return WriteWav("SFX_Water_Sizzle_Loop", Normalize(Crossfade(s, SampleRate / 5), 0.5f));
        }

        public static AudioClip AlarmBellLoop()
        {
            // Electric fire bell: striker ~17 Hz hitting a gong (inharmonic partials), computed circularly.
            int n = SampleRate * 2;
            var s = new float[n];
            float strikeHz = 17f;
            int strikes = Mathf.RoundToInt(2f * strikeHz);
            float[] partials = { 1180f, 2860f, 4410f, 6100f };
            float[] amps = { 1f, 0.55f, 0.35f, 0.18f };
            float[] decays = { 0.35f, 0.18f, 0.1f, 0.06f };
            for (int k = 0; k < strikes; k++)
            {
                int start = (int)(k * (n / (float)strikes));
                float vel = 0.85f + 0.15f * Mathf.Sin(k * 1.7f);
                int len = (int)(0.9f * SampleRate);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)SampleRate;
                    float v = 0f;
                    for (int p = 0; p < partials.Length; p++)
                        v += amps[p] * Mathf.Exp(-t / decays[p]) * Mathf.Sin(2f * Mathf.PI * partials[p] * t);
                    s[(start + i) % n] += v * vel;
                }
            }
            return WriteWav("SFX_FireAlarmBell_Loop", Normalize(s, 0.75f));
        }

        public static AudioClip GlassBreak()
        {
            var rnd = new System.Random(21);
            int n = (int)(SampleRate * 1.3f);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                s[i] = ((float)rnd.NextDouble() * 2f - 1f) * Mathf.Exp(-t / 0.05f) * 0.9f;
            }
            for (int p = 0; p < 70; p++)
            {
                float f = 2500f + (float)rnd.NextDouble() * 7000f;
                float decay = 0.03f + (float)rnd.NextDouble() * 0.25f;
                int start = (int)(Mathf.Pow((float)rnd.NextDouble(), 2f) * 0.6f * SampleRate);
                float amp = 0.1f + (float)rnd.NextDouble() * 0.3f;
                for (int i = start; i < n; i++)
                {
                    float t = (i - start) / (float)SampleRate;
                    if (t > decay * 6f) break;
                    s[i] += amp * Mathf.Exp(-t / decay) * Mathf.Sin(2f * Mathf.PI * f * t);
                }
            }
            return WriteWav("SFX_GlassBreak", Normalize(s, 0.9f));
        }

        /// <summary>Two-tone ambulance siren (450 / 600 Hz alternating, French "pin-pon"), 2 s loop.</summary>
        public static AudioClip SirenLoop()
        {
            int n = SampleRate * 2;
            var s = new float[n];
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float f = t < 1f ? 435f : 580f;
                ph += 2 * Math.PI * f / SampleRate;
                float v = (float)(Math.Sin(ph) * 0.6 + Math.Sin(ph * 2) * 0.25 + Math.Sin(ph * 3) * 0.1);
                float edge = Mathf.Min(1f, Mathf.Min(Mathf.Abs(t - 1f), Mathf.Min(t, 2f - t)) * 40f);
                s[i] = v * edge;
            }
            return WriteWav("SFX_Siren_Loop", Normalize(s, 0.8f));
        }

        static float[] Crossfade(float[] s, int fade)
        {
            // Blend the tail into the head so the loop point is seamless.
            int n = s.Length - fade;
            var o = new float[n];
            Array.Copy(s, o, n);
            for (int i = 0; i < fade; i++)
            {
                float a = i / (float)fade;
                o[i] = s[i] * a + s[n + i] * (1f - a);
            }
            return o;
        }

        static float[] Normalize(float[] s, float peak)
        {
            float max = 1e-6f;
            for (int i = 0; i < s.Length; i++) max = Mathf.Max(max, Mathf.Abs(s[i]));
            float k = peak / max;
            for (int i = 0; i < s.Length; i++) s[i] *= k;
            return s;
        }

        static AudioClip WriteWav(string name, float[] samples)
        {
            EditorKit.EnsureFolder(AudioDir);
            string path = AudioDir + "/" + name + ".wav";
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int bytes = samples.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + bytes);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(SampleRate);
                w.Write(SampleRate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(bytes);
                for (int i = 0; i < samples.Length; i++)
                    w.Write((short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32767f), -32768, 32767));
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
    }
}
