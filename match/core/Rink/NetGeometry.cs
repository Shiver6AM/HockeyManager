using System;
using HockeyGM.Match.Maths;

namespace HockeyGM.Match.Rink
{
    /// <summary>
    /// A goal frame on its goal line: 6 ft between the posts, 4 ft high, 40 in deep at the base and 20 at the top.
    /// The mouth faces centre ice. Posts and crossbar are cylinders of 2⅜ in diameter. Behind them the base pipe swells
    /// out past the posts and curves round the back, a shallower shelf curves round the top, and the netting hangs
    /// straight between the two. What's drawn, the puck and the skaters all use this one shape.
    /// </summary>
    public sealed class NetGeometry
    {
        public const double MouthWidth = 6 * RinkGeometry.Feet;
        public const double Height = 4 * RinkGeometry.Feet;
        public const double Depth = 40 * RinkGeometry.Inches;
        /// <summary>How deep the shelf at the top is.</summary>
        public const double TopDepth = 20 * RinkGeometry.Inches;
        /// <summary>The base at its widest: 8 in more than the mouth on each side.</summary>
        public const double BaseWidth = MouthWidth + 16 * RinkGeometry.Inches;
        public const double PostRadius = 2.375 * RinkGeometry.Inches / 2;

        public static readonly NetGeometry PlusX = new NetGeometry(1);
        public static readonly NetGeometry MinusX = new NetGeometry(-1);

        /// <summary>+1 for the net at the +x end, -1 at the -x end.</summary>
        public int Sign { get; }

        /// <summary>Centre of the goal line between the posts, on the ice.</summary>
        public Vec2 GoalCentre => new Vec2(Sign * RinkGeometry.GoalLineX, 0);

        /// <summary>Unit vector from the goal mouth toward centre ice.</summary>
        public Vec2 Facing => new Vec2(-Sign, 0);

        /// <summary>Centres of the two posts (on the goal line, inner edges 6 ft apart).</summary>
        public Vec2 LeftPost => new Vec2(Sign * RinkGeometry.GoalLineX, MouthWidth / 2 + PostRadius);
        public Vec2 RightPost => new Vec2(Sign * RinkGeometry.GoalLineX, -(MouthWidth / 2 + PostRadius));

        private NetGeometry(int sign)
        {
            Sign = sign;
        }

        // ------------------------------------------------------------------ its shape
        // Half of the frame seen from above, as (behind the goal line, out from the middle): from the post round to the
        // middle of the back. Point k of the base is under point k of the shelf, and the netting is flat between them.

        private static readonly Vec2[] Base = Curve(BaseWidth / 2, Depth, 0.30, 0.62);
        private static readonly Vec2[] Shelf = Curve(MouthWidth / 2, TopDepth, 0.08, 0.40);

        /// <summary>Points along half the frame, post to middle.</summary>
        public static int Points => Base.Length;

        /// <summary>Point <paramref name="k"/> of the frame at height <paramref name="z"/>: how far behind the goal line, how far from the middle.</summary>
        public static Vec2 Outline(int k, double z)
        {
            var up = Math.Max(0, Math.Min(1, z / Height));
            return Base[k] + (Shelf[k] - Base[k]) * up;
        }

        /// <summary>From the post out to the full width, along the side, and round a corner to the back.</summary>
        private static Vec2[] Curve(double half, double depth, double corner, double middle)
        {
            const int bend = 8;
            var pts = new Vec2[bend + 4];
            var post = MouthWidth / 2;
            pts[0] = new Vec2(0, post);
            pts[1] = new Vec2(corner * 0.5, post + (half - post) * 0.68);
            for (var i = 0; i <= bend; i++)
            {
                var a = Math.PI / 2 * i / bend;
                pts[i + 2] = new Vec2(corner + (depth - corner) * DetMath.Sin(a), middle + (half - middle) * DetMath.Cos(a));
            }
            pts[bend + 3] = new Vec2(depth, 0);
            return pts;
        }

        /// <summary>Into the net's own terms: how far behind the goal line, and across.</summary>
        private Vec2 Local(Vec2 p) => new Vec2((p.X - Sign * RinkGeometry.GoalLineX) * Sign, p.Y);
        private Vec2 World(Vec2 q) => new Vec2(Sign * (RinkGeometry.GoalLineX + q.X), q.Y);

        /// <summary>Is a point on the ice within <paramref name="room"/> of the frame, roughly? The quick look before the exact one.</summary>
        public bool Near(Vec2 p, double room)
        {
            var q = Local(p);
            return q.X > -room && q.X < Depth + room && Math.Abs(q.Y) < BaseWidth / 2 + room;
        }

