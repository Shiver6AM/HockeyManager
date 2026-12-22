using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Found = System.Text.RegularExpressions.Match;

namespace HockeyGM.Match.Design
{
    /// <summary>
    /// Reads an SVG file and paints it once, for a <see cref="Picture"/>: shapes, paths, groups, gradients, simple style sheets and
    /// reused parts, which is what drawing programs write for a logo. What it can't do (letters, effects, pictures inside) it leaves out
    /// and says so. It never opens anything the file points to.
    /// </summary>
    public sealed class Svg
    {
        /// <summary>A file with more than this many shapes, or points in them, isn't a logo.</summary>
        private const int Shapes = 4000, Points = 200_000, LinePoints = 30_000, Deep = 60;

        private const string Broken = "it isn't an SVG file that can be read";

        private readonly Dictionary<string, XElement> _ids = new Dictionary<string, XElement>();
        private readonly List<(string Tag, string Class, string Id, Dictionary<string, string> Style)> _rules = new List<(string, string, string, Dictionary<string, string>)>();
        private readonly List<DrawItem> _items = new List<DrawItem>();
        private readonly SortedSet<string> _left = new SortedSet<string>(StringComparer.Ordinal);
        private double _viewW = 100, _viewH = 100;
        private int _points, _linePoints, _visited;

        private Svg() { }

        /// <summary>What's in the file, and what had to be left out ("letters", "effects"). Throws a FormatException that says what's wrong.</summary>
        /// <param name="longest">The picture's longer side, in pixels.</param>
        public static (Raster Picture, IReadOnlyList<string> LeftOut) Paint(byte[] file, int longest = Picture.Largest)
        {
            XDocument doc;
            try
            {
                // Some programs' files need the names they define for themselves; nothing outside the file is ever fetched.
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = 100_000 };
                using var reader = XmlReader.Create(new MemoryStream(file), settings);
                doc = XDocument.Load(reader);
            }
            catch (XmlException)
            {
                throw new FormatException(Broken);
            }
            if (doc.Root == null || doc.Root.Name.LocalName != "svg") throw new FormatException(Broken);
            var s = new Svg();
            try
            {
                return (s.Paint(doc.Root, longest), s._left.ToList());
            }
            catch (OverflowException)
            {
                throw new FormatException(Broken);
            }
        }

        private Raster Paint(XElement root, int longest)
        {
            foreach (var e in root.DescendantsAndSelf())
            {
                if (e.Attribute("id")?.Value is string id && !_ids.ContainsKey(id)) _ids[id] = e;
                if (e.Name.LocalName == "style") Sheet(e.Value);
            }
            (double X, double Y, double W, double H)? view = null;
            var box = Numbers(root.Attribute("viewBox")?.Value ?? "");
            if (box.Count == 4 && box[2] > 0 && box[3] > 0) view = (box[0], box[1], box[2], box[3]);
            else if (Length(root.Attribute("width")?.Value, 0, 0) is var w && w > 0 && Length(root.Attribute("height")?.Value, 0, 0) is var h && h > 0) view = (0, 0, w, h);
            if (view is { } v) (_viewW, _viewH) = (v.W, v.H);
            Walk(root, new State(), Affine.Move(0, 0), 0, true);

            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (var i in _items)
            {
                var (a, b, c, d) = i.Path.Bounds();
                var half = i.Line == null ? 0 : i.Width / 2 * Math.Max(1, i.Miter);
                (x0, y0, x1, y1) = (Math.Min(x0, a - half), Math.Min(y0, b - half), Math.Max(x1, c + half), Math.Max(y1, d + half));
            }
            // What's off the sheet doesn't show.
            if (view is { } on) (x0, y0, x1, y1) = (Math.Max(x0, on.X), Math.Max(y0, on.Y), Math.Min(x1, on.X + on.W), Math.Min(y1, on.Y + on.H));
            if (_items.Count == 0 || !(x1 > x0) || !(y1 > y0))
                throw new FormatException(_left.Count > 0 ? $"there's nothing in it but {string.Join(" and ", _left)}, which can't be used" : "there's nothing to see in it");
            var k = longest / Math.Max(x1 - x0, y1 - y0);
            var r = new Raster(Math.Max(1, (int)Math.Round((x1 - x0) * k)), Math.Max(1, (int)Math.Round((y1 - y0) * k)));
            var sheet = new Drawing(x1 - x0, y1 - y0);
            sheet.Add(_items, Affine.Move(-x0, -y0));
            r.Draw(sheet, 0, 0, r.W, r.H);
            return Picture.Tidy(r);
        }

        // ---------------------------------------------------------------- the tree

