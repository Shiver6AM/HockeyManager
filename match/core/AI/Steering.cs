using System;
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// Steering behaviours (arrive, pursue, intercept, separation, boards avoidance). Each gives a
    /// wanted velocity; the skater's own limits (acceleration, turning, stopping) are applied by the
    /// physics, so the AI only asks for what a person could ask for with a stick.
    /// </summary>
    public static class Steering
    {
        /// <summary>Within this distance of an anchor a skater stops asking to move.</summary>
        public const double ArriveRadius = 0.8;

        /// <summary>Head for a spot and stop on it, slowing in time for the skater's braking.</summary>
        public static Vec2 Arrive(PlayerState p, Vec2 target)
        {
            var d = target - p.Position;
            var dist = d.Length;
            if (dist < ArriveRadius) return Vec2.Zero;
            var brake = p.Skating.Braking * 0.6;
            var speed = Math.Min(p.Skating.TopSpeed, Math.Sqrt(2 * brake * (dist - ArriveRadius * 0.5)));
            return d / dist * speed;
        }

        /// <summary>Head for a spot at a set share of top speed, not stopping there.</summary>
        public static Vec2 Seek(PlayerState p, Vec2 target, double effort)
        {
            var d = target - p.Position;
            return d.Length < 0.05 ? Vec2.Zero : d.Normalized() * (p.Skating.TopSpeed * effort);
        }

        /// <summary>Within this of the carrier (metres) a defender skates with him, closing the rest at this rate (a second).</summary>
        public const double Match = 4, CloseRate = 2.2;

        /// <summary>
        /// Close on a carrier from the goal side: aim where he'll be shortly, offset toward the net
        /// we defend, and stop about a stick's length off him.
        /// </summary>
        public static Vec2 Pursue(PlayerState p, PlayerState carrier, Vec2 ownNet, double standOff)
        {
            var dist = Vec2.Distance(p.Position, carrier.Position);
            var lead = Math.Min(0.8, dist / Math.Max(1, p.Skating.TopSpeed));
            var ahead = carrier.Position + carrier.Velocity * lead;
            var goalSide = ahead + (ownNet - ahead).Normalized() * standOff;
            var v = Arrive(p, goalSide);
            if (dist < Match) // on him: skate with him and close the gap, instead of stopping where he was
            {
                var side = carrier.Position + carrier.Velocity * 0.15 + (ownNet - carrier.Position).Normalized() * standOff;
                var with = (carrier.Velocity + (side - p.Position) * CloseRate).ClampLength(p.Skating.TopSpeed);
                var near = Math.Min(1, (Match - dist) / 1.5);
                v = v * (1 - near) + with * near;
            }
            return v.LengthSquared > 0 ? v : (carrier.Velocity * 0.9).ClampLength(p.Skating.TopSpeed);
        }

        /// <summary>A puck higher than this (metres) is going over him: he meets it where it comes down to a stick or a glove, not under it.</summary>
        public const double OverHead = 1.9;

        /// <summary>
        /// Where and when this skater can first reach a moving puck, from its predicted path (one
        /// point every <paramref name="every"/> ticks). Falls back to the path's end.
        /// </summary>
        public static (Vec2 At, double Seconds) Intercept(PlayerState p, IReadOnlyList<Vec3> path, int every)
        {
            var top = p.Skating.TopSpeed * 0.9;
            var push = p.Skating.Acceleration * 0.5;
            for (var k = 0; k < path.Count; k++)
            {
                if (path[k].Z > OverHead) continue; // it's still going over him there
                var at = path[k].XY;
                var reach = Vec2.Distance(p.Position, at) / top + 0.3;
                var t = k * every * CoreInfo.Dt;
                if (reach <= t) return (at, t);
                // Near its way already: he only has to bend his path a little and put his stick on it.
                if (t > 0.1 && t < 1.2 && Vec2.Distance(p.Position + p.Velocity * t, at) < 1.0 + push * t * t * 0.7) return (at, t);
            }
            var end = path.Count > 0 ? path[path.Count - 1].XY : p.Position;
            return (end, Vec2.Distance(p.Position, end) / top + 0.3);
        }

        /// <summary>
        /// Take a pass: if it will come within his stick's reach the way he's going, he keeps going and lets
        /// it come; if not, he heads for where he can meet it.
        /// </summary>
        public static Vec2 Receive(PlayerState p, Vec2 meet, Vec2 puck, Vec2 velocity, double within = 0.75)
        {
            var to = puck - p.Position;
            var rel = velocity - p.Velocity;
            if (rel.LengthSquared > 9)
            {
                var t = -Vec2.Dot(to, rel) / rel.LengthSquared;
                var by = to + rel * t;
                if (t > 0 && t < 1.5)
                {
                    if (by.Length < p.Reach * within) return p.Velocity;
                    // Lean toward its way: enough to bring it onto his stick by the time it's here.
                    var fix = by * ((by.Length - p.Reach * within * 0.67) / by.Length) / Math.Max(0.15, t);
                    if (fix.Length < 4) return (p.Velocity + fix * 1.5).ClampLength(p.Skating.TopSpeed);
                }
            }
            return Arrive(p, meet);
        }

        /// <summary>A push away from teammates closer than <paramref name="within"/>.</summary>
        public static Vec2 Separation(PlayerState p, IEnumerable<PlayerState> mates, double within = 3.0)
        {
            var push = Vec2.Zero;
            foreach (var q in mates)
            {
                if (q == p) continue;
                var d = p.Position - q.Position;
                var len = d.Length;
                if (len >= within || len < 1e-6) continue;
                push += d / len * ((within - len) / within);
            }
            return push;
        }

        /// <summary>How far ahead a skater sees that he and another man are about to run into each other, seconds, and the daylight he leaves between them, metres.</summary>
        public const double SeesAhead = 1.5, Daylight = 0.45;
        /// <summary>The ways he considers, radians off the way he wants to go.</summary>
        private static readonly Vec2[] Ways = Array.ConvertAll(new[] { 0, -0.3, 0.3, -0.6, 0.6, -1.0, 1.0 }, Vec2.FromAngle);
        private static readonly double[] Bends = { 0, 0.10, 0.10, 0.26, 0.26, 0.55, 0.55 };

        /// <summary>
        /// The same move, bent to pass round anybody he's about to skate into: of a few ways he could go, the nearest to what he wants
        /// that keeps clear. Not the carrier he's checking, nor a man he's racing to a puck (there he goes shoulder to shoulder).
        /// </summary>
        /// <param name="round">Which way round he's going (-1, 0, 1) and since when: having picked a side he sticks to it.</param>
        public static SkaterIntent RoundMen(Sim.Match m, PlayerState p, SkaterIntent intent, ref (int side, int at) round)
        {
            if (p.Action == ActionKind.BodyCheck || intent.Action == ActionKind.BodyCheck) return intent;
            var len = intent.Move.Length;
            var still = len < 0.15;
            var clear = Trouble(m, p, still ? p.Velocity * 0.6 : Soon(p, intent.Move));
            if (clear < (still ? 0.8 : 0.05))
            {
                // Having stepped out of somebody's way he doesn't dart straight back to his spot: he lets it come to him.
                var back = m.Tick - round.at < SticksFor && len < 0.75 && Vec2.Dot(intent.Move, p.Intent.Move) < 0;
                return back ? intent.WithMove(Vec2.Zero) : intent;
            }
            var want = still ? (p.Velocity.Length > 0.5 ? p.Velocity.Normalized() : Vec2.FromAngle(p.Facing)) : intent.Move / len;
            var effort = still ? 0.45 : len;
            var (best, least, side) = (intent.Move, clear, 0);
            var decided = m.Tick - round.at < SticksFor ? round.side : 0;
            var now = p.Intent.Move;
            for (var k = 1; k < Ways.Length; k++)
            {
                var w = Ways[k];
                var way = new Vec2(want.X * w.X - want.Y * w.Y, want.X * w.Y + want.Y * w.X) * effort;
                var turn = k % 2 == 1 ? -1 : 1;
                // Not back the way he came, nor the other side of a man he's already going round.
                var cost = Trouble(m, p, Soon(p, way)) + Bends[k] + (turn == -decided ? OtherSide : 0) + BackAgain * Math.Max(0, -Vec2.Dot(way, now));
                if (cost < least) (best, least, side) = (way, cost, turn);
            }
            if (!still)
            {
                // Or let the other man through.
                var ease = Trouble(m, p, Soon(p, intent.Move * 0.35)) + 0.35;
                if (ease < least) return intent.WithMove(intent.Move * 0.35);
            }
            if (side != 0) round = (side, m.Tick);
            return side == 0 ? intent : intent.WithMove(best);
        }

        /// <summary>Ticks he remembers which way round he was going, and what changing his mind costs beside a collision (about 1).</summary>
        private const int SticksFor = 50;
        private const double OtherSide = 1.5, BackAgain = 1.0;

        /// <summary>How he'll be going a third of a second into a move.</summary>
        private static Vec2 Soon(PlayerState p, Vec2 move) => p.Velocity + (move * p.Skating.TopSpeed - p.Velocity).ClampLength(0.35 * p.Skating.Acceleration + 1.2);

        /// <summary>How much of a collision there is ahead of him going that way: 0 is none.</summary>
        private static double Trouble(Sim.Match m, PlayerState p, Vec2 going)
        {
            var loose = m.Puck.Carrier < 0 && Vec2.Distance(p.Position, m.Puck.Position.XY) < 3.5;
            var sum = 0.0;
            foreach (var q in m.Players)
            {
                if (q == p || !q.OnIce) continue;
                if (q.Side != p.Side && (loose || q.Index == m.Puck.Carrier || p.Index == m.Puck.Carrier)) continue; // the carrier has his own ways past a man
                var d = q.Position - p.Position;
                if (d.LengthSquared > 400) continue;
                var u = going - q.Velocity;
                var uu = u.LengthSquared;
                if (uu < 0.5) continue;
                var t = Vec2.Dot(d, u) / uu;
                if (t <= 0 || t > SeesAhead) continue;
                var by = (d - u * t).Length;
                var room = p.Radius + q.Radius + Daylight;
                if (by < room) sum += (1.2 + (1 - by / room)) * (1.3 - t / SeesAhead) * Math.Min(1.5, Math.Sqrt(uu) / 4);
            }
            // Off the boards isn't a way round.
            if (sum > 0 || going.Length > 1)
            {
                var out_ = RinkGeometry.BoardDistance(p.Position + going * 0.6) + p.Radius;
                if (out_ > 0) sum += Math.Min(1, out_);
            }
            return sum;
        }

        /// <summary>How much room a man leaves himself going round a goal frame.</summary>
        public const double NetBerth = 0.4;

        /// <summary>The same move, bent round a goal frame that's in the way of it. He looks a couple of strides ahead, no further than where he's going.</summary>
        public static SkaterIntent RoundNet(PlayerState p, SkaterIntent intent, Vec2 target)
        {
            var move = intent.Move;
            var net = RinkGeometry.Net(p.Position.X > 0 ? 1 : -1);
            if (move.LengthSquared < 1e-4 || !net.Near(p.Position, 3)) return intent;
            var way = move.Normalized();
            var far = Vec2.Dot(target - p.Position, way);
            var to = p.Position + way * (far > 0.3 && far < 3 ? far : 3);
            var next = net.Way(p.Position, to, NetBerth);
            return next.Equals(to) ? intent : intent.WithMove((next - p.Position).Normalized() * move.Length);
        }

        /// <summary>A push off the boards when the skater is about to run into them.</summary>
        public static Vec2 AvoidBoards(PlayerState p, Vec2 wanted)
        {
            var ahead = p.Position + wanted * 0.35;
            var d = RinkGeometry.BoardDistance(ahead);
            if (d < -1.2) return Vec2.Zero;
            var n = RinkGeometry.InwardNormal(ahead);
            var into = -Vec2.Dot(wanted, n);
            return into > 0 ? n * (into * Math.Min(1, (d + 1.2) / 1.2)) : Vec2.Zero;
        }
    }
}
