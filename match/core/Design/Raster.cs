using System;
using System.Collections.Generic;
using System.Globalization;

namespace HockeyGM.Match.Design
{
    /// <summary>Colours as numbers, 0 to 1.</summary>
    public static class Tone
    {
        public static (double R, double G, double B) Parse(string hex)
        {
            if (hex.Length != 7 || !int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return (0.5, 0.5, 0.5);
            return ((v >> 16) / 255.0, ((v >> 8) & 255) / 255.0, (v & 255) / 255.0);
        }

        private static double Linear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

        /// <summary>How bright it is, 0 to 1.</summary>
        public static double Luminance((double R, double G, double B) c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);

        /// <summary>1 (the same) to 21 (black on white): how well one reads on the other.</summary>
        public static double Contrast((double R, double G, double B) a, (double R, double G, double B) b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static (double L, double A, double B) Lab((double R, double G, double B) c)
        {
            static double F(double t) => t > 0.008856 ? Math.Pow(t, 1.0 / 3) : 7.787 * t + 16.0 / 116;
            double r = Linear(c.R), g = Linear(c.G), b = Linear(c.B);
            double x = F((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047), y = F(0.2126 * r + 0.7152 * g + 0.0722 * b), z = F((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883);
            return (116 * y - 16, 500 * (x - y), 200 * (y - z));
        }

        /// <summary>How different two colours look (CIE76): 2 is just visible, 100 is black against white.</summary>
        public static double Apart((double R, double G, double B) a, (double R, double G, double B) b)
        {
            var (p, q) = (Lab(a), Lab(b));
            return Math.Sqrt((p.L - q.L) * (p.L - q.L) + (p.A - q.A) * (p.A - q.A) + (p.B - q.B) * (p.B - q.B));
        }
    }

    /// <summary>
    /// A picture that drawings are painted on: RGBA, 8 bits, top row first. Edges are smoothed; overlaps follow the non-zero
    /// rule and colours blend as browsers do, so it matches the same drawing shown as SVG.
    /// </summary>
    public sealed class Raster
    {
        /// <summary>Lines looked at per row of pixels.</summary>
        private const int Sub = 4;

        public readonly int W, H;
        public readonly byte[] Pixels;

        private readonly List<(double X, int Dir)> _hits = new List<(double, int)>();
        private readonly List<(double X, double Y)> _pts = new List<(double, double)>();
        private readonly float[] _line, _fill;

        private struct Edge
        {
            public double X0, Y0, X1, Y1;
            public int Dir;
        }

        public Raster(int w, int h)
        {
            (W, H) = (w, h);
            Pixels = new byte[w * h * 4];
            _line = new float[w + 1];
            _fill = new float[w + 1];
        }

        /// <summary>What each pixel is made of and how high it's sewn, if somebody wants to know (<see cref="Needle"/>).</summary>
        public byte[]? Cloth;

        public Raster Copy()
        {
            var r = new Raster(W, H);
            if (Cloth != null) r.Cloth = (byte[])Cloth.Clone();
            Buffer.BlockCopy(Pixels, 0, r.Pixels, 0, Pixels.Length);
            return r;
        }

        /// <summary>Paint a drawing so its sheet fills the rectangle at (x, y), w by h pixels, and <paramref name="over"/> pixels round it.</summary>
        /// <param name="left">Nothing is painted left of this column, or from <paramref name="right"/> on.</param>
        public void Draw(Drawing d, double x, double y, double w, double h, int over = 0, int left = 0, int right = int.MaxValue)
        {
            double sx = w / d.W, sy = h / d.H;
            int x0 = Math.Max(left, (int)Math.Floor(x) - over), y0 = Math.Max(0, (int)Math.Floor(y) - over);
            int x1 = Math.Min(Math.Min(W, right), (int)Math.Ceiling(x + w) + over), y1 = Math.Min(H, (int)Math.Ceiling(y + h) + over);
            foreach (var i in d.Items) Item(i, x, y, sx, sy, x0, y0, x1, y1);
        }

        private void Item(DrawItem item, double ox, double oy, double sx, double sy, int x0, int y0, int x1, int y1)
        {
            var line = item.Line != null && item.Width > 0 ? Edges(item, true, ox, oy, sx, sy) : null;
            var fill = item.Fill != null ? Edges(item, false, ox, oy, sx, sy) : null;
            double top = double.MaxValue, bottom = double.MinValue;
            foreach (var set in new[] { line, fill })
                if (set != null)
                    foreach (var e in set)
                    {
                        top = Math.Min(top, e.Y0);
                        bottom = Math.Max(bottom, e.Y1);
                    }
            if (bottom <= top) return;
            var lc = line == null ? default : Tone.Parse(item.Line!);
            var p = item.Fill;
            var a = p == null ? default : Tone.Parse(p.A);
            var b = p == null ? default : Tone.Parse(p.B);
            double dx = 0, dy = 0, dd = 1;
            if (p != null && p.Kind == "linear")
            {
                (dx, dy) = (p.X1 - p.X0, p.Y1 - p.Y0);
                dd = Math.Max(1e-9, dx * dx + dy * dy);
            }
            var brush = p?.Brush;
            var back = brush == null ? default : p!.To.Inverse();
            var step = Math.Max(Math.Sqrt(back.A * back.A + back.B * back.B) / sx, Math.Sqrt(back.C * back.C + back.D * back.D) / sy);
            int li = 0, fi = 0;
            var la = new List<Edge>();
            var fa = new List<Edge>();
            var end = Math.Min(y1, (int)Math.Ceiling(Math.Min(bottom, H)));
            for (var row = Math.Max(y0, (int)Math.Floor(Math.Max(top, 0))); row < end; row++)
            {
                var (from, to) = (W, 0);
                if (line != null) Cover(line, ref li, la, row, false, _line, x0, x1, ref from, ref to);
                if (fill != null) Cover(fill, ref fi, fa, row, item.EvenOdd, _fill, x0, x1, ref from, ref to);
                for (var col = from; col < to; col++)
                {
                    double cl = Math.Min(1f, _line[col]), cf = Math.Min(1f, _fill[col]);
                    _line[col] = _fill[col] = 0;
                    if (cl + cf <= 0) continue;
                    double r = lc.R, g = lc.G, bl = lc.B, alpha = cl;
                    if (cf > 0)
                    {
                        double t = 0;
                        if (p!.Kind == "linear") t = (((col + 0.5 - ox) / sx - p.X0) * dx + ((row + 0.5 - oy) / sy - p.Y0) * dy) / dd;
                        else if (p.Kind == "radial")
                        {
                            double rx = (col + 0.5 - ox) / sx - p.X0, ry = (row + 0.5 - oy) / sy - p.Y0;
                            t = Math.Sqrt(rx * rx + ry * ry) / Math.Max(1e-9, p.R);
                        }
                        t = Math.Max(0, Math.Min(1, t));
                        var af = cf * (p.AOpacity + (p.BOpacity - p.AOpacity) * t);
                        double fr = a.R + (b.R - a.R) * t, fg = a.G + (b.G - a.G) * t, fb = a.B + (b.B - a.B) * t;
                        if (brush != null)
                        {
                            var (bx, by) = back.Map((col + 0.5 - ox) / sx, (row + 0.5 - oy) / sy);
                            double solid;
                            (fr, fg, fb, solid) = brush.At(bx, by, step);
                            af = cf *= solid; // (where it's see-through there's no cloth of its own either)
                        }
                        var under = cl * (1 - af);
                        alpha = af + under;
                        if (alpha <= 0) continue;
                        (r, g, bl) = ((fr * af + r * under) / alpha, (fg * af + g * under) / alpha, (fb * af + bl * under) / alpha);
                    }
                    Blend((row * W + col) * 4, r, g, bl, alpha * item.Opacity);
                    if (Cloth == null) continue;
                    ref var made = ref Cloth[row * W + col];
                    if (item.SewnLine >= 0 && cl > 0) made = (byte)(made + (item.SewnLine * 255 - made) * cl + 0.5);
                    if (item.Sewn >= 0 && cf > 0) made = (byte)(made + (item.Sewn * 255 - made) * cf + 0.5);
                }
                _line[W] = _fill[W] = 0;
            }
        }

        private void Blend(int i, double r, double g, double b, double a)
        {
            var under = Pixels[i + 3] / 255.0 * (1 - a);
            var o = a + under;
            if (o <= 0) return;
            byte Mix(double c, byte u) => (byte)(Math.Max(0, Math.Min(1, (c * a + u / 255.0 * under) / o)) * 255 + 0.5);
            Pixels[i] = Mix(r, Pixels[i]);
            Pixels[i + 1] = Mix(g, Pixels[i + 1]);
            Pixels[i + 2] = Mix(b, Pixels[i + 2]);
            Pixels[i + 3] = (byte)(o * 255 + 0.5);
        }

        /// <summary>How much of each pixel in a row the outline covers.</summary>
        private void Cover(List<Edge> edges, ref int next, List<Edge> active, int row, bool evenOdd, float[] cover, int x0, int x1, ref int from, ref int to)
        {
            while (next < edges.Count && edges[next].Y0 < row + 1) active.Add(edges[next++]);
            active.RemoveAll(e => e.Y1 <= row);
            for (var s = 0; s < Sub; s++)
            {
                var y = row + (s + 0.5) / Sub;
                _hits.Clear();
                foreach (var e in active)
                    if (y >= e.Y0 && y < e.Y1)
                        _hits.Add((e.X0 + (e.X1 - e.X0) * (y - e.Y0) / (e.Y1 - e.Y0), e.Dir));
                _hits.Sort((p, q) => p.X.CompareTo(q.X));
                var wind = 0;
                for (var i = 0; i + 1 < _hits.Count; i++)
                {
                    wind += _hits[i].Dir;
                    if (evenOdd ? (wind & 1) == 0 : wind == 0) continue;
                    double a = Math.Max(x0, _hits[i].X), b = Math.Min(x1, _hits[i + 1].X);
                    if (b <= a) continue;
                    int ia = (int)a, ib = (int)b;
                    from = Math.Min(from, ia);
                    to = Math.Max(to, Math.Min(x1, ib + 1));
                    if (ia == ib) cover[ia] += (float)((b - a) / Sub);
                    else
                    {
                        cover[ia] += (float)((ia + 1 - a) / Sub);
                        for (var k = ia + 1; k < ib; k++) cover[k] += 1f / Sub;
                        cover[ib] += (float)((b - ib) / Sub);
                    }
                }
            }
        }

        // ---- outlines to edges ----

        private List<Edge> Edges(DrawItem item, bool line, double ox, double oy, double sx, double sy)
        {
            var edges = new List<Edge>();
            void Edge(double xa, double ya, double xb, double yb)
            {
                (xa, ya, xb, yb) = (ox + xa * sx, oy + ya * sy, ox + xb * sx, oy + yb * sy);
                if (ya == yb) return;
                edges.Add(ya < yb ? new Edge { X0 = xa, Y0 = ya, X1 = xb, Y1 = yb, Dir = 1 } : new Edge { X0 = xb, Y0 = yb, X1 = xa, Y1 = ya, Dir = -1 });
            }
            var scale = Math.Max(sx, sy);
            void Finish(bool closed)
            {
                if (_pts.Count > 1)
                {
                    if (line) Thicken(closed, item.Width / 2, item.Butt, item.Miter, scale, Edge);
                    else
                        for (var i = 0; i < _pts.Count; i++)
                        {
                            var (p, q) = (_pts[i], _pts[(i + 1) % _pts.Count]);
                            Edge(p.X, p.Y, q.X, q.Y);
                        }
                }
                _pts.Clear();
            }
            var v = item.Path.Points;
            var at = 0;
            double x = 0, y = 0;
            foreach (var c in item.Path.Commands)
            {
                if (c == 'Z')
                {
                    Finish(true);
                    continue;
                }
                if (c == 'M') Finish(false);
                if (c == 'C')
                {
                    double x1 = v[at], y1 = v[at + 1], x2 = v[at + 2], y2 = v[at + 3], x3 = v[at + 4], y3 = v[at + 5];
                    var length = (Math.Abs(x1 - x) + Math.Abs(y1 - y) + Math.Abs(x2 - x1) + Math.Abs(y2 - y1) + Math.Abs(x3 - x2) + Math.Abs(y3 - y2)) * scale;
                    var n = Math.Max(3, Math.Min(32, 2 + (int)Math.Sqrt(length)));
                    for (var i = 1; i <= n; i++)
                    {
                        double t = (double)i / n, u = 1 - t;
                        _pts.Add((u * u * u * x + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x3, u * u * u * y + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y3));
                    }
                    (x, y) = (x3, y3);
                }
                else
                {
                    (x, y) = (v[at], v[at + 1]);
                    _pts.Add((x, y));
                }
                at += Outline.Count(c);
            }
            Finish(false);
            edges.Sort((p, q) => p.Y0.CompareTo(q.Y0));
            return edges;
        }

        /// <summary>A line as a row of boxes with a disc at every corner, all wound the same way so they add up.</summary>
        private void Thicken(bool closed, double half, bool butt, double miter, double scale, Action<double, double, double, double> edge)
        {
            if (miter > 0) Points(closed, half, miter, edge);
            var n = _pts.Count;
            var round = Math.Max(6, Math.Min(24, 4 + (int)(half * scale)));
            for (var i = 0; i < n; i++)
            {
                var p = _pts[i];
                if (miter > 0 ? !closed && !butt && (i == 0 || i == n - 1) : closed || !butt || (i > 0 && i < n - 1))
                    for (var k = 0; k < round; k++)
                    {
                        double a = 2 * Math.PI * k / round, b = 2 * Math.PI * (k + 1) / round;
                        edge(p.X + half * Math.Cos(a), p.Y + half * Math.Sin(a), p.X + half * Math.Cos(b), p.Y + half * Math.Sin(b));
                    }
                if (i == n - 1 && !closed) continue;
                var q = _pts[(i + 1) % n];
                double dx = q.X - p.X, dy = q.Y - p.Y, len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-9) continue;
                double nx = -dy / len * half, ny = dx / len * half;
                edge(p.X - nx, p.Y - ny, q.X - nx, q.Y - ny);
                edge(q.X - nx, q.Y - ny, q.X + nx, q.Y + ny);
                edge(q.X + nx, q.Y + ny, p.X + nx, p.Y + ny);
                edge(p.X + nx, p.Y + ny, p.X - nx, p.Y - ny);
            }
        }

        /// <summary>The corners of a line that come to a point: what the boxes leave open on the outside of each.</summary>
        private void Points(bool closed, double half, double miter, Action<double, double, double, double> edge)
        {
            var way = new List<(double X, double Y, double Dx, double Dy)>(); // each corner and the way on from it
            var n = _pts.Count;
            for (var i = 0; i < n; i++)
            {
                var (p, q) = (_pts[i], _pts[(i + 1) % n]);
                double dx = q.X - p.X, dy = q.Y - p.Y, len = Math.Sqrt(dx * dx + dy * dy);
                if (len > 1e-9 && (closed || i < n - 1)) way.Add((p.X, p.Y, dx / len, dy / len));
            }
            for (var i = closed ? 0 : 1; i < way.Count; i++)
            {
                var (a, b) = (way[(i + way.Count - 1) % way.Count], way[i]);
                double cross = a.Dx * b.Dy - a.Dy * b.Dx, dot = a.Dx * b.Dx + a.Dy * b.Dy;
                if (Math.Abs(cross) < 1e-9) continue;
                var o = cross > 0 ? -half : half;
                double x1 = b.X - a.Dy * o, y1 = b.Y + a.Dx * o, x2 = b.X - b.Dy * o, y2 = b.Y + b.Dx * o;
                double tx = (x1 + x2) / 2, ty = (y1 + y2) / 2;
                if (miter * miter * (1 + dot) >= 2) (tx, ty) = (b.X - (a.Dy + b.Dy) * o / (1 + dot), b.Y + (a.Dx + b.Dx) * o / (1 + dot));
                // Wound the way the boxes are, so they add up.
                if (cross < 0) (x1, y1, x2, y2) = (x2, y2, x1, y1);
                edge(b.X, b.Y, x1, y1);
                edge(x1, y1, tx, ty);
                edge(tx, ty, x2, y2);
                edge(x2, y2, b.X, b.Y);
            }
        }

        /// <summary>The average colour of a part of the picture (0 to 1 across and down).</summary>
        public (double R, double G, double B) Average(double x0, double y0, double x1, double y1)
        {
            double r = 0, g = 0, b = 0, n = 0;
            for (var y = (int)(y0 * H); y < Math.Min(H, Math.Ceiling(y1 * H)); y++)
                for (var x = (int)(x0 * W); x < Math.Min(W, Math.Ceiling(x1 * W)); x++)
                {
                    var i = (y * W + x) * 4;
                    r += Pixels[i];
                    g += Pixels[i + 1];
                    b += Pixels[i + 2];
                    n++;
                }
            return n == 0 ? (0.5, 0.5, 0.5) : (r / n / 255, g / n / 255, b / n / 255);
        }
    }
}
