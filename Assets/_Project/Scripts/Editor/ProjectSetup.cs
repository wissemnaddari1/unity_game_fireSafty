using System.Collections.Generic;
using Project.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.PackageManager.UI;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace Project.EditorTools
{
    /// <summary>
    /// FS-T1 project setup: OpenXR loader + controller profiles, URP quality tiers (PC high /
    /// Quest low), tags and layers, comfort defaults, and XRI sample import (XR Origin rig,
    /// XR Device Simulator). Everything reproducible from the Tools menu or batch mode.
    /// </summary>
    public static class ProjectSetup
    {
        public static readonly string[] Layers = { "Interactable", "Player", "Fire", "Smoke", "NPC", "Teleport", "Environment" };
        public static readonly string[] Tags = { "SpawnPoint", "FireSource", "Exit", "AssemblyPoint", "Victim" };

        static readonly HashSet<string> s_Profiles = new HashSet<string>
        {
            "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile", "MetaQuestTouchProControllerProfile",
            "ValveIndexControllerProfile", "HTCViveControllerProfile", "KHRSimpleControllerProfile", "HandInteractionProfile",
            // V2 hand tracking: XR Hands joints, Meta aim (pinch), hand grip/aim/pinch/poke poses for the Hand Interaction profile.
            "HandTracking", "MetaHandTrackingAim", "HandCommonPosesInteraction"
        };

        [MenuItem("Tools/Setup/1. Configure Project", priority = 1)]
        public static void ConfigureAll()
        {
            ConfigurePlayer();
            ConfigureTagsAndLayers();
            ConfigureQualityTiers();
            ConfigureXR(BuildTargetGroup.Standalone);
            ConfigureXR(BuildTargetGroup.Android);
            EnsureComfortSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] Project configured (Player, layers, URP tiers, OpenXR, comfort).");
        }

        [MenuItem("Tools/Setup/2. Import XR Samples (Starter Assets + XR Interaction Simulator)", priority = 2)]
        public static void ImportXRSamples()
        {
            int imported = 0;
            foreach (var sample in Sample.FindByPackage("com.unity.xr.interaction.toolkit", null))
            {
                // XR Interaction Simulator: the editor's VR test bench (headset, controllers and hands from mouse + keyboard).
                // XR Device Simulator: the legacy one, kept as the rig's fallback.
                if (sample.displayName != "Starter Assets" && sample.displayName != "XR Interaction Simulator" && sample.displayName != "XR Device Simulator") continue;
                if (sample.isImported) { imported++; continue; }
                if (sample.Import(Sample.ImportOptions.OverridePreviousImports)) imported++;
                else Debug.LogWarning("[Setup] Could not import XRI sample " + sample.displayName);
            }
            ImportTmpEssentials();
            AssetDatabase.Refresh();
            Debug.Log($"[Setup] XRI samples ready: {imported}/3");
        }

        /// <summary>
        /// TextMeshPro shaders + settings (needed by labels, signage, UI). The .unitypackage is a tar.gz of
        /// GUID folders; it is unpacked synchronously here because AssetDatabase package import is deferred
        /// and never completes in a batch run that exits right away.
        /// </summary>
        public static void ImportTmpEssentials()
        {
            if (System.IO.File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset")) return;
            foreach (var dir in System.IO.Directory.GetDirectories("Library/PackageCache", "com.unity.ugui@*"))
            {
                string pkg = System.IO.Path.Combine(dir, "Package Resources", "TMP Essential Resources.unitypackage");
                if (!System.IO.File.Exists(pkg)) continue;
                int n = UnpackUnityPackage(pkg);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Debug.Log($"[Setup] TMP Essential Resources unpacked ({n} assets).");
                return;
            }
            Debug.LogWarning("[Setup] TMP Essential Resources package not found.");
        }

        static int UnpackUnityPackage(string pkg)
        {
            var entries = new Dictionary<string, Dictionary<string, byte[]>>();
            using (var fs = System.IO.File.OpenRead(pkg))
            using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress))
            using (var ms = new System.IO.MemoryStream())
            {
                gz.CopyTo(ms);
                var data = ms.ToArray();
                int pos = 0;
                while (pos + 512 <= data.Length)
                {
                    string name = System.Text.Encoding.ASCII.GetString(data, pos, 100).TrimEnd('\0');
                    if (name.Length == 0) break;
                    string sizeOct = System.Text.Encoding.ASCII.GetString(data, pos + 124, 12).Trim('\0', ' ');
                    long size = sizeOct.Length > 0 ? System.Convert.ToInt64(sizeOct, 8) : 0;
                    string prefix = System.Text.Encoding.ASCII.GetString(data, pos + 345, 155).TrimEnd('\0');
                    if (prefix.Length > 0) name = prefix + "/" + name;
                    pos += 512;
                    var parts = name.TrimStart('.', '/').Split('/');
                    if (parts.Length == 2 && size > 0)
                    {
                        var bytes = new byte[size];
                        System.Array.Copy(data, pos, bytes, 0, size);
                        if (!entries.TryGetValue(parts[0], out var files)) entries[parts[0]] = files = new Dictionary<string, byte[]>();
                        files[parts[1]] = bytes;
                    }
                    pos += (int)((size + 511) / 512 * 512);
                }
            }
            int count = 0;
            foreach (var files in entries.Values)
            {
                if (!files.TryGetValue("pathname", out var pn)) continue;
                string path = System.Text.Encoding.UTF8.GetString(pn).Split('\n')[0].Trim();
                if (files.TryGetValue("asset", out var asset))
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    System.IO.File.WriteAllBytes(path, asset);
                    count++;
                }
                else System.IO.Directory.CreateDirectory(path);
                if (files.TryGetValue("asset.meta", out var meta)) System.IO.File.WriteAllBytes(path + ".meta", meta);
            }
            return count;
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "ER Training School Project";
            PlayerSettings.productName = "Emergency Response Fire + First Aid";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.ertraining.firefirstaid");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.ertraining.firefirstaid");
        }

        static void ConfigureTagsAndLayers()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var tags = so.FindProperty("tags");
            foreach (var tag in Tags)
            {
                bool found = false;
                for (int i = 0; i < tags.arraySize; i++)
                    if (tags.GetArrayElementAtIndex(i).stringValue == tag) { found = true; break; }
                if (found) continue;
                tags.InsertArrayElementAtIndex(tags.arraySize);
                tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
            }
            var layers = so.FindProperty("layers");
            for (int k = 0; k < Layers.Length; k++)
            {
                int index = 8 + k; // user layers start at 8
                var p = layers.GetArrayElementAtIndex(index);
                if (string.IsNullOrEmpty(p.stringValue)) p.stringValue = Layers[k];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static int Layer(string name) => LayerMask.NameToLayer(name);

        static void ConfigureQualityTiers()
        {
            var pc = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/_Project/Settings/PC_RPAsset.asset");
            var quest = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/_Project/Settings/Mobile_RPAsset.asset");
            if (pc != null)
            {
                pc.supportsHDR = true;
                pc.supportsCameraDepthTexture = true; // soft particles (smoke) on the PC tier
                pc.shadowDistance = 45f;
                pc.renderScale = 1f;
                EditorUtility.SetDirty(pc);
            }
            if (quest != null)
            {
                // Quest tier: MSAA 4x, LDR, short shadows; foveation comes from the OpenXR Meta feature.
                quest.msaaSampleCount = 4;
                quest.supportsHDR = false;
                quest.shadowDistance = 18f;
                quest.renderScale = 1f;
                EditorUtility.SetDirty(quest);
            }
            if (pc != null && GraphicsSettings.defaultRenderPipeline == null) GraphicsSettings.defaultRenderPipeline = pc;

            // Per-platform default quality: Standalone -> PC (index 1), Android/Quest -> Mobile (index 0).
            var qs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (qs != null && qs.Length > 0)
            {
                var so = new SerializedObject(qs[0]);
                var defaults = so.FindProperty("m_PerPlatformDefaultQuality");
                if (defaults != null && defaults.isArray)
                {
                    for (int i = 0; i < defaults.arraySize; i++)
                    {
                        var e = defaults.GetArrayElementAtIndex(i);
                        var key = e.FindPropertyRelative("first");
                        var val = e.FindPropertyRelative("second");
                        if (key == null || val == null) continue;
                        if (key.stringValue == "Standalone") val.intValue = 1;
                        else if (key.stringValue == "Android") val.intValue = 0;
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        static void ConfigureXR(BuildTargetGroup group)
        {
            try
            {
                EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
                if (perTarget == null)
                {
                    EditorKit.EnsureFolder("Assets/XR");
                    perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                    EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, perTarget, true);
                }
                if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
                if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
                var settings = perTarget.SettingsForBuildTarget(group);
                settings.InitManagerOnStart = true;
                XRPackageMetadataStore.AssignLoader(settings.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", group);
                EditorUtility.SetDirty(settings);

                FeatureHelpers.RefreshFeatures(group);
                var oxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
                if (oxr != null)
                {
                    foreach (var f in oxr.GetFeatures())
                    {
                        if (f != null && s_Profiles.Contains(f.GetType().Name)) { f.enabled = true; EditorUtility.SetDirty(f); }
                    }
                    oxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
                    EditorUtility.SetDirty(oxr);
                }
            }
            catch (System.Exception e)
            {
                // Android module may not be installed on this machine: Standalone still works.
                Debug.LogWarning($"[Setup] XR config for {group} skipped: {e.Message}");
            }
        }

        static void EnsureComfortSettings()
        {
            const string path = "Assets/_Project/Resources/ComfortSettings.asset";
            if (AssetDatabase.LoadAssetAtPath<ComfortSettings>(path) != null) return;
            EditorKit.EnsureFolder("Assets/_Project/Resources");
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ComfortSettings>(), path);
        }
    }
}
