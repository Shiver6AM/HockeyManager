using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// One man against the goalie (stage 15.13): what he does with it. He shoots, or he shows it on one side and takes it
    /// across to the other. Nothing decides whether it works but whether the goalie gets there.
    /// </summary>
    internal struct Breakaway
    {
        public enum Move : byte { None, Shoot, Backhand, Forehand }

        /// <summary>He's in alone: nobody between him and the goalie, nobody on him, and near enough for it.</summary>
        public static bool Alone(Sim.Match m, PlayerState p)
        {
            var net = RinkGeometry.Net(m.AttackSign(p.Side));
            var out_ = Vec2.Dot(p.Position - net.GoalCentre, net.Facing);
            if (out_ < 2 || out_ > 11 || Math.Abs(p.Position.Y) > 5 || Vec2.Dot(p.Velocity, net.Facing) > -3) return false;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0) continue;
                if (Vec2.Distance(q.Position, p.Position) < 2.2) return false;
                if (Vec2.Dot(q.Position - net.GoalCentre, net.Facing) < out_ - 0.5 && Math.Abs(q.Position.Y - p.Position.Y * 0.5) < 3.5) return false;
            }
            return true;
        }

        private Move _move;
        private double _at, _wide;
        private int _across;

        public void Reset() => _move = Move.None;

        /// <summary>Good hands go for the deke, a good shot shoots.</summary>
        private void Choose(PlayerState p, Rng rng)
        {
            var r = p.Setup.Skater;
            var hands = 0.25 + ActionSpec.Scale(r?.Handling ?? 50);
            var shot = 0.25 + ActionSpec.Scale(r?.Shooting ?? 50);
            _move = rng.Chance(hands / (hands + shot)) ? (rng.Chance(0.6) ? Move.Backhand : Move.Forehand) : Move.Shoot;
            _at = _move == Move.Shoot ? rng.Range(4.5, 7.5) : rng.Range(4.2, 5.4); // from here he lets it go, or starts across
            _wide = rng.Range(1.0, 3.5) * (rng.Chance(0.5) ? 1 : -1);
            _across = 0;
        }

        public SkaterIntent Play(Sim.Match m, PlayerState p, Rng rng)
        {
            if (_move == Move.None) Choose(p, rng);
            var net = RinkGeometry.Net(m.AttackSign(p.Side));
            var out_ = Math.Abs(net.GoalCentre.X - p.Position.X);
            var forehand = p.Hand * -net.Facing.X; // the side of the rink (y) his forehand is on as he goes in
            if (p.Action != ActionKind.None) return SkaterIntent.Skate(p.Velocity, 0.7);

            // In off the middle, so the goalie has to come across with him, and slower the nearer he gets.
            var to = new Vec2(net.GoalCentre.X, 0);
            if (out_ > 14) to = new Vec2(net.GoalCentre.X + net.Facing.X * 12, _wide);
            else if (_move != Move.Shoot) to = net.GoalCentre + net.Facing * 1.5 + new Vec2(0, 0.5 * Showing(forehand));
            var way = (to - p.Position).Normalized();
            var pace = out_ > 14 ? 0.95 : out_ > 8 ? 0.8 : 0.65;

            if (_move == Move.Shoot)
            {
                if (out_ > _at) return SkaterIntent.Skate(way, pace);
                var kind = rng.Chance(0.2) ? ActionKind.WristShot : ActionKind.SnapShot;
                var (aim, loft) = Decisions.ShotTarget(m, p, kind, rng);
                return SkaterIntent.Skate(way, 0.6).WithAction(kind, aim, loft);
            }
            if (out_ > 9) return SkaterIntent.Skate(way, pace);
            if (out_ > _at) return SkaterIntent.Skate(way, pace, IntentButtons.Stick).WithAction(ActionKind.None, new Vec2(0.55, _move == Move.Backhand ? 0.8 : -0.6)); // shows it there
            // Across, and up on the other side.
            var side = -Showing(forehand);
            _across++;
            var over = (net.GoalCentre + net.Facing * 1.2 + new Vec2(0, side * 1.7) - p.Position).Normalized();
            if (_across < AcrossTicks && out_ > 1.6)
                return SkaterIntent.Skate(over, 0.75, IntentButtons.Stick).WithAction(ActionKind.None, new Vec2(0.5, _move == Move.Backhand ? -0.75 : 0.9));
            var shot = _move == Move.Backhand ? ActionKind.Backhand : ActionKind.SnapShot;
            var from = Decisions.ReleasePoint(p, shot);
            var at = new Vec2(net.GoalCentre.X, side * 0.68);
            var spec = ActionSpec.Of(shot);
            var high = Decisions.LoftFor(spec, spec.ShotSpeed(p.Setup.Skater, p.Energy), Vec2.Distance(from, at), rng.Chance(0.6) ? 0.8 : 0.3);
            return SkaterIntent.Skate(over, 0.6).WithAction(shot, (at - from).Normalized(), high);
        }

        /// <summary>The side (y) he shows it on first.</summary>
        private double Showing(double forehand) => _move == Move.Backhand ? forehand : -forehand;

        /// <summary>He has it across by now.</summary>
        private const int AcrossTicks = 11;
    }
}
