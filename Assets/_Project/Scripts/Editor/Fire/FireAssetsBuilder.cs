using Project.Fire;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools > Fire > Build Fire Assets: textures, URP particle materials, synthesized audio, the eight
    /// FuelType assets and the pooled FireVisual prefab (flames, core, embers, sparks, smoke, light, audio).
    /// </summary>
    public static class FireAssetsBuilder
    {
        public const string FuelDir = "Assets/_Project/Data/Fire/Fuels";
        public const string PrefabDir = "Assets/_Project/Prefabs/Fire";
        public const string VisualPrefabPath = PrefabDir + "/FireVisual.prefab";
        public const string MatDir = "Assets/_Project/Art/Generated/Materials/FX";

        public struct Media
        {
            public Texture2D Flame, Smoke, Ember;
            public Material FlameMat, CoreMat, EmberMat, SparkMat, SmokeHigh, SmokeLow, SmokeLayer, SteamMat, PowderMat;
            public AudioClip Crackle, Whoosh, Hiss, Sizzle, Bell, Glass;
        }

        [MenuItem("Tools/Fire/Build Fire Assets", priority = 30)]
        public static void BuildAll()
        {
            var m = BuildMedia();
            BuildFuelTypes();
            BuildFireVisual(m);
            AssetDatabase.SaveAssets();
            Debug.Log("[FireAssetsBuilder] Fire textures, materials, audio, fuel types and FireVisual prefab built.");
        }

        public static Media BuildMedia()
        {
            var m = new Media
            {
                Flame = ProceduralMedia.FlameFlipbook(),
                Smoke = ProceduralMedia.SmokePuff(),
                Ember = ProceduralMedia.Ember(),
                Crackle = ProceduralMedia.CrackleLoop(),
                Whoosh = ProceduralMedia.Whoosh(),
                Hiss = ProceduralMedia.HissLoop(),
                Sizzle = ProceduralMedia.SizzleLoop(),
                Bell = ProceduralMedia.AlarmBellLoop(),
                Glass = ProceduralMedia.GlassBreak()
            };
            m.FlameMat = ParticleMat("FX_Flame_Add", m.Flame, true, false, new Color(1f, 0.92f, 0.85f, 1f), flipbookBlend: true);
            m.CoreMat = ParticleMat("FX_FlameCore_Add", m.Ember, true, false, new Color(1f, 0.85f, 0.55f, 1f));
            m.EmberMat = ParticleMat("FX_Ember_Add", m.Ember, true, false, Color.white);
            m.SparkMat = ParticleMat("FX_Spark_Add", m.Ember, true, false, new Color(1f, 0.8f, 0.45f, 1f));
            m.SmokeHigh = ParticleMat("FX_Smoke_Soft", m.Smoke, false, true, Color.white);
            m.SmokeLow = ParticleMat("FX_Smoke_Quest", m.Smoke, false, false, Color.white);
            m.SteamMat = ParticleMat("FX_Steam", m.Smoke, false, true, new Color(0.92f, 0.94f, 0.96f, 0.6f));
            m.PowderMat = ParticleMat("FX_Powder", m.Smoke, false, true, new Color(0.98f, 0.97f, 0.9f, 0.9f));
            m.SmokeLayer = SmokeLayerMat(ProceduralMedia.SmokeNoiseTileable());
            return m;
        }

        public static Material ParticleMat(string name, Texture2D tex, bool additive, bool soft, Color color, bool flipbookBlend = false)
        {
            EditorKit.EnsureFolder(MatDir);
            string path = MatDir + "/" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader != null) mat.shader = shader;
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f); // 0 alpha, 2 additive
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_SoftParticlesEnabled", soft ? 1f : 0f);
            mat.SetFloat("_SoftParticlesNearFadeDistance", 0f);
            mat.SetFloat("_SoftParticlesFarFadeDistance", soft ? 0.8f : 1f);
            mat.SetFloat("_CameraFadingEnabled", 1f);
            mat.SetFloat("_CameraNearFadeDistance", 0.15f);
            mat.SetFloat("_CameraFarFadeDistance", 0.6f);
            mat.SetFloat("_FlipbookBlending", flipbookBlend ? 1f : 0f);
            BaseShaderGUI.SetupMaterialBlendMode(mat);
            UnityEditor.Rendering.Universal.ShaderGUI.ParticleGUI.SetMaterialKeywords(mat);
            mat.renderQueue = (int)RenderQueue.Transparent + (additive ? 10 : 0);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material SmokeLayerMat(Texture2D noise)
        {
            string path = MatDir + "/FX_SmokeLayer.mat";
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = "FX_SmokeLayer" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", noise);
            mat.SetColor("_BaseColor", new Color(0.1f, 0.095f, 0.09f, 0.5f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_ZWrite", 0f);
            BaseShaderGUI.SetupMaterialBlendMode(mat);
            BaseShaderGUI.SetMaterialKeywords(mat);
            mat.renderQueue = (int)RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =================================================================== fuel types

        public static FuelType Fuel(string id) => AssetDatabase.LoadAssetAtPath<FuelType>(FuelDir + "/Fuel_" + id + ".asset");

        public static void BuildFuelTypes()
        {
            EditorKit.EnsureFolder(FuelDir);
            var grey = new Color(0.33f, 0.32f, 0.3f);
            var dark = new Color(0.12f, 0.11f, 0.1f);
            var black = new Color(0.06f, 0.055f, 0.05f);
            MakeFuel("Paper", "Paper / cardboard", "Papier / carton", "ورق / كرتون",
                P(FireClass.A, 230f, 0.25f, 0.03f, 0.7f, 0.4f, 0.25f, 1.2f, true), grey, 0.8f, 0.22f);
            MakeFuel("Wood", "Wood / furniture", "Bois / mobilier", "خشب / أثاث",
                P(FireClass.A, 300f, 0.08f, 0.015f, 1.0f, 0.5f, 0.35f, 1.6f, false), grey, 1.1f, 0.35f);
            MakeFuel("Upholstery", "Upholstery / foam", "Tissu / mousse", "قماش / إسفنج",
                P(FireClass.A, 250f, 0.15f, 0.02f, 1.4f, 0.8f, 0.8f, 1.8f, false), black, 1.4f, 0.45f);
            MakeFuel("Clothing", "Clothing", "Vêtements", "ملابس",
                P(FireClass.A, 240f, 0.25f, 0.02f, 0.8f, 0.4f, 0.3f, 1.0f, true), dark, 0.7f, 0.2f);
            MakeFuel("CookingOil", "Cooking oil", "Huile de cuisson", "زيت الطهي",
                P(FireClass.F_Kitchen, 330f, 0.2f, 0.005f, 1.2f, 0.5f, 0.6f, 1.2f, true), dark, 0.9f, 0.18f);
            MakeFuel("Electrical", "Electrical equipment", "Équipement électrique", "معدات كهربائية",
                P(FireClass.C_Electrical, 300f, 0.1f, 0.01f, 0.8f, 0.6f, 0.8f, 1.2f, false), black, 0.8f, 0.25f);
            MakeFuel("Solvent", "Flammable liquid", "Liquide inflammable", "سائل قابل للاشتعال",
                P(FireClass.B, 120f, 0.4f, 0.05f, 1.6f, 0.7f, 0.9f, 2.0f, false), black, 1.6f, 0.5f);
            var gas = MakeFuel("Gas", "Gas (butane / natural gas)", "Gaz (butane / naturel)", "غاز",
                P(FireClass.Gas, 450f, 0.5f, 0.01f, 1.0f, 0.1f, 0.05f, 1.5f, false), new Color(0.5f, 0.5f, 0.5f), 0.6f, 0.12f);
            gas.flameTint = new Color(0.6f, 0.75f, 1f);
            EditorUtility.SetDirty(gas);
            BuildDebrisFuel();
        }

        /// <summary>
        /// Fallen debris: small flames that die down in about half a minute, never spread, hardly smoke, and do not
        /// burn the hands that carry the piece away (it has to be moved by hand).
        /// </summary>
        public static FuelType BuildDebrisFuel()
        {
            EditorKit.EnsureFolder(FuelDir);
            var f = MakeFuel("Debris", "Burning debris", "Débris enflammés", "حطام مشتعل",
                P(FireClass.A, 400f, 0f, 0.05f, 0.02f, 0.02f, 0.02f, 0.05f, true), new Color(0.33f, 0.32f, 0.3f), 0.5f, 0.12f);
            f.heatToPeople = 0f;
            f.lightScale = 0.35f; // several of them side by side
            EditorUtility.SetDirty(f);
            return f;
        }

        static FuelParams P(FireClass c, float ign, float growth, float burn, float heat, float smoke, float soot, float radius, bool smother) =>
            new FuelParams
            {
                fireClass = c, ignitionTemp = ign, growthRate = growth, burnRate = burn, heatOutput = heat,
                smokeYield = smoke, sootYield = soot, spreadRadius = radius, smotherable = smother
            };

        static FuelType MakeFuel(string id, string en, string fr, string ar, FuelParams p, Color smoke, float flameH, float flameR)
        {
            string path = FuelDir + "/Fuel_" + id + ".asset";
            var f = AssetDatabase.LoadAssetAtPath<FuelType>(path);
            if (f == null)
            {
                f = ScriptableObject.CreateInstance<FuelType>();
                AssetDatabase.CreateAsset(f, path);
            }
            f.displayName = en;
            f.displayNameFR = fr;
            f.displayNameAR = ar;
            f.parameters = p;
            f.smokeColor = smoke;
            f.flameHeight = flameH;
            f.flameRadius = flameR;
            EditorUtility.SetDirty(f);
            return f;
        }

        // =================================================================== fire visual prefab

        public static FireVisual BuildFireVisual(Media m)
        {
            EditorKit.EnsureFolder(PrefabDir);
            var root = new GameObject("FireVisual");
            var vis = root.AddComponent<FireVisual>();

            var flames = MakePS("Flames", root.transform, m.FlameMat);
            {
                var main = flames.main;
                main.duration = 1f; main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
                main.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.9f), new Color(1f, 0.8f, 0.6f));
                main.gravityModifier = -0.15f;
                main.maxParticles = 160;
                var em = flames.emission; em.rateOverTime = 38f;
                var sh = flames.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 6f; sh.radius = 0.3f; sh.rotation = new Vector3(-90f, 0f, 0f);
                var col = flames.colorOverLifetime; col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(Grad(new Color(1f, 1f, 1f), new Color(1f, 0.85f, 0.7f),
                    0f, 0.9f, 0.6f, 0f));
                var size = flames.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0.25f)));
                var noise = flames.noise; noise.enabled = true; noise.strength = 0.35f; noise.frequency = 1.4f; noise.scrollSpeed = 1.2f; noise.quality = ParticleSystemNoiseQuality.Medium;
                var ts = flames.textureSheetAnimation; ts.enabled = true; ts.numTilesX = 4; ts.numTilesY = 4;
                ts.animation = ParticleSystemAnimationType.WholeSheet;
                ts.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
                var r = flames.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Billboard; r.sortingFudge = -2f;
                // Flipbook blending in the URP particle shader needs these streams.
                r.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream>
                {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color,
                    ParticleSystemVertexStream.UV, ParticleSystemVertexStream.UV2, ParticleSystemVertexStream.AnimBlend
                });
            }

            var core = MakePS("Core", root.transform, m.CoreMat);
            {
                var main = core.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
                main.maxParticles = 60;
                var em = core.emission; em.rateOverTime = 22f;
                var sh = core.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 4f; sh.radius = 0.18f; sh.rotation = new Vector3(-90f, 0f, 0f);
                var col = core.colorOverLifetime; col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(Grad(new Color(1f, 0.95f, 0.8f), new Color(1f, 0.5f, 0.1f), 0f, 0.8f, 0.5f, 0f));
                core.GetComponent<ParticleSystemRenderer>().sortingFudge = -3f;
            }

            var embers = MakePS("Embers", root.transform, m.EmberMat);
            {
                var main = embers.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.04f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.2f), new Color(1f, 0.85f, 0.4f));
                main.gravityModifier = -0.05f;
                main.maxParticles = 120;
                var em = embers.emission; em.rateOverTime = 14f;
                var sh = embers.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 20f; sh.radius = 0.25f; sh.rotation = new Vector3(-90f, 0f, 0f);
                var noise = embers.noise; noise.enabled = true; noise.strength = 0.8f; noise.frequency = 0.9f; noise.scrollSpeed = 0.6f;
                var col = embers.colorOverLifetime; col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(Grad(new Color(1f, 0.8f, 0.4f), new Color(0.9f, 0.2f, 0.05f), 1f, 1f, 0.8f, 0f));
            }

            var sparks = MakePS("Sparks", root.transform, m.SparkMat);
            {
                var main = sparks.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.025f);
                main.gravityModifier = 0.4f;
                main.maxParticles = 80;
                var em = sparks.emission; em.rateOverTime = 6f;
                em.SetBursts(new[] { new ParticleSystem.Burst(0f, 3, 8, 0, 0.7f) });
                var sh = sparks.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 35f; sh.radius = 0.1f; sh.rotation = new Vector3(-90f, 0f, 0f);
                var col = sparks.colorOverLifetime; col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(Grad(new Color(1f, 0.9f, 0.6f), new Color(1f, 0.35f, 0.05f), 1f, 1f, 0.7f, 0f));
                var r = sparks.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1.5f;
            }

            var smoke = MakePS("Smoke", root.transform, m.SmokeHigh);
            {
                var main = smoke.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.2f, 0.19f, 0.18f), new Color(0.12f, 0.11f, 0.1f));
                main.gravityModifier = -0.04f;
                main.maxParticles = 90;
                var em = smoke.emission; em.rateOverTime = 9f;
                var sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 0.25f; sh.rotation = new Vector3(-90f, 0f, 0f); sh.position = new Vector3(0f, 0.7f, 0f);
                var col = smoke.colorOverLifetime; col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(Grad(Color.white, Color.white, 0f, 0.75f, 0.45f, 0f));
                var size = smoke.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 2.6f)));
                var rot = smoke.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
                var noise = smoke.noise; noise.enabled = true; noise.strength = 0.3f; noise.frequency = 0.4f; noise.scrollSpeed = 0.2f;
                var r = smoke.GetComponent<ParticleSystemRenderer>();
                r.sortingFudge = 5f; r.maxParticleSize = 1.5f;
            }

            var lightGo = new GameObject("FireLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 7f;
            light.intensity = 0f;
            light.color = Mathf.CorrelatedColorTemperatureToRGB(1900f);
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.Auto;

            var crackle = root.AddComponent<AudioSource>();
            crackle.clip = m.Crackle; crackle.loop = true; crackle.playOnAwake = false;
            crackle.spatialBlend = 1f; crackle.minDistance = 1.5f; crackle.maxDistance = 25f; crackle.rolloffMode = AudioRolloffMode.Logarithmic;
            crackle.dopplerLevel = 0f;
            var oneShotGo = new GameObject("OneShot");
            oneShotGo.transform.SetParent(root.transform, false);
            var oneShot = oneShotGo.AddComponent<AudioSource>();
            oneShot.playOnAwake = false; oneShot.spatialBlend = 1f; oneShot.minDistance = 2f; oneShot.maxDistance = 30f; oneShot.dopplerLevel = 0f;

            EditorKit.Wire(vis, "flames", flames);
            EditorKit.Wire(vis, "core", core);
            EditorKit.Wire(vis, "embers", embers);
            EditorKit.Wire(vis, "sparks", sparks);
            EditorKit.Wire(vis, "smoke", smoke);
            EditorKit.Wire(vis, "fireLight", light);
            EditorKit.Wire(vis, "crackle", crackle);
            EditorKit.Wire(vis, "oneShot", oneShot);
            EditorKit.Wire(vis, "whooshClip", m.Whoosh);
            EditorKit.Wire(vis, "smokeMaterialHigh", m.SmokeHigh);
            EditorKit.Wire(vis, "smokeMaterialLow", m.SmokeLow);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, VisualPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<FireVisual>();
        }

        public static ParticleSystem MakePS(string name, Transform parent, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.alignment = ParticleSystemRenderSpace.View;
            return ps;
        }

        /// <summary>Two-colour gradient with alpha keys at 0 / 0.15 / 0.6 / 1.</summary>
        public static Gradient Grad(Color a, Color b, float a0, float a1, float a2, float a3)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a1, 0.15f), new GradientAlphaKey(a2, 0.6f), new GradientAlphaKey(a3, 1f) });
            return g;
        }
    }
}
