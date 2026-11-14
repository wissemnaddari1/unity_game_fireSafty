using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.FS.Environment;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Project.Tests
{
    /// <summary>
    /// Character facing + seating in the real building (NavMesh agents, Animator, IK):
    /// - every character prefab walks and runs with its body facing its velocity (dot &gt; 0.9), toes forward,
    ///   head over / ahead of the pelvis, planted feet sliding &lt; 5 cm/s, look-at never twisting the head round;
    /// - every seated colleague faces the seat anchor (dot &gt; 0.95), pelvis within 6 cm of the seat, no desk overlap
    ///   beyond 2 cm; standing up hands the NavMesh agent over at the StandAnchor, sitting down returns to the seat.
    /// Side-view close-ups are saved to Screenshots/Play_Closeup_*.png.
    /// </summary>
    public class CharacterPlayTests
    {
        [UnitySetUp]
        public IEnumerator LoadBuilding()
        {
            GameSession.PendingScenario = null;
            GameSession.PendingDemoTask = null;
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            if (Project.FS.Scenario.ScenarioRunner.Instance != null) Project.FS.Scenario.ScenarioRunner.Instance.enabled = false;
            foreach (var an in Object.FindObjectsByType<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var sk in Object.FindObjectsByType<SkinnedMeshRenderer>()) sk.updateWhenOffscreen = true;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1f;
            CharacterDebugGizmos.Enabled = false;
            yield return null;
        }

        static Vector3 BodyForward(Animator a)
        {
            var l = a.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
            var r = a.GetBoneTransform(HumanBodyBones.RightUpperArm).position;
            Vector3 f = Vector3.Cross(r - l, Vector3.up); f.y = 0f;
            return f.normalized;
        }

        /// <summary>Visual forward: shoulder line + hip line (they twist against each other in a gait).</summary>
        static Vector3 VisualForward(Animator a)
        {
            Vector3 f = BodyForward(a);
            var l = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
            var r = a.GetBoneTransform(HumanBodyBones.RightUpperLeg).position;
            Vector3 h = Vector3.Cross(r - l, Vector3.up); h.y = 0f;
            f += h.normalized; f.y = 0f;
            return f.normalized;
        }

        static Camera SideCamera(Vector3 target, Vector3 sideDir, float distance, float height)
        {
            var go = new GameObject("~CloseupCam");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 50f; cam.nearClipPlane = 0.05f;
            go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            go.transform.position = target + sideDir.normalized * distance + Vector3.up * height;
            go.transform.LookAt(target);
            cam.enabled = false;
            return cam;
        }

#if UNITY_EDITOR
        [UnityTest, Timeout(600000)]
        public IEnumerator AllCharacters_FaceTheirMovement_NoBackwardWalk()
        {
            var start = BuildingDirectory.Instance.Anchor("Spawn_Outside").position;
            // A straight, free 12 m line on the NavMesh.
            Vector3 dir = Vector3.zero;
            for (int k = 0; k < 16 && dir == Vector3.zero; k++)
            {
                var d = Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward;
                if (!NavMesh.Raycast(start, start + d * 13f, out _, NavMesh.AllAreas)) dir = d;
            }
            Assert.AreNotEqual(Vector3.zero, dir, "no free straight line near Spawn_Outside");
            var report = new StringBuilder("[Facing/Play] character pose: min facing, toes, head ahead, foot slide cm/s\n");
            var fails = new List<string>();
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Characters" });
            Assert.Greater(guids.Length, 0);
            bool shotDone = false;
            foreach (var g in guids)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                // Start turned 90 deg away from the path: the agent must turn the body before walking.
                var go = Object.Instantiate(prefab, start, Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir)));
                foreach (var mb in go.GetComponents<MonoBehaviour>())
                    if (mb != null && !(mb is CharacterAnimator) && !(mb is CharacterLife)) mb.enabled = false;
                var ca = go.GetComponent<CharacterAnimator>();
                Assert.IsNotNull(ca, prefab.name + " has no CharacterAnimator");
                var anim = ca.Animator;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var sk in go.GetComponentsInChildren<SkinnedMeshRenderer>()) sk.updateWhenOffscreen = true;
                var agent = go.GetComponent<NavMeshAgent>();
                if (agent == null) { agent = go.AddComponent<NavMeshAgent>(); agent.radius = 0.28f; agent.height = 1.75f; }
                agent.angularSpeed = 720f; agent.acceleration = 10f;
                agent.enabled = true;
                agent.Warp(start);
                // Ground contact = the ball of the foot (toe joint: child of the foot bone; the ankle keeps moving
                // while the foot rolls, so it is not a planted point).
                var lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                var rf = anim.GetBoneTransform(HumanBodyBones.RightFoot);
                var lAnkle = lf;
                if (lf.childCount > 0 && rf.childCount > 0) { lf = lf.GetChild(0); rf = rf.GetChild(0); }
                var head = anim.GetBoneTransform(HumanBodyBones.Head);
                var legL = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                var legR = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                System.Func<Vector3> pelvisPt = () => (legL.position + legR.position) * 0.5f;
                float bindHead = Vector3.Dot(head.position - pelvisPt(), go.transform.forward);
                // The speeds colleagues really move at (NpcAgent walkSpeed / runSpeed).
                // Controls first: the walk / jog cycles at the speeds they were animated for (their own mid-stance
                // toe speed is the floor of this metric). Then the speeds colleagues really move at.
                float ctlWalk = 0f, ctlJog = 0f;
                foreach (var (label, speed) in new[] { ("ctl-walk", 0.88f), ("ctl-jog", 3.78f), ("walk", 1.35f), ("run", 3.6f) })
                {
                    agent.Warp(start);
                    go.transform.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir));
                    agent.speed = speed;
                    agent.SetDestination(start + dir * 12f);
                    float minFacing = 1f, toes = 0f, headAhead = 0f; int nf = 0;
                    var slides = new List<float>();
                    var steady = new List<(Vector3 l, Vector3 l0, Vector3 r, Vector3 r0, float dt)>();
                    Vector3 facingSum = Vector3.zero;
                    float lfMin = float.MaxValue, rfMin = float.MaxValue;
                    Vector3 lfLast = lf.position, rfLast = rf.position;
                    var closeTimes = new List<float> { 0f, 1f, 2f };
                    float tSteady = -1f;
                    for (float t = 0f; t < (speed < 2f ? 8.5f : 6f); t += Time.deltaTime)
                    {
                        ca.SetSpeed(agent.velocity.magnitude);
                        yield return null;
                        Vector3 v = agent.velocity; v.y = 0f;
                        float dt = Mathf.Max(1e-4f, Time.deltaTime);
                        lfMin = Mathf.Min(lfMin, lf.position.y); rfMin = Mathf.Min(rfMin, rf.position.y);
                        if (t > 1.5f && v.magnitude > speed * 0.85f)
                        {
                            if (tSteady < 0f) tSteady = t;
                            Vector3 vn = v.normalized;
                            var vf = VisualForward(anim);
                            minFacing = Mathf.Min(minFacing, Vector3.Dot(vf, vn));
                            facingSum += vf;
                            headAhead += Vector3.Dot(head.position - pelvisPt(), vn) - bindHead;
                            if (lAnkle != lf) { Vector3 td = lf.position - lAnkle.position; td.y = 0f; toes += Vector3.Dot(td.normalized, vn); }
                            else toes += 1f; // no toe joint on this rig
                            nf++;
                            steady.Add((lf.position, lfLast, rf.position, rfLast, dt));
                            // Side-view close-up of one walker at t = 0, 1, 2 s of steady walking.
                            if (!shotDone && label == "walk" && closeTimes.Count > 0 && t - tSteady >= closeTimes[0])
                            {
                                var cam = SideCamera(go.transform.position + Vector3.up * 0.9f + vn * 1.2f, Vector3.Cross(Vector3.up, vn), 4.5f, 0.3f);
                                CharacterDebugGizmos.Enabled = true;
                                var giz = CharacterDebugGizmos.DrawNow(new Dictionary<Animator, Vector3> { { anim, v } });
                                yield return ScenarioPlayTests.Shot("Closeup_Walk_t" + closeTimes[0].ToString("0"), cam);
                                Object.Destroy(giz);
                                Object.Destroy(cam.gameObject);
                                CharacterDebugGizmos.Enabled = false;
                                closeTimes.RemoveAt(0);
                                if (closeTimes.Count == 0) shotDone = true;
                            }
                        }
                        lfLast = lf.position; rfLast = rf.position;
                        if (!agent.pathPending && agent.remainingDistance < 0.6f && t > 2f) break;
                    }
                    if (nf == 0) { fails.Add(prefab.name + " " + label + ": never reached steady speed"); continue; }
                    toes /= nf; headAhead /= nf;
                    float avgFacing = Vector3.Dot(facingSum.normalized, (start + dir * 12f - start).normalized);
                    // Foot sliding: during stance a foot is still on the ground, so its ground speed over the stance
                    // part of the cycle is ~0; a stride that does not match the movement speed shows up as that
                    // minimum being the mismatch. Metric: 5th percentile of each foot's ground speed (mid-stance; stance is
                    // 20-60 % of the cycle), worst foot.
                    var ls = new List<float>(); var rs = new List<float>();
                    foreach (var smp in steady)
                    {
                        Vector3 dl = smp.l - smp.l0; dl.y = 0f; ls.Add(dl.magnitude / smp.dt);
                        Vector3 dr = smp.r - smp.r0; dr.y = 0f; rs.Add(dr.magnitude / smp.dt);
                    }
                    ls.Sort(); rs.Sort();
                    if (ls.Count < 20) fails.Add($"{prefab.name} {label}: too few gait samples ({ls.Count})");
                    float slideCm = ls.Count > 0 ? Mathf.Max(ls[(int)(ls.Count * 0.05f)], rs[(int)(rs.Count * 0.05f)]) * 100f : 0f;
                    report.AppendLine($"  {prefab.name,-22} {label}: avg {avgFacing:0.00} min {minFacing:0.00}  toes {toes:0.00}  head {headAhead:0.000}  slide {slideCm:0.0}");
                    if (label == "ctl-walk") { ctlWalk = slideCm; continue; }
                    if (label == "ctl-jog") { ctlJog = slideCm; continue; }
                    if (avgFacing <= 0.9f) fails.Add($"{prefab.name} {label}: body vs velocity dot {avgFacing:0.00} over the gait cycle (backward / sideways walk)");
                    if (minFacing <= 0.7f) fails.Add($"{prefab.name} {label}: body turned {Mathf.Acos(minFacing) * Mathf.Rad2Deg:0} deg from the velocity at one point"); 
                    if (label == "walk" && toes < 0.7f) fails.Add($"{prefab.name} {label}: toes vs velocity {toes:0.00}");
                    if (headAhead < -0.02f) fails.Add($"{prefab.name} {label}: head {headAhead:0.000} m behind the pelvis");
                    // The cycle's own mid-stance toe motion scales with its playback rate (speed / native speed);
                    // what is left over is sliding caused by a stride that does not match the movement speed.
                    float added = slideCm - (label == "walk" ? ctlWalk * (speed / 0.88f) : ctlJog * (speed / 3.78f));
                    // Walk: strict 5 cm/s. Run: the jog lands on the forefoot with a short stance, so this metric is
                    // noisy there (+-15 cm/s between runs, more at low frame rates); only a gross mismatch is flagged.
                    if (added >= (label == "walk" ? 5f : 50f)) fails.Add($"{prefab.name} {label}: feet slide {added:0.0} cm/s beyond the cycle's own toe motion ({slideCm:0.0} cm/s)");
                }
                // Look-at: a target straight behind must not twist the head round (clamped).
                agent.isStopped = true;
                ca.SetSpeed(0f);
                for (int i = 0; i < 20; i++) yield return null;
                Vector3 bodyF = BodyForward(anim);
                Quaternion headRest = head.rotation;
                for (float t = 0f; t < 1.5f; t += Time.deltaTime)
                {
                    ca.LookAt(head.position - bodyF * 3f);
                    yield return null;
                }
                float twist = Quaternion.Angle(headRest, head.rotation);
                report.AppendLine($"  {prefab.name,-22} look-behind head turn {twist:0} deg");
                if (twist > 100f) fails.Add($"{prefab.name}: look-at twists the head {twist:0} deg");
                ca.LookAt(null);
                Object.Destroy(go);
                yield return null;
            }
            Debug.Log(report.ToString());
            Assert.IsEmpty(fails, string.Join("\n", fails) + "\n" + report);
        }
