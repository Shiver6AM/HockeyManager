#nullable enable
using System;
using System.Collections.Generic;

namespace HockeyGM.Match.Design
{
    /// <summary>
    /// How a sweater is made. Its cloth is knit; stripes and yokes are panels of the same knit sewn in; numbers, names and crests
    /// are layers of tackle twill, each one held down by a band of zigzag stitches along its edge; and small things are embroidered.
    /// <see cref="Sew"/> takes a drawing and adds the thread. What everything is made of, and how high it sits, goes in
    /// <see cref="Raster.Cloth"/>, for a renderer that can show it.
    /// </summary>
    public static class Needle
    {
        /// <summary>What it is and how high: 1 is about 2 mm. From <see cref="Twill"/> up it's twill, a <see cref="Layer"/> for each piece on another; from <see cref="Thread"/> up it's thread.</summary>
        public const double Knit = 0, Panel = 0.13, Twill = 0.30, Layer = 0.08, TwillMost = 0.54, Embroidered = 0.72, Thread = 0.86;

        /// <summary>Centimetres: how wide the band of stitches along an edge is, how far apart its stitches are, how thick a thread, and the smallest piece that's cut out of twill rather than embroidered.</summary>
        private const double Band = 0.26, Pitch = 0.20, Thick = 0.075, Smallest = 1.0;

        /// <summary>The drawing with its stitches, in centimetres.</summary>
        public static Drawing Sew(Drawing d)
        {
            var to = new Drawing(d.W, d.H);
            foreach (var i in d.Items) Sew(i, to.Items);
            return to;
        }

        private static void Sew(DrawItem i, List<DrawItem> to)
        {
            var solid = i.Opacity >= 0.95 && !i.EvenOdd && !i.Path.IsEmpty;
            if (!solid || i.Sewn < 0 && i.SewnLine < 0)
            {
                to.Add(i);
                return;
            }
            var lined = i.Line != null && i.Width > 0;
            if (Math.Max(i.Sewn, i.SewnLine) < Twill)
            {
                to.Add(i);
                if (i.Sewn >= Panel) Seam(i, to);
                return;
            }
            var (x0, y0, x1, y1) = i.Path.Bounds();
            var small = Math.Min(x1 - x0, y1 - y0) + (lined ? i.Width : 0) < Smallest;
            if (small && i.Fill != null)
            {
                var e = i.Mapped(Affine.Scale(1, 1));
                (e.Sewn, e.SewnLine) = (Embroidered, Embroidered);
                to.Add(e);
                return;
            }
            var flat = Flatten(i.Path);
            // It's as thick as a coin: a little shade lies along the outside of it.
            to.Add(new DrawItem { Path = i.Shape ?? i.Path, Line = "#000000", Width = (lined ? i.Width : 0) + 0.24, Opacity = 0.24 });
            // The line lies behind its fill: its own stitches go down before the piece on top of it does.
            if (lined)
            {
                to.Add(new DrawItem { Path = i.Path, Line = i.Line, Width = i.Width, Butt = i.Butt, Miter = i.Miter, SewnLine = i.SewnLine });
                Edge(flat, i.Width / 2, Math.Min(Band, i.Width * 0.40), (_, _) => i.Line!, to);
            }
            if (i.Fill == null) return;
            to.Add(new DrawItem { Path = i.Path, Fill = i.Fill, Sewn = i.Sewn });
            if (i.Fill.Kind == "brush")
            {
                // A picture is cut out along what there is to see in it, and sewn down there.
                if (i.Shape != null) Edge(Flatten(i.Shape), 0, Band, Matching(i.Fill), to);
            }
            else if (i.Fill.AOpacity > 0.95 && i.Fill.BOpacity > 0.95) Edge(flat, 0, Band, (_, _) => i.Fill.A, to);
        }

