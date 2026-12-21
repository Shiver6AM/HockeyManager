using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    public class HungarianTests
    {
        [Fact]
        public void FindsTheCheapestAssignment()
        {
            var cost = new double[,] { { 4, 1, 3 }, { 2, 0, 5 }, { 3, 2, 2 } };
            Assert.Equal(new[] { 1, 0, 2 }, Hungarian.Assign(cost));
            var wide = new double[,] { { 9, 1, 9, 9 }, { 1, 9, 9, 9 } };
            Assert.Equal(new[] { 1, 0 }, Hungarian.Assign(wide));
        }

        [Fact]
        public void MatchesBruteForceOnRandomCosts()
        {
            var rng = new Rng(7);
            for (var trial = 0; trial < 200; trial++)
            {
                var n = rng.Int(1, 6);
                var c = new double[n, n];
                for (var i = 0; i < n; i++) for (var j = 0; j < n; j++) c[i, j] = rng.Range(0, 10);
                var got = Hungarian.Assign(c);
                Assert.Equal(n, got.Distinct().Count());
                var total = Enumerable.Range(0, n).Sum(i => c[i, got[i]]);
                Assert.True(Math.Abs(total - Best(c, n, 0, new bool[n])) < 1e-9);
            }
        }

        private static double Best(double[,] c, int n, int row, bool[] used)
        {
            if (row == n) return 0;
            var best = double.MaxValue;
            for (var j = 0; j < n; j++)
            {
                if (used[j]) continue;
                used[j] = true;
                best = Math.Min(best, c[row, j] + Best(c, n, row + 1, used));
                used[j] = false;
            }
            return best;
        }
    }

    public class TeamAiTests
    {
        private readonly ITestOutputHelper _out;
        public TeamAiTests(ITestOutputHelper output) => _out = output;

        /// <summary>Run the AI for both teams, checking as it goes.</summary>
        internal static AiChecks Run(Sim.Match m, TeamAI ai, int ticks, Action<int>? each = null)
        {
            var checks = new AiChecks();
            for (var t = 0; t < ticks && !m.IsOver; t++)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                checks.Observe(m, ai);
                each?.Invoke(t);
            }
            return checks;
        }

        [Theory]
        [InlineData("game-243")]
        [InlineData("game-244")]
        [InlineData("game-101001")]
        public void AFullGameOfAiHockeyPassesTheFailureChecks(string fixture)
        {
            var m = new Sim.Match(Fixtures.Setup(fixture));
            var ai = new TeamAI(m);
            var checks = Run(m, ai, 3 * 20 * 60 * CoreInfo.TickRate + 20 * 60 * 2);
            _out.WriteLine(checks.ToString());
            AssertHealthy(checks);
        }

        internal static void AssertHealthy(AiChecks c)
        {
            Assert.True(c.SwarmShare < 0.03, $"swarming: {c}");
            Assert.True(c.DoubleChaseShare < 0.01, $"double-chasing: {c}");
            Assert.True(c.MeanNearestMate > 5.0, $"bunched up: {c}");
            Assert.True(c.RoleFlipsPerMinute < 1.0, $"role flips: {c}");
            Assert.True(c.DithersPerMinute < 1.0, $"dithering: {c}");
        }
    }
}

namespace HockeyGM.Match.Tests
{
    /// <summary>
    /// Stage 5's exit: staged starts for the breakout, the neutral-zone regroup, the forecheck and
    /// defensive-zone coverage. Each must pick the right situations, fill every role once, keep its
    /// shape, and pass the swarming, double-chase and jitter checks.
    /// </summary>
    public class AiScenarioTests
    {
        private readonly ITestOutputHelper _out;
        public AiScenarioTests(ITestOutputHelper output) => _out = output;

        private const double GL = RinkGeometry.GoalLineX;
        private const double BL = RinkGeometry.BlueLineX;

        /// <summary>
        /// Home attacks +x (period 1). Places each team's three forwards and two D at (x, y) spots
        /// and gives the puck to one of them ("F0".."F2", "D0", "D1", prefixed H or A).
        /// </summary>
        private static (Sim.Match m, Dictionary<string, PlayerState> who) Stage(
            (double x, double y)[] homeF, (double x, double y)[] homeD,
            (double x, double y)[] awayF, (double x, double y)[] awayD, string carrier)
        {
            var m = Ready();
            var who = new Dictionary<string, PlayerState>();
            foreach (var (side, tag, fs, ds) in new[] { (Side.Home, "H", homeF, homeD), (Side.Away, "A", awayF, awayD) })
            {
                var skaters = m.OnIce(side).Where(p => !p.IsGoalie).ToList();
                var f = skaters.Where(p => p.Setup.Pos != "D").ToList();
                var d = skaters.Where(p => p.Setup.Pos == "D").ToList();
                for (var i = 0; i < f.Count; i++) { Place(f[i], new Vec2(fs[i].x, fs[i].y), side == Side.Home ? 0 : Math.PI); who[tag + "F" + i] = f[i]; }
                for (var i = 0; i < d.Count; i++) { Place(d[i], new Vec2(ds[i].x, ds[i].y), side == Side.Home ? 0 : Math.PI); who[tag + "D" + i] = d[i]; }
            }
            Give(m, who[carrier]);
            return (m, who);
        }

