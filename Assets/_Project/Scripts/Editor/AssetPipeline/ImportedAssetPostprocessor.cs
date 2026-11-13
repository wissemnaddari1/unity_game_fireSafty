using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Import rules for everything under Art/Imported and Audio. Nothing is configured by hand:
    /// dropping a Mixamo FBX in Art/Imported/Mixamo is enough to get a Humanoid rig, an Avatar,
    /// named looping clips and URP materials.
    /// </summary>
    public sealed class ImportedAssetPostprocessor : AssetPostprocessor
    {
        const string ImportedRoot = EditorUtil.ImportedRoot + "/";
        const string AudioRoot = EditorUtil.ProjectRoot + "/Audio/";

        static readonly Regex NormalMap = new Regex(@"(_nor(_gl|_dx)?(_|$)|_normal(_|$)|normal$|_n$|_nrm(_|$))", RegexOptions.IgnoreCase);
        static readonly Regex LinearMap = new Regex(@"(_mask(_|$)|rough|metal|_ao(_|$)|occlusion|_orm(_|$)|_arm(_|$)|_height(_|$)|_disp(_|$)|_spec)", RegexOptions.IgnoreCase);
        static readonly Regex LoopClip = new Regex(@"(idle|walk|run|jog|sprint|loop|breath|cpr|compress|talk|carry|panic|film|wave|look|typing|texting|kneeling$|sitting$|crouch(ed)?$|cheer|clap|argu|yell|phone)", RegexOptions.IgnoreCase);
        static readonly Regex OneShotClip = new Regex(@"(_enter|_exit|_start|_end|to_|_to|death|die|hit|jump|land|stand(ing)?_?up|sit(ting)?_?down|kneel(ing)?_?down|pick|throw|punch|kick|turn|react|fall|open|close|push_?button)", RegexOptions.IgnoreCase);

        public override uint GetVersion() => 7;

        static bool Has(string path, string segment) => path.IndexOf(segment, StringComparison.OrdinalIgnoreCase) >= 0;

        public static bool IsHumanoidSource(string path) =>
            Has(path, "/Mixamo/") || Has(path, "/UltimateModular") || Has(path, "/UniversalAnimationLibrary") || Has(path, "/UniversalBaseCharacters/Base Characters/");

        // ------------------------------------------------------------------ models

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ImportedRoot)) return;
            var importer = (ModelImporter)assetImporter;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.isReadable = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;

            if (IsHumanoidSource(assetPath))
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.importAnimation = true;
                importer.optimizeGameObjects = false; // bones stay exposed for IK targets and accessories
                importer.importBlendShapes = true;
                importer.animationCompression = ModelImporterAnimationCompression.Optimal;
                importer.generateSecondaryUV = false;
                if (Has(assetPath, "/Mixamo/")) importer.globalScale = 1f;
            }
            else if (Has(assetPath, "/MiniCharacters/"))
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.importAnimation = true;
            }
            else
            {
                // Static kits: no rig, lightmap UVs for baked lighting.
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
                importer.importBlendShapes = false;
                importer.generateSecondaryUV = !Has(assetPath, "/Hairstyles/");
                importer.secondaryUVPackMargin = 8f;
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, float> s_ClipYawOffset = new System.Collections.Generic.Dictionary<string, float>
        {
            { "Walk_Loop", 7.4f }, { "Jog_Fwd_Loop", 28.4f }, { "Sprint_Loop", 19.9f }, // + = turns the body back toward root +Z
        };

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(ImportedRoot) || !IsHumanoidSource(assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            var clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;

            bool mixamo = Has(assetPath, "/Mixamo/");
            bool rootMotionFile = Path.GetFileNameWithoutExtension(assetPath).EndsWith("_RM", StringComparison.OrdinalIgnoreCase);
            string fileName = EditorUtil.SafeName(Path.GetFileNameWithoutExtension(assetPath));

            foreach (var clip in clips)
            {
                if (mixamo)
                {
                    // Every Mixamo take is called "mixamo.com": name it after the file ("Kneeling Idle.fbx" → Kneeling_Idle).
                    if (clips.Length == 1 || clip.name.StartsWith("mixamo", StringComparison.OrdinalIgnoreCase)) clip.name = fileName;
                    clip.loopTime = LoopClip.IsMatch(clip.name) && !OneShotClip.IsMatch(clip.name);
                    clip.lockRootRotation = true;
                    clip.keepOriginalOrientation = true;
                    clip.lockRootHeightY = true;
                    clip.keepOriginalPositionY = true;
                    // In-place loops (downloaded with "In Place") must not drift; locomotion speed comes from the NavMeshAgent.
                    clip.lockRootPositionXZ = clip.loopTime;
                    clip.keepOriginalPositionXZ = clip.loopTime;
                }
                else
                {
                    // Quaternius Universal Animation Library: takes are "Armature|Walk_Loop"; loops are suffixed "_Loop".
                    int bar = clip.name.LastIndexOf('|');
                    if (bar >= 0) clip.name = clip.name.Substring(bar + 1);
                    clip.loopTime = clip.name.IndexOf("Loop", StringComparison.OrdinalIgnoreCase) >= 0;
                    clip.lockRootRotation = !rootMotionFile;
                    // Body orientation, not Original: the library is authored facing the other way to the models,
                    // and "Original" turned every animated body 180 deg from its root (NPCs walked and sat backwards).
                    clip.keepOriginalOrientation = false;
                    // Locomotion cycles whose average body yaw is off their start frame (measured over a full cycle
                    // with BatchEntry.DiagnoseClipYaw): offset so the average body faces the travel direction.
                    if (s_ClipYawOffset.TryGetValue(clip.name, out float yawOffset)) clip.rotationOffset = yawOffset;
                    clip.lockRootHeightY = true;
                    clip.keepOriginalPositionY = true;
                    clip.lockRootPositionXZ = !rootMotionFile;
                    clip.keepOriginalPositionXZ = true;
                }
                clip.loopPose = false;
            }
            importer.clipAnimations = clips;
        }

        // ------------------------------------------------------------------ textures

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ImportedRoot)) return;
            var importer = (TextureImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            string ext = Path.GetExtension(assetPath).ToLowerInvariant();

            if (ext == ".hdr" || ext == ".exr")
            {
                importer.textureShape = TextureImporterShape.TextureCube;
                importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
                importer.sRGBTexture = false;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 2048;
                Override(importer, "Android", 512, TextureImporterFormat.Automatic);
                return;
            }

            if (Has(assetPath, "/UIPack/") || Has(assetPath, "/GameIcons/"))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 512;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }

            if (NormalMap.IsMatch(name)) importer.textureType = TextureImporterType.NormalMap;
            else if (LinearMap.IsMatch(name)) importer.sRGBTexture = false;

            importer.mipmapEnabled = true;
            importer.streamingMipmaps = false;
            importer.anisoLevel = Has(assetPath, "/PolyHaven/Textures/") ? 8 : 2;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.Compressed;
            // Quest tier: half resolution, ASTC.
            Override(importer, "Android", 1024, TextureImporterFormat.ASTC_6x6);
        }

        static void Override(TextureImporter importer, string platform, int maxSize, TextureImporterFormat format)
        {
            var settings = importer.GetPlatformTextureSettings(platform);
            settings.overridden = true;
            settings.maxTextureSize = maxSize;
            settings.format = format;
            importer.SetPlatformTextureSettings(settings);
        }

        // ------------------------------------------------------------------ audio

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(AudioRoot)) return;
            var importer = (AudioImporter)assetImporter;
            bool longForm = Has(assetPath, "/Music/") || Has(assetPath, "/Ambience/");
            bool voice = Has(assetPath, "/Voices/") || Has(assetPath, "/Voice/");
            importer.forceToMono = !longForm; // spatialised sources must be mono
            importer.loadInBackground = longForm;
            var settings = importer.defaultSampleSettings;
            settings.loadType = longForm ? AudioClipLoadType.Streaming
                : voice ? AudioClipLoadType.CompressedInMemory
                : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = longForm ? 0.6f : 0.75f;
            importer.defaultSampleSettings = settings;
        }
    }
}
