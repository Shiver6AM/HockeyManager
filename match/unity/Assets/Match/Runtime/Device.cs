#nullable enable
using System;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

namespace HockeyGM.Game
{
    /// <summary>
    /// What the person is holding: a gamepad, or the mouse and keyboard. It's whichever was touched last, so putting one down
    /// and picking up the other is enough. Only that one plays, and every prompt on screen is for it.
    /// </summary>
    public static class Device
    {
        public static bool Pad { get; private set; }
        /// <summary>The gamepad being played on, of all those plugged in.</summary>
        public static Gamepad? Held { get; private set; }
        public static Gamepad? Current => Held is { added: true } ? Held : Gamepad.current;
        /// <summary>A PlayStation pad: the same buttons in the same places, with other names.</summary>
        public static bool Sony { get; private set; }
        /// <summary>The pad in use was unplugged, or its batteries died. Whoever acts on it clears it.</summary>
        public static bool Lost;
        public static event Action? Changed;

        /// <summary>How far the mouse has to go to count as picked up, in pixels: a knocked desk doesn't.</summary>
        private const float Nudge = 24;
        private static float _nudged;
        private static int _frame = -1;
        private static bool _begun;

        public static void Use(bool pad, bool sony = false)
        {
            _begun = true;
            if (pad == Pad && sony == Sony) return;
            (Pad, Sony, _nudged) = (pad, sony, 0);
            Cursor.visible = !pad;
            Changed?.Invoke();
        }

        /// <summary>Once a frame, whoever asks first.</summary>
        public static void Tick()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            if (Held is { added: false })
            {
                // The one in his hands went. Another that's plugged in doesn't take over until someone picks it up.
                Held = null;
                if (Pad)
                {
                    Lost = true;
                    Use(false);
                }
            }
            // With two plugged in, the one being pressed is the one in use: some send a stream of tilts just lying there.
            foreach (var g in Gamepad.all) if (Touched(g)) Held = g;
            var pad = Held ?? Gamepad.current;
            if (!_begun) Use(pad != null, pad is DualShockGamepad);
            if (pad == null)
            {
                if (!Pad) return;
                Lost = true;
                Use(false);
                return;
            }
            if (Touched(pad))
            {
                Held = pad;
                Use(true, pad is DualShockGamepad);
                return;
            }
            if (!Pad) return;
            var mouse = Mouse.current;
            if (mouse != null) _nudged = Mathf.Max(0, _nudged + mouse.delta.ReadValue().magnitude - Nudge * Time.unscaledDeltaTime);
            if (Keyboard.current?.anyKey.wasPressedThisFrame == true || _nudged > Nudge
                || mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)) Use(false);
        }

        private static bool Touched(Gamepad p) => Keys(p) != PadKeys.None || p.leftStick.ReadValue().magnitude > 0.4f || p.rightStick.ReadValue().magnitude > 0.4f;

        /// <summary>The buttons that are down.</summary>
        public static PadKeys Keys(Gamepad p)
        {
            var k = PadKeys.None;
            void Add(bool down, PadKeys key)
            {
                if (down) k |= key;
            }
            Add(p.buttonSouth.isPressed, PadKeys.A);
            Add(p.buttonEast.isPressed, PadKeys.B);
            Add(p.buttonWest.isPressed, PadKeys.X);
            Add(p.buttonNorth.isPressed, PadKeys.Y);
            Add(p.leftShoulder.isPressed, PadKeys.LB);
            Add(p.rightShoulder.isPressed, PadKeys.RB);
            Add(p.leftTrigger.ReadValue() > 0.35f, PadKeys.LT);
            Add(p.rightTrigger.ReadValue() > 0.35f, PadKeys.RT);
            Add(p.leftStickButton.isPressed, PadKeys.LeftStick);
            Add(p.rightStickButton.isPressed, PadKeys.RightStick);
            Add(p.dpad.up.isPressed, PadKeys.Up);
            Add(p.dpad.down.isPressed, PadKeys.Down);
            Add(p.dpad.left.isPressed, PadKeys.Left);
            Add(p.dpad.right.isPressed, PadKeys.Right);
            Add(p.startButton.isPressed, PadKeys.Start);
            Add(p.selectButton.isPressed, PadKeys.Select);
            return k;
        }

        /// <summary>What's written on the button.</summary>
        public static string Name(PadKeys key) => key switch
        {
            PadKeys.A => Sony ? "Cross" : "A",
            PadKeys.B => Sony ? "Circle" : "B",
            PadKeys.X => Sony ? "Square" : "X",
            PadKeys.Y => Sony ? "Triangle" : "Y",
            PadKeys.LB => Sony ? "L1" : "LB",
            PadKeys.RB => Sony ? "R1" : "RB",
            PadKeys.LT => Sony ? "L2" : "LT",
            PadKeys.RT => Sony ? "R2" : "RT",
            PadKeys.LeftStick => Sony ? "L3" : "Click left stick",
            PadKeys.RightStick => Sony ? "R3" : "Click right stick",
            PadKeys.Up => "D-pad up",
            PadKeys.Down => "D-pad down",
            PadKeys.Left => "D-pad left",
            PadKeys.Right => "D-pad right",
            PadKeys.Left | PadKeys.Right => "D-pad",
            PadKeys.LB | PadKeys.RB => Sony ? "L1 R1" : "LB RB",
            PadKeys.LT | PadKeys.RT => Sony ? "L2 R2" : "LT RT",
            PadKeys.Start => Sony ? "Options" : "Menu",
            PadKeys.Select => Sony ? "Share" : "View",
            _ => "",
        };
    }

    /// <summary>The motors in the gamepad: the strongest thing asked for lately, until it's over.</summary>
    public static class Rumble
    {
        private static float _low, _high, _left;
        private static Gamepad? _on;

        /// <summary>The heavy motor, the light one, and for how long (seconds).</summary>
        public static void Kick(float low, float high, float seconds)
        {
            if (!Device.Pad || !Prefs.Vibration) return;
            if (_left > 0) (low, high, seconds) = (Mathf.Max(low, _low), Mathf.Max(high, _high), Mathf.Max(seconds, _left));
            (_low, _high, _left) = (Mathf.Clamp01(low), Mathf.Clamp01(high), seconds);
            _on = Device.Current;
            _on?.SetMotorSpeeds(_low, _high);
        }

        public static void Tick(float dt)
        {
            if (_left > 0 && (_left -= dt) <= 0) Stop();
        }

        public static void Stop()
        {
            _left = 0;
            if (_on is { added: true }) _on.SetMotorSpeeds(0, 0);
            _on = null;
        }
    }
}
