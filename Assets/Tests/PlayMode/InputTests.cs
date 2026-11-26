using DuneDrift.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DuneDrift.Tests
{
    /// <summary>
    /// Real device simulation through the Input System's own test fixture (isolated virtual devices).
    /// </summary>
    public class InputTests : InputTestFixture
    {
        private PlayerInputHandler handler;
        private int presses, releases;

        public override void Setup()
        {
            base.Setup();
            presses = releases = 0;
            handler = new GameObject("InputUnderTest").AddComponent<PlayerInputHandler>();
            handler.JumpPressed += () => presses++;
            handler.JumpReleased += () => releases++;
        }

        public override void TearDown()
        {
            Object.DestroyImmediate(handler.gameObject);
            base.TearDown();
        }

        [Test]
        public void SimultaneousDevices_ProduceOnePress_AndOneRelease()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            var touch = InputSystem.AddDevice<Touchscreen>();

            Press(keyboard.spaceKey);
            Press(mouse.leftButton);
            BeginTouch(1, new Vector2(200, 200));
            Assert.AreEqual(1, presses, "Three devices pressed together = one jump");
            Assert.IsTrue(handler.JumpHeld);

            Release(keyboard.spaceKey);
            Release(mouse.leftButton);
            Assert.AreEqual(0, releases, "Still held by the finger");
            Assert.IsTrue(handler.JumpHeld, "Hold (flip) continues while any device holds");

            EndTouch(1, new Vector2(200, 200));
            Assert.AreEqual(1, releases);
            Assert.IsFalse(handler.JumpHeld);

            Press(mouse.leftButton);
            Assert.AreEqual(2, presses, "A new press after release is a new jump");
        }

        [Test]
        public void KeyboardAndGamepad_DoNotDoubleFire()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var pad = InputSystem.AddDevice<Gamepad>();
            Press(keyboard.wKey);
            Press(pad.buttonSouth);
            Press(keyboard.upArrowKey);
            Assert.AreEqual(1, presses);
            Release(pad.buttonSouth);
            Release(keyboard.upArrowKey);
            Release(keyboard.wKey);
            Assert.AreEqual(1, releases);
        }

        [Test]
        public void TouchHold_IsReportedAsHeld()
        {
            var touch = InputSystem.AddDevice<Touchscreen>();
            BeginTouch(1, new Vector2(300, 300));
            Assert.AreEqual(1, presses);
            Assert.IsTrue(handler.JumpHeld);
            MoveTouch(1, new Vector2(320, 310));
            Assert.IsTrue(handler.JumpHeld, "Dragging the finger keeps holding");
            EndTouch(1, new Vector2(320, 310));
            Assert.IsFalse(handler.JumpHeld);
        }

        [Test]
        public void PressOverUi_IsIgnored()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            handler.PointerBlocker = pos => pos.x > 500f;

            Move(mouse.position, new Vector2(600, 100));
            Press(mouse.leftButton);
            Assert.AreEqual(0, presses, "Click on UI must not jump");
            Assert.IsFalse(handler.JumpHeld);
            Release(mouse.leftButton);
            Assert.AreEqual(0, releases);

            Move(mouse.position, new Vector2(100, 100));
            Press(mouse.leftButton);
            Assert.AreEqual(1, presses, "Click elsewhere jumps");
            Release(mouse.leftButton);

            Press(keyboard.spaceKey);
            Assert.AreEqual(2, presses, "Keyboard is never blocked");
        }

        [Test]
        public void PauseAndRestart_Fire()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            int pauses = 0, restarts = 0;
            handler.PausePressed += () => pauses++;
            handler.RestartPressed += () => restarts++;
            PressAndRelease(keyboard.escapeKey);
            PressAndRelease(keyboard.pKey);
            PressAndRelease(keyboard.rKey);
            Assert.AreEqual(2, pauses);
            Assert.AreEqual(1, restarts);
            Assert.AreEqual(0, presses, "Meta keys don't jump");
        }
    }
}
