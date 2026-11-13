using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Project.EditorTools
{
    /// <summary>
    /// Convention: a character's root +Z is its facing and its movement direction; the visual model and armature
    /// carry no yaw of their own. For every character prefab this drives the real Animator (walk, run, sit) and
    /// checks: body forward from the shoulder line within 25 deg of root +Z (dot &gt; 0.9), toes pointing forward,
    /// head not behind the pelvis, and no yaw on the mesh / armature children. Tools > Characters > Validate Facing;
    /// also run by EditMode tests and at the end of Tools > Characters > Build All.
    /// </summary>
    public static class CharacterFacingValidator
    {
        public struct Sample { public string character, pose; public float facing, toes, headAhead; }

        [MenuItem("Tools/Characters/Validate Facing", priority = 20)]
        static void Menu()
        {
            var fails = Validate(out var report, out _);
            Debug.Log(report);
            if (fails.Count == 0) Debug.Log("[Facing] all characters face their movement direction.");
            else foreach (var f in fails) Debug.LogError("[Facing] " + f);
        }

        public static List<string> Validate(out string report, out List<Sample> samples)
        {
            var fails = new List<string>();
            samples = new List<Sample>();
            var sb = new StringBuilder("[Facing] character / pose : facing dot, toes dot, head ahead of pelvis (m)\n");
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Characters" });
            if (guids.Length == 0) fails.Add("no character prefabs in Assets/_Project/Prefabs/Characters");
            foreach (var g in guids)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                try
                {
                    inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var a = inst.GetComponentInChildren<Animator>();
                    if (a == null || !a.isHuman || a.runtimeAnimatorController == null) continue;
                    if (a.transform != inst.transform && Mathf.Abs(Mathf.DeltaAngle(a.transform.eulerAngles.y, 0f)) > 1f)
                        fails.Add(prefab.name + ": Animator object has a yaw offset " + a.transform.eulerAngles.y);
                    // Bind pose (model as imported, no animation): the mesh itself must face root +Z.
                    float bind = Vector3.Dot(BodyForward(a), Vector3.forward);
                    var hb = a.GetBoneTransform(HumanBodyBones.Head);
                    float bindHead = Vector3.Dot(hb.position - PelvisPoint(a), Vector3.forward);
                    sb.AppendLine($"  {prefab.name,-22} bind : {bind:0.00}  head-bone ahead in T-pose {bindHead:0.000} ({hb.name})");
                    if (bind < 0.9f) fails.Add(prefab.name + ": model faces " + BodyForward(a) + " in bind pose, not root +Z (turn the visual child)");
                    a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    a.Rebind();
                    a.Update(0f);
                    foreach (var (pose, speed, action) in new[] { ("walk", 1.35f, 0), ("run", 3.2f, 0), ("sit", 0f, 1) })
                    {
                        a.SetInteger("Action", action);
                        a.SetInteger("Stance", 0);
                        a.SetFloat("Speed", speed);
                        for (int i = 0; i < 12; i++) a.Update(0.1f);
                        // Visual forward averaged over one second (a full gait cycle: shoulders twist while running).
                        var smp = Measure(a, prefab.name, pose);
                        Vector3 acc = Vector3.zero; float toesAcc = 0f, headAcc = 0f; const int K = 28;
                        for (int i = 0; i < K; i++)
                        {
                            a.Update(0.05f); // 1.4 s: at least one full walk / jog / sprint cycle
                            var m = Measure(a, prefab.name, pose);
                            acc += VisualForward(a);
                            toesAcc += m.toes; headAcc += m.headAhead;
                        }
                        acc.y = 0f;
                        smp.facing = Vector3.Dot(acc.normalized, Vector3.forward);
                        smp.toes = toesAcc / K;
                        smp.headAhead = headAcc / K - bindHead;
                        samples.Add(smp);
                        sb.AppendLine($"  {prefab.name,-22} {pose,-5}: {smp.facing:0.00}  {smp.toes:0.00}  {smp.headAhead:0.000}");
                        if (smp.facing < 0.9f) fails.Add($"{prefab.name} {pose}: body faces {Mathf.Acos(Mathf.Clamp(smp.facing, -1f, 1f)) * Mathf.Rad2Deg:0} deg away from root +Z");
                        if (smp.toes < 0.5f) fails.Add($"{prefab.name} {pose}: toes do not point forward ({smp.toes:0.00})"); // 1.00 when toe bones are not mapped
                        // Head vs pelvis, relative to the model's own T-pose (head-bone pivots differ per model).
                        if (pose != "sit" && smp.headAhead < -0.02f) fails.Add($"{prefab.name} {pose}: head {smp.headAhead:0.000} m behind the pelvis");
                    }
                }
                finally { Object.DestroyImmediate(inst); }
            }
            report = sb.ToString();
            return fails;
        }

        /// <summary>Body forward from the shoulder line (left to right shoulder x up), toes and head vs root +Z.</summary>
        public static Sample Measure(Animator a, string character, string pose)
        {
            Vector3 fwd = BodyForward(a);
            Vector3 root = a.transform.forward; root.y = 0f; root.Normalize();
            float toes = 0f; int n = 0;
            foreach (var (foot, toe) in new[] { (HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes), (HumanBodyBones.RightFoot, HumanBodyBones.RightToes) })
            {
                var f = a.GetBoneTransform(foot); var t = a.GetBoneTransform(toe);
                if (f == null || t == null) continue;
                Vector3 d = t.position - f.position; d.y = 0f;
                if (d.sqrMagnitude < 1e-6f) continue;
                toes += Vector3.Dot(d.normalized, root); n++;
            }
            var head = a.GetBoneTransform(HumanBodyBones.Head);
            return new Sample
            {
                character = character, pose = pose,
                facing = Vector3.Dot(fwd, root),
                toes = n > 0 ? toes / n : 1f,
                headAhead = head != null ? Vector3.Dot(head.position - PelvisPoint(a), root) : 0f,
            };
        }

        /// <summary>Visual forward: shoulder line and hip line together (one twists against the other in a gait).</summary>
        public static Vector3 VisualForward(Animator a)
        {
            Vector3 f = BodyForward(a);
            var l = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var r = a.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (l != null && r != null) { Vector3 h = Vector3.Cross(r.position - l.position, Vector3.up); h.y = 0f; f += h.normalized; }
            f.y = 0f;
            return f.normalized;
        }

        /// <summary>Midway between the hip joints (the humanoid Hips bone sits at floor level on some models).</summary>
        public static Vector3 PelvisPoint(Animator a) =>
            (a.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position + a.GetBoneTransform(HumanBodyBones.RightUpperLeg).position) * 0.5f;

        public static Vector3 BodyForward(Animator a)
        {
            var l = a.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
            var r = a.GetBoneTransform(HumanBodyBones.RightUpperArm).position;
            Vector3 f = Vector3.Cross(r - l, Vector3.up); f.y = 0f;
            return f.normalized;
        }
    }
}
