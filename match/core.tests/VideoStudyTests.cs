using System;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using Xunit.Abstractions;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 15.13: goalies who play the post and can be beaten, skating all out, and handling and shooting the way the video study has it.</summary>
    public class VideoStudyTests
    {
        private const double GL = RinkGeometry.GoalLineX;
        private readonly ITestOutputHelper _out;
        public VideoStudyTests(ITestOutputHelper output) => _out = output;

        [Fact]
        public void WithThePuckBehindTheNetTheGoalieStaysSquareToTheIceAndChangesPosts()
        {
            var m = Ready();
            var g = m.Players[m.Away.Goalie];
            g.Position = new Vec2(GL - 1, 0);
            g.Facing = Math.PI;
            var man = Skater(m, Side.Home);
            var sides = new bool[2];
            double worst = 1;
            for (var t = 0; t < 360; t++)
            {
                // Somebody walks it from one side of the net to the other, a metre and a half behind it.
                Place(man, new Vec2(GL + 1.5, 2.2 * Math.Cos(t / 360.0 * Math.PI)), -Math.PI / 2);
                Give(m, man);
                m.Step(new TickInput());
                if (t < 60) continue;
                worst = Math.Min(worst, Vec2.Dot(Vec2.FromAngle(g.Facing), new Vec2(-1, 0)));
                sides[g.Position.Y > 0 ? 1 : 0] = true;
                Assert.True(g.Position.X < GL + 0.1, $"he's in front of his line, not in the net: {g.Position}");
            }
            _out.WriteLine($"faces out by {worst:0.00} at the least");
            Assert.True(worst > 0.35, $"he turned his back on the ice: {worst:0.00}");
            Assert.True(sides[0] && sides[1], "he goes from one post to the other with it");
        }

        [Fact]
        public void AGoalieIsNeverCarriedAcrossHisCreaseInOneTick()
        {
            var setup = Fixtures.Setup("game-243");
            setup.Rules.PeriodSeconds = 200;
            var m = new Sim.Match(setup);
            var ai = new TeamAI(setup);
            var input = new TickInput();
            var was = new Vec2[2];
            var fresh = true;
            int down = 0, off = 0, ticks = 0;
            double fastest = 0;
            while (!m.IsOver && !m.InShootout)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
                var goalies = new[] { m.Players[m.Home.Goalie], m.Players[m.Away.Goalie] };
                for (var k = 0; k < 2; k++)
                {
                    var g = goalies[k];
                    if (m.Phase == MatchPhase.Play && g.OnIce && !g.GoalieOut)
                    {
                        ticks++;
                        if (!fresh) fastest = Math.Max(fastest, Vec2.Distance(was[k], g.Position) * CoreInfo.TickRate);
                        if (g.Keeper.Down > 0.9) down++;
                        if (Vec2.Distance(g.Position, m.GoalieSpot(g, m.Puck.Position.XY)) > 0.45) off++;
                    }
                    was[k] = g.Position;
                }
                fresh = m.Phase != MatchPhase.Play;
            }
            _out.WriteLine($"fastest {fastest:0.0} m/s; down {down / (double)ticks:P1} and out of position {off / (double)ticks:P1} of the time");
            Assert.True(fastest < 9, $"{fastest:0.0} m/s");
            Assert.True(off > 0, "he's never out of position");
        }

        [Fact]
        public void AStretchedOutGoalieHasToGatherHimselfBeforeHeCanPush()
        {
            var m = Ready();
            var g = m.Players[m.Away.Goalie];
            g.Position = new Vec2(GL - 1, 0);
            g.Facing = Math.PI;
            var held = 0;
            // Along the ice to the far corner: he has to kick a leg out for it.
            m.Puck.Carrier = -1;
            m.Puck.Position = new Vec3(new Vec2(GL - 9, 0), 0);
            for (var t = 0; t < 20; t++) m.Step(new TickInput());
            m.Puck.Position = new Vec3(new Vec2(GL - 9, 0), 0);
            m.Puck.Velocity = new Vec3((new Vec2(GL, 0.8) - new Vec2(GL - 9, 0)).Normalized() * 24, 0);
            for (var t = 0; t < 120; t++)
            {
                m.Step(new TickInput());
                if (g.Keeper.Sprawl > 0 || g.Keeper.Recover > 0) held++;
            }
            _out.WriteLine($"{held} ticks before he's ready for another");
            Assert.True(held > 12, $"{held} ticks");
        }

        [Fact]
        public void AllOutIsFasterAndCostsHim()
        {
            (double Speed, double Energy) Lap(IntentButtons how)
            {
                var m = Ready();
                var p = Skater(m, Side.Home);
                Place(p, new Vec2(-22, 8));
                p.Energy = 100;
                double top = 0;
                for (var t = 0; t < 240; t++)
                {
                    var input = new TickInput();
                    if (p.Position.X > 20) p.Position = new Vec2(-22, 8);
                    input.SetIntent(p.Index, SkaterIntent.Skate(new Vec2(1, 0), 1, how));
                    m.Step(input);
                    top = Math.Max(top, p.Velocity.Length);
                }
                return (top, p.Energy);
            }
            var easy = Lap(IntentButtons.None);
            var hard = Lap(IntentButtons.Hustle);
            _out.WriteLine($"ordinary {easy.Speed:0.0} m/s, energy {easy.Energy:0.0}; all out {hard.Speed:0.0} m/s, energy {hard.Energy:0.0}");
            Assert.InRange(easy.Speed / hard.Speed, 0.78, 0.90);
            Assert.True(hard.Energy < easy.Energy - 1, "it costs him");
        }

        [Fact]
        public void OneClickOfTheStickLastsUntilItIsEased()
        {
            var pad = new PadLayout();
            Assert.False(pad.Hustles(false, 1));
            Assert.True(pad.Hustles(true, 1));
            Assert.True(pad.Hustles(false, 0.9));
            Assert.False(pad.Hustles(false, 0.3));
            Assert.False(pad.Hustles(false, 1));
        }

        [Fact]
        public void AStandingWristShotStartsBehindAndOneInStrideDoesNot()
        {
            double Back(double speed)
            {
                var m = Ready();
                var p = Skater(m, Side.Home);
                Place(p, new Vec2(0, 0));
                p.Velocity = new Vec2(speed, 0);
                Give(m, p);
                for (var t = 0; t < 8; t++) m.Step(Move(p, speed));
                double Ahead() => Vec2.Dot(p.Blade - p.Position, Vec2.FromAngle(p.Facing));
                var (start, least) = (Ahead(), 9.0);
                for (var t = 0; t < 14; t++)
                {
                    var input = new TickInput();
                    input.SetIntent(p.Index, SkaterIntent.Skate(new Vec2(speed > 0 ? 1 : 0, 0), 1).WithAction(ActionKind.WristShot, new Vec2(1, 0)));
                    m.Step(input);
                    least = Math.Min(least, Ahead());
                }
                Assert.True(m.Puck.Carrier != p.Index && m.Puck.Velocity.Length > 20, $"at {speed} m/s it never left his stick");
                return start - least;
            }
            static TickInput Move(PlayerState p, double speed)
            {
                var input = new TickInput();
                input.SetIntent(p.Index, SkaterIntent.Skate(new Vec2(speed > 0 ? 1 : 0, 0), 1));
                return input;
            }
            var (standing, stride) = (Back(0), Back(7));
            _out.WriteLine($"drawn back {standing:0.00} m standing, {stride:0.00} m in stride");
            Assert.True(standing > 0.25, $"{standing:0.00}");
            Assert.True(stride < 0.5 * standing, $"{stride:0.00}");
        }

        [Fact]
        public void AStickGoesUpForAOneTimerBeforeItIsSwung()
        {
            int swings = 0, ready = 0;
            for (uint k = 0; k < 4; k++)
            {
                var setup = Fixtures.Setup("game-244");
                setup.Seed += k * 977;
                var m = new Sim.Match(setup);
                var ai = new TeamAI(setup);
                var input = new TickInput();
                var up = new int[m.Players.Count];
                while (!m.IsOver && !m.InShootout)
                {
                    input.Clear();
                    ai.Produce(m, input);
                    m.Step(input);
                    foreach (var p in m.Players)
                    {
                        if (p.Intent.Has(IntentButtons.Cocked)) up[p.Index] = m.Tick;
                        if (p.Action != ActionKind.OneTimer || p.ActionPhase != ActionPhase.Windup || p.ActionTicks != 1) continue;
                        swings++;
                        if (up[p.Index] > 0 && m.Tick - up[p.Index] < 12) ready++;
                    }
                }
            }
            _out.WriteLine($"{ready} of {swings} one-timers had the stick up first");
            Assert.True(swings > 4 && ready > 0.4 * swings, $"{ready} of {swings}");
        }
    }
}
