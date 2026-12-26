using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// A guest's own skater, drawn where his controls have him already, not where the host last said (stage S13). It skates him on
    /// from there through the controls that aren't in the game yet. Only the drawing changes: when the game says otherwise (a hit, a
    /// turnover) he's eased to where he really is. Everyone else is drawn as the game has them, a moment ago.
    /// </summary>
    public sealed class Ahead
    {
        /// <summary>A mistake this large is a jump (metres); a smaller one is gone in about this long (seconds).</summary>
        private const double Jump = 3, Ease = 0.12;

        private PlayerState? _him;
        private int _who = -1, _drawn;
        private Vec2 _off, _was;
        private bool _known;

        /// <summary>How far he was drawn from where he turned out to be, before easing: the last correction, in metres.</summary>
        public double Corrected { get; private set; }

        /// <summary>Move the guest's skater in a frame just captured from his game. Call it once for each tick drawn.</summary>
        public void Draw(Guest guest, MatchFrame frame)
        {
            var game = guest.Game!;
            var who = game.People[guest.Person].Controlled;
            var m = game.Match;
            if (who != _who) (_who, _known, _him, _off) = (who, false, who < 0 ? null : new PlayerState(who, m.Players[who].Side, m.Players[who].Setup, false), Vec2.Zero);
            if (_him == null || m.Phase != MatchPhase.Play)
            {
                (_known, _off, Corrected) = (false, Vec2.Zero, 0);
                return;
            }
            var real = m.Players[who];
            var him = _him;
            (him.Position, him.Velocity, him.Facing, him.Energy) = (real.Position, real.Velocity, real.Facing, real.Energy);
            (him.DownTicks, him.StumbleTicks, him.Rocked, him.Knock) = (real.DownTicks, real.StumbleTicks, real.Rocked, real.Knock);
            var scale = m.SpeedScale(real);
            var watch = m.Puck.Carrier == who ? (Vec2?)null : m.Puck.Position.XY;
            foreach (var (_, pad) in guest.Unplayed)
            {
                var s = pad.State;
                var buttons = IntentButtons.Direct;
                if (s.Backskate) buttons |= IntentButtons.Backskate;
                if (s.Hustle) buttons |= IntentButtons.Hustle;
                him.Intent = SkaterIntent.Skate(s.Move, s.Move.Length, buttons);
                Skating.Step(him, scale, CoreInfo.Dt, watch);
            }
            // Where he was drawn last tick, one tick on, is where he's expected: anything else is the correction to ease away.
            // (By his own controls' count: how many of them are waiting to be played goes up and down.)
            var steps = Math.Max(0, guest.Pressed - _drawn);
            _drawn = guest.Pressed;
            if (_known)
            {
                var wrong = _was + him.Velocity * (CoreInfo.Dt * steps) - him.Position;
                Corrected = wrong.Length;
                _off = _off + wrong;
                if (_off.Length > Jump) _off = Vec2.Zero;
                _off *= Math.Max(0, 1 - CoreInfo.Dt * steps / Ease);
            }
            _was = him.Position;
            _known = true;

            var f = frame.Players[who];
            var from = f.Position;
            var at = him.Position + _off;
            var turned = Skating.Normalize(him.Facing - f.Facing);
            // The stick, and the puck on it, go with him.
            Vec2 With(Vec2 x)
            {
                var d = x - from;
                var (c, n) = (DetMath.Cos(turned), DetMath.Sin(turned));
                return at + new Vec2(d.X * c - d.Y * n, d.X * n + d.Y * c);
            }
            if (frame.Carrier == who)
            {
                var puck = With(frame.Puck.XY);
                frame.Puck = new Vec3(puck.X, puck.Y, frame.Puck.Z);
            }
            f.Blade = With(f.Blade);
            f.Position = at;
            f.Facing = him.Facing;
            f.Velocity = him.Velocity;
            frame.Players[who] = f;
        }
    }
}