        /// <summary>Thread for a picture: whatever colour it is there, from no more spools than it needs.</summary>
        private static Func<double, double, string> Matching(Paint picture)
        {
            var back = picture.To.Inverse();
            var spools = new Dictionary<int, string>();
            return (x, y) =>
            {
                var (u, v) = back.Map(x, y);
                var (r, g, b, _) = picture.Brush!.At(u, v, Band * back.Size);
                int C(double c) => (int)Math.Round(c * 255);
                var near = ((int)(r * 7.99) << 6) | ((int)(g * 7.99) << 3) | (int)(b * 7.99);
                if (!spools.TryGetValue(near, out var spool)) spools[near] = spool = $"#{C(r):x2}{C(g):x2}{C(b):x2}";
                return spool;
            };
        }

        /// <summary>Thread is never quite the colour of the cloth: it catches the light.</summary>
        public static string Shade(string colour, double by)
        {
            var (r, g, b) = Tone.Parse(colour);
            var dark = 0.3 * r + 0.59 * g + 0.11 * b < 0.35;
            double Of(double v) => Math.Max(0, Math.Min(1, dark ? v + (1 - v) * by : v * (1 - by)));
            int C(double v) => (int)Math.Round(Of(v) * 255);
            return $"#{C(r):x2}{C(g):x2}{C(b):x2}";
        }

        private static readonly char[] Moves = { 'M', 'L' };

        private static void Zig(Outline o, double ax, double ay, double bx, double by)
        {
            o.Commands.AddRange(Moves);
            o.Points.Add(ax);
            o.Points.Add(ay);
            o.Points.Add(bx);
            o.Points.Add(by);
        }

        /// <summary>A band of zigzag stitches just inside an edge, which is <paramref name="out_"/> outside the outline.</summary>
        private static void Edge(List<List<(double X, double Y)>> shape, double out_, double wide, Func<double, double, string> colour, List<DrawItem> to)
        {
            if (wide < 0.08) return;
            var threads = new List<(string Colour, Outline Thread)>();
            Outline Of(string c)
            {
                foreach (var (known, thread) in threads)
                    if (known == c) return thread;
                threads.Add((c, new Outline()));
                return threads[^1].Thread;
            }
            foreach (var ring in shape)
            {
                var rail = Rail(shape, ring, out_);
                // The needle goes in on the edge, then a band's width inside it, all the way round.
                var walked = 0.0;
                var at = Pitch / 2;
                var k = 0;
                (double X, double Y)? last = null;
                foreach (var (ax, ay, bx, by, nx, ny, joined) in rail)
                {
                    if (!joined) last = null;
                    double dx = bx - ax, dy = by - ay, len = Math.Sqrt(dx * dx + dy * dy);
                    for (; at <= walked + len; at += Pitch / 2)
                    {
                        var t = len < 1e-9 ? 0 : (at - walked) / len;
                        var in_ = k++ % 2 == 0 ? Thick * 0.3 : wide;
                        double x = ax + dx * t - nx * in_, y = ay + dy * t - ny * in_;
                        if (last is (double lx, double ly)) Zig(Of(colour(ax + dx * t - nx * wide * 0.7, ay + dy * t - ny * wide * 0.7)), lx, ly, x, y);
                        last = (x, y);
                    }
                    walked += len;
                }
            }
            foreach (var (c, thread) in threads) to.Add(new DrawItem { Path = thread, Line = Shade(c, 0.27), Width = Thick, Butt = true, SewnLine = Thread });
        }

        /// <summary>A panel's edge: a seam, and a row of stitches on both sides of it.</summary>
        private static void Seam(DrawItem i, List<DrawItem> to)
        {
            if (i.Fill == null || i.Fill.Kind == "brush") return;
            to.Add(new DrawItem { Path = i.Path, Line = Shade(i.Fill.A, 0.22), Width = 0.07, Butt = true, SewnLine = 0 });
            Rows(Flatten(i.Path), Shade(i.Fill.A, 0.13), 0.24, to);
        }

