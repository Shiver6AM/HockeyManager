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
        public const double IcingCost = 0.3;

        /// <summary>What each second of holding the puck costs the carry option (so a stalled carrier does something).</summary>
        public const double HoldCost = 0.002;

        /// <summary>What a shot costs in possession given up (most shots end the possession).</summary>
        public const double ShotGivesUp = 0.014;

        /// <summary>
        /// What taking the shot now costs over and above that: he'd rather carry it closer than shoot
        /// from where he is (a spot's worth still counts the shot he could take there at the lower cost).
        /// </summary>
        public const double ShootNowCost = 0.02;

        /// <summary>What losing the puck costs, by where it's lost (attack frame u): most in our own end.</summary>
        public static double TurnoverCost(double u) => u < -RinkGeometry.BlueLineX ? 0.05 : u < RinkGeometry.BlueLineX ? 0.025 : 0.012;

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
            var q = Judged(ShotQuality.Chance(dist, angle, 36, 0, 0, false, holder.Setup.Skater?.Shooting ?? 50, 60, 60));
            return 0.6 * advance + Math.Max(0, q * Accuracy(holder, dist, angle) - ShotGivesUp) + 0.003;
        }

        /// <summary>The worth of having the puck this far up the ice (attack frame u), shooting aside.</summary>
        public static double Advance(double u) => 0.012 + 0.012 * (u + RinkGeometry.GoalLineX) / (2 * RinkGeometry.GoalLineX);

        /// <summary>The chance a shot from here hits the net, before bodies in the way.</summary>
        public static double Accuracy(PlayerState p, double dist, double angle) =>
            Math.Max(0.25, 0.75 + 0.2 * ActionSpec.Scale(p.Setup.Skater?.Shooting ?? 50) - 0.012 * dist - 0.25 * angle);

        /// <summary>Distance from a spot to the nearest opponent skater.</summary>
        public static double Space(Sim.Match m, Side side, Vec2 at)
        {
            var best = 30.0;
            foreach (var q in m.Players)
                if (q.OnIce && !q.IsGoalie && q.Side != side) best = Math.Min(best, Vec2.Distance(q.Position + q.Velocity * 0.3, at));
            return best;
        }

        /// <summary>Is a pass along this line likely to be picked off? 1 is clear, lower as opponents' sticks get near it.</summary>
        public static double LaneOdds(Sim.Match m, Side side, Vec2 from, Vec2 to)
        {
            var d = to - from;
            var len2 = d.LengthSquared;
            var odds = 1.0;
            if (len2 < 1e-6) return odds;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.Side == side) continue;
                var t = Vec2.Dot(q.Position - from, d) / len2;
                if (t < 0.05 || t > 1.05) continue;
                var off = Vec2.Distance(from + d * Math.Min(1, t), q.Position);
                var reach = q.IsGoalie ? 1.0 : q.Reach + 0.3;
                if (off < reach) odds *= 0.25 + 0.75 * off / reach;
            }
            return odds;
        }

        /// <summary>Odds a shot gets through the skaters (not the goalie) between the puck and the net.</summary>
        public static double SkaterLane(Sim.Match m, PlayerState p, Vec2 to)
        {
            var from = p.Blade;
            var d = to - from;
            var len2 = d.LengthSquared;
            var odds = 1.0;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == p.Side) continue;
                var t = Vec2.Dot(q.Position - from, d) / len2;
                if (t < 0.03 || t > 0.97) continue;
                var off = Vec2.Distance(from + d * t, q.Position);
                if (off < 0.9) odds *= 0.2 + 0.8 * off / 0.9;
            }
            return odds;
        }

        /// <summary>The loft (0..1 of the action's range) that lands a shot at height <paramref name="z"/> after <paramref name="dist"/> metres.</summary>
        public static double LoftFor(ActionSpec spec, double speed, double dist, double z)
        {
            var g = 9.81;
            var t = dist / Math.Max(5, speed);
            var lift = Math.Atan2(z + 0.5 * g * t * t, Math.Max(0.5, dist));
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
            var from = p.Blade;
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
            var high = rng.Chance(0.45);
            var z = high ? 0.85 : 0.15;
            var target = new Vec2(net.GoalCentre.X, y);
            var spec = ActionSpec.Of(kind);
            var speed = spec.ShotSpeed(p.Setup.Skater, p.Energy);
            var loft = LoftFor(spec, speed, Vec2.Distance(from, target), z);
            return ((target - from).Normalized(), loft);
        }

        /// <summary>Score every option and pick one.</summary>
        /// <summary>What a teammate calling for the puck adds to a pass to him (a person asking; stage 8).</summary>
        public const double CallBonus = 0.03;

        public static PuckOption Decide(Sim.Match m, PlayerState p, TeamBrain brain, LooseRead loose, Rng rng, int lastPassedToMe, double holdSeconds, List<PuckOption> scratch, int callingForIt = -1)
        {
            scratch.Clear();
            var f = brain.Frame(m);
            var u = f.U(p.Position);
            var r = p.Setup.Skater;
            var offIq = ActionSpec.Scale(r?.OffIQ ?? 50);
            var passing = ActionSpec.Scale(r?.Passing ?? 50);
            var space = Space(m, p.Side, p.Position);
            var pressure = Math.Max(0, Math.Min(1, 1 - (space - 1.0) / 4.0)); // 1 when someone's on him
            var here = SpotValue(m, p, p.Position);
            var lossHere = TurnoverCost(u);
            var arch = p.Setup.Archetype ?? "";

            // Carry: worth where he'll be in a second if he keeps it, less the risk of losing it.
            var ahead = brain.Anchor(m, Role.Carrier, loose);
            var dir = (ahead - p.Position).Normalized();
            var next = p.Position + dir * Math.Min(Vec2.Distance(ahead, p.Position), p.Skating.TopSpeed * 0.8);
            var keep = 1 - 0.35 * pressure * (1.1 - 0.6 * ActionSpec.Scale(r?.Handling ?? 50));
            var carry = keep * SpotValue(m, p, next) - (1 - keep) * lossHere;
            carry *= Math.Exp(-holdSeconds / 10); // the longer he's had it, the more he should do something
            carry -= HoldCost * holdSeconds; // and standing on it gets worse, not just less good
            scratch.Add(new PuckOption { Action = ActionKind.None, Value = carry, To = -1, Label = "carry" });

            // Protect: shield it along the boards when pressed.
            if (pressure > 0.5)
                scratch.Add(new PuckOption { Action = ActionKind.None, Value = here * 0.6 - lossHere * 0.3, To = -1, Label = "protect" });

            // Shoot.
            var net = RinkGeometry.Net(f.Sign);
            var (dist, angle) = ShotQuality.Geometry(p.Position, net);
            var g = m.Players[m.Team(p.Side == Side.Home ? Side.Away : Side.Home).Goalie];
            if (u > RinkGeometry.BlueLineX && dist < 22 && angle < 1.25)
            {
                var kind = ActionKind.WristShot;
                if (p.Setup.Pos == "D" && dist > 14 && pressure < 0.3) kind = ActionKind.SlapShot;
                else if (pressure > 0.6) kind = ActionKind.SnapShot;
                var speed = ActionSpec.Of(kind).ShotSpeed(r, p.Energy);
                var chance = g.OnIce ? Judged(m.Chance(p, g, p.Position, speed)) : 0.9;
                var accuracy = Accuracy(p, dist, angle) * SkaterLane(m, p, net.GoalCentre); // bodies in the way get blocked
                // A shot usually gives the puck up, though rebounds and the forecheck win some back.
                var value = chance * accuracy + 0.3 * Advance(u) - ShotGivesUp - ShootNowCost;
                if (arch.Contains("Sniper")) value *= 1.2;
                if (arch.Contains("Playmaker")) value *= 0.9;
                value += 0.5 * HoldCost * holdSeconds;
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

            // Pass to each teammate.
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side != p.Side || q == p || q.Changing) continue;
                // Aim where his blade will be when the puck gets there.
                var guess = Vec2.Distance(p.Blade, q.Blade) / 18.0;
                var lead = q.Blade + q.Velocity * guess;
                var d = Vec2.Distance(p.Blade, lead);
                if (d < 3 || d > 45) continue;
                if (offsideMate && f.U(lead) > zoneEdge) continue;
                var stretch = d > 25;
                if (stretch && passing < 0.35) continue;
                var lane = LaneOdds(m, p.Side, p.Blade, lead);
                var kind = ActionKind.ForehandPass;
                if (lane < 0.6 && d < 22)
                {
                    // A saucer pass gets over sticks, at some cost in accuracy.
                    var saucer = 0.85 + 0.1 * passing;
                    if (saucer > lane) { kind = ActionKind.SaucerPass; lane = saucer * 0.85; }
                }
                var success = lane * (0.92 + 0.06 * passing - d * (0.006 - 0.003 * passing)) * (1 - 0.25 * pressure);
                var receiverSpace = Space(m, p.Side, lead);
                if (receiverSpace < 2) success *= 0.6;
                var worth = SpotValue(m, q, lead) * (receiverSpace > 4 ? 1.1 : 1.0);
                var value = success * worth - (1 - success) * TurnoverCost(f.U(lead));
                // From behind centre, a missed pass up ice runs on for icing: a faceoff in our end.
                if (u < 0 && !shortHanded && f.U(lead) > u + 5) value -= (1 - success) * IcingCost;
                if (q.Index == lastPassedToMe) value *= 0.6; // no ping-pong
                if (q.Index == callingForIt) value += CallBonus;
                if (f.U(lead) < u - 3 && pressure < 0.3) value *= 0.7; // no need to go back with time and space
                if (arch.Contains("Playmaker")) value *= 1.15;
                var spec = ActionSpec.Of(kind);
                var power = Math.Max(0.35, Math.Min(1, d / (spec.MaxSpeed * 0.9)));
                scratch.Add(new PuckOption { Action = kind, Aim = (lead - p.Blade).Normalized() * power, To = q.Index, Value = value, Label = stretch ? "stretch pass" : kind == ActionKind.SaucerPass ? "saucer pass" : "pass" });
            }

            // Dump it in: from past centre (from behind it would be icing) when the way in is blocked.
            if (u > 0.5 && u < RinkGeometry.BlueLineX + 1 && pressure > 0.3 && !offsideMate)
            {
                var corner = f.At(RinkGeometry.GoalLineX + 1.5, (p.Position.Y >= 0 ? -1 : 1) * 9);
                scratch.Add(new PuckOption { Action = ActionKind.Dump, Aim = (corner - p.Blade).Normalized() * 0.75, Loft = 0.3, To = -1, Value = 0.017 + 0.004 * pressure, Label = "dump" });
            }
            // Killing a penalty: icing is allowed, so fire it down the ice.
            if (shortHanded && u < 0 && pressure > 0.3)
            {
                var deep = f.At(RinkGeometry.GoalLineX + 2, (p.Position.Y >= 0 ? -1 : 1) * 8);
                scratch.Add(new PuckOption { Action = ActionKind.Dump, Aim = (deep - p.Blade).Normalized(), Loft = 0.2, To = -1, Value = 0.02 + 0.006 * pressure, Label = "clear" });
            }
            // Chip it off the boards and out: in our own end under pressure.
            if (u < -RinkGeometry.BlueLineX && pressure > 0.55)
            {
                var wall = f.At(-RinkGeometry.BlueLineX + 2, (p.Position.Y >= 0 ? 1 : -1) * RinkGeometry.HalfWidth);
                scratch.Add(new PuckOption { Action = ActionKind.Chip, Aim = (wall - p.Blade).Normalized() * 0.5, Loft = 0.35, To = -1, Value = 0.016, Label = "chip out" });
            }

            // Pick among the best few: noisier for a low offIQ.
            scratch.Sort((a, b) => b.Value.CompareTo(a.Value));
            var top = Math.Min(3, scratch.Count);
            var temperature = 0.0015 + 0.004 * (1 - offIq);
            var weights = new double[top];
            for (var i = 0; i < top; i++) weights[i] = Math.Exp((scratch[i].Value - scratch[0].Value) / temperature);
            return scratch[rng.Weighted(weights)];
        }
    }
}
