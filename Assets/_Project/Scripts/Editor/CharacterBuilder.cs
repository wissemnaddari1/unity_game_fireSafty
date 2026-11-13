using System.Collections.Generic;
using System.IO;
using System.Linq;
using Project.AI;
using Project.FS.XR;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations.Rigging;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Project.EditorTools
{
    /// <summary>
    /// Tools > Characters > Build All (B5). Character sources in priority order: Mixamo FBX dropped in
    /// Art/Imported/Mixamo, then Quaternius Ultimate Modular Men/Women (clothed, humanoid, CC0), then
    /// Quaternius Universal Base Characters. Builds:
    ///  - the shared Humanoid Animator Controller from the Universal Animation Library clips (locomotion
    ///    blend trees for stand / crouch / crawl, full-body actions, masked upper-body layer, IK pass);
    ///  - NPC prefabs (NavMeshAgent, NpcAgent, NpcInteraction, CharacterAnimator, CharacterLife);
    ///  - the player avatar prefab (RigBuilder + Rig + Two-Bone IK for the left hand).
    /// </summary>
    public static class CharacterBuilder
    {
        public const string Dir = "Assets/_Project/Prefabs/Characters";
        public const string AnimDir = "Assets/_Project/Animation";
        public const string ControllerPath = AnimDir + "/Humanoid.controller";
        const string UAL1 = EditorUtil.ImportedRoot + "/Quaternius/UniversalAnimationLibrary/UAL1_Standard.fbx";
        const string UAL2 = EditorUtil.ImportedRoot + "/Quaternius/UniversalAnimationLibrary2/UAL2_Standard.fbx";

        public static readonly string[] Cast =
        {
            "Man_Suit", "Woman_Formal", "Man_Casual", "Woman_Casual", "Man_Casual2", "Woman_Suit", "Man_Worker", "Woman_Worker"
        };

        [MenuItem("Tools/Characters/Build All", priority = 0)]
        public static void BuildAll()
        {
            EditorKit.EnsureFolder(Dir);
            EditorKit.EnsureFolder(AnimDir);
            var controller = BuildController();
            int n = 0;
            foreach (var path in CharacterModels())
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (BuildNpc(path, name, controller) != null) n++;
            }
            BuildPlayerAvatar(controller);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Characters] Controller + {n} NPC prefabs + player avatar built in {Dir}");
        }

        /// <summary>Character FBX files, Mixamo first.</summary>
        public static List<string> CharacterModels()
        {
            var list = new List<string>();
            list.AddRange(EditorUtil.FindPaths("t:Model", EditorUtil.ImportedRoot + "/Mixamo").Where(p => !IsAnimationOnly(p)));
            list.AddRange(EditorUtil.FindPaths("t:Model", EditorUtil.ImportedRoot + "/Quaternius/UltimateModularMen"));
            list.AddRange(EditorUtil.FindPaths("t:Model", EditorUtil.ImportedRoot + "/Quaternius/UltimateModularWomen"));
            return list;
        }

        static bool IsAnimationOnly(string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return go == null || go.GetComponentInChildren<SkinnedMeshRenderer>() == null;
        }

        public static GameObject NpcPrefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/NPC_" + name + ".prefab");
        public static GameObject PlayerAvatar() => AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/Avatar_Player.prefab");

        // ------------------------------------------------------------------ controller

        static Dictionary<string, AnimationClip> Clips()
        {
            var d = new Dictionary<string, AnimationClip>();
            foreach (var src in new[] { UAL1, UAL2 })
                foreach (var c in AssetDatabase.LoadAllAssetsAtPath(src).OfType<AnimationClip>())
                    if (!c.name.StartsWith("__preview__")) d[c.name] = c;
            // Mixamo clips (if any) override by name: Walking -> Walk_Loop etc.
            foreach (var p in EditorUtil.FindPaths("t:Model", EditorUtil.ImportedRoot + "/Mixamo"))
                foreach (var c in AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>())
                {
                    if (c.name.StartsWith("__preview__")) continue;
                    string key = c.name.ToLowerInvariant();
                    if (key.Contains("crawl")) d["Crawl_Loop"] = c;
                    else if (key.Contains("cough")) d["Cough"] = c;
                    else if (key.Contains("cpr")) d["CPR_Loop"] = c;
                    else if (key.Contains("terrified") || key.Contains("panic")) d["Panic_Loop"] = c;
                }
            return d;
        }

        static AnimationClip Clip(Dictionary<string, AnimationClip> d, params string[] names)
        {
            foreach (var n in names) if (d.TryGetValue(n, out var c)) return c;
            // A wrong clip on a state is worse than an obvious one: say so (B8: "Death" vs "Death01" made victims lunge).
            if (d.Count > 0) Debug.LogWarning("[Characters] no clip named " + string.Join(" / ", names) + ", using Idle_Loop");
            return d.TryGetValue("Idle_Loop", out var idle) ? idle : d.Values.FirstOrDefault();
        }

        public static AnimatorController BuildController()
        {
            var clips = Clips();
            if (clips.Count == 0) { Debug.LogWarning("[Characters] Universal Animation Library not found."); }
            AssetDatabase.DeleteAsset(ControllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Stance", AnimatorControllerParameterType.Int);
            ac.AddParameter("Action", AnimatorControllerParameterType.Int);
            ac.AddParameter("Upper", AnimatorControllerParameterType.Int);
            ac.AddParameter("Variant", AnimatorControllerParameterType.Float);
            ac.AddParameter(new AnimatorControllerParameter { name = "MoveDir", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            var baseLayer = ac.layers[0];
            baseLayer.iKPass = true;
            var sm = baseLayer.stateMachine;

            // Locomotion (stand): idle / walk / jog / sprint thresholds = clip speeds in m/s (no foot sliding).
            var loco = sm.AddState("Locomotion");
            loco.motion = Tree(ac, "Loco", new[] { (Clip(clips, "Idle_Loop"), 0f), (Clip(clips, "Walk_Loop"), 1.35f), (Clip(clips, "Jog_Fwd_Loop"), 3.2f), (Clip(clips, "Sprint_Loop"), 5.5f) });
            sm.defaultState = loco;
            var crouch = sm.AddState("Crouch");
            crouch.motion = Tree(ac, "Crouch", new[] { (Clip(clips, "Crouch_Idle_Loop"), 0f), (Clip(clips, "Crouch_Fwd_Loop"), 1.0f) });
            var crawl = sm.AddState("Crawl");
            crawl.motion = clips.ContainsKey("Crawl_Loop")
                ? Tree(ac, "Crawl", new[] { (Clip(clips, "Crawl_Loop"), 0.5f) })
                : Tree(ac, "Crawl", new[] { (Clip(clips, "Crouch_Idle_Loop"), 0f), (Clip(clips, "Crouch_Fwd_Loop"), 0.6f) });

            // MoveDir (1 forward, -1 backpedal) plays the locomotion cycles in reverse when walking backwards.
            foreach (var st in new[] { loco, crouch, crawl }) { st.speedParameterActive = true; st.speedParameter = "MoveDir"; }
            Stance(sm, loco, 0); Stance(sm, crouch, 1); Stance(sm, crawl, 2);

            // Full-body actions.
            void Action(CharAction a, params string[] names)
            {
                var st = sm.AddState(a.ToString());
                st.motion = Clip(clips, names);
                var t = sm.AddAnyStateTransition(st);
                t.AddCondition(AnimatorConditionMode.Equals, (int)a, "Action");
                t.hasExitTime = false; t.duration = 0.3f; t.canTransitionToSelf = false;
                var back = st.AddTransition(loco);
                back.AddCondition(AnimatorConditionMode.Equals, 0, "Action");
                back.hasExitTime = false; back.duration = 0.35f;
            }
            Action(CharAction.Sit, "Sitting_Idle_Loop", "Sitting_Talking_Loop");
            Action(CharAction.Kneel, "Fixing_Kneeling");
            Action(CharAction.LieDown, "Death01", "Death");
            Action(CharAction.Frozen, "Idle_No_Loop", "Crouch_Idle_Loop");
            Action(CharAction.Talk, "Idle_Talking_Loop");
            Action(CharAction.Phone, "Idle_TalkingPhone_Loop");
            Action(CharAction.Carry, "Walk_Carry_Loop");
            Action(CharAction.CPR, "CPR_Loop", "Fixing_Kneeling");
            Action(CharAction.Interact, "Interact");
            Action(CharAction.Cough, "Cough", "Hit_Chest");
            Action(CharAction.FoldArms, "Idle_FoldArms_Loop");

            // Upper-body overlay with avatar mask.
            var mask = UpperMask();
            ac.AddLayer("Upper");
            var layers = ac.layers;
            var upper = layers[1];
            upper.avatarMask = mask;
            upper.defaultWeight = 1f;
            upper.blendingMode = AnimatorLayerBlendingMode.Override;
            var usm = upper.stateMachine;
            var empty = usm.AddState("Empty");
            usm.defaultState = empty;
            void UpperState(UpperAction u, params string[] names)
            {
                var st = usm.AddState(u.ToString());
                st.motion = Clip(clips, names);
                var t = usm.AddAnyStateTransition(st);
                t.AddCondition(AnimatorConditionMode.Equals, (int)u, "Upper");
                t.hasExitTime = false; t.duration = 0.25f; t.canTransitionToSelf = false;
                var back = st.AddTransition(empty);
                back.AddCondition(AnimatorConditionMode.Equals, 0, "Upper");
                back.hasExitTime = false; back.duration = 0.3f;
            }
            UpperState(UpperAction.AimExtinguisher, "Pistol_Aim_Neutral", "Idle_Torch_Loop");
            UpperState(UpperAction.Carry, "Walk_Carry_Loop");
            UpperState(UpperAction.Cough, "Hit_Chest");
            UpperState(UpperAction.Phone, "Idle_TalkingPhone_Loop");
            UpperState(UpperAction.Point, "Interact");
            ac.layers = layers;
            EditorUtility.SetDirty(ac);
            return ac;
        }

        static void Stance(AnimatorStateMachine sm, AnimatorState st, int stance)
        {
            var t = sm.AddAnyStateTransition(st);
            t.AddCondition(AnimatorConditionMode.Equals, stance, "Stance");
            t.AddCondition(AnimatorConditionMode.Equals, 0, "Action");
            t.hasExitTime = false; t.duration = 0.3f; t.canTransitionToSelf = false;
        }

        static BlendTree Tree(AnimatorController ac, string name, (AnimationClip clip, float threshold)[] motions)
        {
            var bt = new BlendTree { name = name, blendType = BlendTreeType.Simple1D, blendParameter = "Speed", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(bt, ac);
            foreach (var (clip, th) in motions) if (clip != null) bt.AddChild(clip, th);
            return bt;
        }

        static AvatarMask UpperMask()
        {
            string path = AnimDir + "/UpperBody.mask";
            var m = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            if (m == null) { m = new AvatarMask(); AssetDatabase.CreateAsset(m, path); }
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                bool on = part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head || part == AvatarMaskBodyPart.LeftArm ||
                          part == AvatarMaskBodyPart.RightArm || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers;
                m.SetHumanoidBodyPartActive(part, on);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ prefabs

        static GameObject Instantiate(string modelPath, out Animator anim)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            anim = null;
            if (model == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            anim = go.GetComponent<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            if (anim.avatar == null || !anim.avatar.isHuman)
            {
                Object.DestroyImmediate(go);
                Debug.LogWarning("[Characters] not a humanoid: " + modelPath);
                return null;
            }
            // Real-world height (1.62-1.82 m by model).
            var b = RoomKit.Bounds(go);
            float target = modelPath.Contains("Woman") ? 1.66f : 1.78f;
            if (b.size.y > 0.1f) go.transform.localScale = Vector3.one * (target / b.size.y);
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                r.updateWhenOffscreen = false;
                r.skinnedMotionVectors = false;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return go;
        }

        static GameObject BuildNpc(string modelPath, string name, AnimatorController controller)
        {
            var go = Instantiate(modelPath, out var anim);
            if (go == null) return null;
            try
            {
                go.name = "NPC_" + name;
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                var capsule = go.AddComponent<CapsuleCollider>();
                float s = go.transform.localScale.y;
                capsule.height = 1.75f / s; capsule.radius = 0.25f / s; capsule.center = new Vector3(0f, 0.875f / s, 0f);
                var agent = go.AddComponent<NavMeshAgent>();
                agent.radius = 0.28f / s; agent.height = 1.75f / s; agent.baseOffset = 0f;
                agent.enabled = false; // NpcAgent enables it once the person leaves the desk
                go.AddComponent<CharacterAnimator>();
                go.AddComponent<CharacterLife>();
                var npc = go.AddComponent<NpcAgent>();
                EditorKit.SetString(npc, "displayName", name);
                var talk = go.AddComponent<NpcInteraction>();
                EditorKit.SetString(talk, "displayName", "Colleague");
                EditorKit.SetString(talk, "guidedTooltip", "Use: \"Follow me!\"   Secondary: \"Go to the nearest exit!\"");
                EditorKit.SetString(talk, "logCode", "NPC_TALK");
                EditorKit.SetBool(talk, "grabbable", false);
                EditorKit.SetBool(talk, "snapToBrackets", false);
                go.AddComponent<XRSimpleInteractable>();
                go.AddComponent<XRInteractableBridge>();
                FacilityKit.SetLayer(go, "NPC");
                return PrefabUtility.SaveAsPrefabAsset(go, Dir + "/NPC_" + name + ".prefab");
            }
            finally { Object.DestroyImmediate(go); }
        }

        static void BuildPlayerAvatar(AnimatorController controller)
        {
            string model = CharacterModels().FirstOrDefault(p => p.Contains("Man_Casual2")) ?? CharacterModels().FirstOrDefault();
            if (model == null) return;
            var go = Instantiate(model, out var anim);
            if (go == null) return;
            try
            {
                go.name = "Avatar_Player";
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var ca = go.AddComponent<CharacterAnimator>();
                go.AddComponent<CharacterLife>();
                // Animation Rigging: left-hand Two-Bone IK (position only: keeps the clip's hand rotation).
                var rigGo = new GameObject("Rig");
                rigGo.transform.SetParent(go.transform, false);
                var rig = rigGo.AddComponent<Rig>();
                var target = new GameObject("LeftHandTarget").transform;
                target.SetParent(rigGo.transform, false);
                var ikGo = new GameObject("LeftHandIK");
                ikGo.transform.SetParent(rigGo.transform, false);
                var ik = ikGo.AddComponent<TwoBoneIKConstraint>();
                var data = ik.data;
                data.root = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                data.mid = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                data.tip = anim.GetBoneTransform(HumanBodyBones.LeftHand);
                data.target = target;
                data.targetPositionWeight = 1f;
                data.targetRotationWeight = 0f;
                data.hintWeight = 0f;
                ik.data = data;
                ik.weight = 0f;
                var builder = go.AddComponent<RigBuilder>();
                builder.layers.Clear();
                builder.layers.Add(new RigLayer(rig, true));
                var pa = go.AddComponent<PlayerAvatarAnimator>();
                EditorKit.Wire(pa, "character", ca);
                EditorKit.Wire(pa, "leftHandIK", ik);
                EditorKit.Wire(pa, "leftHandTarget", target);
                // Hand mount for third-person holding (right palm).
                var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
                var mount = new GameObject("HandMount").transform;
                mount.SetParent(hand, false);
                mount.localPosition = Vector3.zero;
                mount.rotation = go.transform.rotation;
                FacilityKit.SetLayer(go, "Player");
                PrefabUtility.SaveAsPrefabAsset(go, Dir + "/Avatar_Player.prefab");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