        /// <summary>What an element passes on to those inside it.</summary>
        private sealed class State
        {
            public string Fill = "black", Stroke = "none", Colour = "black", Cap = "butt", Join = "miter";
            public double FillOpacity = 1, StrokeOpacity = 1, Opacity = 1, Width = 1, Miter = 4;
            public bool EvenOdd, Hidden;
            public State Copy() => (State)MemberwiseClone();
        }

        private void Walk(XElement e, State from, Affine m, int depth, bool root = false)
        {
            if (depth > Deep || ++_visited > 20 * Shapes) throw new FormatException("it's too complicated");
            var tag = e.Name.LocalName;
            if (e.Name.NamespaceName != "" && e.Name.NamespaceName != "http://www.w3.org/2000/svg") return; // a program's own notes
            switch (tag)
            {
                case "text":
                    _left.Add("letters");
                    return;
                case "image":
                case "foreignObject":
                    _left.Add("pictures inside it");
                    return;
                case "svg": case "g": case "a": case "switch": case "symbol": case "use":
                case "path": case "rect": case "circle": case "ellipse": case "line": case "polyline": case "polygon":
                    break;
                default:
                    return; // defs, titles, clips and so on aren't drawn themselves
            }
            var style = Style(e);
            string? Of(string name) => style.TryGetValue(name, out var v) && v != "inherit" ? v : null;
            if (Of("display") == "none") return;
            var s = from.Copy();
            s.Colour = Of("color") ?? s.Colour;
            s.Fill = Of("fill") ?? s.Fill;
            s.Stroke = Of("stroke") ?? s.Stroke;
            if (s.Fill.Equals("currentcolor", StringComparison.OrdinalIgnoreCase)) s.Fill = s.Colour;
            if (s.Stroke.Equals("currentcolor", StringComparison.OrdinalIgnoreCase)) s.Stroke = s.Colour;
            s.FillOpacity = Share(Of("fill-opacity"), s.FillOpacity);
            s.StrokeOpacity = Share(Of("stroke-opacity"), s.StrokeOpacity);
            s.Opacity *= Share(Of("opacity"), 1);
            s.Width = Math.Max(0, Length(Of("stroke-width"), Diagonal, s.Width));
            s.Miter = Math.Max(1, Length(Of("stroke-miterlimit"), 0, s.Miter));
            s.Cap = Of("stroke-linecap") ?? s.Cap;
            s.Join = Of("stroke-linejoin") ?? s.Join;
            if (Of("fill-rule") is string rule) s.EvenOdd = rule == "evenodd";
            if (Of("visibility") is string seen) s.Hidden = seen != "visible";
            if ((Of("filter") ?? "none") != "none" || (Of("mask") ?? "none") != "none") _left.Add("effects");
            if (Of("stroke-dasharray") is string dash && dash != "none" && s.Stroke != "none") _left.Add("dashes");
            if (!root && Of("transform") is string t) m = m.After(Transform(t));

            double N(string name, double of, double usual = 0) => Length(e.Attribute(name)?.Value, of, usual);
            switch (tag)
            {
                case "use":
                {
                    var link = e.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value ?? "";
                    if (!link.StartsWith("#", StringComparison.Ordinal) || !_ids.TryGetValue(link.Substring(1), out var part)) return;
                    m = m.After(Affine.Move(N("x", _viewW), N("y", _viewH)));
                    if (part.Name.LocalName == "symbol") m = Fit(part, N("width", _viewW, 0), N("height", _viewH, 0), m);
                    Walk(part, s, m, depth + 1);
                    return;
                }
                case "svg" when !root:
                    m = Fit(e, N("width", _viewW, _viewW), N("height", _viewH, _viewH), m.After(Affine.Move(N("x", _viewW), N("y", _viewH))));
                    break;
            }
            if (tag == "svg" || tag == "g" || tag == "a" || tag == "switch" || tag == "symbol")
            {
                foreach (var c in e.Elements()) Walk(c, s, m, depth + 1);
                return;
            }
            var path = tag switch
            {
                "path" => PathOf(Of("d") ?? ""),
                "rect" => Rect(N("x", _viewW), N("y", _viewH), N("width", _viewW), N("height", _viewH), N("rx", _viewW, -1), N("ry", _viewH, -1)),
                "circle" => Oval(N("cx", _viewW), N("cy", _viewH), N("r", Diagonal), N("r", Diagonal)),
                "ellipse" => Oval(N("cx", _viewW), N("cy", _viewH), N("rx", _viewW), N("ry", _viewH)),
                "line" => new Pen().Move(N("x1", _viewW), N("y1", _viewH)).Line(N("x2", _viewW), N("y2", _viewH)).Path,
                _ => Poly(Numbers(e.Attribute("points")?.Value ?? ""), tag == "polygon"),
            };
            if (path.IsEmpty || s.Hidden) return;
            Shape(path, s, m, tag == "line");
        }

