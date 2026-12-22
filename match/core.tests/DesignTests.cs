using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>
    /// Stage 9.6: logos and uniforms. HGM_GOLDEN=1 dotnet test --filter DesignTests rewrites everything.draw.txt, which the
    /// web app's test (packages/sim-core/test/design.test.ts) must match.
    /// </summary>
    public sealed class DesignTests
    {
        private static readonly DesignParts Parts = DesignParts.Read(File.ReadAllText(Path.Combine(Fixtures.Dir, "..", "unity", "Assets", "Match", "Resources", "Design", "parts.json")));

        private static TeamDesign Everything() => ContractJson.ReadDesign(File.ReadAllText(Path.Combine(Fixtures.Dir, "design", "everything.design.json")));

        private static List<(string Abbr, List<string> Colours, string? Design)> Teams()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Fixtures.Dir, "design", "teams.json")));
            return doc.RootElement.EnumerateArray().Select(t => (t.GetProperty("abbr").GetString()!, t.GetProperty("colors").EnumerateArray().Select(c => c.GetString()!).ToList(),
                t.TryGetProperty("design", out var d) ? d.GetRawText() : null)).ToList();
        }

        [Fact]
        public void DrawsWhatTheWebAppDraws()
        {
            var d = Everything();
            Assert.Empty(KitCheck.Errors(d, Parts));
            var kit = new Kit(Parts, d, d.Home, "Everything");
            var artist = new Artist(Parts, d.Palette);
            var lines = new List<string>();
            foreach (var (name, drawing) in new[]
            {
                ("logo", artist.Logo(d.Logo)), ("alt", artist.Logo(d.Alt!)), ("body", kit.Body()), ("sleeve", kit.Sleeve()), ("letters", kit.Letters("Béland-Ž", "87")), ("sleeve number", kit.SleeveNumber("87")),
                ("socks", kit.Socks()), ("pants", kit.Pants()), ("pad", kit.Pad()), ("blocker", kit.Blocker()), ("trapper", kit.Glove()), ("mask", kit.Mask()),
            })
            {
                lines.Add($"= {name} {drawing.W} x {drawing.H}");
                lines.AddRange(drawing.Items.Select(i => i.ToString()));
            }
            var path = Path.Combine(Fixtures.Dir, "design", "everything.draw.txt");
            if (Environment.GetEnvironmentVariable("HGM_GOLDEN") != null) File.WriteAllText(path, string.Join("\n", lines) + "\n");
            Assert.Equal(File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd().Split('\n'), lines);
        }

        [Fact]
        public void ShapesBendAsLettersDo()
        {
            var artist = new Artist(Parts, new List<string> { "#ff0000", "#00ff00" });
            DesignLayer Bar(double? bend) => new DesignLayer { Shape = "square", X = 50, Y = 50, W = 80, H = 40, Bend = bend, Fill = DesignFill.Solid("0") };
            (double X0, double Y0, double X1, double Y1) Box(DesignLayer l) => artist.Layer(l, 50)[0].Path.Bounds();
            bool Painted(DesignLayer l, double x, double y)
            {
                var r = new Raster(200, 200);
                var d = new Drawing(100, 100);
                d.Items.AddRange(artist.Layer(l, 50));
                r.Draw(d, 0, 0, 200, 200, 200);
                return r.Pixels[((int)(y * 2) * 200 + (int)(x * 2)) * 4 + 3] > 128;
            }
            Assert.Equal(artist.Layer(Bar(null), 50)[0].Path.ToString(), artist.Layer(Bar(0.5), 50)[0].Path.ToString());
            foreach (var bend in new[] { 60.0, 180.0, -60.0, -180.0 })
            {
                // It fills the same box, and it's an arch: hollow at the middle of one edge, solid at the other.
                var (x0, y0, x1, y1) = Box(Bar(bend));
                Assert.Equal((10.0, 30.0, 90.0, 70.0), (Math.Round(x0, 6), Math.Round(y0, 6), Math.Round(x1, 6), Math.Round(y1, 6)));
                Assert.Equal(bend > 0, Painted(Bar(bend), 50, 32));
                Assert.Equal(bend < 0, Painted(Bar(bend), 50, 68));
                if (Math.Abs(bend) == 180) Assert.Equal(bend < 0, Painted(Bar(bend), 20, 32)); // the ends
            }
            // Half round, a square's inside edge is a half circle as long as the square was wide.
            Assert.Equal(1, artist.Ratio(Bar(null)), 6);
            Assert.True(artist.Ratio(Bar(180)) > 1.9 && artist.Ratio(Bar(180)) < 2.1, $"{artist.Ratio(Bar(180))}");
            Assert.Equal(artist.Ratio(Bar(75)), artist.Ratio(Bar(-75)), 6);
            // Every shape and mark bends without coming apart.
            foreach (var shape in Parts.Shapes.Keys.Concat(Parts.Marks.Keys.Select(k => "mark." + k)))
                foreach (var bend in new[] { -180.0, 5.0, 300.0 })
                {
                    var l = new DesignLayer { Shape = shape, X = 50, Y = 50, W = 50, H = 50, Bend = bend, Fill = DesignFill.Solid("0") };
                    Assert.InRange(artist.Ratio(l), 0.02, 50);
                    foreach (var i in artist.Layer(l, 50))
                    {
                        var (x0, y0, x1, y1) = i.Path.Bounds();
                        Assert.True(x0 > 15 && y0 > 15 && x1 < 85 && y1 < 85, $"{shape} {bend}: {x0} {y0} {x1} {y1}");
                    }
                }
        }

        [Fact]
        public void EveryTeamStartsWithTheSameDesignAsOnTheWeb()
        {
            var teams = Teams();
            Assert.Equal(33, teams.Count);
            foreach (var (abbr, colours, want) in teams)
            {
                var d = Parts.Default(abbr, colours);
                Assert.Empty(KitCheck.Errors(d, Parts));
                if (want != null) Assert.Equal(ContractJson.Write(ContractJson.ReadDesign(want)), ContractJson.Write(d));
            }
        }

        [Fact]
        public void AnyTwoTeamsCanBeToldApartAndTheirNumbersRead()
        {
            var designs = Teams().Select(t => Parts.Default(t.Abbr, t.Colours)).ToList();
            // And some a stubborn owner might make: all white, all black, all the same red, with numbers to match.
            foreach (var c in new[] { "#ffffff", "#000000", "#c8102e", "#808080" })
            {
                var d = Parts.Default("XYZ", new[] { c, c });
                d.Palette = new List<string> { c, c, c, c };
                foreach (var u in new[] { d.Home, d.Away, d.Third }) u.Jersey.Crest.Art = "none";
                designs.Add(d);
            }
            foreach (var home in designs)
                foreach (var away in designs)
                {
                    var (h, a) = KitCheck.Choose(Parts, home, away);
                    var apart = Tone.Apart(KitCheck.FromAfar(Parts, home, h), KitCheck.FromAfar(Parts, away, a));
                    Assert.True(apart >= KitCheck.TooClose, $"{home.Palette[0]} and {away.Palette[0]}: {apart:0}");
                }
            foreach (var d in designs)
                foreach (var u in new[] { d.Home, d.Away, d.Third })
                    Assert.True(KitCheck.NumberReads(Parts, d, KitCheck.WithReadableNumber(Parts, d, u)), d.Palette[0]);
            var plain = designs[^4];
            Assert.False(KitCheck.NumberReads(Parts, plain, plain.Home));
            Assert.Null(Parts.Kits["classic"].Home.Jersey.Sleeves); // the library itself is never changed
        }

        [Fact]
        public void BrokenDesignsAreRefused()
        {
            void Refused(string what, Action<TeamDesign> breakIt)
            {
                var d = Everything();
                breakIt(d);
                Assert.Contains(what, string.Join("; ", KitCheck.Errors(d, Parts)));
            }
            Refused("the shape nothing", d => d.Logo[0].Shape = "nothing");
            Refused("a colour", d => d.Home.Jersey.Base.A = "red");
            Refused("palette", d => d.Palette.RemoveRange(1, d.Palette.Count - 1));
            Refused("41 layers", d => d.Logo = Enumerable.Repeat(d.Logo[0], 41).ToList());
            Refused("17 stripes", d => d.Away.Jersey.Stripes = Enumerable.Repeat(d.Home.Jersey.Stripes[0], 17).ToList());
            Refused("out of range", d => d.Logo[0].W = 4000);
            Refused("pads", d => d.Third.Goalie.Style = "x");
        }

        [Fact]
        public void PaintsShapesLinesGradientsAndHoles()
        {
            var artist = new Artist(Parts, new[] { "#ff0000", "#0000ff" });
            (int R, int G, int B, int A) At(Raster r, int x, int y) => (r.Pixels[(y * r.W + x) * 4], r.Pixels[(y * r.W + x) * 4 + 1], r.Pixels[(y * r.W + x) * 4 + 2], r.Pixels[(y * r.W + x) * 4 + 3]);
            Raster Paint(params DesignLayer[] layers)
            {
                var r = new Raster(100, 100);
                r.Draw(artist.Logo(layers), 0, 0, 100, 100);
                return r;
            }
            var square = Paint(new DesignLayer { Shape = "square", X = 50, Y = 50, W = 40, H = 20, Fill = DesignFill.Solid("0"), Line = new DesignLine { Color = "1", Width = 5 } });
            Assert.Equal((255, 0, 0, 255), At(square, 50, 50));
            Assert.Equal((0, 0, 255, 255), At(square, 72, 50)); // the outline is outside the shape, 5 wide
            Assert.Equal(0, At(square, 76, 50).A);
            Assert.Equal(0, At(square, 50, 67).A);

            var ring = Paint(new DesignLayer { Shape = "ring", X = 50, Y = 50, W = 80, H = 80, Fill = DesignFill.Solid("0") });
            Assert.Equal(0, At(ring, 50, 50).A);
            Assert.Equal(255, At(ring, 15, 50).A);
            var area = 0.0;
            for (var i = 3; i < ring.Pixels.Length; i += 4) area += ring.Pixels[i] / 255.0;
            Assert.InRange(area, Math.PI * (1600 - 30.4 * 30.4) - 8, Math.PI * (1600 - 30.4 * 30.4) + 8);

            var fade = Paint(new DesignLayer { Shape = "square", X = 50, Y = 50, W = 100, H = 100, Fill = new DesignFill { Kind = "linear", A = "0", B = "1", Angle = 90, BOpacity = 0 } });
            Assert.InRange(At(fade, 50, 50).R, 125, 130);
            Assert.InRange(At(fade, 50, 50).A, 125, 130);
            Assert.InRange(At(fade, 50, 98).A, 0, 6);

            var turned = Paint(new DesignLayer { Shape = "square", X = 50, Y = 50, W = 80, H = 10, R = 90, Fill = DesignFill.Solid("0"), Opacity = 0.5 });
            Assert.InRange(At(turned, 50, 15).A, 126, 129);
            Assert.Equal(0, At(turned, 15, 50).A);

            var both = Paint(new DesignLayer { Shape = "circle", X = 20, Y = 50, W = 20, H = 20, Mirror = true, Fill = DesignFill.Solid("0") });
            Assert.Equal((255, 255), (At(both, 20, 50).A, At(both, 80, 50).A));
        }

        [Fact]
        public void EveryoneHasHisOwnNumber()
        {
            foreach (var name in new[] { "game-243", "game-244", "game-101001" })
            {
                var s = Fixtures.Setup(name);
                foreach (var t in new[] { s.Home, s.Away })
                {
                    var n = KitCheck.Numbers(t);
                    Assert.Equal(t.Players.Count, n.Count);
                    Assert.Equal(n.Count, n.Values.Distinct().Count());
                    Assert.All(n.Values, v => Assert.InRange(v, 1, 98));
                    Assert.Equal(n, KitCheck.Numbers(t));
                }
            }
        }

        [Fact]
        public void ADesignTravelsInTheSetup()
        {
            var s = Fixtures.Setup("game-243");
            Assert.DoesNotContain("\"design\"", ContractJson.Write(s));
            s.Home.Design = Everything();
            var json = ContractJson.Write(s);
            Assert.Equal(json, ContractJson.Write(ContractJson.ReadSetup(json)));
        }

        private static DesignLayer Box(double x, double y, double w, double h, double r = 0) =>
            new DesignLayer { Shape = "square", X = x, Y = y, W = w, H = h, R = r == 0 ? (double?)null : r, Fill = DesignFill.Solid("0") };

        [Fact]
        public void LayersArePickedAndDragged()
        {
            var (a, b, c) = (Box(50, 50, 80, 80), Box(50, 50, 20, 20), Box(20, 20, 10, 10));
            var bench = new LayerBench(new List<DesignLayer> { a, b, c }, 50, 4);
            Assert.True(bench.PickAt(52, 52, false));
            Assert.Same(b, bench.One); // the top one
            bench.PickAt(52, 52, false);
            Assert.Same(a, bench.One); // again: the one under it
            bench.PickAt(52, 52, false);
            Assert.Same(b, bench.One);
            bench.PickAt(20, 20, true);
            Assert.Equal(2, bench.Picked.Count);
            Assert.False(bench.PickAt(2, 2, false));
            Assert.Empty(bench.Picked);

            // A corner keeps the shape and the opposite corner stays, also when the layer is turned.
            foreach (var r in new[] { 0.0, 30, -110 })
            {
                var l = Box(40, 40, 20, 10, r);
                bench = new LayerBench(new List<DesignLayer> { l }, 50, 4);
                bench.Pick(l, false);
                var before = bench.Box!.Value;
                var fixedCorner = before.At(-1, -1);
                bench.Begin();
                var (px, py) = before.At(3, 3);
                bench.DragHandle(1, 1, px, py, false);
                Assert.Equal((40, 20), (l.W, l.H));
                var now = bench.Box!.Value.At(-1, -1);
                Assert.InRange(Math.Abs(now.X - fixedCorner.X) + Math.Abs(now.Y - fixedCorner.Y), 0, 0.03);
                bench.DragHandle(1, 0, px, py, false); // from the start again, not on top of the last step
                Assert.Equal((40, 10), (l.W, l.H));
                bench.DragTurn(100 - r, 15);
                Assert.Equal(105, l.R);
            }

            // The middle line catches, and nothing leaves the sheet for good.
            var m = Box(30, 30, 10, 10);
            bench = new LayerBench(new List<DesignLayer> { m }, 50, 4);
            bench.Pick(m, false);
            bench.Begin();
            bench.DragBy(19.4, 0, 1);
            Assert.Equal(50, m.X);
            bench.DragBy(9999, -9999, 1);
            Assert.Equal((300, -200), (m.X, m.Y));
        }

        [Fact]
        public void GroupsCopiesAndOrder()
        {
            var layers = new List<DesignLayer> { Box(10, 10, 10, 10), Box(30, 10, 10, 10, 20), Box(80, 80, 10, 10) };
            var (a, b, c) = (layers[0], layers[1], layers[2]);
            var bench = new LayerBench(layers, 50, 5);
            bench.Pick(a, false);
            bench.Pick(b, true);
            bench.Group();
            bench.Clear();
            bench.PickAt(10, 10, false);
            Assert.Equal(2, bench.Picked.Count);
            bench.Flip(true);
            Assert.True(a.X > b.X && a.FlipX == true && b.R == -20);
            bench.Flip(true);
            Assert.InRange(a.X, 9.9, 10.1);
            Assert.True(bench.Duplicate(3));
            Assert.Equal(5, layers.Count);
            Assert.NotEqual(a.Group, layers[4].Group);
            Assert.Equal(layers[3].Group, layers[4].Group);
            Assert.False(bench.Duplicate(3)); // full
            Assert.False(bench.Add(Box(1, 1, 1, 1)));
            bench.Delete();
            Assert.Equal(new[] { a, b, c }, layers);
            bench.Pick(a, false);
            bench.Raise(1);
            Assert.Equal(new[] { c, a, b }, layers);
            bench.Raise(1);
            Assert.Equal(new[] { c, a, b }, layers);
            bench.Raise(-1);
            Assert.Equal(new[] { a, b, c }, layers);

            // On a jersey, layers on other parts are left where they are.
            layers = new List<DesignLayer> { Box(0, 1, 5, 5), Box(0, 2, 5, 5), Box(0, 3, 5, 5) };
            layers[1].On = "back";
            var (f, back, g) = (layers[0], layers[1], layers[2]);
            bench = new LayerBench(layers, 0, 5, "front");
            Assert.Equal(new[] { f, g }, bench.Shown);
            bench.Pick(f, false);
            bench.Raise(1);
            Assert.Equal(new[] { g, back, f }, layers);
        }

        [Fact]
        public void ChangesAreUndoneAndCodesCarryDesigns()
        {
            var d = Everything();
            var history = new DesignHistory(d);
            var x = d.Logo[0].X;
            for (var i = 1; i <= 5; i++)
            {
                d.Logo[0].X = x + i;
                history.Note(d, "move");
            }
            history.Pause();
            d.Logo[0].X = x + 6;
            history.Note(d, "move");
            Assert.Equal(x + 5, history.Undo()!.Logo[0].X);
            Assert.Equal(x, history.Undo()!.Logo[0].X);
            Assert.False(history.Changed);
            Assert.Null(history.Undo());
            Assert.Equal(x + 5, history.Redo()!.Logo[0].X);
            Assert.Equal(x + 6, history.Redo()!.Logo[0].X);

            d = Everything();
            var code = DesignCode.Write(d);
            Assert.True(code.Length < 4000, $"{code.Length} letters");
            Assert.Equal(ContractJson.Write(d), DesignCode.Json(" " + code + "\n"));
            // One made outside .NET, as the web app does.
            Assert.Equal(ContractJson.Write(d), ContractJson.Write(ContractJson.ReadDesign(DesignCode.Json(File.ReadAllText(Path.Combine(Fixtures.Dir, "design", "everything.code.txt"))))));
            foreach (var bad in new[] { "hello", "HGM1-????", "HGM1-AAAA", "" }) Assert.ThrowsAny<FormatException>(() => DesignCode.Json(bad));
            var bomb = new TeamDesign { Palette = Enumerable.Repeat("#ffffff", 200000).ToList() };
            Assert.Throws<FormatException>(() => DesignCode.Json(DesignCode.Write(bomb)));

            var last = d.Palette[^1];
            d.Logo[0].Fill = DesignFill.Solid((d.Palette.Count - 1).ToString());
            d.Logo.Add(new DesignLayer { Shape = "text", Text = (d.Palette.Count - 1).ToString(), W = 5, H = 5 });
            var fewer = DesignCode.DropColour(d);
            Assert.Equal(d.Palette.Count - 1, fewer.Palette.Count);
            Assert.Equal(last, fewer.Logo[0].Fill.A);
            Assert.Equal((d.Palette.Count - 1).ToString(), fewer.Logo[^1].Text);
            Assert.Empty(KitCheck.Errors(fewer, Parts));
        }
    }
}
