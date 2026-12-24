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
            _out.WriteLine("swarms: " + string.Join("; ", checks.Swarms.OrderByDescending(kv => kv.Value).Take(12).Select(kv => $"{kv.Key} {(double)kv.Value / checks.TeamTicks:P2}")));
            AssertHealthy(checks);
            AssertHumanLike(m, checks);
        }

        /// <summary>
        /// Stage 6's checks: not robotically perfect (passes and shots succeed at NHL-like rates),
        /// no ping-pong (possessions last a sensible time), not stuck on the boards.
        /// </summary>
        internal void AssertHumanLike(Sim.Match m, AiChecks c)
        {
            var shots = m.Home.Shots + m.Away.Shots;
            var goals = m.Home.Score + m.Away.Score - (m.ShootoutWinner.HasValue ? 1 : 0);
            var shPct = shots == 0 ? 0 : (double)goals / shots;
            _out.WriteLine($"shots {shots}, goals {goals}, shooting {shPct:P1}");
            Assert.True(c.PassCompletion > 0.5 && c.PassCompletion < 0.92, $"pass completion: {c}");
            Assert.True(shots > 25 && shots < 110, $"shots: {shots}");
            Assert.True(shPct < 0.25, // one game can be anybody's shutout; the averages are held in CalibrationTests
                $"shooting: {shPct:P1}");
            Assert.True(c.SecondsPerPossession > 3 && c.SecondsPerPossession < 30, $"ping-pong or never giving it up: {c}");
            Assert.True(c.CornerShare < 0.25, $"stuck in the corners: {c}");
        }

        internal static void AssertHealthy(AiChecks c)
        {
            Assert.True(c.SwarmShare < 0.03, $"swarming: {c}");
            Assert.True(c.DoubleChaseShare < 0.01, $"double-chasing: {c}");
            Assert.True(c.MeanNearestMate > 5.0, $"bunched up: {c}");
            Assert.True(c.RoleFlipsPerMinute < 1.0, $"role flips: {c}");
            Assert.True(c.DithersPerMinute < 1.3, // one game runs from 0.64 to 1.13; the average is held in CalibrationTests
                $"dithering: {c}");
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

        /// <summary>The stage 5 layers alone: these scenarios test positioning, so carriers just carry, and nobody pokes, hits or gets his stick or arms in the way.</summary>
        private static TeamAI Positioning(Sim.Match m)
        {
            m.Setup.Rules.Sliders.Contact = 0;
            return new TeamAI(m) { PuckDecisions = false, DefensivePlays = false };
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
            // A few seconds of one play, so a stick battle or one man changing his mind shows; whole games are held tighter.
            Assert.True(c.SwarmShare < 0.05, $"swarming: {c}");
            Assert.True(c.DoubleChaseTicks <= 2, $"double-chasing: {c}");
            Assert.Equal(0, c.RoleFlips);
            Assert.True(c.Dithers <= 2, $"dithering: {c}{c.Dithered}");
        }

        [Fact]
        public void Breakout()
        {
            // Home D has the puck behind his own net; away forechecks with one forward deep.
            var (m, who) = Stage(
                new[] { (-20.0, 8.0), (-18.0, -6.0), (-12.0, 2.0) }, new[] { (-GL - 1.5, 0.5), (-22.0, -4.0) },
                new[] { (-15.0, 5.0), (-6.0, -4.0), (2.0, 0.0) }, new[] { (8.0, 6.0), (10.0, -6.0) }, "HD0");
            var ai = Positioning(m);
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
            var ai = Positioning(m);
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
            var ai = Positioning(m);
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
            var ai = Positioning(m);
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
            var ai = Positioning(m);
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
            var outcome = Recording.MatchRunner.Play(setup, new IInputSource[] { new TeamAI(setup) }, ms);
            var replay = Recording.MatchRunner.Replay(new System.IO.MemoryStream(ms.ToArray()));
            Assert.Equal(outcome.FinalHash, replay.FinalHash);
        }
    }
}

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 6: puck decisions, defensive plays, shots and the basic goalie.</summary>
    public class PuckPlayTests
    {
        private readonly ITestOutputHelper _out;
        public PuckPlayTests(ITestOutputHelper output) => _out = output;

        private const double GL = RinkGeometry.GoalLineX;

        /// <summary>A live match with goalies in, every skater parked on the far boards and the puck given to one.</summary>
        private static (Sim.Match m, PlayerState carrier) Setup(Vec2 at, double facing = 0)
        {
            var m = Ready();
            var c = Skater(m, Side.Home);
            Place(c, at, facing);
            Give(m, c);
            return (m, c);
        }

        private static void Run(Sim.Match m, TeamAI ai, int ticks, Func<bool>? until = null)
        {
            for (var t = 0; t < ticks && m.Phase == MatchPhase.Play; t++)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                if (until?.Invoke() == true) return;
            }
        }

        [Fact]
        public void ABreakawayEndsInAShot()
        {
            var shots = 0;
            for (var k = 0; k < 10; k++)
            {
                var (m, c) = Setup(new Vec2(BL(), 2.0 - 0.4 * k));
                var ai = new TeamAI(m.Players.Count, (uint)k);
                Run(m, ai, 6 * CoreInfo.TickRate, () => m.Home.ShotAttempts > 0);
                if (m.Home.ShotAttempts > 0) shots++;
                else _out.WriteLine($"no shot: {string.Join(", ", ai.Picks.Select(kv => kv.Key + " " + kv.Value))}, carrier {m.Puck.Carrier} at {m.Puck.Position.XY}, phase {m.Phase} {m.Stoppage}");
            }
            Assert.True(shots >= 9, $"{shots} of 10 breakaways got a shot off");
        }

        private static double BL() => RinkGeometry.BlueLineX + 1;

        [Fact]
        public void APinnedCarrierGetsRidOfIt()
        {
            // Home carrier in his own corner with two forecheckers on him: no holding it forever.
            var held = new List<int>();
            for (var k = 0; k < 10; k++)
            {
                var (m, c) = Setup(new Vec2(-GL - 1, -9), Math.PI);
                var f1 = Skater(m, Side.Away, 0);
                var f2 = Skater(m, Side.Away, 1);
                Place(f1, new Vec2(-GL + 1.5, -8), Math.PI);
                Place(f2, new Vec2(-GL + 4, -4), Math.PI);
                var ai = new TeamAI(m.Players.Count, (uint)(100 + k));
                var ticks = 0;
                Run(m, ai, 8 * CoreInfo.TickRate, () => { ticks++; return m.Puck.Carrier != c.Index; });
                held.Add(ticks);
            }
            _out.WriteLine(string.Join(", ", held));
            Assert.True(held.Count(t => t < 6 * CoreInfo.TickRate) >= 8, "held it: " + string.Join(", ", held));
        }

        [Fact]
        public void ADefenderOnTheCarrierPlaysTheBodyOrTheStick()
        {
            var plays = 0;
            for (var k = 0; k < 10; k++)
            {
                var (m, c) = Setup(new Vec2(-5, 8));
                var d = Skater(m, Side.Away, 3);
                Place(d, new Vec2(2, 7), Math.PI);
                var ai = new TeamAI(m.Players.Count, (uint)(200 + k));
                ai.SetHuman(Side.Home, c.Index); // the carrier just skates up the wall
                var played = false;
                for (var t = 0; t < 5 * CoreInfo.TickRate && m.Phase == MatchPhase.Play && !played; t++)
                {
                    var input = new TickInput();
                    ai.Produce(m, input);
                    input.SetIntent(c.Index, SkaterIntent.Skate(new Vec2(1, 0), 0.6));
                    m.Step(input);
                    played = m.Players.Any(p => p.Side == Side.Away && (p.Action == ActionKind.PokeCheck || p.Action == ActionKind.StickLift || p.Action == ActionKind.BodyCheck));
                }
                if (played) plays++;
            }
            Assert.True(plays >= 8, $"{plays} of 10");
        }

        /// <summary>Wrist shots from the slot, one at a time, against this goalie: the share stopped.</summary>
        private double SavePct(double goalie, int shots)
        {
            var saves = 0;
            var total = 0;
            var m = Ready(s =>
            {
                foreach (var g in s.Away.Players.Where(p => p.Goalie != null))
                {
                    g.Goalie!.Reflexes = goalie;
                    g.Goalie.Positioning = goalie;
                }
            });
            var c = Skater(m, Side.Home);
            for (var k = 0; k < shots; k++)
            {
                if (m.Phase != MatchPhase.Play) while (m.Phase != MatchPhase.Play) m.Step(new TickInput());
                foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie)) Place(p, new Vec2(-20, -RinkGeometry.HalfWidth + 1.5));
                Place(c, new Vec2(GL - 6, (k % 5 - 2) * 1.0));
                Give(m, c);
                var before = m.Home.Shots;
                var goals = m.Home.Score;
                var aim = (new Vec2(GL, (k % 2 == 0 ? 0.6 : -0.6)) - c.Blade).Normalized();
                var fire = new TickInput();
                fire.SetIntent(c.Index, SkaterIntent.Idle.WithAction(ActionKind.WristShot, aim, 0.3));
                m.Step(fire);
                for (var t = 0; t < 120 && m.Phase == MatchPhase.Play && (m.Shot.Active || m.Puck.Carrier == c.Index); t++)
                {
                    var none = new TickInput();
                    none.SetIntent(c.Index, SkaterIntent.Idle);
                    m.Step(none);
                }
                if (m.Home.Shots > before) total++;
                if (m.Home.Shots > before && m.Home.Score == goals) saves++;
                if (m.IsOver) break;
            }
            return total == 0 ? 0 : (double)saves / total;
        }

        [Fact]
        public void ABetterGoalieStopsMore()
        {
            var good = SavePct(95, 800);
            var poor = SavePct(45, 800);
            _out.WriteLine($"good {good:P1}, poor {poor:P1}");
            Assert.True(good > poor + 0.02, $"good {good:P1}, poor {poor:P1}");
            Assert.InRange(good, 0.7, 0.98);
        }

        [Fact]
        public void ShotQualityFallsWithDistanceAndRisesWithTrafficAndMovement()
        {
            double Q(double d, double a = 0, int screens = 0, double off = 0, bool reb = false) => ShotQuality.Chance(d, a, 36, screens, off, reb, 70, 70, 70);
            Assert.True(Q(4) > Q(10) && Q(10) > Q(20));
            Assert.True(Q(8, 0.2) > Q(8, 1.2));
            Assert.True(Q(10, 0, 1) > Q(10));
            Assert.True(Q(10, 0, 0, 1.0) > Q(10));
            Assert.True(Q(10, 0, 0, 0, true) > Q(10));
            Assert.InRange(Q(25), 0.005, 0.05);
        }

        [Fact]
        public void TheGoalieHoldsTheAngle()
        {
            var m = Ready();
            var g = m.Players[m.Away.Goalie];
            var net = RinkGeometry.Net(m.AttackSign(Side.Home));
            foreach (var y in new[] { -8.0, -3.0, 0.0, 4.0, 9.0 })
            {
                var puck = new Vec2(GL - 9, y);
                var spot = m.GoalieSpot(g, puck);
                // On the line from the middle of the net to the puck, in front of the goal line.
                var toPuck = (puck - net.GoalCentre).Normalized();
                var toSpot = (spot - net.GoalCentre).Normalized();
                Assert.True(Vec2.Dot(toPuck, toSpot) > 0.999, $"y {y}: {spot}");
                Assert.True(spot.X < GL, $"y {y}: {spot}");
            }
            // Behind the net he hugs the post on the puck's side.
            var behind = m.GoalieSpot(g, new Vec2(GL + 2, 3));
            Assert.True(behind.Y > 0.3 && behind.X < GL, $"{behind}");
        }

        /// <summary>
        /// From the owner's playtest: men skated into the slot, stopped, and passed it off. Over whole games
        /// a man with the puck there mostly shoots, and soon; and the defence keeps it from being a parade.
        /// </summary>
        [Fact]
        public void MenInTheSlotShootSoonAndTheDefenceLimitsTheLooks()
        {
            const int N = 6;
            int shot = 0, passed = 0, visits = 0, parked = 0, shots = 0, wait = 0;
            var gate = new object();
            System.Threading.Tasks.Parallel.For(0, N, k =>
            {
                var setup = Fixtures.Setup(Fixtures.Regular);
                setup.Seed += (uint)k * 7919;
                var ai = new TeamAI(setup);
                var m = new Sim.Match(setup);
                var input = new TickInput();
                int who = -1, since = 0, done = -1;
                while (!m.IsOver)
                {
                    input.Clear();
                    ai.Produce(m, input);
                    m.Step(input);
                    var c = m.Phase == MatchPhase.Play ? m.Puck.Carrier : -1;
                    var inSlot = c >= 0 && !m.Players[c].IsGoalie && Decisions.InSlot(m, m.Players[c]);
                    if (!inSlot || c != who) (who, since) = (inSlot ? c : -1, m.Tick);
                    if (!inSlot) { done = -1; continue; }
                    if (done == c) continue;
                    lock (gate)
                    {
                        if (since == m.Tick) visits++;
                        if (m.Tick - since == CoreInfo.TickRate) parked++;
                        var act = m.Players[c].Action;
                        if (act == ActionKind.None) continue;
                        done = c;
                        if (ActionSpec.Of(act).IsShot) { shot++; wait += m.Tick - since; }
                        else if (ActionSpec.Of(act).IsPass) passed++;
                    }
                }
                lock (gate) shots += m.Home.Shots + m.Away.Shots;
            });
            var line = $"{visits / N} looks a game, {shot / N} shot after {wait / (double)shot / CoreInfo.TickRate:0.00} s, {passed / N} passed, {parked / N} still there after a second; {shots / N} shots a game";
            Assert.True(shot > 3 * passed, line);
            Assert.True(wait / (double)shot < 0.8 * CoreInfo.TickRate, line);
            Assert.True(parked < visits * 0.18, line);
            Assert.InRange(shots / N, 45, 80);
        }
    }
}
