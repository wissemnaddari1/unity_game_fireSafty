using System.Collections.Generic;
using Project.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Project.FS.XR
{
    /// <summary>
    /// Two independent hands in the XR Interaction Simulator, driven from the keyboard.
    /// As shipped, the simulator sends its button keys (grip, trigger, A/X, B/Y, menu) to the RIGHT controller
    /// unless Shift is held, whatever hand is selected, and a button key only holds while it is held down. So the
    /// left hand could never grab and nothing could be held in two hands; T was its trigger and Y opened its input
    /// menu, and a second press of its own hand toggle ([ / ]) switched every device to hand tracking.
    /// Here: T selects / deselects the left hand, Y the right (both together: both hands; again: back to the body);
    /// the mouse moves the selected hand around the head at its distance and aims it at the cursor, the wheel brings
    /// it nearer / farther; W/A/S/D always walk the body (as shipped they moved the selected hand: it flew off on
    /// its own when one walked), right button + mouse always looks around and carries both hands, which stay within
    /// arm's reach. G grips / releases the selected hand and stays latched, so each hand keeps what it holds while the
    /// other works. F trigger (held), 1 A/X, 2 B/Y and the I/J/K/L stick go to the selected hand (release included, to
    /// the hand that pressed); M is the left controller's menu button.
    /// U toggles the one-hand assist. Bindings are changed at runtime only (the sample assets stay untouched).
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class VRSimulatorHands : MonoBehaviour
    {
        public enum Button { Grip, Trigger, Primary, Secondary, Menu }

        public static VRSimulatorHands Instance { get; private set; }

        // Named like the bindings they read: the cheat sheet shows their display strings.
        [SerializeField] InputActionProperty selectLeft = new InputActionProperty(new InputAction("Select Left Hand", InputActionType.Button, "<Keyboard>/t"));
        [SerializeField] InputActionProperty selectRight = new InputActionProperty(new InputAction("Select Right Hand", InputActionType.Button, "<Keyboard>/y"));
        [SerializeField] InputActionProperty grip = new InputActionProperty(new InputAction("Grip Latch", InputActionType.Button, "<Keyboard>/g"));
        [SerializeField] InputActionProperty trigger = new InputActionProperty(new InputAction("Trigger Hold", InputActionType.Button, "<Keyboard>/f"));
        [SerializeField] InputActionProperty primary = new InputActionProperty(new InputAction("A/X Button", InputActionType.Button, "<Keyboard>/1"));
        [SerializeField] InputActionProperty secondary = new InputActionProperty(new InputAction("B/Y Button", InputActionType.Button, "<Keyboard>/2"));
        [SerializeField] InputActionProperty menu = new InputActionProperty(new InputAction("Menu Button", InputActionType.Button, "<Keyboard>/m"));
        [SerializeField] InputActionProperty oneHand = new InputActionProperty(new InputAction("One Hand Assist", InputActionType.Button, "<Keyboard>/u"));

        XRInteractionSimulator _sim;
        readonly bool[] _latched = new bool[2];                 // grip latched, per hand (0 left, 1 right)
        readonly Handedness[] _downHand = new Handedness[5];    // hand each held button went to
        readonly List<(Button b, Handedness h, bool down)> _events = new List<(Button, Handedness, bool)>();
        readonly List<(InputAction a, int index)> _overrides = new List<(InputAction, int)>();

        /// <summary>Hand(s) the keyboard and mouse act on now (None: the body / head).</summary>
        public bool LeftSelected { get; private set; }
        public bool RightSelected { get; private set; }
        public bool GripLatched(Handedness h) => _latched[h == Handedness.Left ? 0 : 1];
        public IEnumerable<InputAction> Actions
        {
            get { foreach (var p in All()) if (p.action != null) yield return p.action; }
        }

        IEnumerable<InputActionProperty> All()
        {
            yield return selectLeft; yield return selectRight; yield return grip; yield return trigger;
            yield return primary; yield return secondary; yield return menu; yield return oneHand;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake()
        {
            Instance = this;
            _sim = GetComponentInChildren<XRInteractionSimulator>(true);
            foreach (var p in All()) p.action?.Enable();
            if (_sim == null) return;
            // The keys this component owns no longer reach the simulator: its readers take their state from here.
            foreach (var r in new[] { _sim.gripInput, _sim.triggerInput, _sim.primaryButtonInput, _sim.secondaryButtonInput, _sim.menuInput, _sim.leftDeviceActionsInput })
                if (r != null) { r.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue; r.QueueManualState(false, 0f, false, false); }
            // Its own hand toggles ([ / ]) would flip every device to hand tracking on a second press: unbound.
            Unbind(_sim.toggleManipulateLeftInput);
            Unbind(_sim.toggleManipulateRightInput);
            // Y opened the simulator's input selection menu: moved to \.
            var any = Action(_sim.cycleDevicesInput);
            var ui = any != null && any.actionMap != null && any.actionMap.asset != null ? any.actionMap.asset.FindActionMap("UI") : null;
            Rebind(ui?.FindAction("ToggleInputSelectionMenu"), "<Keyboard>/y", "<Keyboard>/backslash");
            // W/A/S/D/Q/E: read here, passed on only while no hand is selected (see Walk).
            _move = new[] { TakeOver(_sim.translateXInput), TakeOver(_sim.translateYInput), TakeOver(_sim.translateZInput) };
            // With a hand selected the wheel rolled the head (point-and-click mode): it moves the hand instead.
            _sim.mouseScrollRotateSensitivity = 0f;
            RestHands();
            // The simulator starts with its default point-and-click hand (right) selected: the right controller would
            // follow the mouse from the first frame (a ray to the sky when the cursor is high) and Y would deselect it.
            // Start with no hand selected: the mouse looks around, T / Y pick a hand.
#pragma warning disable CS0618
            _sim.targetedDeviceInput = TargetedDevices.FPS;
#pragma warning restore CS0618
        }

        /// <summary>
        /// Where the simulated controllers start, relative to the headset: a natural hold, ~0.34 m from the eyes, a little
        /// below and to each side, tilted 10° down, so both hands are in view and both rays land on a board ahead.
        /// Not lower or flatter: the left wrist menu's "watch check" would open it at rest.
        /// </summary>
        public static readonly Vector3 LeftRest = new Vector3(-0.15f, -0.08f, 0.30f), RightRest = new Vector3(0.15f, -0.08f, 0.30f);
        public static readonly Vector3 RestEuler = new Vector3(10f, 0f, 0f);

        /// <summary>
        /// The simulator starts its controllers 5 cm under the eyes, 30 cm ahead and level (its own default): hands at
        /// eye height whose rays pass over a board below eye level. Start them at <see cref="LeftRest"/> instead.
        /// </summary>
        void RestHands()
        {
            SetControllerPose("m_LeftControllerState", "m_LeftControllerEuler", LeftRest);
            SetControllerPose("m_RightControllerState", "m_RightControllerEuler", RightRest);
        }

        void SetControllerPose(string field, string eulerField, Vector3 local)
        {
            const System.Reflection.BindingFlags np = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var f = typeof(XRInteractionSimulator).GetField(field, np);
            if (f == null || f.FieldType != typeof(XRSimulatedControllerState)) return;
            var s = (XRSimulatedControllerState)f.GetValue(_sim);
            s.devicePosition = local;
            s.deviceRotation = Quaternion.Euler(RestEuler);
            f.SetValue(_sim, s);
            var e = typeof(XRInteractionSimulator).GetField(eulerField, np); // the simulator rotates from this when a hand is manipulated
            if (e != null && e.FieldType == typeof(Vector3)) e.SetValue(_sim, RestEuler);
        }

        // ------------------------------------------------------------------ body and hand motion

        /// <summary>No hand reaches farther than this from the eyes (shoulder + arm), nor nearer than <see cref="MinReach"/> with the wheel.</summary>
        public const float MaxReach = 0.9f, MinReach = 0.2f;
        const float WheelStep = 0.04f; // m per wheel notch

        static readonly System.Reflection.BindingFlags NP = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        static readonly System.Reflection.FieldInfo s_Hmd = typeof(XRInteractionSimulator).GetField("m_HMDState", NP);
        static readonly System.Reflection.FieldInfo s_EyeEuler = typeof(XRInteractionSimulator).GetField("m_CenterEyeEuler", NP);
        static readonly System.Reflection.FieldInfo[] s_Ctrl =
        {
            typeof(XRInteractionSimulator).GetField("m_LeftControllerState", NP), typeof(XRInteractionSimulator).GetField("m_RightControllerState", NP)
        };
        static readonly System.Reflection.FieldInfo[] s_CtrlEuler =
        {
            typeof(XRInteractionSimulator).GetField("m_LeftControllerEuler", NP), typeof(XRInteractionSimulator).GetField("m_RightControllerEuler", NP)
        };

        XRInputValueReader<float>[] _move = new XRInputValueReader<float>[3];
        InputAction[] _moveAction = new InputAction[3];
        float _yawBefore;
        Vector3 _cursorDirBefore;
        bool _handMode;

        /// <summary>Hands moved this way last frame: the simulator runs after this component, so its state is read back here.</summary>
        static bool Usable => s_Hmd != null && s_EyeEuler != null && s_Ctrl[0] != null && s_Ctrl[1] != null && s_CtrlEuler[0] != null && s_CtrlEuler[1] != null;

        XRInputValueReader<float> TakeOver(XRInputValueReader<float> r)
        {
            if (r == null) return null;
            int i = r == _sim.translateXInput ? 0 : r == _sim.translateYInput ? 1 : 2;
            var a = r.inputSourceMode == XRInputValueReader.InputSourceMode.InputActionReference
                ? (r.inputActionReference != null ? r.inputActionReference.action : null)
                : r.inputAction;
            if (a == null) return null;
            a.Enable();
            _moveAction[i] = a;
            r.inputSourceMode = XRInputValueReader.InputSourceMode.ManualValue;
            r.manualValue = 0f;
            return r;
        }

        float MoveInput(int i) => _moveAction[i] != null && _moveAction[i].enabled ? _moveAction[i].ReadValue<float>() : 0f;

        /// <summary>The move keys reach the simulator (its next update: it runs first, order -29991) in body mode only.</summary>
        void FeedSimulator()
        {
            _handMode = LeftSelected || RightSelected;
            for (int i = 0; i < 3; i++)
                if (_move[i] != null) _move[i].manualValue = _handMode ? 0f : MoveInput(i);
        }

        /// <summary>The cursor's view ray, in the head's frame (so looking around alone does not move it).</summary>
        static Vector3 CursorDirInHead()
        {
            var cam = PlayerLocator.IsVR && Camera.main != null ? Camera.main : null;
            if (cam == null || Mouse.current == null) return Vector3.forward;
            var ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            return cam.transform.InverseTransformDirection(ray.direction).normalized;
        }

        /// <summary>
        /// After the simulator's update (it runs first; changes here go out with its next one); the head yaw and cursor
        /// are compared with their values at the end of the previous frame. With a hand selected, the simulator runs its
        /// point-and-click mode: the right button turned the head alone (both hands left behind, sliding across the
        /// view), the wheel rolled it, the pitch was not limited and W/A/S/D moved the hand. Here the head keeps its
        /// pitch limit and no roll, carries both hands when it turns (as in body mode), W/A/S/D walk the body, the mouse
        /// drags the selected hand around the head and the wheel sets its distance. In every mode a hand stays within
        /// arm's reach.
        /// </summary>
        void LateUpdate()
        {
            if (_sim == null || !Usable) return;
            var hmd = (XRSimulatedHMDState)s_Hmd.GetValue(_sim);
            var eye = hmd.centerEyePosition;
            var c = new[] { (XRSimulatedControllerState)s_Ctrl[0].GetValue(_sim), (XRSimulatedControllerState)s_Ctrl[1].GetValue(_sim) };
            bool dirty = false;
            if (_handMode && _sim.pointAndClickActive)
            {
                // Head: pitch within ±80°, no roll; its turn carries both hands around the eyes (yaw, like body mode).
                var e = (Vector3)s_EyeEuler.GetValue(_sim);
                float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, e.x), -80f, 80f);
                float yawDelta = Mathf.DeltaAngle(_yawBefore, e.y);
                e = new Vector3(pitch, e.y, 0f);
                s_EyeEuler.SetValue(_sim, e);
                hmd.centerEyeRotation = hmd.deviceRotation = Quaternion.Euler(e);
                if (Mathf.Abs(yawDelta) > 1e-4f)
                {
                    var q = Quaternion.AngleAxis(yawDelta, Vector3.up);
                    for (int h = 0; h < 2; h++) { c[h].devicePosition = q * (c[h].devicePosition - eye) + eye; c[h].deviceRotation = q * c[h].deviceRotation; }
                }

                // W/A/S/D: the body walks on the floor (head yaw frame), both hands with it.
                Vector3 walk = new Vector3(MoveInput(0) * _sim.translateXSpeed, 0f, MoveInput(2) * _sim.translateZSpeed) * (_sim.bodyTranslateMultiplier * Time.deltaTime);
                if (walk.sqrMagnitude > 0f)
                {
                    walk = Quaternion.Euler(0f, e.y, 0f) * walk;
                    eye += walk;
                    hmd.centerEyePosition = hmd.devicePosition = eye;
                    for (int h = 0; h < 2; h++) c[h].devicePosition += walk;
                }

                // Mouse: the selected hand turns around the eyes with the cursor ray; wheel: nearer / farther.
                var headRot = Quaternion.Euler(e);
                var cursorDir = CursorDirInHead();
                var drag = headRot * Quaternion.FromToRotation(_cursorDirBefore, cursorDir) * Quaternion.Inverse(headRot);
                float wheel = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f; // (the simulator reads it only with the right button held)
                for (int h = 0; h < 2; h++)
                {
                    if (!(h == 0 ? LeftSelected : RightSelected)) continue;
                    var off = drag * (c[h].devicePosition - eye);
                    if (Mathf.Abs(wheel) > 1e-4f)
                        off = off.normalized * Mathf.Clamp(off.magnitude + Mathf.Sign(wheel) * WheelStep, MinReach, MaxReach);
                    c[h].devicePosition = eye + off;
                }
                dirty = true;
                s_Hmd.SetValue(_sim, hmd);
            }

            for (int h = 0; h < 2; h++)
            {
                var off = c[h].devicePosition - eye;
                if (off.magnitude > MaxReach) { c[h].devicePosition = eye + off.normalized * MaxReach; dirty = true; }
            }
            if (dirty)
                for (int h = 0; h < 2; h++)
                {
                    s_Ctrl[h].SetValue(_sim, c[h]);
                    s_CtrlEuler[h].SetValue(_sim, c[h].deviceRotation.eulerAngles);
                }
            _yawBefore = ((Vector3)s_EyeEuler.GetValue(_sim)).y;
            _cursorDirBefore = CursorDirInHead();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var p in All()) p.action?.Disable();
            foreach (var (a, i) in _overrides) if (a != null) a.RemoveBindingOverride(i);
            _overrides.Clear();
        }

        static InputAction Action(XRInputButtonReader r)
        {
            if (r == null) return null;
            return r.inputSourceMode == XRInputButtonReader.InputSourceMode.InputActionReference
                ? (r.inputActionReferencePerformed != null ? r.inputActionReferencePerformed.action : null)
                : r.inputActionPerformed;
        }

        void Unbind(XRInputButtonReader r)
        {
            var a = Action(r);
            if (a == null) return;
            for (int i = 0; i < a.bindings.Count; i++)
                if (!a.bindings[i].isComposite) { a.ApplyBindingOverride(i, ""); _overrides.Add((a, i)); }
        }

        void Rebind(InputAction a, string from, string to)
        {
            if (a == null) return;
            for (int i = 0; i < a.bindings.Count; i++)
                if (a.bindings[i].path == from) { a.ApplyBindingOverride(i, to); _overrides.Add((a, i)); }
        }

        Handedness Target => LeftSelected && !RightSelected ? Handedness.Left : Handedness.Right;

        void Update()
        {
            if (_sim == null) return;
            if (oneHand.action != null && oneHand.action.WasPressedThisFrame()) VRAssist.OneHand = !VRAssist.OneHand;
            Select();
            FeedSimulator();
            Press(grip.action, Button.Grip, latch: true);
            Press(trigger.action, Button.Trigger);
            Press(primary.action, Button.Primary);
            Press(secondary.action, Button.Secondary);
            Press(menu.action, Button.Menu, only: Handedness.Left); // the wrist menu button exists on the left controller only
            Flush();
        }

        void Select()
        {
            // The simulator's own state is the truth (its Tab cycling changes it too); its getter includes a request
            // not applied yet.
#pragma warning disable CS0618
            var cur = _sim.targetedDeviceInput;
#pragma warning restore CS0618
            LeftSelected = (cur & TargetedDevices.LeftDevice) != 0;
            RightSelected = (cur & TargetedDevices.RightDevice) != 0;
            var l = selectLeft.action; var r = selectRight.action;
            if (l == null || r == null) return;
            bool lp = l.WasPressedThisFrame(), rp = r.WasPressedThisFrame();
            if (!lp && !rp) return;
            if ((lp && r.IsPressed()) || (rp && l.IsPressed())) { LeftSelected = RightSelected = true; }
            else if (lp) { bool only = LeftSelected && !RightSelected; LeftSelected = !only; RightSelected = false; }
            else { bool only = RightSelected && !LeftSelected; RightSelected = !only; LeftSelected = false; }
            var t = LeftSelected && RightSelected ? TargetedDevices.LeftDevice | TargetedDevices.RightDevice
                  : LeftSelected ? TargetedDevices.LeftDevice
                  : RightSelected ? TargetedDevices.RightDevice
                  : TargetedDevices.FPS;
#pragma warning disable CS0618 // the obsolete setter is the simulator's only way to choose the devices from code
            _sim.targetedDeviceInput = t;
#pragma warning restore CS0618
        }

        void Press(InputAction a, Button b, bool latch = false, Handedness only = Handedness.None)
        {
            if (a == null) return;
            if (latch)
            {
                if (!a.WasPressedThisFrame()) return;
                var h = Target;
                int i = h == Handedness.Left ? 0 : 1;
                _latched[i] = !_latched[i];
                _events.Add((b, h, _latched[i]));
                return;
            }
            var to = only != Handedness.None ? only : Target;
            if (a.WasPressedThisFrame()) { _downHand[(int)b] = to; _events.Add((b, to, true)); }
            if (a.WasReleasedThisFrame()) _events.Add((b, _downHand[(int)b], false));
        }

        /// <summary>For tests and assists: grip (latched) the given hand on or off, as G would.</summary>
        public void SetGrip(Handedness h, bool on)
        {
            int i = h == Handedness.Left ? 0 : 1;
            if (_latched[i] == on) return;
            _latched[i] = on;
            _events.Add((Button.Grip, h, on));
        }

        /// <summary>
        /// The simulator applies buttons to one controller per frame (left while its left-device modifier is held):
        /// send this frame's changes for one hand, the rest next frame. A press latches in the simulated controller
        /// until its release is sent, so a hand keeps holding while the other is used.
        /// </summary>
        void Flush()
        {
            var readers = new[] { _sim.gripInput, _sim.triggerInput, _sim.primaryButtonInput, _sim.secondaryButtonInput, _sim.menuInput };
            var send = new (bool any, bool down)[5];
            Handedness hand = Target;
            if (_events.Count > 0)
            {
                hand = _events[0].h;
                for (int i = 0; i < _events.Count;)
                {
                    var e = _events[i];
                    if (e.h == hand && !send[(int)e.b].any) { send[(int)e.b] = (true, e.down); _events.RemoveAt(i); }
                    else i++;
                }
            }
            for (int b = 0; b < readers.Length; b++)
            {
                var r = readers[b];
                if (r == null) continue;
                if (send[b].any)
                {
                    float amount = send[b].down ? 1f : 0f;
                    r.QueueManualState(send[b].down, amount, send[b].down, !send[b].down);
                }
                else r.QueueManualState(false, 0f, false, false);
            }
            _sim.leftDeviceActionsInput?.QueueManualState(hand == Handedness.Left, hand == Handedness.Left ? 1f : 0f, false, false);
        }
    }
}
