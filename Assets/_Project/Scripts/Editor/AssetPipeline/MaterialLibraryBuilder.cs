using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools &gt; Assets &gt; 2. Build Material Library.
    /// 1. One URP Lit material per Poly Haven texture set (albedo + normal + mask) → Art/Materials/Surfaces.
    /// 2. PBR materials for imported models whose FBX does not carry its texture links
    ///    (Poly Haven models, Quaternius kits), remapped onto the model importer.
    /// Texture matching is by name; the few materials whose name does not lead to their textures are
    /// listed in <see cref="Overrides"/>.
    /// </summary>
    public static class MaterialLibraryBuilder
    {
        public const string SurfacesDir = EditorUtil.MaterialsRoot + "/Surfaces";
        public const string ModelsDir = EditorUtil.MaterialsRoot + "/Imported";

        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int BumpMap = Shader.PropertyToID("_BumpMap");
        static readonly int MetallicGlossMap = Shader.PropertyToID("_MetallicGlossMap");
        static readonly int OcclusionMap = Shader.PropertyToID("_OcclusionMap");
        static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        static readonly int Metallic = Shader.PropertyToID("_Metallic");

        public static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit");

        public enum Mode { Opaque, Cutout, Decal, Glass }

        /// <summary>The texture maps found for one material.</summary>
        public struct TextureSet
        {
            public Texture2D albedo, normal, mask, emission;
            public bool Any => albedo != null || normal != null || mask != null;
        }

        sealed class Spec
        {
            public string prefix;        // texture set prefix, e.g. "T_Concrete" (+ _BaseColor / _Normal / _mask)
            public string albedo;        // exact albedo file stem when it does not follow the prefix
            public Color tint = Color.white;
            public Mode mode = Mode.Opaque;
            public float emission;       // > 0: albedo doubles as emission map (lit windows)
            public float smoothness = -1f;
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        /// <summary>Key = "Pack/SourceMaterialName" as named inside the FBX.</summary>
        static readonly Dictionary<string, Spec> Overrides = new Dictionary<string, Spec>(StringComparer.OrdinalIgnoreCase)
        {
            // Quaternius Downtown City MegaKit
            { "DowntownCityMegaKit/MI_Asphalt", new Spec { prefix = "T_Concrete", albedo = "T_Concrete_Asphalt_BaseColor", smoothness = 0.25f } },
            { "DowntownCityMegaKit/MI_InteriorFloor", new Spec { prefix = "T_MarbleFloor" } },
            { "DowntownCityMegaKit/MI_InteriorRoof", new Spec { prefix = "T_Concrete", tint = Hex("#E6E2D8") } },
            { "DowntownCityMegaKit/MI_InteriorWall", new Spec { prefix = "T_Concrete", tint = Hex("#F2EFE6") } },
            { "DowntownCityMegaKit/MI_FakeInterior", new Spec { albedo = "T_dark_interior", smoothness = 0.85f } },
            { "DowntownCityMegaKit/MI_FakeInterior_1", new Spec { albedo = "T_lit_interior_1", emission = 0.6f, smoothness = 0.85f } },
            { "DowntownCityMegaKit/MI_FakeInterior_2", new Spec { albedo = "T_lit_interior_2", emission = 0.6f, smoothness = 0.85f } },
            { "DowntownCityMegaKit/MI_FakeInterior_3", new Spec { albedo = "T_Curtains", smoothness = 0.85f } },
            { "DowntownCityMegaKit/MI_FakeInterior_4", new Spec { albedo = "T_Blinds", smoothness = 0.85f } },
            { "DowntownCityMegaKit/MI_StreetDecals", new Spec { albedo = "T_Street_Decals", mode = Mode.Decal } },
            { "DowntownCityMegaKit/MI_Trim_Dark", new Spec { prefix = "T_Trim", tint = Hex("#4A4F55") } },
            { "DowntownCityMegaKit/MI_Trim_Green", new Spec { prefix = "T_Trim", tint = Hex("#2F6F8F") } }, // Sidi Bou Saïd blue shutters
            { "DowntownCityMegaKit/MI_RedBrick_Pale", new Spec { prefix = "T_RedBrick", tint = Hex("#F2E9DA") } },
            { "DowntownCityMegaKit/MI_Glass", new Spec { mode = Mode.Glass, tint = new Color(0.55f, 0.75f, 0.85f, 0.35f) } },
            // Quaternius Stylized Nature MegaKit
            // ("X.png" is a greyscale tint mask, "X_C.png" the coloured version: use the coloured one.)
            { "StylizedNatureMegaKit/Leaves_Pine", new Spec { albedo = "Leaf_Pine_C", mode = Mode.Cutout } },
            { "StylizedNatureMegaKit/Leaves_NormalTree", new Spec { albedo = "Leaves_NormalTree_C", mode = Mode.Cutout } },
            { "StylizedNatureMegaKit/Leaves_TwistedTree", new Spec { albedo = "Leaves_TwistedTree_C", mode = Mode.Cutout } },
            { "StylizedNatureMegaKit/Grass", new Spec { albedo = "Grass", tint = Hex("#5E8C3A"), mode = Mode.Cutout } },
            // Quaternius Universal Base Characters (light skin by default; dark variants are extra materials)
            { "UniversalBaseCharacters/MI_Superhero_Male", new Spec { prefix = "T_Superhero_Male", albedo = "T_Superhero_Male_Ligh" } },
            { "UniversalBaseCharacters/MI_Superhero_Female", new Spec { prefix = "T_Superhero_Female", albedo = "T_Superhero_Female_Light_BaseColor" } },
            // Hair textures are greyscale: the colour comes from the tint (per-character variants are made by CharacterBuilder).
            { "UniversalBaseCharacters/MI_Hair_1", new Spec { prefix = "T_Hair_1", tint = Hex("#2A1D15"), smoothness = 0.35f } },
            { "UniversalBaseCharacters/MI_Hair_2", new Spec { prefix = "T_Hair_2", tint = Hex("#2A1D15"), smoothness = 0.35f } },
            { "UniversalBaseCharacters/MI_Eyes", new Spec { prefix = "T_Eye", albedo = "T_Eye_Brown", smoothness = 0.8f } },
        };

        /// <summary>Materials that no FBX references but that builders need (skin-tone variants).</summary>
        static readonly (string pack, string name, Spec spec)[] Extras =
        {
            ("UniversalBaseCharacters", "Superhero_Male_Dark", new Spec { prefix = "T_Superhero_Male", albedo = "T_Superhero_Male_Dark" }),
            ("UniversalBaseCharacters", "Superhero_Female_Dark", new Spec { prefix = "T_Superhero_Female", albedo = "T_Superhero_Female_Dark_BaseColor" }),
        };

        [MenuItem("Tools/Assets/2. Build Material Library", priority = 21)]
        public static void Build()
        {
            if (LitShader == null)
            {
                Debug.LogError("[Pipeline] URP Lit shader not found: run Tools > Setup > 1. Project Settings first.");
                return;
            }
            int surfaces = BuildSurfaces();
            int remapped = RemapModelMaterials(out int created);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Pipeline] Material library: {surfaces} surface materials, {created} model materials, {remapped} remaps applied.");
        }

        /// <summary>Material created for an imported model, e.g. ("UniversalBaseCharacters", "Superhero_Male_Dark").</summary>
        public static Material Find(string pack, string name) =>
            AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(pack, name));

        public static Material Surface(string polyHavenId) =>
            AssetDatabase.LoadAssetAtPath<Material>($"{SurfacesDir}/M_{EditorUtil.SafeName(polyHavenId)}.mat");

        static string MaterialPath(string pack, string sourceName)
        {
            string clean = Regex.Replace(sourceName, @"^(MI_|M_|Mat_)+", "", RegexOptions.IgnoreCase);
            return $"{ModelsDir}/{pack}/M_{EditorUtil.SafeName(clean)}.mat";
        }

        // ------------------------------------------------------------------ surfaces

        static int BuildSurfaces()
        {
            string root = EditorUtil.ImportedRoot + "/PolyHaven/Textures";
            if (!AssetDatabase.IsValidFolder(root)) return 0;
            EditorUtil.EnsureFolder(SurfacesDir);
            int count = 0;
            foreach (string folder in AssetDatabase.GetSubFolders(root))
            {
                string id = Path.GetFileName(folder);
                var set = FindTextures(folder, id);
                if (set.albedo == null) { Debug.LogWarning($"[Pipeline] {id}: no albedo texture, skipped."); continue; }
                CreateOrUpdateLit($"{SurfacesDir}/M_{EditorUtil.SafeName(id)}.mat", set, Color.white);
                count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ models

        static int RemapModelMaterials(out int created)
        {
            var jobs = new List<(string modelPath, string textureFolder, string pack)>();

            string phModels = EditorUtil.ImportedRoot + "/PolyHaven/Models";
            if (AssetDatabase.IsValidFolder(phModels))
                foreach (string folder in AssetDatabase.GetSubFolders(phModels))
                    foreach (string model in EditorUtil.FindPaths("t:Model", folder))
                        jobs.Add((model, folder, "PolyHaven"));

            string quaternius = EditorUtil.ImportedRoot + "/Quaternius";
            if (AssetDatabase.IsValidFolder(quaternius))
                foreach (string packFolder in AssetDatabase.GetSubFolders(quaternius))
                    foreach (string model in EditorUtil.FindPaths("t:Model", packFolder))
                        jobs.Add((model, packFolder, Path.GetFileName(packFolder)));

            // Phase 1 — create the materials (asset creation must not happen inside StartAssetEditing).
            var materials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            var pending = new List<(string modelPath, string sourceName, Material material)>();
            foreach (var (modelPath, textureFolder, pack) in jobs)
            {
                var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
                if (importer == null) continue;
                var mapped = importer.GetExternalObjectMap();
                foreach (var identifier in SourceMaterials(importer, modelPath))
                {
                    string key = pack + "/" + identifier.name;
                    if (!materials.TryGetValue(key, out var material))
                    {
                        material = CreateModelMaterial(pack, identifier.name, textureFolder, EmbeddedColor(modelPath, identifier.name));
                        materials[key] = material;
                    }
                    if (material == null) continue;
                    if (mapped.TryGetValue(identifier, out var current) && current == material) continue;
                    pending.Add((modelPath, identifier.name, material));
                }
            }
            foreach (var (pack, name, spec) in Extras)
            {
                string folder = $"{EditorUtil.ImportedRoot}/Quaternius/{pack}";
                if (AssetDatabase.IsValidFolder(folder)) BuildFromSpec(MaterialPath(pack, name), folder, spec, Color.white);
            }
            created = materials.Values.Count(m => m != null);
            AssetDatabase.SaveAssets();

            // Phase 2 — remap and reimport in one batch.
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var group in pending.GroupBy(p => p.modelPath))
                {
                    var importer = (ModelImporter)AssetImporter.GetAtPath(group.Key);
                    foreach (var (_, sourceName, material) in group)
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), sourceName), material);
                    importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            return pending.Count;
        }

        /// <summary>Material slots of the FBX, whether or not they are already remapped.</summary>
        static IEnumerable<AssetImporter.SourceAssetIdentifier> SourceMaterials(ModelImporter importer, string modelPath)
        {
            var seen = new HashSet<string>();
            foreach (var pair in importer.GetExternalObjectMap())
                if (pair.Key.type == typeof(Material) && seen.Add(pair.Key.name)) yield return pair.Key;
            foreach (var material in AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>())
                if (seen.Add(material.name)) yield return new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name);
        }

        static Color EmbeddedColor(string modelPath, string materialName)
        {
            var embedded = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>().FirstOrDefault(m => m.name == materialName);
            return embedded != null && embedded.HasProperty(BaseColor) ? embedded.GetColor(BaseColor) : Color.white;
        }

        static Material CreateModelMaterial(string pack, string sourceName, string textureFolder, Color embeddedColor)
        {
            string path = MaterialPath(pack, sourceName);
            if (Overrides.TryGetValue(pack + "/" + sourceName, out var spec))
                return BuildFromSpec(path, textureFolder, spec, embeddedColor);

            var set = FindTextures(textureFolder, sourceName);
            if (!set.Any) return null; // colour-only material: the embedded URP Lit material is already right
            EditorUtil.EnsureFolder(Path.GetDirectoryName(path));
            var material = CreateOrUpdateLit(path, set, Color.white);
            if (IsCutout(sourceName)) ApplyMode(material, Mode.Cutout);
            return material;
        }

        static Material BuildFromSpec(string path, string textureFolder, Spec spec, Color embeddedColor)
        {
            var set = new TextureSet();
            foreach (string texturePath in EditorUtil.FindPaths("t:Texture2D", textureFolder))
            {
                string stem = Path.GetFileNameWithoutExtension(texturePath);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                if (spec.albedo != null && stem.Equals(spec.albedo, StringComparison.OrdinalIgnoreCase)) set.albedo = texture;
                if (spec.prefix == null) continue;
                if (spec.albedo == null && (stem.Equals(spec.prefix + "_BaseColor", StringComparison.OrdinalIgnoreCase) ||
                                            stem.Equals(spec.prefix, StringComparison.OrdinalIgnoreCase))) set.albedo = texture;
                else if (stem.Equals(spec.prefix + "_Normal", StringComparison.OrdinalIgnoreCase)) set.normal = texture;
                else if (stem.Equals(spec.prefix + "_mask", StringComparison.OrdinalIgnoreCase)) set.mask = texture;
            }
            if (spec.emission > 0f) set.emission = set.albedo;
            if ((spec.albedo != null || spec.prefix != null) && set.albedo == null)
                Debug.LogWarning($"[Pipeline] {path}: albedo '{spec.albedo ?? spec.prefix}' not found in {textureFolder}.");

            EditorUtil.EnsureFolder(Path.GetDirectoryName(path));
            Color tint = spec.mode == Mode.Glass || set.albedo != null ? spec.tint : embeddedColor;
            var material = CreateOrUpdateLit(path, set, tint);
            if (spec.emission > 0f) material.SetColor("_EmissionColor", Color.white * spec.emission);
            if (spec.smoothness >= 0f && set.mask == null) material.SetFloat(Smoothness, spec.smoothness);
            ApplyMode(material, spec.mode);
            return material;
        }

        static bool IsCutout(string materialName) =>
            Regex.IsMatch(materialName, @"(leaf|leaves|foliage|grass|flower|fern|bush|hair|eyebrow|eyelash|fence|alpha|cutout)", RegexOptions.IgnoreCase);

        public static void ApplyMode(Material material, Mode mode)
        {
            switch (mode)
            {
                case Mode.Cutout:
                    material.SetFloat("_AlphaClip", 1f);
                    material.SetFloat("_Cutoff", 0.4f);
                    material.SetFloat("_Cull", (float)CullMode.Off);
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.SetOverrideTag("RenderType", "TransparentCutout");
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                    material.doubleSidedGI = true;
                    break;
                case Mode.Decal:
                case Mode.Glass:
                    material.SetFloat("_Surface", 1f);
                    material.SetFloat("_Blend", 0f);
                    material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                    material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_ZWrite", 0f);
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetOverrideTag("RenderType", "Transparent");
                    material.SetShaderPassEnabled("ShadowCaster", false);
                    material.SetShaderPassEnabled("DepthOnly", false);
                    material.renderQueue = (int)RenderQueue.Transparent + (mode == Mode.Decal ? -10 : 0);
                    if (mode == Mode.Glass)
                    {
                        material.SetFloat(Smoothness, 0.95f);
                        material.SetFloat(Metallic, 0f);
                    }
                    break;
            }
            EditorUtility.SetDirty(material);
        }

        // ------------------------------------------------------------------ shared

        public static Material CreateOrUpdateLit(string path, TextureSet set, Color tint)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(LitShader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != LitShader) material.shader = LitShader;

            material.SetColor(BaseColor, tint);
            material.SetTexture(BaseMap, set.albedo);
            material.SetTexture(BumpMap, set.normal);
            SetKeyword(material, "_NORMALMAP", set.normal != null);

            // Masks are packed by the fetch script as R = metallic, G = occlusion, A = smoothness.
            material.SetTexture(MetallicGlossMap, set.mask);
            SetKeyword(material, "_METALLICSPECGLOSSMAP", set.mask != null);
            material.SetTexture(OcclusionMap, set.mask);
            SetKeyword(material, "_OCCLUSIONMAP", set.mask != null);
            material.SetFloat(Smoothness, set.mask != null ? 1f : 0.3f);
            if (set.mask == null) material.SetFloat(Metallic, 0f);

            if (set.emission != null)
            {
                material.SetTexture("_EmissionMap", set.emission);
                material.SetColor("_EmissionColor", Color.white);
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static void SetKeyword(Material material, string keyword, bool on)
        {
            if (on) material.EnableKeyword(keyword);
            else material.DisableKeyword(keyword);
        }

        /// <summary>
        /// Finds the maps of a material inside a folder by name. The best albedo is the texture sharing the
        /// most name tokens with the material; companions share the albedo's prefix.
        /// </summary>
        public static TextureSet FindTextures(string folder, string materialName)
        {
            var set = new TextureSet();
            var textures = EditorUtil.FindPaths("t:Texture2D", folder);
            if (textures.Count == 0) return set;

            var albedos = textures.Where(p => Classify(p) == "albedo").ToList();
            string best = null;
            int bestScore = -1;
            var wanted = Tokens(materialName);
            foreach (string path in albedos)
            {
                var tokens = Tokens(Prefix(path));
                int score = tokens.Count(t => wanted.Contains(t)) * 10 - Math.Abs(tokens.Count - wanted.Count);
                if (tokens.Count > 0 && tokens.All(t => wanted.Contains(t))) score += 5;
                if (score > bestScore) { bestScore = score; best = path; }
            }
            // A single texture set in the folder is used whatever the material is called.
            if (best == null || (bestScore < 5 && albedos.Count > 1)) return set;

            string prefix = Prefix(best);
            set.albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(best);
            foreach (string path in textures)
            {
                if (!string.Equals(Prefix(path), prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                switch (Classify(path))
                {
                    case "normal": set.normal = texture; break;
                    case "mask": set.mask = texture; break;
                    case "emission": set.emission = texture; break;
                }
            }
            return set;
        }

        static readonly Regex Suffix = new Regex(
            @"[_\- ]?(diff(use)?|basecolor|base_color|albedo|color|col|nor(_gl|_dx)?|normal|nrm|mask|arm|orm|rough(ness)?|metal(lic|ness)?|emission|emissive|ao|occlusion|height|disp(lacement)?|opacity|alpha)([_\- ]?\d+k)?$",
            RegexOptions.IgnoreCase);

        static string Stem(string path) => Path.GetFileNameWithoutExtension(path);

        /// <summary>File name without its map suffix: "asphalt_02_diff_2k" → "asphalt_02".</summary>
        static string Prefix(string path)
        {
            string stem = Stem(path);
            string stripped = Suffix.Replace(stem, "");
            return stripped.Length == 0 ? stem : stripped;
        }

        static string Classify(string path)
        {
            var match = Suffix.Match(Stem(path).ToLowerInvariant());
            string kind = match.Success ? match.Groups[1].Value : "";
            if (kind.StartsWith("nor") || kind == "nrm") return "normal";
            if (kind == "mask") return "mask";
            if (kind.StartsWith("emis")) return "emission";
            if (kind == "arm" || kind == "orm" || kind.StartsWith("rough") || kind.StartsWith("metal") || kind == "ao" ||
                kind == "occlusion" || kind == "height" || kind.StartsWith("disp") || kind == "opacity" || kind == "alpha") return "other";
            return "albedo"; // diff / basecolor / no suffix at all
        }

        static HashSet<string> Tokens(string name)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string token in Regex.Split(Regex.Replace(name, "([a-z])([A-Z])", "$1_$2"), @"[^A-Za-z0-9]+"))
            {
                if (token.Length == 0) continue;
                string lower = token.ToLowerInvariant();
                if (lower == "m" || lower == "mi" || lower == "mat" || lower == "t" || lower == "material") continue;
                result.Add(lower);
            }
            return result;
        }
    }
}
