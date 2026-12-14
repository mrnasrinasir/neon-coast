using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace NeonCoast
{
    public struct DriveCommand
    {
        public float throttle, brake, steer; // steer: -1 left .. +1 right
        public bool handbrake;
    }

    /// Keyboard and gamepad input for the prototype. Uses the Input System package.
    public static class DriveInput
    {
        const float DeadZone = 0.12f;

        public static DriveCommand Read()
        {
            var c = new DriveCommand();
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.wKey.isPressed || k.upArrowKey.isPressed) c.throttle = 1f;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) c.brake = 1f;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) c.steer -= 1f;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) c.steer += 1f;
                c.handbrake = k.spaceKey.isPressed;
            }
            if (TouchControls.Active)
            {
                if (TouchControls.Steer != 0f) c.steer = TouchControls.Steer;
                c.throttle = Mathf.Max(c.throttle, TouchControls.Throttle);
                c.brake = Mathf.Max(c.brake, TouchControls.Brake);
                c.handbrake |= TouchControls.Handbrake;
            }
            var g = Gamepad.current;
            if (g != null)
            {
                float x = g.leftStick.x.ReadValue();
                if (Mathf.Abs(x) > DeadZone)
                    c.steer = Mathf.Sign(x) * Mathf.Pow((Mathf.Abs(x) - DeadZone) / (1f - DeadZone), 1.5f);
                c.throttle = Mathf.Max(c.throttle, g.rightTrigger.ReadValue());
                c.brake = Mathf.Max(c.brake, g.leftTrigger.ReadValue());
                c.handbrake |= g.buttonSouth.isPressed;
            }
            return c;
        }

        /// True on the frame a key (or the optional gamepad button) was pressed.
        public static bool Pressed(Key key, Func<Gamepad, ButtonControl> pad = null)
        {
            var k = Keyboard.current;
            if (k != null && k[key].wasPressedThisFrame) return true;
            if (TouchControls.WasTapped(key)) return true;
            var g = Gamepad.current;
            return g != null && pad != null && pad(g).wasPressedThisFrame;
        }
    }
}
