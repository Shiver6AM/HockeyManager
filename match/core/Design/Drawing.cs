using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HockeyGM.Match.Design
{
    /// <summary>x' = Ax + Cy + E, y' = Bx + Dy + F.</summary>
    public readonly struct Affine
    {
        public readonly double A, B, C, D, E, F;

        public Affine(double a, double b, double c, double d, double e, double f) => (A, B, C, D, E, F) = (a, b, c, d, e, f);

        /// <summary>This after <paramref name="n"/>.</summary>
        public Affine After(in Affine n) => new Affine(
            A * n.A + C * n.B, B * n.A + D * n.B, A * n.C + C * n.D, B * n.C + D * n.D, A * n.E + C * n.F + E, B * n.E + D * n.F + F);

        public (double X, double Y) Map(double x, double y) => (A * x + C * y + E, B * x + D * y + F);

        public static Affine Turn(double degrees)
        {
            var t = degrees * Math.PI / 180;
            return new Affine(Math.Cos(t), Math.Sin(t), -Math.Sin(t), Math.Cos(t), 0, 0);
        }

        public static Affine Move(double x, double y) => new Affine(1, 0, 0, 1, x, y);
        public static Affine Scale(double x, double y) => new Affine(x, 0, 0, y, 0, 0);
        /// <summary>Swaps left and right about x = <paramref name="axis"/>.</summary>
        public static Affine Mirror(double axis) => new Affine(-1, 0, 0, 1, 2 * axis, 0);

        public Affine Inverse()
        {
            var d = A * D - B * C;
            return new Affine(D / d, -B / d, -C / d, A / d, (C * F - D * E) / d, (B * E - A * F) / d);
        }

        /// <summary>How much bigger things get, on average.</summary>
        public double Size => Math.Sqrt(Math.Abs(A * D - B * C));
    }

    /// <summary>An outline: M, L, C and Z commands with their points.</summary>
    public sealed class Outline
    {
        internal readonly List<char> Commands = new List<char>();
        internal readonly List<double> Points = new List<double>();

        public static readonly Outline Empty = new Outline();

        public bool IsEmpty => Points.Count == 0;

        public static Outline Parse(string d)
        {
            var o = new Outline();
            var i = 0;
            while (i < d.Length)
            {
                var ch = d[i];
                if (ch == ' ' || ch == ',')
                {
                    i++;
                    continue;
                }
                if (ch >= 'A' && ch <= 'Z')
                {
                    o.Commands.Add(ch);
                    i++;
                    continue;
                }
                var from = i;
                i++;
                while (i < d.Length && (char.IsDigit(d[i]) || d[i] == '.')) i++;
                o.Points.Add(double.Parse(d.Substring(from, i - from), NumberStyles.Float, CultureInfo.InvariantCulture));
            }
            return o;
        }

        internal static int Count(char c) => c == 'C' ? 6 : c == 'Z' ? 0 : 2;

        public Outline Add(Outline other, in Affine m)
        {
            Commands.AddRange(other.Commands);
            for (var i = 0; i < other.Points.Count; i += 2)
            {
                var (x, y) = m.Map(other.Points[i], other.Points[i + 1]);
                Points.Add(x);
                Points.Add(y);
            }
            return this;
        }

        public Outline Mapped(in Affine m) => new Outline().Add(this, m);

        /// <summary>The box round its points (control points too, so both renderers agree without solving curves).</summary>
        public (double X0, double Y0, double X1, double Y1) Bounds()
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            for (var i = 0; i < Points.Count; i += 2)
            {
                x0 = Math.Min(x0, Points[i]);
                x1 = Math.Max(x1, Points[i]);
                y0 = Math.Min(y0, Points[i + 1]);
                y1 = Math.Max(y1, Points[i + 1]);
            }
            return (x0, y0, x1, y1);
        }

        /// <summary>As SVG writes it, to two decimals.</summary>
        public override string ToString()
        {
            var b = new StringBuilder();
            var p = 0;
            foreach (var c in Commands)
            {
                b.Append(c);
                for (var k = 0; k < Count(c); k++)
                {
                    if (k > 0) b.Append(' ');
                    b.Append(Num(Points[p++]));
                }
            }
            return b.ToString();
        }

        internal static string Num(double v)
        {
            var s = (Math.Floor(v * 100 + 0.5) / 100).ToString("0.##", CultureInfo.InvariantCulture);
            return s == "-0" ? "0" : s;
        }
    }

    /// <summary>What an outline is filled with: a colour or a gradient, placed on the drawing.</summary>
    public sealed class Paint
    {
        /// <summary>solid | linear | radial | brush</summary>
        public string Kind = "solid";
        public string A = "#000000", B = "#000000";
        public double AOpacity = 1, BOpacity = 1;
        /// <summary>Linear: from (X0, Y0) to (X1, Y1). Radial: round (X0, Y0), out to R.</summary>
        public double X0, Y0, X1, Y1, R;
        /// <summary>A picture, or an imported gradient, and where its space lies on the drawing.</summary>
        public Brush? Brush;
        public Affine To;

        public static Paint Plain(string colour) => new Paint { A = colour, B = colour };

        public Paint Mapped(in Affine m)
        {
            var p = (Paint)MemberwiseClone();
            (p.X0, p.Y0) = m.Map(X0, Y0);
            (p.X1, p.Y1) = m.Map(X1, Y1);
            p.R = R * m.Size;
            p.To = m.After(To);
            return p;
        }

        public override string ToString() => Kind switch
        {
            "linear" => $"linear {Outline.Num(X0)} {Outline.Num(Y0)} {Outline.Num(X1)} {Outline.Num(Y1)} {A} {Outline.Num(AOpacity)} {B} {Outline.Num(BOpacity)}",
            "radial" => $"radial {Outline.Num(X0)} {Outline.Num(Y0)} {Outline.Num(R)} {A} {Outline.Num(AOpacity)} {B} {Outline.Num(BOpacity)}",
            "brush" => $"brush {Outline.Num(To.A)} {Outline.Num(To.B)} {Outline.Num(To.C)} {Outline.Num(To.D)} {Outline.Num(To.E)} {Outline.Num(To.F)}",
            _ => $"solid {A} {Outline.Num(AOpacity)}",
        };
    }

    /// <summary>One outline to draw: its line first (behind, with round joins), then its fill, then both seen through <see cref="Opacity"/>.</summary>
    public sealed class DrawItem
    {
        public Outline Path = Outline.Empty;
        public Paint? Fill;
        public string? Line;
        public double Width;
        /// <summary>Open lines end square instead of round.</summary>
        public bool Butt;
        public double Opacity = 1;
        /// <summary>Where the outline crosses itself is a hole, whichever way round it runs.</summary>
        public bool EvenOdd;
        /// <summary>Corners of the line come to a point, up to this many times its width; 0 rounds them.</summary>
        public double Miter;

        public DrawItem Mapped(in Affine m) =>
            new DrawItem { Path = Path.Mapped(m), Fill = Fill?.Mapped(m), Line = Line, Width = Width * m.Size, Butt = Butt, Opacity = Opacity, EvenOdd = EvenOdd, Miter = Miter };

        /// <summary>One line of text; the web app's renderer must come to the same (design.test.ts).</summary>
        public override string ToString() =>
            $"{Path}|{Fill?.ToString() ?? "none"}|{(Line == null ? "none" : $"{Line} {Outline.Num(Width)}{(Butt ? " butt" : "")}")}|{Outline.Num(Opacity)}";
    }

    /// <summary>A drawing: things in order, back to front, on a sheet of this size.</summary>
    public sealed class Drawing
    {
        public readonly double W, H;
        public readonly List<DrawItem> Items = new List<DrawItem>();

        public Drawing(double w, double h) => (W, H) = (w, h);

        public void Add(IEnumerable<DrawItem> items, in Affine m)
        {
            foreach (var i in items) Items.Add(i.Mapped(m));
        }
    }
}
