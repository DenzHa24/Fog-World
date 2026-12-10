using UnityEngine;
using UnityEngine.InputSystem;

namespace FogWorld.Player
{
    /// <summary>
    /// Reads player input from code-defined actions so it works for keyboard/mouse and gamepad
    /// without a generated input class. Other player scripts query this instead of devices directly.
    /// </summary>
    public class PlayerInputReader : MonoBehaviour
    {
        // Mouse wheel movement needed to count as one weapon-cycle step.
        const float ScrollThreshold = 0.1f;
        // Squared stick magnitude that counts as "the player touched the gamepad".
        const float GamepadActivitySqrThreshold = 0.1f;
        // Squared mouse movement (pixels) that counts as "the player touched the mouse".
        const float MouseActivitySqrThreshold = 1f;
        // Cursor closer than this (squared, world units) to the aim origin keeps the previous aim.
        const float MinAimSqrDistance = 0.0001f;
        // Weapon wheel pointer is measured in steps of this fraction of screen height.
        const float WheelPointerScreenFraction = 0.1f;

        [Tooltip("Right-stick magnitude needed before gamepad aim overrides the last aim direction.")]
        [SerializeField] float stickAimDeadzone = 0.25f;

        InputAction move, jump, fire, wheel, map, aimStick, weapon1, weapon2, weapon3, nextWeapon, prevWeapon;
        Vector2 lastAim = Vector2.right; // Kept when there's no fresh aim input (stick released, cursor on player).
        Camera cam;

        public Vector2 Move => move.ReadValue<Vector2>();
        public bool JumpPressed => jump.WasPressedThisFrame();
        public bool JumpHeld => jump.IsPressed();
        public bool FirePressed => fire.WasPressedThisFrame();
        public bool FireHeld => fire.IsPressed();
        public bool WheelHeld => wheel.IsPressed();
        public bool MapHeld => map.IsPressed();
        /// <summary>Whichever device was touched last; decides whether aim comes from the stick or the mouse.</summary>
        public bool UsingGamepad { get; private set; }

        /// <summary>-1 / +1 when the player asks for the previous / next weapon this frame, else 0.</summary>
        public int CycleWeapon
        {
            get
            {
                if (nextWeapon.WasPressedThisFrame()) return 1;
                if (prevWeapon.WasPressedThisFrame()) return -1;
                // Scroll up = previous weapon, scroll down = next weapon.
                float scroll = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
                return scroll > ScrollThreshold ? -1 : scroll < -ScrollThreshold ? 1 : 0;
            }
        }

        /// <summary>Index of a weapon hotkey pressed this frame (0-based), or -1.</summary>
        public int WeaponHotkey => weapon1.WasPressedThisFrame() ? 0 : weapon2.WasPressedThisFrame() ? 1 : weapon3.WasPressedThisFrame() ? 2 : -1;

        void Awake()
        {
            // Movement: WASD, arrow keys, or left stick.
            move = new InputAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");

            jump = Button("Jump", "<Keyboard>/space", "<Keyboard>/w", "<Gamepad>/buttonSouth");
            fire = Button("Fire", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
            wheel = Button("WeaponWheel", "<Mouse>/rightButton", "<Gamepad>/leftTrigger");
            map = Button("Map", "<Keyboard>/tab", "<Gamepad>/select");
            weapon1 = Button("Weapon1", "<Keyboard>/1");
            weapon2 = Button("Weapon2", "<Keyboard>/2");
            weapon3 = Button("Weapon3", "<Keyboard>/3");
            nextWeapon = Button("NextWeapon", "<Gamepad>/rightShoulder");
            prevWeapon = Button("PrevWeapon", "<Gamepad>/leftShoulder");

            aimStick = new InputAction("AimStick", InputActionType.Value);
            aimStick.AddBinding("<Gamepad>/rightStick");
        }

        /// <summary>Creates a button action bound to every path in <paramref name="bindings"/>.</summary>
        static InputAction Button(string name, params string[] bindings)
        {
            var action = new InputAction(name, InputActionType.Button);
            foreach (var bindingPath in bindings) action.AddBinding(bindingPath);
            return action;
        }

        InputAction[] All => new[] { move, jump, fire, wheel, map, aimStick, weapon1, weapon2, weapon3, nextWeapon, prevWeapon };

        // Actions created in code must be enabled, disabled and disposed manually.
        void OnEnable() { foreach (var action in All) action.Enable(); }
        void OnDisable() { foreach (var action in All) action.Disable(); }
        void OnDestroy() { foreach (var action in All) action.Dispose(); }

        // Switch between gamepad and mouse aiming based on which one was used most recently.
        void Update()
        {
            var gamepad = Gamepad.current;
            bool gamepadTouched = gamepad != null &&
                (gamepad.rightStick.ReadValue().sqrMagnitude > GamepadActivitySqrThreshold ||
                 gamepad.leftStick.ReadValue().sqrMagnitude > GamepadActivitySqrThreshold);
            if (gamepadTouched)
                UsingGamepad = true;
            if (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > MouseActivitySqrThreshold)
                UsingGamepad = false;
        }

        /// <summary>Normalized aim direction from a world position (mouse cursor or right stick).</summary>
        public Vector2 GetAimDirection(Vector2 from)
        {
            if (UsingGamepad)
            {
                Vector2 stick = aimStick.ReadValue<Vector2>();
                if (stick.magnitude > stickAimDeadzone) lastAim = stick.normalized;
                return lastAim;
            }

            if (cam == null) cam = Camera.main; // Cached; Camera.main is a lookup.
            if (cam == null || Mouse.current == null) return lastAim;

            Vector2 mouseWorld = cam.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            Vector2 toCursor = mouseWorld - from;
            if (toCursor.sqrMagnitude > MinAimSqrDistance) lastAim = toCursor.normalized;
            return lastAim;
        }

        /// <summary>
        /// Pointer direction for the weapon wheel: mouse offset from screen center (in units of 10% screen height)
        /// or the raw right stick. Magnitude is used as a deadzone by the wheel.
        /// </summary>
        public Vector2 GetWheelPointer()
        {
            if (UsingGamepad) return aimStick.ReadValue<Vector2>();
            if (Mouse.current == null) return Vector2.zero;
            Vector2 screenCenter = new Vector2(Screen.width, Screen.height) * 0.5f;
            return (Mouse.current.position.ReadValue() - screenCenter) / (Screen.height * WheelPointerScreenFraction);
        }
    }
}