        private AiChecks Play(Sim.Match m, TeamAI ai, int ticks, Action? each = null)
        {
            var c = new AiChecks();
            for (var t = 0; t < ticks; t++)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                c.Observe(m, ai);
                each?.Invoke();
            }
            _out.WriteLine(c.ToString());
            return c;
        }

        private static void AssertRolesFilledOnce(Sim.Match m, TeamAI ai, Side side)
        {
            var roles = m.OnIce(side).Where(p => !p.IsGoalie).Select(p => ai.RoleOf(p.Index, side)).ToList();
            Assert.DoesNotContain(Role.None, roles);
            Assert.Equal(roles.Count, roles.Distinct().Count());
            Assert.True(roles.Count(Roles.Chases) <= 1, string.Join(",", roles));
        }

        private static void AssertClean(AiChecks c)
        {
            Assert.True(c.SwarmShare < 0.02, $"swarming: {c}");
            Assert.Equal(0, c.DoubleChaseTicks);
            Assert.Equal(0, c.RoleFlips);
            Assert.Equal(0, c.Dithers);
        }

        [Fact]
        public void Breakout()
        {
            // Home D has the puck behind his own net; away forechecks with one forward deep.
            var (m, who) = Stage(
                new[] { (-20.0, 8.0), (-18.0, -6.0), (-12.0, 2.0) }, new[] { (-GL - 1.5, 0.5), (-22.0, -4.0) },
                new[] { (-15.0, 5.0), (-6.0, -4.0), (2.0, 0.0) }, new[] { (8.0, 6.0), (10.0, -6.0) }, "HD0");
            var ai = new TeamAI(m);
            var carrier = who["HD0"];
            var c = Play(m, ai, 30);
            Assert.Equal(Situation.Breakout, ai.Brain(Side.Home).Situation);
            Assert.Equal(Situation.Forecheck, ai.Brain(Side.Away).Situation);
            AssertRolesFilledOnce(m, ai, Side.Home);
            AssertRolesFilledOnce(m, ai, Side.Away);
            Assert.Equal(Role.Carrier, ai.RoleOf(carrier.Index, Side.Home));
            c = Play(m, ai, 150);
            AssertClean(c);
            if (m.Puck.Carrier == carrier.Index) Assert.True(carrier.Position.X > -GL + 4, $"the carrier skates it up ice: {carrier.Position}");
            // A forward gives an outlet on the strong-side wall, and someone stays back.
            var home = m.OnIce(Side.Home).Where(p => !p.IsGoalie).ToList();
            Assert.Contains(home, p => p != carrier && p.Position.X > -BL - 8);
            Assert.Contains(home, p => p.Position.X < -GL + 9);
        }

        [Fact]
        public void NeutralZoneRegroup()
        {
            // Home D carries through the neutral zone; nobody may go offside ahead of him.
            var (m, who) = Stage(
                new[] { (2.0, 9.0), (3.0, -8.0), (-1.0, 1.0) }, new[] { (-4.0, 3.0), (-10.0, -4.0) },
                new[] { (12.0, 5.0), (10.0, -5.0), (5.0, 0.0) }, new[] { (18.0, 6.0), (18.0, -6.0) }, "HD0");
            var ai = new TeamAI(m);
            Play(m, ai, 15);
            Assert.Equal(Situation.Regroup, ai.Brain(Side.Home).Situation);
            Assert.Equal(Situation.NeutralDefence, ai.Brain(Side.Away).Situation);
            var offside = 0;
            var c = Play(m, ai, 180, () =>
            {
                if (m.Puck.Position.X < BL)
                    offside += m.OnIce(Side.Home).Count(p => !p.IsGoalie && p.Index != m.Puck.Carrier && p.Position.X > BL + 1.5);
            });
            AssertRolesFilledOnce(m, ai, Side.Home);
            AssertClean(c);
            Assert.Equal(0, offside);
            // Width: home has a skater on each side of the ice.
            var ys = m.OnIce(Side.Home).Where(p => !p.IsGoalie).Select(p => p.Position.Y).ToList();
            Assert.True(ys.Max() > 4 && ys.Min() < -4, string.Join(", ", ys.Select(y => y.ToString("0.0"))));
        }

