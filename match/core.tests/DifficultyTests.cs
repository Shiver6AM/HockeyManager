using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using Xunit.Abstractions;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 12: difficulty changes how the other team thinks, and teammates support a person.</summary>
    public class DifficultyTests
    {
        private readonly ITestOutputHelper _out;
        public DifficultyTests(ITestOutputHelper output) => _out = output;

        private static MatchSetup Setup(string level, uint k = 0, string fixture = "game-243")
        {
            var s = Fixtures.Setup(fixture);
            s.Seed += k * 104729;
            s.ControlledSide = "home";
            s.Difficulty = level;
            return s;
        }

        /// <summary>
        /// A person who only skates about with the puck, never passing or shooting: he once had it for 1,050 of
        /// a game's 1,200 seconds, and the other team had no shots. A league's game mustn't be won like that.
        /// </summary>
        [Theory]
        [InlineData("pro", 54)] // round in a small square
        [InlineData("pro", 1500)] // up and down the rink and into the corners
        [InlineData("superstar", 1500)]
        public void NobodyKeepsThePuckAllNight(string level, int turnEvery)
        {
            var ways = new[] { new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, -1), new Vec2(-1, 0) };
            double his = 0, longest = 0, all = 0;
            var against = 0;
            for (uint k = 0; k < 3; k++)
            {
                var setup = Setup(level, k);
                setup.Rules.PeriodSeconds = 300;
                var m = new Sim.Match(setup);
                var ai = new TeamAI(m);
                var person = new PersonControl(ai, Side.Home);
                var run = 0.0;
                while (!m.IsOver)
                {
                    person.Choose(m, false);
                    var input = new TickInput();
                    person.Produce(m, person.Controlled >= 0 ? new PadState { Move = ways[m.Tick / turnEvery % 4] } : default, input);
                    m.Step(input);
                    if (m.Phase != MatchPhase.Play) { run = 0; continue; }
                    all += CoreInfo.Dt;
                    var c = m.Puck.Carrier;
                    if (c < 0) continue;
                    if (m.Players[c].Side == Side.Away) { run = 0; continue; }
                    his += CoreInfo.Dt;
                    run += CoreInfo.Dt;
                    longest = Math.Max(longest, run);
                }
                against += m.Away.Shots;
            }
            _out.WriteLine($"{level} {turnEvery}: he has it {his / all:P0} of the time, {longest:0} s at the longest, {against} shots against in 3 games");
            Assert.True(his / all < 0.78, $"{his / all:P0}");
            Assert.True(longest < 75, $"{longest:0} s");
            Assert.True(against >= 9, $"{against} shots");
        }

        [Fact]
        public void OnlyTheTeamAgainstAPersonPlaysAtTheLevel()
        {
            var s = Setup("superstar");
            Assert.Same(Difficulty.Pro, Difficulty.For(s, Side.Home)); // his teammates
            Assert.Same(Difficulty.Superstar, Difficulty.For(s, Side.Away));
            s.ControlledSide = "away";
            Assert.Same(Difficulty.Superstar, Difficulty.For(s, Side.Home));
            s.ControlledSide = null; // nobody playing: the calibrated game, whatever the setup says
            Assert.Same(Difficulty.Pro, Difficulty.For(s, Side.Home));
            Assert.Same(Difficulty.Pro, Difficulty.For(s, Side.Away));
            Assert.Throws<ArgumentException>(() => Difficulty.Named("legend"));
        }

        [Fact]
        public void ALevelNeverChangesWhatPlayersCanDo()
        {
            var rookie = new Sim.Match(Setup("rookie"));
            var star = new Sim.Match(Setup("superstar"));
            for (var i = 0; i < rookie.Players.Count; i++)
            {
                var (a, b) = (rookie.Players[i], star.Players[i]);
                Assert.Equal(a.Skating.TopSpeed, b.Skating.TopSpeed);
                Assert.Equal(a.Skating.Braking, b.Skating.Braking);
                Assert.Equal(a.Reach, b.Reach);
            }
            // The same shot on the same goalie in the same place has the same chance.
            double Chance(Sim.Match m)
            {
                var p = Skater(m, Side.Home);
                Place(p, new Vec2(m.AttackSign(Side.Home) * 20, 3));
                return m.Chance(p, m.Players[m.Away.Goalie], p.Position, 38);
            }
            Assert.Equal(Chance(rookie), Chance(star));
            // What changes is how far ahead of a pass he plays.
            Assert.True(rookie.Anticipation(rookie.Players[rookie.Away.Goalie]) < star.Anticipation(star.Players[star.Away.Goalie]));
            Assert.Equal(rookie.Anticipation(rookie.Players[rookie.Home.Goalie]), star.Anticipation(star.Players[star.Home.Goalie]));
        }

        [Fact]
        public void HoldingThePuckTooLongBringsASecondMan()
        {
            // How near the carrier the strong-side forward is sent, once he's had it three seconds.
            double Second(string level)
            {
                var m = Ready(s => { s.ControlledSide = "home"; s.Difficulty = level; });
                var ai = new TeamAI(m);
                var me = Skater(m, Side.Home);
                var sign = m.AttackSign(Side.Home);
                ai.SetHuman(Side.Home, me.Index);
                Place(me, new Vec2(sign * 16, 8));
                var k = 0;
                foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p != me)) Place(p, new Vec2(sign * (9 + 1.7 * (k / 2)), (k++ % 2 == 0 ? 1 : -1) * 4));
                Give(m, me);
                m.Puck.CarryTicks = 3 * CoreInfo.TickRate;
                var nearest = double.MaxValue;
                for (var t = 0; t < 12; t++)
                {
                    ai.Produce(m, new TickInput());
                    foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Away && ai.RoleOf(p.Index, Side.Away) == Role.Contain))
                        nearest = Math.Min(nearest, Vec2.Distance(ai.TargetOf(p.Index), me.Position));
                }
                return nearest;
            }
            Assert.True(Second("superstar") < 2.6, $"superstar {Second("superstar"):0.0} m");
            Assert.True(Second("pro") > 3.4, $"pro {Second("pro"):0.0} m");
            Assert.True(Second("rookie") > 3.4, $"rookie {Second("rookie"):0.0} m");
        }

        [Fact]
        public void WhenYourManIsCalledOffYouMoveToTheNext()
        {
            var m = Ready();
            var me = Skater(m, Side.Home);
            var mates = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me).ToList();
            m.Puck.Carrier = -1;
            Assert.Equal(me.Index, PlayerSwitch.Pick(m, Side.Home, me.Index, false));
            me.Changing = true;
            var next = PlayerSwitch.Pick(m, Side.Home, me.Index, false);
            Assert.Contains(m.Players[next], mates);
            Assert.Equal(next, mates.OrderBy(p => Vec2.Distance(p.Position, m.Puck.Position.XY)).First().Index);
            Give(m, mates[2]);
            Assert.Equal(mates[2].Index, PlayerSwitch.Pick(m, Side.Home, next, false));
        }

        [Fact]
        public void AGameWithAPersonInItReplaysExactly()
        {
            var setup = Setup("superstar");
            setup.Rules.PeriodSeconds = 180;
            var person = new ScriptedPerson(new TeamAI(setup), Side.Home, setup.Seed);
            using var ms = new MemoryStream();
            var played = MatchRunner.Play(setup, new IInputSource[] { person }, ms);
            Assert.Equal("superstar", played.Result.Difficulty);
            ms.Position = 0;
            var again = MatchRunner.Replay(ms);
            Assert.Equal(played.FinalHash, again.FinalHash);
        }

        /// <summary>
        /// Stage 12's exit check, and the stat-inflation and teammates-ignoring-you checks: a scripted
        /// person plays each level. He should beat rookies and lose, but not be run over, from pro up, with
        /// believable box scores. Pro, all-star and superstar are too close together for him to tell
        /// apart in this few games (`match-harness person` plays more), so their order isn't checked.
        /// </summary>
        [Fact]
        public void APersonBeatsRookiesAndHasAGameFromProUp()
        {
            const int N = 60;
            var margin = new double[Difficulty.All.Length];
            for (var d = 0; d < margin.Length; d++)
            {
                var level = Difficulty.All[d].Name;
                var games = new (Sim.Match M, ScriptedPerson P)[N];
                System.Threading.Tasks.Parallel.For(0, N, k =>
                {
                    var setup = Setup(level, (uint)k, new[] { "game-243", "game-244", "game-101001" }[k % 3]);
                    var person = new ScriptedPerson(new TeamAI(setup), Side.Home, setup.Seed);
                    games[k] = (MatchRunner.Play(setup, new IInputSource[] { person }).Match, person);
                });
                double Mean(Func<Sim.Match, double> f) => games.Average(g => f(g.M));
                var (gf, ga, sf, sa) = (Mean(m => m.Home.Score), Mean(m => m.Away.Score), Mean(m => m.Home.Shots), Mean(m => m.Away.Shots));
                margin[d] = gf - ga;
                double looks = games.Sum(g => g.P.Looks);
                var open = games.Sum(g => g.P.OpenMates) / looks;
                var nobody = games.Sum(g => g.P.LooksWithNobody) / looks;
                var theirs = games.Sum(g => g.P.AiOpenMates) / (double)games.Sum(g => g.P.AiLooks);
                _out.WriteLine($"{level,-10} {gf:0.00}-{ga:0.00} goals, {sf:0.0}-{sa:0.0} shots, open mates {open:0.00} (AI carriers {theirs:0.00}), nobody {nobody:P0}");
                // Since 0.22.0 a goalie has to be in the way of a puck to stop it, and this person walks in and shoots from in close:
                // 13% over 60 games, about what the NHL scores on from there.
                // Rookie is there to be stomped (the owner, 2026-12-22): how many he scores on it, and how, isn't held to anything.
                var easy = d == 0;
                if (!easy) Assert.InRange(gf / sf, 0.05, 0.16);
                // He gives up few but good chances: 12.5 to 16% over 60 games a level.
                // 60 games are about 1,000 shots, so one standard error is 1.2 points.
                if (!easy) Assert.InRange(ga / sa, 0.05, 0.18);
                Assert.True(easy || gf < 6.5, $"{level}: {gf:0.0} goals a game is stat inflation");
                Assert.True(easy || ga < 7.5, $"{level}: {ga:0.0} against");
                Assert.True(open > 1.8 && open > 0.8 * theirs, $"{level}: {open:0.00} teammates open, AI carriers get {theirs:0.00}");
                Assert.True(nobody < 0.12, $"{level}: nobody open {nobody:P0} of the time");
            }
            Assert.True(margin[0] > 0.8, $"he should beat rookies: {margin[0]:0.00}");
            // He has the edge in skating up to pro; from all-star up they cut as sharply as he does. Since 0.17.0 defenders go
            // at the puck: over 160 games he beats rookies by 2.7 and pros by 0.4 (58% of games; it was 2.6 and 76%).
            Assert.InRange(margin[1], 0.0, 3.6);
            for (var d = 2; d < margin.Length; d++)
            {
                Assert.True(margin[1] > margin[d] + 0.7, $"{Difficulty.All[d].Name} is clearly harder than pro: {margin[d]:0.00} against {margin[1]:0.00}");
                Assert.InRange(margin[d], -2.5, 1.6);
            }
        }
    }
}
