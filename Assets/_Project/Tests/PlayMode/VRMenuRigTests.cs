using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Project.Campaign;
using Project.Core;
using Project.FS.XR;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace Project.Tests
{
    /// <summary>
    /// The VR rig in the main menu under the XR Interaction Simulator, driven by real keyboard / mouse events:
    /// (a) 30 s of random head, body and hand input never take the rig out of the menu area or off the floor;
    /// (b) both hands tracked, in view, human-sized, moved independently (T / Y); hidden when at the eyes;
    /// (c) both hand rays hit the menu board from the spawn, and a ray + trigger click presses a button;
    /// (d) packages, samples and XR settings are the required ones; the rig matches the XRI Starter Assets setup.
    /// </summary>
    public class VRMenuRigTests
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
            if (_kb != null) InputSystem.QueueStateEvent(_kb, new KeyboardState());
            if (_mouse != null) InputSystem.QueueStateEvent(_mouse, new MouseState());
            InputSystem.Update();
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            InputSystem.settings.backgroundBehavior = _background;
            VRTestRig.Cleanup();
            yield return null;
        }

        // ------------------------------------------------------------------ helpers

        static XRInteractionSimulator Sim => Object.FindAnyObjectByType<XRInteractionSimulator>();
        static MenuVRRig Menu => Object.FindAnyObjectByType<MenuVRRig>();
        static Camera Cam => VRTestRig.Origin.Camera;

        IEnumerator LoadMenu()
        {
            PlayerModeController.Override = StartupPlatform.VRSimulator;
            SceneManager.LoadScene("MainMenu");
            yield return null;
            _kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            _mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            Point(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            yield return VRTestRig.Wait(1.2f);
            Assert.IsTrue(PlayerLocator.IsVR, "the menu must start the VR rig");
            Assert.IsNotNull(Sim, "no XR Interaction Simulator");
            Assert.IsNotNull(Menu, "no MenuVRRig");
        }

        void Push() { var keys = new Key[_held.Count]; _held.CopyTo(keys); InputSystem.QueueStateEvent(_kb, new KeyboardState(keys)); }
        IEnumerator Tap(Key k) { _held.Add(k); Push(); yield return null; yield return null; _held.Remove(k); Push(); yield return null; yield return null; yield return null; }
        IEnumerator Hold(Key k, float s) { _held.Add(k); Push(); yield return VRTestRig.Wait(s); _held.Remove(k); Push(); yield return null; yield return null; }
        Vector2 _cursor;
        void Point(Vector2 p) { _cursor = p; InputSystem.QueueStateEvent(_mouse, new MouseState { position = p }); }

        /// <summary>Moves the cursor by <paramref name="by"/> pixels over a few frames (the selected hand follows it).</summary>
        IEnumerator Drag(Vector2 by)
        {
            Vector2 from = _cursor;
            for (int i = 1; i <= 10; i++) { Point(from + by * (i / 10f)); yield return null; }
            yield return null; yield return null;
        }
        void PointAt(Vector3 world) { var s = Cam.WorldToScreenPoint(world); Point(new Vector2(s.x, s.y)); }

        static void SetDevicePosition(bool left, Vector3 trackingLocal)
        {
            var f = typeof(XRInteractionSimulator).GetField(left ? "m_LeftControllerState" : "m_RightControllerState", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, "simulator controller state not found");
            var st = (XRSimulatedControllerState)f.GetValue(Sim);
            st.devicePosition = trackingLocal;
            f.SetValue(Sim, st);
        }

        static VRHand HandOf(Handedness h) { foreach (var v in VRHand.Both) if (v != null && v.Hand == h) return v; return null; }

        static bool InView(Vector3 world)
        {
            var v = Cam.WorldToViewportPoint(world);
            return v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
        }

        static Renderer Skin(VRHand h)
        {
            Renderer best = null;
            foreach (var r in h.GetComponentsInChildren<Renderer>())
                if (r != h.PokeIndicator && (best == null || r.bounds.size.sqrMagnitude > best.bounds.size.sqrMagnitude)) best = r;
            return best;
        }

        /// <summary>The UI element under a hand's far ray (null if none), and whether it belongs to the menu board.</summary>
        static GameObject UIHit(VRHand h, out bool onMenu)
        {
            onMenu = false;
            var nf = h.GrabInteractor as NearFarInteractor;
            if (nf == null || !nf.TryGetCurrentUIRaycastResult(out RaycastResult r) || r.gameObject == null) return null;
            var c = r.gameObject.GetComponentInParent<Canvas>();
            onMenu = c != null && c.rootCanvas.name == "MainMenu";
            return r.gameObject;
        }

        /// <summary>
        /// XRI builds the ray lines in Application.onBeforeRender, which a batch-mode test frame never reaches: run that
        /// update (as a rendered frame would) before reading or photographing them.
        /// </summary>
        static IEnumerator UpdateRayVisuals()
        {
            var helper = typeof(Application).Assembly.GetType("UnityEngine.BeforeRenderHelper");
            var invoke = helper != null ? helper.GetMethod("Invoke", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) : null;
            Assert.IsNotNull(invoke, "UnityEngine.BeforeRenderHelper.Invoke not found");
            // The line eases out to its end point: run until every line's end has settled.
            var last = new Dictionary<LineRenderer, Vector3>();
            for (int f = 0; f < 90; f++)
            {
                yield return null;
                invoke.Invoke(null, null);
                bool moving = false;
                foreach (var lr in Object.FindObjectsByType<LineRenderer>())
                {
                    if (!lr.enabled || lr.positionCount < 2) continue;
                    var e = LineEnd(lr);
                    if (!last.TryGetValue(lr, out var p) || (p - e).sqrMagnitude > 0.25e-6f) moving = true;
                    last[lr] = e;
                }
                if (!moving && f >= 30) break;
            }
        }

        /// <summary>On the board's surface (XRI stops a line a few cm short of it) and inside its rectangle.</summary>
        static bool OnBoard(Canvas board, Vector3 p)
        {
            var rt = (RectTransform)board.transform;
            Vector3 local = rt.InverseTransformPoint(p);
            float scale = rt.lossyScale.x;
            Rect r = rt.rect;
            return Mathf.Abs(local.z * scale) < 0.08f && local.x > r.xMin - 60f && local.x < r.xMax + 60f && local.y > r.yMin - 60f && local.y < r.yMax + 60f;
        }

        static Vector3 LineEnd(LineRenderer l) { var p = l.GetPosition(l.positionCount - 1); return l.useWorldSpace ? p : l.transform.TransformPoint(p); }
        static Vector3 LineStart(LineRenderer l) { var p = l.GetPosition(0); return l.useWorldSpace ? p : l.transform.TransformPoint(p); }

        static string Hits(Transform o)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var hit in Physics.RaycastAll(o.position, o.forward, 2f, ~0, QueryTriggerInteraction.Collide))
                sb.Append(VRTestRig.Path(hit.collider.transform)).Append('@').Append(hit.distance.ToString("0.00")).Append(hit.collider.isTrigger ? "(t)" : "").Append(' ');
            foreach (var c in Physics.OverlapSphere(o.position, 0.15f, ~0, QueryTriggerInteraction.Collide))
                sb.Append("near:").Append(VRTestRig.Path(c.transform)).Append(' ');
            return sb.ToString();
        }

        static LineRenderer RayLine(VRHand h)
        {
            foreach (var lr in h.Tracked.GetComponentsInChildren<LineRenderer>())
                if (lr.enabled && lr.positionCount > 1 && lr.GetComponentInParent<NearFarInteractor>() != null) return lr;
            return null;
        }

        // ------------------------------------------------------------------ (a) bounds

        [UnityTest]
        public IEnumerator A_RandomSimulatorInput_30s_StaysInMenuAreaOnTheFloor()
        {
            yield return LoadMenu();
            var body = VRTestRig.Body;
            var area = Menu.WalkableBounds;
            float floorY = body.transform.position.y;
            int recoveries = body.FallRecoveries;
            var rng = new System.Random(20261210);
            Key[] move = { Key.W, Key.A, Key.S, Key.D }, look = { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow },
                  stick = { Key.I, Key.J, Key.K, Key.L }, vertical = { Key.Q, Key.E };
            float t = 0f, worstOut = 0f, worstY = 0f, minEye = 9f, maxEye = 0f;
            int steps = 0;
            while (t < 30f)
            {
                _held.Clear();
                bool mouseLook = false;
                switch (rng.Next(7))
                {
                    case 0: _held.Add(move[rng.Next(4)]); if (rng.Next(2) == 0) _held.Add(move[rng.Next(4)]); break;
                    case 1: _held.Add(vertical[rng.Next(2)]); _held.Add(move[rng.Next(4)]); break;
                    case 2: _held.Add(look[rng.Next(4)]); _held.Add(move[rng.Next(4)]); break;
                    case 3: _held.Add(rng.Next(2) == 0 ? Key.T : Key.Y); break;                // hand selection
                    case 4: mouseLook = true; _held.Add(move[rng.Next(4)]); break;            // right mouse + mouse delta
                    case 5: _held.Add(stick[rng.Next(4)]); break;                               // thumbstick
                    default: _held.Add(Key.G); _held.Add(move[rng.Next(4)]); break;            // grip + move
                }
                Push();
                float step = 0.3f + (float)rng.NextDouble() * 0.6f, s = 0f;
                var delta = new Vector2((float)rng.NextDouble() * 40f - 20f, (float)rng.NextDouble() * 30f - 15f);
                while (s < step)
                {
                    if (mouseLook)
                    {
                        var ms = new MouseState { position = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), delta = delta };
                        InputSystem.QueueStateEvent(_mouse, ms.WithButton(MouseButton.Right, true));
                    }
                    // T / Y are taps: holding them repeats nothing, but release so the next step can toggle again.
                    if (s > 0.05f && (_held.Remove(Key.T) | _held.Remove(Key.Y) | _held.Remove(Key.G))) Push();
                    yield return null;
                    s += Time.deltaTime;
                    var head = VRTestRig.Head.position;
                    float outX = Mathf.Max(0f, Mathf.Abs(head.x - area.center.x) - area.extents.x);
                    float outZ = Mathf.Max(0f, Mathf.Abs(head.z - area.center.z) - area.extents.z);
                    worstOut = Mathf.Max(worstOut, Mathf.Max(outX, outZ));
                    worstY = Mathf.Max(worstY, Mathf.Abs(body.transform.position.y - floorY));
                    float eye = head.y - body.transform.position.y;
                    minEye = Mathf.Min(minEye, eye); maxEye = Mathf.Max(maxEye, eye);
                }
                if (mouseLook) InputSystem.QueueStateEvent(_mouse, new MouseState { position = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) });
                t += s; steps++;
            }
            _held.Clear(); Push();
            yield return VRTestRig.Wait(0.3f);
            Debug.Log($"[VRMenu] random input: {steps} steps, head out of area by {worstOut:0.000} m, rig y drift {worstY:0.000} m, eye {minEye:0.00}-{maxEye:0.00} m, falls {body.FallRecoveries - recoveries}, final head {VRTestRig.Head.position.ToString("F2")}");
            Assert.LessOrEqual(worstOut, 0.25f, "the head left the menu area (bounds walls)");
            Assert.Less(worstY, 0.05f, "the rig left the floor (flew or fell)");
            Assert.AreEqual(recoveries, body.FallRecoveries, "the rig fell off the platform");
            Assert.IsTrue(body.Grounded, "not on the floor after the random input");
            Assert.GreaterOrEqual(minEye, VRSimulatorLimits.MinEye - 0.02f, "head under the floor limits");
            Assert.LessOrEqual(maxEye, VRSimulatorLimits.MaxEye + 0.02f, "head above the tiptoe limit (flying)");
        }

        // ------------------------------------------------------------------ (b) hands

        [UnityTest]
        public IEnumerator B_BothHands_TrackedVisibleHumanSized_MovedIndependently()
        {
            yield return LoadMenu();
            var left = HandOf(Handedness.Left); var right = HandOf(Handedness.Right);
            Assert.AreEqual(TargetedDevices.FPS, Sim.currentState.targetedDeviceInput, "a hand is selected at start (the mouse must look around, not aim a hand)");
            Assert.IsNotNull(left, "no left hand"); Assert.IsNotNull(right, "no right hand");
            Assert.AreEqual(0.05f, Cam.nearClipPlane, 0.001f, "camera near clip");
            foreach (var h in new[] { left, right })
            {
                var skin = Skin(h);
                Assert.IsNotNull(skin, h.Hand + " hand has no mesh");
                float d = Vector3.Distance(h.Tracked.position, Cam.transform.position);
                Debug.Log($"[VRMenu] {h.Hand} hand at rest: {d:0.000} m from the eyes, size {skin.bounds.size.ToString("F3")}, in view {InView(skin.bounds.center)}");
                Assert.IsFalse(h.HiddenNearFace, h.Hand + " hand hidden at rest");
                Assert.IsTrue(skin.enabled && !skin.forceRenderingOff && skin.gameObject.activeInHierarchy, h.Hand + " hand not drawn");
                Assert.IsTrue(InView(skin.bounds.center), h.Hand + " hand not in view at rest");
                Assert.That(d, Is.InRange(0.3f, 0.42f), h.Hand + " rest pose not ~0.35 m from the eyes");
                float size = skin.bounds.size.magnitude;
                Assert.That(size, Is.InRange(0.15f, 0.4f), h.Hand + " hand not human-sized");
                Assert.Less(Vector3.Distance(h.transform.position, h.Tracked.position), 0.02f, h.Hand + " hand not on its controller");
            }
            Assert.Greater(Vector3.Distance(left.transform.position, right.transform.position), 0.15f, "both hands in one place");
            Assert.IsFalse(VRWristMenu.Instance != null && VRWristMenu.Instance.Visible, "the wrist menu opens with the hands at rest (its buttons would block the left hand's ray)");
            yield return UpdateRayVisuals();
            yield return ScenarioPlayTests.Shot("VR_Menu_HandsRest", Cam);

            // T selects the left hand: the mouse moves only it; Y then moves only the right.
            Vector3 l0 = left.Tracked.position, r0 = right.Tracked.position;
            yield return Tap(Key.T);
            Assert.IsTrue(VRSimulatorHands.Instance.LeftSelected && !VRSimulatorHands.Instance.RightSelected, "T did not select the left hand");
            yield return Drag(new Vector2(-120f, 40f));
            float lMoved = Vector3.Distance(left.Tracked.position, l0), rMoved = Vector3.Distance(right.Tracked.position, r0);
            Assert.Greater(lMoved, 0.05f, "left hand did not move"); Assert.Less(rMoved, 0.01f, "right hand moved with the left");
            l0 = left.Tracked.position;
            yield return Tap(Key.Y);
            Assert.IsTrue(VRSimulatorHands.Instance.RightSelected && !VRSimulatorHands.Instance.LeftSelected, "Y did not select the right hand");
            yield return Drag(new Vector2(120f, 40f));
            Assert.Greater(Vector3.Distance(right.Tracked.position, r0), 0.05f, "right hand did not move");
            Assert.Less(Vector3.Distance(left.Tracked.position, l0), 0.01f, "left hand moved with the right");
            Debug.Log($"[VRMenu] T+mouse moved left {lMoved:0.000} m / right {rMoved:0.000} m");

            // Near the eyes: a hand under 12 cm is hidden, one at 20 cm is drawn (never a giant hand in the face).
            var head = Cam.transform;
            SetDevicePosition(true, right.Tracked.parent.InverseTransformPoint(head.position + head.forward * 0.08f - head.right * 0.02f));
            SetDevicePosition(false, right.Tracked.parent.InverseTransformPoint(head.position + head.forward * 0.2f + head.right * 0.07f - head.up * 0.05f));
            yield return null; yield return null; yield return null;
            Assert.IsTrue(left.HiddenNearFace, "hand 8 cm from the eyes still drawn");
            Assert.IsTrue(Skin(left).forceRenderingOff, "hand 8 cm from the eyes still rendered");
            Assert.IsFalse(right.HiddenNearFace, "hand 20 cm from the eyes hidden");
            yield return UpdateRayVisuals();
            foreach (var l in left.Tracked.GetComponentsInChildren<LineRenderer>())
                Assert.IsTrue(l.forceRenderingOff || !l.enabled, "the hidden hand's ray " + l.name + " is still drawn from the eyes");
            yield return ScenarioPlayTests.Shot("VR_Menu_HandsNearCamera", Cam);
        }

        // ------------------------------------------------------------------ (c) rays on the menu

        [UnityTest]
        public IEnumerator C_RaysHitMenuBoardFromSpawn_AndTriggerClicksAButton()
        {
            yield return LoadMenu();
            var menu = GameObject.Find("MainMenu")?.GetComponentInChildren<Canvas>();
            Assert.IsNotNull(menu, "no menu canvas");
            float dist = Vector3.Distance(Vector3.ProjectOnPlane(menu.transform.position - Cam.transform.position, Vector3.up), Vector3.zero);
            Debug.Log($"[VRMenu] board {menu.transform.position.ToString("F2")} {dist:0.00} m ahead, eyes {Cam.transform.position.ToString("F2")}");
            Assert.That(dist, Is.InRange(1.3f, 1.7f), "menu board not ~1.5 m in front of the spawn");
            Assert.Less(Vector3.Distance(menu.transform.position, Menu.Board.position), 0.01f, "menu board not at its fixed spot (anchor lost on reload)");
            Assert.Greater(Vector3.Dot(Cam.transform.forward, (menu.transform.position - Cam.transform.position).normalized), 0.95f, "not facing the menu board at spawn");
            yield return UpdateRayVisuals();
            yield return ScenarioPlayTests.Shot("VR_Menu_Spawn", Cam);
            foreach (var h in VRHand.Both)
            {
                yield return VRTestRig.Until(() => UIHit(h, out bool m) != null && m, 1f);
                var hit = UIHit(h, out bool onMenu);
                Debug.Log($"[VRMenu] {h.Hand} ray from {h.Tracked.position.ToString("F2")} hits {(hit != null ? VRTestRig.Path(hit.transform) : "nothing")}");
                var co = ((NearFarInteractor)h.GrabInteractor).farInteractionCaster.castOrigin;
                Assert.IsTrue(onMenu, $"{h.Hand} hand ray does not hit the menu board from the spawn: hits {(hit != null ? hit.name : "nothing")}; hand {h.Tracked.position.ToString("F2")} fwd {h.Tracked.forward.ToString("F2")}; ray origin {co.position.ToString("F2")} fwd {co.forward.ToString("F2")}; targeted {Sim.currentState.targetedDeviceInput}; uiModel {((NearFarInteractor)h.GrabInteractor).TryGetUIModel(out var um)} valid {um.currentRaycast.isValid} idx {um.currentRaycastEndpointIndex} go {um.currentRaycast.gameObject?.name}; modules {Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>(FindObjectsInactive.Include).Length} es {EventSystem.current?.name}/{EventSystem.current?.gameObject.scene.name}; far {((NearFarInteractor)h.GrabInteractor).enableFarCasting} ui {((NearFarInteractor)h.GrabInteractor).enableUIInteraction} hasSel {h.GrabInteractor.hasSelection} hidden {h.HiddenNearFace}; region {((NearFarInteractor)h.GrabInteractor).selectionRegion.Value}; hovered {h.GrabInteractor.interactablesHovered.Count}; canvas cam {(menu.worldCamera != null ? VRTestRig.Path(menu.worldCamera.transform) + " en " + menu.worldCamera.isActiveAndEnabled : "null")} main {(Camera.main != null ? Camera.main.name : "null")} tdgr {menu.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>()?.isActiveAndEnabled} board {menu.transform.Find("VR_Board") != null} canvases {Object.FindObjectsByType<Canvas>().Length} mode {menu.renderMode}; hits {Hits(co)}");
                yield return UpdateRayVisuals();
                var l = RayLine(h);
                Assert.IsNotNull(l, h.Hand + " ray not drawn on the board");
                ((NearFarInteractor)h.GrabInteractor).TryGetCurrentUIRaycastResult(out RaycastResult bh);
                Vector3 lEnd = LineEnd(l);
                Assert.IsTrue(OnBoard(menu, lEnd), $"{h.Hand} ray line ends at {lEnd.ToString("F2")} (start {LineStart(l).ToString("F2")}), not on the board (hit {bh.worldPosition.ToString("F2")})");
                var nf = (NearFarInteractor)h.GrabInteractor;
                Assert.Less(Vector3.Distance(nf.farInteractionCaster.castOrigin.position, h.transform.position), 0.2f, h.Hand + " ray does not start at the hand");
            }
            // Aim the right hand at the warning page's button (Y + mouse: point-and-click) and pull the trigger (F).
            Button ok = null;
            foreach (var b in menu.GetComponentsInChildren<Button>()) { ok = b; break; }
            Assert.IsNotNull(ok, "no button on the warning page");
            yield return Tap(Key.Y);
            var right = HandOf(Handedness.Right);
            GameObject over = null;
            // The hand aims along the camera-to-cursor line, from 36 cm below / beside the eyes: like a player, move the
            // cursor by the miss until the ray's end is on the button.
            Vector3 aim = ok.transform.position;
            var nfr = (NearFarInteractor)right.GrabInteractor;
            int onButton = 0;
            for (int i = 0; i < 25 && onButton < 3; i++)
            {
                PointAt(aim);
                yield return VRTestRig.Wait(0.25f); // the simulator eases the hand towards the cursor: let it settle
                over = UIHit(right, out _);
                bool on = over != null && over.transform.IsChildOf(ok.transform);
                onButton = on ? onButton + 1 : 0;
                if (!on && nfr.TryGetCurrentUIRaycastResult(out RaycastResult cur)) aim += (ok.transform.position - cur.worldPosition) * 0.8f;
            }
            Assert.IsNotNull(over, "right ray not on the button");
            ((NearFarInteractor)right.GrabInteractor).TryGetCurrentUIRaycastResult(out RaycastResult rr);
            Assert.IsTrue(over.transform.IsChildOf(ok.transform), $"right ray on {over.name} at {rr.worldPosition.ToString("F2")}, not the button at {ok.transform.position.ToString("F2")}; controller {right.Tracked.position.ToString("F2")} fwd {right.Tracked.forward.ToString("F2")}; targeted {Sim.currentState.targetedDeviceInput}; mouse {Mouse.current.position.ReadValue()} screen {Screen.width}x{Screen.height}");
            // The hand ray: drawn, from the hand, ending on the button (never on to infinity).
            yield return UpdateRayVisuals();
            var line = RayLine(right);
            Assert.IsNotNull(line, "right hand ray not drawn");
            Vector3 lineEnd = LineEnd(line), lineStart = LineStart(line);
            ((NearFarInteractor)right.GrabInteractor).TryGetCurrentUIRaycastResult(out RaycastResult onOk);
            Debug.Log($"[VRMenu] right ray line {lineStart.ToString("F2")} -> {lineEnd.ToString("F2")}, UI hit {onOk.worldPosition.ToString("F2")}");
            Assert.Less(Vector3.Distance(lineStart, right.transform.position), 0.2f, "ray line does not start at the hand");
            Assert.IsTrue(OnBoard(menu, lineEnd), "ray line does not end on the menu board");
            yield return ScenarioPlayTests.Shot("VR_Menu_RayOnMenu", Cam);
            Debug.Log($"[VRMenu] right ray on the button: {VRTestRig.Path(over.transform)}, cursor {Mouse.current.position.ReadValue()}");
            yield return Hold(Key.F, 0.15f);
            yield return VRTestRig.Wait(0.3f);
            Assert.IsTrue(ok == null || !ok.gameObject.activeInHierarchy, "the trigger did not click the button (warning page still there)");
            Assert.Greater(menu.GetComponentsInChildren<Button>().Length, 2, "home page has no buttons");
        }

        // ------------------------------------------------------------------ (d) rig = reference, dependencies

        [UnityTest]
        public IEnumerator D_RigMatchesStarterAssetsSetup()
        {
            yield return LoadMenu();
            Assert.AreEqual(1, Object.FindObjectsByType<XROrigin>().Length, "XR Origin count");
            var managers = Object.FindObjectsByType<XRInteractionManager>();
            Assert.AreEqual(1, managers.Length, "XR Interaction Manager count");
            Assert.AreEqual(1, Object.FindObjectsByType<XRInteractionSimulator>().Length, "XR Interaction Simulator count");
            var origin = VRTestRig.Origin;
            Assert.AreEqual(XROrigin.TrackingOriginMode.Floor, origin.RequestedTrackingOriginMode, "tracking origin");
            Assert.AreSame(Camera.main, origin.Camera, "Main Camera is not the rig camera");
            Assert.IsTrue(origin.Camera.CompareTag("MainCamera"));
            Assert.IsNotNull(origin.Camera.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>(), "camera without TrackedPoseDriver");
            Assert.IsTrue(origin.CameraFloorOffsetObject != null && origin.Camera.transform.parent == origin.CameraFloorOffsetObject.transform, "no Camera Offset");
            int cams = 0; foreach (var c in Object.FindObjectsByType<Camera>()) if (c.isActiveAndEnabled) cams++;
            Assert.AreEqual(1, cams, "one camera renders the headset view");

            foreach (string side in new[] { "Left Controller", "Right Controller" })
            {
                var ctl = origin.transform.Find("Camera Offset/" + side);
                Assert.IsNotNull(ctl, side + " missing");
                Assert.IsNotNull(ctl.GetComponentInChildren<NearFarInteractor>(true), side + ": no Near-Far interactor");
                Assert.IsNotNull(ctl.GetComponentInChildren<XRPokeInteractor>(true), side + ": no Poke interactor");
                Assert.IsNotNull(ctl.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>(true), side + ": no Teleport (ray) interactor");
            }
            Assert.IsNotNull(origin.GetComponentInChildren<SnapTurnProvider>(true), "no snap turn");
            Assert.IsNotNull(origin.GetComponentInChildren<TeleportationProvider>(true), "no teleportation");
            Assert.IsNotNull(origin.GetComponentInChildren<ContinuousMoveProvider>(true), "no move");
            Assert.IsFalse(PlayerModeController.Instance.TravelEnabled, "the menu must not allow stick move / teleport");
            Assert.IsTrue(origin.GetComponentInChildren<SnapTurnProvider>(true).isActiveAndEnabled, "snap turn off in the menu");

            var mgr = managers[0];
            var none = new List<string>();
            foreach (var i in Object.FindObjectsByType<XRBaseInteractor>())
                if (i.isActiveAndEnabled && i.interactionManager != mgr) none.Add("interactor " + VRTestRig.Path(i.transform));
            foreach (var i in Object.FindObjectsByType<XRBaseInteractable>())
                if (i.isActiveAndEnabled && i.interactionManager != mgr) none.Add("interactable " + VRTestRig.Path(i.transform));
            Assert.IsEmpty(none, "not on the Interaction Manager: " + string.Join(", ", none));

            var bad = new List<string>();
            foreach (var g in Object.FindObjectsByType<XRGrabInteractable>())
            {
                if (!g.trackPosition || !g.trackRotation || !g.throwOnDetach) bad.Add(g.name + " (track/throw)");
                if (g.movementType != XRBaseInteractable.MovementType.Instantaneous && g.movementType != XRBaseInteractable.MovementType.Kinematic) bad.Add(g.name + " (" + g.movementType + ")");
                if (g.GetAttachTransform(null) == null) bad.Add(g.name + " (attach)");
            }
            Assert.IsEmpty(bad, "grab interactables off the reference defaults: " + string.Join(", ", bad));
            Debug.Log($"[VRMenu] rig ok: 1 origin, 1 manager ({Object.FindObjectsByType<XRBaseInteractor>().Length} interactors, {Object.FindObjectsByType<XRBaseInteractable>().Length} interactables), 1 simulator, near clip {origin.Camera.nearClipPlane}");
        }

        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        [Test]
        public void E_Dependencies_PackagesSamplesAndXRSettings()
        {
            string manifest = File.ReadAllText(Path.Combine(ProjectRoot, "Packages/manifest.json"));
            string lockFile = File.ReadAllText(Path.Combine(ProjectRoot, "Packages/packages-lock.json"));
            var exact = new Dictionary<string, string>
            {
                { "com.unity.xr.interaction.toolkit", "3.6.1" },
                { "com.unity.xr.openxr", "1.18.0" },
                { "com.unity.xr.management", "4.7.0" },
                { "com.unity.xr.hands", "1.9.0" },
            };
            var missing = new List<string>();
            foreach (var kv in exact)
            {
                if (!Regex.IsMatch(manifest, "\"" + Regex.Escape(kv.Key) + "\"\\s*:\\s*\"" + Regex.Escape(kv.Value) + "\"")) missing.Add(kv.Key + " " + kv.Value + " (manifest)");
                if (!Regex.IsMatch(lockFile, "\"" + Regex.Escape(kv.Key) + "\"\\s*:\\s*\\{\\s*\"version\"\\s*:\\s*\"" + Regex.Escape(kv.Value) + "\"")) missing.Add(kv.Key + " " + kv.Value + " (resolved)");
            }
            foreach (var p in new[] { "com.unity.inputsystem", "com.unity.shadergraph" })
                if (!manifest.Contains("\"" + p + "\"") && !lockFile.Contains("\"" + p + "\"")) missing.Add(p);
            string samples = "Assets/Samples/XR Interaction Toolkit/3.6.1/";
            foreach (var f in new[] { "Starter Assets/Prefabs/XR Origin (XR Rig).prefab", "Starter Assets/XRI Default Input Actions.inputactions",
                                      "XR Interaction Simulator/XR Interaction Simulator.prefab" })
                if (!File.Exists(Path.Combine(ProjectRoot, samples + f))) missing.Add("sample file " + samples + f);

            string general = File.ReadAllText(Path.Combine(ProjectRoot, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset"));
            if (!Regex.IsMatch(general, "m_InitManagerOnStart: 1")) missing.Add("Initialize XR on Startup");
            string loaderGuid = Regex.Match(File.ReadAllText(Path.Combine(ProjectRoot, "Assets/XR/Loaders/OpenXRLoader.asset.meta")), "guid: (\\w+)").Groups[1].Value;
            var standalone = Regex.Match(general, "m_Name: Standalone Providers[\\s\\S]*?m_Loaders:\\s*\\n((?:\\s*- \\{[^\\n]*\\n)*)");
            if (!standalone.Success || !standalone.Groups[1].Value.Contains(loaderGuid)) missing.Add("OpenXR loader for Standalone");

            string openxr = File.ReadAllText(Path.Combine(ProjectRoot, "Assets/XR/Settings/OpenXR Package Settings.asset"));
            foreach (var feature in new[] { "OculusTouchControllerProfile Standalone", "MetaQuestTouchProControllerProfile Standalone", "MetaQuestTouchPlusControllerProfile Standalone",
                                            "HandInteractionProfile Standalone", "HandCommonPosesInteraction Standalone" })
            {
                var m = Regex.Match(openxr, "m_Name: " + Regex.Escape(feature) + "\\s*\\n[^\\n]*\\n\\s*m_enabled: (\\d)");
                if (!m.Success || m.Groups[1].Value != "1") missing.Add("OpenXR feature " + feature);
            }
            Assert.IsEmpty(missing, "missing dependencies: " + string.Join(", ", missing));
        }
    }
}
