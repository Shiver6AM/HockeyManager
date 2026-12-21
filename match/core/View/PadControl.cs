using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>A controller's state for one tick, already turned into rink directions (the camera does that).</summary>
    public struct PadState
    {
        /// <summary>Left stick: skating direction and effort, length up to 1, rink coordinates.</summary>
        public Vec2 Move;
        public bool Shoot;
        public bool Pass;
        public bool Saucer;
        public bool Check;
        public bool Poke;
        public bool Lift;
        public bool Block;
        public bool Backskate;
    }

    /// <summary>
    /// Stage 4's simple controls for one skater, turning a controller into the same
    /// <see cref="SkaterIntent"/> the AI uses. Shoot: tap for a wrist shot, hold for a slap shot, at
    /// the net you attack (the stick's sideways push picks the side); without the puck it's a
    /// one-timer. Pass: to the teammate the stick points at (or the nearest), hard enough for the
    /// distance. Stage 8 replaces this with the full control scheme.
    /// </summary>
    public sealed class PadControl
    {
        /// <summary>Hold shoot at least this long for a slap shot.</summary>
        public const int SlapHoldTicks = 15;
        public const double ShotLoft = 0.25;

        private PadState _prev;
        private int _shootHeld;

        public SkaterIntent Produce(Sim.Match m, int player, PadState pad)
        {
            var me = m.Players[player];
            var buttons = pad.Backskate ? IntentButtons.Backskate : IntentButtons.None;
            var move = pad.Move.ClampLength(1);
            var action = ActionKind.None;
            var aim = Vec2.Zero;
            var loft = 0.0;
            var hasPuck = m.Puck.Carrier == player;

            // Shooting fires on release, so the hold time can choose the shot.
            if (pad.Shoot) _shootHeld++;
            if (pad.Shoot && !_prev.Shoot && !hasPuck)
            {
                action = ActionKind.OneTimer;
                (aim, loft) = ShotAim(m, me, pad);
            }
            else if (!pad.Shoot && _prev.Shoot && hasPuck)
            {
                action = _shootHeld >= SlapHoldTicks ? ActionKind.SlapShot : ActionKind.WristShot;
                (aim, loft) = ShotAim(m, me, pad);
            }
            if (!pad.Shoot) _shootHeld = 0;

            if (action == ActionKind.None)
            {
                if (Pressed(pad.Pass, _prev.Pass) && hasPuck) (action, aim, loft) = PassTo(m, me, pad.Move, ActionKind.ForehandPass);
                else if (Pressed(pad.Saucer, _prev.Saucer) && hasPuck) (action, aim, loft) = PassTo(m, me, pad.Move, ActionKind.SaucerPass);
                else if (Pressed(pad.Check, _prev.Check)) action = ActionKind.BodyCheck;
                else if (Pressed(pad.Poke, _prev.Poke)) action = ActionKind.PokeCheck;
                else if (Pressed(pad.Lift, _prev.Lift)) action = ActionKind.StickLift;
                else if (Pressed(pad.Block, _prev.Block)) action = ActionKind.ShotBlock;
                if (action != ActionKind.None && aim.Length < 1e-6) aim = Vec2.FromAngle(me.Facing);
            }
            _prev = pad;
            return new SkaterIntent(SkaterIntent.Quantize(move.X), SkaterIntent.Quantize(move.Y), 0, 0, buttons).WithAction(action, aim, loft);
        }

        private static bool Pressed(bool now, bool before) => now && !before;

        /// <summary>At the middle of the net he attacks, pushed toward a post by the stick's sideways lean.</summary>
        private static (Vec2 aim, double loft) ShotAim(Sim.Match m, PlayerState me, PadState pad)
        {
            var net = RinkGeometry.Net(m.AttackSign(me.Side));
            var side = Math.Max(-1, Math.Min(1, pad.Move.Y)) * 0.6;
            var target = net.GoalCentre + new Vec2(0, side);
            return ((target - me.Blade).Normalized(), ShotLoft);
        }

        /// <summary>
        /// The teammate the stick points at (or the nearest one), with power for the distance. Returns the
        /// pass type unchanged; the aim's length is its power.
        /// </summary>
        public static (ActionKind kind, Vec2 aim, double loft) PassTo(Sim.Match m, PlayerState me, Vec2 stick, ActionKind kind)
        {
            PlayerState? best = null;
            var bestScore = double.MaxValue;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.Side != me.Side || q.IsGoalie || q.Index == me.Index) continue;
                var to = q.Blade - me.Blade;
                var dist = to.Length;
                var score = dist;
                if (stick.Length > 0.3)
                {
                    var off = Math.Abs(Physics.Skating.AngleBetween(stick, to));
                    score = off * 20 + dist * 0.3;
                }
                if (score < bestScore)
                {
                    bestScore = score;
                    best = q;
                }
            }
            if (best == null) return (kind, Vec2.FromAngle(me.Facing) * 0.6, 0);
            var d = best.Blade - me.Blade;
            var power = Math.Max(0.3, Math.Min(1, d.Length / 28));
            return (kind, d.Normalized() * power, kind == ActionKind.SaucerPass ? 0.3 : 0);
        }
    }
}
