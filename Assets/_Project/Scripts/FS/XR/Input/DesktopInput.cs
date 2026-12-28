using UnityEngine;
using UnityEngine.InputSystem;

namespace Project.FS.XR
{
    /// <summary>
    /// Keyboard/mouse + gamepad input for desktop play (first and third person).
    /// Actions are built in code so the rig works without any asset wiring.
    /// WASD move, mouse look, Shift sprint, C crouch, X crawl, V camera, E grab/press,
    /// LMB use (squeeze), Q secondary (pull pin / open case), Esc releases the cursor.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class DesktopInput : MonoBehaviour
    {
        InputAction _move, _lookMouse, _lookStick, _sprint, _crouch, _crawl, _toggleView, _grab, _use, _cursor, _secondary;

        public Vector2 Move => _move.ReadValue<Vector2>();
        public Vector2 LookMouse => _lookMouse.ReadValue<Vector2>();
        public Vector2 LookStick => _lookStick.ReadValue<Vector2>();
        public bool Sprint => _sprint.IsPressed();
        public bool CrouchPressed => _crouch.WasPressedThisFrame();
        public bool CrawlPressed => _crawl.WasPressedThisFrame();
        public bool ToggleViewPressed => _toggleView.WasPressedThisFrame();
        public bool GrabPressed => _grab.WasPressedThisFrame();
        public bool GrabReleased => _grab.WasReleasedThisFrame();
        public bool UseHeld => _use.IsPressed();
        public bool UsePressed => _use.WasPressedThisFrame();
        public bool UseReleased => _use.WasReleasedThisFrame();
        public bool SecondaryPressed => _secondary.WasPressedThisFrame();

        /// <summary>Keyboard binding of a control (for the names shown on screen).</summary>
        public string PathOf(GameControl c)
        {
            var a = c == GameControl.Grab ? _grab : c == GameControl.Pin ? _secondary : null;
            return a != null && a.bindings.Count > 0 ? a.bindings[0].effectivePath : null;
        }

        /// <summary>When false (UI menus open) all gameplay input reads as idle.</summary>
        public bool GameplayEnabled { get; set; } = true;

        void Awake()
        {
            _move = new InputAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            _move.AddBinding("<Gamepad>/leftStick");

            _lookMouse = new InputAction("LookMouse", InputActionType.Value, "<Mouse>/delta");
            _lookStick = new InputAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick");

            _sprint = Button("Sprint", "<Keyboard>/leftShift", "<Gamepad>/leftStickPress");
            _crouch = Button("Crouch", "<Keyboard>/c", "<Gamepad>/buttonEast");
            _crawl = Button("Crawl", "<Keyboard>/x", "<Gamepad>/rightStickPress");
            _toggleView = Button("ToggleView", "<Keyboard>/v", "<Gamepad>/select");
            _grab = Button("Grab", "<Keyboard>/e", "<Gamepad>/buttonSouth");
            _use = Button("Use", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
            _cursor = Button("Cursor", "<Keyboard>/escape", null);
            _secondary = Button("Secondary", "<Keyboard>/q", "<Gamepad>/buttonWest");
        }

        static InputAction Button(string name, string a, string b)
        {
            var act = new InputAction(name, InputActionType.Button, a);
            if (!string.IsNullOrEmpty(b)) act.AddBinding(b);
            return act;
        }

        void OnEnable()
        {
            SetAll(true);
            LockCursor(true);
        }

        void OnDisable()
        {
            SetAll(false);
            LockCursor(false);
        }

        void OnDestroy()
        {
            _move?.Dispose(); _lookMouse?.Dispose(); _lookStick?.Dispose(); _sprint?.Dispose(); _crouch?.Dispose();
            _crawl?.Dispose(); _toggleView?.Dispose(); _grab?.Dispose(); _use?.Dispose(); _cursor?.Dispose(); _secondary?.Dispose();
        }

        void SetAll(bool on)
        {
            if (_move == null) return;
            if (on)
            {
                _move.Enable(); _lookMouse.Enable(); _lookStick.Enable(); _sprint.Enable(); _crouch.Enable();
                _crawl.Enable(); _toggleView.Enable(); _grab.Enable(); _use.Enable(); _cursor.Enable(); _secondary.Enable();
            }
            else
            {
                _move.Disable(); _lookMouse.Disable(); _lookStick.Disable(); _sprint.Disable(); _crouch.Disable();
                _crawl.Disable(); _toggleView.Disable(); _grab.Disable(); _use.Disable(); _cursor.Disable(); _secondary.Disable();
            }
        }

        void Update()
        {
            if (_cursor.WasPressedThisFrame()) LockCursor(Cursor.lockState != CursorLockMode.Locked);
            var mouse = Mouse.current;
            if (mouse != null && Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame && GameplayEnabled)
                LockCursor(true);
        }

        public static void LockCursor(bool locked)
        {
            if (!Application.isPlaying) return;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
