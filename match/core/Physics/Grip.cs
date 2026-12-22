using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Physics
{
    /// <summary>
    /// One hand on the stick or two. Players skate most of a shift with only the top hand on it: it's faster and
    /// better balanced, and a defender's stick reaches further. The second hand comes back when he's in the play:
    /// carrying the puck, expecting a pass, near a loose puck, battling a man, shooting. Everyone goes by the same
    /// rules; a person can also hold his stick out in one hand (<see cref="IntentButtons.Reach"/>).
    /// </summary>
    public static class Grip
    {
        /// <summary>Ticks for the second hand to leave the stick or get back to it.</summary>
        public const int HandTicks = 9;
        /// <summary>He wants a hand free this long before he takes it off: no fidgeting.</summary>
        public const int Settle = 18;
        /// <summary>How much further the blade reaches with one hand, metres.</summary>
        public const double ExtraReach = 0.35;
        /// <summary>He can hold it out this far to either side of the way he faces.</summary>
        public const double Sweep = 1.9;
        /// <summary>A puck faster than this, relative to him, is only knocked down by a stick in one hand.</summary>
        public const double OneHandCatch = 9.0;
        /// <summary>A teammate this near with the puck may pass to him at any moment.</summary>
        public const double PassRange = 15.0;
        /// <summary>The carrier is his to deal with inside this: stick out in the lane.</summary>
        public const double GapRange = 6.5;

        /// <summary>One hand is enough for what he's doing. <paramref name="now"/>: he has a reason not to wait.</summary>
        public static bool Wants(Sim.Match m, PlayerState p, out bool now)
        {
            now = true;
            if (p.IsGoalie || p.DownTicks > 0) return false;
            if (p.Action == ActionKind.PokeCheck || p.GloveTicks > 0) return true;
            if (p.Action != ActionKind.None) return false;
            if (m.Phase == MatchPhase.Stoppage) { now = false; return true; }
            if (m.Phase != MatchPhase.Play && m.Phase != MatchPhase.Shootout) return false;
            var puck = m.Puck.Position.XY;
            var speed = p.Velocity.Length;
            var away = Vec2.Distance(p.Position, puck);
            if (m.Puck.Carrier == p.Index)
            {
                if (p.Intent.Has(IntentButtons.Protect)) return true; // the other arm holds the man off
                now = false;
                if (p.Intent.Has(IntentButtons.Stick) || p.Intent.Has(IntentButtons.Shoot)) { now = true; return false; }
                // Away on his own in open ice he pushes it ahead of him and runs.
                return speed > 0.75 * p.Skating.TopSpeed && Nearest(m, p) > 3.5 && p.Position.X * m.AttackSign(p.Side) < 8;
            }
            if (p.Intent.Has(IntentButtons.Reach)) return true;
            if (p.Intent.Has(IntentButtons.Stick) || p.Intent.Has(IntentButtons.CallForPuck)) return false;
            if (m.Puck.Carrier < 0 && away < 7) return false;
            now = false;
            if (p.Changing) return true;
            var ours = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier].Side == p.Side : m.Puck.LastTouch >= 0 && m.Players[m.Puck.LastTouch].Side == p.Side;
            if (ours)
            {
                // Open for a pass, or a long way behind the play getting back into it.
                return away > PassRange && speed > 2.5;
            }
            if (m.Puck.Carrier < 0) return speed > 3.0;
            if (away < 1.4 || Battling(m, p)) { now = true; return false; } // body to body, or tying a man up in front
            if (away < GapRange && Facing(p, puck) < 1.3) return true;
            // Covering someone else: stick on the ice in one hand in a lane, unless he's in front of his net, where a rebound may land.
            return speed > 3.0 || Vec2.Distance(p.Position, OwnGoal(m, p)) > 6;
        }

        /// <summary>Move the hand on or off, once a tick.</summary>
        public static void Step(Sim.Match m, PlayerState p)
        {
            var wants = Wants(m, p, out var now);
            p.GripWait = wants ? Math.Min(Settle, p.GripWait + 1) : 0;
            var free = wants && (now || p.GripWait >= Settle);
            p.HandOff = Math.Max(0, Math.Min(HandTicks, p.HandOff + (free ? 1 : -1)));
        }

        /// <summary>
        /// A defender with the carrier in front of him holds his stick out in one hand toward the puck.
        /// Null if he isn't doing that.
        /// </summary>
        public static Vec2? InTheLane(Sim.Match m, PlayerState p)
        {
            if (p.IsGoalie || p.HandOff < HandTicks || p.Action != ActionKind.None || m.Puck.Carrier < 0 || m.Players[m.Puck.Carrier].Side == p.Side) return null;
            var puck = m.Puck.Position.XY;
            return Vec2.Distance(p.Position, puck) < GapRange && Facing(p, puck) < 1.3 ? puck : (Vec2?)null;
        }

        /// <summary>
        /// The stick held out in one hand: <paramref name="aim"/> in his own frame, a length of 1 as far as he can reach.
        /// </summary>
        public static Vec2 Spot(PlayerState p, Vec2 aim)
        {
            var f = Vec2.FromAngle(p.Facing);
            var side = new Vec2(-f.Y, f.X) * p.Hand;
            var to = Within(p, f * aim.X + side * aim.Y, Sweep);
            var far = (p.Reach + ExtraReach) * p.HandOff / HandTicks + p.Reach * (HandTicks - p.HandOff) / HandTicks;
            return p.Position + to * Math.Max(Stick.BodyClearance + 0.3, far * Math.Min(1, aim.Length));
        }

        /// <summary>The direction, turned back to within <paramref name="most"/> of the way he faces.</summary>
        public static Vec2 Within(PlayerState p, Vec2 dir, double most)
        {
            var f = Vec2.FromAngle(p.Facing);
            if (dir.LengthSquared < 1e-9) return f;
            var off = Skating.AngleBetween(f, dir);
            return Math.Abs(off) <= most ? dir.Normalized() : Vec2.FromAngle(p.Facing + Math.Sign(off) * most);
        }

        private static double Facing(PlayerState p, Vec2 at) => Math.Abs(Skating.AngleBetween(Vec2.FromAngle(p.Facing), at - p.Position));

        /// <summary>How far the nearest opponent (not the goalie) is.</summary>
        private static double Nearest(Sim.Match m, PlayerState p)
        {
            var near = double.MaxValue;
            foreach (var q in m.Players)
                if (q.OnIce && !q.IsGoalie && q.Side != p.Side) near = Math.Min(near, Vec2.Distance(q.Position, p.Position));
            return near;
        }

        private static Vec2 OwnGoal(Sim.Match m, PlayerState p) => Rink.RinkGeometry.Net(-m.AttackSign(p.Side)).GoalCentre;

        /// <summary>In front of his own net with a man on him.</summary>
        private static bool Battling(Sim.Match m, PlayerState p) =>
            Vec2.Distance(p.Position, OwnGoal(m, p)) < 6 && Nearest(m, p) < 1.8;
    }
}