        [Fact]
        public void Forecheck()
        {
            // Away has the puck in its own corner (the +x end, which home attacks).
            var (m, who) = Stage(
                new[] { (14.0, 6.0), (12.0, -6.0), (6.0, 0.0) }, new[] { (0.0, 6.0), (-2.0, -5.0) },
                new[] { (GL + 1.5, 8.0), (20.0, -4.0), (16.0, 2.0) }, new[] { (22.0, -6.0), (18.0, 6.0) }, "AF0");
            var ai = new TeamAI(m);
            var carrier = who["AF0"];
            Play(m, ai, 15);
            Assert.Equal(Situation.Forecheck, ai.Brain(Side.Home).Situation);
            Assert.Equal(Situation.Breakout, ai.Brain(Side.Away).Situation);
            var closest = double.MaxValue;
            var c = Play(m, ai, 150, () =>
            {
                if (m.Puck.Carrier == carrier.Index)
                    closest = Math.Min(closest, m.OnIce(Side.Home).Where(p => !p.IsGoalie).Min(p => Vec2.Distance(p.Position, carrier.Position)));
            });
            AssertRolesFilledOnce(m, ai, Side.Home);
            AssertClean(c);
            Assert.True(closest < 2.5, $"F1 gets on the carrier: {closest:0.0} m");
            // Someone stays high for home: the D don't all follow the puck in.
            Assert.Contains(m.OnIce(Side.Home), p => !p.IsGoalie && p.Position.X < BL + 2);
        }

        [Fact]
        public void DefensiveZoneCoverage()
        {
            // Away carries on the half wall in home's zone (the -x end).
            var (m, who) = Stage(
                new[] { (-14.0, 6.0), (-18.0, -4.0), (-10.0, 0.0) }, new[] { (-22.0, 3.0), (-22.0, -3.0) },
                new[] { (-17.0, 10.0), (-22.0, -6.0), (-12.0, 3.0) }, new[] { (-9.0, 8.0), (-9.0, -7.0) }, "AF0");
            var ai = new TeamAI(m);
            Play(m, ai, 15);
            Assert.Equal(Situation.DefensiveZone, ai.Brain(Side.Home).Situation);
            Assert.Equal(Situation.OffensiveZone, ai.Brain(Side.Away).Situation);
            var netExposed = 0;
            var ownNet = new Vec2(-GL, 0);
            var c = Play(m, ai, 180, () =>
            {
                if (m.Puck.Carrier < 0 || m.Players[m.Puck.Carrier].Side != Side.Away) return;
                // Somebody from home is always between the puck and the net, near the net.
                var puck = m.Puck.Position.XY;
                if (!m.OnIce(Side.Home).Any(p => !p.IsGoalie && Vec2.Distance(p.Position, ownNet) < Vec2.Distance(puck, ownNet) && Vec2.Distance(p.Position, ownNet) < 9)) netExposed++;
            });
            AssertRolesFilledOnce(m, ai, Side.Home);
            AssertClean(c);
            Assert.True(netExposed < 10, $"net left open for {netExposed} ticks");
        }

        [Fact]
        public void TeammatesFillTheRolesAroundThePerson()
        {
            var (m, who) = Stage(
                new[] { (-14.0, 6.0), (-18.0, -4.0), (-10.0, 0.0) }, new[] { (-22.0, 3.0), (-22.0, -3.0) },
                new[] { (-17.0, 10.0), (-22.0, -6.0), (-12.0, 3.0) }, new[] { (-9.0, 8.0), (-9.0, -7.0) }, "AF0");
            // The person plays the home forward nearest the carrier and stands still: the AI must
            // not send a second skater to the puck, and must keep his role while he's there.
            var you = m.OnIce(Side.Home).Where(p => !p.IsGoalie).OrderBy(p => Vec2.Distance(p.Position, who["AF0"].Position)).First();
            var ai = new TeamAI(m);
            ai.SetHuman(Side.Home, you.Index);
            var c = Play(m, ai, 120);
            AssertRolesFilledOnce(m, ai, Side.Home);
            Assert.Equal(0, c.DoubleChaseTicks);
            Assert.Equal(SkaterIntent.Idle, you.Intent); // the AI never drives his skater
            var yourRole = ai.RoleOf(you.Index, Side.Home);
            _out.WriteLine($"you: {yourRole}");
            Assert.Equal(1, m.OnIce(Side.Home).Count(p => !p.IsGoalie && Roles.Chases(ai.RoleOf(p.Index, Side.Home))));
        }

        [Fact]
        public void AiGamesRecordAndReplayExactly()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            using var ms = new System.IO.MemoryStream();
            var outcome = Recording.MatchRunner.Play(setup, new IInputSource[] { new TeamAI(setup), new PlaceholderDirector(setup.Seed) }, ms);
            var replay = Recording.MatchRunner.Replay(new System.IO.MemoryStream(ms.ToArray()));
            Assert.Equal(outcome.FinalHash, replay.FinalHash);
        }
    }
}
