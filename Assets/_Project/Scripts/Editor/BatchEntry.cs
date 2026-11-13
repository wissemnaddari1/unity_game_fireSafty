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
            CharacterBuilder.BuildAll();
            PlayerRigBuilder.Build();
            FireAssetsBuilder.BuildAll();
            EquipmentBuilder.BuildAll();
            EquipmentGallery.Build();
            BuildingBuilder.Build();
            MenuBuilder.Build();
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

        /// <summary>B8: equipment (AED), building with first-aid systems, main menu + demo segments.</summary>
        public static void BuildB8() => Run(() =>
        {
            EquipmentBuilder.BuildAll();
            BuildingBuilder.Build();
            MenuBuilder.Build();
        });

        /// <summary>Characters + player rig + building (NPCs placed).</summary>
        public static void BuildB5() => Run(() =>
        {
            CharacterBuilder.BuildAll();
            PlayerRigBuilder.Build();
            BuildingBuilder.Build();
        });

        public static void DiagnoseCharacters() => Run(() =>
        {
            string ual = EditorUtil.ImportedRoot + "/Quaternius/UniversalAnimationLibrary/UAL1_Standard.fbx";
            var imp = AssetImporter.GetAtPath(ual) as ModelImporter;
            Debug.Log("[Diag] UAL1 animationType=" + (imp != null ? imp.animationType.ToString() : "missing"));
            AnimationClip idle = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ual))
                if (o is AnimationClip c && !c.name.StartsWith("__preview__")) { if (idle == null || c.name == "Sitting_Idle_Loop") idle = c; }
            Debug.Log("[Diag] clip " + (idle != null ? idle.name + " human=" + idle.isHumanMotion + " len=" + idle.length : "none"));
            var prefab = CharacterBuilder.NpcPrefab("Man_Suit");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var a = inst.GetComponent<Animator>();
            Debug.Log("[Diag] avatar human=" + (a.avatar != null && a.avatar.isHuman) + " valid=" + (a.avatar != null && a.avatar.isValid) + " controller=" + a.runtimeAnimatorController);
            var arm = a.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var before = arm.rotation;
            idle.SampleAnimation(inst, 0.5f);
            Debug.Log("[Diag] SampleAnimation delta=" + Quaternion.Angle(before, arm.rotation));
            before = arm.rotation;
            a.Rebind(); a.Update(0f); a.Update(0.5f);
            Debug.Log("[Diag] Animator.Update delta=" + Quaternion.Angle(before, arm.rotation) + " init=" + a.isInitialized);
            AnimationMode.StartAnimationMode();
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(inst, idle, 0.5f);
            AnimationMode.EndSampling();
            Debug.Log("[Diag] AnimationMode delta=" + Quaternion.Angle(before, arm.rotation));
            AnimationMode.StopAnimationMode();
            UnityEngine.Object.DestroyImmediate(inst);
        });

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