        /// <summary>
        /// How far a point is outside the netting at its height (negative inside), and the nearest spot on it with the way
        /// out from there, both in rink coordinates. <paramref name="lean"/> is how far the netting there leans in as it
        /// rises. The mouth is open unless <paramref name="shut"/>: then the goal line between the posts is a wall as well.
        /// </summary>
        public double Outside(Vec2 p, double z, bool shut, out Vec2 nearest, out Vec2 way, out double lean)
        {
            var local = Local(p);
            var q = new Vec2(local.X, Math.Abs(local.Y));
            var side = local.Y < 0 ? -1 : 1;
            var inside = q.X > 0;
            var best = double.MaxValue;
            var at = Vec2.Zero;
            var normal = new Vec2(-1, 0);
            var slope = 0.0;
            var a = Outline(0, z);
            for (var k = 0; k + 1 < Base.Length; k++)
            {
                var b = Outline(k + 1, z);
                var ab = b - a;
                var n = new Vec2(-ab.Y, ab.X).Normalized(); // out: the curve runs from the post, away and in
                if (Vec2.Dot(q - a, n) > 0) inside = false;
                var t = Math.Max(0, Math.Min(1, Vec2.Dot(q - a, ab) / ab.LengthSquared));
                var c = a + ab * t;
                var d = Vec2.Distance(q, c);
                if (d < best)
                {
                    (best, at, normal) = (d, c, n);
                    var rise = Shelf[k] - Base[k];
                    slope = -Vec2.Dot(rise + (Shelf[k + 1] - Base[k + 1] - rise) * t, n) / Height;
                }
                a = b;
            }
            if (shut)
            {
                var c = new Vec2(0, Math.Min(q.Y, MouthWidth / 2));
                var d = Vec2.Distance(q, c);
                if (d < best) (best, at, normal, slope) = (d, c, new Vec2(-1, 0), 0);
            }
            if (!inside && best > 1e-9) normal = (q - at) / best;
            nearest = World(new Vec2(at.X, at.Y * side));
            way = new Vec2(normal.X * Sign, normal.Y * side);
            lean = slope;
            return inside ? -best : best;
        }

        /// <summary>A man on his skates can't stand in the frame: where he is instead, and the way he was turned aside (zero if he's clear).</summary>
        public Vec2 KeepOut(Vec2 p, double radius, out Vec2 way)
        {
            way = Vec2.Zero;
            if (!Near(p, radius)) return p;
            var d = Outside(p, 0, true, out var at, out var n, out _);
            if (d >= radius) return p;
            way = n;
            return at + n * radius;
        }

        /// <summary>A stick can't go through the netting: the nearest spot outside it.</summary>
        public Vec2 KeepStickOut(Vec2 blade, double radius) => Near(blade, radius) ? KeepOut(blade, radius, out _) : blade;

        /// <summary>Would a man going straight from one spot to another run into the frame?</summary>
        public bool InTheWay(Vec2 from, Vec2 to, double room)
        {
            var steps = (int)(Vec2.Distance(from, to) / 0.2) + 1;
            if (steps > 60) steps = 60;
            var last = Near(from, room) ? Outside(from, 0, true, out _, out _, out _) : double.MaxValue;
            for (var i = 1; i <= steps; i++)
            {
                var p = from + (to - from) * (i / (double)steps);
                if (!Near(p, room)) { last = double.MaxValue; continue; }
                var d = Outside(p, 0, true, out _, out _, out _);
                if (d < room && d < last - 0.01) return true; // (beside it already and moving off is fine)
                last = d;
            }
            return false;
        }

        /// <summary>The next spot on a man's way: where he's going, or the corner of the frame to go round first on the shortest way there.</summary>
        public Vec2 Way(Vec2 from, Vec2 to, double room)
        {
            if (!InTheWay(from, to, room)) return to;
            // A spot right against the frame (a puck leaning on the netting) is got to from just outside it.
            var close = KeepOut(to, room + 0.02, out var against);
            if (against.LengthSquared > 0)
            {
                if (!InTheWay(from, close, room - 0.15)) return InTheWay(from, to, 0.05) ? close : to;
                to = close;
            }
            var n = Corners.Length;
            Span<double> left = stackalloc double[n]; // from each corner on to where he's going
            for (var k = 0; k < n; k++)
            {
                var at = World(Corners[k]);
                left[k] = InTheWay(at, to, room) ? 1e6 : Vec2.Distance(at, to);
            }
            for (var turn = 0; turn < n; turn++) // round the frame from corner to corner, either way
                for (var k = 0; k < n; k++)
                {
                    var next = (k + 1) % n;
                    var step = Vec2.Distance(Corners[k], Corners[next]);
                    left[k] = Math.Min(left[k], left[next] + step);
                    left[next] = Math.Min(left[next], left[k] + step);
                }
            var best = to;
            var least = double.MaxValue;
            for (var k = 0; k < n; k++)
            {
                var at = World(Corners[k]);
                var d = Vec2.Distance(from, at);
                if (d < 0.15) continue;
                // A little less room will do from where he is: beside a corner, the next one is only just in sight, and he'd
                // turn back for the last one, and round again.
                var cost = d + left[k] + (InTheWay(from, at, room - 0.15) ? 1e3 : 0);
                if (cost < least) (least, best) = (cost, at);
            }
            return best;
        }

        /// <summary>Spots round the frame, each in plain sight of the next: in front of a post, off the side, behind, and back round.</summary>
        private static readonly Vec2[] Corners =
        {
            new Vec2(-0.55, 1.25), new Vec2(0.45, 1.70), new Vec2(Depth + 0.5, 1.1),
            new Vec2(Depth + 0.5, -1.1), new Vec2(0.45, -1.70), new Vec2(-0.55, -1.25),
        };

        /// <summary>Is a point inside the goal (past the goal line, between the posts, under the crossbar, within the frame)?</summary>
        public bool Contains(Vec3 p)
        {
            return p.Z >= 0 && p.Z < Height && Near(p.XY, 0) && Outside(p.XY, p.Z, false, out _, out _, out _) < 0;
        }

        /// <summary>Is a point on the ice inside this end's crease?</summary>
        public bool InCrease(Vec2 p)
        {
            var outFront = (Sign * RinkGeometry.GoalLineX - p.X) * Sign;
            return outFront >= 0 && Math.Abs(p.Y) <= RinkGeometry.CreaseHalfWidth && Vec2.Distance(p, GoalCentre) <= RinkGeometry.CreaseRadius;
        }
    }
}