        private double Diagonal => Math.Sqrt((_viewW * _viewW + _viewH * _viewH) / 2);

        /// <summary>A part with a view of its own, fitted in the middle of the room it's given.</summary>
        private static Affine Fit(XElement e, double w, double h, Affine m)
        {
            var v = Numbers(e.Attribute("viewBox")?.Value ?? "");
            if (v.Count != 4 || v[2] <= 0 || v[3] <= 0) return m;
            if (w <= 0) w = v[2];
            if (h <= 0) h = v[3];
            var k = Math.Min(w / v[2], h / v[3]);
            return m.After(new Affine(k, 0, 0, k, (w - v[2] * k) / 2 - v[0] * k, (h - v[3] * k) / 2 - v[1] * k));
        }

        private void Shape(Outline path, State s, Affine m, bool open)
        {
            var on = path.Mapped(m);
            _points += on.Points.Count / 2;
            if (_items.Count >= Shapes || _points > Points) throw new FormatException($"it's too complicated (more than {Shapes} shapes or {Points / 1000},000 points)");
            foreach (var v in on.Points)
                if (double.IsNaN(v) || Math.Abs(v) > 1e7) throw new FormatException(Broken);
            if (!open && Fill(s.Fill, s, path, m) is Paint p)
                _items.Add(new DrawItem { Path = on, Fill = p, Opacity = s.FillOpacity * s.Opacity, EvenOdd = s.EvenOdd });
            if (s.Width <= 0 || Fill(s.Stroke, s, path, m) is not Paint l) return;
            _linePoints += on.Points.Count / 2;
            if (_linePoints > LinePoints) throw new FormatException("its lines are too complicated");
            // Lines are one colour here: a gradient's middle stands in for it.
            var c = l.Brush is SvgGradient g ? g.Middle : (0, 0, 0, l.AOpacity);
            _items.Add(new DrawItem
            {
                Path = on, Line = l.Brush == null ? l.A : Hex(c.Item1, c.Item2, c.Item3), Width = s.Width * m.Size, Opacity = c.Item4 * s.StrokeOpacity * s.Opacity,
                Butt = s.Cap == "butt", Miter = s.Join.StartsWith("miter", StringComparison.Ordinal) ? s.Miter : 0,
            });
        }

        // ---------------------------------------------------------------- colours

        private static string Hex(double r, double g, double b)
        {
            static int I(double v) => (int)(Math.Max(0, Math.Min(1, v)) * 255 + 0.5);
            return $"#{I(r):x2}{I(g):x2}{I(b):x2}";
        }

