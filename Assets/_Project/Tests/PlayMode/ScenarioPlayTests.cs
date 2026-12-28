using System.Collections;
using System.IO;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FirstAid;
using Project.FS.Environment;
using Project.FS.Evaluation;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Project.Tests
{
    /// <summary>
    /// End-to-end FS-T2 / FS-T3 / First Aid: runs F1 and FA to completion through the real scenario runner
    /// (actions performed through the same component APIs the player triggers), checks the report, and saves
    /// in-game screenshots including the runtime HUD (Screenshots/Play_*.png).
    /// </summary>
    public class ScenarioPlayTests
    {
        IEnumerator Load(string scenario, TrainingMode mode)
        {
            GameSession.PendingScenario = scenario;
            GameSession.Mode = mode;
            GameSession.PendingDemoTask = null;
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            // Batch mode never presents a camera, so renderer-visibility culling would freeze every skinned
            // character in its last pose (CullUpdateTransforms). Animate all of them for the screenshots.
            foreach (var an in Object.FindObjectsByType<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var sk in Object.FindObjectsByType<SkinnedMeshRenderer>()) sk.updateWhenOffscreen = true;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        static IEnumerator Until(System.Func<bool> c, float seconds)
        {
            float t = 0f;
            while (t < seconds && !c()) { t += Time.deltaTime; yield return null; }
        }

        /// <summary>Renders the main camera + every screen-space canvas (switched to camera space) to a PNG.</summary>
        internal static IEnumerator Shot(string name, Camera camOverride = null)
        {
            yield return null; // (WaitForEndOfFrame never fires in batch mode)
            var cam = camOverride != null ? camOverride : Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
            Assert.IsNotNull(cam, "no camera to capture " + name);
            bool withUi = camOverride == null;
            // The scene renders first; the overlay canvases then render through a separate UI-only camera on
            // top (clear depth), exactly like the on-screen overlay (world objects never cover the HUD).
            var uiGo = new GameObject("~ShotUICam");
            var ui = uiGo.AddComponent<Camera>();
            ui.CopyFrom(cam);
            ui.clearFlags = CameraClearFlags.Depth;
            ui.cullingMask = 1 << 5;
            var uiData = uiGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            uiData.renderPostProcessing = false;
            var canvases = withUi ? Object.FindObjectsByType<Canvas>() : new Canvas[0];
            var changed = new System.Collections.Generic.List<(Canvas c, int layer)>();
            foreach (var c in canvases)
                if (c.renderMode == RenderMode.ScreenSpaceOverlay && c.gameObject.activeInHierarchy)
                {
                    changed.Add((c, c.gameObject.layer));
                    foreach (var t in c.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = ui; c.planeDistance = 1f;
                }
            // World-space panels (VR menus and boards, put on the UI layer) belong to the scene: depth-tested like in
            // the headset, so a hand in front of a board hides it: off the UI layer for both passes (the overlay pass
            // would paste them over everything).
            var worldUi = new System.Collections.Generic.List<(Transform t, int layer)>();
            foreach (var c in Object.FindObjectsByType<Canvas>())
                if (c.renderMode == RenderMode.WorldSpace && c.isRootCanvas && c.gameObject.activeInHierarchy)
                    foreach (var t in c.GetComponentsInChildren<Transform>(true))
                        if (t.gameObject.layer == 5) { worldUi.Add((t, 5)); t.gameObject.layer = 0; }
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(1600, 900, 24);
            var prev = cam.targetTexture;
            int prevMask = cam.cullingMask;
            cam.cullingMask &= ~(1 << 5);
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            cam.cullingMask = prevMask;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            // UI into a transparent texture, then alpha-composited over the scene (as the overlay would be).
            var uiRt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            ui.clearFlags = CameraClearFlags.SolidColor;
            ui.backgroundColor = new Color(0f, 0f, 0f, 0f);
            ui.targetTexture = uiRt;
            ui.Render();
            foreach (var (t, layer) in worldUi) if (t != null) t.gameObject.layer = layer; // (not in the overlay pass either)
            RenderTexture.active = uiRt;
            var uiTex = new Texture2D(1600, 900, TextureFormat.RGBA32, false);
            uiTex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            var a = tex.GetPixels32();
            var b = uiTex.GetPixels32();
            for (int i = 0; i < a.Length; i++)
            {
                int al = b[i].a;
                if (al == 0) continue;
                a[i] = new Color32((byte)((b[i].r * al + a[i].r * (255 - al)) / 255), (byte)((b[i].g * al + a[i].g * (255 - al)) / 255), (byte)((b[i].b * al + a[i].b * (255 - al)) / 255), 255);
            }
            tex.SetPixels32(a);
            tex.Apply();
            Object.Destroy(uiTex);
            RenderTexture.active = null;
            uiRt.Release();
            cam.targetTexture = prev;
            Directory.CreateDirectory("Screenshots");
            File.WriteAllBytes(Path.Combine("Screenshots", "Play_" + name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            foreach (var (c, layer) in changed)
            {
                if (c == null) continue;
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                foreach (var t in c.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            }
            ui.targetTexture = null;
            Object.Destroy(uiGo);
        }

        static void Look(Vector3 from, Vector3 at)
        {
            var pm = PlayerModeController.Instance;
            if (pm == null) return;
            Vector3 d = at - from; d.y = 0f;
            pm.Warp(from, Quaternion.LookRotation(d).eulerAngles.y);
        }

        [UnityTest]
        public IEnumerator F1_OfficeFire_CompletesWithReport()
        {
            yield return Load("F1", TrainingMode.Guided);
            var r = ScenarioRunner.Instance;
            Assert.IsNotNull(r);
            Assert.AreEqual("F1", r.Current.id);
            // The bin must be reachable on foot from the office spawn (desks once blocked the aisles).
            var spawn = BuildingDirectory.Instance.Anchor("Spawn_Office");
            var binGo = GameObject.Find("Fire_F1_WasteBin");
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(binGo.transform.position, out var near, 1.0f, UnityEngine.AI.NavMesh.AllAreas), "no walkable floor within 1 m of the bin");
            var path = new UnityEngine.AI.NavMeshPath();
            UnityEngine.AI.NavMesh.CalculatePath(spawn.position, near.position, UnityEngine.AI.NavMesh.AllAreas, path);
            Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, "the F1 bin must be reachable from the office spawn");
            yield return Shot("F1_Briefing");
            Time.timeScale = 3f;
            yield return Until(() => r.Phase == ScenarioPhase.Running, 15f);
            var fs = FireSystem.Instance;
            var bin = GameObject.Find("Fire_F1_WasteBin").GetComponent<FuelObject>();
            yield return Until(() => fs.Sim.State(bin.FirstNode) == NodeState.Burning, 10f);
            Assert.AreEqual(NodeState.Burning, fs.Sim.State(bin.FirstNode), "bin did not ignite");
            Time.timeScale = 1f;
            Look(new Vector3(15.0f, 0f, 0.6f), bin.transform.position);  // down the south aisle
            yield return new WaitForSeconds(1.2f);
            yield return Shot("F1_Guided_BinFire");
            Time.timeScale = 3f;
            // Alarm (call point), take water extinguisher, knock the fire down (base aim).
            AlarmSystem.Instance.Trigger(AlarmSource.ManualCallPoint, "test");
            DecisionLog.Shared.Add(EquipCodes.CallPoint, "test", DecisionSeverity.Good, "test");
            DecisionLog.Shared.Add("EQUIP_EXT_WATER", "Water extinguisher", DecisionSeverity.Info, "test");
            for (int i = 0; i < 80 && fs.Sim.State(bin.FirstNode) == NodeState.Burning; i++)
            {
                fs.ApplyAgent(bin.FirstNode, ExtinguishingAgent.Water, 0.15f, 1f);
                yield return new WaitForSeconds(0.1f);
            }
            // Bodies must face the way people walk (clips once turned every body 180 deg from its root).
            float t0 = 0f;
            NpcAgent walker = null;
            while (walker == null && t0 < 10f)
            {
                foreach (var a in EvacuationRegistry.All)
                {
                    var ag = a.GetComponent<UnityEngine.AI.NavMeshAgent>();
                    if (ag != null && ag.enabled && ag.velocity.magnitude > 0.8f) { walker = a; break; }
                }
                t0 += Time.deltaTime;
                yield return null;
            }
            Assert.IsNotNull(walker, "nobody started to evacuate");
            yield return new WaitForSeconds(0.5f);
            var wa = walker.GetComponent<CharacterAnimator>().Animator;
            Vector3 shoulders = wa.GetBoneTransform(HumanBodyBones.RightUpperArm).position - wa.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
            Vector3 bodyFwd = Vector3.Cross(shoulders, Vector3.up); bodyFwd.y = 0f;
            Vector3 vel = walker.GetComponent<UnityEngine.AI.NavMeshAgent>().velocity; vel.y = 0f;
            Assert.Greater(Vector3.Dot(bodyFwd.normalized, vel.normalized), 0.3f, walker.name + " walks backwards (body " + bodyFwd + " vs velocity " + vel + ")");
            // Third-person view for the report screenshots.
            var switcher = Object.FindAnyObjectByType<CameraModeSwitcher>();
            switcher.State.Toggle();
            Time.timeScale = 1f;
            yield return new WaitForSeconds(1.0f);
            yield return Shot("F1_ThirdPerson");
            switcher.State.Toggle();
            Time.timeScale = 3f;
            // Guide the colleagues who wait / freeze, then everyone to the assembly point.
            foreach (var a in EvacuationRegistry.All)
                if (a.Personality == NpcPersonality.Guideable || a.Personality == NpcPersonality.Freezer) a.Instruct(null, false);
            var ap = AssemblyPoint.Instance;
            PlayerModeController.Instance.Warp(ap.transform.position + new Vector3(0f, 0f, 2.5f), 180f);
            yield return Until(() => r.Ended, 150f);
            Time.timeScale = 1f;
            var who = new System.Text.StringBuilder();
            foreach (var a in EvacuationRegistry.All)
                who.Append(" | ").Append(a.name).Append(' ').Append(a.State).Append(a.IsOutside ? " outside " : " inside ").Append(a.transform.position.ToString("F1"))
                   .Append(a.Seating != null && a.Seating.IsSeated ? " seated" : a.Seating != null && a.Seating.Busy ? " standing-up" : "");
            Assert.AreEqual(ScenarioPhase.Completed, r.Phase, "F1 not completed: " + r.StopReason + " step " + r.CurrentStep + who);
            yield return new WaitForSeconds(0.5f);
            var ev = EvaluationController.Instance;
            Assert.IsNotNull(ev.LastReport, "no report");
            StringAssert.IsMatch("^[A-F]$", ev.LastReport.grade);
            Assert.IsTrue(File.Exists(ev.LastExportPath), "report not exported");
            // Report buttons must be clickable: an EventSystem, and gameplay input released (no cursor re-lock).
            Assert.IsNotNull(UnityEngine.EventSystems.EventSystem.current, "report buttons need an EventSystem");
            foreach (var di in Object.FindObjectsByType<DesktopInput>()) Assert.IsFalse(di.GameplayEnabled, "gameplay input must be off on the report");
            Look(ap.transform.position + new Vector3(0f, 0f, 6f), ap.transform.position);
            yield return Shot("F1_Report");
        }

        [UnityTest]
        public IEnumerator FA_FirstAid_CompletesWithHandover()
        {
            yield return Load("FA", TrainingMode.Guided);
            var r = ScenarioRunner.Instance;
            Time.timeScale = 3f;
            yield return Until(() => r.Phase == ScenarioPhase.Running, 15f);
            var fa = FirstAidDirector.Instance;
            Assert.IsNotNull(fa);
            Assert.IsNotNull(fa.BurnVictim, "burn victim not set up");
            Assert.IsNotNull(fa.SmokeVictim, "smoke victim not set up");
            Time.timeScale = 1f;
            var ines = fa.SmokeVictim;
            var mehdi = fa.BurnVictim;
            var inesAnim = ines.GetComponentInParent<CharacterAnimator>();
            Assert.AreEqual(CharAction.LieDown, inesAnim.Action, "unconscious victim must lie down");
            Assert.Greater((ines.transform.position - AssemblyPoint.Instance.transform.position).magnitude, AssemblyPoint.Instance.radius + 1f, "first-aid point must be away from the crowd");
            // Both victims in frame (Ines lying, Mehdi sitting), seen from the south-east of the first-aid point.
            Vector3 mid = (ines.transform.position + mehdi.transform.position) * 0.5f;
            Look(mid + new Vector3(4f, 0f, -4f), mid);
            yield return new WaitForSeconds(2f);
            var hips = inesAnim.Animator.GetBoneTransform(HumanBodyBones.Hips);
            Assert.Less(hips.position.y - ines.transform.position.y, 0.45f, "unconscious victim's body must be on the ground");
            ines.Perform(FirstAidAction.CheckResponse);
            yield return Shot("FA_Victims");
            Time.timeScale = 4f;
            DecisionLog.Shared.Add(EquipCodes.GlovesOn, "Gloves", DecisionSeverity.Good, "test");
            ines.Perform(FirstAidAction.CheckBreathing);
            yield return Until(() => ines.BreathingChecked, 20f);
            var call = EmergencyCall.Instance;
            call.Dial("198");
            for (int i = 0; i < 6; i++) call.Give((EmergencyCall.Item)i);
            call.HangUp();
            ines.Perform(FirstAidAction.RecoveryPosition);
            mehdi.Perform(FirstAidAction.AssessBurn);
            mehdi.Perform(FirstAidAction.CoolBurn);
            Assert.IsTrue(mehdi.Cooling, "cooling did not start (water source in reach?)");
            yield return Until(() => mehdi.Vitals.CoolingComplete, 120f);
            Assert.IsTrue(mehdi.Vitals.CoolingComplete);
            mehdi.Perform(FirstAidAction.CoverBurn);
            mehdi.Perform(FirstAidAction.KeepWarm);
            yield return Until(() => Ambulance.Instance.Arrived, 90f);
            Assert.IsTrue(Ambulance.Instance.Arrived, "ambulance did not arrive");
            Time.timeScale = 1f;
            Look(Ambulance.Instance.transform.position + new Vector3(-7f, 0f, 3f), Ambulance.Instance.transform.position);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("FA_Ambulance");
            // On its wheels: the lowest point of the model against the ground under it.
            var amb = Ambulance.Instance.transform;
            float low = float.MaxValue, ground = float.MinValue;
            foreach (var mr in amb.GetComponentsInChildren<MeshRenderer>())
            {
                if (mr.GetComponent<TMPro.TMP_Text>() != null) continue;
                low = Mathf.Min(low, mr.bounds.min.y);
                Debug.Log("[AMB] " + mr.name + " " + mr.bounds.min.ToString("F2") + " " + mr.bounds.max.ToString("F2"));
            }
            foreach (var hit in Physics.RaycastAll(amb.position + Vector3.up * 6f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                Debug.Log("[AMB] under it " + hit.collider.name + " " + hit.point.y.ToString("F3"));
                if (!hit.collider.transform.IsChildOf(amb)) ground = Mathf.Max(ground, hit.point.y);
            }
            Look(amb.position + new Vector3(0f, 0f, 9f), amb.position);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("FA_Ambulance_Side");
            Assert.AreEqual(ground, low, 0.06f, "the ambulance does not stand on the ground");
            Ambulance.Instance.HandOver(4, mehdi.Summary() + " | " + ines.Summary());
            yield return Until(() => r.Ended, 10f);
            Assert.AreEqual(ScenarioPhase.Completed, r.Phase, "FA not completed: " + r.StopReason + " step " + r.CurrentStep);
            yield return new WaitForSeconds(0.5f);
            Assert.IsNotNull(EvaluationController.Instance.LastReport);
            Assert.AreNotEqual("F", EvaluationController.Instance.LastReport.grade, "a correct first-aid run must not fail");
            yield return Shot("FA_Report");
        }
    }
}
