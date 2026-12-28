using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Match.Tests
{
    /// <summary>Injuries that don't pile up on a person's team, nets that stay on, and the sliders a league sends to its games.</summary>
    public class LeagueSliderTests
    {
        private readonly ITestOutputHelper _out;
        public LeagueSliderTests(ITestOutputHelper output) => _out = output;

        private static Sim.Match Played(IInputSource by, MatchSetup setup, Action<Sim.Match>? each = null)
        {
            var m = new Sim.Match(setup);
            var input = new TickInput();
            while (!m.IsOver)
            {
                input.Clear();
                by.Produce(m, input);
                m.Step(input);
                each?.Invoke(m);
            }
            return m;
        }

        private static MatchSetup Setup(int seconds, Action<Sliders>? set = null, uint k = 0)
        {
            var s = Fixtures.Setup(Fixtures.Regular);
            (s.ControlledSide, s.Rules.PeriodSeconds) = (null, seconds);
            s.Seed += k * 104729;
            set?.Invoke(s.Rules.Sliders);
            return s;
        }

        /// <summary>However often a person's men are put down, his team risks no more than any side does in a simmed game, and it's spread over the game.</summary>
        [Fact]
        public void APersonsTeamIsHurtNoMoreThanASimmedOne()
        {
            double his = 0, theirs = 0;
            for (uint k = 0; k < 3; k++)
            {
                var s = Setup(600, x => x.Hitting = 2, k);
                s.ControlledSide = "home";
                double early = 0;
                byte[]? kept = null;
                var m = Played(new ScriptedPerson(new TeamAI(s), Side.Home, s.Seed), s, m =>
                {
                    if (m.Period > 1 || kept != null || m.PeriodTicks < 300 * CoreInfo.TickRate) return;
                    early = Risk(m, Side.Home);
                    using var to = new MemoryStream();
                    m.WriteSnapshot(new BinaryWriter(to));
                    kept = to.ToArray();
                });
                foreach (var side in new[] { Side.Home, Side.Away }) Assert.InRange(Risk(m, side), 0.05, 0.27);
                Assert.InRange(early, 0, 0.13);
                (his, theirs) = (his + Risk(m, Side.Home), theirs + Risk(m, Side.Away));
                m.ReadSnapshot(new BinaryReader(new MemoryStream(kept!)));
                Assert.Equal(early, Risk(m, Side.Home));
            }
            _out.WriteLine($"his {his / 3:0.000}, theirs {theirs / 3:0.000}");
            Assert.InRange(his / theirs, 0.7, 1.6);
        }

        private static double Risk(Sim.Match m, Side side) => m.HurtRisk.Skip(3 * (int)side).Take(2).Sum();

        /// <summary>The heaviest man, straight into the net at this speed: does it come off?</summary>
        private static bool Off(double speed, double? nets)
        {
            var m = BumpTests.Ready(1, nets);
            var p = m.Players.Where(x => x.OnIce && !x.IsGoalie && x.Side == Side.Home).OrderByDescending(x => x.Mass).First();
            var net = RinkGeometry.Net(m.AttackSign(Side.Home));
            (p.Position, p.Velocity) = (net.GoalCentre + net.Facing * 0.9 + new Vec2(0, 0.7), -net.Facing * speed);
            for (var t = 0; t < 12 && m.NetsOff == 0; t++) m.Step(new TickInput());
            return m.NetsOff > 0;
        }

        [Theory]
        [InlineData(8.5, null, false)] // (it used to)
        [InlineData(10.5, null, true)]
        [InlineData(8.5, 2.0, true)]
        [InlineData(10.5, 0.0, false)]
        public void ANetTakesARealCollision(double speed, double? nets, bool off) => Assert.Equal(off, Off(speed, nets));

        [Fact]
        public void TiredLegsAndDrawsFollowTheirSliders()
        {
            double Energy(double fatigue)
            {
                double sum = 0, n = 0;
                Played(new TeamAI(Setup(120)), Setup(120, x => x.Fatigue = fatigue), m =>
                {
                    foreach (var p in m.Players) if (p.OnIce && !p.IsGoalie) (sum, n) = (sum + p.Energy, n + 1);
                });
                return sum / n;
            }
            var (fresh, usual, spent) = (Energy(0), Energy(1), Energy(2));
            _out.WriteLine($"energy {fresh:0} {usual:0} {spent:0}");
            Assert.Equal(100, fresh, 3);
            Assert.True(spent < usual - 4 && usual < fresh - 4);

            // The best man on draws against the worst.
            int Won(double faceoffs) => Enumerable.Range(1, 60).Count(k =>
            {
                var s = Setup(120, x => x.Faceoffs = faceoffs, (uint)k);
                foreach (var p in s.Home.Players) if (p.Skater != null) p.Skater.Faceoffs = 95;
                foreach (var p in s.Away.Players) if (p.Skater != null) p.Skater.Faceoffs = 35;
                var m = new Sim.Match(s);
                var ai = new TeamAI(m);
                while (m.Players.Sum(p => p.FaceoffsWon) == 0)
                {
                    var i = new TickInput();
                    ai.Produce(m, i);
                    m.Step(i);
                }
                return m.Players.Any(p => p.Side == Side.Home && p.FaceoffsWon > 0);
            });
            var (chance, skill) = (Won(0), Won(3));
            _out.WriteLine($"draws won {chance} and {skill} of 60");
            Assert.InRange(chance, 18, 42);
            Assert.True(skill > chance + 8);
        }

        /// <summary>Every one of them at 1 is the game as it is with none.</summary>
        [Fact]
        public void AtOneNothingChanges()
        {
            string Story(Action<Sliders>? set)
            {
                var s = Setup(120, set);
                var m = Played(new TeamAI(s), s);
                return string.Join(";", m.Events.Select(e => $"{e.T} {e.Type} {e.Player}")) + string.Join(",", m.Players.Select(p => p.Position.X));
            }
            Assert.Equal(Story(null), Story(x => (x.Contact, x.Hitting, x.Skating, x.ShotPower, x.Bounce, x.Glide, x.Nets, x.Blocking, x.PowerPlay, x.Faceoffs, x.Fatigue) = (1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1)));
        }
    }
}
