using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Project.Core;
using Project.Fire;
using Project.FS.Environment;
using Project.FS.Scenario;
using Project.FS.XR;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Project.Tests
{
    /// <summary>
    /// Both hands in the XR Interaction Simulator, driven like a player does: real keyboard and mouse events into the
    /// simulator (T / Y select a hand, G latches its grip, F trigger, the mouse aims the selected hand), the simulated
    /// controllers through their tracked pose drivers into the VR hands and XRI interactors. Hands are put on an item
    /// through the simulator's own controller pose (its state), never by moving the rig's transforms.
    /// (a) T moves the left hand, Y the right, independently; (b) both hands hold two items at once; (c) extinguisher
    /// grab, pin pulled by the other hand, lever, jet (VFX, sound, haptic), class A fire out; (d) lever before pin: no
    /// jet; (e) no hand model left behind (simulator never switches to hand tracking).
    /// </summary>
    public class VRSimulatorHandsTests
    {
        Keyboard _kb;
        Mouse _mouse;
        readonly HashSet<Key> _held = new HashSet<Key>();
        InputSettings.EditorInputBehaviorInPlayMode _editorInput;
        InputSettings.BackgroundBehavior _background;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            _background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _held.Clear();
            if (_kb != null) { InputSystem.QueueStateEvent(_kb, new KeyboardState()); InputSystem.Update(); }
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            InputSystem.settings.backgroundBehavior = _background;
            ExtinguisherDebugOverlay.Shown = false;
            VRTestRig.Cleanup();
            yield return null;
        }

        // ------------------------------------------------------------------ simulator input

        IEnumerator LoadSim(string scenario, TrainingMode mode)
        {
            PlayerModeController.Override = StartupPlatform.VRSimulator;
            GameSession.PendingScenario = scenario;
            GameSession.Mode = mode;
            GameSession.PendingDemoTask = null;
            SceneManager.LoadScene("FireBuilding");
            yield return null;
            foreach (var an in Object.FindObjectsByType<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var sk in Object.FindObjectsByType<SkinnedMeshRenderer>()) sk.updateWhenOffscreen = true;
            yield return VRTestRig.Until(() => ScenarioRunner.Instance != null && ScenarioRunner.Instance.Phase != ScenarioPhase.Idle, 3f);
            yield return VRTestRig.Wait(0.8f);
            Assert.IsTrue(PlayerLocator.IsVR, "the simulator must run the VR rig");
            Assert.IsNotNull(Sim, "no XR Interaction Simulator");
            Assert.IsNotNull(VRSimulatorHands.Instance, "no simulator hand selection (T / Y)");
            _kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            _mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            PointScreen(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            yield return null;
        }

        static XRInteractionSimulator Sim => Object.FindAnyObjectByType<XRInteractionSimulator>();

        void Push() { var keys = new Key[_held.Count]; _held.CopyTo(keys); InputSystem.QueueStateEvent(_kb, new KeyboardState(keys)); }
        IEnumerator Down(Key k) { _held.Add(k); Push(); yield return null; yield return null; }
        IEnumerator Up(Key k) { _held.Remove(k); Push(); yield return null; yield return null; yield return null; }
        IEnumerator Tap(Key k) { yield return Down(k); yield return Up(k); }
        IEnumerator Hold(Key k, float s) { _held.Add(k); Push(); yield return VRTestRig.Wait(s); yield return Up(k); }

        Vector2 _cursor;
        void PointScreen(Vector2 p) { _cursor = p; InputSystem.QueueStateEvent(_mouse, new MouseState { position = p }); }

        /// <summary>Moves the cursor by <paramref name="by"/> pixels over a few frames (the selected hand follows it).</summary>
        IEnumerator Drag(Vector2 by)
        {
            Vector2 from = _cursor;
            for (int i = 1; i <= 10; i++) { PointScreen(from + by * (i / 10f)); yield return null; }
            yield return null; yield return null;
        }

        /// <summary>Right button + mouse: looks around by <paramref name="pixelsPerFrame"/> for a number of frames.</summary>
        IEnumerator MouseLook(Vector2 pixelsPerFrame, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = _cursor, delta = pixelsPerFrame }.WithButton(MouseButton.Right));
                yield return null;
            }
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = _cursor });
            yield return null; yield return null; yield return null;
        }

        IEnumerator Wheel(int notches)
        {
            for (int i = 0; i < Mathf.Abs(notches); i++)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = _cursor, scroll = new Vector2(0f, 120f * Mathf.Sign(notches)) });
                yield return null;
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = _cursor });
                yield return null;
            }
            yield return null; yield return null;
        }

        /// <summary>A hand's controller in the head's yaw frame (x right, y up, z forward), as the player sees it.</summary>
        static Vector3 InBody(VRHand h)
        {
            var head = VRTestRig.Head;
            return Quaternion.Inverse(Quaternion.Euler(0f, head.eulerAngles.y, 0f)) * (h.Tracked.position - head.position);
        }

        /// <summary>The mouse cursor on a world point: the selected hand aims there (simulator point-and-click).</summary>
        void PointAt(Vector3 world)
        {
            var cam = VRTestRig.Origin.Camera;
            var s = cam.WorldToScreenPoint(world);
            PointScreen(new Vector2(s.x, s.y));
        }

        static TargetedDevices Targeted => Sim.currentState.targetedDeviceInput;

        /// <summary>Moves a simulated controller (the simulator's own device state, in tracking space).</summary>
        static void SetDevicePosition(bool left, Vector3 trackingLocal)
        {
            var f = typeof(XRInteractionSimulator).GetField(left ? "m_LeftControllerState" : "m_RightControllerState", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, "simulator controller state not found");
            var sim = Sim;
            object st = f.GetValue(sim);
            st.GetType().GetField("devicePosition").SetValue(st, trackingLocal);
            f.SetValue(sim, st);
        }

        /// <summary>Simulated controller placed so the hand's near-grab point sits on <paramref name="world"/>.</summary>
        static IEnumerator Reach(VRHand hand, Vector3 world)
        {
            for (int i = 0; i < 4; i++) // its rotation follows the cursor: converge on the offset
            {
                Transform caster = hand.GrabInteractor is NearFarInteractor nf && nf.nearInteractionCaster != null ? nf.nearInteractionCaster.castOrigin : null;
                Vector3 offset = caster != null ? caster.position - hand.Tracked.position : Vector3.zero;
                SetDevicePosition(hand.Hand == Handedness.Left, hand.Tracked.parent.InverseTransformPoint(world - offset));
                yield return null; yield return null;
            }
        }

        /// <summary>Simulated controller at a pose relative to the head's yaw (x right, y up, z forward).</summary>
        static IEnumerator HoldOut(VRHand hand, Vector3 headLocal)
        {
            var head = VRTestRig.Head;
            var yaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            SetDevicePosition(hand.Hand == Handedness.Left, hand.Tracked.parent.InverseTransformPoint(head.position + yaw * headLocal));
            yield return null; yield return null;
        }

        /// <summary>Tilts the simulated headset (its own state, like right mouse + mouse does): pitch down in degrees.</summary>
        static IEnumerator Look(float pitch)
        {
            const BindingFlags np = BindingFlags.Instance | BindingFlags.NonPublic;
            var sim = Sim;
            var ef = typeof(XRInteractionSimulator).GetField("m_CenterEyeEuler", np);
            var hf = typeof(XRInteractionSimulator).GetField("m_HMDState", np);
            Vector3 e = (Vector3)ef.GetValue(sim);
            e = new Vector3(pitch, e.y, 0f);
            ef.SetValue(sim, e);
            object st = hf.GetValue(sim);
            st.GetType().GetField("centerEyeRotation").SetValue(st, Quaternion.Euler(e));
            st.GetType().GetField("deviceRotation").SetValue(st, Quaternion.Euler(e));
            hf.SetValue(sim, st);
            yield return null; yield return null; yield return null;
        }

        /// <summary>Turns the head up / down onto a point straight ahead (as the player does with the mouse).</summary>
        static IEnumerator LookAt(Vector3 world)
        {
            Vector3 to = world - VRTestRig.Head.position;
            yield return Look(Mathf.Atan2(-to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg);
            yield return VRTestRig.Wait(0.4f);
        }

        IEnumerator Select(Handedness h)
        {
            var hands = VRSimulatorHands.Instance;
            bool want = h == Handedness.Left;
            if (want ? (hands.LeftSelected && !hands.RightSelected) : (hands.RightSelected && !hands.LeftSelected)) yield break;
            yield return Tap(want ? Key.T : Key.Y);
            Assert.AreEqual(want ? TargetedDevices.LeftDevice : TargetedDevices.RightDevice, Targeted, (want ? "T" : "Y") + " did not select the " + h + " hand");
        }

        /// <summary>Selects a hand, puts it on the item's grip point, G: the item is held by that hand.</summary>
        IEnumerator GrabWithKeys(VRHand hand, InteractableBehaviour item, Transform at)
        {
            yield return Select(hand.Hand);
            yield return Reach(hand, at.position);
            var xi = item.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
            yield return VRTestRig.Until(() => hand.GrabInteractor.IsHovering(xi), 1f);
            Assert.IsTrue(hand.GrabInteractor.IsHovering(xi), hand.name + " does not hover " + item.name + " (hand at " + hand.Tracked.position.ToString("F2") + ", item at " + at.position.ToString("F2") + ")");
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => item.IsHeld, 1.5f);
            Assert.IsTrue(item.IsHeld, "G did not grab " + item.name + " with the " + hand.Hand + " hand");
            Assert.AreEqual(hand.Hand, item.Holder.Hand, item.name + " went to the wrong hand");
            Assert.IsTrue(VRSimulatorHands.Instance.GripLatched(hand.Hand));
        }

        /// <summary>The water extinguisher nearest to the waste bin (always the same one).</summary>
        static Extinguisher Water()
        {
            var bin = GameObject.Find("Fire_F1_WasteBin");
            Vector3 from = bin != null ? bin.transform.position : Vector3.zero;
            Extinguisher best = null; float bd = float.MaxValue;
            foreach (var e in Object.FindObjectsByType<Extinguisher>())
            {
                if (e.Agent != ExtinguishingAgent.Water || e.Definition == null || e.Definition.unlimited
                    || e.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() == null) continue;
                float d = (e.transform.position - from).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        static Extinguisher OtherNear(Extinguisher a)
        {
            Extinguisher best = null; float bd = float.MaxValue;
            foreach (var e in Object.FindObjectsByType<Extinguisher>())
            {
                if (e == a || e.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() == null) continue;
                float d = (e.transform.position - a.transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        /// <summary>
        /// Stands the body at a distance from a point, looking its way, where a player can stand: on the floor (not on a
        /// desk), nothing in the way of the body nor between the eyes and the point. Tries around the point.
        /// </summary>
        static IEnumerator StandFacing(Vector3 target, float distance)
        {
            Vector3 dir = VRTestRig.Head.position - target; dir.y = 0f;
            if (dir.sqrMagnitude < 1e-3f) dir = Vector3.back;
            dir.Normalize();
            float ground = VRTestRig.Body.transform.position.y;
            int solid = LayerMask.GetMask("Default", "Environment");
            Vector3 best = target + dir * distance; best.y = ground;
            for (int k = 0; k < 24; k++)
            {
                Vector3 d = Quaternion.Euler(0f, (k % 2 == 0 ? 1f : -1f) * ((k + 1) / 2) * 15f, 0f) * dir;
                Vector3 p = target + d * distance;
                float floor = VRTestRig.FloorUnder(new Vector3(p.x, target.y + 1.5f, p.z));
                if (float.IsNegativeInfinity(floor) || Mathf.Abs(floor - ground) > 0.15f) continue;
                p.y = floor;
                if (Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.6f, 0.25f, solid, QueryTriggerInteraction.Ignore)) continue;
                Vector3 eye = p + Vector3.up * 1.65f, to = target - eye;
                if (Physics.Raycast(eye, to, to.magnitude - 0.3f, solid, QueryTriggerInteraction.Ignore)) continue;
                best = p;
                break;
            }
            Vector3 face = target - best; face.y = 0f;
            yield return VRTestRig.StandAt(best, face);
            yield return VRTestRig.Wait(0.2f);
        }

        static Vector3 Local(Transform t) => t.localPosition;

        // ------------------------------------------------------------------ (a) selection and movement

        [UnityTest, Timeout(120000)]
        public IEnumerator A_T_MovesLeftHand_Y_MovesRightHand_Independently()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            Assert.AreEqual(1, Object.FindObjectsByType<XRInteractionSimulator>().Length, "the simulator must exist once");
            Assert.AreEqual(SimulatedDeviceLifecycleManager.DeviceMode.Controller, Sim.currentState.deviceMode);
            int controllers = 0; bool leftTracked = false, rightTracked = false;
            foreach (var d in InputSystem.devices)
                if (d is XRSimulatedController c)
                {
                    controllers++;
                    bool tracked = c.isTracked.isPressed;
                    foreach (var u in c.usages)
                    {
                        if (u == CommonUsages.LeftHand) leftTracked = tracked;
                        if (u == CommonUsages.RightHand) rightTracked = tracked;
                    }
                }
            Assert.AreEqual(2, controllers, "two simulated controllers expected");
            Assert.IsTrue(leftTracked && rightTracked, $"simulated controllers not tracked (left {leftTracked}, right {rightTracked})");

            // The left hand's interactors and actions are live, under the left controller, on the shared manager.
            var left = VRHand.Left; var right = VRHand.Right;
            Assert.IsNotNull(left); Assert.IsNotNull(right);
            Assert.AreSame(left.GrabInteractor.interactionManager, right.GrabInteractor.interactionManager, "the hands use different interaction managers");
            foreach (var h in new[] { left, right })
            {
                Assert.IsTrue(h.GrabInteractor.isActiveAndEnabled, h.name + " grab interactor off");
                Assert.IsTrue(h.GrabInteractor.transform.IsChildOf(h.Tracked), h.name + " grab interactor not under its controller");
                var poke = h.Tracked.GetComponentInChildren<XRPokeInteractor>(true);
                Assert.IsTrue(poke != null && poke.isActiveAndEnabled, h.name + " has no live poke interactor");
                var tpd = h.Tracked.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
                Assert.IsTrue(tpd != null && tpd.enabled && tpd.positionInput.action != null && tpd.positionInput.action.enabled, h.name + " controller pose not bound");
                foreach (var r in new XRInputButtonReader[] { h.GrabInteractor.selectInput, h.GrabInteractor.activateInput })
                {
                    var a = r.inputSourceMode == XRInputButtonReader.InputSourceMode.InputActionReference && r.inputActionReferencePerformed != null
                        ? r.inputActionReferencePerformed.action : r.inputActionPerformed;
                    Assert.IsTrue(a != null && a.enabled, h.name + " select / activate action disabled (" + (a != null ? a.name : "none") + ")");
                }
            }
            bool leftMaps = false;
            foreach (var iam in Object.FindObjectsByType<InputActionManager>())
                foreach (var asset in iam.actionAssets)
                    if (asset != null)
                        foreach (var map in asset.actionMaps)
                            if (map.name.StartsWith("XRI Left"))
                            {
                                leftMaps = true;
                                Assert.IsTrue(map.enabled, "left-hand action map disabled: " + map.name);
                            }
            Assert.IsTrue(leftMaps, "no left-hand action map in the Input Action Manager");

            // T / Y / F / G / U / 1 / 2 / M never reach the game while the simulator owns the keyboard.
            foreach (var k in new[] { Key.T, Key.Y, Key.F, Key.G, Key.U })
                Assert.IsFalse(KeyInput.PassesWhileSimulating(k), k + " collides with a game key");
            // No other live action on those keys (the simulator's own button keys are read through this component).
            var ours = new HashSet<InputAction>(VRSimulatorHands.Instance.Actions);
            foreach (var a in InputSystem.ListEnabledActions())
            {
                if (ours.Contains(a)) continue;
                string asset = a.actionMap != null && a.actionMap.asset != null ? a.actionMap.asset.name : "";
                foreach (var b in a.bindings)
                {
                    string p = b.effectivePath ?? "";
                    foreach (var key in new[] { "<Keyboard>/t", "<Keyboard>/y", "<Keyboard>/f", "<Keyboard>/u", "<Keyboard>/leftBracket", "<Keyboard>/rightBracket" })
                        if (p == key && !(asset.Contains("Controller Controls") && a.name == "Trigger"))
                            Assert.Fail("key " + key + " also bound to " + asset + "/" + a.name);
                }
            }

            Vector3 l0 = Local(left.Tracked), r0 = Local(right.Tracked);
            yield return Tap(Key.T);
            Assert.AreEqual(TargetedDevices.LeftDevice, Targeted, "T did not select the left hand");
            Assert.IsTrue(VRSimulatorHands.Instance.LeftSelected && !VRSimulatorHands.Instance.RightSelected);
            yield return Drag(new Vector2(-120f, 0f));
            float lMoved = Vector3.Distance(Local(left.Tracked), l0), rMoved = Vector3.Distance(Local(right.Tracked), r0);
            Debug.Log($"[SIMHANDS] T + mouse: left moved {lMoved:0.000} m, right {rMoved:0.000} m");
            Assert.Greater(lMoved, 0.03f, "T + mouse did not move the left hand");
            Assert.Less(rMoved, 0.002f, "moving the left hand moved the right one");
            Assert.Less(Vector3.Distance(left.transform.position, left.Tracked.position), 0.15f, "the left hand model does not follow its controller");

            l0 = Local(left.Tracked); r0 = Local(right.Tracked);
            yield return Tap(Key.Y);
            Assert.AreEqual(TargetedDevices.RightDevice, Targeted, "Y did not select the right hand");
            yield return Drag(new Vector2(0f, 100f));
            lMoved = Vector3.Distance(Local(left.Tracked), l0); rMoved = Vector3.Distance(Local(right.Tracked), r0);
            Debug.Log($"[SIMHANDS] Y + mouse: left moved {lMoved:0.000} m, right {rMoved:0.000} m");
            Assert.Greater(rMoved, 0.03f, "Y + mouse did not move the right hand");
            Assert.Less(lMoved, 0.002f, "moving the right hand moved the left one");

            // T + Y together: both; the same key again: back to the body. The old hand toggles ([ / ]) do nothing.
            yield return Down(Key.T); yield return Down(Key.Y); yield return Up(Key.Y); yield return Up(Key.T);
            Assert.AreEqual(TargetedDevices.LeftDevice | TargetedDevices.RightDevice, Targeted, "T + Y did not select both hands");
            yield return Tap(Key.T);
            yield return Tap(Key.T);
            Assert.AreEqual(TargetedDevices.FPS, Targeted, "T twice did not go back to the body");
            yield return Tap(Key.LeftBracket); yield return Tap(Key.LeftBracket); yield return Tap(Key.RightBracket); yield return Tap(Key.RightBracket);
            yield return VRTestRig.Wait(0.3f);
            Assert.AreEqual(SimulatedDeviceLifecycleManager.DeviceMode.Controller, Sim.currentState.deviceMode, "the simulator switched to hand tracking");
            Assert.AreEqual(TargetedDevices.FPS, Targeted, "[ / ] still change the selected hand");

            // The cheat sheet says it.
            var sheet = VRSimulatorCheatSheet.Instance;
            Assert.IsNotNull(sheet);
            StringAssert.Contains("gauche", sheet.Text);
            StringAssert.Contains(sheet.Bindings["Select Left Hand"], sheet.Text);
            StringAssert.Contains(sheet.Bindings["Select Right Hand"], sheet.Text);
            yield return Tap(Key.T);
            yield return VRTestRig.Wait(0.6f);
            StringAssert.Contains("Active : GAUCHE", sheet.Text);
            yield return Look(30f);
            yield return HoldOut(left, new Vector3(-0.2f, -0.3f, 0.45f));
            yield return HoldOut(right, new Vector3(0.2f, -0.3f, 0.45f));
            yield return VRTestRig.Wait(0.2f);
            yield return ScenarioPlayTests.Shot("VR_Sim_LeftSelected", VRTestRig.Origin.Camera);
        }

        // ------------------------------------------------------------------ (b) two items at once

        [UnityTest, Timeout(180000)]
        public IEnumerator B_BothHands_HoldTwoItems_AtOnce()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var a = Water();
            var b = OtherNear(a);
            Assert.IsNotNull(a); Assert.IsNotNull(b, "no second grabbable extinguisher");
            var left = VRHand.Left; var right = VRHand.Right;

            yield return VRTestRig.StandInFrontOf(a.transform, 0.6f);
            yield return GrabWithKeys(left, a, a.GripPoint);
            yield return HoldOut(left, new Vector3(-0.25f, -0.35f, 0.45f));
            yield return VRTestRig.StandInFrontOf(b.transform, 0.6f);
            yield return GrabWithKeys(right, b, b.GripPoint);
            yield return HoldOut(right, new Vector3(0.25f, -0.35f, 0.45f));
            yield return HoldOut(left, new Vector3(-0.25f, -0.35f, 0.45f)); // the body turned to the second item
            yield return VRTestRig.Wait(1f);
            Assert.IsTrue(a.IsHeld && b.IsHeld, $"both items must stay held (left {a.IsHeld}, right {b.IsHeld})");
            Assert.AreEqual(Handedness.Left, a.Holder.Hand);
            Assert.AreEqual(Handedness.Right, b.Holder.Hand);

            yield return Look(35f);
            yield return ScenarioPlayTests.Shot("VR_Sim_BothHandsHolding", VRTestRig.Origin.Camera);
            yield return Look(0f);

            // Moving the right hand carries its item only.
            Vector3 pa = a.transform.position, pb = b.transform.position;
            yield return Drag(new Vector2(80f, 0f));
            Assert.Greater(Vector3.Distance(b.transform.position, pb), 0.03f, "the right item did not follow the right hand");
            Assert.Less(Vector3.Distance(a.transform.position, pa), 0.01f, "the left item moved with the right hand");

            // G on the left lets go of the left item only.
            yield return Select(Handedness.Left);
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => !a.IsHeld, 1f);
            Assert.IsFalse(a.IsHeld, "G did not release the left item");
            Assert.IsTrue(b.IsHeld, "releasing the left hand dropped the right item");
            float floor = VRTestRig.Body.transform.position.y; // the player stands on the floor it falls to
            yield return VRTestRig.Wait(1.5f);
            Debug.Log($"[SIMHANDS] dropped left item at y {a.transform.position.y:0.00}, floor {floor:0.00}");
            Assert.Greater(a.transform.position.y, floor - 0.05f, "the dropped extinguisher fell through the floor");
        }

        // ------------------------------------------------------------------ (c) extinguisher chain

        [UnityTest, Timeout(300000)]
        public IEnumerator C_Extinguisher_Grab_PinByOtherHand_Lever_Jet_PutsOutClassA()
        {
            yield return LoadSim("F1", TrainingMode.Evaluation);
            var bin = GameObject.Find("Fire_F1_WasteBin").GetComponent<FuelObject>();
            var fs = FireSystem.Instance;
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => ScenarioRunner.Instance.Phase == ScenarioPhase.Running, 20f);
            yield return VRTestRig.Until(() => fs.Sim.State(bin.FirstNode) == NodeState.Burning, 15f);
            Time.timeScale = 1f;
            Assert.AreEqual(NodeState.Burning, fs.Sim.State(bin.FirstNode), "bin did not ignite");
            Assert.AreEqual(FireClass.A, fs.ClassOf(bin.FirstNode));

            var ext = Water();
            var left = VRHand.Left; var right = VRHand.Right;
            yield return VRTestRig.StandInFrontOf(ext.transform, 0.6f);
            yield return GrabWithKeys(right, ext, ext.GripPoint);
            yield return HoldOut(right, new Vector3(0.12f, -0.4f, 0.35f));
            yield return VRTestRig.Wait(0.5f);
            Assert.IsTrue(ext.GaugeLabel != null && ext.GaugeLabel.gameObject.activeSelf, "no label on the held extinguisher");
            StringAssert.Contains("Goupille en place", ext.GaugeLabel.text);

            // P: the left hand takes the ring and pulls; the right keeps the extinguisher.
            var pin = ext.PinPart;
            Assert.IsNotNull(pin);
            yield return GrabWithKeys(left, pin, pin.transform);
            Assert.IsTrue(ext.IsHeld && ext.Holder.Hand == Handedness.Right, "taking the ring with the left hand dropped the extinguisher");
            Assert.IsFalse(ext.PinPulled, "the pin came out without a pull");
            Vector3 start = left.Tracked.parent.InverseTransformPoint(left.Tracked.position);
            Vector3 away = left.Tracked.parent.InverseTransformDirection(-VRTestRig.Head.right);
            for (int f = 1; f <= 30 && !ext.PinPulled; f++)
            {
                SetDevicePosition(true, start + away * (0.006f * f));
                yield return null;
            }
            Assert.IsTrue(ext.PinPulled, "pulling the ring with the left hand did not pull the pin");
            Assert.IsTrue(ext.IsHeld, "the extinguisher was dropped while pulling the pin");
            yield return VRTestRig.Wait(0.5f);
            StringAssert.Contains("Goupille retirée", ext.GaugeLabel.text);
            yield return Look(40f);
            yield return ScenarioPlayTests.Shot("VR_Sim_PinPulled", VRTestRig.Origin.Camera);
            yield return Look(0f);
            yield return Tap(Key.G); // the left hand lets go of the pin
            yield return HoldOut(left, new Vector3(-0.3f, -0.6f, 0.1f));

            // S: right hand selected, the cursor on the base of the fire, F squeezes the lever.
            Vector3 fireBase = bin.transform.position + Vector3.up * 0.1f;
            yield return StandFacing(fireBase, 2.4f);
            yield return Select(Handedness.Right);
            yield return Look(18f); // eyes on the fire, the extinguisher low in view
            yield return HoldOut(right, new Vector3(0.15f, -0.35f, 0.35f));
            PointAt(fireBase);
            yield return VRTestRig.Wait(0.3f);
            int haptics = XRInteractableBridge.HapticCount;
            int score = -1; PassFlags flags = PassFlags.None;
            System.Action<Extinguisher, int, PassFlags> onPass = (e, s, fl) => { if (e == ext) { score = s; flags = fl; } };
            Extinguisher.PassCompleted += onPass;
            try
            {
                yield return Down(Key.F);
                float t = 0f;
                bool checkedJet = false;
                Vector3 side = Vector3.Cross(Vector3.up, (fireBase - VRTestRig.Head.position).normalized);
                while (t < 45f && fs.Sim.State(bin.FirstNode) == NodeState.Burning)
                {
                    PointAt(fireBase + side * Mathf.Sin(t * 6f) * 0.4f); // A + S: aim at the base, sweep
                    if (!checkedJet && t > 0.5f)
                    {
                        checkedJet = true;
                        Assert.IsTrue(ext.LeverPressed, "F did not press the lever");
                        Assert.IsTrue(ext.IsDischarging, "lever with the pin out gave no jet");
                        Assert.IsTrue(ext.JetVfxPlaying, "no jet particles");
                        Assert.IsTrue(ext.JetAudioPlaying, "no discharge sound");
                        Assert.Greater(XRInteractableBridge.HapticCount, haptics, "no haptic pulse while spraying");
                        Assert.AreEqual(Handedness.Right, XRInteractableBridge.LastHapticHand, "the haptic went to the wrong hand");
                        ExtinguisherDebugOverlay.Shown = true;
                        yield return null; yield return null;
                        StringAssert.Contains("jet · VFX · son", ExtinguisherDebugOverlay.Instance.Text);
                        yield return ScenarioPlayTests.Shot("VR_Sim_Spraying", VRTestRig.Origin.Camera);
                        ExtinguisherDebugOverlay.Shown = false;
                    }
                    t += Time.deltaTime;
                    yield return null;
                }
                if (fs.Sim.State(bin.FirstNode) == NodeState.Burning)
                    Debug.Log($"[SIMHANDS] C: head {VRTestRig.Head.position:F2} fwd {VRTestRig.Head.forward:F2} bin {bin.transform.position:F2} hand {right.Tracked.position:F2} fwd {right.Tracked.forward:F2} nozzle {ext.Nozzle.position:F2} fwd {ext.Nozzle.forward:F2} charge {ext.Charge01:0.00} selected {VRSimulatorHands.Instance.RightSelected} intensity {fs.Sim.Intensity(bin.FirstNode):0.00} wet {ext.Pass.DischargeTime:0.0}s");
                Assert.AreEqual(NodeState.Extinguished, fs.Sim.State(bin.FirstNode),
                    $"the simulator jet did not put out the bin (target {ext.HasTarget} aimH {ext.TargetAimHeight01:0.00} dist {ext.TargetDistance:0.0} flags {ext.Pass.Flags})");
                for (float k = 0f; k < 3f && ext.Pass.DischargeTime < 2.3f; k += Time.deltaTime) { PointAt(fireBase); yield return null; }
                Debug.Log($"[SIMHANDS] PASS discharge {ext.Pass.DischargeTime:0.00}s reversals {ext.Pass.SweepReversals} base {ext.Pass.BaseAimRatio:0.00} out after {t:0.00}s");
                yield return Up(Key.F);
                // Let go: the extinguisher keeps its state and lands on the floor.
                float charge = ext.Charge01;
                yield return Tap(Key.G);
                yield return VRTestRig.Until(() => !ext.IsHeld, 1f);
                Assert.IsFalse(ext.IsHeld);
            }
            finally { Extinguisher.PassCompleted -= onPass; }
            float floor = VRTestRig.Body.transform.position.y;
            yield return VRTestRig.Wait(1.5f);
            Debug.Log($"[SIMHANDS] dropped extinguisher at y {ext.transform.position.y:0.00}, floor {floor:0.00}");
            Assert.IsTrue(ext.PinPulled, "releasing the extinguisher put its pin back");
            Assert.Less(ext.Charge01, 1f, "releasing the extinguisher refilled it");
            Assert.Greater(ext.transform.position.y, floor - 0.05f, "the dropped extinguisher fell through the floor");
            Debug.Log($"[SIMHANDS] PASS score {score} ({flags})");
            Assert.GreaterOrEqual(score, 60, "PASS score " + score + " (" + flags + ")");
            Assert.IsTrue((flags & PassFlags.Pull) != 0, "PASS: pull missing (" + flags + ")");
            Assert.IsTrue((flags & PassFlags.Sweep) != 0, "PASS: sweep missing (" + flags + ")");
        }

        // ------------------------------------------------------------------ (d) lever before pin

        [UnityTest, Timeout(180000)]
        public IEnumerator D_LeverBeforePin_NoJet()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var ext = Water();
            yield return VRTestRig.StandInFrontOf(ext.transform, 0.6f);
            yield return GrabWithKeys(VRHand.Right, ext, ext.GripPoint);
            yield return HoldOut(VRHand.Right, new Vector3(0.15f, -0.4f, 0.35f));
            Assert.IsFalse(ext.PinPulled);
            yield return Down(Key.F);
            yield return VRTestRig.Wait(0.6f);
            Assert.IsTrue(ext.LeverPressed, "F did not squeeze the lever");
            Assert.IsFalse(ext.IsDischarging, "jet with the pin still in");
            Assert.IsFalse(ext.JetVfxPlaying, "jet particles with the pin in");
            yield return Up(Key.F);
            Assert.IsFalse(ext.LeverPressed, "releasing F did not release the lever");
            Assert.IsTrue(ext.IsHeld, "the trigger released the latched grip");
        }

        // ------------------------------------------------------------------ blanket, one hand + overlay

        [UnityTest, Timeout(180000)]
        public IEnumerator F_Blanket_OneHand_AXSpreadsIt_DebugOverlayShowsTools()
        {
            yield return LoadSim("F2", TrainingMode.Guided);
            Assert.IsTrue(VRAssist.OneHand, "one-hand assist off in the simulator");
            var blanket = Object.FindAnyObjectByType<FireBlanket>();
            Assert.IsNotNull(blanket);
            var grips = blanket.GetComponent<VRCornerGrips>();
            Assert.IsNotNull(grips, "no VR corner grips on the blanket");
            yield return VRTestRig.StandInFrontOf(blanket.transform, 0.55f);
            yield return GrabWithKeys(VRHand.Right, blanket, blanket.GripPoint);
            Assert.IsTrue(blanket.IsDeployed, "taking the tab did not unfold the blanket");
            yield return HoldOut(VRHand.Right, new Vector3(0.1f, -0.2f, 0.45f));
            Assert.IsFalse(grips.Spread);
            yield return Tap(Key.Digit1); // A/X of the selected (right) hand
            Assert.IsTrue(grips.Spread, "A/X with one hand on the blanket did not spread it");
            Assert.IsTrue(blanket.IsHeld, "A/X dropped the blanket");
            ExtinguisherDebugOverlay.Shown = true;
            yield return VRTestRig.Wait(0.3f);
            string text = ExtinguisherDebugOverlay.Instance.Text;
            StringAssert.Contains("OUTILS", text);
            StringAssert.Contains("couverture tenue", text);
            StringAssert.Contains("dépliée en grand", text);
            yield return Look(20f);
            yield return ScenarioPlayTests.Shot("VR_Sim_BlanketOneHand", VRTestRig.Origin.Camera);
            ExtinguisherDebugOverlay.Shown = false;
            yield return Tap(Key.Digit1);
            Assert.IsFalse(grips.Spread, "A/X again did not fold it back to one-hand width");
        }

        // ------------------------------------------------------------------ first-time player with the extinguisher

        /// <summary>A grip that closed on nothing used to stay latched: the next G opened it instead of grabbing.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator G_GripOnNothing_ThenOnTheExtinguisher_GrabsIt()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var ext = Water();
            yield return VRTestRig.StandInFrontOf(ext.transform, 1.2f);
            yield return Select(Handedness.Right);
            PointScreen(new Vector2(Screen.width * 0.5f, Screen.height * 0.97f)); // up at the wall / ceiling
            yield return VRTestRig.Wait(0.3f);
            yield return Tap(Key.G);
            yield return VRTestRig.Wait(0.6f);
            Assert.IsFalse(ext.IsHeld);
            PointAt(ext.GripPoint.position);
            yield return VRTestRig.Wait(0.4f);
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => ext.IsHeld, 1.5f);
            Assert.IsTrue(ext.IsHeld, "after a grip that missed, G on the extinguisher does not take it");
        }

        /// <summary>The colleague menu opened by itself in front of the extinguisher and took key 1 (the pin).</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator H_Pin_Key1_WorksNextToAColleague()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var ext = Water();
            yield return VRTestRig.StandInFrontOf(ext.transform, 0.6f);
            yield return GrabWithKeys(VRHand.Right, ext, ext.GripPoint);
            yield return HoldOut(VRHand.Right, new Vector3(0.15f, -0.35f, 0.35f));
            Project.AI.NpcAgent npc = null;
            foreach (var a in Project.AI.EvacuationRegistry.All) if (a.Personality != Project.AI.NpcPersonality.Victim) { npc = a; break; }
            Assert.IsNotNull(npc);
            yield return StandFacing(npc.transform.position, 1.1f);
            yield return VRTestRig.Wait(1f);
            yield return Tap(Key.Digit1);
            yield return VRTestRig.Wait(0.3f);
            Assert.IsTrue(ext.PinPulled, "key 1 did not pull the pin next to a colleague");
        }

        /// <summary>No hand selected: look at the fire and hold F. The jet went where the resting hand pointed, over the fire.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator I_LookAtTheFire_HoldF_PutsItOut()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var bin = GameObject.Find("Fire_F1_WasteBin").GetComponent<FuelObject>();
            var fs = FireSystem.Instance;
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => ScenarioRunner.Instance.Phase == ScenarioPhase.Running, 20f);
            yield return VRTestRig.Until(() => fs.Sim.State(bin.FirstNode) == NodeState.Burning, 15f);
            Time.timeScale = 1f;
            var ext = Water();
            yield return VRTestRig.StandInFrontOf(ext.transform, 0.6f);
            yield return GrabWithKeys(VRHand.Right, ext, ext.GripPoint);
            yield return HoldOut(VRHand.Right, new Vector3(0.15f, -0.3f, 0.35f));
            yield return Tap(Key.Digit1);
            Assert.IsTrue(ext.PinPulled);
            yield return Tap(Key.Y); // back to the body: the mouse looks around
            Assert.IsFalse(VRSimulatorHands.Instance.RightSelected);
            Vector3 fireBase = bin.transform.position + Vector3.up * 0.15f;
            yield return StandFacing(fireBase, 2.4f);
            yield return Look(Mathf.Atan2(VRTestRig.Head.position.y - fireBase.y, 2.4f) * Mathf.Rad2Deg);
            yield return VRTestRig.Wait(0.4f);
            yield return Down(Key.F);
            float t = 0f;
            for (; t < 25f && fs.Sim.State(bin.FirstNode) == NodeState.Burning; t += Time.deltaTime) yield return null;
            yield return Up(Key.F);
            Debug.Log($"[SIMHANDS] looked at the fire: state {fs.Sim.State(bin.FirstNode)} after {t:0.0}s, target {ext.HasTarget} aimH {ext.TargetAimHeight01:0.00} nozzle {ext.Nozzle.forward}");
            Assert.AreEqual(NodeState.Extinguished, fs.Sim.State(bin.FirstNode), "looking at the base of the fire and holding F does not put it out");
        }

        /// <summary>Held in the left hand, no hand selected: F went to the empty right hand.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator J_HeldInTheLeftHand_NoHandSelected_FSqueezesItsLever()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var ext = Water();
            yield return VRTestRig.StandInFrontOf(ext.transform, 0.6f);
            yield return GrabWithKeys(VRHand.Left, ext, ext.GripPoint);
            yield return HoldOut(VRHand.Left, new Vector3(-0.15f, -0.35f, 0.35f));
            yield return Tap(Key.T); // back to the body
            Assert.IsFalse(VRSimulatorHands.Instance.LeftSelected);
            yield return Tap(Key.Digit1);
            Assert.IsTrue(ext.PinPulled, "key 1 did not pull the pin of the extinguisher in the left hand");
            yield return Down(Key.F);
            yield return VRTestRig.Wait(0.4f);
            Assert.IsTrue(ext.IsDischarging, "F does not squeeze the lever of the extinguisher in the left hand");
            yield return Up(Key.F);
            Assert.IsFalse(ext.IsDischarging);
        }

        /// <summary>
        /// The guide card walks a beginner through the extinguisher: it names the real keys, one action at a time, and
        /// follows what really happens (pin, too far, aim, squeeze). Screenshots of each state.
        /// </summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator K_GuideCard_SaysTheNextActionAndItsKey()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var runner = ScenarioRunner.Instance;
            var guide = Object.FindAnyObjectByType<Project.FS.Evaluation.GuideCard>();
            Assert.IsNotNull(guide, "no guide card");
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => runner.Phase == ScenarioPhase.Running, 20f);
            Time.timeScale = 1f;
            yield return VRTestRig.Wait(1.2f);
            Assert.IsTrue(guide.Visible, "guide card hidden while the exercise runs");
            Assert.IsTrue(guide.DetailOpen, "a new step must explain itself");
            Debug.Log("[GUIDE] start: [" + guide.KeyText + "] " + guide.ActionText + " way " + guide.Trail.Distance.ToString("0.0") + " m path " + guide.Trail.HasPath);
            Assert.IsTrue(guide.Trail.HasPath, "no way on the floor to the alarm");
            Assert.AreEqual(1f, guide.Trail.transform.lossyScale.x, 1e-3f, "the floor arrows are shrunk with the HUD sheet");
            Vector3 way = Vector3.ProjectOnPlane(guide.Trail.Next - VRTestRig.Head.position, Vector3.up);
            bool behind = Vector3.Angle(Vector3.ProjectOnPlane(VRTestRig.Head.forward, Vector3.up), way) > 65f;
            Assert.AreEqual(ControlNames.For(behind ? GameControl.Look : GameControl.Move), guide.KeyText);
            Debug.Log("[GUIDE] trail: drawn " + guide.Trail.Drawn + " head " + VRTestRig.Head.position.ToString("F2"));
            Assert.Greater(guide.Trail.Drawn, 3, "no chevrons on the floor");
            yield return ScenarioPlayTests.Shot("VR_Guide_1_Walk", VRTestRig.Origin.Camera);
            yield return VRTestRig.StandAt(VRTestRig.Body.transform.position, way);
            yield return VRTestRig.Wait(1f);
            Assert.AreEqual(ControlNames.For(GameControl.Move), guide.KeyText, "facing the way: walk");
            yield return ScenarioPlayTests.Shot("VR_Guide_1b_Arrows", VRTestRig.Origin.Camera);

            // In front of the alarm: the key that breaks the glass; it does.
            CallPoint cp = null; float bd = float.MaxValue;
            foreach (var c in Object.FindObjectsByType<CallPoint>())
            {
                float d = (c.transform.position - VRTestRig.Head.position).sqrMagnitude;
                if (d < bd) { bd = d; cp = c; }
            }
            yield return VRTestRig.StandInFrontOf(cp.transform, 1f);
            yield return LookAt(cp.transform.position);
            yield return VRTestRig.Wait(1f);
            Debug.Log("[GUIDE] alarm: [" + guide.KeyText + "] " + guide.ActionText);
            Assert.AreEqual("G", guide.KeyText);
            yield return ScenarioPlayTests.Shot("VR_Guide_2_Alarm", VRTestRig.Origin.Camera);
            // No hand selected: exactly what the card says, look at it and press G.
            Assert.IsFalse(VRSimulatorHands.Instance.LeftSelected || VRSimulatorHands.Instance.RightSelected);
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => runner.IsDone(0), 3f);
            Assert.IsTrue(runner.IsDone(0), "looking at the call point and pressing G does not raise the alarm");

            var ext = Water();
            yield return VRTestRig.StandInFrontOf(ext.transform, 1.1f);
            yield return LookAt(ext.GetComponentInChildren<Collider>().bounds.center);
            yield return VRTestRig.Wait(1f);
            Debug.Log("[GUIDE] extinguisher: [" + guide.KeyText + "] " + guide.ActionText);
            Assert.AreEqual("G", guide.KeyText);
            yield return ScenarioPlayTests.Shot("VR_Guide_3_Take", VRTestRig.Origin.Camera);
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => ext.IsHeld, 2f);
            Assert.IsTrue(ext.IsHeld, "looking at the extinguisher and pressing G does not take it");
            yield return VRTestRig.Until(() => runner.IsDone(1), 3f);
            yield return Look(0f);
            yield return VRTestRig.Wait(0.6f);
            yield return ScenarioPlayTests.Shot("VR_Guide_3b_Carried", VRTestRig.Origin.Camera);

            // Pin still in: F says why nothing comes out and which key pulls it.
            var bin = GameObject.Find("Fire_F1_WasteBin").GetComponent<FuelObject>();
            yield return VRTestRig.Until(() => FireSystem.Instance.Sim.State(bin.FirstNode) == NodeState.Burning, 15f);
            Vector3 fireBase = bin.transform.position + Vector3.up * 0.15f;
            yield return StandFacing(fireBase, 2.4f);
            yield return Look(Mathf.Atan2(VRTestRig.Head.position.y - fireBase.y, 2.4f) * Mathf.Rad2Deg);
            yield return VRTestRig.Wait(0.5f);
            Debug.Log("[GUIDE] pin: [" + guide.KeyText + "] " + guide.ActionText);
            Assert.AreEqual("1", guide.KeyText);
            Assert.IsTrue(guide.Current.coach);
            yield return Hold(Key.F, 0.4f);
            Assert.IsFalse(ext.IsDischarging);
            yield return ScenarioPlayTests.Shot("VR_Guide_4_Pin", VRTestRig.Origin.Camera);
            yield return Tap(Key.Digit1);
            yield return VRTestRig.Wait(0.4f);
            Assert.IsTrue(ext.PinPulled);
            Debug.Log("[GUIDE] squeeze: [" + guide.KeyText + "] " + guide.ActionText);
            Assert.AreEqual("F", guide.KeyText);
            yield return Down(Key.F);
            yield return VRTestRig.Wait(0.8f);
            Debug.Log("[GUIDE] spraying: [" + guide.KeyText + "] " + guide.ActionText + " done " + guide.Current.done);
            Assert.AreEqual(1 | 2 | 4, guide.Current.done & 7, "pin, aim and squeeze must be ticked");
            yield return ScenarioPlayTests.Shot("VR_Guide_5_Spray", VRTestRig.Origin.Camera);
            yield return VRTestRig.Until(() => runner.IsDone(2), 40f);
            yield return Up(Key.F);
            Assert.IsTrue(runner.IsDone(2), "the fire step is not done (fire " + FireSystem.Instance.Sim.State(bin.FirstNode) + ")");
            yield return VRTestRig.Wait(0.8f);
            yield return ScenarioPlayTests.Shot("VR_Guide_6_Next", VRTestRig.Origin.Camera);
            // Looking down, the resting hand comes up in front of the card: the card is drawn over it.
            yield return Look(38f);
            yield return VRTestRig.Wait(1.2f);
            yield return ScenarioPlayTests.Shot("VR_Guide_6b_OverHand", VRTestRig.Origin.Camera);
            Assert.AreEqual((int)UnityEngine.Rendering.CompareFunction.Always, guide.Card.GetComponent<UnityEngine.UI.Image>().material.GetInt("unity_GUIZTestMode"), "the hands cover the card");
        }

        /// <summary>No hand selected, both ways through: G at a closed door with the extinguisher in hand opens the door and keeps it.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator M_CarryingTheExtinguisher_GAtADoorOpensIt_KeepsTheExtinguisher()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var ext = Water();
            yield return VRTestRig.StandInFrontOf(ext.transform, 1.1f);
            yield return LookAt(ext.GetComponentInChildren<Collider>().bounds.center);
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => ext.IsHeld, 2f);
            Assert.IsTrue(ext.IsHeld);
            yield return Look(0f);
            yield return VRTestRig.Wait(1f);
            Vector3 v = VRTestRig.Origin.Camera.WorldToViewportPoint(ext.transform.position);
            Debug.Log("[GUIDE] carried at viewport " + v.ToString("F2") + " hand " + InBody(VRHand.Right).ToString("F2"));
            Assert.Greater(v.x, 0.6f, "the carried extinguisher hangs in the middle of the view");

            FireDoor door = null; float bd = float.MaxValue;
            foreach (var d in Object.FindObjectsByType<FireDoor>())
            {
                if (d.IsOpen || !d.isActiveAndEnabled) continue;
                float k = (d.transform.position - ext.transform.position).sqrMagnitude;
                if (k < bd) { bd = k; door = d; }
            }
            Assert.IsNotNull(door);
            Vector3 leaf = door.GetComponentInChildren<Collider>().bounds.center;
            yield return StandFacing(leaf, 1.3f);
            yield return LookAt(leaf);
            yield return VRTestRig.Wait(0.4f);
            Assert.AreEqual(door, VRSimulatorHands.Instance.LookItem, "not looking at the door");
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => door.IsOpen, 1.5f);
            Assert.IsTrue(door.IsOpen, "G does not open the door looked at");
            Assert.IsTrue(ext.IsHeld, "opening the door dropped the extinguisher");
            // Turned away, looking at the floor: G puts it down.
            Vector3 away = VRTestRig.Body.transform.position - leaf; away.y = 0f;
            yield return VRTestRig.StandAt(VRTestRig.Body.transform.position, away);
            yield return Look(50f);
            yield return VRTestRig.Wait(0.8f);
            Debug.Log("[GUIDE] looks at " + (VRSimulatorHands.Instance.LookItem != null ? VRSimulatorHands.Instance.LookItem.name : "nothing"));
            Assert.IsTrue(ext.IsHeld, "turning round dropped the extinguisher");
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => !ext.IsHeld, 1.5f);
            Assert.IsFalse(ext.IsHeld, "G does not put the extinguisher down");
        }

        /// <summary>Kitchen exercise with looks and G only (gas lever, blanket, main switch): what the card asks for works.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator N_Kitchen_LookAndG_GasBlanketPower()
        {
            yield return LoadSim("F2", TrainingMode.Guided);
            var runner = ScenarioRunner.Instance;
            var guide = Object.FindAnyObjectByType<Project.FS.Evaluation.GuideCard>();
            Time.timeScale = 4f;
            yield return VRTestRig.Until(() => runner.Phase == ScenarioPhase.Running, 20f);
            Time.timeScale = 1f;
            yield return LookAndG(Object.FindAnyObjectByType<CallPoint>().transform, 1f);
            yield return VRTestRig.Until(() => runner.IsDone(0), 3f);
            Assert.IsTrue(runner.IsDone(0), "alarm");

            var valve = Object.FindAnyObjectByType<GasValve>();
            yield return LookAndG(valve.transform, 1f);
            Assert.IsTrue(valve.IsClosed, "looking at the gas lever and pressing G does not shut the gas");
            yield return VRTestRig.Until(() => runner.IsDone(1), 3f);
            Assert.IsTrue(runner.IsDone(1), "gas");

            var pan = GameObject.Find("Fire_F2_FryingPan").GetComponent<FuelObject>();
            yield return VRTestRig.Until(() => FireSystem.Instance.Sim.State(pan.FirstNode) == NodeState.Burning, 20f);
            var blanket = Object.FindAnyObjectByType<FireBlanket>();
            yield return LookAndG(blanket.transform, 1f);
            yield return VRTestRig.Until(() => blanket.IsHeld, 2f);
            Assert.IsTrue(blanket.IsHeld, "looking at the blanket and pressing G does not take it");
            yield return StandFacing(pan.transform.position, 0.9f);
            yield return LookAt(pan.transform.position);
            yield return VRTestRig.Wait(1f);
            Debug.Log("[GUIDE] blanket: [" + guide.KeyText + "] " + guide.ActionText);
            yield return ScenarioPlayTests.Shot("VR_Guide_7_Blanket", VRTestRig.Origin.Camera);
            yield return Tap(Key.G);
            yield return VRTestRig.Until(() => runner.IsDone(2), 3f);
            Assert.IsTrue(blanket.IsSmothering && runner.IsDone(2), "letting go of the blanket at the pan does not cover it");
            yield return VRTestRig.Until(() => runner.IsDone(3), 60f);
            Assert.IsTrue(runner.IsDone(3), "the pan does not go out under the blanket");

            var sw = GameObject.FindObjectsByType<PowerIsolator>();
            Assert.Greater(sw.Length, 0);
            foreach (var s in sw)
            {
                if (runner.IsDone(4)) break;
                yield return LookAndG(s.transform, 1f);
                yield return VRTestRig.Wait(0.6f);
            }
            Assert.IsTrue(runner.IsDone(4), "looking at the main switch and pressing G does not cut the power");
        }

        IEnumerator LookAndG(Transform item, float distance)
        {
            yield return VRTestRig.StandInFrontOf(item, distance);
            var col = item.GetComponentInChildren<Collider>();
            yield return LookAt(col != null ? col.bounds.center : item.position);
            yield return VRTestRig.Wait(0.3f);
            var sim = VRSimulatorHands.Instance;
            Debug.Log("[GUIDE] look + G at " + item.name + ": sees " + (sim.LookItem != null ? sim.LookItem.name : "nothing") + " at " + sim.LookDistance.ToString("0.00") + " m");
            yield return Tap(Key.G);
            yield return VRTestRig.Wait(0.4f);
        }

        /// <summary>A beginner who takes minutes to find the extinguisher still finds a fire to put out (Guided mode).</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator L_Guided_TheFireWaitsForTheTrainee()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            var runner = ScenarioRunner.Instance;
            var bin = GameObject.Find("Fire_F1_WasteBin").GetComponent<FuelObject>();
            var fs = FireSystem.Instance;
            Time.timeScale = 8f;
            yield return VRTestRig.Until(() => runner.Phase == ScenarioPhase.Running, 20f);
            yield return VRTestRig.Until(() => fs.Sim.State(bin.FirstNode) == NodeState.Burning, 15f);
            float t0 = Time.time;
            yield return VRTestRig.Until(() => Time.time - t0 > 240f, 260f);
            Time.timeScale = 1f;
            Debug.Log($"[GUIDE] after {Time.time - t0:0} s: fire {fs.Sim.State(bin.FirstNode)} intensity {fs.Sim.Intensity(bin.FirstNode):0.00}, burning nodes {fs.Sim.BurningCount}, phase {runner.Phase}");
            Assert.AreEqual(NodeState.Burning, fs.Sim.State(bin.FirstNode), "the fire went out by itself");
            Assert.AreEqual(ScenarioPhase.Running, runner.Phase, "the exercise ended by itself");
            Assert.IsFalse(runner.IsMissed(2), "the fire step was closed");
            Assert.LessOrEqual(fs.Sim.BurningCount, bin.NodeCount, "the waiting fire spread");
        }

        // ------------------------------------------------------------------ (e) no ghost hand

        [UnityTest, Timeout(120000)]
        public IEnumerator E_NoHandModelLeftBehind()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            foreach (var lm in Object.FindObjectsByType<SimulatedDeviceLifecycleManager>())
                Assert.IsFalse(lm.handTrackingCapability, "the simulator still simulates hand tracking");
            // Play with both hands and every former hand key.
            yield return Tap(Key.T); yield return Hold(Key.D, 0.4f);
            yield return Tap(Key.Y); yield return Hold(Key.A, 0.4f);
            yield return Tap(Key.LeftBracket); yield return Tap(Key.LeftBracket);
            yield return Tap(Key.RightBracket); yield return Tap(Key.RightBracket);
            yield return Tap(Key.Tab); yield return Tap(Key.Tab);
            yield return VRTestRig.Wait(0.5f);
            Assert.AreEqual(SimulatedDeviceLifecycleManager.DeviceMode.Controller, Sim.currentState.deviceMode, "simulator in hand mode");

            int hands = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                bool handLike = r.name.Contains("Hand") && (r is SkinnedMeshRenderer || r.name.Contains("Model"));
                var smr = r as SkinnedMeshRenderer;
                if (smr != null && smr.sharedMesh != null && smr.sharedMesh.name.StartsWith("HandFade")) handLike = true;
                if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("HandSkin")) handLike = true;
                if (!handLike) continue;
                var owner = r.GetComponentInParent<VRHand>();
                Assert.IsNotNull(owner, "hand renderer outside the VR hands: " + VRTestRig.Path(r.transform));
                Assert.Less(Vector3.Distance(r.bounds.center, owner.Tracked.position), 0.3f, "hand model left behind its controller: " + VRTestRig.Path(r.transform));
                hands++;
            }
            Assert.AreEqual(2, hands, "exactly one hand model per hand expected");
            foreach (var d in Object.FindObjectsByType<Behaviour>())
                if (d.GetType().Name == "XRHandSkeletonDriver")
                    Assert.IsFalse(d.enabled, "hand-tracking skeleton drives a hand model in the simulator: " + VRTestRig.Path(d.transform));
            foreach (var h in VRHand.Both) Assert.IsFalse(h.HandTracked, h.name + " in hand-tracking mode in the simulator");
        }

        // ------------------------------------------------------------------ (f) no hand moves on its own

        /// <summary>
        /// Recorded bug: a hand moved on its own. With a hand selected W/A/S/D moved that hand (it flew off when one
        /// walked), looking around left both hands behind (sliding across the view) and the wheel rolled the head.
        /// </summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator F_HandsStayWithTheBody_WalkingLookingIdle()
        {
            yield return LoadSim("F1", TrainingMode.Guided);
            VRHand left = null, right = null;
            foreach (var h in VRHand.Both) { if (h.Hand == Handedness.Left) left = h; else right = h; }
            var head = VRTestRig.Head;

            Vector3 l0 = InBody(left), r0 = InBody(right);
            yield return VRTestRig.Wait(1.5f);
            Assert.Less(Vector3.Distance(InBody(left), l0), 0.005f, "the left hand moved with no input");
            Assert.Less(Vector3.Distance(InBody(right), r0), 0.005f, "the right hand moved with no input");

            yield return Select(Handedness.Right);
            Vector3 eye0 = head.localPosition;
            yield return Hold(Key.W, 0.6f);
            float walked = Vector3.Distance(head.localPosition, eye0);
            Debug.Log($"[SIMHANDS] Y + W: body walked {walked:0.00} m, left hand moved {Vector3.Distance(InBody(left), l0):0.000}, right {Vector3.Distance(InBody(right), r0):0.000} (in the body frame)");
            Assert.Greater(walked, 0.3f, "W with a hand selected did not walk the body");
            Assert.Less(Mathf.Abs(head.localPosition.y - eye0.y), 0.01f, "walking moved the head up or down");
            Assert.Less(Vector3.Distance(InBody(left), l0), 0.02f, "walking with the right hand selected moved the left hand");
            Assert.Less(Vector3.Distance(InBody(right), r0), 0.02f, "W moved the selected hand instead of the body");

            float yaw0 = head.eulerAngles.y;
            yield return MouseLook(new Vector2(12f, 0f), 20);
            float turned = Mathf.Abs(Mathf.DeltaAngle(yaw0, head.eulerAngles.y));
            Debug.Log($"[SIMHANDS] look with a hand selected: turned {turned:0}°, left {Vector3.Distance(InBody(left), l0):0.000}, right {Vector3.Distance(InBody(right), r0):0.000}");
            Assert.Greater(turned, 10f, "right button + mouse did not look around");
            Assert.Less(Vector3.Distance(InBody(left), l0), 0.02f, "looking around left the left hand behind");
            Assert.Less(Vector3.Distance(InBody(right), r0), 0.02f, "looking around left the right hand behind");

            float d0 = Vector3.Distance(right.Tracked.position, head.position);
            yield return Wheel(3);
            float d1 = Vector3.Distance(right.Tracked.position, head.position);
            float roll = Mathf.Abs(Mathf.DeltaAngle(0f, head.localEulerAngles.z));
            Debug.Log($"[SIMHANDS] wheel x3: right hand {d0:0.00} -> {d1:0.00} m from the eyes, head roll {roll:0.0}°");
            Assert.Less(roll, 0.5f, "the wheel rolled the head");
            Assert.Greater(d1 - d0, 0.06f, "the wheel did not move the selected hand away");
            Assert.Less(Vector3.Distance(InBody(left), l0), 0.02f, "the wheel moved the other hand");

            Vector3 lBefore = InBody(left), rBefore = InBody(right);
            yield return Drag(new Vector2(-150f, -60f));
            Assert.Greater(Vector3.Distance(InBody(right), rBefore), 0.05f, "the mouse did not move the selected hand");
            Assert.Less(Vector3.Distance(InBody(left), lBefore), 0.005f, "the mouse moved the hand that is not selected");

            for (int i = 0; i < 12; i++) yield return Wheel(1);
            Assert.LessOrEqual(Vector3.Distance(right.Tracked.position, head.position), VRSimulatorHands.MaxReach + 0.01f, "a hand went beyond arm's reach");

            yield return Tap(Key.Y); // again: back to the body
            Assert.AreEqual(TargetedDevices.FPS, Targeted, "Y twice did not go back to the body");
            lBefore = InBody(left); rBefore = InBody(right);
            yield return MouseLook(new Vector2(-12f, 0f), 20);
            yield return Hold(Key.D, 0.4f);
            Assert.Less(Vector3.Distance(InBody(left), lBefore), 0.02f, "looking / walking in body mode moved the left hand");
            Assert.Less(Vector3.Distance(InBody(right), rBefore), 0.02f, "looking / walking in body mode moved the right hand");
        }
    }
}