        private Paint? Fill(string text, State s, Outline path, Affine m)
        {
            text = text.Trim();
            if (text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
            {
                var end = text.IndexOf(')');
                var id = end < 0 ? "" : text.Substring(4, end - 4).Trim(' ', '"', '\'').TrimStart('#');
                if (_ids.TryGetValue(id, out var e) && Gradient(e, path) is var (brush, to)) return new Paint { Kind = "brush", Brush = brush, To = m.After(to) };
                if (e?.Name.LocalName == "pattern") _left.Add("patterns");
                text = end < 0 ? "none" : text.Substring(end + 1).Trim();
                if (text == "") return null;
            }
            if (Colour(text, s.Colour) is not { } c || c.A <= 0) return null;
            return new Paint { A = Hex(c.R, c.G, c.B), B = Hex(c.R, c.G, c.B), AOpacity = c.A, BOpacity = c.A };
        }

        private (SvgGradient, Affine)? Gradient(XElement e, Outline path)
        {
            var kind = e.Name.LocalName;
            if (kind != "linearGradient" && kind != "radialGradient") return null;
            // A gradient may lean on another for what it doesn't say.
            var chain = new List<XElement> { e };
            while (chain.Count < 10 && chain[^1].Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value is string link && link.StartsWith("#", StringComparison.Ordinal)
                && _ids.TryGetValue(link.Substring(1), out var next) && !chain.Contains(next)) chain.Add(next);
            string? Of(string name) => chain.Select(c => c.Attribute(name)?.Value).FirstOrDefault(v => v != null);
            var stops = chain.Select(c => c.Elements().Where(x => x.Name.LocalName == "stop").ToList()).FirstOrDefault(l => l.Count > 0);
            if (stops == null) return null;
            var g = new SvgGradient { Radial = kind == "radialGradient", Spread = Of("spreadMethod") ?? "pad" };
            var last = 0.0;
            foreach (var x in stops)
            {
                var style = Style(x);
                last = Math.Max(last, Math.Max(0, Math.Min(1, Length(style.TryGetValue("offset", out var o) ? o : null, 1, 0))));
                var c = Colour(style.TryGetValue("stop-color", out var sc) ? sc : "black", style.TryGetValue("color", out var cc) ? cc : "black") ?? (0, 0, 0, 1);
                g.Stops.Add((last, c.R, c.G, c.B, c.A * Share(style.TryGetValue("stop-opacity", out var so) ? so : null, 1)));
            }
            var user = Of("gradientUnits") == "userSpaceOnUse";
            var (w, h, d) = user ? (_viewW, _viewH, Diagonal) : (1.0, 1.0, 1.0);
            double N(string name, double of, double usual) => Length(Of(name), of, usual);
            if (g.Radial)
            {
                (g.X1, g.Y1, g.R) = (N("cx", w, w / 2), N("cy", h, h / 2), N("r", d, d / 2));
                (g.X0, g.Y0) = (N("fx", w, g.X1), N("fy", h, g.Y1));
            }
            else (g.X0, g.Y0, g.X1, g.Y1) = (N("x1", w, 0), N("y1", h, 0), N("x2", w, w), N("y2", h, 0));
            var to = Of("gradientTransform") is string t ? Transform(t) : Affine.Move(0, 0);
            if (user) return (g, to);
            var (x0, y0, x1, y1) = path.Bounds();
            return (g, new Affine(Math.Max(1e-6, x1 - x0), 0, 0, Math.Max(1e-6, y1 - y0), x0, y0).After(to));
        }

        private static (double R, double G, double B, double A)? Colour(string text, string current)
        {
            text = text.Trim().ToLowerInvariant();
            if (text == "currentcolor") text = current.Trim().ToLowerInvariant();
            if (text == "none" || text == "transparent" || text == "currentcolor") return null;
            if (text.StartsWith("#", StringComparison.Ordinal))
            {
                var h = text.Substring(1);
                if (h.Length == 3 || h.Length == 4) h = string.Concat(h.Select(c => new string(c, 2)));
                if (h.Length == 6) h += "ff";
                if (h.Length != 8 || !uint.TryParse(h, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v)) return (0, 0, 0, 1);
                return ((v >> 24) / 255.0, ((v >> 16) & 255) / 255.0, ((v >> 8) & 255) / 255.0, (v & 255) / 255.0);
            }
            var open = text.IndexOf('(');
            if (open > 0)
            {
                var parts = Regex.Matches(text.Substring(open), @"([-+]?[0-9.]+(?:e[-+]?\d+)?)(%?)").Cast<Found>()
                    .Select(x => (V: Number(x.Groups[1].Value), Cent: x.Groups[2].Value == "%")).ToList();
                if (parts.Count < 3) return (0, 0, 0, 1);
                var a = parts.Count > 3 ? Math.Max(0, Math.Min(1, parts[3].Cent ? parts[3].V / 100 : parts[3].V)) : 1;
                double C(int i) => Math.Max(0, Math.Min(1, parts[i].Cent ? parts[i].V / 100 : parts[i].V / 255));
                if (text.StartsWith("rgb", StringComparison.Ordinal)) return (C(0), C(1), C(2), a);
                if (!text.StartsWith("hsl", StringComparison.Ordinal)) return (0, 0, 0, 1);
                double hue = parts[0].V / 30, s = Math.Min(1, parts[1].V / 100), l = Math.Min(1, parts[2].V / 100), k = s * Math.Min(l, 1 - l);
                double F(double n)
                {
                    var q = (n + hue) % 12;
                    if (q < 0) q += 12;
                    return l - k * Math.Max(-1, Math.Min(Math.Min(q - 3, 9 - q), 1));
                }
                return (F(0), F(8), F(4), a);
            }
            return Names.TryGetValue(text, out var named) ? (((named >> 16) & 255) / 255.0, ((named >> 8) & 255) / 255.0, (named & 255) / 255.0, 1) : (0, 0, 0, 1);
        }

        private static readonly Dictionary<string, int> Names =
            ("aliceblue f0f8ff antiquewhite faebd7 aqua 00ffff aquamarine 7fffd4 azure f0ffff beige f5f5dc bisque ffe4c4 black 000000 blanchedalmond ffebcd blue 0000ff blueviolet 8a2be2 brown a52a2a burlywood deb887 "
            + "cadetblue 5f9ea0 chartreuse 7fff00 chocolate d2691e coral ff7f50 cornflowerblue 6495ed cornsilk fff8dc crimson dc143c cyan 00ffff darkblue 00008b darkcyan 008b8b darkgoldenrod b8860b darkgray a9a9a9 "
            + "darkgreen 006400 darkgrey a9a9a9 darkkhaki bdb76b darkmagenta 8b008b darkolivegreen 556b2f darkorange ff8c00 darkorchid 9932cc darkred 8b0000 darksalmon e9967a darkseagreen 8fbc8f darkslateblue 483d8b "
            + "darkslategray 2f4f4f darkslategrey 2f4f4f darkturquoise 00ced1 darkviolet 9400d3 deeppink ff1493 deepskyblue 00bfff dimgray 696969 dimgrey 696969 dodgerblue 1e90ff firebrick b22222 floralwhite fffaf0 "
            + "forestgreen 228b22 fuchsia ff00ff gainsboro dcdcdc ghostwhite f8f8ff gold ffd700 goldenrod daa520 gray 808080 green 008000 greenyellow adff2f grey 808080 honeydew f0fff0 hotpink ff69b4 indianred cd5c5c "
            + "indigo 4b0082 ivory fffff0 khaki f0e68c lavender e6e6fa lavenderblush fff0f5 lawngreen 7cfc00 lemonchiffon fffacd lightblue add8e6 lightcoral f08080 lightcyan e0ffff lightgoldenrodyellow fafad2 "
            + "lightgray d3d3d3 lightgreen 90ee90 lightgrey d3d3d3 lightpink ffb6c1 lightsalmon ffa07a lightseagreen 20b2aa lightskyblue 87cefa lightslategray 778899 lightslategrey 778899 lightsteelblue b0c4de "
            + "lightyellow ffffe0 lime 00ff00 limegreen 32cd32 linen faf0e6 magenta ff00ff maroon 800000 mediumaquamarine 66cdaa mediumblue 0000cd mediumorchid ba55d3 mediumpurple 9370db mediumseagreen 3cb371 "
            + "mediumslateblue 7b68ee mediumspringgreen 00fa9a mediumturquoise 48d1cc mediumvioletred c71585 midnightblue 191970 mintcream f5fffa mistyrose ffe4e1 moccasin ffe4b5 navajowhite ffdead navy 000080 "
            + "oldlace fdf5e6 olive 808000 olivedrab 6b8e23 orange ffa500 orangered ff4500 orchid da70d6 palegoldenrod eee8aa palegreen 98fb98 paleturquoise afeeee palevioletred db7093 papayawhip ffefd5 "
            + "peachpuff ffdab9 peru cd853f pink ffc0cb plum dda0dd powderblue b0e0e6 purple 800080 rebeccapurple 663399 red ff0000 rosybrown bc8f8f royalblue 4169e1 saddlebrown 8b4513 salmon fa8072 sandybrown f4a460 "
            + "seagreen 2e8b57 seashell fff5ee sienna a0522d silver c0c0c0 skyblue 87ceeb slateblue 6a5acd slategray 708090 slategrey 708090 snow fffafa springgreen 00ff7f steelblue 4682b4 tan d2b48c teal 008080 "
            + "thistle d8bfd8 tomato ff6347 turquoise 40e0d0 violet ee82ee wheat f5deb3 white ffffff whitesmoke f5f5f5 yellow ffff00 yellowgreen 9acd32")
            .Split(' ').Select((v, i) => (v, i)).GroupBy(p => p.i / 2).ToDictionary(g => g.First().v, g => int.Parse(g.Last().v, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));

        // ---------------------------------------------------------------- styles

        private static Dictionary<string, string> Declared(string text)
        {
            var o = new Dictionary<string, string>();
            foreach (var part in text.Split(';'))
            {
                var at = part.IndexOf(':');
                if (at > 0) o[part.Substring(0, at).Trim().ToLowerInvariant()] = part.Substring(at + 1).Replace("!important", "").Trim();
            }
            return o;
        }

        /// <summary>Rules for a tag, a class or an id. Fancier ones aren't used in drawings.</summary>
        private void Sheet(string css)
        {
            css = Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);
            foreach (Found r in Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}"))
            {
                var style = Declared(r.Groups[2].Value);
                foreach (var one in r.Groups[1].Value.Split(','))
                {
                    var m = Regex.Match(one.Trim(), @"^(\*|[\w-]*)(?:\.([\w-]+))?(?:#([\w-]+))?$");
                    if (m.Success && m.Length > 0 && _rules.Count < 2000) _rules.Add((m.Groups[1].Value == "*" ? "" : m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, style));
                }
            }
        }

