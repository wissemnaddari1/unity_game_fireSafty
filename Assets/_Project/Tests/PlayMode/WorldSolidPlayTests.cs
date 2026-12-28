using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Project.AI;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Project.Tests
{
    /// <summary>
    /// The building is solid: nobody walks through furniture, doors open when asked (and only then), and the debris comes
    /// down in a run played like at the desk: simulator, no step done.
    /// </summary>
    public class WorldSolidPlayTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_kb != null) Keys();
            if (_simulator) { InputSystem.settings.editorInputBehaviorInPlayMode = _ed; InputSystem.settings.backgroundBehavior = _bg; _simulator = false; }
            VRTestRig.Cleanup();
            yield return null;
        }

        static string PathOf(Transform t) { string s = t.name; while (t.parent != null && t.parent.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }

        static List<Collider> Furniture()
        {
            var list = new List<Collider>();
            foreach (var c in Object.FindObjectsByType<Collider>())
            {
                if (c.isTrigger || !c.enabled || c is CharacterController) continue;
                if (c.attachedRigidbody != null || c.GetComponentInParent<InteractableBehaviour>() != null || c.GetComponentInParent<NpcAgent>() != null) continue;
                if (VRTestRig.Body != null && c.transform.IsChildOf(VRTestRig.Body.transform)) continue;
                var b = c.bounds;
                if (b.max.y < 0.45f || b.max.y > 2.3f || b.min.y > 0.9f || b.size.x > 4f || b.size.z > 4f || Mathf.Min(b.size.x, b.size.z) < 0.25f) continue;
                list.Add(c);
            }
            return list;
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator Player_IsStoppedByEveryPieceOfFurniture()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Guided);
            yield return VRTestRig.Wait(0.5f);
            var body = VRTestRig.Body; body.Simulate = false;
            var bad = new StringBuilder(); int tried = 0;
            foreach (var c in Furniture())
            {
                if (c.name.StartsWith("Step_")) continue; // stairs
                var b = c.bounds;
                foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                {
                    float ext = Mathf.Abs(dir.x) > 0 ? b.extents.x : b.extents.z;
                    Vector3 start = new Vector3(b.center.x, 0f, b.center.z) - dir * (ext + 0.55f);
                    if (Physics.CheckCapsule(start + Vector3.up * 0.5f, start + Vector3.up * 1.6f, 0.2f, body.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(start + Vector3.up, Vector3.down, 1.3f)) continue;
                    VRTestRig.SetHead(new Vector3(0f, 1.65f, 0f), Vector3.zero);
                    body.WarpHeadTo(start, Quaternion.LookRotation(dir).eulerAngles.y);
                    tried++;
                    float inside = 0f;
                    for (int i = 0; i < 80; i++)
                    {
                        VRTestRig.Head.localPosition += Vector3.forward * 0.025f;
                        Physics.SyncTransforms();
                        body.Step(0.0167f);
                        Vector3 p = body.BodyAnchor.position;
                        if (c.Raycast(new Ray(new Vector3(p.x, 3f, p.z), Vector3.down), out _, 4f)) inside += 0.025f;
                    }
                    if (inside > 0.05f) bad.Append("\n").Append(PathOf(c.transform)).Append(" at ").Append(b.center.ToString("F1")).Append(" towards ").Append(dir.ToString("F0")).Append(": ").Append(inside.ToString("F2")).Append(" m");
                }
                yield return null;
            }
            Assert.Greater(tried, 150, "furniture not found");
            Assert.IsEmpty(bad.ToString(), "the player walks through:" + bad);
        }

        /// <summary>A whole evacuation, watched frame by frame.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator Colleagues_WalkRoundFurniture_AndOpenOnlyTheDoorsOnTheirWay()
        {
            yield return VRTestRig.Load("F1", TrainingMode.Guided);
            var furn = new HashSet<Collider>(Furniture());
            yield return VRTestRig.Until(() => ScenarioRunner.Instance.Phase == ScenarioPhase.Running, 15f);
            VRTestRig.Body.WarpHeadTo(AssemblyPoint.Instance.transform.position + new Vector3(0f, 0f, 2.5f), 180f);
            AlarmSystem.Instance.Trigger(AlarmSource.ManualCallPoint, "test");
            var secs = new Dictionary<string, float>(); var where = new Dictionary<string, string>();
            var doors = Object.FindObjectsByType<FireDoor>();
            var open = new bool[doors.Length]; var opened = new int[doors.Length]; var used = new int[doors.Length];
            for (int i = 0; i < doors.Length; i++) open[i] = doors[i].IsOpen;
            var was = new Dictionary<NpcAgent, Vector3>();
            Time.timeScale = 2f;
            float t = 0f; bool told = false;
            while (t < 60f)
            {
                t += Time.deltaTime;
                if (t > 6f && !told) { told = true; foreach (var a in EvacuationRegistry.All) if (a.Personality == NpcPersonality.Guideable || a.Personality == NpcPersonality.Freezer) a.Instruct(null, false); }
                foreach (var a in EvacuationRegistry.All)
                {
                    Vector3 p = a.transform.position;
                    if (was.TryGetValue(a, out var q)) for (int i = 0; i < doors.Length; i++) if (doors[i].LeadsThrough(q, p)) used[i]++;
                    was[a] = p;
                    if (a.Seating != null && (a.Seating.IsSeated || a.Seating.Busy)) continue; // knees under the desk
                    foreach (var c in Physics.OverlapCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.4f, 0.1f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        bool door = c.GetComponentInParent<FireDoor>() != null;
                        if (!furn.Contains(c) && !door) continue;
                        string k = a.name + (door ? " door " : " furniture ") + PathOf(c.transform) + " " + c.bounds.center.ToString("F1");
                        secs.TryGetValue(k, out float s); secs[k] = s + Time.deltaTime;
                        if (!where.ContainsKey(k)) where[k] = a.State + " at " + p.ToString("F2") + " t=" + t.ToString("F1");
                    }
                }
                for (int i = 0; i < doors.Length; i++) if (doors[i].IsOpen != open[i]) { open[i] = !open[i]; if (open[i]) opened[i]++; }
                yield return null;
            }
            var bad = new StringBuilder(); var log = new StringBuilder("[DOORUSE]");
            foreach (var kv in secs) if (kv.Value > (kv.Key.Contains(" door ") ? 0.25f : 0.15f)) bad.Append("\n").Append(kv.Value.ToString("F1")).Append(" s in ").Append(kv.Key).Append(" | ").Append(where[kv.Key]);
            foreach (var kv in secs) log.Append("\n[INSIDE] ").Append(kv.Value.ToString("F2")).Append(" s ").Append(kv.Key).Append(" | ").Append(where[kv.Key]);
            int outside = 0;
            foreach (var a in EvacuationRegistry.All) if (a.IsOutside) outside++;
            for (int i = 0; i < doors.Length; i++)
            {
                if (opened[i] == 0 && used[i] == 0) continue;
                log.Append("\n[DOORUSE] ").Append(PathOf(doors[i].transform)).Append(" opened ").Append(opened[i]).Append(" people through ").Append(used[i]);
                if (opened[i] > 0 && used[i] == 0) bad.Append("\n").Append(PathOf(doors[i].transform)).Append(" opened, nobody went through");
            }
            Debug.Log(log.ToString() + "\n[DOORUSE] outside " + outside + " of " + EvacuationRegistry.All.Count);
            Assert.IsEmpty(bad.ToString(), "wrong:" + bad);
            Assert.GreaterOrEqual(outside, EvacuationRegistry.All.Count - 1, "the colleagues do not get out any more");
        }

        Keyboard _kb;
        InputSettings.EditorInputBehaviorInPlayMode _ed;
        InputSettings.BackgroundBehavior _bg;
        void Keys(params Key[] k) => InputSystem.QueueStateEvent(_kb, new KeyboardState(k));

        /// <summary>As it is played at the desk: XR simulator, keyboard.</summary>
        IEnumerator Simulator(string id)
        {
            _ed = InputSystem.settings.editorInputBehaviorInPlayMode; _bg = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _simulator = true;
            PlayerModeController.Override = StartupPlatform.VRSimulator;
            GameSession.PendingScenario = id; GameSession.Mode = TrainingMode.Guided; GameSession.PendingDemoTask = null;
            UnityEngine.SceneManagement.SceneManager.LoadScene("FireBuilding");
            yield return null;
            yield return VRTestRig.Until(() => ScenarioRunner.Instance != null && ScenarioRunner.Instance.Phase == ScenarioPhase.Running, 15f);
            Assert.IsTrue(PlayerModeController.Instance.UsingSimulator);
            _kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
        }

        bool _simulator;

        static IEnumerator Face(Vector3 at, Vector3 dir)
        {
            VRTestRig.Body.WarpHeadTo(at, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return VRTestRig.Wait(0.3f);
        }

        IEnumerator WalkOn(float seconds)
        {
            Keys(Key.W); yield return VRTestRig.Wait(seconds);
            Keys(); yield return null;
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator SimulatorDoors_AreSolid_OpenWithOneGrip_AndShutWithTheNext()
        {
            yield return Simulator("F1");
            yield return ScenarioPlayTests.Shot("Sim_Start");
            foreach (var g in VRSimulatorHands.Instance.GetComponentsInChildren<Transform>()) Assert.AreNotEqual("SelectedInputFeedbackPanel", g.name, "the simulator's strip is back in the top left corner");
            Assert.IsNotNull(VRSimulatorHands.Instance.transform.Find("SimulatorCheatSheet"));
            Assert.IsFalse(VRSimulatorHands.Instance.transform.Find("SimulatorCheatSheet").GetComponent<Canvas>().enabled, "the key help shows without F12");
            foreach (var a in Object.FindObjectsByType<NpcAgent>()) a.gameObject.SetActive(false);
            DebrisSpot.DisarmAll();
            var hands = VRSimulatorHands.Instance;
            foreach (var d in Object.FindObjectsByType<FireDoor>())
            {
                string n0 = PathOf(d.transform);
                if (!n0.Contains("Door_Office")) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    string at = n0 + " side " + side + ": ";
                    Vector3 n = d.Hinge.parent.forward * side;
                    d.Close(null, false);
                    yield return Face(new Vector3(17.5f, 0f, 5.6f), Vector3.forward);
                    yield return VRTestRig.Until(() => d.OpenAmount01 < 0.01f, 5f);
                    Assert.Less(d.OpenAmount01, 0.01f, at + "does not shut");
                    Vector3 mid = d.transform.position; mid.y = 0f; // shut: the middle of the doorway
                    float Past() => Vector3.Dot(VRTestRig.Body.BodyAnchor.position - mid, n);
                    yield return Face(mid - n * 1.3f, n);
                    yield return WalkOn(2f);
                    Assert.Less(Past(), -0.1f, at + "walked through the closed door");
                    yield return Face(mid - n * 1.3f, n);
                    hands.SetGrip(Handedness.Right, true);
                    yield return VRTestRig.Wait(1.1f);
                    Assert.IsTrue(d.IsOpen, at + "one grip does not open it");
                    Assert.Greater(d.OpenAmount01, 0.95f, at + "stays half open");
                    Assert.IsNull(d.DriverHand, at + "the door hangs on the hand");
                    yield return WalkOn(1.8f);
                    Assert.Greater(Past(), 0.2f, at + "the way through is not free");
                    Assert.Greater(d.OpenAmount01, 0.5f, at + "it moved with the player");
                    // Back in front of it, before the closer does it: the next grip shuts it.
                    d.Close(null, false); d.Open(null, false);
                    yield return Face(mid - n * 1.6f, n);
                    if (!VRHand.Right.GrabInteractor.IsHovering(d.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>())) continue; // the open leaf is out of the hand's line
                    hands.SetGrip(Handedness.Right, true);
                    yield return VRTestRig.Wait(0.3f);
                    Assert.IsFalse(d.IsOpen, at + "the next grip does not shut it");
                }
            }
        }

        /// <summary>Somebody who ignores every step still meets the obstacle on the way and the one at the exit.</summary>
        [UnityTest, Timeout(200000)]
        public IEnumerator Simulator_DebrisFalls_EvenWhenNoStepIsDone()
        {
            foreach (string id in new[] { "F1", "F2", "F3" })
            {
                yield return Simulator(id);
                if (PlayerHealth.Instance != null) PlayerHealth.Instance.enabled = false; // the fire is left burning here
                Time.timeScale = 4f;
                float t0 = Time.time;
                DebrisSpot fell = null;
                bool f2 = id == "F2";
                Vector3 door = f2 ? new Vector3(23.9f, 0f, 5.2f) : id == "F1" ? new Vector3(14.4f, 0f, 5.2f) : new Vector3(11.5f, 0f, 8.2f);
                yield return Face(door, id == "F3" ? Vector3.right : Vector3.forward);
                yield return VRTestRig.Until(() => { foreach (var s in DebrisSpot.All) if (s.IsBlocking && s.Type == DebrisSpot.Kind.Route) fell = s; return fell != null; }, 80f);
                Assert.IsNotNull(fell, id + ": nothing fell on the way");
                Debug.Log("[DEBRIS] " + id + " " + fell.name + " after " + (Time.time - t0).ToString("F0") + " s");
                Assert.Less(Time.time - t0, 70f, id + ": the obstacle on the way comes too late");
                Assert.AreEqual(ScenarioPhase.Running, ScenarioRunner.Instance.Phase);
                yield return VRTestRig.Until(() => fell.GivenUp, 25f);
                yield return Face(f2 ? new Vector3(25.5f, 0f, 8.2f) : id == "F1" ? new Vector3(3f, 0f, 4.2f) : new Vector3(25.5f, 0f, 8.2f), id == "F1" ? Vector3.back : Vector3.right);
                fell = null;
                yield return VRTestRig.Until(() => { foreach (var s in DebrisSpot.All) if (s.IsBlocking && s.Type == DebrisSpot.Kind.Exit) fell = s; return fell != null; }, 80f);
                Assert.IsNotNull(fell, id + ": nothing fell at the exit");
                Debug.Log("[DEBRIS] " + id + " " + fell.name + " after " + (Time.time - t0).ToString("F0") + " s");
                Assert.Less(Time.time - t0, 100f, id + ": the obstacle at the exit comes too late");
                Time.timeScale = 1f;
            }
        }
    }
}
