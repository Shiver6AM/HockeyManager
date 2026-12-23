using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Design
{
    /// <summary>
    /// A uniform's pieces laid flat, in centimetres. The body is one sheet round the player: the middle of his back is at
    /// x = 34.5 and of his front at 103.5, with the collar at the top. A sleeve's outside is down its middle, shoulder at
    /// the top; so are the front of the pads, the mask and the blocker, and the outside of the pants.
    /// </summary>
    public sealed class Kit
    {
        public const double BodyW = 138, BodyH = 80, Back = 34.5, Front = 103.5;
        public const double SleeveW = 60, SleeveH = 62;
        public const double SockW = 48, SockH = 48;
        public const double PantsW = 80, PantsH = 35;
        public const double PadW = 78, PadH = 72;
        public const double BlockerW = 49, BlockerH = 38;
        public const double Trapper = 40;
        public const double MaskW = 78, MaskH = 40;
        /// <summary>A sleeve is sewn in this far down its sheet; what's above that is only there to paint past the seam.</summary>
        private const double Armhole = 11.5;
        private const double NameY = 20, NumberY = 41;
        /// <summary>On his upper arm, under the shoulder patch if there is one.</summary>
        private double SleeveNumberY => _u.Jersey.Shoulders.Art == "none" ? 23 : Math.Max(23, Armhole + _u.Jersey.Shoulders.Size + 6.5);

        private readonly TeamDesign _design;
        private readonly Uniform _u;
        private readonly Artist _artist;
        private readonly string _team;
        private readonly Dictionary<string, List<DrawItem>> _logos = new Dictionary<string, List<DrawItem>>();

        /// <summary>
        /// The parts of a jersey people look at, for a sharper picture of each: the middle of his back, the middle of a sleeve
        /// and, round the crest, his front. Left edge, top, width and height in centimetres.
        /// </summary>
        public const double BackX = Back - 24, BackTop = 14, BackW = 48, SleeveX = 20, SleeveTop = 10.5, SleeveCloseW = 20, CloseH = 48, FrontX = Front - 24, FrontW = 48;
        /// <summary>How far down the front's picture starts.</summary>
        public double FrontTop => Math.Max(0, Math.Min(BodyH - CloseH, _u.Jersey.Crest.Y - CloseH / 2));

        public Kit(DesignParts parts, TeamDesign design, Uniform uniform, string teamName)
        {
            (_design, _u, _team) = (design, uniform, teamName);
            _artist = new Artist(parts, design.Palette);
        }

        public string Colour(string c) => _artist.Colour(c);

        /// <summary>Everything on the body but the name and number.</summary>
        public Drawing Body()
        {
            var d = new Drawing(BodyW, BodyH);
            var j = _u.Jersey;
            Cover(d, j.Base);
            Tiles(d, j.Pattern, "body");
            Yoke(d, y => y.Body);
            Bands(d, j.Stripes, "body");
            Rect(d, DesignFill.Solid(j.Collar), BodyW / 2, 0.6, BodyW + 4, 5.2, Needle.Panel);
            Art(d, "back", Back);
            Art(d, "front", Front);
            Crest(d);
            return d;
        }

        public Drawing Sleeve()
        {
            var d = new Drawing(SleeveW, SleeveH);
            var j = _u.Jersey;
            Cover(d, j.Sleeves ?? j.Base);
            Tiles(d, j.Pattern, "sleeves");
            Yoke(d, y => y.Sleeve);
            Bands(d, j.Stripes, "sleeves");
            Art(d, "sleeves", SleeveW / 2);
            Place(d, j.Shoulders.Art, SleeveW / 2, Armhole + j.Shoulders.Size / 2, j.Shoulders.Size, null);
            return d;
        }

        /// <summary>The seams everything is put together with: down the sides and along the hem, or under the arm and round the cuff.</summary>
        public Drawing Seams(bool sleeve)
        {
            double w = sleeve ? SleeveW : BodyW, h = sleeve ? SleeveH : BodyH;
            var d = new Drawing(w, h);
            var up = sleeve ? new[] { 0.0, w } : new[] { 0.0, w / 2, w };
            var lines = new List<List<(double X, double Y)>>();
            foreach (var x in up) lines.Add(new List<(double X, double Y)> { (x, 0), (x, h) });
            var path = new Outline();
            foreach (var x in up)
            {
                path.Commands.AddRange(new[] { 'M', 'L' });
                path.Points.AddRange(new[] { x, 0, x, h });
            }
            d.Items.Add(new DrawItem { Path = path, Line = "#000000", Opacity = 0.3, Width = 0.08, Butt = true, SewnLine = Needle.Knit });
            // The hem is turned up and held with two rows close together.
            lines.Add(new List<(double X, double Y)> { (0, h - (sleeve ? 2.2 : 2.6)), (w, h - (sleeve ? 2.2 : 2.6)) });
            Needle.Rows(lines, "#000000", 0.22, d.Items, 0.2); // (in whatever colour it goes through, only darker)
            return d;
        }

        /// <summary>The name and number, to go over the body.</summary>
        public Drawing Letters(string name, string number)
        {
            var d = new Drawing(BodyW, BodyH);
            var n = _u.Jersey.Name;
            Line(d, name.ToUpperInvariant(), n.Font, DesignFill.Solid(n.Fill), n.Line, null, Back, NameY, n.Size, 36, 8);
            var k = _u.Jersey.Number;
            Line(d, number, k.Font, k.Fill, k.Line, k.Line2, Back, NumberY, k.Size, 40, 6);
            return d;
        }

        public Drawing SleeveNumber(string number)
        {
            var d = new Drawing(SleeveW, SleeveH);
            var k = _u.Jersey.Number;
            var thin = k.Line == null ? null : new DesignLine { Color = k.Line.Color, Width = k.Line.Width / 2 };
            if (k.Sleeves) Line(d, number, k.Font, k.Fill, thin, null, SleeveW / 2, SleeveNumberY, 10, 16, 6);
            return d;
        }

        public Drawing Socks()
        {
            var d = new Drawing(SockW, SockH);
            Cover(d, _u.Socks.Base);
            Tiles(d, _u.Socks.Pattern, "");
            Bands(d, _u.Socks.Stripes, "body");
            return d;
        }

        public Drawing Pants()
        {
            var d = new Drawing(PantsW, PantsH);
            Cover(d, _u.Pants.Base);
            if (_u.Pants.Side != null) Rect(d, _u.Pants.Side, PantsW / 2, PantsH / 2, 6, PantsH + 4, Needle.Panel);
            return d;
        }

        public Drawing Pad() => Gear(PadW, PadH, s => s.Pad);
        public Drawing Blocker() => Gear(BlockerW, BlockerH, s => s.Blocker);
        public Drawing Glove() => Gear(Trapper, Trapper, s => s.Trapper);

        private Drawing Gear(double w, double h, Func<DesignParts.PadStyle, List<DesignParts.PadLayer>> piece)
        {
            var d = new Drawing(w, h);
            Cover(d, DesignFill.Solid(_u.Goalie.Base));
            if (_artist.Parts.Pads.TryGetValue(_u.Goalie.Style, out var style))
                foreach (var l in piece(style))
                    d.Items.AddRange(As(Needle.Panel, _artist.Layer(new DesignLayer { Shape = l.Shape, X = l.X, Y = l.Y, W = l.W, H = l.H, R = l.R, Fill = DesignFill.Solid(l.C == "a" ? _u.Goalie.One : _u.Goalie.Two) }, w / 2)));
            return d;
        }

        public Drawing Mask()
        {
            var d = new Drawing(MaskW, MaskH);
            var k = _u.Goalie.Mask;
            Cover(d, k.Base);
            Tiles(d, k.Pattern, "");
            foreach (var side in new[] { -1, 1 }) Place(d, k.Art, MaskW / 2 + side * 23.5, 19, 12, null);
            if (k.Layers != null)
                foreach (var l in k.Layers)
                    d.Add(_artist.Layer(l, 0), Affine.Move(MaskW / 2, 0));
            return d;
        }

        // ---- the parts of a piece ----

        /// <summary>Say what some of a drawing is made of; each piece of it on top of the last if it's cut out and sewn on.</summary>
        private static List<DrawItem> As(double sewn, List<DrawItem> items)
        {
            foreach (var i in items)
            {
                (i.Sewn, i.SewnLine) = (sewn, sewn);
                if (sewn >= Needle.Twill) sewn = Math.Min(Needle.TwillMost, sewn + Needle.Layer);
            }
            return items;
        }

        private void Rect(Drawing d, DesignFill f, double x, double y, double w, double h, double sewn = Needle.Knit) =>
            d.Items.AddRange(As(sewn, _artist.Layer(new DesignLayer { Shape = "square", X = x, Y = y, W = w, H = h, Fill = f }, 0)));

        /// <summary>The cloth itself, a little past its edges so nothing shows at the seams.</summary>
        private void Cover(Drawing d, DesignFill f) => Rect(d, f, d.W / 2, d.H / 2, d.W + 4, d.H + 4);

        private void Bands(Drawing d, List<DesignStripe>? stripes, string on)
        {
            if (stripes == null) return;
            foreach (var s in stripes)
                if (s.On == on)
                    Rect(d, s.Fill, d.W / 2, d.H * (1 - s.At / 100), d.W + 4, s.Size, Needle.Panel);
        }

        private void Yoke(Drawing d, Func<DesignParts.Yoke, string> piece)
        {
            var y = _u.Jersey.Yoke;
            if (y == null || !_artist.Parts.Yokes.TryGetValue(y.Style, out var style) || piece(style) == "") return;
            var path = _artist.Parts.Parsed(piece(style));
            var (x0, y0, x1, y1) = path.Bounds();
            d.Items.Add(new DrawItem { Path = path, Fill = _artist.Fill(y.Fill, (x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0, 0), Sewn = Needle.Panel });
        }

        /// <summary>A pattern over the whole piece, as one outline, so a gradient runs across all of it.</summary>
        private void Tiles(Drawing d, DesignPattern? p, string on)
        {
            if (p == null || (on != "" && p.On != "all" && p.On != on) || !_artist.Parts.Patterns.TryGetValue(p.Id, out var tile)) return;
            var size = Math.Max(0.5, Math.Min(5, p.Size));
            var m = Affine.Move(d.W / 2, d.H / 2).After(Affine.Turn(p.Angle)).After(Affine.Scale(size, size));
            var reach = Math.Sqrt(d.W * d.W + d.H * d.H) / 2 / size;
            int nx = (int)Math.Ceiling(reach / tile.W), ny = (int)Math.Ceiling(reach / tile.H);
            var one = _artist.Parts.Parsed(tile.D);
            var path = new Outline();
            var slack = Math.Sqrt(tile.W * tile.W + tile.H * tile.H) * size;
            for (var j = -ny; j < ny; j++)
                for (var i = -nx; i < nx; i++)
                {
                    var (cx, cy) = m.Map((i + 0.5) * tile.W, (j + 0.5) * tile.H);
                    if (cx < -slack || cy < -slack || cx > d.W + slack || cy > d.H + slack) continue;
                    path.Add(one, m.After(Affine.Move(i * tile.W, j * tile.H)));
                }
            d.Items.Add(new DrawItem { Path = path, Fill = _artist.Fill(p.Fill, d.W / 2, d.H / 2, d.W, d.H, 0), Opacity = p.Opacity ?? 1 });
        }

        private void Art(Drawing d, string on, double middle)
        {
            if (_u.Jersey.Art == null) return;
            foreach (var l in _u.Jersey.Art)
                if ((l.On ?? "front") == on)
                    d.Add(As(Needle.Twill, _artist.Layer(l, 0)), Affine.Move(middle, 0));
        }

        private void Crest(Drawing d)
        {
            var c = _u.Jersey.Crest;
            if (c.Art == "name") Line(d, _team.ToUpperInvariant(), _u.Jersey.Number.Font, _u.Jersey.Number.Fill, _u.Jersey.Number.Line, null, Front, c.Y, c.Size * 0.4, 46, 6);
            else Place(d, c.Art, Front, c.Y, c.Size, c.Line);
        }

        private void Place(Drawing d, string art, double x, double y, double size, DesignLine? line)
        {
            if (art != "logo" && art != "alt") return;
            if (!_logos.TryGetValue(art, out var items)) _logos[art] = items = As(Needle.Twill + Needle.Layer, _artist.Logo(art == "alt" && _design.Alt != null ? _design.Alt : _design.Logo).Items);
            var m = Affine.Move(x - size / 2, y - size / 2).After(Affine.Scale(size / 100, size / 100));
            if (line != null)
                foreach (var i in _artist.Around(items.Select(i => i.Mapped(m)), line))
                {
                    (i.Sewn, i.SewnLine) = (Needle.Twill, Needle.Twill);
                    d.Items.Add(i);
                }
            d.Add(items, m);
        }

        /// <summary>One line of letters centred on (x, y), <paramref name="size"/> tall and squeezed to fit <paramref name="max"/>.</summary>
        private void Line(Drawing d, string text, string font, DesignFill fill, DesignLine? line, DesignLine? line2, double x, double y, double size, double max, double spacing)
        {
            var (path, width) = _artist.Write(text, font, spacing, 0);
            if (path.IsEmpty) return;
            var k = size / 100;
            var squeeze = Math.Min(1, max / (width * k));
            path = path.Mapped(new Affine(k * squeeze, 0, 0, k, x - width * k * squeeze / 2, y - size / 2));
            var w1 = line?.Width ?? 0;
            if (line2 != null && line2.Width > 0) d.Items.Add(new DrawItem { Path = path, Line = Colour(line2.Color), Width = 2 * (w1 + line2.Width), SewnLine = Needle.Twill });
            d.Items.Add(new DrawItem { Path = path, Fill = _artist.Fill(fill, x, y, width * k * squeeze, size, 0), Line = w1 > 0 ? Colour(line!.Color) : null, Width = 2 * w1, SewnLine = Needle.Twill + Needle.Layer, Sewn = Needle.Twill + 2 * Needle.Layer });
        }
    }
}
