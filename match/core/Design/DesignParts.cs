using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Design
{
    /// <summary>The library designs are made from. Built by match/art/build_parts.py; the web app reads the same file.</summary>
    public sealed class DesignParts
    {
        public int Version { get; set; }
        public Dictionary<string, Shape> Shapes { get; set; } = new Dictionary<string, Shape>();
        public Dictionary<string, Mark> Marks { get; set; } = new Dictionary<string, Mark>();
        public Dictionary<string, Font> Fonts { get; set; } = new Dictionary<string, Font>();
        public Dictionary<string, Pattern> Patterns { get; set; } = new Dictionary<string, Pattern>();
        public Dictionary<string, Yoke> Yokes { get; set; } = new Dictionary<string, Yoke>();
        public Dictionary<string, PadStyle> Pads { get; set; } = new Dictionary<string, PadStyle>();
        public List<Scheme> Schemes { get; set; } = new List<Scheme>();
        public Dictionary<string, KitSet> Kits { get; set; } = new Dictionary<string, KitSet>();

        /// <summary>An outline in a 100 x 100 box; <see cref="Ratio"/> is how wide it wants to be for its height.</summary>
        public sealed class Shape
        {
            public string Name { get; set; } = "";
            public string Group { get; set; } = "";
            public double Ratio { get; set; } = 1;
            public string D { get; set; } = "";
        }

        /// <summary>A team's logo: outlines in the team's first colour (p), its second (s) or a fixed one.</summary>
        public sealed class Mark
        {
            public string Name { get; set; } = "";
            public List<MarkPart> Parts { get; set; } = new List<MarkPart>();
        }

        public sealed class MarkPart
        {
            public string D { get; set; } = "";
            public double? O { get; set; }
            public string? F { get; set; }
            public string? L { get; set; }
            public double? W { get; set; }
            public int? Cap { get; set; }
        }

        /// <summary>Letters as "width|outline", capitals 100 tall; or another font leaning over.</summary>
        public sealed class Font
        {
            public string Name { get; set; } = "";
            public string? Of { get; set; }
            public double Slant { get; set; }
            public Dictionary<string, string>? Glyphs { get; set; }
        }

        public sealed class Pattern
        {
            public string Name { get; set; } = "";
            public double W { get; set; }
            public double H { get; set; }
            public string D { get; set; } = "";
        }

        public sealed class Yoke
        {
            public string Name { get; set; } = "";
            public string Body { get; set; } = "";
            public string Sleeve { get; set; } = "";
        }

        public sealed class PadLayer
        {
            public string Shape { get; set; } = "";
            public double X { get; set; }
            public double Y { get; set; }
            public double W { get; set; }
            public double H { get; set; }
            public double R { get; set; }
            /// <summary>a: the first accent, b: the second.</summary>
            public string C { get; set; } = "a";
        }

        public sealed class PadStyle
        {
            public string Name { get; set; } = "";
            public List<PadLayer> Pad { get; set; } = new List<PadLayer>();
            public List<PadLayer> Blocker { get; set; } = new List<PadLayer>();
            public List<PadLayer> Trapper { get; set; } = new List<PadLayer>();
        }

        public sealed class Scheme
        {
            public string Name { get; set; } = "";
            public List<string> Colors { get; set; } = new List<string>();
        }

        public sealed class KitSet
        {
            public string Name { get; set; } = "";
            public Uniform Home { get; set; } = new Uniform();
            public Uniform Away { get; set; } = new Uniform();
            public Uniform Third { get; set; } = new Uniform();
        }

        public static DesignParts Read(string json) => ContractJson.Read<DesignParts>(json);

        /// <summary>Finds a picture somebody brought in by its id, or null if it isn't on this computer.</summary>
        public Func<string, Picture?>? Pictures;

        private readonly Dictionary<string, Outline> _outlines = new Dictionary<string, Outline>();

        /// <summary>An outline of the library's, parsed once.</summary>
        internal Outline Parsed(string d)
        {
            if (!_outlines.TryGetValue(d, out var o)) _outlines[d] = o = Outline.Parse(d);
            return o;
        }

        internal (double Width, Outline Path, double Slant) Glyph(string font, char ch)
        {
            if (!Fonts.TryGetValue(font, out var f)) f = Fonts["oswald"];
            var slant = f.Slant;
            var glyphs = (f.Of != null ? Fonts[f.Of] : f).Glyphs!;
            if (!glyphs.TryGetValue(ch.ToString(), out var g) && !glyphs.TryGetValue(ch.ToString().Normalize(System.Text.NormalizationForm.FormD).Substring(0, 1), out g)) return (30, Outline.Empty, 0);
            var bar = g.IndexOf('|');
            return (double.Parse(g.Substring(0, bar), System.Globalization.CultureInfo.InvariantCulture), Parsed(g.Substring(bar + 1)), slant);
        }

        /// <summary>A fresh copy, so editing one team's kit never changes the library's.</summary>
        public KitSet Kit(string id)
        {
            var k = Kits[id];
            return new KitSet { Name = k.Name, Home = Copy(k.Home), Away = Copy(k.Away), Third = Copy(k.Third) };
        }

        public static Uniform Copy(Uniform u) => ContractJson.Read<Uniform>(ContractJson.WriteAny(u));

        /// <summary>What a team wears until someone designs it something: its colours, its logo and one of the library's kits.</summary>
        public TeamDesign Default(string abbr, IReadOnlyList<string> colours)
        {
            uint hash = 0;
            foreach (var ch in abbr) hash = hash * 31 + ch;
            var ids = Kits.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var kit = Kit(ids[(int)(hash % (uint)ids.Count)]);
            var first = colours.Count > 0 ? colours[0].ToLowerInvariant() : "#1d4ed8";
            var second = colours.Count > 1 ? colours[1].ToLowerInvariant() : "#c4c9cf";
            if (Tone.Luminance(Tone.Parse(second)) > 0.6)
            {
                // A white second colour makes a poor pair of pants, or a third jersey next to a white road one.
                kit.Home.Pants.Base = DesignFill.Solid("0");
                (kit.Home.Gloves.Base, kit.Home.Gloves.Rolls) = ("0", "0");
                if (kit.Third.Jersey.Base.A == "1") kit.Third = Dark(kit.Third);
                if (kit.Away.Pants.Base.A == "1") (kit.Away.Pants.Base, kit.Away.Gloves.Base, kit.Away.Gloves.Rolls) = (DesignFill.Solid("0"), "0", "0");
            }
            return new TeamDesign { Palette = new List<string> { first, second, "#ffffff", "#101820" }, Logo = Badge(abbr), Home = kit.Home, Away = kit.Away, Third = kit.Third };
        }

        private static Uniform Dark(Uniform u)
        {
            u.Jersey.Base = DesignFill.Solid("3");
            u.Socks.Base = DesignFill.Solid("3");
            u.Helmet = "3";
            u.Gloves.Cuff = "3";
            u.Goalie.Mask.Base = DesignFill.Solid("3");
            return u;
        }

        /// <summary>The team's own mark, or its letters on a disc.</summary>
        public List<DesignLayer> Badge(string abbr)
        {
            if (Marks.ContainsKey(abbr)) return new List<DesignLayer> { new DesignLayer { Shape = "mark." + abbr, X = 50, Y = 50, W = 100, H = 100, Fill = new DesignFill { A = "0", B = "1" } } };
            return new List<DesignLayer>
            {
                new DesignLayer { Shape = "circle", X = 50, Y = 50, W = 92, H = 92, Fill = DesignFill.Solid("0"), Line = new DesignLine { Color = "3", Width = 2 } },
                new DesignLayer { Shape = "ring", X = 50, Y = 50, W = 86, H = 86, Fill = DesignFill.Solid("1") },
                new DesignLayer { Shape = "text", Text = abbr, Font = "varsity", X = 50, Y = 50, W = 56, H = 28, Fill = DesignFill.Solid("2"), Line = new DesignLine { Color = "3", Width = 2 } },
            };
        }
    }
}
