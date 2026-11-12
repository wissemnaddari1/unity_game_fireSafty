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
        public static void BuildAll() => Run(() =>
        {
            PlayerRigBuilder.Build();
            SandboxSceneBuilder.Build();
        });

        public static void CaptureScreensBatch() => Run(CaptureScreens.CaptureAll);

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
