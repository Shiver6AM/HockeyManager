using System;
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// Stage 10's goalie, on top of the basic one in Match.Shots: he reads a pass across and starts
    /// for the receiver before the puck gets there, his nerves show after goals against and late in
    /// close games, and he goes behind the net for a dumped-in puck when he has the time.
    /// </summary>
    public sealed partial class Match
    {
        // ------------------------------------------------------------------ nerves

        /// <summary>Goals against stay on his mind this long (game seconds), fading.</summary>
        public const double RattleSeconds = 300;

        /// <summary>
        /// Rating points off his reflexes and positioning right now: more for each recent goal
        /// against, and in the second half of the third or overtime of a one-goal game. None at `mental` 99.
        /// </summary>
        public double Nerves(PlayerState g)
        {
            var weak = 1 - ActionSpec.Scale(g.Setup.Goalie?.Mental ?? 60);
            double length = Setup.Rules.PeriodSeconds;
            var now = (Period - 1) * length + PeriodTicks / (double)CoreInfo.TickRate;
            var own = Team(g.Side).Setup.Id;
            var recent = 0.0;
            for (var i = _goals.Count - 1; i >= 0; i--)
            {
                var ago = now - ((_goals[i].Period - 1) * length + _goals[i].Time);
                if (ago > RattleSeconds) break;
                if (_goals[i].TeamId != own && _goals[i].Strength != "EN") recent += 1 - Math.Max(0, ago) / RattleSeconds;
            }
            var late = (Period > 3 || (Period == 3 && PeriodTicks > length / 2 * CoreInfo.TickRate)) && Math.Abs(Home.Score - Away.Score) <= 1;
            return weak * (6 * Math.Min(3, recent) + (late ? 4 : 0));
        }

        // ------------------------------------------------------------------ reading the pass

        /// <summary>
        /// What he plays: the puck, or with a pass on its way to a man near the net, that man: he pushes for where it's
        /// going, not after it. Good positioning reads it sooner and further; nerves blunt the read.
        /// </summary>
        private Vec2 GoalieRead(PlayerState g)
        {
            var puck = Puck.Position.XY;
            var vel = Puck.Velocity.XY;
            if (Puck.Carrier >= 0 || Shot.Active || Puck.LastTouch < 0 || _players[Puck.LastTouch].Side == g.Side || vel.Length < 6) return puck;
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            if (Vec2.Distance(puck, net.GoalCentre) > 16) return puck;
            var dir = vel.Normalized();
            PlayerState? to = null;
            var best = double.MaxValue;
            foreach (var q in _players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == g.Side || q.Index == Puck.LastTouch) continue;
                var d = q.Blade - puck;
                var along = Vec2.Dot(d, dir);
                if (along < 0.5 || along > 14 || along > best) continue;
                if (Vec2.Distance(puck + dir * along, q.Blade) > 1.2) continue;
                if (Vec2.Dot(q.Blade - net.GoalCentre, net.Facing) < 0) continue; // behind the net: no shot from there
                best = along;
                to = q;
            }
            if (to == null) return puck;
            var read = Anticipation(g);
            var saw = Puck.LooseTicks * CoreInfo.Dt - (0.18 - 0.14 * read);
            return puck + (to.Blade - puck) * (read * Math.Max(0, Math.Min(1, saw / 0.08)));
        }

        /// <summary>How far ahead of a pass he plays, 0 (follows the puck) to 1 (already on the receiver).</summary>
        public double Anticipation(PlayerState g) =>
            Math.Min(0.95, (0.55 + 0.45 * ActionSpec.Scale((g.Setup.Goalie?.Positioning ?? 60) - Nerves(g))) * Level(g.Side).GoalieRead);

        // ------------------------------------------------------------------ playing the puck

        /// <summary>His speed when he leaves the crease for a puck.</summary>
        public const double GoalieSkate = 5.0, GoaliePush = 14;
        private readonly List<Vec3> _goaliePath = new List<Vec3>();

        /// <summary>The trapezoid behind the net: the only place behind the goal line a goalie may play the puck.</summary>
        public static bool InTrapezoid(Vec2 p)
        {
            var past = Math.Abs(p.X) - RinkGeometry.GoalLineX;
            return past > 0 && Math.Abs(p.Y) < 3.35 + 0.27 * past;
        }

        /// <summary>
        /// The spot behind his net where he can stop a loose puck comfortably before anyone on the
        /// other team gets there, or null to stay home.
        /// </summary>
        private Vec2? GoaliePuckSpot(PlayerState g)
        {
            if (InShootout || Puck.Carrier >= 0 || Puck.InNet || (Shot.Active && Shot.OnNet) || Puck.ReleasedBy == g.Index) return null;
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            if (Vec2.Dot(Puck.Position.XY - net.GoalCentre, net.Facing) > 20) return null;
            PuckPrediction.Predict(Puck.Position, Puck.Velocity, false, 150, _goaliePath);
            var margin = g.GoalieOut ? 0.4 : 1.2; // once he's gone, he doesn't change his mind over nothing
            for (var i = 0; i < _goaliePath.Count; i++)
            {
                var at = _goaliePath[i].XY;
                if (!InTrapezoid(at) || (at.X > 0) != (net.GoalCentre.X > 0) || _goaliePath[i].Z > 0.5 || InNetBox(net, at, 0.1)) continue;
                var resting = i == _goaliePath.Count - 1;
                if (!resting && Vec2.Distance(at, _goaliePath[i + 1].XY) / (3 * CoreInfo.Dt) > 7) continue; // too hard to stop
                var way = GoalieWay(net, g.Position, at);
                var mine = (Vec2.Distance(g.Position, way) + Vec2.Distance(way, at)) / GoalieSkate + 0.3;
                if (!resting && mine > i * 3 * CoreInfo.Dt + 0.2) continue;
                var theirs = double.MaxValue;
                foreach (var q in _players)
                    if (q.OnIce && !q.IsGoalie && q.Side != g.Side) theirs = Math.Min(theirs, Vec2.Distance(q.Position, at) / q.Skating.TopSpeed);
                return Math.Max(mine, i * 3 * CoreInfo.Dt) + margin < theirs ? at : (Vec2?)null;
            }
            return null;
        }

        private static bool InNetBox(NetGeometry net, Vec2 p, double grow)
        {
            var d = p - net.GoalCentre;
            var u = Vec2.Dot(d, net.Facing);
            return u < grow && u > -(NetGeometry.Depth + grow) && Math.Abs(d.Y) < NetGeometry.MouthWidth / 2 + grow;
        }

        private static bool ThroughNet(NetGeometry net, Vec2 a, Vec2 b)
        {
            for (var i = 1; i < 16; i++) if (InNetBox(net, a + (b - a) * (i / 16.0), 0.15)) return true;
            return false;
        }

        /// <summary>The next point on his way to a spot: the spot, or a corner of the net if the net is in between.</summary>
        private static Vec2 GoalieWay(NetGeometry net, Vec2 from, Vec2 to)
        {
            if (!ThroughNet(net, from, to)) return to;
            var best = to;
            var least = double.MaxValue;
            foreach (var u in new[] { 0.35, -(NetGeometry.Depth + 0.35) })
            foreach (var s in new[] { 1, -1 })
            {
                var c = net.GoalCentre + net.Facing * u + new Vec2(0, s * (NetGeometry.MouthWidth / 2 + 0.35));
                if (Vec2.Distance(from, c) < 0.1 || ThroughNet(net, from, c)) continue;
                var cost = Vec2.Distance(from, c) + Vec2.Distance(c, to) + (ThroughNet(net, c, to) ? 3 : 0);
                if (cost < least) { least = cost; best = c; }
            }
            return best;
        }

        /// <summary>
        /// He has the puck behind the net: to a teammate if there's a lane, otherwise round the boards
        /// on the side away from the nearest forechecker. He can't freeze it back there.
        /// </summary>
        private void PlayFromBehind(PlayerState g)
        {
            if (PlayItOut(g)) return;
            PlayerState? near = null;
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side != g.Side && (near == null || Vec2.Distance(q.Position, g.Position) < Vec2.Distance(near.Position, g.Position))) near = q;
            var side = near == null || near.Position.Y <= g.Position.Y ? 1 : -1;
            var end = Math.Sign(g.Position.X);
            ClearFrom(g, new Vec2(end * (RinkGeometry.GoalLineX + 2), side * 9) - Puck.Position.XY, 13);
        }

        private void ClearFrom(PlayerState g, Vec2 to, double speed)
        {
            Puck.Carrier = -1;
            Puck.Velocity = new Vec3(to.Normalized() * speed, 0);
            Puck.LastTouch = g.Index;
            Puck.ReleasedBy = g.Index;
            Puck.ReleaseTicks = ReleaseGraceTicks;
        }
    }
}
