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
    }
}
