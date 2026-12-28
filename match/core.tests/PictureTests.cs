using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>Pictures brought in to a design: SVG files painted, PNGs shrunk, and layers that show them.</summary>
    public sealed class PictureTests
    {
        private static DesignParts Parts() => DesignParts.Read(File.ReadAllText(Path.Combine(Fixtures.Dir, "..", "unity", "Assets", "Match", "Resources", "Design", "parts.json")));

        private const string Head = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" ";

        /// <summary>Paint a 100 x 100 drawing at 100 pixels, with a faint frame so nothing is trimmed.</summary>
        private static Raster Paint(string inside, string more = "viewBox=\"0 0 100 100\"")
        {
            var (r, _) = Svg.Paint(Encoding.UTF8.GetBytes(Head + more + ">" + "<rect width=\"100\" height=\"100\" fill=\"#fff\" fill-opacity=\".1\"/>" + inside + "</svg>"), 100);
            Assert.Equal((100, 100), (r.W, r.H));
            return r;
        }

        private static string At(Raster r, int x, int y)
        {
            var i = (y * r.W + x) * 4;
            return r.Pixels[i + 3] < 60 ? "-" : $"{r.Pixels[i]:x2}{r.Pixels[i + 1]:x2}{r.Pixels[i + 2]:x2}";
        }

        private static void Near(string want, string got)
        {
            Assert.Equal(6, got.Length);
            for (var i = 0; i < 6; i += 2) Assert.True(Math.Abs(Convert.ToInt32(want.Substring(i, 2), 16) - Convert.ToInt32(got.Substring(i, 2), 16)) < 10, $"{got} for {want}");
        }

        [Fact]
        public void ReadsShapesPathsAndHoles()
        {
            var r = Paint("<rect x='10' y='10' width='20' height='20' fill='red'/><circle cx='70' cy='20' r='10' fill='#0f0'/><polygon points='10,60 30,60 20,90' style='fill:rgb(0,0,255)'/>"
                + "<path d='M50 50h40v40h-40z M60 60h20v20h-20z' fill-rule='evenodd' fill='gold'/>");
            Near("ff0000", At(r, 20, 20));
            Assert.Equal("-", At(r, 34, 20));
            Near("00ff00", At(r, 70, 20));
            Assert.Equal("-", At(r, 62, 12)); // a circle, not its box
            Near("0000ff", At(r, 20, 70));
            Near("ffd700", At(r, 55, 70));
            Assert.Equal("-", At(r, 70, 70));
            // The same path without evenodd has no hole.
            Near("ffd700", At(Paint("<path d='M50 50h40v40h-40z M60 60h20v20h-20z' fill='gold'/>"), 70, 70));
        }

        [Fact]
        public void EveryPathCommandGoesWhereItShould()
        {
            // The same disc five ways: arcs (flags run together), cubics, smooth cubics, quadratics.
            foreach (var d in new[]
            {
                "M20 50a30 30 0 1130 30A30 30 0 0120 50Z",
                "M50,20C66.6 20 80 33.4 80 50S66.6 80 50 80 20 66.6 20 50 33.4 20 50 20z",
                "m50 20c16.6 0 30 13.4 30 30s-13.4 30-30 30-30-13.4-30-30 13.4-30 30-30",
                "M50 20Q62.4 20 71.2 28.8T80 50Q80 62.4 71.2 71.2T50 80Q37.6 80 28.8 71.2T20 50Q20 37.6 28.8 28.8T50 20",
            })
            {
                var r = Paint($"<path d='{d}'/>");
                foreach (var (x, y) in new[] { (50, 50), (50, 23), (77, 50), (50, 77), (23, 50), (70, 70), (30, 30), (30, 70) }) Near("000000", At(r, x, y));
                foreach (var (x, y) in new[] { (50, 17), (83, 50), (50, 83), (17, 50), (75, 75), (25, 25), (25, 75), (75, 25) }) Assert.Equal("-", At(r, x, y));
            }
            // A mistake ends a path there; what came before it is still drawn.
            Near("000000", At(Paint("<path d='M10 10H90V90H10Z M20 oops'/>"), 50, 50));
        }

        [Fact]
        public void StylesGroupsAndReusedParts()
        {
            var r = Paint("<style>/* a note */ .st0{fill:#FF8000;} g .deep{fill:blue} #b{fill:lime}</style><defs><g id='part'><rect width='10' height='10'/></g></defs>"
                + "<rect class='st0' fill='red' width='10' height='10'/><rect id='b' class='st0' x='20' width='10' height='10'/>"
                + "<g transform='translate(50 0) scale(2)' fill='purple'><rect width='10' height='10'/><rect y='20' width='10' height='10' style='fill:currentColor' color='teal'/></g>"
                + "<use xlink:href='#part' x='10' y='80' fill='#f0f'/><use href='#part' transform='rotate(45 50 80)' x='45' y='75' fill='aqua'/><g display='none'><rect width='100' height='100'/></g>");
            Near("ff8000", At(r, 5, 5));
            Near("00ff00", At(r, 25, 5));
            Near("800080", At(r, 60, 10));
            Near("008080", At(r, 60, 50));
            Near("ff00ff", At(r, 15, 85));
            Near("00ffff", At(r, 50, 74)); // turned on its corner
            Assert.Equal("-", At(r, 45, 75));
        }

        [Fact]
        public void LinesHaveTheirCornersAndEnds()
        {
            const string d = "<path d='M20 80V20H80' fill='none' stroke='red' stroke-width='10' ";
            Near("ff0000", At(Paint(d + "/>"), 15, 15)); // comes to a point
            Assert.Equal("-", At(Paint(d + "stroke-linejoin='round'/>"), 15, 15));
            Assert.Equal("-", At(Paint(d + "/>"), 20, 82));
            Near("ff0000", At(Paint(d + "stroke-linecap='round'/>"), 20, 82));
            // The line lies over the edge of its shape, half in and half out.
            var r = Paint("<rect x='20' y='20' width='60' height='60' fill='blue' stroke='red' stroke-width='10'/>");
            Near("ff0000", At(r, 23, 50));
            Near("ff0000", At(r, 17, 50));
            Near("0000ff", At(r, 27, 50));
        }

        [Fact]
        public void GradientsRunAsTheyAreDrawn()
        {
            var r = Paint("<linearGradient id='a'><stop offset='0' stop-color='red'/><stop offset='50%' stop-color='lime'/><stop offset='1' style='stop-color:blue'/></linearGradient>"
                + "<linearGradient id='b' xlink:href='#a' x2='0' y2='1'/><radialGradient id='c' gradientUnits='userSpaceOnUse' cx='75' cy='75' r='20'><stop stop-color='#fff'/><stop offset='1' stop-color='#000'/></radialGradient>"
                + "<rect width='100' height='20' fill='url(#a)'/><rect y='30' width='20' height='60' fill='url(#b)'/><rect x='50' y='50' width='50' height='50' fill='url(#c)'/>");
            Near("ff0000", At(r, 1, 10));
            Near("00ff00", At(r, 50, 10));
            Near("0000ff", At(r, 98, 10));
            Near("00ff00", At(r, 10, 60));
            Near("ffffff", At(r, 75, 75));
            Near("808080", At(r, 85, 75));
            Near("000000", At(r, 97, 75));
        }

        [Fact]
        public void SaysWhatItLeftOutAndWhatItCannotRead()
        {
            byte[] Of(string inside) => Encoding.UTF8.GetBytes(Head + "width='2in' height='96'>" + inside + "</svg>");
            var (r, left) = Svg.Paint(Of("<rect width='96' height='96'/><text>Hi</text><g filter='url(#x)'><circle r='5'/></g><image href='http://example.com/a.png'/>"));
            Assert.Equal(new[] { "effects", "letters", "pictures inside it" }, left);
            Assert.Equal((1024, 1024), (r.W, r.H)); // what's drawn, not the sheet
            string Why(byte[] f) => Assert.Throws<FormatException>(() => Svg.Paint(f)).Message;
            Assert.Contains("letters", Why(Of("<text>Hi</text>")));
            Assert.Contains("nothing to see", Why(Of("")));
            Assert.Contains("isn't an SVG", Why(new byte[] { 1, 2, 3 }));
            Assert.Contains("isn't an SVG", Why(Encoding.UTF8.GetBytes("<html></html>")));
            Assert.Contains("isn't an SVG", Why(Of("<rect width='1e999' height='5'/>")));
            Assert.Contains("too complicated", Why(Of(string.Concat(Enumerable.Repeat("<rect width='9' height='9'/>", 4001)))));
            Assert.Contains("too complicated", Why(Of("<g id='a'><use href='#a'/><rect width='9' height='9'/></g>")));
            Assert.Contains("too complicated", Why(Of(string.Concat(Enumerable.Repeat("<g>", 80)) + string.Concat(Enumerable.Repeat("</g>", 80)))));
            // Names a file defines for itself work; a file of names inside names is stopped, and nothing outside is opened.
            var dtd = "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://127.0.0.1:9/none.dtd\" [<!ENTITY ns \"http://www.w3.org/2000/svg\">]>";
            Svg.Paint(Encoding.UTF8.GetBytes(dtd + "<svg xmlns=\"&ns;\" viewBox='0 0 9 9'><rect width='9' height='9'/></svg>"));
            var bomb = "<!DOCTYPE svg [<!ENTITY a \"" + new string('x', 1000) + "\">" + string.Concat(Enumerable.Range(1, 9).Select(i => $"<!ENTITY {(char)('a' + i)} \"{string.Concat(Enumerable.Repeat($"&{(char)('a' + i - 1)};", 10))}\">")) + "]><svg>&j;</svg>";
            Assert.Contains("isn't an SVG", Why(Encoding.UTF8.GetBytes(bomb)));
        }

        [Fact]
        public void PicturesAreTrimmedAndShrunk()
        {
            var r = new Raster(3000, 1000);
            for (var y = 200; y < 700; y++)
                for (var x = 500; x < 2548; x++)
                    (r.Pixels[(y * 3000 + x) * 4], r.Pixels[(y * 3000 + x) * 4 + 3]) = ((byte)(x % 2 == 0 ? 200 : 100), 255);
            var t = Picture.Tidy(r);
            Assert.Equal((1024, 250), (t.W, t.H));
            Assert.Equal((150, 255), (t.Pixels[0], t.Pixels[3]));
            Assert.Throws<FormatException>(() => Picture.Tidy(new Raster(10, 10)));
            // Seen small, it's the average of what's there and not a few pixels of it; see-through parts lend no colour.
            var dots = new Raster(64, 64);
            for (var i = 0; i < 64 * 64; i++)
                (dots.Pixels[i * 4], dots.Pixels[i * 4 + 1], dots.Pixels[i * 4 + 3]) = i % 2 == 0 ? ((byte)255, (byte)0, (byte)255) : ((byte)0, (byte)255, (byte)0);
            var (red, green, _, a) = new Picture(dots).At(50, 50, 100.0 / 8);
            Assert.True(red > 0.98 && green < 0.02 && Math.Abs(a - 0.5) < 0.02, $"{red} {green} {a}");
        }

        /// <summary>A red ring on nothing: see-through round it and in the middle.</summary>
        private static Picture Ring()
        {
            var r = new Raster(200, 200);
            for (var y = 0; y < 200; y++)
                for (var x = 0; x < 200; x++)
                    if (Math.Sqrt((x - 99.5) * (x - 99.5) + (y - 99.5) * (y - 99.5)) is >= 50 and <= 100) (r.Pixels[(y * 200 + x) * 4], r.Pixels[(y * 200 + x) * 4 + 3]) = (255, 255);
            return new Picture(r);
        }

        [Fact]
        public void APicturesEdgeGoesRoundWhatsInIt()
        {
            var ring = Ring();
            var r = new Raster(100, 100);
            var d = new Drawing(100, 100);
            d.Items.Add(new DrawItem { Path = ring.Shape, Fill = HockeyGM.Match.Design.Paint.Plain("#00ff00") });
            r.Draw(d, 0, 0, 100, 100);
            var wrong = 0;
            for (var y = 0; y < 100; y++)
                for (var x = 0; x < 100; x++)
                {
                    var far = Math.Sqrt((x - 49.5) * (x - 49.5) + (y - 49.5) * (y - 49.5));
                    if (Math.Abs(far - 25) < 1.5 || Math.Abs(far - 50) < 1.5) continue;
                    if (r.Pixels[(y * 100 + x) * 4 + 3] > 128 != (far > 25 && far < 50)) wrong++;
                }
            Assert.Equal(0, wrong);
            // A solid one's is its frame, and one that's all specks still has one.
            var full = new Raster(30, 10);
            for (var i = 3; i < full.Pixels.Length; i += 4) full.Pixels[i] = 255;
            var (x0, y0, x1, y1) = new Picture(full).Shape.Bounds();
            Assert.True(Math.Abs(x0) + Math.Abs(y0) + Math.Abs(x1 - 100) + Math.Abs(y1 - 100) < 0.5, $"{x0} {y0} {x1} {y1}");
            var specks = new Raster(100, 100);
            for (var i = 0; i < 10000; i += 7) specks.Pixels[i * 4 + 3] = 255;
            Assert.False(new Picture(specks).Shape.IsEmpty);
        }

        [Fact]
        public void APictureIsSewnDownAlongItsOwnEdge()
        {
            // Left half red, right half blue, see-through round it.
            var r = new Raster(200, 200);
            for (var y = 0; y < 200; y++)
                for (var x = 0; x < 200; x++)
                    if (Math.Sqrt((x - 99.5) * (x - 99.5) + (y - 99.5) * (y - 99.5)) is >= 50 and <= 100) (r.Pixels[(y * 200 + x) * 4 + (x < 100 ? 0 : 2)], r.Pixels[(y * 200 + x) * 4 + 3]) = (255, 255);
            var ring = new Picture(r);
            var at = Affine.Move(5, 5).After(Affine.Scale(0.3, 0.3)); // 30 cm across, its middle at (20, 20)
            var d = new Drawing(40, 40);
            d.Items.Add(new DrawItem { Path = Outline.Parse("M0 0L100 0L100 100L0 100Z").Mapped(at), Shape = ring.Shape.Mapped(at), Fill = new HockeyGM.Match.Design.Paint { Kind = "brush", Brush = ring, To = at }, Sewn = Needle.Twill });
            var threads = Needle.Sew(d).Items.Where(i => i.SewnLine == Needle.Thread).ToList();
            Assert.InRange(threads.Count, 2, 4); // a red one and a blue one, and what's between them where they meet
            int outside = 0, inside = 0;
            foreach (var t in threads)
            {
                var (hr, _, hb) = Tone.Parse(t.Line!);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t.Path.ToString(), @"[ML](-?[\d.]+) (-?[\d.]+)"))
                {
                    double x = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - 20, y = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) - 20;
                    var far = Math.Sqrt(x * x + y * y);
                    if (far > 14.5 && far < 15.15) outside++;
                    else if (far > 7.35 && far < 8) inside++;
                    else Assert.Fail($"a stitch {far} cm from the middle");
                    if (Math.Abs(x) > 0.6) Assert.True(x < 0 == hr > hb, $"{t.Line} at {x}");
                }
            }
            // Ten stitches to a centimetre, all the way round both: 94 cm and 47.
            Assert.True(outside > 1500 && inside > 750, $"{outside} and {inside}");
        }

        [Fact]
        public void LogosAndJerseysWearPictures()
        {
            var parts = Parts();
            const string id = "0123456789abcdef";
            var ring = Ring();
            parts.Pictures = i => i == id ? ring : null;
            var d = parts.Default("REG", new[] { "#ffffff", "#ffffff" });
            DesignLayer Layer(double x, double y, double size, string? on = null) => new DesignLayer { Shape = Picture.Prefix + id, X = x, Y = y, W = size, H = size, On = on, Fill = DesignFill.Solid("1") };
            d.Logo = new List<DesignLayer> { Layer(50, 50, 100) };
            d.Alt = new List<DesignLayer> { Layer(50, 50, 100) };
            var j = d.Home.Jersey;
            (j.Base, j.Sleeves, j.Pattern, j.Yoke, j.Stripes) = (DesignFill.Solid("#ffffff"), DesignFill.Solid("#ffffff"), null, null, new List<DesignStripe>());
            (j.Crest.Art, j.Crest.Size, j.Crest.Y, j.Crest.Line) = ("logo", 30, 30, new DesignLine { Color = "#0000ff", Width = 1 });
            j.Shoulders.Art = "none";
            j.Art = new List<DesignLayer> { Layer(0, 40, 20, "back"), Layer(0, 40, 10, "sleeves") };
            Assert.Empty(KitCheck.Errors(d, parts));
            d = ContractJson.ReadDesign(ContractJson.Write(d));

            // Ten pixels to a centimetre, sewn as it is in a game.
            var kit = new Kit(parts, d, d.Home, "");
            var body = new Raster((int)(Kit.BodyW * 10), (int)(Kit.BodyH * 10));
            body.Draw(Needle.Sew(kit.Body()), 0, 0, body.W, body.H);
            string Body(double x, double y) => At(body, (int)(x * 10), (int)(y * 10));
            Assert.Equal("ff0000", Body(Kit.Front + 11, 30));
            Assert.Equal("ffffff", Body(Kit.Front, 30)); // through the middle of the ring
            Assert.Equal("ffffff", Body(Kit.Front + 14.6, 30 + 14.6)); // the corner of its frame: no box round it
            Assert.Equal("ffffff", Body(Kit.Front + 15, 30 + 12)); // and no shadow of one
            Assert.Equal("ff0000", Body(Kit.Back + 7.5, 40));
            var blue = 0;
            for (var x = 150; x < 162; x++)
                if (At(body, (int)(Kit.Front * 10) + x, 300) is var c && Convert.ToInt32(c.Substring(4), 16) > Convert.ToInt32(c.Substring(0, 2), 16) + 60) blue++;
            Assert.True(blue >= 5, $"the crest's own edge, round the ring ({blue})");
            var sleeve = new Raster((int)(Kit.SleeveW * 10), (int)(Kit.SleeveH * 10));
            sleeve.Draw(kit.Sleeve(), 0, 0, sleeve.W, sleeve.H);
            Assert.Equal("ff0000", At(sleeve, (int)((Kit.SleeveW / 2 + 3.7) * 10), 400));

            // A code for a friend goes without them.
            var (plain, n) = DesignCode.WithoutPictures(d);
            Assert.Equal(4, n);
            Assert.Single(DesignCode.PicturesIn(d)); // (the same one in four places)
            Assert.Empty(DesignCode.PicturesIn(plain));
            Assert.Empty(plain.Logo);
            Assert.Empty(plain.Alt!);
            Assert.Empty(plain.Home.Jersey.Art!);
        }

        [Fact]
        public void AMaskWearsItsPicture()
        {
            var parts = Parts();
            var quarters = new Raster(2, 2); // red, green / blue, see-through
            new byte[] { 255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 0, 0, 0, 0 }.CopyTo(quarters.Pixels, 0);
            const string id = "0123456789abcdef";
            parts.Pictures = i => i == id ? new Picture(quarters) : null;
            var d = parts.Default("REG", new[] { "#ffffff", "#ffffff" });
            var mask = d.Home.Goalie.Mask;
            (mask.Art, mask.Pattern) = ("none", null);
            var l = new DesignLayer { Shape = Picture.Prefix + id, Text = "quarters", X = 0, Y = 20, W = 20, H = 20, Fill = DesignFill.Solid("1") };
            mask.Layers = new List<DesignLayer> { l };
            string[] Seen()
            {
                Assert.Empty(KitCheck.Errors(d, parts));
                d = ContractJson.ReadDesign(ContractJson.Write(d));
                var r = new Raster(780, 400);
                r.Draw(new Kit(parts, d, d.Home, "").Mask(), 0, 0, 780, 400);
                return new[] { At(r, 300, 110), At(r, 480, 110), At(r, 300, 290), At(r, 480, 290), At(r, 280, 200) };
            }
            Assert.Equal(new[] { "ff0000", "00ff00", "0000ff", "ffffff", "ffffff" }, Seen());
            l = d.Home.Goalie.Mask.Layers![0];
            l.FlipX = true;
            Assert.Equal(new[] { "00ff00", "ff0000", "ffffff", "0000ff", "ffffff" }, Seen());
            l = d.Home.Goalie.Mask.Layers![0];
            (l.FlipX, l.R) = (null, 90);
            Assert.Equal(new[] { "0000ff", "ff0000", "ffffff", "00ff00", "ffffff" }, Seen());
            // Without its file the design is still sound, and there's just no picture.
            parts.Pictures = _ => null;
            Assert.All(Seen(), c => Assert.Equal("ffffff", c));
            var (plain, n) = DesignCode.WithoutPictures(d);
            Assert.Equal(1, n);
            Assert.Empty(plain.Home.Goalie.Mask.Layers!);
            Assert.Single(d.Home.Goalie.Mask.Layers!);
            // A picture is only ever named by an id.
            d.Home.Goalie.Mask.Layers![0].Shape = "image.../../secret.png";
            Assert.Contains("the shape image", string.Join("; ", KitCheck.Errors(d, parts)));
        }
    }
}
