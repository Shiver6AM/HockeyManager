using System;
using System.Collections.Generic;

namespace HockeyGM.Match.View
{
    /// <summary>A gamepad's buttons, by where they are on an Xbox pad.</summary>
    [Flags]
    public enum PadKeys
    {
        None = 0,
        A = 1,
        B = 2,
        X = 4,
        Y = 8,
        LB = 16,
        RB = 32,
        LT = 64,
        RT = 128,
        LeftStick = 256,
        RightStick = 512,
        Up = 1024,
        Down = 2048,
        Left = 4096,
        Right = 8192,
        Start = 16384,
        Select = 32768,
    }

    /// <summary>What a person can ask of his skater with a button.</summary>
    [Flags]
    public enum PadActs
    {
        None = 0,
        Shoot = 1,
        Pass = 2,
        Saucer = 4,
        Check = 8,
        Poke = 16,
        Lift = 32,
        Block = 64,
        Backskate = 128,
        Protect = 256,
        Call = 512,
        Switch = 1024,
        Hustle = 2048,
        /// <summary>Hook the puck with the toe of the blade, to drag it in.</summary>
        Toe = 4096,
        /// <summary>Flip it up over everybody: out of his end, or into theirs.</summary>
        Flip = 8192,
    }

    public enum PadScheme
    {
        /// <summary>As hockey games have it: the right stick handles the puck, shoots and hits; the right trigger passes, or picks another man.</summary>
        SkillStick,
        /// <summary>A button for everything, the same with the puck and without.</summary>
        Buttons,
    }

    /// <summary>
    /// What each button of a gamepad does. A button can mean one thing to a man with the puck and another to a man without;
    /// which it is is settled when it's pressed, and stays that way until it's let go. So a trigger held for a pass that's
    /// broken up doesn't jump to another man, and one that picked a man who then gets the puck doesn't pass it away.
    /// </summary>
    public sealed class PadLayout
    {
        private static readonly (PadKeys Key, PadActs With, PadActs Without)[][] Schemes =
        {
            new[]
            {
                (PadKeys.RT, PadActs.Pass, PadActs.Switch),
                (PadKeys.RB, PadActs.Saucer, PadActs.Poke),
                (PadKeys.LT, PadActs.Backskate, PadActs.Backskate),
                (PadKeys.LB, PadActs.Protect, PadActs.Lift),
                (PadKeys.A, PadActs.Shoot, PadActs.Shoot),
                (PadKeys.X, PadActs.Check, PadActs.Check),
                (PadKeys.B, PadActs.Flip, PadActs.Block),
                (PadKeys.Y, PadActs.Call, PadActs.Call),
                (PadKeys.LeftStick, PadActs.Hustle, PadActs.Hustle),
                (PadKeys.RightStick, PadActs.Toe, PadActs.None),
            },
            new[]
            {
                (PadKeys.RT, PadActs.Shoot, PadActs.Shoot),
                (PadKeys.A, PadActs.Pass, PadActs.Pass),
                (PadKeys.B, PadActs.Check, PadActs.Check),
                (PadKeys.X, PadActs.Poke, PadActs.Poke),
                (PadKeys.Y, PadActs.Call, PadActs.Call),
                (PadKeys.LB, PadActs.Lift, PadActs.Lift),
                (PadKeys.RB, PadActs.Switch, PadActs.Switch),
                (PadKeys.LT, PadActs.Backskate, PadActs.Backskate),
                (PadKeys.LeftStick, PadActs.Hustle, PadActs.Hustle),
                (PadKeys.RightStick, PadActs.Protect, PadActs.Protect),
                (PadKeys.Down, PadActs.Flip, PadActs.Block),
            },
        };

        /// <summary>With his gloves off, whichever layout he likes: hold on, chin down, and the two punches.</summary>
        private static readonly (PadKeys Key, PadActs With, PadActs Without)[] Fists =
        {
            (PadKeys.LT, PadActs.Check, PadActs.Check),
            (PadKeys.LB, PadActs.Check, PadActs.Check),
            (PadKeys.RT, PadActs.Protect, PadActs.Protect),
            (PadKeys.RB, PadActs.Protect, PadActs.Protect),
            (PadKeys.A, PadActs.Shoot, PadActs.Shoot),
            (PadKeys.X, PadActs.Shoot, PadActs.Shoot),
            (PadKeys.B, PadActs.Saucer, PadActs.Saucer),
            (PadKeys.Y, PadActs.Call, PadActs.Call),
        };

        public PadScheme Scheme = PadScheme.SkillStick;

        /// <summary>Flicking the right stick without the puck throws a hit, rather than a poke.</summary>
        public bool FlickHits => Scheme == PadScheme.SkillStick;

        private readonly Dictionary<PadKeys, PadActs> _held = new Dictionary<PadKeys, PadActs>();
        private PadKeys _spent;
        private bool _stickUp = true, _hustling;

        /// <summary>A menu was up: whatever is still held doesn't count until it's pressed again.</summary>
        public void Release(PadKeys held = (PadKeys)~0)
        {
            _held.Clear();
            _spent = held;
            _stickUp = _hustling = false;
        }

        /// <summary>
        /// What's being asked for now. <paramref name="pressed"/> is what was pressed since the last look, of those.
        /// <paramref name="puck"/>: he has the puck, or is about to draw for it. <paramref name="fight"/>: his gloves are off.
        /// </summary>
        public PadActs Read(PadKeys keys, bool puck, out PadActs pressed, bool fight = false)
        {
            _spent &= keys;
            keys &= ~_spent;
            var now = PadActs.None;
            pressed = PadActs.None;
            foreach (var (key, with, without) in fight ? Fists : Schemes[(int)Scheme])
            {
                if ((keys & key) == 0)
                {
                    _held.Remove(key);
                    continue;
                }
                if (!_held.TryGetValue(key, out var act))
                {
                    act = puck ? with : without;
                    _held[key] = act;
                    pressed |= act;
                }
                now |= act;
            }
            return now;
        }

        /// <summary>
        /// While a pass is on its way to him, a fresh push of the right stick asks for the one-timer: up, or back to wind up for it (to
        /// the side is only handling). Call it every frame with how far up or back the stick is.
        /// </summary>
        public bool Swings(double push, bool receiving)
        {
            if (!receiving) _stickUp = push < 0.4; // held since before the pass: not a swing
            else if (push < 0.4) _stickUp = true;
            return receiving && _stickUp && push > 0.7;
        }

        /// <summary>
        /// One click of the left stick and he skates all out until the stick is eased off. Nobody can hold a stick clicked in
        /// and steer with it. Call it every frame with how far the stick is pushed.
        /// </summary>
        public bool Hustles(bool clicked, double push)
        {
            if (push < 0.6) _hustling = false;
            else if (clicked) _hustling = true;
            return _hustling;
        }

        /// <summary>The button for this, for a man with the puck or one without; None if it has none.</summary>
        public static PadKeys KeyFor(PadScheme scheme, PadActs act, bool puck)
        {
            foreach (var (key, with, without) in Schemes[(int)scheme])
                if ((puck ? with : without) == act) return key;
            return PadKeys.None;
        }
    }
}
