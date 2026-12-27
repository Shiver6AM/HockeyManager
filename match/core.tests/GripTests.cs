using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 15.7: one hand on the stick, and holding it out to defend.</summary>
    public class GripTests
    {
        private const int Long = 45;

        /// <summary>Everyone but these men off in the far corners, out of the way.</summary>
        private static void Clear(Sim.Match m, params PlayerState[] but)
        {
            var k = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && !but.Contains(p))) Place(p, new Vec2(-22 - k % 3, (k++ % 2 == 0 ? 1 : -1) * (RinkGeometry.HalfWidth - 1.5)), 0);
        }

        /// <summary>Hold these men where they are, at these speeds, for a while.</summary>
        private static void Hold(Sim.Match m, int ticks, params (PlayerState p, Vec2 at, double facing, Vec2 v)[] men)
        {
            for (var t = 0; t < ticks; t++)
            {
                m.Step(new TickInput());
                foreach (var (p, at, facing, v) in men) (p.Position, p.Facing, p.Velocity) = (at, facing, v);
            }
        }

        [Fact]
        public void HeKeepsBothHandsOnUnlessHesSkatingAllOut()
        {
            int HandOff(double away, bool all = false)
            {
                var m = Ready();
                var c = Skater(m, Side.Home);
                var p = Skater(m, Side.Home, 1);
                Clear(m, c, p);
                var mate = new Vec2(-5, 0);
                var at = new Vec2(-5 + away, 0);
                Place(c, mate, 0);
                Place(p, at, Math.PI);
                Give(m, c);
                for (var t = 0; t < Long; t++)
                {
                    var input = new TickInput();
                    input.SetIntent(p.Index, SkaterIntent.Skate(new Vec2(-1, 0), 1, all ? IntentButtons.Hustle : IntentButtons.None));
                    m.Step(input);
                    (c.Position, c.Facing, c.Velocity) = (mate, 0, Vec2.Zero);
                    (p.Position, p.Facing, p.Velocity) = (at, Math.PI, new Vec2(-0.8 * p.Skating.TopSpeed, 0));
                }
                Assert.Equal(c.Index, m.Puck.Carrier);
                return p.HandOff;
            }
            Assert.Equal(0, HandOff(8));
            Assert.Equal(0, HandOff(20));
            Assert.Equal(Grip.HandTicks, HandOff(20, all: true));
        }

        [Fact]
        public void ADefenderHoldsHisStickOutInTheCarriersWayUntilTheyreBodyToBody()
        {
            var m = Ready();
            var c = Skater(m, Side.Home);
            var d = Skater(m, Side.Away);
            Clear(m, c, d);
            // Out at centre he keeps both hands on. In his own end, his stick goes out.
            Place(c, new Vec2(0, 0), 0);
            Give(m, c);
            var at = new Vec2(5, 1);
            Place(d, at, Math.PI);
            Hold(m, Long, (c, Vec2.Zero, 0, Vec2.Zero), (d, at, Math.PI, Vec2.Zero));
            Assert.Equal(0, d.HandOff);
            var from = new Vec2(12, 0);
            Place(c, from, 0);
            Give(m, c);
            at = from + new Vec2(5, 1);
            Place(d, at, Math.PI);
            Hold(m, Long, (c, from, 0, Vec2.Zero), (d, at, Math.PI, Vec2.Zero));
            Assert.Equal(Grip.HandTicks, d.HandOff);
            var toPuck = (m.Puck.Position.XY - d.Position).Normalized();
            Assert.True(Vec2.Dot((d.Blade - d.Position).Normalized(), toPuck) > 0.95, "his stick is in the lane");
            Assert.True(Vec2.Distance(d.Blade, d.Position) > 0.85 * d.Reach);

            at = m.Puck.Position.XY + new Vec2(0.9, 0);
            Hold(m, Grip.HandTicks + 1, (c, from, 0, Vec2.Zero), (d, at, Math.PI, Vec2.Zero));
            Assert.Equal(0, d.HandOff);
        }

        [Fact]
        public void ShootingTakesTwoHandsAndPokingOne()
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            Clear(m, p);
            Place(p, Vec2.Zero, 0);
            var input = new TickInput();
            input.SetIntent(p.Index, SkaterIntent.Idle.WithAction(ActionKind.PokeCheck, new Vec2(1, 0)));
            m.Step(input);
            for (var t = 0; t < Grip.HandTicks; t++) m.Step(new TickInput());
            Assert.Equal(Grip.HandTicks, p.HandOff);
            while (p.Action != ActionKind.None) m.Step(new TickInput());

            var (m2, c) = (Ready(), default(PlayerState)!);
            c = Skater(m2, Side.Home);
            Clear(m2, c);
            Place(c, Vec2.Zero, 0);
            Give(m2, c);
            c.HandOff = Grip.HandTicks;
            input = new TickInput();
            input.SetIntent(c.Index, SkaterIntent.Idle.WithAction(ActionKind.SlapShot, new Vec2(1, 0)));
            m2.Step(input);
            for (var t = 0; t < Grip.HandTicks; t++) m2.Step(new TickInput());
            Assert.Equal(0, c.HandOff);
        }

        [Fact]
        public void HoldingPokeKeepsTheStickOutWhereYouAimAndFurtherThanTwoHandsReach()
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            Clear(m, p);
            Place(p, Vec2.Zero, 0);
            m.Puck.Position = new Vec3(new Vec2(20, 0), 0);
            var pad = new PadControl();
            foreach (var angle in new[] { 0.0, 1.2, -1.2 })
            {
                for (var t = 0; t < 60; t++)
                {
                    var input = new TickInput();
                    input.SetIntent(p.Index, pad.Produce(m, p.Index, new PadState { Poke = true, AimAt = p.Position + Vec2.FromAngle(angle) * 10 }));
                    m.Step(input);
                    (p.Position, p.Velocity, p.Facing) = (Vec2.Zero, Vec2.Zero, 0);
                }
                Assert.Equal(ActionKind.None, p.Action);
                var off = p.Blade - p.Position;
                Assert.True(off.Length > p.Reach + 0.2, $"at {angle}: {off.Length:0.00} m, reach {p.Reach:0.00}");
                Assert.True(Vec2.Dot(off.Normalized(), Vec2.FromAngle(angle)) > 0.97, $"at {angle}");
            }
        }

        [Fact]
        public void HoldingThePassButtonHoldsTheStickOutTooAndLettingGoDoesntPassAPuckHeWon()
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            Clear(m, p);
            Place(p, Vec2.Zero, 0);
            m.Puck.Position = new Vec3(new Vec2(20, 0), 0);
            var pad = new PadControl();
            SkaterIntent Now(bool pass) => pad.Produce(m, p.Index, new PadState { Pass = pass, AimAt = new Vec2(10, 0) });
            Assert.Equal(ActionKind.PokeCheck, Now(true).Action);
            for (var t = 0; t < 20; t++) Now(true);
            Assert.True(Now(true).Has(IntentButtons.Reach));
            Give(m, p);
            Assert.False(Now(true).Has(IntentButtons.Reach));
            Assert.Equal(ActionKind.None, Now(false).Action);
            Now(true);
            Assert.Equal(ActionKind.ForehandPass, Now(false).Action);
        }

        [Fact]
        public void ASweepAcrossThePuckKnocksItLooseButAStickHeldStillDoesnt()
        {
            int Loose(bool sweep)
            {
                var loose = 0;
                for (uint seed = 0; seed < 60; seed++)
                {
                    var m = Ready(s => s.Seed += seed);
                    var c = Skater(m, Side.Home);
                    var d = Skater(m, Side.Away);
                    Clear(m, c, d);
                    Place(c, Vec2.Zero, 0);
                    Give(m, c);
                    m.Step(new TickInput());
                    var at = m.Puck.Position.XY + new Vec2(d.Reach, 0);
                    Place(d, at, Math.PI);
                    for (var t = 0; t < 90 && m.Puck.Carrier == c.Index; t++)
                    {
                        var input = new TickInput();
                        var side = sweep ? 0.9 * Math.Sin(t * 2 * Math.PI / 30) : 0;
                        input.SetIntent(d.Index, new SkaterIntent(0, 0, 0, 0, IntentButtons.Direct | IntentButtons.Reach).WithAction(ActionKind.None, new Vec2(0.8, side * 0.8)));
                        m.Step(input);
                        (c.Position, c.Velocity, c.Facing) = (Vec2.Zero, Vec2.Zero, 0);
                        (d.Position, d.Velocity, d.Facing) = (at, Vec2.Zero, Math.PI);
                    }
                    if (m.Puck.Carrier != c.Index) loose++;
                }
                return loose;
            }
            Assert.Equal(0, Loose(false));
            Assert.InRange(Loose(true), 15, 58);
        }

        [Fact]
        public void OneHandKnocksAHardPassDownAndTwoCatchIt()
        {
            bool Caught(bool reach)
            {
                var m = Ready();
                var p = Skater(m, Side.Home);
                Clear(m, p);
                Place(p, Vec2.Zero, 0);
                p.HandOff = reach ? Grip.HandTicks : 0;
                for (var t = 0; t < 30; t++)
                {
                    var input = new TickInput();
                    if (reach) input.SetIntent(p.Index, new SkaterIntent(0, 0, 0, 0, IntentButtons.Direct | IntentButtons.Reach).WithAction(ActionKind.None, new Vec2(0.8, 0)));
                    if (t == 15)
                    {
                        m.Puck.Carrier = -1;
                        m.Puck.Position = new Vec3(p.Blade + new Vec2(3, 0), 0);
                        m.Puck.Velocity = new Vec3(new Vec2(-15, 0), 0);
                    }
                    m.Step(input);
                    (p.Position, p.Velocity, p.Facing) = (Vec2.Zero, Vec2.Zero, 0);
                    if (t > 15 && m.Puck.Carrier == p.Index) return true;
                }
                return false;
            }
            Assert.True(Caught(false));
            Assert.False(Caught(true));
        }

        /// <summary>Over some real play, two hands is the rule, and one is for skating hard and for lanes in his own end.</summary>
        [Fact]
        public void InPlayTheyUseBothWays()
        {
            var m = Ready();
            var ai = new TeamAI(m.Players.Count, 7);
            int one = 0, all = 0, oneNear = 0, near = 0, carry = 0, oneCarry = 0;
            for (var t = 0; t < 480 * CoreInfo.TickRate; t++)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                if (m.Phase != MatchPhase.Play || m.Puck.Carrier < 0) continue;
                foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie))
                {
                    var free = p.HandOff > Grip.HandTicks / 2 ? 1 : 0;
                    all++;
                    one += free;
                    if (p.Index == m.Puck.Carrier) { carry++; oneCarry += free; }
                    else if (p.Side == m.Players[m.Puck.Carrier].Side && Vec2.Distance(p.Position, m.Puck.Position.XY) < 12) { near++; oneNear += free; }
                }
            }
            var said = $"one hand {100.0 * one / all:0}% of the time; {100.0 * oneNear / near:0}% near a teammate with the puck; {100.0 * oneCarry / carry:0}% carrying it";
            Assert.True(one > 0.05 * all && one < 0.35 * all, said);
            Assert.True(oneNear < 0.15 * near, said);
            Assert.True(oneCarry < 0.5 * carry, said);
        }

        [Fact]
        public void TheHandIsPartOfTheSavedState()
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            (p.HandOff, p.GripWait, p.SweepWait) = (5, 11, 17);
            using var s = new MemoryStream();
            using (var w = new BinaryWriter(s, System.Text.Encoding.UTF8, true)) p.Write(w);
            s.Position = 0;
            var q = Skater(Ready(), Side.Home);
            using var r = new BinaryReader(s);
            q.Read(r);
            Assert.Equal((5, 11, 17), (q.HandOff, q.GripWait, q.SweepWait));
        }
    }
}
