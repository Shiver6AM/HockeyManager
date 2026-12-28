using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Match.Tests
{
    /// <summary>Contact nobody meant as a hit: men, the boards, a goal frame, and somebody lying on the ice.</summary>
    public class BumpTests
    {
        private readonly ITestOutputHelper _out;
        public BumpTests(ITestOutputHelper output) => _out = output;

        internal static Sim.Match Ready(uint seed = 1, double? nets = null)
        {
            var s = Fixtures.Setup(Fixtures.Regular);
            (s.Seed, s.Rules.Sliders.Nets) = (seed, nets);
            var m = new Sim.Match(s, new MatchOptions { NoShiftChanges = true });
            var ai = new TeamAI(m);
            for (var t = 0; t < 2000 && m.Phase != MatchPhase.Play; t++)
            {
                var i = new TickInput();
                ai.Produce(m, i);
                m.Step(i);
            }
            // Everyone out of the way, along the far boards.
            var k = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie)) Put(p, new Vec2(-8 + 1.6 * k++, -11), Vec2.Zero);
            m.Puck.Carrier = -1;
            m.Puck.Position = new Vec3(12, -9, 0);
            m.Puck.Velocity = Vec3.Zero;
            return m;
        }

        private static void Put(PlayerState p, Vec2 at, Vec2 going, double? facing = null)
        {
            (p.Position, p.Velocity, p.Facing) = (at, going, facing ?? (going.Length > 0 ? going.Angle : 0));
            p.Blade = at + Vec2.FromAngle(p.Facing);
            (p.Knock, p.Rocked, p.DownTicks, p.StumbleTicks, p.Action) = (default, 0, 0, 0, ActionKind.None);
        }

        private static List<PlayerState> Skaters(Sim.Match m, Side side) => m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == side).ToList();

        [Fact]
        public void SkatingIntoAManIsFeltByBothOfThem()
        {
            var m = Ready();
            var (a, b) = (Skaters(m, Side.Home)[0], Skaters(m, Side.Away)[0]);
            Put(a, new Vec2(-1.2, 3), new Vec2(3.5, 0));
            Put(b, new Vec2(0, 3), Vec2.Zero, Math.PI);
            for (var t = 0; t < 20 && b.Knock.Kind == KnockKind.None; t++) m.Step(new TickInput());
            Assert.Equal(KnockKind.Bump, a.Knock.Kind);
            Assert.Equal(KnockKind.Bump, b.Knock.Kind);
            Assert.True(a.Knock.Push.X < -0.5 && b.Knock.Push.X > 0.5, "each is sent his own way");
            Assert.True(a.Rocked > 0.05 && b.Rocked > 0.05);
            Assert.True(a.DownTicks == 0 && b.DownTicks == 0);
            Assert.Equal(0, a.Hits + b.Hits); // nobody threw one
            var rocked = b.Rocked;
            for (var t = 0; t < 60; t++) m.Step(new TickInput());
            Assert.True(b.Rocked < rocked * 0.25, "it wears off in a second");
        }

        [Fact]
        public void OneBumpAfterAnotherIsHarderToStandUpTo()
        {
            var m = Ready();
            var p = Skaters(m, Side.Away)[0];
            Put(p, new Vec2(0, 3), Vec2.Zero, Math.PI);
            var steady = BodyContact.Hold(p, new Vec2(-1, 0), false);
            p.Rocked = 1;
            Assert.InRange(BodyContact.Hold(p, new Vec2(-1, 0), false), steady * 0.7, steady * 0.9);
        }

        [Fact]
        public void ThoughTheAiMindsTheBoardsAPersonCanSkateIntoThem()
        {
            double Into(bool person)
            {
                var m = Ready();
                var p = Skaters(m, Side.Home)[0];
                Put(p, new Vec2(0, 4), new Vec2(0, 8));
                var most = 0.0;
                for (var t = 0; t < 90; t++)
                {
                    var i = new TickInput();
                    var skate = SkaterIntent.Skate(new Vec2(0, 1), 1);
                    i.SetIntent(p.Index, person ? skate.With(IntentButtons.Direct) : skate);
                    m.Step(i);
                    most = Math.Max(most, p.WallHit);
                }
                if (person) Assert.True(p.Knock.Kind >= KnockKind.Bump && p.Knock.Push.Y < 0, "it knocks him back off them");
                return most;
            }
            var (ai, person) = (Into(false), Into(true));
            _out.WriteLine($"into the boards at {ai:0.0} m/s by himself, {person:0.0} steered");
            Assert.InRange(ai, 0, 3.4);
            Assert.True(person > 5);
        }

        [Fact]
        public void AManLyingOnTheIceIsSomethingToTripOver()
        {
            var tripped = 0;
            for (uint k = 1; k <= 40; k++)
            {
                var m = Ready(k);
                var (a, b) = (Skaters(m, Side.Home)[0], Skaters(m, Side.Away)[0]);
                Put(a, new Vec2(-2, 3), new Vec2(7.5, 0));
                Put(b, new Vec2(0, 3), Vec2.Zero);
                b.DownTicks = 100;
                for (var t = 0; t < 30; t++) m.Step(new TickInput());
                if (a.DownTicks > 0) tripped++;
                Assert.Equal(a.DownTicks > 0 ? 1 : 0, m.Trips);
            }
            _out.WriteLine($"{tripped} of 40 go over him");
            Assert.InRange(tripped, 4, 32);
        }

        [Fact]
        public void ANetComesOffItsPegsAndTheWhistleGoes()
        {
            var m = Ready();
            var p = Skaters(m, Side.Home).OrderByDescending(x => x.Mass).First();
            var end = m.AttackSign(Side.Home);
            var net = RinkGeometry.Net(end);
            Put(p, net.GoalCentre + net.Facing * 0.9 + new Vec2(0, 0.7), -net.Facing * 10.5);
            for (var t = 0; t < 12 && m.NetsOff == 0; t++) m.Step(new TickInput());
            Assert.Equal(1, m.NetsOff);
            var knocked = m.NetKnocked[end > 0 ? 1 : 0];
            Assert.True(knocked.X * end > 0.3, "it slides back");
            // A snapshot has it too.
            for (var t = 0; t < 40 && m.Phase == MatchPhase.Play; t++) m.Step(new TickInput());
            Assert.Equal(StoppageReason.NetOff, m.Stoppage);
            for (var t = 0; t < 4000 && m.Phase != MatchPhase.Faceoff; t++) m.Step(new TickInput());
            Assert.Equal(0, m.NetKnocked[0].Length + m.NetKnocked[1].Length);
        }

        [Fact]
        public void MenLookWhereTheyreGoing()
        {
            // Two games: men on opposite sides away from the puck run into each other now and then, not all the time.
            var (bumps, falls, minutes) = (0, 0, 0.0);
            foreach (var seed in new uint[] { 5, 6 })
            {
                var s = Fixtures.Setup(Fixtures.Regular);
                s.Seed = seed;
                var m = new Sim.Match(s);
                var ai = new TeamAI(m);
                var i = new TickInput();
                while (!m.IsOver)
                {
                    i.Clear();
                    ai.Produce(m, i);
                    m.Step(i);
                    if (m.Phase != MatchPhase.Play) continue;
                    minutes += CoreInfo.Dt / 60;
                    foreach (var p in m.Players)
                        if (p.OnIce && !p.IsGoalie && p.Knock.Kind == KnockKind.Bump && p.Knock.Ticks == 0 && p.WallHit < Sim.Match.BoardsAt) bumps++;
                    falls += m.Players.Count(p => p.OnIce && p.Knock.Kind >= KnockKind.Fall && p.Knock.Ticks == 0);
                }
            }
            _out.WriteLine($"{bumps / minutes:0.0} men bumped a minute, {falls / minutes:0.00} down");
            Assert.InRange(bumps / minutes, 4, 30);
            Assert.InRange(falls / minutes, 0.05, 0.8);
        }
    }
}
