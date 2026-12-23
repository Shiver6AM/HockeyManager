using System;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 15.9: the goalie's gear, stances, edges and holds, the heavier puck, and dumping it in only when challenged.</summary>
    public class GoalieTests
    {
        private const double GL = RinkGeometry.GoalLineX;
        private readonly ITestOutputHelper _out;
        public GoalieTests(ITestOutputHelper output) => _out = output;

        private static PlayerState Set(Sim.Match m, GoalieStance stance, Vec2 at)
        {
            var g = m.Players[m.Away.Goalie];
            g.Position = at;
            g.Velocity = Vec2.Zero;
            g.Facing = Math.PI;
            g.Keeper.Reset();
            (g.Keeper.Stance, g.Keeper.Down) = (stance, stance == GoalieStance.Stand ? 0 : 1);
            (g.Keeper.Glove, g.Keeper.Blocker) = GoalieGear.Hands(stance, 0);
            g.Blade = at + new Vec2(-0.5, 0);
            return g;
        }

        /// <summary>A puck straight at one spot on a goalie who's down: how fast it comes back out, and what it hit.</summary>
        private static (double Back, GearPart Part) OffHim(double y, double z, double speed)
        {
            var g = Set(Ready(), GoalieStance.Butterfly, new Vec2(GL - 1, 0));
            var gear = new GearPlate[GoalieGear.MaxPlates];
            var n = GoalieGear.Plates(g, gear, 0);
            var pos = new Vec3(GL - 4, -y, z);
            var vel = new Vec3(speed, 0, 0);
            var inNet = false;
            for (var t = 0; t < 30; t++)
            {
                vel = new Vec3(vel.X, vel.Y, 0);
                PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt, default, new ReadOnlySpan<GearPlate>(gear, 0, n), out _, out var hit, out _);
                if (hit >= 0) return (vel.XY.Length, gear[hit].Part);
            }
            return (double.NaN, GearPart.None);
        }

        [Fact]
        public void PadsAreLivelyAndTheChestIsDead()
        {
            var (pad, a) = OffHim(0.6, 0.12, 30);
            var (chest, b) = OffHim(0, 0.75, 30);
            _out.WriteLine($"pad {pad:0.0} ({a}), chest {chest:0.0} ({b})");
            Assert.Equal(GearPart.Pad, a);
            Assert.Equal(GearPart.Body, b);
            Assert.InRange(pad, 7, 16);
            Assert.InRange(chest, 0, 4);
        }

        [Fact]
        public void TheBoardsAreDeadButARimRunsRoundTheCorner()
        {
            var pos = new Vec3(0, RinkGeometry.HalfWidth - 2, 0);
            var vel = new Vec3(0, 20, 0);
            var inNet = false;
            for (var t = 0; t < 20 && vel.Y >= 0; t++) PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt);
            _out.WriteLine($"20 m/s straight in comes back at {-vel.Y:0.0}");
            Assert.InRange(-vel.Y, 1, 5);

            pos = new Vec3(5, RinkGeometry.HalfWidth - 0.2, 0);
            vel = new Vec3(22, 0, 0);
            var ticks = 0;
            for (; ticks < 240 && !(pos.Y < 0 && pos.X > GL); ticks++) PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt);
            _out.WriteLine($"a rim is behind the net in {ticks / 60.0:0.0} s, at {vel.XY.Length:0.0} m/s");
            Assert.True(ticks < 240, $"it died at {pos}");
            Assert.InRange(vel.XY.Length, 6, 19);
        }

        [Fact]
        public void HeSealsThePostWhenThePuckIsBesideTheNet()
        {
            foreach (var side in new[] { 1, -1 })
            {
                var m = Ready();
                var g = m.Players[m.Away.Goalie];
                var c = Skater(m, Side.Home);
                var set = 0;
                for (var t = 0; t < 150; t++)
                {
                    Place(c, new Vec2(GL + 0.8, side * 2.4));
                    if (m.Puck.Carrier != c.Index) Give(m, c);
                    m.Step(new TickInput());
                    if (g.Keeper.Stance == GoalieStance.Rvh && g.Keeper.Down > 0.95) set++;
                }
                Assert.True(set > 60, $"side {side}: {g.Keeper.Stance} for {set} ticks, at {g.Position}");
                Assert.True(g.Position.Y * side > 0.3, $"{g.Position}");
                // The pad along the ice reaches the post.
                var gear = new GearPlate[GoalieGear.MaxPlates];
                var n = GoalieGear.Plates(g, gear, 0);
                var post = new Vec2(GL, side * NetGeometry.MouthWidth / 2);
                var near = gear.Take(n).Where(p => p.Part == GearPart.Pad && p.Up < 0.2).Min(p =>
                {
                    var along = new Vec2(-p.Front.Y, p.Front.X);
                    return new[] { 1, -1 }.Min(s => Vec2.Distance(p.Centre.XY + along * (s * p.Across), post));
                });
                Assert.True(near < 0.35, $"{near:0.00} m from the post");
            }
        }

        [Fact]
        public void GettingUpTakesTimeAndHeCannotTeleport()
        {
            var m = Ready();
            var g = Set(m, GoalieStance.Butterfly, new Vec2(GL - 1, -0.6));
            g.Keeper.StanceTicks = 30;
            var c = Skater(m, Side.Home);
            Place(c, new Vec2(GL - 9, 6));
            Give(m, c);
            var up = -1;
            var was = g.Velocity;
            for (var t = 0; t < 120; t++)
            {
                Place(c, new Vec2(GL - 9, 6));
                m.Step(new TickInput());
                Assert.True((g.Velocity - was).Length < 0.6 || g.Keeper.Move == GoalieMove.Slide, $"tick {t}: {was} to {g.Velocity}");
                was = g.Velocity;
                if (up < 0 && g.Keeper.Stance == GoalieStance.Stand) up = t;
            }
            _out.WriteLine($"up after {up} ticks");
            Assert.InRange(up, 18, 60);
            Assert.True(Vec2.Distance(g.Position, m.GoalieSpot(g, c.Blade)) < 0.4, $"and square again: {g.Position}");
        }

        [Fact]
        public void ALoosePuckAtHisFeetIsCoveredWhenSomeoneIsComing()
        {
            var covered = 0;
            for (var k = 0; k < 10; k++)
            {
                var m = Ready();
                var g = Set(m, GoalieStance.Butterfly, new Vec2(GL - 0.9, 0));
                var c = Skater(m, Side.Home);
                Place(c, new Vec2(GL - 4.4, -1 + 0.2 * k));
                m.Puck.Carrier = -1;
                m.Puck.Position = new Vec3(GL - 1.6, -0.4 + 0.08 * k, 0);
                m.Puck.Velocity = Vec3.Zero;
                m.Puck.LastTouch = g.Index;
                for (var t = 0; t < 120 && m.Phase == MatchPhase.Play; t++)
                {
                    m.Step(new TickInput());
                    if (g.Keeper.Hold == HoldKind.Cover) { covered++; break; }
                }
                for (var t = 0; t < 90 && m.Phase == MatchPhase.Play; t++) m.Step(new TickInput());
                if (covered == k + 1) Assert.Equal(StoppageReason.Frozen, m.Stoppage);
            }
            Assert.True(covered >= 9, $"{covered} of 10");
        }

        [Fact]
        public void EveryKindOfSaveHappensAndMostPadSavesComeLoose()
        {
            var kinds = new System.Collections.Concurrent.ConcurrentDictionary<SaveKind, int>();
            int pads = 0, loose = 0, caught = 0, high = 0;
            System.Threading.Tasks.Parallel.For(0, 4, k =>
            {
                var setup = Fixtures.Setup(Fixtures.Regular);
                setup.Seed += (uint)k * 104729;
                var ai = new TeamAI(setup);
                var m = new Sim.Match(setup);
                var input = new TickInput();
                int seen = 0;
                while (!m.IsOver)
                {
                    input.Clear();
                    ai.Produce(m, input);
                    m.Step(input);
                    for (; seen < m.Events.Count; seen++)
                    {
                        if (m.Events[seen].Type != "shot") continue;
                        kinds.AddOrUpdate(m.Shot.Save, 1, (_, n) => n + 1);
                        if (m.Shot.Save == SaveKind.Pad || m.Shot.Save == SaveKind.Butterfly)
                        {
                            System.Threading.Interlocked.Increment(ref pads);
                            if (m.Puck.Carrier < 0) System.Threading.Interlocked.Increment(ref loose);
                        }
                        if (m.Shot.Save == SaveKind.Glove && m.Puck.Carrier >= 0)
                        {
                            System.Threading.Interlocked.Increment(ref caught);
                            if (m.Puck.Position.Z > 0.2) System.Threading.Interlocked.Increment(ref high);
                        }
                    }
                }
            });
            _out.WriteLine(string.Join(", ", kinds.Select(kv => $"{kv.Key} {kv.Value}")) + $"; {loose} of {pads} pad saves loose, {caught} caught");
            foreach (var kind in new[] { SaveKind.Glove, SaveKind.Blocker, SaveKind.Butterfly, SaveKind.Body }) Assert.True(kinds.TryGetValue(kind, out var n) && n > 3, $"{kind}");
            // Since 0.22.0 he goes down for anything low he can see coming, so a pad stops one standing up only now and then.
            Assert.True(kinds.ContainsKey(SaveKind.Pad), "none standing up");
            Assert.True(loose > pads * 0.9, $"{loose} of {pads}");
            Assert.True(high > caught * 0.8, "a caught puck is in his glove, not on the ice");
        }

        [Fact]
        public void ACarrierWithAClearBreakNeverDumpsIt()
        {
            for (var k = 0; k < 12; k++)
            {
                var m = Ready();
                var c = Skater(m, Side.Home);
                Place(c, new Vec2(1, -6 + k));
                // A man right behind him, chasing: pressure, but not in the way.
                Place(Skater(m, Side.Away), new Vec2(-1.2, -6 + k));
                Give(m, c);
                var ai = new TeamAI(m.Players.Count, (uint)(300 + k));
                for (var t = 0; t < 180 && m.Puck.Carrier == c.Index && c.Position.X < RinkGeometry.BlueLineX + 1; t++)
                {
                    var input = new TickInput();
                    ai.Produce(m, input);
                    m.Step(input);
                    Assert.NotEqual(ActionKind.Dump, c.Action);
                }
            }
        }

        [Fact]
        public void ADefenderInTheWayIsAChallengeAndOneBehindIsNot()
        {
            var m = Ready();
            var c = Skater(m, Side.Home);
            var d = Skater(m, Side.Away);
            var f = new AttackFrame(m.AttackSign(Side.Home));
            Place(c, new Vec2(3, 0));
            Place(d, new Vec2(6, 0.5));
            Assert.True(Decisions.Challenged(m, c, f));
            Place(d, new Vec2(1, 0));
            Assert.False(Decisions.Challenged(m, c, f));
            Place(d, new Vec2(6, 7));
            Assert.False(Decisions.Challenged(m, c, f));
        }
    }
}
