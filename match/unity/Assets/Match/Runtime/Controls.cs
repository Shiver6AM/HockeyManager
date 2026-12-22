#nullable enable
using HockeyGM.Match.Maths;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HockeyGM.Game
{
    /// <summary>
    /// Reads the mouse and keyboard, or a gamepad, into a <see cref="PadState"/> (stage 8), keeping
    /// presses that fall between ticks.
    /// <para>Mouse and keyboard: WASD skates (relative to the camera); the cursor on the ice aims passes,
    /// shots and checks. Left button passes (hold for a saucer) or, without the puck, pokes; right
    /// button shoots (hold to draw it back: a long hold is a slap shot) or, without the puck, takes a
    /// one-timer. Hold the middle button for the skill stick: the cursor locks and the mouse moves the
    /// blade around the skater (up the screen is away from the camera). Sweep it side to side to
    /// deke, pull it back to wind up, flick it forward to shoot; without the puck a flick pokes.
    /// Space body check, Left Shift protect the puck, X or Left Ctrl skate backward, Q call for the puck,
    /// E or Tab switch player, C stick lift, B block, R saucer pass, F poke. Either poke button held down keeps the stick out in one hand.</para>
    /// <para>Gamepad: left stick skates, right stick is the skill stick, RT shoot, A pass (hold for a
    /// saucer), B body check, X poke, Y call for the puck, LB stick lift, L3 protect, LT skate backward,
    /// RB switch player, d-pad down block.</para>
    /// </summary>
    public sealed class PadReader
    {
        /// <summary>Mouse travel for a full skill-stick push, in pixels of a 1080-line screen.</summary>
        public float StickPixels = 150f;

        private PadState _latched;
        private Vector2 _mouseStick;
        private bool _mouseStickHeld;
        private Vec2? _frozenAim;

        public bool SwitchPressed;

        /// <summary>The skill stick as the person sees it (screen directions, length up to 1), for the heads-up display.</summary>
        public Vector2 ScreenStick { get; private set; }
        public bool StickMode { get; private set; }

        /// <summary>Let go of everything: a menu is up, so the mouse is its own again and no press carries over.</summary>
        public void Release()
        {
            _latched = default;
            SwitchPressed = false;
            StickMode = false;
            ScreenStick = _mouseStick = Vector2.zero;
            if (_mouseStickHeld) Cursor.lockState = CursorLockMode.None;
            _mouseStickHeld = false;
        }

        /// <summary>Call every frame.</summary>
        public void Sample(Camera? camera)
        {
            if (Mouse.current != null) MouseStick(Mouse.current, camera); // once a frame: the delta is a frame's
            var now = Raw(camera);
            _latched.Shoot |= now.Shoot;
            _latched.Pass |= now.Pass;
            _latched.Saucer |= now.Saucer;
            _latched.Check |= now.Check;
            _latched.Poke |= now.Poke;
            _latched.Lift |= now.Lift;
            _latched.Block |= now.Block;
            SwitchPressed |= now.Switch;
        }

        /// <summary>The state for one tick: sticks as they are now, buttons held now or pressed since the last tick.</summary>
        public PadState Take(Camera camera)
        {
            var now = Raw(camera);
            var s = new PadState
            {
                Move = Coords.StickToRink(now.Move, camera.transform),
                AimAt = now.AimAt,
                StickMode = now.StickMode,
                Stick = now.StickMode ? Coords.StickToRink(now.Stick, camera.transform) : Vec2.Zero,
                Backskate = now.Backskate,
                Protect = now.Protect,
                CallForPuck = now.Call,
                Shoot = now.Shoot || _latched.Shoot,
                Pass = now.Pass || _latched.Pass,
                Saucer = now.Saucer || _latched.Saucer,
                Check = now.Check || _latched.Check,
                Poke = now.Poke || _latched.Poke,
                Lift = now.Lift || _latched.Lift,
                Block = now.Block || _latched.Block,
            };
            _latched = default;
            return s;
        }

        private struct RawPad
        {
            public Vector2 Move, Stick;
            public Vec2? AimAt;
            public bool StickMode;
            public bool Shoot, Pass, Saucer, Check, Poke, Lift, Block, Backskate, Protect, Call, Switch;
        }

        private RawPad Raw(Camera? camera)
        {
            var r = new RawPad();
            var pad = Gamepad.current;
            if (pad != null)
            {
                r.Move = pad.leftStick.ReadValue();
                var rs = pad.rightStick.ReadValue();
                if (rs.magnitude > 0.15f)
                {
                    r.StickMode = true;
                    r.Stick = Vector2.ClampMagnitude(rs, 1);
                }
                r.Shoot = pad.rightTrigger.ReadValue() > 0.4f;
                r.Pass = pad.buttonSouth.isPressed;
                r.Check = pad.buttonEast.isPressed;
                r.Poke = pad.buttonWest.isPressed;
                r.Call = pad.buttonNorth.isPressed;
                r.Lift = pad.leftShoulder.isPressed;
                r.Protect = pad.leftStickButton.isPressed;
                r.Block = pad.dpad.down.isPressed;
                r.Backskate = pad.leftTrigger.ReadValue() > 0.4f;
                r.Switch = pad.rightShoulder.wasPressedThisFrame;
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                var k = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1;
                if (k.sqrMagnitude > 0) r.Move = k.normalized;
                r.Check |= kb.spaceKey.isPressed;
                r.Protect |= kb.leftShiftKey.isPressed;
                // (Not Ctrl in a browser: Ctrl and W closes the page.)
                r.Backskate |= kb.xKey.isPressed || (Site.Here == null && kb.leftCtrlKey.isPressed);
                r.Call |= kb.qKey.isPressed;
                r.Saucer |= kb.rKey.isPressed;
                r.Poke |= kb.fKey.isPressed;
                r.Lift |= kb.cKey.isPressed;
                r.Block |= kb.bKey.isPressed;
                r.Switch |= kb.tabKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame;
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                r.Pass |= mouse.leftButton.isPressed;
                r.Shoot |= mouse.rightButton.isPressed;
                if (_mouseStickHeld)
                {
                    r.StickMode = true;
                    r.Stick = _mouseStick;
                    r.AimAt = _frozenAim;
                }
                else if (camera != null) r.AimAt = OnIce(camera, mouse.position.ReadValue());
            }
            StickMode = r.StickMode;
            ScreenStick = r.StickMode ? r.Stick : Vector2.zero;
            return r;
        }

        /// <summary>
        /// Middle button held: the cursor locks where it is (that spot stays the aim) and the mouse's
        /// movement moves a virtual stick, clamped to its circle. It stays where you leave it, so you
        /// can hold the puck out wide; letting go of the button lets go of the stick.
        /// </summary>
        private void MouseStick(Mouse mouse, Camera? camera)
        {
            var held = mouse.middleButton.isPressed;
            if (held && !_mouseStickHeld)
            {
                _frozenAim = camera != null ? OnIce(camera, mouse.position.ReadValue()) : null;
                _mouseStick = Vector2.zero;
                // (A browser would put a message over the game each time.)
                if (Site.Here == null) Cursor.lockState = CursorLockMode.Locked;
            }
            else if (!held && _mouseStickHeld)
            {
                _mouseStick = Vector2.zero;
                Cursor.lockState = CursorLockMode.None;
            }
            _mouseStickHeld = held;
            if (!held) return;
            var scale = StickPixels * Mathf.Max(0.5f, Screen.height / 1080f);
            _mouseStick = Vector2.ClampMagnitude(_mouseStick + mouse.delta.ReadValue() / scale, 1);
        }

        /// <summary>Where a screen point lands on the ice, in rink coordinates, if it does.</summary>
        public static Vec2? OnIce(Camera camera, Vector2 screen)
        {
            var ray = camera.ScreenPointToRay(screen);
            if (ray.direction.y > -1e-4f) return null;
            var t = -ray.origin.y / ray.direction.y;
            return Coords.ToCore(ray.origin + ray.direction * t);
        }
    }
}
