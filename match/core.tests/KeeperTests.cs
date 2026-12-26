using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>
    /// The owner's list of 23 December: goalies who leave their net only for a puck worth leaving it for, and who are the person's
    /// while they have it; a side that goes after what it dumps in; and the physics he can set himself.
    /// </summary>
    public class KeeperTests
    {
        private const double GL = RinkGeometry.GoalLineX;

        /// <summary>The home side has just put the puck somewhere, everybody is up at the far end, and the away goalie is at home.</summary>
        private static (Sim.Match M, PlayerState Goalie, PlayerState By) Loose(Vec2 at, Vec2 going, Side last = Side.Home)
        {
            var m = Ready();
            var i = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie)) Place(p, new Vec2(-22 + i % 5 * 2, -10 + i++ * 2.0));
            var by = Skater(m, last);
            m.Puck.Carrier = -1;
            m.Puck.LastTouch = by.Index;
            m.Puck.Position = new Vec3(at, 0);
            m.Puck.Velocity = new Vec3(going, 0);
            var g = m.Players[m.Away.Goalie];
            Place(g, new Vec2(GL - 1, 0), Math.PI);
            return (m, g, by);
        }

        /// <summary>Did he leave his net for it?</summary>
        private static bool Leaves(Sim.Match m, PlayerState g, int ticks)
        {
            for (var t = 0; t < ticks && m.Phase == MatchPhase.Play; t++)
            {
                m.Step(new TickInput());
                if (g.GoalieOut) return true;
            }
            return false;
        }

        [Fact]
        public void HeStepsOutToOneDumpedInOnHimAndMovesIt()
        {
            var (m, g, _) = Loose(new Vec2(2, 3), new Vec2(12, -1.2));
            var got = false;
            var far = 0.0;
            for (var t = 0; t < 400 && m.Phase == MatchPhase.Play && !(got && m.Puck.Carrier < 0); t++)
            {
                m.Step(new TickInput());
                if (m.Puck.Carrier == g.Index) got = true;
                far = Math.Max(far, GL - g.Position.X);
            }
            Assert.True(got, "he stops it");
            Assert.True(far > 2, $"out in front of his crease, not on his line ({far:0.0} m)");
            Assert.Equal(MatchPhase.Play, m.Phase); // no whistle: he plays it
            Assert.Equal(g.Index, m.Puck.LastTouch);
        }

        [Fact]
        public void HeStaysHomeForOneCrossingInFrontOfHim()
        {
            var (m, g, _) = Loose(new Vec2(GL - 4, -11), new Vec2(3, 16));
            Assert.False(Leaves(m, g, 60));
        }

        [Fact]
        public void HeLeavesWhatHisOwnMenAreMoving()
        {
            var (m, g, _) = Loose(new Vec2(GL - 5, 9), new Vec2(9, -4), Side.Away);
            Assert.False(Leaves(m, g, 30));
        }

        [Fact]
        public void HeStaysHomeWithAManInFrontOfHisNet()
        {
            var (m, g, _) = Loose(new Vec2(2, 3), new Vec2(12, -1.2));
            Place(Skater(m, Side.Home, 1), new Vec2(GL - 6, 3));
            Assert.False(Leaves(m, g, 90));
        }

        // ------------------------------------------------------------------ a person has him

        /// <summary>The away goalie has it on his stick, and the person on the away side has just been given him.</summary>
        private static (Sim.Match M, PlayerState Goalie, PersonControl Person) Holding(PadState held = default)
        {
            var (m, g, _) = Loose(new Vec2(GL - 1.6, 0), Vec2.Zero);
            for (var t = 0; t < 60 && m.Puck.Carrier != g.Index; t++) m.Step(new TickInput());
            Assert.Equal(g.Index, m.Puck.Carrier);
            var person = new PersonControl(null, Side.Away);
            Tick(m, person, held);
            Assert.Equal(g.Index, person.Controlled);
            return (m, g, person);
        }

        private static void Tick(Sim.Match m, PersonControl person, PadState pad)
        {
            var input = new TickInput();
            person.Choose(m, false);
            person.Produce(m, pad, input);
            m.Step(input);
        }

        [Fact]
        public void ThePersonHasHisGoalieWhileHeHasThePuck()
        {
            var (m, g, person) = Holding();
            var from = g.Position;
            for (var t = 0; t < 60; t++) Tick(m, person, new PadState { Move = new Vec2(-0.7, 0.7) });
            Assert.Equal(g.Index, m.Puck.Carrier);
            Assert.True(Vec2.Distance(g.Position, from) > 2, "he skates where he's told");
            Tick(m, person, new PadState { Move = new Vec2(-1, 0), Shoot = true });
            for (var t = 0; t < 3; t++) Tick(m, person, default);
            Assert.True(m.Puck.Carrier < 0 && m.Puck.Velocity.X < -12, $"shoot fires it out: {m.Puck.Velocity}");
            Assert.NotEqual(g.Index, person.Controlled); // and he has a skater again
            Assert.False(m.Players[person.Controlled].IsGoalie);
        }

        [Fact]
        public void TheRightStickFiresItOutToo()
        {
            var (m, _, person) = Holding();
            Tick(m, person, new PadState { StickMode = true });
            Tick(m, person, new PadState { StickMode = true, Stick = new Vec2(-1, 0.3) });
            Assert.True(m.Puck.Carrier < 0 && m.Puck.Velocity.X < -12, $"{m.Puck.Velocity}");
        }

        [Fact]
        public void HisGoaliePassesToTheManHePointsAt()
        {
            var (m, g, person) = Holding();
            var mate = Skater(m, Side.Away, 1);
            Place(mate, new Vec2(GL - 9, 8));
            var to = (mate.Position - g.Position).Normalized();
            Tick(m, person, new PadState { Pass = true });
            Tick(m, person, new PadState { Move = to });
            Assert.True(m.Puck.Carrier < 0);
            Assert.True(Vec2.Dot(m.Puck.Velocity.XY.Normalized(), to) > 0.95);
            Tick(m, person, default);
            Assert.Equal(mate.Index, person.Controlled); // his pass is that man's, and so is he
        }

        [Fact]
        public void HisGoalieCoversItWhenHeAsks()
        {
            var (m, _, person) = Holding();
            for (var t = 0; t < 12 && m.Phase == MatchPhase.Play; t++) Tick(m, person, new PadState { Protect = true });
            Assert.Equal(MatchPhase.Stoppage, m.Phase);
        }

        [Fact]
        public void WhatHeWasHoldingAsAnotherManDoesNothing()
        {
            var (m, g, person) = Holding(new PadState { Pass = true, Poke = true });
            for (var t = 0; t < 10; t++) Tick(m, person, new PadState { Pass = true, Poke = true });
            for (var t = 0; t < 5; t++) Tick(m, person, default);
            Assert.Equal(g.Index, m.Puck.Carrier);
            Assert.Equal(MatchPhase.Play, m.Phase);
        }

        /// <summary>He was skating somebody else when his goalie got it: that stick doesn't take the goalie out of his net.</summary>
        [Fact]
        public void TheStickHeWasHoldingDoesNotSkateHisGoalieOut()
        {
            var way = new Vec2(-1, 0);
            var (m, g, person) = Holding(new PadState { Move = way });
            var from = g.Position;
            for (var t = 0; t < 60; t++) Tick(m, person, new PadState { Move = way });
            Assert.Equal(g.Index, m.Puck.Carrier);
            Assert.True(Vec2.Distance(g.Position, from) < 0.5, $"he went {Vec2.Distance(g.Position, from):0.0} m");
            // Another way, or let go and pushed again, and he goes.
            for (var t = 0; t < 40; t++) Tick(m, person, new PadState { Move = new Vec2(-0.5, 0.85) });
            Assert.True(Vec2.Distance(g.Position, from) > 1.2, "he skates once he's told to");
        }

        [Fact]
        public void HeDoesNotHoldItForEver()
        {
            var (m, g, person) = Holding();
            for (var t = 0; t < Sim.Match.KeeperTicks + 90 && m.Phase == MatchPhase.Play && m.Puck.Carrier == g.Index; t++) Tick(m, person, default);
            Assert.True(m.Phase != MatchPhase.Play || m.Puck.Carrier != g.Index);
        }

        // ------------------------------------------------------------------ after a dump-in

        [Fact]
        public void TheSideThatPutsItInGoesAfterIt()
        {
            var (m, _, by) = Loose(new Vec2(6, 6), new Vec2(16, 3));
            var i = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home)) Place(p, new Vec2(1 - i, -8 + 4 * i++));
            m.Home.Setup.Tactics.Forecheck = "trap"; // even a side that sits back
            var ai = new TeamAI(m);
            var hard = 0;
            var best = double.MinValue;
            for (var t = 0; t < 150 && m.Phase == MatchPhase.Play; t++)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                if (m.Puck.Carrier >= 0) break;
                if (t == 20) Assert.True(ai.AfterIt(m, Side.Home));
                Assert.False(ai.AfterIt(m, Side.Away));
                if (m.Players.Any(p => p.OnIce && p.Side == Side.Home && ai.IsChasing(p.Index) && Sim.Match.Hustling(p))) hard++;
                best = Math.Max(best, m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home).Max(p => p.Position.X));
            }
            Assert.True(hard > 40, $"flat out for {hard} ticks");
            Assert.True(best > RinkGeometry.BlueLineX + 6, $"in deep after it: {best:0.0}");
        }

        // ------------------------------------------------------------------ the physics he sets

        private static Sim.Match With(Action<Sliders> set) => Ready(s => set(s.Rules.Sliders));

        [Fact]
        public void EachSliderDoesItsOwnThing()
        {
            double Slide(Sim.Match m)
            {
                var (pos, vel, inNet) = (new Vec3(-20, 0, 0), new Vec3(6, 0, 0), false);
                for (var t = 0; t < 180; t++) PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt, m.Feel);
                return pos.X;
            }
            double Off(Sim.Match m)
            {
                var (pos, vel, inNet) = (new Vec3(0, RinkGeometry.HalfWidth - 0.5, 0), new Vec3(0, 15, 0), false);
                for (var t = 0; t < 6; t++) PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt, m.Feel);
                return -vel.Y;
            }
            var usual = Ready();
            Assert.True(Slide(With(s => s.Glide = 2)) > Slide(usual) + 1);
            Assert.True(Slide(With(s => s.Glide = 0.25)) < Slide(usual) - 1);
            Assert.True(Off(With(s => s.Bounce = 2)) > 1.8 * Off(usual));
            Assert.True(Off(With(s => s.Bounce = 0)) < 0.1);
            var man = Skater(usual, Side.Home);
            var slap = ActionSpec.Of(ActionKind.SlapShot);
            Assert.Equal(1.5 * usual.ShotSpeed(man, slap), With(s => s.ShotPower = 1.5).ShotSpeed(man, slap), 9);
            Assert.Equal(1.2 * usual.SpeedScale(man), With(s => s.Skating = 1.2).SpeedScale(man), 9);
            Assert.Equal(2, With(s => s.Hitting = 7).Hitting); // 2 is the most
        }

        [Fact]
        public void HittingHarderPutsMoreMenDown()
        {
            int Down(double hitting) => Enumerable.Range(1, 24).Count(k =>
            {
                var m = Ready(s => (s.Seed, s.Rules.Sliders.Hitting) = ((uint)k, hitting));
                var (h, t) = (Skater(m, Side.Home), Skater(m, Side.Away));
                Place(t, Vec2.Zero, Math.PI / 2);
                Place(h, new Vec2(-1.1, 0));
                h.Velocity = new Vec2(6, 0);
                (h.Action, h.ActionPhase, h.ActionTicks, h.ActionLanded, h.ActionAim) = (ActionKind.BodyCheck, ActionPhase.Release, 0, false, new Vec2(1, 0));
                for (var i = 0; i < 10; i++) m.Step(new TickInput());
                return t.DownTicks > 0;
            });
            var (none, usual, most) = (Down(0), Down(1), Down(2));
            Assert.Equal(0, none);
            Assert.True(most > usual && most > 18, $"{none}, {usual}, {most}");
        }

        [Fact]
        public void SetToNormalOrLeftOutIsTheSameGame()
        {
            ulong Play(double? v)
            {
                var s = Fixtures.Setup(Fixtures.Regular);
                s.Rules.PeriodSeconds = 40;
                var x = s.Rules.Sliders;
                (x.Hitting, x.Skating, x.ShotPower, x.Bounce, x.Glide) = (v, v, v, v, v);
                var back = ContractJson.ReadSetup(ContractJson.Write(s));
                Assert.Equal(v, back.Rules.Sliders.Glide);
                return MatchRunner.Play(back, new IInputSource[] { new TeamAI(back) }).FinalHash;
            }
            Assert.Equal(Play(null), Play(1));
        }

        /// <summary>A person's hit a little off line still goes into the man he meant.</summary>
        [Fact]
        public void APersonsHitLinesUpWithTheMan()
        {
            bool Hits(IntentButtons how)
            {
                var m = Ready();
                var (h, t) = (Skater(m, Side.Home), Skater(m, Side.Away));
                foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p != h && p != t)) Place(p, new Vec2(-20, p.Index % 10 - 5));
                Place(h, new Vec2(0, 0));
                Place(t, new Vec2(2.2, 1.05), Math.PI / 2);
                h.Velocity = new Vec2(6, 0);
                for (var i = 0; i < 40 && h.Hits == 0; i++)
                {
                    var input = new TickInput();
                    input.SetIntent(h.Index, SkaterIntent.Skate(new Vec2(1, 0), 1, how).WithAction(ActionKind.BodyCheck, new Vec2(1, 0)));
                    m.Step(input);
                }
                return h.Hits > 0;
            }
            Assert.True(Hits(IntentButtons.Direct));
            Assert.False(Hits(IntentButtons.None));
        }
    }
}
