using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Design
{
    /// <summary>
    /// Turns layers into things to draw, with one team's palette. The web app's twin is sim-core/src/design.ts:
    /// change both, and match/fixtures/design has what they must agree on.
    /// </summary>
    public sealed class Artist
    {
        public readonly DesignParts Parts;
        private readonly IReadOnlyList<string> _palette;

        public Artist(DesignParts parts, IReadOnlyList<string> palette) => (Parts, _palette) = (parts, palette);

        public string Colour(string c)
        {
            if (c.Length != 1) return c.ToLowerInvariant();
            var i = c[0] - '0';
            return i >= 0 && i < _palette.Count ? _palette[i].ToLowerInvariant() : "#808080";
        }

        /// <summary>A fill over a box w by h, centred on (x, y) and turned r degrees.</summary>
        public Paint? Fill(DesignFill f, double x, double y, double w, double h, double r)
        {
            if (f.Kind == "none") return null;
            var p = new Paint { Kind = f.Kind, A = Colour(f.A), B = Colour(f.B ?? f.A), AOpacity = f.AOpacity ?? 1, BOpacity = f.BOpacity ?? 1 };
            if (f.Kind == "linear")
            {
                var a = (f.Angle ?? 0) * Math.PI / 180;
                var half = Math.Abs(Math.Cos(a)) * w / 2 + Math.Abs(Math.Sin(a)) * h / 2;
                var t = a + r * Math.PI / 180;
                (p.X0, p.Y0, p.X1, p.Y1) = (x - Math.Cos(t) * half, y - Math.Sin(t) * half, x + Math.Cos(t) * half, y + Math.Sin(t) * half);
            }
            else if (f.Kind == "radial") (p.X0, p.Y0, p.X1, p.Y1, p.R) = (x, y, x, y, Math.Max(w, h) / 2);
            return p;
        }

        /// <summary>
        /// A line of text with capitals 100 tall, standing on y = 100 and starting at x = 0. Bent, it runs that many
        /// degrees round a circle, highest in the middle.
        /// </summary>
        public (Outline Path, double Width) Write(string text, string font, double spacing, double bend)
        {
            var glyphs = text.Select(ch => Parts.Glyph(font, ch)).ToList();
            var width = glyphs.Sum(g => g.Width) + spacing * Math.Max(0, glyphs.Count - 1);
            var path = new Outline();
            var x = 0.0;
            var radius = Math.Abs(bend) < 1 ? 0 : width / (bend * Math.PI / 180);
            foreach (var (w, d, slant) in glyphs)
            {
                var lean = new Affine(1, 0, -slant, 1, slant * 100, 0);
                if (radius == 0) path.Add(d, Affine.Move(x, 0).After(lean));
                else
                {
                    var t = (x + w / 2 - width / 2) / radius;
                    path.Add(d, Affine.Move(width / 2 + radius * Math.Sin(t), 100 + radius - radius * Math.Cos(t))
                        .After(Affine.Turn(t * 180 / Math.PI)).After(Affine.Move(-w / 2, -100)).After(lean));
                }
                x += w + spacing;
            }
            return (path, width);
        }

        /// <summary>Text stretched to fill the 100 x 100 box, and how wide it wants to be for its height.</summary>
        public (Outline Path, double Ratio) Words(string text, string font, double bend)
        {
            var (path, _) = Write(text, font, 0, bend);
            if (path.IsEmpty) return (path, 1);
            var (x0, y0, x1, y1) = path.Bounds();
            double w = Math.Max(1, x1 - x0), h = Math.Max(1, y1 - y0);
            return (path.Mapped(new Affine(100 / w, 0, 0, 100 / h, -x0 * 100 / w, -y0 * 100 / h)), w / h);
        }

        /// <summary>
        /// Outlines from the 100 x 100 box bent together that many degrees round a circle, as text is: up in the middle when
        /// positive, down when negative. The inside edge keeps its length and the outside one stretches, and the result
        /// takes up the same room in the box. <paramref name="ratio"/> is how wide they want to be for their height.
        /// </summary>
        public static (List<Outline> Paths, double Ratio) Bend(IReadOnlyList<Outline> paths, double ratio, double bend)
        {
            if (Math.Abs(bend) < 1 || paths.All(p => p.IsEmpty)) return (paths.ToList(), ratio);
            var before = Around(paths);
            var bent = paths.Select(p => p.Bent(ratio, bend)).ToList();
            var after = Around(bent);
            double kx = (before.X1 - before.X0) / Math.Max(1, after.X1 - after.X0), ky = (before.Y1 - before.Y0) / Math.Max(1, after.Y1 - after.Y0);
            var fit = new Affine(kx, 0, 0, ky, before.X0 - after.X0 * kx, before.Y0 - after.Y0 * ky);
            return (bent.Select(p => p.Mapped(fit)).ToList(), ky / kx);
        }

        private static (double X0, double Y0, double X1, double Y1) Around(IEnumerable<Outline> paths)
        {
            var all = paths.Where(p => !p.IsEmpty).Select(p => p.Bounds()).ToList();
            return (all.Min(b => b.X0), all.Min(b => b.Y0), all.Max(b => b.X1), all.Max(b => b.Y1));
        }

        /// <summary>How wide a layer wants to be for its height, bent as it is.</summary>
        public double Ratio(DesignLayer l)
        {
            if (l.Shape == "text") return Words(l.Text ?? "", l.Font ?? "oswald", l.Bend ?? 0).Ratio;
            if (l.Shape.StartsWith("mark.", StringComparison.Ordinal))
                return Parts.Marks.TryGetValue(l.Shape.Substring(5), out var mark) ? Bend(mark.Parts.Select(p => Parts.Parsed(p.D)).ToList(), 1, l.Bend ?? 0).Ratio : 1;
            return Parts.Shapes.TryGetValue(l.Shape, out var s) ? Bend(new[] { Parts.Parsed(s.D) }, s.Ratio, l.Bend ?? 0).Ratio : 1;
        }

        /// <param name="axis">The middle, for a layer that's mirrored.</param>
        public List<DrawItem> Layer(DesignLayer l, double axis)
        {
            var items = new List<DrawItem>();
            var r = l.R ?? 0;
            var m = Affine.Move(l.X, l.Y).After(Affine.Turn(r))
                .After(Affine.Scale((l.FlipX == true ? -1 : 1) * l.W / 100, (l.FlipY == true ? -1 : 1) * l.H / 100)).After(Affine.Move(-50, -50));
            if (l.Shape.StartsWith("mark.", StringComparison.Ordinal))
            {
                if (Parts.Marks.TryGetValue(l.Shape.Substring(5), out var mark))
                {
                    string P(string c) => c == "p" ? Colour(l.Fill.A) : c == "s" ? Colour(l.Fill.B ?? "1") : c;
                    var paths = Bend(mark.Parts.Select(part => Parts.Parsed(part.D)).ToList(), 1, l.Bend ?? 0).Paths;
                    foreach (var (part, path) in mark.Parts.Zip(paths, (a, b) => (a, b)))
                        items.Add(new DrawItem
                        {
                            Path = path.Mapped(m), Fill = part.F == null ? null : Paint.Plain(P(part.F)), Line = part.L == null ? null : P(part.L),
                            Width = (part.W ?? 0) * m.Size, Butt = part.Cap == 1, Opacity = part.O ?? 1,
                        });
                    if (l.Line != null) items.InsertRange(0, Around(items, l.Line));
                }
            }
            else if (Picture.Names(l.Shape))
            {
                if (Parts.Pictures?.Invoke(l.Shape.Substring(Picture.Prefix.Length)) is Picture p)
                    items.Add(new DrawItem { Path = Parts.Parsed("M0 0L100 0L100 100L0 100Z").Mapped(m), Shape = p.Shape.Mapped(m), Fill = new Paint { Kind = "brush", Brush = p, To = m } });
            }
            else
            {
                var path = l.Shape == "text" ? Words(l.Text ?? "", l.Font ?? "oswald", l.Bend ?? 0).Path
                    : Parts.Shapes.TryGetValue(l.Shape, out var s) ? Bend(new[] { Parts.Parsed(s.D) }, s.Ratio, l.Bend ?? 0).Paths[0] : Outline.Empty;
                var line = l.Line != null && l.Line.Width > 0 ? l.Line : null;
                if (!path.IsEmpty)
                    items.Add(new DrawItem { Path = path.Mapped(m), Fill = Fill(l.Fill, l.X, l.Y, l.W, l.H, r), Line = line == null ? null : Colour(line.Color), Width = line == null ? 0 : line.Width * 2 });
            }
            if (l.Opacity is double o)
                foreach (var i in items) i.Opacity *= o;
            if (l.Mirror == true) items.AddRange(items.Select(i => i.Mapped(Affine.Mirror(axis))).ToList());
            return items;
        }

        /// <summary>The same outlines in one colour and a little bigger, to go behind them.</summary>
        public List<DrawItem> Around(IEnumerable<DrawItem> items, DesignLine line)
        {
            var c = Colour(line.Color);
            return items.Where(i => i.Opacity >= 1 && line.Width > 0)
                .Select(i => new DrawItem { Path = i.Shape ?? i.Path, Fill = i.Fill == null ? null : Paint.Plain(c), Line = c, Width = i.Width + 2 * line.Width, Butt = i.Butt }).ToList();
        }

        /// <summary>A whole logo, on its 100 x 100 sheet.</summary>
        public Drawing Logo(IEnumerable<DesignLayer> layers)
        {
            var d = new Drawing(100, 100);
            foreach (var l in layers) d.Items.AddRange(Layer(l, 50));
            return d;
        }
    }
}
