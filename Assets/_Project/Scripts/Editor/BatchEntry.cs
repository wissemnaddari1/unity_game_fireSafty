using System;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Entry points for Unity batch mode (-executeMethod Project.EditorTools.BatchEntry.X).
    /// Each exits with code 0 on success, 1 on exception. See Tools/verify-unity.ps1.
    /// Setup must run in its own pass (sample import triggers a script reload).
    /// </summary>
    public static class BatchEntry
    {
        public static void SetupProject() => Run(() =>
        {
            ProjectSetup.ConfigureAll();
            ProjectSetup.ImportXRSamples();
        });

        public static void BuildB1() => Run(() =>
        {
            PlayerRigBuilder.Build();
            SandboxSceneBuilder.Build();
        });

        /// <summary>All builders of every finished phase, in dependency order.</summary>
        public static void BuildAll() => Run(BuildEverything);

        [MenuItem("Tools/Build Everything (after Setup 1+2)", priority = 0)]
        public static void BuildEverything()
        {
            BuildAssetsPipeline();
            PlayerRigBuilder.Build();
            FireAssetsBuilder.BuildAll();
            EquipmentBuilder.BuildAll();
            EquipmentGallery.Build();
            BuildingBuilder.Build();
            AssetDatabase.SaveAssets();
            Debug.Log("[Build] All phase builders finished.");
        }

        /// <summary>Imported asset materials (Poly Haven / Quaternius PBR remaps) and TMP fonts.</summary>
        public static void BuildAssetsPipeline()
        {
            MaterialLibraryBuilder.Build();
            TextKit.BuildFonts();
        }

        /// <summary>Fast iteration: only the B3 equipment + gallery (assets pipeline must have run once).</summary>
        public static void BuildB3() => Run(() =>
        {
            BuildAssetsPipeline();
            FireAssetsBuilder.BuildAll();
            EquipmentBuilder.BuildAll();
            EquipmentGallery.Build();
        });

        /// <summary>Fast iteration: building scene only.</summary>
        public static void BuildB4() => Run(BuildingBuilder.Build);

        public static void CaptureScreensBatch() => Run(CaptureScreens.CaptureAll);

        public static void DiagnoseFire() => Run(FireDiagnostics.Diagnose);

        static void Run(Action action)
        {
            int code = 0;
            try
            {
                action();
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