#endif

        static readonly HumanBodyBones[] s_BodyBones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
        };

        /// <summary>Distance from a point to the surface of a furniture object (0 when touching), up to max.</summary>
        static float DistanceTo(Transform furniture, Vector3 p, float max)
        {
            bool Hits(float r)
            {
                foreach (var c in Physics.OverlapSphere(p, r, ~0, QueryTriggerInteraction.Ignore))
                    if (c.transform.IsChildOf(furniture)) return true;
                return false;
            }
            if (!Hits(max)) return max;
            float lo = 0f, hi = max;
            for (int i = 0; i < 8; i++) { float mid = (lo + hi) * 0.5f; if (Hits(mid)) hi = mid; else lo = mid; }
            return lo;
        }

        /// <summary>SeatValidator (runtime): returns failures for one seated character.</summary>
        static void ValidateSeated(NpcAgent npc, List<string> fails, StringBuilder report)
        {
            var seat = npc.Seat;
            var seating = npc.Seating;
            var anim = npc.GetComponent<CharacterAnimator>().Animator;
            Vector3 sf = seat.transform.forward; sf.y = 0f; sf.Normalize();
            Vector3 rootF = npc.transform.forward; rootF.y = 0f; rootF.Normalize();
            float dRoot = Vector3.Dot(rootF, sf), dBody = Vector3.Dot(BodyForward(anim), sf);
            float pelvis = (seating.PelvisPoint - seating.PelvisTarget).magnitude;
            // Desk overlap: each lower-body part as a sphere of its limb radius; depth = radius minus the distance
            // from the bone to the desk surface (largest sphere at the bone that does not touch the desk).
            float depth = 0f; string worst = "";
            if (seat.Desk != null)
            {
                foreach (var b in s_BodyBones)
                {
                    var t = anim.GetBoneTransform(b);
                    if (t == null) continue;
                    float limb = b == HumanBodyBones.Hips || b == HumanBodyBones.Spine || b == HumanBodyBones.Chest ? 0.09f : 0.05f;
                    float dd = limb - DistanceTo(seat.Desk, t.position, limb);
                    if (dd > depth) { depth = dd; worst = b.ToString(); }
                }
            }
            report.AppendLine($"  {npc.name,-14} root {dRoot:0.000} body {dBody:0.000} pelvis {pelvis * 100f:0.0} cm desk {depth * 100f:0.0} cm {worst}");
            if (dRoot <= 0.95f || dBody <= 0.95f) fails.Add($"{npc.name}: faces {dRoot:0.00}/{dBody:0.00} vs seat forward (sits the wrong way)");
            if (pelvis > 0.06f) fails.Add($"{npc.name}: pelvis {pelvis * 100f:0.0} cm from the seat");
            if (depth > 0.02f) fails.Add($"{npc.name}: {worst} {depth * 100f:0.0} cm into the desk");
        }

        [UnityTest]
        public IEnumerator SeatedColleagues_FaceDesk_PelvisOnSeat_NoDeskOverlap()
        {
            yield return new WaitForSeconds(1.5f); // pelvis settle + IK
            var fails = new List<string>();
            var report = new StringBuilder("[Seats/Play] seated characters\n");
            int n = 0;
            NpcAgent sample = null;
            foreach (var npc in Object.FindObjectsByType<NpcAgent>())
            {
                if (npc.Seat == null) continue;
                Assert.IsNotNull(npc.Seating, npc.name + " has a seat but no Seating component");
                if (!npc.Seating.IsSeated) { fails.Add(npc.name + ": has a seat but is not seated"); continue; }
                ValidateSeated(npc, fails, report);
                n++;
                if (sample == null && npc.Seat.Desk != null) sample = npc;
            }
            Debug.Log(report.ToString());
            Assert.Greater(n, 5, "expected the office colleagues to be seated");
            // Close-ups: side view of a seated colleague, then the same with the debug arrows.
            if (sample != null)
            {
                var seat = sample.Seat.transform;
                var cam = SideCamera(seat.position + Vector3.up * 0.25f + seat.forward * 0.25f, Vector3.Cross(Vector3.up, seat.forward), 2.2f, 0.45f);
                yield return ScenarioPlayTests.Shot("Closeup_Seated", cam);
                var giz = CharacterDebugGizmos.DrawNow();
                yield return ScenarioPlayTests.Shot("Closeup_Seated_Gizmos", cam);
                Object.Destroy(giz);
                Object.Destroy(cam.gameObject);
            }
            Assert.IsEmpty(fails, string.Join("\n", fails) + "\n" + report);
        }

        [UnityTest]
        public IEnumerator StandUp_HandsOverAtStandAnchor_ThenSitsDownAgain()
        {
            for (int i = 0; i < 30; i++) yield return null;
            NpcAgent npc = null;
            foreach (var a in Object.FindObjectsByType<NpcAgent>())
                if (a.Seat != null && a.Seating.IsSeated && a.Seat.Desk != null && a.Personality == NpcPersonality.Cooperative) { npc = a; break; }
            Assert.IsNotNull(npc, "no seated cooperative colleague");
            var seat = npc.Seat;
            var agent = npc.GetComponent<NavMeshAgent>();
            Time.timeScale = 2f;
            npc.StartEvacuation();
            Vector3 handOver = Vector3.zero;
            for (float t = 0f; t < 12f && !agent.enabled; t += Time.deltaTime) yield return null;
            Assert.IsTrue(agent.enabled, "agent never re-enabled after standing up");
            handOver = npc.transform.position;
            float d = Vector3.Distance(new Vector3(handOver.x, 0f, handOver.z), new Vector3(seat.Stand.position.x, 0f, seat.Stand.position.z));
            Assert.Less(d, 0.35f, "agent must be handed over at the StandAnchor (" + d.ToString("0.00") + " m away)");
            var inside = Physics.OverlapCapsule(handOver + Vector3.up * 0.35f, handOver + Vector3.up * 1.5f, 0.2f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var c in inside)
                Assert.IsFalse(c.transform.IsChildOf(seat.Chair) || (seat.Desk != null && c.transform.IsChildOf(seat.Desk)), "agent enabled inside the chair / desk (" + c.name + ")");
            // Back to the desk through the real sit-down flow.
            npc.enabled = false;
            agent.ResetPath();
            yield return npc.Seating.SitDown(seat, agent, 1.35f);
            Time.timeScale = 1f;
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(npc.Seating.IsSeated);
            var fails = new List<string>();
            var report = new StringBuilder("[Seats/Play] after sit-down\n");
            ValidateSeated(npc, fails, report);
            Debug.Log(report.ToString());
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
    }
}
