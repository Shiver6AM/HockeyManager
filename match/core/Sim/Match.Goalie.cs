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
    /// close games, and he goes out for a dumped-in puck, in front of his net or behind it, when he has the time. A
    /// person has him while he has the puck.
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
            var tapped = _skilled.Length == 0 ? 0 : (Holder(Skill.SettleDown, g.Side)?.Feats.Tapped ?? 0);
            for (var i = _goals.Count - 1; i >= 0; i--)
            {
                var ago = now - ((_goals[i].Period - 1) * length + _goals[i].Time);
                if (ago > 2 * RattleSeconds) break;
                if (_skilled.Length > 0) ago /= Rattles(g, _goals[i].Scorer);
                if (tapped > 0 && now - ago < tapped) ago += Math.Max(0, now - tapped); // somebody went over to him: it goes twice as fast from there
                if (ago > RattleSeconds) continue;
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
        public const double GoalieSkate = 5.6, GoaliePush = 17;
        private readonly List<Vec3> _goaliePath = new List<Vec3>();

        /// <summary>The trapezoid behind the net: the only place behind the goal line a goalie may play the puck.</summary>
        public static bool InTrapezoid(Vec2 p)
        {
            var past = Math.Abs(p.X) - RinkGeometry.GoalLineX;
            return past > 0 && Math.Abs(p.Y) < 3.35 + 0.27 * past;
        }

        /// <summary>How far in front of his goal line he steps out to stop a puck, and how far to either side of the middle (metres).</summary>
        public const double StepsOut = 7.5, StepsAcross = 6;
        /// <summary>Hardest puck he goes out to stop: behind his net, where it comes off the boards, and in front with his body behind his stick (m/s).</summary>
        public const double StopsBehind = 7, StopsInFront = 15;
        /// <summary>One of theirs this near the front of his net keeps him in it (metres).</summary>
        public const double Challenger = 9;
        /// <summary>He leaves it for one of his own who'll be there no later than this after him (seconds).</summary>
        public const double LeavesIt = 0.8;
        /// <summary>A puck going by this close in front of his net is no puck to leave it for (metres out, and either side).</summary>
        private const double FrontOut = 6, FrontAcross = 5;

        /// <summary>
        /// The spot, in front of his net or behind it, where he can stop a loose puck comfortably before anyone on the
        /// other team gets there, or null to stay home. He goes for one the other team has put in, or one lying dead; what his own men
        /// are moving or can get themselves is theirs. And he never leaves for one that's crossing in front of him.
        /// </summary>
        private Vec2? GoaliePuckSpot(PlayerState g)
        {
            if (InShootout || Puck.Carrier >= 0 || Puck.InNet || (Shot.Active && Shot.OnNet) || Puck.ReleasedBy == g.Index) return null;
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            double Out(Vec2 p) => Vec2.Dot(p - net.GoalCentre, net.Facing);
            if (Out(Puck.Position.XY) > 45) return null;
            var ours = Puck.LastTouch >= 0 && _players[Puck.LastTouch].Side == g.Side;
            if (ours && !g.GoalieOut && Puck.Velocity.XY.Length > 2.5) return null;
            // Somebody in front of his net: he stays there with him.
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side != g.Side && Vec2.Distance(q.Position + q.Velocity * 0.4, net.GoalCentre) < (g.GoalieOut ? 0.6 * Challenger : Challenger)) return null;
            PuckPrediction.Predict(Puck.Position, Puck.Velocity, false, 150, _goaliePath, feel: Feel);
            var margin = g.GoalieOut ? 0.4 : 1.2; // once he's gone, he doesn't change his mind over nothing
            Vec2? front = null;
            var spare = 0.0;
            var going = Puck.Velocity.XY;
            var atHim = -Vec2.Dot(going, net.Facing) > 1.5 * Math.Abs(going.Y); // put in on him, not across
            // Time yet: he watches it come before he leaves.
            Vec2? Go(Vec2? spot) => g.GoalieOut || spare <= 0.7 ? spot : null;
            for (var i = 0; i < _goaliePath.Count; i++)
            {
                var at = _goaliePath[i].XY;
                if ((at.X > 0) != (net.GoalCentre.X > 0) || InNetBox(net, at, 0.1)) continue;
                var u = Out(at);
                var before = u > 1 && u < StepsOut && Math.Abs(at.Y) < StepsAcross;
                if (!before && !InTrapezoid(at))
                {
                    // It's going by in front, too quick for him to meet: he stays with it.
                    if (u > 0 && u < FrontOut && Math.Abs(at.Y) < FrontAcross && (front == null || !atHim)) return null;
                    continue;
                }
                var resting = i == _goaliePath.Count - 1;
                var speed = resting ? 0 : Vec2.Distance(at, _goaliePath[i + 1].XY) / (3 * CoreInfo.Dt);
                var here = _goaliePath[i].Z < 0.5 && speed < (before ? StopsInFront : StopsBehind);
                var way = GoalieWay(net, g.Position, at);
                var mine = (Vec2.Distance(g.Position, way) + Vec2.Distance(way, at)) / GoalieSkate + (g.GoalieOut ? 0 : 0.3);
                if (here && (resting || mine <= i * 3 * CoreInfo.Dt + 0.2))
                {
                    var then = Math.Max(mine, i * 3 * CoreInfo.Dt);
                    foreach (var q in _players)
                    {
                        if (!q.OnIce || q.IsGoalie || q.DownTicks > 0) continue;
                        var his = Vec2.Distance(q.Position, at) / q.Skating.TopSpeed;
                        if (q.Side != g.Side ? his < then + margin : !g.GoalieOut && !q.Changing && his < then + LeavesIt) return null;
                    }
                    // In front he waits for it as near home as he can, but clear of his crease.
                    if (front == null || (before && u > 3.4)) (front, spare) = (at, then - mine);
                    if (!before || resting) return Go(front);
                    continue;
                }
                if (before && front == null && !atHim && u < FrontOut && Math.Abs(at.Y) < FrontAcross) return null; // it gets to his front before he can meet it
            }
            return Go(front);
        }

        /// <summary>He's outside his crease with the puck: no place to stand holding it.</summary>
        private bool FarFromHome(PlayerState g) =>
            Vec2.Distance(g.Position, RinkGeometry.Net(-AttackSign(g.Side)).GoalCentre) > 2.6;

        // ------------------------------------------------------------------ a person has him

        /// <summary>A person can hold it this long (ticks) before he has to do something with it: on his stick, and in his glove or under it.</summary>
        public const int KeeperTicks = 240, KeeperHoldTicks = 78;
        /// <summary>He skates with it no further out than this from his goal line (metres).</summary>
        public const double KeeperRoams = 16;

        /// <summary>A person has this goalie: he has the puck, and somebody is steering him.</summary>
        public bool Steered(PlayerState g) => g.IsGoalie && Puck.Carrier == g.Index && !InShootout && g.Intent.Has(IntentButtons.Direct);

        /// <summary>
        /// With a person steering him he skates where he's told, passes or clears where he's told, or covers it for the whistle
        /// (<see cref="IntentButtons.Protect"/>). A puck in his glove goes down on the ice once he moves.
        /// </summary>
        private void SteerGoalie(PlayerState g, NetGeometry net)
        {
            var move = g.Intent.Move;
            if (move.Length > 0.3 && g.Keeper.Hold != HoldKind.Stick) (g.Keeper.Hold, _froze) = (HoldKind.Stick, false);
            var wish = move * GoalieSkate;
            // He can't go out past his own territory with it, nor into a corner.
            var next = g.Position + wish * 0.15;
            if (Vec2.Dot(next - net.GoalCentre, net.Facing) > KeeperRoams && Vec2.Dot(wish, net.Facing) > 0) wish -= net.Facing * Vec2.Dot(wish, net.Facing);
            if (Vec2.Dot(next - net.GoalCentre, net.Facing) < 0 && !InTrapezoid(next)) wish = Vec2.Zero;
            g.Velocity += (wish - g.Velocity).ClampLength(GoaliePush * CoreInfo.Dt);
            var at = net.KeepOut(g.Position + g.Velocity * CoreInfo.Dt, 0.45, out var way);
            var into = Vec2.Dot(g.Velocity, way);
            if (into < 0) g.Velocity -= way * into;
            g.Position = RinkGeometry.ClampInside(at, g.Radius);
            var look = move.Length > 0.3 ? move : g.Velocity.Length > 1 ? g.Velocity : net.Facing;
            g.Facing = Skating.Normalize(Skating.TurnToward(g.Facing, look.Angle, 9 * CoreInfo.Dt));
        }

        /// <summary>What he does with it for a person this tick. False if nothing, and he has had it too long.</summary>
        private bool PlayAsTold(PlayerState g)
        {
            var asked = g.Intent.Action;
            var fresh = asked != g.LastRequest;
            g.LastRequest = asked;
            if (fresh && asked != ActionKind.None)
            {
                var spec = ActionSpec.Of(asked);
                var aim = g.Intent.Aim;
                if (aim.Length > 0.05 && (spec.IsPass || asked == ActionKind.Dump))
                {
                    var speed = spec.IsPass ? spec.PassSpeed(null, aim.Length) : KeeperClears;
                    var lift = spec.MinLift + (spec.MaxLift - spec.MinLift) * g.Intent.LoftFraction;
                    ClearFrom(g, aim, speed * DetMath.Cos(lift));
                    Puck.Velocity = new Vec3(Puck.Velocity.XY, speed * DetMath.Sin(lift));
                    return true;
                }
            }
            if (g.Intent.Has(IntentButtons.Protect) && !FarFromHome(g) && Puck.CarryTicks > 6)
            {
                Puck.Velocity = Vec3.Zero;
                Stop(StoppageReason.Frozen, EndDot(g.Side, Puck.Position.Y));
                return true;
            }
            return Puck.CarryTicks < (_froze ? KeeperHoldTicks : KeeperTicks);
        }

        /// <summary>How hard he fires it out when a person tells him to get rid of it, m/s.</summary>
        public const double KeeperClears = 22;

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
            // Out in front, never back past his own net: up the boards.
            if (Math.Abs(Puck.Position.X) < RinkGeometry.GoalLineX) ClearFrom(g, new Vec2(end * (RinkGeometry.GoalLineX - 13), side * RinkGeometry.HalfWidth) - Puck.Position.XY, 17);
            else ClearFrom(g, new Vec2(end * (RinkGeometry.GoalLineX + 2), side * 9) - Puck.Position.XY, 13);
        }

        private void ClearFrom(PlayerState g, Vec2 to, double speed)
        {
            Puck.Carrier = -1;
            Puck.Position = new Vec3(Puck.Position.XY, 0);
            g.Keeper.Hold = HoldKind.None;
            Puck.Velocity = new Vec3(to.Normalized() * speed, 0);
            Puck.LastTouch = g.Index;
            Puck.ReleasedBy = g.Index;
            Puck.ReleaseTicks = ReleaseGraceTicks;
        }
    }
}