        /// <summary>Two rows of running stitches, this far either side of a line.</summary>
        public static void Rows(List<List<(double X, double Y)>> lines, string colour, double apart, List<DrawItem> to, double opacity = 1)
        {
            const double Stitch = 0.30, Gap = 0.13;
            var thread = new Outline();
            foreach (var line in lines)
                for (var k = 0; k + 1 < line.Count; k++)
                {
                    var (p, q) = (line[k], line[k + 1]);
                    double dx = q.X - p.X, dy = q.Y - p.Y, len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < Stitch) continue;
                    (dx, dy) = (dx / len, dy / len);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        double ox = -dy * apart * side, oy = dx * apart * side;
                        for (var at = 0.0; at + Stitch <= len; at += Stitch + Gap)
                            Zig(thread, p.X + ox + dx * at, p.Y + oy + dy * at, p.X + ox + dx * (at + Stitch), p.Y + oy + dy * (at + Stitch));
                    }
                }
            if (!thread.IsEmpty) to.Add(new DrawItem { Path = thread, Line = colour, Width = Thick, Butt = true, SewnLine = Panel + 0.08, Opacity = opacity });
        }

        /// <summary>A ring moved out by <paramref name="by"/>, round its outside corners, without the parts that fall inside the shape. Each piece with the way out from it.</summary>
        private static List<(double Ax, double Ay, double Bx, double By, double Nx, double Ny, bool Joined)> Rail(List<List<(double X, double Y)>> shape, List<(double X, double Y)> ring, double by)
        {
            var to = new List<(double, double, double, double, double, double, bool)>();
            var n = ring.Count;
            var way = 0.0;
            for (var i = 0; i < n; i++)
            {
                var (p, q) = (ring[i], ring[(i + 1) % n]);
                way += p.X * q.Y - q.X * p.Y;
            }
            // Out is on the right of a ring that goes one way round and on the left of the other; a hole's out is inside it.
            var side = way > 0 ? 1.0 : -1.0;
            {
                var (p, q) = Longest(ring);
                double dx = q.X - p.X, dy = q.Y - p.Y, len = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy)), e = Math.Min(0.05, len / 4);
                if (Inside(shape, (p.X + q.X) / 2 + dy / len * e * side, (p.Y + q.Y) / 2 - dx / len * e * side)) side = -side;
            }
            var joined = false;
            (double X, double Y) before = (0, 0);
            void Piece(double ax, double ay, double bx, double by_, double nx, double ny)
            {
                double mx = (ax + bx) / 2, my = (ay + by_) / 2;
                // Where the shape doubles back on itself there's no edge there to sew.
                var hidden = by > 0.02 ? Near(shape, mx, my) < by * 0.96 : Inside(shape, mx + nx * 0.04, my + ny * 0.04);
                if (hidden)
                {
                    joined = false;
                    return;
                }
                to.Add((ax, ay, bx, by_, nx, ny, joined));
                joined = true;
            }
            for (var i = 0; i <= n; i++)
            {
                var (p, q) = (ring[i % n], ring[(i + 1) % n]);
                double dx = q.X - p.X, dy = q.Y - p.Y, len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-6) continue;
                (double X, double Y) out_ = (dy / len * side, -dx / len * side);
                if (i > 0 && by > 0.02 && (before.X != 0 || before.Y != 0))
                {
                    double from = Math.Atan2(before.Y, before.X), turn = Math.Atan2(before.X * out_.Y - before.Y * out_.X, before.X * out_.X + before.Y * out_.Y);
                    // Round the outside of a corner.
                    if (turn * side > 0.05)
                    {
                        var steps = Math.Max(1, (int)(Math.Abs(turn) / 0.35));
                        for (var k = 0; k < steps; k++)
                        {
                            double a = from + turn * k / steps, b = from + turn * (k + 1) / steps, m = (a + b) / 2;
                            Piece(p.X + Math.Cos(a) * by, p.Y + Math.Sin(a) * by, p.X + Math.Cos(b) * by, p.Y + Math.Sin(b) * by, Math.Cos(m), Math.Sin(m));
                        }
                    }
                }
                before = out_;
                if (i == n) break;
                // A long side in short pieces, so part of it can be hidden.
                var parts = Math.Max(1, (int)(len / 0.4));
                for (var k = 0; k < parts; k++)
                {
                    double a = len * k / parts, b = len * (k + 1) / parts;
                    Piece(p.X + dx / len * a + out_.X * by, p.Y + dy / len * a + out_.Y * by, p.X + dx / len * b + out_.X * by, p.Y + dy / len * b + out_.Y * by, out_.X, out_.Y);
                }
            }
            return to;
        }

        private static ((double X, double Y), (double X, double Y)) Longest(List<(double X, double Y)> ring)
        {
            var best = (ring[0], ring[0]);
            var most = -1.0;
            for (var i = 0; i < ring.Count; i++)
            {
                var (p, q) = (ring[i], ring[(i + 1) % ring.Count]);
                var len = (q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y);
                if (len > most) (most, best) = (len, (p, q));
            }
            return best;
        }

        private static bool Inside(List<List<(double X, double Y)>> shape, double x, double y)
        {
            var wind = 0;
            foreach (var ring in shape)
                for (var i = 0; i < ring.Count; i++)
                {
                    var (p, q) = (ring[i], ring[(i + 1) % ring.Count]);
                    if (p.Y <= y == q.Y <= y) continue;
                    if (p.X + (q.X - p.X) * (y - p.Y) / (q.Y - p.Y) > x) wind += q.Y > p.Y ? 1 : -1;
                }
            return wind != 0;
        }

        private static double Near(List<List<(double X, double Y)>> shape, double x, double y)
        {
            var best = double.MaxValue;
            foreach (var ring in shape)
                for (var i = 0; i < ring.Count; i++)
                {
                    var (p, q) = (ring[i], ring[(i + 1) % ring.Count]);
                    double dx = q.X - p.X, dy = q.Y - p.Y, dd = dx * dx + dy * dy;
                    var t = dd < 1e-12 ? 0 : Math.Max(0, Math.Min(1, ((x - p.X) * dx + (y - p.Y) * dy) / dd));
                    double ex = p.X + dx * t - x, ey = p.Y + dy * t - y;
                    best = Math.Min(best, ex * ex + ey * ey);
                }
            return Math.Sqrt(best);
        }

        private static List<List<(double X, double Y)>> Flatten(Outline path)
        {
            var rings = new List<List<(double X, double Y)>>();
            var ring = new List<(double X, double Y)>();
            void Done()
            {
                if (ring.Count > 2) rings.Add(ring);
                ring = new List<(double X, double Y)>();
            }
            var v = path.Points;
            var at = 0;
            double x = 0, y = 0;
            foreach (var c in path.Commands)
            {
                if (c == 'Z' || c == 'M') Done();
                if (c == 'Z') continue;
                if (c == 'C')
                {
                    double x1 = v[at], y1 = v[at + 1], x2 = v[at + 2], y2 = v[at + 3], x3 = v[at + 4], y3 = v[at + 5];
                    var length = Math.Abs(x1 - x) + Math.Abs(y1 - y) + Math.Abs(x2 - x1) + Math.Abs(y2 - y1) + Math.Abs(x3 - x2) + Math.Abs(y3 - y2);
                    var n = Math.Max(2, Math.Min(12, 2 + (int)length));
                    for (var i = 1; i <= n; i++)
                    {
                        double t = (double)i / n, u = 1 - t;
                        ring.Add((u * u * u * x + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x3, u * u * u * y + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y3));
                    }
                    (x, y) = (x3, y3);
                }
                else
                {
                    (x, y) = (v[at], v[at + 1]);
                    ring.Add((x, y));
                }
                at += Outline.Count(c);
            }
            Done();
            return rings;
        }
    }
}
