using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;

namespace HockeyGM.Match.Tests
{
    public class RngTests
    {
        // Values computed with sim-core's rng.ts, so a seed means the same thing on both sides.
        [Fact]
        public void MatchesSimCore()
        {
            Assert.Equal(1907921816u, Rng.HashString("hockey"));
            Assert.Equal(3046540326u, Rng.DeriveSeed(2026, "starting-goalie:home"));
            Assert.Equal(1713002150u, Rng.DeriveSeed(4294967295, "x"));
            var r = new Rng(12345);
            Assert.Equal(0.9797282677609473, r.Next());
            Assert.Equal(0.3067522644996643, r.Next());
            Assert.Equal(0.484205421525985, r.Next());
            Assert.Equal(0.3588899802416563, new Rng(0).Next());
        }

        [Fact]
        public void RestoresFromState()
        {
            var a = new Rng(99);
            a.Next();
            var b = Rng.FromState(a.State);
            for (var i = 0; i < 10; i++) Assert.Equal(a.Next(), b.Next());
        }

        [Fact]
        public void AgreesWithTheSetupBuildersStartingGoalie()
        {
            // export-match draws the starter from deriveSeed(seed, "starting-goalie:<side>"): the same derivation here.
            var s = Fixtures.Setup(Fixtures.Regular);
            var r = new Rng(Rng.DeriveSeed(s.Seed, "starting-goalie:home"));
            var backupStarts = r.Chance(s.Home.BackToBack ? 0.6 : 0.12);
            Assert.Equal(backupStarts ? s.Home.Lines.Goalies[1] : s.Home.Lines.Goalies[0], s.Home.StartingGoalie);
        }
    }

    public class RinkTests
    {
        private const double Ft = RinkGeometry.Feet;

        [Fact]
        public void HasNhlDimensions()
        {
            Assert.Equal(60.96, RinkGeometry.Length, 6);
            Assert.Equal(25.908, RinkGeometry.Width, 6);
            Assert.Equal(89 * Ft, RinkGeometry.GoalLineX, 9);
            Assert.Equal(25 * Ft, RinkGeometry.BlueLineX, 9);
            Assert.Equal(9, RinkGeometry.FaceoffDots.Length);
        }

        [Fact]
        public void BoardsAreRoundedInTheCorners()
        {
            Assert.True(RinkGeometry.Contains(Vec2.Zero));
            // On the side boards and end boards.
            Assert.Equal(0, RinkGeometry.BoardDistance(new Vec2(0, RinkGeometry.HalfWidth)), 9);
            Assert.Equal(0, RinkGeometry.BoardDistance(new Vec2(RinkGeometry.HalfLength, 0)), 9);
            // A foot in from the square corner is outside: the corner is rounded with a 28 ft radius.
            Assert.False(RinkGeometry.Contains(new Vec2(RinkGeometry.HalfLength - 1 * Ft, RinkGeometry.HalfWidth - 1 * Ft)));
            // The point on the corner arc at 45 degrees is on the boards.
            var c = new Vec2(RinkGeometry.HalfLength - RinkGeometry.CornerRadius, RinkGeometry.HalfWidth - RinkGeometry.CornerRadius);
            var onArc = c + new Vec2(1, 1).Normalized() * RinkGeometry.CornerRadius;
            Assert.Equal(0, RinkGeometry.BoardDistance(onArc), 9);
        }

        [Fact]
        public void ClampingAlwaysEndsInside()
        {
            var r = new Rng(7);
            for (var i = 0; i < 100000; i++)
            {
                var p = new Vec2(r.Range(-40, 40), r.Range(-20, 20));
                var q = RinkGeometry.ClampInside(p, 0.4);
                Assert.True(RinkGeometry.BoardDistance(q) <= -0.4 + 1e-9, $"{p} -> {q}");
                if (RinkGeometry.Contains(p, 0.4)) Assert.Equal(p, q);
            }
        }

