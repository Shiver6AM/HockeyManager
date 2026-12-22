using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Design
{
    /// <summary>
    /// What keeps custom designs playable: a design is well formed and not too big, the two teams can be told apart on the
    /// ice, and numbers can be read. The first part has a twin in sim-core/src/design.ts, which the server uses.
    /// </summary>
    public static class KitCheck
    {
        public const int LogoLayers = 40, ArtLayers = 24, MaskLayers = 16, Stripes = 16, Letters = 16;
        /// <summary>A design's JSON may be this long (bytes).</summary>
        public const int Bytes = 32 * 1024;
        /// <summary>Two jerseys closer than this (<see cref="Tone.Apart"/>) are too easy to mix up.</summary>
        public const double TooClose = 35;
        /// <summary>A number needs this much contrast with the cloth, or with its own outline.</summary>
        public const double Readable = 2.2;

        private static readonly string[] Kinds = { "solid", "linear", "radial", "none" };
        private static readonly string[] Places = { "front", "back", "sleeves" };
        private static readonly string[] Cloths = { "body", "sleeves", "all" };
        private static readonly string[] Arts = { "logo", "alt", "none", "name" };

        private static bool Hex(string? c) =>
            c != null && c.Length == 7 && c[0] == '#' && int.TryParse(c.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _);

        private static bool Col(string? c) => Hex(c) || (c != null && c.Length == 1 && c[0] >= '0' && c[0] <= '7');
        private static bool In(double? v, double lo, double hi) => v == null || (v >= lo && v <= hi);

        /// <summary>What's wrong with a design, or nothing. A bad one is never drawn; the team gets its default instead.</summary>
        public static List<string> Errors(TeamDesign d, DesignParts parts)
        {
            var bad = new List<string>();
            var where = "design";
            void Check(bool ok, string what)
            {
                if (!ok) bad.Add($"{where}: {what}");
            }
            void Fill(DesignFill? f) =>
                Check(f == null || (Kinds.Contains(f.Kind) && Col(f.A) && (f.B == null || Col(f.B)) && In(f.AOpacity, 0, 1) && In(f.BOpacity, 0, 1) && In(f.Angle, -360, 360)), "a colour");
            void Line(DesignLine? l) => Check(l == null || (Col(l.Color) && In(l.Width, 0, 20)), "an outline");
            void Layers(List<DesignLayer>? list, int max, bool pictures = false)
            {
                if (list == null) return;
                Check(list.Count <= max, $"{list.Count} layers, at most {max}");
                foreach (var l in list)
                {
                    Check(l.Shape == "text" ? (l.Text ?? "").Length <= Letters && parts.Fonts.ContainsKey(l.Font ?? "oswald")
                        : pictures && Picture.Names(l.Shape) ? (l.Text ?? "").Length <= Letters : l.Shape.StartsWith("mark.", StringComparison.Ordinal) ? parts.Marks.ContainsKey(l.Shape.Substring(5)) : parts.Shapes.ContainsKey(l.Shape), $"the shape {l.Shape}");
                    Check(In(l.X, -200, 300) && In(l.Y, -200, 300) && In(l.W, 0.5, 400) && In(l.H, 0.5, 400) && In(l.R, -360, 360) && In(l.Bend, -300, 300) && In(l.Opacity, 0, 1) && In(l.Group, 1, 40), "a layer out of range");
                    Check(l.On == null || Places.Contains(l.On), "where a layer is");
                    Fill(l.Fill);
                    Line(l.Line);
                }
            }
            void Bands(List<DesignStripe>? list)
            {
                if (list == null) return;
                Check(list.Count <= Stripes, $"{list.Count} stripes, at most {Stripes}");
                foreach (var s in list)
                {
                    Check((s.On == "body" || s.On == "sleeves") && In(s.At, 0, 100) && In(s.Size, 0.3, 60), "a stripe out of range");
                    Fill(s.Fill);
                }
            }
            void Pattern(DesignPattern? p)
            {
                if (p == null) return;
                Check(parts.Patterns.ContainsKey(p.Id) && Cloths.Contains(p.On) && In(p.Size, 0.5, 5) && In(p.Angle, -180, 180) && In(p.Opacity, 0, 1), "a pattern");
                Fill(p.Fill);
            }

            Check(d.Version == 1, "version");
            Check(d.Palette.Count >= 2 && d.Palette.Count <= 8 && d.Palette.All(Hex), "palette");
            where = "logo";
            Layers(d.Logo, LogoLayers);
            where = "second logo";
            Layers(d.Alt, LogoLayers);
            foreach (var (u, n) in new[] { (d.Home, "home"), (d.Away, "away"), (d.Third, "third") })
            {
                where = n;
                var j = u.Jersey;
                Check(u.Name.Length <= 24, "name");
                Fill(j.Base);
                Fill(j.Sleeves);
                if (j.Yoke != null)
                {
                    Check(parts.Yokes.ContainsKey(j.Yoke.Style), "yoke");
                    Fill(j.Yoke.Fill);
                }
                Bands(j.Stripes);
                Pattern(j.Pattern);
                Check(Arts.Contains(j.Crest.Art) && In(j.Crest.Size, 8, 48) && In(j.Crest.Y, 10, 70), "crest");
                Line(j.Crest.Line);
                Check(Arts.Take(3).Contains(j.Shoulders.Art) && In(j.Shoulders.Size, 4, 16), "shoulder patches");
                Check(parts.Fonts.ContainsKey(j.Number.Font) && In(j.Number.Size, 18, 36), "number");
                Fill(j.Number.Fill);
                Line(j.Number.Line);
                Line(j.Number.Line2);
                Check(parts.Fonts.ContainsKey(j.Name.Font) && In(j.Name.Size, 4, 9) && Col(j.Name.Fill), "name bar");
                Line(j.Name.Line);
                Layers(j.Art, ArtLayers);
                Fill(u.Socks.Base);
                Bands(u.Socks.Stripes);
                Pattern(u.Socks.Pattern);
                Fill(u.Pants.Base);
                Fill(u.Pants.Side);
                var g = u.Goalie;
                Check(new[] { j.Collar, u.Gloves.Base, u.Gloves.Cuff, u.Gloves.Rolls, u.Helmet, u.Skates, u.Holders, u.Stick.Shaft, u.Stick.Tape, g.Base, g.One, g.Two, g.Cage, g.Mask.Chin }.All(Col), "gear colours");
                Check(parts.Pads.ContainsKey(g.Style), "pads");
                Check(Arts.Take(3).Contains(g.Mask.Art), "mask");
                Fill(g.Mask.Base);
                Pattern(g.Mask.Pattern);
                Layers(g.Mask.Layers, MaskLayers, pictures: true); // (The website's twin knows no pictures: a design leaves them out when it goes there.)
            }
            where = "design";
            if (bad.Count == 0) Check(System.Text.Encoding.UTF8.GetByteCount(ContractJson.Write(d)) <= Bytes, $"over {Bytes / 1024} KB");
            return bad.Distinct().ToList();
        }

        private static Raster Flat(DesignParts parts, TeamDesign d, Uniform u, bool sleeve)
        {
            var kit = new Kit(parts, d, u, "");
            var drawing = sleeve ? kit.Sleeve() : kit.Body();
            var r = new Raster((int)(drawing.W / 2), (int)(drawing.H / 2));
            r.Draw(drawing, 0, 0, r.W, r.H);
            return r;
        }

        /// <summary>What the jersey looks like from across the rink: one colour.</summary>
        public static (double R, double G, double B) FromAfar(DesignParts parts, TeamDesign d, Uniform u)
        {
            var (a, b) = (Flat(parts, d, u, false).Average(0, 0, 1, 1), Flat(parts, d, u, true).Average(0, 0, 1, 1));
            return ((a.R * 2 + b.R) / 3, (a.G * 2 + b.G) / 3, (a.B * 2 + b.B) / 3);
        }

        /// <summary>
        /// What each side wears. The home team wears its home uniform; the visitors the first of away, third and home that can't be
        /// mixed up with it, or, if none will do, their away uniform in plain white or black cloth.
        /// </summary>
        public static (Uniform Home, Uniform Away) Choose(DesignParts parts, TeamDesign home, TeamDesign away)
        {
            var h = FromAfar(parts, home, home.Home);
            foreach (var u in new[] { away.Away, away.Third, away.Home })
                if (Tone.Apart(h, FromAfar(parts, away, u)) >= TooClose)
                    return (home.Home, u);
            var plain = DesignParts.Copy(away.Away);
            var cloth = Tone.Luminance(h) > 0.25 ? "#15181d" : "#ffffff";
            plain.Jersey.Base = DesignFill.Solid(cloth);
            plain.Jersey.Sleeves = null;
            plain.Jersey.Yoke = null;
            plain.Jersey.Pattern = null;
            plain.Jersey.Art = null;
            plain.Jersey.Stripes.Clear();
            plain.Socks = new SockDesign { Base = DesignFill.Solid(cloth) };
            return (home.Home, plain);
        }

        /// <summary>Whether the number on the back reads: against the cloth, or against an outline that itself stands out from it.</summary>
        public static bool NumberReads(DesignParts parts, TeamDesign d, Uniform u)
        {
            var cloth = Flat(parts, d, u, false).Average((Kit.Back - 12) / Kit.BodyW, 27 / Kit.BodyH, (Kit.Back + 12) / Kit.BodyW, 55 / Kit.BodyH);
            var n = u.Jersey.Number;
            var artist = new Artist(parts, d.Palette);
            (double R, double G, double B) Of(string c) => Tone.Parse(artist.Colour(c));
            var solid = n.Fill.Kind == "solid";
            var (a, b) = (Of(n.Fill.A), Of(solid ? n.Fill.A : n.Fill.B ?? n.Fill.A));
            var seen = n.Fill.Kind != "none" && (n.Fill.AOpacity ?? 1) > 0.6 && (solid || (n.Fill.BOpacity ?? 1) > 0.6);
            if (seen && Tone.Contrast(a, cloth) >= Readable && Tone.Contrast(b, cloth) >= Readable) return true;
            if (n.Line == null || n.Line.Width < 0.8) return false;
            var l = Of(n.Line.Color);
            return Tone.Contrast(l, cloth) >= Readable && (!seen || (Tone.Contrast(a, l) >= Readable && Tone.Contrast(b, l) >= Readable));
        }

        /// <summary>The uniform with a number you can read: its own, or white or black with the other round it.</summary>
        public static Uniform WithReadableNumber(DesignParts parts, TeamDesign d, Uniform u)
        {
            if (NumberReads(parts, d, u)) return u;
            var safe = DesignParts.Copy(u);
            var dark = Tone.Luminance(FromAfar(parts, d, u)) < 0.25;
            var (ink, edge) = dark ? ("#ffffff", "#101820") : ("#101820", "#ffffff");
            safe.Jersey.Number.Fill = DesignFill.Solid(ink);
            safe.Jersey.Number.Line = new DesignLine { Color = edge, Width = 1.4 };
            safe.Jersey.Number.Line2 = null;
            safe.Jersey.Name.Fill = ink;
            return safe;
        }

        /// <summary>Jersey numbers, for players who have none too: the same ones every time, no two alike on a team.</summary>
        public static Dictionary<string, int> Numbers(TeamSetup team)
        {
            var given = new Dictionary<string, int>();
            foreach (var p in team.Players)
                if (p.Number is int n) given[p.Id] = n;
            var used = new HashSet<int>(given.Values);
            foreach (var p in team.Players.Where(p => p.Number == null).OrderBy(p => p.Id, StringComparer.Ordinal))
            {
                var hash = 2166136261u;
                foreach (var ch in p.Id) hash = unchecked((hash ^ ch) * 16777619u);
                // Goalies wear 29 to 41, defencemen low numbers, forwards from 8 up; nobody gets 99.
                var (lo, count) = p.IsGoalie ? (29, 13) : p.Pos == "D" ? (2, 50) : (8, 90);
                var n = lo + (int)(hash % (uint)count);
                while (used.Contains(n) || n == 99) n = n >= 98 ? 2 : n + 1;
                given[p.Id] = n;
                used.Add(n);
            }
            return given;
        }
    }
}