        /// <summary>What an element says about itself: its attributes, then the sheet's rules (tags, classes, ids), then its own style.</summary>
        private Dictionary<string, string> Style(XElement e)
        {
            var o = new Dictionary<string, string>();
            foreach (var a in e.Attributes())
                if (a.Name.NamespaceName == "") o[a.Name.LocalName] = a.Value.Trim();
            if (_rules.Count > 0)
            {
                var id = e.Attribute("id")?.Value ?? "";
                var classes = (e.Attribute("class")?.Value ?? "").Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var r in _rules.Where(r => (r.Tag == "" || r.Tag == e.Name.LocalName) && (r.Class == "" || classes.Contains(r.Class)) && (r.Id == "" || r.Id == id))
                    .OrderBy(r => (r.Id != "" ? 4 : 0) + (r.Class != "" ? 2 : 0) + (r.Tag != "" ? 1 : 0)))
                    foreach (var (k, v) in r.Style) o[k] = v;
            }
            if (e.Attribute("style")?.Value is string own)
                foreach (var (k, v) in Declared(own)) o[k] = v;
            return o;
        }

        // ---------------------------------------------------------------- numbers

        private static double Number(string s)
        {
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || double.IsNaN(v) || double.IsInfinity(v)) throw new FormatException(Broken);
            return v;
        }

        private static readonly Regex Num = new Regex(@"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.CultureInvariant);

        private static List<double> Numbers(string s) => Num.Matches(s).Cast<Found>().Select(m => Number(m.Value)).ToList();

        /// <summary>A length in the drawing's units; per cent are of <paramref name="of"/>.</summary>
        private static double Length(string? s, double of, double usual)
        {
            if (string.IsNullOrWhiteSpace(s)) return usual;
            var m = Num.Match(s);
            if (!m.Success) return usual;
            return Number(m.Value) * s.Substring(m.Index + m.Length).Trim() switch
            {
                "%" => of / 100,
                "pt" => 96 / 72.0,
                "pc" => 16,
                "mm" => 96 / 25.4,
                "cm" => 96 / 2.54,
                "in" => 96,
                "em" => 16,
                _ => 1,
            };
        }

        private static double Share(string? s, double usual) => Math.Max(0, Math.Min(1, Length(s, 1, usual)));

        private static Affine Transform(string s)
        {
            var m = Affine.Move(0, 0);
            foreach (Found t in Regex.Matches(s, @"(\w+)\s*\(([^)]*)\)"))
            {
                var v = Numbers(t.Groups[2].Value);
                double V(int i, double usual = 0) => i < v.Count ? v[i] : usual;
                if (v.Count == 0) continue;
                m = m.After(t.Groups[1].Value switch
                {
                    "matrix" when v.Count >= 6 => new Affine(v[0], v[1], v[2], v[3], v[4], v[5]),
                    "translate" => Affine.Move(V(0), V(1)),
                    "scale" => Affine.Scale(V(0), V(1, V(0))),
                    "rotate" => Affine.Move(V(1), V(2)).After(Affine.Turn(V(0))).After(Affine.Move(-V(1), -V(2))),
                    "skewX" => new Affine(1, 0, Math.Tan(V(0) * Math.PI / 180), 1, 0, 0),
                    "skewY" => new Affine(1, Math.Tan(V(0) * Math.PI / 180), 0, 1, 0, 0),
                    _ => Affine.Move(0, 0),
                });
            }
            return m;
        }

        // ---------------------------------------------------------------- shapes

        /// <summary>Draws an outline of lines and cubic curves.</summary>
        private sealed class Pen
        {
            public readonly Outline Path = new Outline();
            public double X, Y;
            private double _startX, _startY;
            private bool _shut = true;

            public Pen Move(double x, double y)
            {
                Path.Commands.Add('M');
                Put(x, y);
                (_startX, _startY, _shut) = (x, y, false);
                return this;
            }

            private void Put(double x, double y)
            {
                Path.Points.Add(x);
                Path.Points.Add(y);
                (X, Y) = (x, y);
            }

            private void Ready()
            {
                if (_shut) Move(X, Y);
            }

            public Pen Line(double x, double y)
            {
                Ready();
                Path.Commands.Add('L');
                Put(x, y);
                return this;
            }

            public Pen Curve(double x1, double y1, double x2, double y2, double x, double y)
            {
                Ready();
                Path.Commands.Add('C');
                Put(x1, y1);
                Put(x2, y2);
                Put(x, y);
                return this;
            }

            public Pen Close()
            {
                if (_shut) return this;
                Path.Commands.Add('Z');
                (X, Y, _shut) = (_startX, _startY, true);
                return this;
            }

            /// <summary>Part of an ellipse from here to (x, y), as SVG's A command has it.</summary>
            public Pen Arc(double rx, double ry, double turn, bool large, bool sweep, double x, double y)
            {
                (rx, ry) = (Math.Abs(rx), Math.Abs(ry));
                if (rx < 1e-9 || ry < 1e-9) return Line(x, y);
                if (Math.Abs(x - X) < 1e-12 && Math.Abs(y - Y) < 1e-12) return this;
                var f = turn * Math.PI / 180;
                double cos = Math.Cos(f), sin = Math.Sin(f), dx = (X - x) / 2, dy = (Y - y) / 2;
                double a = cos * dx + sin * dy, b = -sin * dx + cos * dy;
                var big = a * a / (rx * rx) + b * b / (ry * ry);
                if (big > 1) (rx, ry) = (rx * Math.Sqrt(big), ry * Math.Sqrt(big));
                var under = rx * rx * b * b + ry * ry * a * a;
                var k = Math.Sqrt(Math.Max(0, (rx * rx * ry * ry - under) / under)) * (large == sweep ? -1 : 1);
                double cx = k * rx * b / ry, cy = -k * ry * a / rx;
                double mx = cos * cx - sin * cy + (X + x) / 2, my = sin * cx + cos * cy + (Y + y) / 2;
                double from = Math.Atan2((b - cy) / ry, (a - cx) / rx), by = Math.Atan2((-b - cy) / ry, (-a - cx) / rx) - from;
                if (sweep && by < 0) by += 2 * Math.PI;
                if (!sweep && by > 0) by -= 2 * Math.PI;
                var n = Math.Max(1, (int)Math.Ceiling(Math.Abs(by) / (Math.PI / 2) - 1e-9));
                double step = by / n, hand = 4.0 / 3 * Math.Tan(step / 4);
                (double, double) On(double c, double s) => (mx + cos * rx * c - sin * ry * s, my + sin * rx * c + cos * ry * s);
                for (var i = 0; i < n; i++)
                {
                    double p = from + i * step, q = p + step;
                    var (x1, y1) = On(Math.Cos(p) - hand * Math.Sin(p), Math.Sin(p) + hand * Math.Cos(p));
                    var (x2, y2) = On(Math.Cos(q) + hand * Math.Sin(q), Math.Sin(q) - hand * Math.Cos(q));
                    var (ex, ey) = i == n - 1 ? (x, y) : On(Math.Cos(q), Math.Sin(q));
                    Curve(x1, y1, x2, y2, ex, ey);
                }
                return this;
            }
        }

        private static Outline Rect(double x, double y, double w, double h, double rx, double ry)
        {
            if (w <= 0 || h <= 0) return Outline.Empty;
            if (rx < 0) rx = Math.Max(0, ry);
            if (ry < 0) ry = rx;
            (rx, ry) = (Math.Min(rx, w / 2), Math.Min(ry, h / 2));
            if (rx <= 0 || ry <= 0) return new Pen().Move(x, y).Line(x + w, y).Line(x + w, y + h).Line(x, y + h).Close().Path;
            return new Pen().Move(x + rx, y).Line(x + w - rx, y).Arc(rx, ry, 0, false, true, x + w, y + ry).Line(x + w, y + h - ry).Arc(rx, ry, 0, false, true, x + w - rx, y + h)
                .Line(x + rx, y + h).Arc(rx, ry, 0, false, true, x, y + h - ry).Line(x, y + ry).Arc(rx, ry, 0, false, true, x + rx, y).Close().Path;
        }

        private static Outline Oval(double cx, double cy, double rx, double ry) =>
            rx <= 0 || ry <= 0 ? Outline.Empty : new Pen().Move(cx + rx, cy).Arc(rx, ry, 0, false, true, cx - rx, cy).Arc(rx, ry, 0, false, true, cx + rx, cy).Close().Path;

        private static Outline Poly(List<double> v, bool close)
        {
            if (v.Count < 4) return Outline.Empty;
            var p = new Pen().Move(v[0], v[1]);
            for (var i = 2; i + 1 < v.Count; i += 2) p.Line(v[i], v[i + 1]);
            return (close ? p.Close() : p).Path;
        }

        /// <summary>The d of a path. As browsers do, a mistake ends it there.</summary>
        private static Outline PathOf(string d)
        {
            var pen = new Pen();
            var at = 0;
            void Gap()
            {
                while (at < d.Length && (char.IsWhiteSpace(d[at]) || d[at] == ',')) at++;
            }
            bool Next(out double v, bool flag = false)
            {
                Gap();
                v = 0;
                if (at >= d.Length) return false;
                if (flag)
                {
                    // Flags may be run together with what follows them.
                    if (d[at] != '0' && d[at] != '1') return false;
                    v = d[at++] - '0';
                    return true;
                }
                var m = Num.Match(d, at);
                if (!m.Success || m.Index != at) return false;
                at += m.Length;
                v = Number(m.Value);
                return true;
            }
            var c = '\0';
            double hx = 0, hy = 0; // the last curve's handle, for smooth ones
            var before = '\0';
            var a = new double[7];
            while (true)
            {
                Gap();
                if (at >= d.Length) break;
                if (char.IsLetter(d[at])) c = d[at++];
                else if (c == '\0' || c == 'Z' || c == 'z') break;
                var up = char.ToUpperInvariant(c);
                if (up == 'Z')
                {
                    pen.Close();
                    before = 'Z';
                    continue;
                }
                var n = up switch { 'M' => 2, 'L' => 2, 'T' => 2, 'H' => 1, 'V' => 1, 'S' => 4, 'Q' => 4, 'C' => 6, 'A' => 7, _ => 0 };
                if (n == 0 || (pen.Path.IsEmpty && up != 'M')) break;
                var ok = true;
                for (var i = 0; i < n && ok; i++) ok = Next(out a[i], up == 'A' && (i == 3 || i == 4));
                if (!ok) break;
                double ox = pen.X, oy = pen.Y, rx = c != up ? ox : 0, ry = c != up ? oy : 0;
                double x = a[n >= 2 ? n - 2 : 0] + rx, y = a[n - 1] + ry;
                switch (up)
                {
                    case 'M':
                        pen.Move(x, y);
                        c = c == 'M' ? 'L' : 'l'; // more points after the first are lines
                        break;
                    case 'L':
                        pen.Line(x, y);
                        break;
                    case 'H':
                        pen.Line(a[0] + rx, oy);
                        break;
                    case 'V':
                        pen.Line(ox, a[0] + ry);
                        break;
                    case 'C':
                        (hx, hy) = (a[2] + rx, a[3] + ry);
                        pen.Curve(a[0] + rx, a[1] + ry, hx, hy, x, y);
                        break;
                    case 'S':
                    {
                        var (px, py) = before == 'C' || before == 'S' ? (2 * ox - hx, 2 * oy - hy) : (ox, oy);
                        (hx, hy) = (a[0] + rx, a[1] + ry);
                        pen.Curve(px, py, hx, hy, x, y);
                        break;
                    }
                    case 'Q':
                    case 'T':
                        if (up == 'Q') (hx, hy) = (a[0] + rx, a[1] + ry);
                        else (hx, hy) = before == 'Q' || before == 'T' ? (2 * ox - hx, 2 * oy - hy) : (ox, oy);
                        pen.Curve(ox + (hx - ox) * 2 / 3, oy + (hy - oy) * 2 / 3, x + (hx - x) * 2 / 3, y + (hy - y) * 2 / 3, x, y);
                        break;
                    case 'A':
                        pen.Arc(a[0], a[1], a[2], a[3] > 0, a[4] > 0, x, y);
                        break;
                }
                before = up;
                if (pen.Path.Points.Count > 2 * Points) throw new FormatException("it's too complicated");
            }
            return pen.Path;
        }
    }

    /// <summary>An SVG file's gradient, with as many colours as it likes.</summary>
    internal sealed class SvgGradient : Brush
    {
        public readonly List<(double At, double R, double G, double B, double A)> Stops = new List<(double, double, double, double, double)>();
        public bool Radial;
        public string Spread = "pad";
        /// <summary>Linear: from (X0, Y0) to (X1, Y1). Radial: a circle round (X1, Y1), brightest at (X0, Y0).</summary>
        public double X0, Y0, X1, Y1, R;

        public (double R, double G, double B, double A) Middle => Along(0.5);

        public override (double R, double G, double B, double A) At(double x, double y, double step)
        {
            double dx = X1 - X0, dy = Y1 - Y0, t;
            if (!Radial)
            {
                var d = dx * dx + dy * dy;
                t = d < 1e-18 ? 1 : ((x - X0) * dx + (y - Y0) * dy) / d;
            }
            else
            {
                // How far from the bright point to the circle, going through here.
                double px = x - X0, py = y - Y0, a = px * px + py * py, b = px * dx + py * dy, c = R * R - dx * dx - dy * dy;
                if (R < 1e-9) t = 1;
                else if (a < 1e-18) t = 0;
                else if (c <= 0) t = Math.Sqrt((x - X1) * (x - X1) + (y - Y1) * (y - Y1)) / R;
                else t = a / (b + Math.Sqrt(b * b + a * c));
            }
            if (Spread == "repeat") t -= Math.Floor(t);
            else if (Spread == "reflect")
            {
                t = Math.Abs(t) % 2;
                if (t > 1) t = 2 - t;
            }
            return Along(t);
        }

        private (double R, double G, double B, double A) Along(double t)
        {
            var s = Stops[0];
            if (t <= s.At) return (s.R, s.G, s.B, s.A);
            for (var i = 1; i < Stops.Count; i++)
            {
                var n = Stops[i];
                if (t < n.At)
                {
                    var k = (t - s.At) / (n.At - s.At);
                    return (s.R + (n.R - s.R) * k, s.G + (n.G - s.G) * k, s.B + (n.B - s.B) * k, s.A + (n.A - s.A) * k);
                }
                s = n;
            }
            return (s.R, s.G, s.B, s.A);
        }
    }
}