        /// <summary>Stage 15.5: the frame swells past the posts at the ice, is shallower at the top, and has round corners.</summary>
        [Fact]
        public void NetsAreShapedLikeRealOnes()
        {
            foreach (var sign in new[] { 1, -1 })
            {
                var net = RinkGeometry.Net(sign);
                Vec3 At(double behind, double y, double z) => new Vec3(sign * (RinkGeometry.GoalLineX + behind), y, z);
                Assert.True(net.Contains(At(0.9, 0, 0.05)), "deep at the ice");
                Assert.False(net.Contains(At(0.9, 0, 1.1)), "shallow at the top");
                Assert.True(net.Contains(At(0.4, 1.0, 0.05)), "wider than the mouth at the ice");
                Assert.False(net.Contains(At(0.4, 1.0, 1.15)), "no wider at the top");
                Assert.False(net.Contains(At(0.98, 1.05, 0.05)), "round at the back");
                for (var k = 0; k + 1 < NetGeometry.Points; k++)
                    foreach (var z in new[] { 0, 0.5, NetGeometry.Height })
                    {
                        // Every point of what's drawn is on the shape the puck hits.
                        var mid = (NetGeometry.Outline(k, z) + NetGeometry.Outline(k + 1, z)) * 0.5;
                        var d = net.Outside(new Vec2(sign * (RinkGeometry.GoalLineX + mid.X), -mid.Y), z, false, out _, out _, out _);
                        Assert.True(Math.Abs(d) < 1e-9, $"point {k} at {z}: {d}");
                    }
            }
        }

        /// <summary>A shot into the back of the net stays out, and one off the leaning netting glances up.</summary>
        [Fact]
        public void ThePuckGlancesOffTheBackOfTheNet()
        {
            var pos = new Vec3(RinkGeometry.GoalLineX + 2.0, 0.2, 0.5);
            var vel = new Vec3(-20, 0, 0);
            var inNet = false;
            var hit = false;
            var up = 0.0;
            for (var t = 0; t < 30; t++)
            {
                hit |= (PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt) & PuckContact.NetOutside) != 0;
                up = Math.Max(up, vel.Z);
            }
            Assert.True(hit);
            Assert.False(inNet);
            Assert.True(up > 0.2, $"rose at {up:0.00} m/s");
            Assert.True(pos.X > RinkGeometry.GoalLineX + 0.5);
        }

        [Fact]
        public void NetsAndCreasesAreInTheRightPlaces()
        {
            var net = RinkGeometry.Net(1);
            Assert.True(net.Contains(new Vec3(RinkGeometry.GoalLineX + 0.3, 0, 0.5)));
            Assert.False(net.Contains(new Vec3(RinkGeometry.GoalLineX - 0.1, 0, 0.5)));
            Assert.False(net.Contains(new Vec3(RinkGeometry.GoalLineX + 0.3, 0, 1.3)));
            Assert.False(net.Contains(new Vec3(RinkGeometry.GoalLineX + 0.3, 1.2, 0.5)));
            Assert.True(net.InCrease(new Vec2(RinkGeometry.GoalLineX - 1, 0)));
            Assert.False(net.InCrease(new Vec2(RinkGeometry.GoalLineX - 2.5, 0)));
            Assert.True(RinkGeometry.Contains(new Vec2(RinkGeometry.GoalLineX + NetGeometry.Depth, 0)), "the net fits behind the goal line");
            Assert.Equal(Zone.Offensive, RinkGeometry.ZoneOf(30, 1));
            Assert.Equal(Zone.Defensive, RinkGeometry.ZoneOf(30, -1));
            Assert.Equal(Zone.Neutral, RinkGeometry.ZoneOf(0, 1));
        }
    }

    public class IntentTests
    {
        [Fact]
        public void QuantizesAndRoundTrips()
        {
            var i = SkaterIntent.Skate(new Vec2(3, 4), 0.5, IntentButtons.Shoot | IntentButtons.ComeOff);
            Assert.Equal(SkaterIntent.Quantize(0.3), i.MoveX);
            Assert.Equal(SkaterIntent.Quantize(0.4), i.MoveY);
            Assert.True(i.Move.Length <= 1);
            using var ms = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(ms, System.Text.Encoding.UTF8, true)) i.Write(w);
            Assert.Equal(SkaterIntent.ByteSize, ms.Length);
            ms.Position = 0;
            using var r = new System.IO.BinaryReader(ms);
            Assert.Equal(i, SkaterIntent.Read(r));
        }
    }
}
