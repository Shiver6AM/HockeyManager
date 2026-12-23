using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.Design;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>How a sweater is put together: what's knit, what's cut from twill, and stitches along every edge that's sewn down.</summary>
    public sealed class NeedleTests
    {
        private static readonly DesignParts Parts = DesignParts.Read(File.ReadAllText(Path.Combine(Fixtures.Dir, "..", "unity", "Assets", "Match", "Resources", "Design", "parts.json")));

        private const int Px = 20;

        private static Raster Sewn(params DrawItem[] items)
        {
            var d = new Drawing(20, 20);
            d.Items.AddRange(items);
            var r = new Raster(20 * Px, 20 * Px) { Cloth = new byte[400 * Px * Px] };
            r.Draw(Needle.Sew(d), 0, 0, r.W, r.H);
            return r;
        }

        private static double At(Raster r, double x, double y) => r.Cloth![(int)(y * Px) * r.W + (int)(x * Px)] / 255.0;

        private static DrawItem Square(double line = 0) => new DrawItem
        {
            Path = Outline.Parse("M5 5L15 5L15 15L5 15ZM8 8L8 12L12 12L12 8Z"), Fill = Paint.Plain("#ffffff"), Sewn = Needle.Twill + Needle.Layer,
            Line = line > 0 ? "#cc0000" : null, Width = 2 * line, SewnLine = Needle.Twill,
        };

        /// <summary>How much of a stretch across a side is thread.</summary>
        private static double Thread(Raster r, double x0, double x1, double y0, double y1)
        {
            int all = 0, thread = 0;
            for (var y = y0; y < y1; y += 1.0 / Px)
                for (var x = x0; x < x1; x += 1.0 / Px, all++)
                    if (At(r, x, y) > 0.6) thread++;
            return thread / (double)all;
        }

        [Fact]
        public void ANumberIsHeldDownAllTheWayRoundEveryEdge()
        {
            var r = Sewn(Square());
            Assert.Equal(0, At(r, 2, 2)); // cloth
            Assert.Equal(0, At(r, 10, 10)); // and through the hole in it
            Assert.InRange(At(r, 6.5, 6.5), 0.36, 0.40); // twill
            // Just inside its edges and round its hole; not in the middle of it or off it.
            Assert.InRange(Thread(r, 5.02, 5.24, 6, 14), 0.25, 0.8);
            Assert.InRange(Thread(r, 14.76, 14.98, 6, 14), 0.25, 0.8);
            Assert.InRange(Thread(r, 7.76, 7.98, 8.5, 11.5), 0.25, 0.8);
            Assert.InRange(Thread(r, 12.02, 12.24, 8.5, 11.5), 0.25, 0.8);
            Assert.Equal(0, Thread(r, 5.5, 7.5, 5.5, 14.5));
            Assert.Equal(0, Thread(r, 8.2, 11.8, 8.2, 11.8));
            Assert.Equal(0, Thread(r, 3.5, 4.8, 3, 17));
        }

        [Fact]
        public void ANumberOnAnotherColourIsTwoLayersEachWithItsOwnStitches()
        {
            var r = Sewn(Square(0.8));
            Assert.InRange(At(r, 4.55, 10), 0.28, 0.32); // the one underneath, lower
            Assert.InRange(Thread(r, 4.22, 4.42, 6, 14), 0.2, 0.8);
            Assert.InRange(Thread(r, 5.02, 5.24, 6, 14), 0.25, 0.8);
            Assert.Equal(0, Thread(r, 2, 4.1, 6, 14));
        }

        [Fact]
        public void LittleThingsAreEmbroideredAndPaintIsOnlyPaint()
        {
            var small = Sewn(new DrawItem { Path = Outline.Parse("M5 5L5.8 5L5.8 9L5 9Z"), Fill = Paint.Plain("#ffffff"), Sewn = Needle.Twill });
            Assert.InRange(At(small, 5.4, 7), 0.70, 0.74);
            var dye = Sewn(new DrawItem { Path = Outline.Parse("M5 5L15 5L15 15L5 15Z"), Fill = Paint.Plain("#ff0000") });
            Assert.Equal(0, dye.Cloth!.Max(b => (int)b));
            Assert.Equal(255, dye.Pixels[(10 * Px * dye.W + 10 * Px) * 4]);
        }

        [Fact]
        public void EveryKitsPiecesAreMadeOfWhatTheyShouldBe()
        {
            foreach (var abbr in new[] { "VIC", "REG", "HAL", "SAS", "QUE", "CGY" })
            {
                var d = Parts.Default(abbr, new[] { "#0b2a5b", "#c8102e", "#ffffff" });
                var kit = new Kit(Parts, d, d.Home, abbr);
                Assert.Equal(Needle.Knit, kit.Body().Items[0].Sewn);
                Assert.All(kit.Letters("Coleford", "19").Items, i => Assert.True(Math.Max(i.Sewn, i.SewnLine) >= Needle.Twill));
                foreach (var sheet in new[] { kit.Body(), kit.Sleeve(), kit.Letters("Coleford", "19") })
                    Assert.All(sheet.Items, i => Assert.InRange(Math.Max(i.Sewn, i.SewnLine), -1, Needle.TwillMost));
                // A name and number stay inside the close-up picture of his back.
                var all = kit.Letters("Coleford-Montgomery", "88").Items.Select(i => (Box: i.Path.Bounds(), Out: i.Width / 2)).ToList();
                Assert.True(all.Min(b => b.Box.X0 - b.Out) > Kit.BackX && all.Max(b => b.Box.X1 + b.Out) < Kit.BackX + Kit.BackW, string.Join(", ", all.Select(b => $"{b.Box} {b.Out}")));
                var said = string.Join(", ", all.Select(b => $"{b.Box} {b.Out}"));
                Assert.True(all.Min(b => b.Box.Y0 - b.Out) > Kit.BackTop && all.Max(b => b.Box.Y1 + b.Out) < Kit.BackTop + Kit.CloseH, said);
            }
        }
    }
}
