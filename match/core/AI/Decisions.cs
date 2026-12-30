using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>One thing the carrier could do, and what it's worth.</summary>
    public struct PuckOption
    {
        public ActionKind Action;
        public Vec2 Aim;
        public double Loft;
        /// <summary>For passes: the teammate it's for.</summary>
        public int To;
        public double Value;
        /// <summary>For passes: his read of the chance it gets there.</summary>
        public double Success;
        public string Label;
    }

    /// <summary>
    /// The puck carrier's choices (plan layer 4): shoot (at a spot in the net), each pass (flat,
    /// saucer, stretch), carry, protect, dump and chip. Each option is valued as the chance it
    /// works times what it's worth, less the cost if it fails. The pick is made among the best few
    /// with randomness that shrinks with offIQ, so the AI isn't robotically perfect.
    /// </summary>
    public static class Decisions
    {
        /// <summary>
        /// The shot level the carrier's choices were tuned against. How often shots go in
        /// (<see cref="ShotQuality.Scale"/>, later a difficulty slider) doesn't change how keen he is to shoot.
        /// </summary>
        public const double JudgedScale = 0.36;

        private static double Judged(double chance) => chance * (JudgedScale / ShotQuality.Scale);

        /// <summary>What an icing costs a pass that might miss (a defensive-zone faceoff, no change).</summary>
        public const double IcingCost = 0.03;

        /// <summary>What each second of holding the puck costs the carry option (so a stalled carrier does something).</summary>
        public const double HoldCost = 0.002;

        /// <summary>What a shot costs in possession given up (most shots end the possession).</summary>
        public const double ShotGivesUp = 0.0176;

        /// <summary>...and what it costs a defenceman up at the point, whose shot is for the tip and the rebound.</summary>
        public const double PointNowCost = 0.018;

        // Going for the net (0.53.0, from the owner watching: "any time they have a lane to the net or an opportunity for a shot they just
        // stop and make a stupid pass"). Everything he could do is measured by the same thing, the shot that comes of it: his own now,
        // his own from in front of the net if there's a way there, or a teammate's. Bodies in the way and a man on the shooter count the
        // same for all of them. (They only used to count against his own shot, which also paid a cost for being taken now. So a pass to
        // a covered man, or standing there with it, was always worth more.)
        /// <summary>A shot that isn't his yet is worth less for every second until it is: this many seconds take off two thirds of it.</summary>
        public const double SoonerBy = 3;
        /// <summary>The share of a teammate's shot that's left once the pass is taken and he has it on his stick.</summary>
        public const double AfterPass = 0.8;
        /// <summary>Putting it on net is worth this much by itself, with a way through and near enough: the rebound, the scramble, the whistle in their end.</summary>
        public const double OnNet = 0.030;
        /// <summary>...all of it from this near (metres) and none from so much farther out, and for each teammate in front (up to two) this much more.</summary>
        public const double OnNetWithin = 8.5, OnNetFade = 4, Rebounds = 0.004;
        /// <summary>What a shot into somebody costs, by how likely it is: it goes the other way off his shins, with everybody up the ice.</summary>
        public const double BlockCost = 0.03;
        /// <summary>...and with less of a way through than this it's a shot into a crowd, which costs up to this much more.</summary>
        public const double CrowdLane = 0.4, CrowdCost = 0.03;
        /// <summary>A team with no nose for the net thinks twice about a shot (a rookie, nearly all of this).</summary>
        public const double Hesitates = 0.06;
        /// <summary>He goes in to about here in front of the goal line (metres), and a way there at least this open (0 to 1) is a lane.</summary>
        public const double NetFront = 3.5, LaneOpen = 0.5;
        /// <summary>A lane counts from here up the ice (attack frame u).</summary>
        public const double LaneFrom = -2;
        /// <summary>What going at the net is worth over the shot at the end of it: a man backing in, a penalty, the goalie moving.</summary>
        public const double DriveWorth = 0.008;

        // The slot (from the owner's playtest: carriers skated in between the hashmarks, stopped, and passed
        // it off). There's nowhere better to carry it to, so the shot is the play, and at once.
        /// <summary>Within this of the net (metres) and in front of it, he's in the slot.</summary>
        public const double SlotDistance = 10.5;
        /// <summary>The slot's edge, as an angle off the middle (radians).</summary>
        public const double SlotAngle = 0.75;
        /// <summary>Over the next few metres out, carrying closer starts to be worth something again.</summary>
        public const double SlotFade = 5;
        /// <summary>What a second of waiting there costs: the goalie squares up and sticks close in.</summary>
        public const double SlotHoldCost = 0.045;
        /// <summary>From there a pass is for a clearly better chance, not just another one.</summary>
        public const double SlotPassCost = 0.025;
        /// <summary>How much less likely a pass into the slot is to come off than its lane looks: that's where everyone is.</summary>
        public const double SlotTraffic = 0.42;
        /// <summary>...times this at even strength for a man with room, where the room closes. On a power play a man alone there is what it's all for.</summary>
        public const double EvenTraffic = 2.2;

        /// <summary>A defenceman out past this (metres) puts it on net for the tip and the rebound...</summary>
        public const double PointDistance = 11;
        /// <summary>...which is worth this much over the shot itself.</summary>
        public const double PointShot = 0.014;
        /// <summary>...and this much more for each teammate in front of the goalie, who can't see it and may have it tipped past him.</summary>
        public const double TrafficShot = 0.010;
        /// <summary>With less of a way through than this, the point shot only hits shin pads.</summary>
        public const double PointLane = 0.36;
        /// <summary>A man covered this long (seconds) moves it: skating nowhere with a stick in his ribs isn't a choice any more.</summary>
        public const double CoveredFor = 0.45;
        /// <summary>This near the boards (metres) with a man on him, keeping it costs this much: that's how he's pinned.</summary>
        public const double WallNear = 2, WallCost = 0.02;
        /// <summary>...and on the power play this long: there's an open man somewhere, and time to find him.</summary>
        public const double CoveredPowerPlay = 1.0;

        /// <summary>Teammates in front of the net he's shooting at, in or near the shot's way: screens, and sticks for a tip.</summary>
        public static int Traffic(Sim.Match m, PlayerState p)
        {
            var net = RinkGeometry.Net(m.AttackSign(p.Side)).GoalCentre;
            var d = net - p.Position;
            var len2 = Math.Max(1, d.LengthSquared);
            var n = 0;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side != p.Side || q == p || Vec2.Distance(q.Position, net) > 6) continue;
                var t = Vec2.Dot(q.Position - p.Position, d) / len2;
                if (t > 0.3 && t < 1 && Vec2.Distance(p.Position + d * t, q.Position) < 1.5) n++;
            }
            return n;
        }

        // Getting it out of our end under pressure: a high chip off the glass that comes down in the neutral zone.
        // Lofted much more than this it goes over the glass, and that's a penalty; hit harder and flatter (a dump),
        // it runs the length of the ice, and that was 120 icings a game.
        /// <summary>How far past our blue line the clear is aimed (metres, on the boards), its power and its loft (0..1 of the chip's).</summary>
        public const double ClearPast = 6, ClearPower = 1, ClearLoft = 0.5;
        /// <summary>
        /// What it's worth: less than nothing. The other team gets two of every three, coming back at us, so it's for a man with
        /// nothing better (it was worth a little until the owner's third playtest, and there were 370 a game). Off a draw we've
        /// just won it's worth less again: everyone is where he lined up, so there's somebody to give it to.
        /// </summary>
        public const double ClearWorth = -0.0145, ClearOffDraw = 0.008;
        public const int OffDrawTicks = 3 * CoreInfo.TickRate;

        /// <summary>With this much pressure (0 to 1) he may fire it all the way down instead, and that's worth less still: often an icing.</summary>
        public const double FirePressure = 0.8;
        public const double FireWorth = -0.0172, FlipWorth = -0.0150;

        /// <summary>How much he's in the slot: 1 in it, fading to 0 outside.</summary>
        public static double InSlot(double dist, double angle) =>
            Math.Max(0, Math.Min(1, 1 - (dist - SlotDistance) / SlotFade)) * Math.Max(0, Math.Min(1, 1 - (angle - SlotAngle) / 0.25));

        /// <summary>He's in the slot of the net he attacks, in front of it.</summary>
        public static bool InSlot(Sim.Match m, PlayerState p)
        {
            var net = RinkGeometry.Net(m.AttackSign(p.Side));
            var (dist, angle) = ShotQuality.Geometry(p.Position, net);
            return InSlot(dist, angle) >= 1 && p.Position.X * net.Sign < RinkGeometry.GoalLineX;
        }

        /// <summary>What losing the puck costs a power play on top of that: the kill clears it and twenty seconds go with it.</summary>
        public const double PowerPlayLoss = 0.03;
        /// <summary>On the power play a shot from outside the slot has to beat keeping the puck: a miss is thirty seconds getting set up again.</summary>
        public const double PowerPlayShotCost = 0;
        /// <summary>On the power play a man with room skates it up and over the line rather than passing it along out there: worth this much from here (attack frame u) to just inside, until he's pressed this hard.</summary>
        public const double PowerPlayEntry = 0.12, EntryFrom = -14, EntryPress = 1.4;
        /// <summary>In overtime the puck is worth keeping: a shot from outside the slot has to beat holding on to it.</summary>
        public const double OvertimeShotCost = 0.025;
        /// <summary>How often a killer with a man right on him doesn't get all of his clear, and the least of it he gets: it goes up the wall and the points can keep it in.</summary>
        public const double ClearMuffed = 1.4, ClearMuffedPower = 0.3;

        /// <summary>What losing the puck costs, by where it's lost (attack frame u): most in our own end.</summary>
        public static double TurnoverCost(double u) => u < -RinkGeometry.BlueLineX ? 0.08 : u < RinkGeometry.BlueLineX ? 0.025 : 0.012;

        /// <summary>
        /// What having the puck at a spot is worth: in the attacking zone, about the shot chance
        /// from there; elsewhere, a little for every metre up the ice.
        /// </summary>
        public static double SpotValue(Sim.Match m, PlayerState holder, Vec2 at)
        {
            var f = new AttackFrame(m.AttackSign(holder.Side));
            var u = f.U(at);
            var advance = Advance(u);
            var net = RinkGeometry.Net(f.Sign);
            var (dist, angle) = ShotQuality.Geometry(at, net);
            if (u < RinkGeometry.BlueLineX || dist > 22 || angle > 1.3) return advance;
            // In the zone: about the shot he could take from there, plus a little for what he could still make of it.
            return advance + ShotFrom(m, holder, at) + 0.003;
        }

        /// <summary>
        /// What his shot from a spot is worth, as they're standing now: the chance it goes in, and what comes of putting it on net, by how
        /// good a way through there is and how near anybody is to him.
        /// </summary>
        public static double ShotFrom(Sim.Match m, PlayerState p, Vec2 at)
        {
            var net = RinkGeometry.Net(m.AttackSign(p.Side));
            var (dist, angle) = ShotQuality.Geometry(at, net);
            if (dist > 22 || angle > 1.3 || at.X * net.Sign > RinkGeometry.GoalLineX) return 0;
            var lane = SkaterLane(m, p.Side, at, net.GoalCentre);
            var hurry = Math.Max(0, Math.Min(1, (2.6 - Space(m, p.Side, at)) / 1.6));
            var q = Judged(ShotQuality.Chance(dist, angle, 31, 0, 0, false, p.Ratings?.Shooting ?? 50, 60, 60));
            return Math.Max(0, q * Accuracy(p, dist, angle) * lane * (1 - HurryCost * hurry) + OnNetWorth(dist, angle, lane) * (1 - 0.5 * hurry) - 0.5 * ShotGivesUp - 0.5 * BlockCost * (1 - lane)) * (0.4 + 0.6 * m.Level(p.Side).Nose);
        }

        /// <summary>What there is in putting it on net from there besides the goal.</summary>
        public static double OnNetWorth(double dist, double angle, double lane) =>
            OnNet * Math.Max(0, Math.Min(1, 1 - (dist - OnNetWithin) / OnNetFade)) * Math.Max(0, Math.Min(1, (1.25 - angle) / 0.35)) * Math.Max(0, Math.Min(1, (lane - 0.5) / 0.35));

        /// <summary>
        /// How open the straight way from where he is to a spot is, 0 to 1: how far each of them is from being in it by the time he's
        /// there. A man beside him or behind him isn't in it.
        /// </summary>
        public static double WayTo(Sim.Match m, Side side, Vec2 from, Vec2 to, int but = -1)
        {
            var d = to - from;
            var len = d.Length;
            if (len < 0.5) return 1;
            var way = d / len;
            var open = 1.0;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == side || q.DownTicks > 0 || q.Index == but) continue;
                var at = q.Position + q.Velocity * 0.3 - from;
                var along = Vec2.Dot(at, way);
                if (along < 0.4 || along > len + 1) continue;
                var off = Math.Abs(at.X * way.Y - at.Y * way.X);
                open = Math.Min(open, (off / (1.4 + 0.28 * Math.Min(along, 12)) - 0.6) / 0.6);
                if (open <= 0) return 0;
            }
            return open;
        }

        /// <summary>Where across the front of the net he could be going (metres off the middle), besides straight at it.</summary>
        private static readonly double[] Fronts = { 0, 2.2, -2.2, 4, -4 };

        /// <summary>
        /// His best way to the net: where in front of it, how open the way there is, and what the shot at the end of it is worth now.
        /// Worth nothing from too far out, or with somebody in every way there is.
        /// </summary>
        public static (Vec2 To, double Open, double Worth) LaneIn(Sim.Match m, PlayerState p, Vec2 at)
        {
            var f = new AttackFrame(m.AttackSign(p.Side));
            var u = f.U(at);
            var (to, open, worth) = (f.TheirNet, 0.0, 0.0);
            if (u < LaneFrom || u > RinkGeometry.GoalLineX - 1.5) return (to, 0, 0);
            var net = RinkGeometry.Net(f.Sign);
            foreach (var y in Fronts)
            {
                // Off to the side he goes in at his own post rather than across the whole net.
                var front = f.At(RinkGeometry.GoalLineX - NetFront, y == 0 ? at.Y * 0.2 : y);
                var far = Vec2.Distance(at, front);
                var way = WayTo(m, p.Side, at, front);
                if (way <= 0) continue;
                var (dist, angle) = ShotQuality.Geometry(front, net);
                var q = Judged(ShotQuality.Chance(dist, angle, 31, 0, 0, false, p.Ratings?.Shooting ?? 50, 60, 60)) * Accuracy(p, dist, angle);
                // Turning costs him: the way he's already going is the quicker one.
                var turn = p.Velocity.Length > 1.5 ? 1 - Vec2.Dot(p.Velocity.Normalized(), (front - at).Normalized()) : 0.5;
                var w = way * (q + OnNet + DriveWorth * Math.Min(1, far / 5)) * DetMath.Exp(-(far / (0.85 * p.Skating.TopSpeed) + 0.5 * turn) / SoonerBy);
                if (w > worth) (to, open, worth) = (front, way, w);
            }
            var nose = m.Level(p.Side).Nose;
            return (to, open * (0.5 + 0.5 * nose), worth * nose);
        }

        /// <summary>What a man could make of it from there: his shot, or the net if there's a way to it.</summary>
        public static double AttackFrom(Sim.Match m, PlayerState p, Vec2 at) => Math.Max(ShotFrom(m, p, at), LaneIn(m, p, at).Worth);

        /// <summary>
        /// What a pass across adds to the shot at the other end: the goalie has to get there too. This is
        /// what makes the seam pass worth more than the shot in front of you.
        /// </summary>
        private static double GoalieMoves(Sim.Match m, PlayerState from, PlayerState to, Vec2 at, double flight)
        {
            var net = RinkGeometry.Net(m.AttackSign(from.Side));
            var g = m.Players[m.Team(from.Side == Side.Home ? Side.Away : Side.Home).Goalie];
            var (dist, angle) = ShotQuality.Geometry(at, net);
            if (!g.OnIce || dist > 14 || angle > 1.2) return 0;
            var off = Math.Max(0, Vec2.Distance(m.GoalieSpot(g, at), g.Position) - 2.5 * flight);
            var still = ShotQuality.Chance(dist, angle, 31, 0, 0, false, to.Ratings?.Shooting ?? 50, 60, 60);
            return Judged(still * ShotQuality.Lateral * Math.Min(1, off / 1.2)) * Accuracy(to, dist, angle);
        }

        /// <summary>The worth of having the puck this far up the ice (attack frame u), shooting aside.</summary>
        public static double Advance(double u) => 0.010 + 0.018 * (u + RinkGeometry.GoalLineX) / (2 * RinkGeometry.GoalLineX);

        /// <summary>What it costs to go back with it, on our side of their line, when a man further up is open: less with somebody on him.</summary>
        public const double BackCost = 0.012;
        /// <summary>What a pass that might not get there costs on top of the puck, whoever ends up with it (by how likely that is).</summary>
        public const double RiskCost = 0.003;

        /// <summary>A pass back to the point is for a man at least this far inside the line (metres).</summary>
        public const double LineRoom = 1.5;

        /// <summary>The share of his accuracy a shooter expects to lose with a man right on him.</summary>
        public const double HurryCost = 0.6;

        /// <summary>The chance a shot from here hits the net, before bodies in the way.</summary>
        public static double Accuracy(PlayerState p, double dist, double angle) =>
            Math.Max(0.25, 0.75 + 0.2 * ActionSpec.Scale(p.Ratings?.Shooting ?? 50) - 0.012 * dist - 0.25 * angle);

        /// <summary>A defender this near him and up ice of him is challenging him, as long as he isn't well off to the side.</summary>
        public const double ChallengeAhead = 4.5, ChallengeWide = 2.2;

        /// <summary>
        /// Somebody is in the carrier's way: up ice of him, close, and near his path. A man chasing from behind, or one he
        /// has room to go round, isn't a reason to give the puck away.
        /// </summary>
        public static bool Challenged(Sim.Match m, PlayerState p, AttackFrame f)
        {
            var u = f.U(p.Position);
            var going = p.Velocity.Length > 2 ? p.Velocity.Normalized() : new Vec2(f.Sign, 0);
            if (going.X * f.Sign < 0.4) going = new Vec2(f.Sign, 0);
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0 || f.U(q.Position) < u + 0.5) continue;
                var d = q.Position - p.Position;
                var ahead = Vec2.Dot(d, going);
                if (ahead > 0 && ahead < ChallengeAhead && Math.Abs(d.X * going.Y - d.Y * going.X) < ChallengeWide) return true;
            }
            return false;
        }

        // Taking what's there (from the owner watching the computer play itself: a man on a breakaway pulled up and passed it back, a man
        // open up the ice never got it, and a carrier with room looked for a pass).
        /// <summary>What open ice in front of him is worth to a carrier: nothing with this much of it (metres), and all of that with so much more.</summary>
        public const double RoomWorth = 0.012, RoomLeast = 4, RoomFull = 8;
        /// <summary>Until it's in their zone: what each metre a pass gains is worth, what each metre back costs, and what a receiver's speed up the ice is worth (for each m/s).</summary>
        public const double GainWorth = 0.0008, BackWorth = 0.0012, MoveWorth = 0.001;
        /// <summary>In their zone, what each metre back toward the line costs, and what a miss costs to a man near it: it slips out, and everybody has to come out after it.</summary>
        public const double ZoneBack = 0.0014, LineCost = 0.04, NearLine = 4;
        /// <summary>A lane with less of a way through than this is no pass at all, and what each bit less costs.</summary>
        public const double LaneWants = 0.7, LaneCost = 0.06;
        /// <summary>In alone he keeps it until this near the net (metres), unless somebody is going in with him, this near it.</summary>
        public const double AloneWorth = 0.2, ClearFinish = 9, ClearMate = 11;
        /// <summary>A man covered and going nowhere wants a play this likely to come off.</summary>
        public const double PlayWants = 0.35;
        /// <summary>...and what each second of it costs him to hold on (twice that outside their zone, where there's nothing to battle for), up to this many.</summary>
        public const double CoveredCost = 0.012, CoveredMost = 2.5;
        /// <summary>...and this many times that at a standstill (m/s): a stopped man is a beaten one.</summary>
        public const double StoppedCost = 4, Stopped = 1.8;
        /// <summary>Going back with it costs this share of what he could make of it himself: he doesn't turn away from a lane or a shot.</summary>
        public const double TurnsAway = 0.4;
        /// <summary>From here up the ice (attack frame u) nobody between him and the net means he goes.</summary>
        public const double ClearFrom = -RinkGeometry.BlueLineX;

        /// <summary>
        /// Nobody but the goalie between him and the net: every man of theirs is farther from it than he is, the way they're all going.
        /// </summary>
        public static bool InTheClear(Sim.Match m, PlayerState p, AttackFrame f)
        {
            var u = f.U(p.Position);
            if (u < ClearFrom || u > RinkGeometry.GoalLineX - 3) return false;
            var net = f.TheirNet;
            var mine = Vec2.Distance(p.Position, net) + 0.5 - f.U(p.Velocity) * 0.4;
            foreach (var q in m.Players)
                if (q.OnIce && !q.IsGoalie && q.Side != p.Side && q.DownTicks == 0 && Vec2.Distance(q.Position + q.Velocity * 0.4, net) < mine) return false;
            return true;
        }

        /// <summary>How far he can skate that way (a unit vector) before somebody of theirs could be in it, in metres, up to <see cref="RoomSeen"/>.</summary>
        public static double RoomAhead(Sim.Match m, PlayerState p, Vec2 way)
        {
            var room = RoomSeen;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0) continue;
                var d = q.Position + q.Velocity * 0.4 - p.Position;
                var along = Vec2.Dot(d, way);
                if (along < 0 || along > RoomSeen) continue;
                var off = Math.Abs(d.X * way.Y - d.Y * way.X);
                // He closes in on the lane while the carrier comes: the farther up it is, the wider he can be and still get there.
                if (off < 1.5 + 0.35 * along) room = Math.Min(room, along);
            }
            return room;
        }

        /// <summary>He looks this far up it (metres).</summary>
        public const double RoomSeen = 14;

        /// <summary>How hard he puts it in (of all he can), and what a second's start on the other team to it is worth to him.</summary>
        public const double DumpPower = 0.6, ChaseWorth = 0.010;

        /// <summary>How many seconds sooner his side gets to a spot deep in the zone than theirs, as everybody is skating now.</summary>
        private static double ChaseRace(Sim.Match m, PlayerState p, Vec2 at)
        {
            var (mine, theirs) = (9.0, 9.0);
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Changing || q.DownTicks > 0) continue;
                // He gets there from where half a second at his speed takes him; the man who dumps it loses a stride.
                var s = Vec2.Distance(q.Position + q.Velocity * 0.6, at) / q.Skating.TopSpeed + (q == p ? 0.4 : 0);
                if (q.Side == p.Side) mine = Math.Min(mine, s);
                else theirs = Math.Min(theirs, s);
            }
            return theirs - mine;
        }

        /// <summary>Distance from a spot to the nearest opponent skater.</summary>
        public static double Space(Sim.Match m, Side side, Vec2 at)
        {
            var best = 30.0;
            foreach (var q in m.Players)
                if (q.OnIce && !q.IsGoalie && q.Side != side) best = Math.Min(best, Vec2.Distance(q.Position + q.Velocity * 0.3, at));
            return best;
        }

        /// <summary>Where his blade will be when an action started now lets the puck go: he keeps skating through the windup.</summary>
        public static Vec2 ReleasePoint(PlayerState p, ActionKind kind)
        {
            var spec = ActionSpec.Of(kind);
            var windup = spec.Until(p.Drawback);
            return RinkGeometry.ClampInside(p.Blade + p.Velocity * ((windup + 1) * CoreInfo.Dt * 0.92), 0.2);
        }

        /// <summary>
        /// Where a pass will leave from (his blade once the pass is wound up: he's moving) and where the
        /// receiver's blade will be when it gets there.
        /// </summary>
        public static (Vec2 From, Vec2 To) Lead(PlayerState p, PlayerState q, ActionKind kind, double zip = 1)
        {
            var spec = ActionSpec.Of(kind);
            var windup = (spec.Windup + 1) * CoreInfo.Dt;
            var from = p.Blade + p.Velocity * windup;
            var to = q.Blade + q.Velocity * windup;
            for (var i = 0; i < 2; i++)
            {
                var d = Vec2.Distance(from, to);
                to = q.Blade + q.Velocity * (windup + d / Math.Max(5, spec.PassSpeed(p.Ratings, PassPower(d, zip)) - 1));
            }
            return (from, RinkGeometry.ClampInside(to, 0.5));
        }

        /// <summary>A one-timer is on when it's at least this good a chance: a quick shot before the goalie is set.</summary>
        public const double OneTimerWorth = 0.07;
        /// <summary>At even strength there's less time and a miss goes the other way: only from closer in.</summary>
        public const double OneTimerWorthEven = 0.115;

        /// <summary>The chance (at the level choices are judged at) of a one-timer from here, now, with the goalie still coming across.</summary>
        public static double OneTimerValue(Sim.Match m, PlayerState p)
        {
            var net = RinkGeometry.Net(m.AttackSign(p.Side));
            var g = m.Players[m.Team(p.Side == Side.Home ? Side.Away : Side.Home).Goalie];
            var (dist, angle) = ShotQuality.Geometry(p.Blade, net);
            if (dist > 18 || angle > 1.2) return 0;
            if (!g.OnIce) return 0.9;
            var speed = ActionSpec.Of(ActionKind.OneTimer).ShotSpeed(p.Ratings, p.Energy);
            return Judged(m.Chance(p, g, p.Blade, speed)) * Accuracy(p, dist, angle) * SkaterLane(m, p, net.GoalCentre) * (Playbook.IsSniper(p.Setup) ? 1.2 : 1);
        }

        /// <summary>How hard to pass (0..1 of the pass's range) for the distance: crisp, harder for longer ones.</summary>
        public static double PassPower(double distance, double zip = 1) => Math.Min(1, (0.4 + 0.6 * distance / 25) * zip);

        /// <summary>
        /// Will a pass along this line get by the other team? 1 is clear. Reads it in time: how far each
        /// defender can get his stick by the time the puck reaches each part of the lane, once he has
        /// reacted. A puck in the air (<paramref name="lift"/>, radians) goes over sticks while it's high enough.
        /// <paramref name="standing"/>: how much whoever is already in the way counts too (0..1), beside who could get there.
        /// </summary>
        public static double LaneOdds(Sim.Match m, Side side, Vec2 from, Vec2 to, double speed = 16, double lift = 0, double windup = 0.15, double standing = 1)
        {
            var d = to - from;
            var len = d.Length;
            var odds = 1.0;
            if (len < 1e-3) return odds;
            var flat = Math.Max(5, speed * DetMath.Cos(lift));
            var up = speed * DetMath.Sin(lift);
            const int steps = 8;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.Side == side) continue;
                var worst = !q.IsGoalie && standing > 0 ? 1 - standing * (1 - InTheWay(q, from, d, len, flat, up)) : 1.0;
                for (var k = 1; k <= steps; k++)
                {
                    var t = k / (double)steps;
                    var tau = t * len / flat;
                    if (up * tau - 4.9 * tau * tau > Sim.Match.StickHeight) continue; // over his stick
                    var at = from + d * t;
                    var drift = q.Velocity * (0.8 * (windup + tau));
                    var acts = tau - Sim.Match.LaneRead; // since he saw it go
                    double off, reach;
                    if (q.IsGoalie) { off = Vec2.Distance(q.Position, at); reach = 0.9; }
                    else if (acts <= 0) { off = Vec2.Distance(q.Blade + drift, at); reach = 0.7; } // it has to hit his stick
                    else { off = Vec2.Distance(q.Position + drift, at); reach = Math.Min(q.Reach + 0.3, 0.8 + 10 * acts) + 2.0 * acts * acts; }
                    var x = off / reach;
                    worst = Math.Min(worst, x < 0.7 ? 0.15 : x > 1.3 ? 1 : 0.15 + 0.85 * (x - 0.7) / 0.6);
                }
                odds *= worst;
            }
            return odds;
        }

        /// <summary>
        /// A man standing in the lane as it leaves: he needn't move, or even see it, to have it hit his stick or his skates. (Men in the
        /// way used to be read only by how far they could get, and one pass in six went straight into somebody.)
        /// </summary>
        private static double InTheWay(PlayerState q, Vec2 from, Vec2 d, double len, double flat, double up)
        {
            var near = 9.0;
            for (var k = 0; k < 2; k++)
            {
                var at = k == 0 ? q.Blade : q.Position;
                var t = Vec2.Dot(at - from, d) / (len * len);
                if (t <= 0 || t >= 1) continue;
                var tau = t * len / flat;
                if (up * tau - 4.9 * tau * tau > Sim.Match.StickHeight + WellOver) continue;
                // Most of a stride of his by the time it's there.
                near = Math.Min(near, Vec2.Distance(at + q.Velocity * (0.6 * tau), from + d * t));
            }
            return Math.Min(1, 0.8 * near);
        }

        /// <summary>Could this carrier hit this teammate with an ordinary pass now: a lane nobody can get into, room to take it, and onside? (A measure of the support he gets; the carrier's own choice looks harder.)</summary>
        public static bool IsOpen(Sim.Match m, PlayerState p, PlayerState q)
        {
            if (!q.OnIce || q.IsGoalie || q.Side != p.Side || q == p || q.Changing) return false;
            var (from, to) = Lead(p, q, ActionKind.ForehandPass);
            var d = Vec2.Distance(from, to);
            if (d < 3 || d > 25 || Space(m, p.Side, to) < 2) return false;
            var f = new AttackFrame(m.AttackSign(p.Side));
            if (f.U(p.Position) < Sim.Match.ZoneEdge && f.U(to) > Sim.Match.ZoneEdge) return false;
            return LaneOdds(m, p.Side, from, to, ActionSpec.Of(ActionKind.ForehandPass).PassSpeed(p.Ratings, PassPower(d)), standing: 0) > 0.7;
        }

        /// <summary>How many teammates are open for this carrier.</summary>
        public static int OpenMates(Sim.Match m, PlayerState p)
        {
            var n = 0;
            foreach (var q in m.Players) if (IsOpen(m, p, q)) n++;
            return n;
        }

        /// <summary>How often the worst passer's saucer comes down flat with nobody near it (the best add 0.15), and how far over a stick it has to be (metres).</summary>
        public const double SaucerOdds = 0.6, WellOver = 0.2;

        /// <summary>The loft (0..1) that keeps a saucer pass up for most of its way, landing before it gets there.</summary>
        public static double SaucerLoft(PlayerState p, double distance, out double speed, out double lift)
        {
            var spec = ActionSpec.Of(ActionKind.SaucerPass);
            speed = spec.PassSpeed(p.Ratings, PassPower(distance));
            var flight = 0.75 * distance / speed;
            lift = Math.Max(spec.MinLift, Math.Min(spec.MaxLift, DetMath.Asin(Math.Min(0.6, 4.9 * flight / speed))));
            return (lift - spec.MinLift) / (spec.MaxLift - spec.MinLift);
        }

        /// <summary>Within this of a shot's way (metres) a man, his legs and his stick are in it.</summary>
        public const double BodyWide = 1.8;

        /// <summary>Odds a shot gets through the skaters (not the goalie) between the puck and the net.</summary>
        public static double SkaterLane(Sim.Match m, PlayerState p, Vec2 to) => SkaterLane(m, p.Side, p.Blade, to);

        /// <summary>The same from anywhere, for a shot of that side's.</summary>
        public static double SkaterLane(Sim.Match m, Side side, Vec2 from, Vec2 to)
        {
            var d = to - from;
            var len2 = d.LengthSquared;
            var odds = 1.0;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == side) continue;
                var t = Vec2.Dot(q.Position - from, d) / len2;
                if (t < 0.03 || t > 0.97) continue;
                var off = Vec2.Distance(from + d * t, q.Position);
                if (off < BodyWide) odds *= 0.2 + 0.8 * off / BodyWide;
            }
            return odds;
        }

        /// <summary>A flip's launch angle (radians): high enough to go over everybody, with time to get under it.</summary>
        public const double FlipAngle = 0.85;
        /// <summary>However short it is, it goes this high (metres): over the men in front of him.</summary>
        public const double FlipOver = 2.6;

        /// <summary>How to flip it so it comes down there, or as near as he can get it.</summary>
        public static (Vec2 Aim, double Loft) Flip(PlayerState p, Vec2 to)
        {
            var spec = ActionSpec.Of(ActionKind.FlipDump);
            var way = to - p.Blade;
            var far = Math.Max(1, way.Length);
            var angle = Math.Max(FlipAngle, Math.Min(spec.MaxLift, DetMath.Atan2(4 * FlipOver, far)));
            var speed = Math.Sqrt(far * PuckPhysics.Gravity / DetMath.Sin(2 * angle));
            var (least, most) = (spec.PassSpeed(p.Ratings, 0), spec.PassSpeed(p.Ratings, 1));
            return (way.Normalized() * Math.Max(0.05, Math.Min(1, (speed - least) / (most - least))), (angle - spec.MinLift) / (spec.MaxLift - spec.MinLift));
        }

        /// <summary>
        /// Where a flip the way he's pointing should come down. From his own half that's just short of centre: out, a change for his side, and it
        /// skids on from there without going all the way for icing. Past centre it's inside their blue line, and it runs on into the corner.
        /// </summary>
        public static Vec2 FlipSpot(Sim.Match m, PlayerState p, Vec2 way)
        {
            var f = new AttackFrame(m.AttackSign(p.Side));
            var u = f.U(p.Blade);
            var deep = u < 0 ? -3.0 : RinkGeometry.BlueLineX + 3;
            var ahead = Vec2.Dot(way.Normalized(), f.At(1, 0));
            var far = ahead > 0.25 ? Math.Max(7, (deep - u) / ahead) : 12;
            // In play with room to spare, however he aimed it.
            // Pointed at the boards, it goes up along them.
            for (; ; far -= 0.5)
            {
                var to = p.Blade + way.Normalized() * far;
                to = new Vec2(to.X, Math.Max(3 - RinkGeometry.HalfWidth, Math.Min(RinkGeometry.HalfWidth - 3, to.Y)));
                if (far <= 4 || RinkGeometry.Contains(to, 2.5)) return to;
            }
        }

        /// <summary>The loft (0..1 of the action's range) that lands a shot at height <paramref name="z"/> after <paramref name="dist"/> metres.</summary>
        public static double LoftFor(ActionSpec spec, double speed, double dist, double z)
        {
            var g = 9.81;
            var t = dist / Math.Max(5, speed);
            var lift = DetMath.Atan2(z + 0.5 * g * t * t, Math.Max(0.5, dist));
            if (spec.MaxLift <= spec.MinLift) return 0;
            return Math.Max(0, Math.Min(1, (lift - spec.MinLift) / (spec.MaxLift - spec.MinLift)));
        }

        /// <summary>
        /// Where in the net to shoot: the side the goalie has left open (or a coin flip if he's
        /// square), high or low.
        /// </summary>
        public static (Vec2 Aim, double Loft) ShotTarget(Sim.Match m, PlayerState p, ActionKind kind, Rng rng)
        {
            var net = RinkGeometry.Net(m.AttackSign(p.Side));
            var g = m.Players[m.Team(p.Side == Side.Home ? Side.Away : Side.Home).Goalie];
            var from = ReleasePoint(p, kind);
            var toNet = net.GoalCentre - from;
            double side;
            if (g.OnIce)
            {
                // Which way is the goalie off the line from the puck to the middle of the net?
                var cross = toNet.X * (g.Position.Y - from.Y) - toNet.Y * (g.Position.X - from.X);
                side = Math.Abs(cross) > 0.15 * toNet.Length ? -Math.Sign(cross) : (rng.Chance(0.5) ? 1 : -1);
            }
            else side = 0;
            // "side" is left/right of the shooter's view; turn it into the net's y.
            var leftOfView = new Vec2(-toNet.Y, toNet.X).Normalized();
            var y = Math.Sign(leftOfView.Y * side) * 0.65;
            // A goalie on his knees has the ice covered: over him, if he's near enough to pick it.
            var down = g.OnIce && (g.Keeper.Down > 0.4 || g.Keeper.Guess == 1);
            var high = rng.Chance(down ? 0.8 : toNet.Length < 7 ? 0.55 : 0.45);
            var z = high ? down ? 0.98 : 0.88 : 0.15;
            var target = new Vec2(net.GoalCentre.X, y);
            var spec = ActionSpec.Of(kind);
            var speed = spec.ShotSpeed(p.Ratings, p.Energy);
            var loft = LoftFor(spec, speed, Vec2.Distance(from, target), z);
            return ((target - from).Normalized(), loft);
        }

        /// <summary>Score every option and pick one.</summary>
        /// <summary>What a teammate calling for the puck adds to a pass to him (a person asking; stage 8).</summary>
        public const double CallBonus = 0.03;
        /// <summary>What's added for a man who gave him the puck and wants it straight back, taken off everybody else meanwhile, off a man who's only there to be followed, and added for one who's hot.</summary>
        public const double OwedBonus = 1, OwedCost = 0.03, DecoyCost = 0.02, HotBonus = 0.008;

        public static PuckOption Decide(Sim.Match m, PlayerState p, TeamBrain brain, LooseRead loose, Rng rng, int lastPassedToMe, double holdSeconds, List<PuckOption> scratch, int callingForIt = -1, double noise = 1, int owed = -1)
        {
            scratch.Clear();
            var f = brain.Frame(m);
            var u = f.U(p.Position);
            var zip = m.Level(p.Side).Zip;
            var r = p.Ratings;
            var offIq = ActionSpec.Scale(r?.OffIQ ?? 50);
            var passing = ActionSpec.Scale(r?.Passing ?? 50);
            var space = Space(m, p.Side, p.Position);
            var pressure = Math.Max(0, Math.Min(1, 1 - (space - 1.0) / 4.0)); // 1 when someone's on him
            var inTheirs = u > Sim.Match.ZoneEdge;
            var lossHere = TurnoverCost(u);
            var arch = p.Setup.Archetype ?? "";

            var powerPlay = m.SkatersFor(p.Side) > m.SkatersFor(p.Side == Side.Home ? Side.Away : Side.Home);

            // Carry: worth where he'll be in a second if he keeps it, less the risk of losing it.
            var ahead = brain.Anchor(m, Role.Carrier, loose);
            var dir = (ahead - p.Position).Normalized();
            var next = p.Position + dir * Math.Min(Vec2.Distance(ahead, p.Position), p.Skating.TopSpeed * 0.8);
            var keep = 1 - 0.35 * pressure * (1.1 - 0.6 * ActionSpec.Scale(r?.Handling ?? 50));
            var soon = DetMath.Exp(-0.8 / SoonerBy);
            var lane2 = LaneIn(m, p, p.Position); // the way to the net, if there is one
            var carry = keep * (Advance(f.U(next)) + Math.Max(lane2.Worth, soon * AttackFrom(m, p, next))) - (1 - keep) * lossHere;
            var net = RinkGeometry.Net(f.Sign);
            var (dist, angle) = ShotQuality.Geometry(p.Position, net);
            var lane = SkaterLane(m, p, net.GoalCentre);
            // In the slot with a way through: shoot. With bodies in front, it's worth moving it.
            var slot = u < RinkGeometry.GoalLineX ? InSlot(dist, angle) * Math.Min(1, lane / 0.6) : 0;
            // Set up on the power play with nobody on him, he can wait for a lane to open.
            var patient = brain.Special == SpecialPlay.PowerPlay && pressure < 0.4;
            var held = patient ? holdSeconds * 0.35 : holdSeconds;
            carry *= DetMath.Exp(-held / 10); // the longer he's had it, the more he should do something
            if (powerPlay) carry -= (1 - keep) * PowerPlayLoss;
            if (powerPlay && u > EntryFrom && u < RinkGeometry.BlueLineX + 3 && pressure < EntryPress) carry += PowerPlayEntry * (1 - pressure / EntryPress);
            carry -= slot * SlotHoldCost * (0.5 + holdSeconds);
            var inClear = callingForIt < 0 && InTheClear(m, p, f);
            if (inClear && dist > ClearFinish) carry += AloneWorth;
            if (u < RinkGeometry.GoalLineX - 10 && !inClear && callingForIt < 0)
                carry += RoomWorth * Math.Max(0, Math.Min(1, (RoomAhead(m, p, dir.X * f.Sign > 0.3 ? dir : f.At(1, 0)) - RoomLeast) / RoomFull)) * (1 - pressure);
            carry -= HoldCost * held; // and standing on it gets worse, not just less good
            scratch.Add(new PuckOption { Action = ActionKind.None, Value = carry, To = -1, Label = "carry" });

            // Protect: shield it along the boards when pressed. It costs time and can be lost like carrying it, or he'd stand there all power play.
            if (pressure > 0.5)
                scratch.Add(new PuckOption { Action = ActionKind.None, Value = Advance(u) * 0.8 - lossHere * 0.3 - HoldCost * held - (powerPlay ? 0.6 * (1 - keep) * PowerPlayLoss : 0), To = -1, Label = "protect" });

            // Shoot.
            var g = m.Players[m.Team(p.Side == Side.Home ? Side.Away : Side.Home).Goalie];
            if (u > RinkGeometry.BlueLineX && dist < 22 && angle < 1.25)
            {
                var kind = ActionKind.WristShot;
                if (p.Setup.Pos == "D" && dist > 14 && pressure < 0.3) kind = ActionKind.SlapShot;
                else if (pressure > 0.6) kind = ActionKind.SnapShot;
                var speed = ActionSpec.Of(kind).ShotSpeed(r, p.Energy);
                var chance = g.OnIce ? Judged(m.Chance(p, g, p.Position, speed)) : 0.9;
                var accuracy = Accuracy(p, dist, angle) * (1 - HurryCost * m.Hurried(p)) * lane; // bodies in the way get blocked
                // A shot usually gives the puck up, though rebounds and the forecheck win some back.
                var atPoint = p.Setup.Pos == "D" && dist > PointDistance;
                var value = chance * accuracy + 0.3 * Advance(u) - ShotGivesUp - (atPoint ? 0 : BlockCost * (1 - lane) * (1 - 0.5 * InSlot(dist, angle))) - (atPoint ? PointNowCost * (1 - slot) : 0)
                    + (atPoint ? 0 : m.Level(p.Side).Nose * (OnNetWorth(dist, angle, lane) + Rebounds * Math.Min(2, Traffic(m, p)) * lane) * (1 - 0.5 * m.Hurried(p)));
                if (Playbook.IsSniper(p.Setup)) value *= 1.2;
                if (p.Setup.Pos == "D") value *= Playbook.IsOffensiveD(p.Setup) ? 1.15 : Playbook.IsShutdown(p.Setup) ? 0.85 : 1;
                if (arch.Contains("Playmaker")) value *= 0.9;
                value -= Hesitates * (1 - m.Level(p.Side).Nose);
                if (!atPoint) value -= CrowdCost * Math.Max(0, 1 - lane / CrowdLane);
                value += 0.5 * HoldCost * held;
                // From out there it's for the traffic: a way through the first bodies, and somebody in the goalie's eyes.
                if (dist > PointDistance) value += ((p.Setup.Pos == "D" ? PointShot : 0) + TrafficShot * Math.Min(2, Traffic(m, p))) * Math.Max(0, Math.Min(1, (lane - PointLane) / (0.8 - PointLane)));
                if (m.IsOvertime) value -= (1 - slot) * OvertimeShotCost;
                if (powerPlay) value -= (1 - slot) * PowerPlayShotCost;
                var (aim, loft) = ShotTarget(m, p, kind, rng);
                scratch.Add(new PuckOption { Action = kind, Aim = aim, Loft = loft, To = -1, Value = value, Label = "shoot" });
            }

            // A teammate already over the blue line makes any pass into the zone offside.
            var zoneEdge = Sim.Match.ZoneEdge;
            var offsideMate = false;
            if (u < zoneEdge)
                foreach (var q in m.Players)
                    if (q.OnIce && !q.IsGoalie && q.Side == p.Side && q != p && f.U(q.Position) > zoneEdge + Sim.Match.OffsideMargin) offsideMate = true;
            var shortHanded = m.SkatersFor(p.Side) < m.SkatersFor(p.Side == Side.Home ? Side.Away : Side.Home);

            // Somebody further up he could give it to now.
            var openAhead = false;
            var own = Math.Max(lane2.Worth, ShotFrom(m, p, p.Position)); // what he could make of it himself
            if (u < RinkGeometry.BlueLineX)
                foreach (var q in m.Players)
                    if (!openAhead && f.U(q.Position) > u + 3 && IsOpen(m, p, q)) openAhead = true;

            // Pass to each teammate.
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side != p.Side || q == p || q.Changing) continue;
                // Aim where his blade will be when the puck gets there.
                var (from, lead) = Lead(p, q, ActionKind.ForehandPass, zip);
                var d = Vec2.Distance(from, lead);
                if (d < 3 || d > 45) continue;
                if (offsideMate && f.U(lead) > zoneEdge) continue;
                if (u > zoneEdge && f.U(lead) < zoneEdge + LineRoom) continue; // back to a man on the line: it slips out and everyone's offside
                // In alone he only looks for a man going in with him.
                if (inClear && (f.U(lead) < u - 1 || Vec2.Distance(lead, net.GoalCentre) > ClearMate)) continue;
                var stretch = d > 25;
                if (stretch && passing < 0.35) continue;
                var odds = LaneOdds(m, p.Side, from, lead, ActionSpec.Of(ActionKind.ForehandPass).PassSpeed(r, PassPower(d, zip)));
                var passLoft = 0.0;
                var kind = ActionKind.ForehandPass;
                if (odds < 0.6 && d < 22)
                {
                    // A saucer pass gets over sticks, at some cost in accuracy.
                    var (from2, lead2) = Lead(p, q, ActionKind.SaucerPass, 1);
                    var loft2 = SaucerLoft(p, Vec2.Distance(from2, lead2), out var speed, out var lift);
                    var saucer = (SaucerOdds + 0.15 * passing) * LaneOdds(m, p.Side, from2, lead2, speed, lift, 0.22);
                    if (saucer > odds)
                    {
                        kind = ActionKind.SaucerPass;
                        odds = saucer;
                        passLoft = loft2;
                        (from, lead) = (from2, lead2);
                    }
                }
                if (m.PassTaken(p.Side == Side.Home ? Side.Away : Side.Home)) odds *= 0.15; // the last man back has taken it away
                var success = odds * (0.92 + 0.06 * passing - d * (0.006 - 0.003 * passing)) * (1 - 0.25 * pressure);
                var receiverSpace = Space(m, p.Side, lead);
                if (receiverSpace < 2) success *= 0.6;
                var (rd, ra) = ShotQuality.Geometry(lead, net);
                success *= 1 - SlotTraffic * (receiverSpace < 2.2 ? 1 : powerPlay ? 0 : EvenTraffic) * InSlot(rd, ra); // sticks and bodies his read of the lane doesn't count
                var worth = (Advance(f.U(lead)) + AfterPass * DetMath.Exp(-d / 20 / SoonerBy) * AttackFrom(m, q, lead) + GoalieMoves(m, p, q, lead, d / 20.0)) * (receiverSpace > 4 ? 1.1 : 1.0);
                var value = success * worth - (1 - success) * (TurnoverCost(f.U(lead)) + (powerPlay ? PowerPlayLoss : 0));
                if (d < 5 && pressure < 0.6) value -= 0.004; // a flip to the man beside him changes nothing
                // From behind centre, a missed pass up ice runs on for icing: a faceoff in our end.
                if (u < 0 && !shortHanded && f.U(lead) > u + 5) value -= (1 - success) * IcingCost;
                value -= slot * SlotPassCost;
                if (q.Index == lastPassedToMe && q.Index != callingForIt) value *= 0.6; // no ping-pong
                if (q.Index == callingForIt) value += q.Index == owed ? OwedBonus : CallBonus;
                else if (owed >= 0) value -= OwedCost;
                else if (q.Can(Skill.Decoy)) value -= DecoyCost; // they look at everybody else first
                if (m.Hot(q)) value += HotBonus;
                if (f.U(lead) < u - 3 && pressure < 0.3) value *= 0.7; // no need to go back with time and space
                if (openAhead && f.U(lead) < u - 2) value -= BackCost * (1 - 0.5 * pressure);
                value -= RiskCost * (1 - success);
                if (q.Index != callingForIt)
                {
                    value -= LaneCost * Math.Max(0, LaneWants - odds);
                    var gain = f.U(lead) - u;
                    if (gain < -2) value -= TurnsAway * own * Math.Min(1, -gain / 5);
                    if (u < RinkGeometry.BlueLineX)
                        value += (gain > 0 ? GainWorth * success * Math.Min(gain, 25) : BackWorth * Math.Max(gain, -15) * (1 - 0.6 * pressure)) + MoveWorth * success * Math.Max(-3, Math.Min(8, f.U(q.Velocity)));
                    else if (gain < 0) value += ZoneBack * Math.Max(gain, -10) * (1 - 0.6 * pressure);
                    if (u > zoneEdge && f.U(lead) < zoneEdge + NearLine) value -= (1 - success) * LineCost;
                }
                if (arch.Contains("Playmaker")) value *= 1.15;
                if (kind == ActionKind.ForehandPass && pressure < 0.4 && p.Can(Skill.SlapPass) && dist > 7 && dist < 20 && rd < 7 && u > RinkGeometry.BlueLineX)
                {
                    // Time to draw it back, and a stick beside the net: they'll all look at him.
                    kind = ActionKind.SlapPass;
                    (from, lead) = Lead(p, q, kind, zip);
                    d = Vec2.Distance(from, lead);
                    value += 0.02;
                }
                var power = PassPower(d, kind == ActionKind.SaucerPass ? 1 : zip);
                scratch.Add(new PuckOption { Action = kind, Aim = (lead - from).Normalized() * power, Loft = passLoft, To = q.Index, Value = value, Success = success, Label = stretch ? "stretch pass" : kind == ActionKind.SaucerPass ? "saucer pass" : "pass" });
            }

            // Dump it in: from past centre (from behind it would be icing), and only with a defender in his way. With ice in front he carries it in.
            if (u > 0.5 && u < RinkGeometry.BlueLineX + 1 && !offsideMate && Challenged(m, p, f))
            {
                // Into the corner somebody of his can get to first; with nobody near enough to go after it, it only gives the puck away.
                var far = p.Position.Y >= 0 ? -1 : 1;
                var (corner, race) = (Vec2.Zero, double.MinValue);
                foreach (var s in new[] { far, -far })
                {
                    var c = f.At(RinkGeometry.GoalLineX + 1.5, s * 9);
                    var r1 = Math.Max(-1, Math.Min(1, ChaseRace(m, p, c)));
                    if (r1 <= race + 0.1) continue;
                    (corner, race) = (c, r1);
                }
                // With a step on the man in front there's time to flip it over him; with him right there it goes hard, round him.
                var flips = pressure < 0.5;
                var (aim, loft) = flips ? Flip(p, FlipSpot(m, p, corner - p.Blade)) : ((corner - p.Blade).Normalized() * DumpPower, 0.3);
                scratch.Add(new PuckOption { Action = flips ? ActionKind.FlipDump : ActionKind.Dump, Aim = aim, Loft = loft, To = -1, Value = (powerPlay ? -0.03 : 0.010) + 0.004 * pressure + ChaseWorth * race, Label = "dump" });
            }
            // Killing a penalty: icing is allowed, so fire it down the ice.
            if (shortHanded && u < RinkGeometry.BlueLineX && pressure > (u < 0 ? 0.55 : 0.15))
            {
                var deep = f.At(RinkGeometry.GoalLineX + 2, (p.Position.Y >= 0 ? -1 : 1) * 8);
                var clear = (deep - p.Blade).Normalized();
                if (u < 0 && rng.Chance(ClearMuffed * pressure * (1.2 - 0.5 * ActionSpec.Scale(r?.Handling ?? 50))))
                    clear = (f.At(u + 9, (p.Position.Y >= 0 ? 1 : -1) * RinkGeometry.HalfWidth) - p.Blade).Normalized() * (ClearMuffedPower + 0.25 * rng.Next());
                scratch.Add(new PuckOption { Action = ActionKind.Dump, Aim = clear, Loft = 0.2, To = -1, Value = 0.02 + 0.006 * pressure, Label = "clear" });
            }
            // Off the glass and out: in our own end under pressure.
            if (u < -RinkGeometry.BlueLineX && pressure > 0.55)
            {
                var wall = f.At(-RinkGeometry.BlueLineX + ClearPast, (p.Position.Y >= 0 ? 1 : -1) * RinkGeometry.HalfWidth);
                scratch.Add(new PuckOption { Action = ActionKind.Chip, Aim = (wall - p.Blade).Normalized() * ClearPower, Loft = ClearLoft, To = -1, Value = ClearWorth - (m.Draw.Winner == p.Side && m.Tick - m.Draw.WonTick < OffDrawTicks ? ClearOffDraw : 0), Label = "chip out" });
                // Or, with a man right on him, hard and down the ice. It's gone, and often it's an icing.
                if (pressure > FirePressure && !shortHanded)
                {
                    var deep = f.At(RinkGeometry.GoalLineX + 2, (p.Position.Y >= 0 ? -1 : 1) * 9);
                    scratch.Add(new PuckOption { Action = ActionKind.Dump, Aim = (deep - p.Blade).Normalized() * 0.7, Loft = 0.35, To = -1, Value = FireWorth, Label = "fire out" });
                }
                else if (!shortHanded || u < 0)
                {
                    // With half a step, up over all of them and down past centre: out, and nobody has to chase it for icing.
                    var (aim, loft) = Flip(p, FlipSpot(m, p, f.At(3, p.Position.Y * 0.8) - p.Blade));
                    scratch.Add(new PuckOption { Action = ActionKind.FlipDump, Aim = aim, Loft = loft, To = -1, Value = FlipWorth + (shortHanded ? 0.012 : 0), Label = "flip out" });
                }
            }

            // Covered and going nowhere: holding on to it gets worse by the moment, and he looks for a play. It's still a choice, though: with
            // nothing on he battles on with it. (Keeping it used to be struck off his list after half a second, and more than half of the
            // passes back out of their zone were men with nothing else left on it.)
            var covered = holdSeconds - (powerPlay ? CoveredPowerPlay : CoveredFor);
            if (pressure > 0.7 && covered > 0 && p.Velocity.Length < 0.45 * p.Skating.TopSpeed)
                for (var i = 0; i < scratch.Count; i++)
                {
                    var o = scratch[i];
                    if (o.Action == ActionKind.None) o.Value -= CoveredCost * Math.Min(CoveredMost, covered) * (inTheirs ? 1 : 2) * (p.Velocity.Length < Stopped ? StoppedCost : 1);
                    // Not just anything, though: not a pass with a man in the way, or a shot into somebody's shins.
                    else if (o.To >= 0) o.Value -= LaneCost * Math.Max(0, PlayWants - o.Success);
                    scratch[i] = o;
                }
            // On the wall with a man on him, he's about to be pinned there: it goes, or he does. (In his own end that would only be another icing.)
            if (pressure > 0.7 && u > -RinkGeometry.BlueLineX && -RinkGeometry.BoardDistance(p.Position) < WallNear)
                for (var i = 0; i < scratch.Count; i++)
                    if (scratch[i] is { Action: ActionKind.None } o) { o.Value -= WallCost; scratch[i] = o; }
            // Pick among the best few: noisier for a low offIQ.
            scratch.Sort((a, b) => b.Value.CompareTo(a.Value));
            var top = Math.Min(3, scratch.Count);
            var temperature = (0.0006 + 0.0018 * (1 - offIq)) * noise;
            var weights = new double[top];
            for (var i = 0; i < top; i++) weights[i] = DetMath.Exp((scratch[i].Value - scratch[0].Value) / temperature);
            return scratch[rng.Weighted(weights)];
        }
    }
}
