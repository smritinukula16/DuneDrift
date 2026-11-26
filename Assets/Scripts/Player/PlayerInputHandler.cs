using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DuneDrift.Player
{
    /// <summary>
    /// Input abstraction: translates raw device input into gameplay intents using the Input System package.
    /// Actions are built in code so the bindings are explicit and need no generated wrapper class.
    ///
    /// Primary ("Jump"): press = jump / start / resume / restart; hold while airborne = backflip.
    ///   Space / W / Up Arrow, left mouse button, primary touch (tap / hold), gamepad South.
    /// Pause:   Escape / P, gamepad Start.
    /// Restart: R, gamepad Select (View/Share).
    ///
    /// No duplicate events across devices: all primary bindings live on ONE action, and this class only
    /// raises <see cref="JumpPressed"/> on a released→held transition of that logical button. A finger and a
    /// mouse (or Space plus a click) held together count as one press, and the button stays held until the
    /// last of them is released.
    ///
    /// UI-safe: presses from a pointer over on-screen UI (see <see cref="PointerBlocker"/>) are ignored.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    public sealed class PlayerInputHandler : MonoBehaviour
    {
        /// <summary>Primary action went down (once per logical press).</summary>
        public event Action JumpPressed;
        /// <summary>Primary action was released (once per logical press).</summary>
        public event Action JumpReleased;
        /// <summary>Restart was requested.</summary>
        public event Action RestartPressed;
        /// <summary>Pause/resume was requested.</summary>
        public event Action PausePressed;

        /// <summary>
        /// Optional. Given a pointer position in screen pixels (origin bottom-left), return true if it is over
        /// on-screen UI. Such presses are ignored by gameplay.
        /// </summary>
        public Func<Vector2, bool> PointerBlocker { get; set; }

        /// <summary>True while the logical primary button is held (by any device).</summary>
        public bool JumpHeld => logicalHeld;

        /// <summary>Total logical presses raised (diagnostics/tests).</summary>
        public int PressCount { get; private set; }

        private InputAction jumpAction;
        private InputAction restartAction;
        private InputAction pauseAction;
        private bool logicalHeld;
        private bool blockedPress;

        private void Awake()
        {
            jumpAction = new InputAction("Jump", InputActionType.Button);
            jumpAction.AddBinding("<Keyboard>/space");
            jumpAction.AddBinding("<Keyboard>/w");
            jumpAction.AddBinding("<Keyboard>/upArrow");
            jumpAction.AddBinding("<Mouse>/leftButton");
            jumpAction.AddBinding("<Touchscreen>/primaryTouch/press");
            jumpAction.AddBinding("<Gamepad>/buttonSouth");

            restartAction = new InputAction("Restart", InputActionType.Button);
            restartAction.AddBinding("<Keyboard>/r");
            restartAction.AddBinding("<Gamepad>/select");

            pauseAction = new InputAction("Pause", InputActionType.Button);
            pauseAction.AddBinding("<Keyboard>/escape");
            pauseAction.AddBinding("<Keyboard>/p");
            pauseAction.AddBinding("<Gamepad>/start");
        }

        private void OnEnable()
        {
            jumpAction.performed += OnJumpPerformed;
            jumpAction.canceled += OnJumpCanceled;
            restartAction.performed += OnRestartPerformed;
            pauseAction.performed += OnPausePerformed;
            jumpAction.Enable();
            restartAction.Enable();
            pauseAction.Enable();
        }

        private void OnDisable()
        {
            jumpAction.performed -= OnJumpPerformed;
            jumpAction.canceled -= OnJumpCanceled;
            restartAction.performed -= OnRestartPerformed;
            pauseAction.performed -= OnPausePerformed;
            jumpAction.Disable();
            restartAction.Disable();
            pauseAction.Disable();
            logicalHeld = false;
            blockedPress = false;
        }

        private void OnDestroy()
        {
            jumpAction?.Dispose();
            restartAction?.Dispose();
            pauseAction?.Dispose();
        }

        private void OnJumpPerformed(InputAction.CallbackContext ctx)
        {
            if (logicalHeld || blockedPress) return;   // already held by another device: not a new press

            if (PointerBlocker != null && ctx.control?.device is Pointer pointer &&
                PointerBlocker(pointer.position.ReadValue()))
            {
                blockedPress = true;                    // swallow this press and its release
                return;
            }

            logicalHeld = true;
            PressCount++;
            JumpPressed?.Invoke();
        }

        private void OnJumpCanceled(InputAction.CallbackContext _)
        {
            if (blockedPress)
            {
                blockedPress = false;
                return;
            }
            if (!logicalHeld) return;
            logicalHeld = false;
            JumpReleased?.Invoke();
        }

        private void OnRestartPerformed(InputAction.CallbackContext _) => RestartPressed?.Invoke();
        private void OnPausePerformed(InputAction.CallbackContext _) => PausePressed?.Invoke();
    }
}
