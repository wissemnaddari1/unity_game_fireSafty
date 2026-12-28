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

        /// <summary>VR conversion: rebuild the player rig (XR Origin, hands, grounding) and re-seat it in the game scene.</summary>
        public static void BuildVR() => Run(PlayerRigBuilder.BuildAndRefreshScene);

        /// <summary>Burning debris on the evacuation routes: piece prefabs + spots, added to the existing building scene.</summary>
        public static void BuildObstacles() => Run(ObstacleBuilder.BuildAndRefreshScene);

        /// <summary>Floating items, wall items, walkable floor and debris spots in the saved building (nothing else is rebuilt).</summary>
        public static void RepairWorld() => Run(PropSupport.RepairScene);

        /// <summary>Cuts the façade band out of the outside doorways in the saved building (nothing else is touched).</summary>
        public static void OpenDoorways() => Run(PropSupport.OpenDoorways);

        /// <summary>Lists what is held by nothing (no wall, table, floor or ceiling).</summary>
        public static void ReportHanging() => Run(PropSupport.ReportHanging);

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
        public static void BuildMenu() => Run(MenuBuilder.Build);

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

        /// <summary>Which way does each character's body face (shoulder line) vs its root, in bind pose / walk / sit.</summary>
        public static void DiagnoseFacing() => Run(() =>
        {
            Vector3 Facing(Animator a)
            {
                var l = a.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
                var r = a.GetBoneTransform(HumanBodyBones.RightUpperArm).position;
                var f = Vector3.Cross(r - l, Vector3.up); f.y = 0f;
                return f.normalized;
            }
            var names = new System.Collections.Generic.List<string>(CharacterBuilder.Cast);
            foreach (var name in names)
            {
                var prefab = CharacterBuilder.NpcPrefab(name);
                if (prefab == null) continue;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var a = inst.GetComponentInChildren<Animator>();
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                string s = "[Facing] " + name + " animatorOn=" + a.gameObject.name + " childRot=" + a.transform.localEulerAngles + " bind=" + Facing(a);
                a.Rebind(); a.Update(0f);
                a.SetFloat("Speed", 1.35f); a.Update(0.2f); a.Update(0.2f);
                s += " walk=" + Facing(a) + " body=" + (a.bodyRotation * Vector3.forward);
                a.SetInteger("Action", 1); a.Update(0.5f); a.Update(0.5f);
                s += " sit=" + Facing(a);
                Debug.Log(s);
                UnityEngine.Object.DestroyImmediate(inst);
            }
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/PlayerRig.prefab");
            if (rig != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(rig);
                foreach (var a in inst.GetComponentsInChildren<Animator>(true))
                    if (a.isHuman) { a.Rebind(); a.Update(0f); a.SetFloat("Speed", 1.35f); a.Update(0.2f); a.Update(0.2f); Debug.Log("[Facing] PLAYER " + a.name + " walk=" + Facing(a) + " rootFwd=" + inst.transform.forward + " parentRot=" + a.transform.rotation.eulerAngles); }
                UnityEngine.Object.DestroyImmediate(inst);
            }
        });

        /// <summary>Per-frame facing parts over a gait cycle (shoulders, hips, toes, head/hips in root space).</summary>
        public static void DiagnoseGait() => Run(() =>
        {
            foreach (var name in new[] { "Man_Suit", "Woman_Suit" })
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(CharacterBuilder.NpcPrefab(name));
                inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var a = inst.GetComponent<Animator>();
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                a.Rebind(); a.Update(0f);
                foreach (var speed in new[] { 1.35f, 3.2f })
                {
                    a.SetFloat("Speed", speed);
                    for (int i = 0; i < 12; i++) a.Update(0.1f);
                    var sb = new System.Text.StringBuilder($"[Gait] {name} speed {speed}\n");
                    for (int i = 0; i < 16; i++)
                    {
                        a.Update(0.05f);
                        Vector3 Line(HumanBodyBones l, HumanBodyBones r) { Vector3 f = Vector3.Cross(a.GetBoneTransform(r).position - a.GetBoneTransform(l).position, Vector3.up); f.y = 0f; return f.normalized; }
                        var sh = Line(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
                        var hp = Line(HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg);
                        var head = a.GetBoneTransform(HumanBodyBones.Head).position;
                        var hips = a.GetBoneTransform(HumanBodyBones.Hips).position;
                        var body = a.bodyRotation * Vector3.forward;
                        sb.AppendLine($"  t{i:00} shoulders {Vector3.SignedAngle(Vector3.forward, sh, Vector3.up),5:0} hips {Vector3.SignedAngle(Vector3.forward, hp, Vector3.up),5:0} mecanimBody {Vector3.SignedAngle(Vector3.forward, new Vector3(body.x, 0f, body.z), Vector3.up),5:0} head {head} hips {hips}");
                    }
                    Debug.Log(sb.ToString());
                }
                UnityEngine.Object.DestroyImmediate(inst);
            }
        });

        /// <summary>Average body yaw (Mecanim body orientation) over one full cycle of each locomotion state.</summary>
        public static void DiagnoseClipYaw() => Run(() =>
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(CharacterBuilder.NpcPrefab("Man_Suit"));
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var a = inst.GetComponent<Animator>();
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var (label, stance, speed, clip) in new[] { ("walk", 0, 1.35f, "Walk_Loop"), ("jog", 0, 3.2f, "Jog_Fwd_Loop"), ("sprint", 0, 5.5f, "Sprint_Loop"), ("crouch", 1, 1.0f, "Crouch_Fwd_Loop"), ("crawl", 2, 0.5f, "Crouch_Fwd_Loop") })
            {
                float len = 1f;
                foreach (var c in a.runtimeAnimatorController.animationClips) if (c.name == clip) len = c.length;
                a.Rebind(); a.Update(0f);
                a.SetInteger("Stance", stance); a.SetFloat("Speed", speed);
                for (int i = 0; i < 15; i++) a.Update(0.1f);
                float sx = 0f, sz = 0f, min = 999f, max = -999f;
                for (int i = 0; i < 48; i++)
                {
                    a.Update(len / 48f);
                    var b = a.bodyRotation * Vector3.forward; b.y = 0f; b.Normalize();
                    sx += b.x; sz += b.z;
                    float y = Vector3.SignedAngle(Vector3.forward, b, Vector3.up);
                    min = Mathf.Min(min, y); max = Mathf.Max(max, y);
                }
                Debug.Log($"[ClipYaw] {label} ({clip}, {len:0.00}s): average body yaw {Mathf.Atan2(sx, sz) * Mathf.Rad2Deg:0.0} deg, range {min:0}..{max:0}");
            }
            UnityEngine.Object.DestroyImmediate(inst);
        });

        public static void DiagnoseSpeeds() => Run(() =>
        {
            foreach (var path in new[] { EditorUtil.ImportedRoot + "/Quaternius/UniversalAnimationLibrary/UAL1_Standard_RM.fbx", EditorUtil.ImportedRoot + "/Quaternius/UniversalAnimationLibrary/UAL1_Standard.fbx" })
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o is AnimationClip c && (c.name == "Walk_Loop" || c.name == "Jog_Fwd_Loop" || c.name == "Sprint_Loop" || c.name == "Crouch_Fwd_Loop"))
                        Debug.Log($"[Speeds] {System.IO.Path.GetFileName(path)} {c.name}: averageSpeed {c.averageSpeed} len {c.length:0.00} apparentSpeed {c.apparentSpeed:0.00}");
            var desk = AssetDatabase.LoadAssetAtPath<GameObject>(RoomKit.KenneyPath("desk"));
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(desk);
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh; var b = m.bounds;
                Debug.Log($"[Speeds] desk mesh {mf.name}: bounds min {b.min} max {b.max} lossy {mf.transform.lossyScale} rot {mf.transform.eulerAngles}");
                // occupancy under the top: project vertices below 80% height onto X
                var sb = new System.Text.StringBuilder("[Speeds] desk low vertices x histogram: ");
                var hist = new int[12];
                foreach (var v in m.vertices) if (v.y < b.min.y + b.size.y * 0.6f) hist[Mathf.Clamp((int)((v.x - b.min.x) / b.size.x * 12f), 0, 11)]++;
                foreach (var h in hist) sb.Append(h).Append(' ');
                var hz = new int[12];
                foreach (var v in m.vertices) if (v.y < b.min.y + b.size.y * 0.6f) hz[Mathf.Clamp((int)((v.z - b.min.z) / b.size.z * 12f), 0, 11)]++;
                sb.Append(" | z: "); foreach (var h in hz) sb.Append(h).Append(' ');
                Debug.Log(sb.ToString());
            }
            UnityEngine.Object.DestroyImmediate(inst);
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
