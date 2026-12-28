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
    /// one-timer. Hold the middle button for the skill stick: the cursor locks and the mouse moves it.
    /// Side to side handles the puck, back winds up, up shoots; without the puck a flick pokes.
    /// Space body check, Left Shift protect the puck, X or Left Ctrl skate backward, Q call for the puck,
    /// E or Tab switch player, C stick lift, B block, R saucer pass, F poke. Either poke button held down keeps the stick out in one hand.</para>
    /// <para>Gamepad: the left stick skates and aims, the right one is the skill stick, and what the buttons do is in
    /// <see cref="PadLayout"/>. Only the device in use plays (<see cref="Device"/>): a mouse left lying beside a gamepad doesn't aim.</para>
    /// </summary>
    public sealed class PadReader
    {
        /// <summary>Mouse travel for a full skill-stick push, in pixels of a 1080-line screen.</summary>
        public float StickPixels = 150f;

        /// <summary>What a gamepad's buttons do.</summary>
        public readonly PadLayout Layout = new PadLayout();
        /// <summary>He has the puck, or is about to draw for it; and his own pass is on its way to him. The match says, before each look.</summary>
        public bool Puck, Receiving;
        /// <summary>His gloves are off.</summary>
        public bool Fighting;

        /// <summary>Presses that count even if they came and went between two ticks.</summary>
        private const PadActs Presses = PadActs.Shoot | PadActs.Pass | PadActs.Saucer | PadActs.Check | PadActs.Poke | PadActs.Lift | PadActs.Block | PadActs.Flip | PadActs.Toe;

        private RawPad _now;
        private PadActs _latched, _spent;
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
            _now = default;
            _latched = PadActs.None;
            _spent = (PadActs)~0;
            Layout.Release();
            SwitchPressed = false;
            StickMode = false;
            ScreenStick = _mouseStick = Vector2.zero;
            if (_mouseStickHeld) Cursor.lockState = CursorLockMode.None;
            _mouseStickHeld = false;
        }

        /// <summary>Call every frame.</summary>
        public void Sample(Camera? camera)
        {
            Device.Tick();
            if (!Device.Pad && Mouse.current != null) MouseStick(Mouse.current, camera); // once a frame: the delta is a frame's
            _now = Device.Pad && Device.Current is { } pad ? Read(pad) : Read(camera);
            _latched |= _now.Acts & Presses;
            StickMode = _now.StickMode;
            ScreenStick = _now.StickMode ? _now.Stick : Vector2.zero;
        }

        /// <summary>The right stick on the rink, and the spot the mouse is on, for pointing with.</summary>
        public Vec2 Points(Camera camera) => _now.StickMode ? Coords.StickToRink(_now.Stick, camera.transform) : Vec2.Zero;
        public Vec2? Spot => _now.AimAt;

        /// <summary>The state for one tick: sticks as they are now, buttons held now or pressed since the last tick.</summary>
        public PadState Take(Camera camera)
        {
            var acts = _now.Acts | _latched;
            bool On(PadActs a) => (acts & a) != 0;
            var s = new PadState
            {
                Move = Coords.StickToRink(_now.Move, camera.transform),
                AimAt = _now.AimAt,
                StickMode = _now.StickMode,
                Stick = _now.StickMode ? Coords.StickToRink(_now.Stick, camera.transform) : Vec2.Zero,
                Up = Coords.StickToRink(Vector2.up, camera.transform),
                FlickHits = _now.FlickHits,
                Backskate = On(PadActs.Backskate),
                Protect = On(PadActs.Protect),
                Hustle = On(PadActs.Hustle),
                CallForPuck = On(PadActs.Call),
                Shoot = On(PadActs.Shoot),
                Pass = On(PadActs.Pass),
                Saucer = On(PadActs.Saucer),
                Check = On(PadActs.Check),
                Poke = On(PadActs.Poke),
                Lift = On(PadActs.Lift),
                Block = On(PadActs.Block) || On(PadActs.Flip),
                Toe = On(PadActs.Toe),
            };
            _latched = PadActs.None;
            return s;
        }

        private struct RawPad
        {
            public Vector2 Move, Stick;
            public Vec2? AimAt;
            public bool StickMode, FlickHits;
            public PadActs Acts;
        }

        private RawPad Read(Gamepad pad)
        {
            Layout.Scheme = Prefs.Scheme;
            var r = new RawPad { Move = Vector2.ClampMagnitude(pad.leftStick.ReadValue(), 1), FlickHits = Layout.FlickHits };
            r.Acts = Layout.Read(Device.Keys(pad), Puck, out var pressed, Fighting);
            SwitchPressed |= (pressed & PadActs.Switch) != 0;
            // One click and he skates all out until the stick is eased off.
            r.Acts &= ~PadActs.Hustle;
            if (Layout.Hustles((pressed & PadActs.Hustle) != 0, r.Move.magnitude)) r.Acts |= PadActs.Hustle;
            var stick = Vector2.ClampMagnitude(pad.rightStick.ReadValue(), 1);
            if (Layout.Swings(Mathf.Abs(stick.y), Receiving)) r.Acts |= PadActs.Shoot;
            else if (stick.magnitude > 0.15f) (r.StickMode, r.Stick) = (true, stick);
            return r;
        }

        /// <summary>The mouse and keyboard.</summary>
        private RawPad Read(Camera? camera)
        {
            var r = new RawPad();
            void Add(bool down, PadActs act)
            {
                if (down) r.Acts |= act;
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
                Add(kb.spaceKey.isPressed, PadActs.Check);
                Add(kb.leftShiftKey.isPressed, PadActs.Hustle);
                Add(kb.zKey.isPressed, PadActs.Protect);
                // (Not Ctrl in a browser: Ctrl and W closes the page.)
                Add(kb.xKey.isPressed || (Site.Here == null && kb.leftCtrlKey.isPressed), PadActs.Backskate);
                Add(kb.qKey.isPressed, PadActs.Call);
                Add(kb.rKey.isPressed, PadActs.Saucer);
                Add(kb.fKey.isPressed, PadActs.Poke);
                Add(kb.cKey.isPressed, PadActs.Lift);
                Add(kb.bKey.isPressed, PadActs.Block);
                SwitchPressed |= kb.tabKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame;
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Add(mouse.leftButton.isPressed, PadActs.Pass);
                Add(mouse.rightButton.isPressed, PadActs.Shoot);
                if (_mouseStickHeld)
                {
                    r.StickMode = true;
                    r.Stick = _mouseStick;
                    r.AimAt = _frozenAim;
                }
                else if (camera != null) r.AimAt = OnIce(camera, mouse.position.ReadValue());
            }
            // Whatever was held through a menu doesn't count until it's let go.
            _spent &= r.Acts;
            r.Acts &= ~_spent;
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
