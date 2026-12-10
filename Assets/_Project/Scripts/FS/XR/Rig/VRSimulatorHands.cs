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
    /// the selected hand follows the mouse (point and aim, right button + mouse rotates, W/A/S/D/Q/E and the wheel
    /// move it). G grips / releases the selected hand and stays latched, so each hand keeps what it holds while the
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
