using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 10: playbooks, archetypes, the full goalie, and bots that look for exploits.</summary>
    public class TacticsTests
    {
        private readonly ITestOutputHelper _out;
        public TacticsTests(ITestOutputHelper output) => _out = output;

        /// <summary>A pass to a moving teammate with nobody near should nearly always connect.</summary>
        [Fact]
        public void PassesWithNobodyNearConnect()
        {
            var made = 0;
            const int N = 120;
            for (var k = 0; k < N; k++)
            {
                var m = Ready();
                var rng = new Rng((uint)(k + 1));
                var a = Skater(m, Side.Home, 0);
                var b = Skater(m, Side.Home, 1);
                var i = 0;
                foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p != a && p != b)) Place(p, new Vec2(-24 + i++ * 2.5, -RinkGeometry.HalfWidth + 1.2));
                var from = new Vec2(rng.Range(-12, 0), rng.Range(0, 6));
                Place(a, from, rng.Range(-1, 1));
                var to = from + Vec2.FromAngle(rng.Range(-Math.PI, Math.PI)) * rng.Range(5, 14);
                to = new Vec2(Math.Max(-18, Math.Min(4, to.X)), Math.Max(-8, Math.Min(11, to.Y)));
                if (Vec2.Distance(from, to) < 4) to = from + new Vec2(-6, 0);
                Place(b, to, rng.Range(-Math.PI, Math.PI));
                a.Velocity = Vec2.FromAngle(a.Facing) * rng.Range(0, 7);
                b.Velocity = Vec2.FromAngle(b.Facing) * rng.Range(0, 7);
                Give(m, a);
                var ai = new TeamAI(m.Players.Count, (uint)k, Side.Home);
                ai.SetHuman(Side.Home, a.Index);
                var (at, lead) = Decisions.Lead(a, b, ActionKind.ForehandPass);
                ai.ExpectPass(m, a.Index, b.Index);
                var near = 99.0;
                var note = "";
                for (var t = 0; t < 120 && m.Puck.Carrier != b.Index && m.Phase == MatchPhase.Play; t++)
                {
                    var input = new TickInput();
                    ai.Produce(m, input);
                    if (t == 0) input.SetIntent(a.Index, SkaterIntent.Skate(a.Velocity.Normalized(), 0.6).WithAction(ActionKind.ForehandPass, (lead - at).Normalized() * Decisions.PassPower(Vec2.Distance(at, lead))));
                    m.Step(input);
                    var d = Vec2.Distance(b.Blade, m.Puck.Position.XY);
                    if (d < near)
                    {
                        near = d;
                        note = $"t {t} nearest {near:0.00} rel {(m.Puck.Velocity.XY - b.Velocity).Length:0} act {b.Action} body {Vec2.Distance(b.Position, m.Puck.Position.XY):0.0} facing {Vec2.Dot(Vec2.FromAngle(b.Facing), (m.Puck.Position.XY - b.Position).Normalized()):0.0} role {ai.RoleOf(b.Index, Side.Home)}";
                    }
                }
                if (m.Puck.Carrier == b.Index) made++;
                else _out.WriteLine($"{k}: {Vec2.Distance(at, lead):0.0}m, handling {b.Setup.Skater!.Handling} passing {a.Setup.Skater!.Passing}, {note}, now carrier {m.Puck.Carrier}");
            }
            _out.WriteLine($"{made} of {N}");
            Assert.True(made >= N * 0.9, $"{made} of {N}");
        }
    
        // ------------------------------------------------------------------ playbooks

        private static readonly AttackFrame Right = new AttackFrame(1);

        [Theory]
        [InlineData("umbrella")]
        [InlineData("1-3-1")]
        [InlineData("overload")]
        public void EveryPowerPlayFormationIsFiveSpotsWellApart(string formation)
        {
            var roles = Playbook.PowerPlayRoles(formation, 5);
            Assert.Equal(5, roles.Distinct().Count());
            foreach (var side in new[] { 1, -1 })
            {
                var spots = roles.Select(r => Playbook.PowerPlaySpot(r, formation, 5, Right, new Vec2(GL - 9, side * 9), side)).ToList();
                for (var i = 0; i < 5; i++)
                {
                    Assert.True(spots[i].X > BL, $"{roles[i]} is in the zone");
                    for (var j = i + 1; j < 5; j++) Assert.True(Vec2.Distance(spots[i], spots[j]) > 2.4, $"{roles[i]} and {roles[j]} on top of each other");
                }
            }
            Assert.Equal(4, Playbook.PowerPlayRoles(formation, 4).Length);
            Assert.Equal(6, Playbook.PowerPlayRoles(formation, 6).Distinct().Count());
        }

        [Fact]
        public void TheFormationsDiffer()
        {
            var puck = new Vec2(GL - 9, 9);
            Vec2 Spot(Role r, string f) => Playbook.PowerPlaySpot(r, f, 5, Right, puck, 1);
            // 1-3-1: a man in the middle of the ice, and one on each side level with him.
            Assert.InRange(Spot(Role.PpBumper, "1-3-1").Y, -1.5, 1.5);
            Assert.True(Spot(Role.PpHalfWall, "1-3-1").Y > 8 && Spot(Role.PpFlank, "1-3-1").Y < -7);
            // Overload: nobody on the far flank, a man low on the strong side.
            Assert.DoesNotContain(Role.PpFlank, Playbook.PowerPlayRoles("overload", 5));
            Assert.True(Spot(Role.PpLowPost, "overload").Y > 2);
            // Umbrella: the wall men higher than in the 1-3-1.
            Assert.True(Spot(Role.PpHalfWall, "umbrella").X < Spot(Role.PpHalfWall, "1-3-1").X);
        }

        [Fact]
        public void TheKillsKeepTheirShapeBetweenThePuckAndTheNet()
        {
            var net = new Vec2(-GL, 0);
            foreach (var kill in new[] { "box", "diamond", "aggressive" })
            foreach (var puck in new[] { new Vec2(-GL + 9, 9), new Vec2(-GL + 9, -9), new Vec2(-BL - 2, 0), new Vec2(-GL - 1, 6) })
            {
                var roles = Playbook.PenaltyKillRoles(kill, 4);
                Assert.Equal(4, roles.Distinct().Count());
                var spots = roles.Where(r => r != Role.Pressure).Select(r => Playbook.PenaltyKillSpot(r, kill, Right, puck, puck.Y >= 0 ? 1 : -1)).ToList();
                Assert.Contains(spots, p => Vec2.Distance(p, net) < 6); // someone home
                Assert.All(spots, p => Assert.True(Math.Abs(p.Y) < 9 && p.X < -BL, $"{kill}: {p} is chased out of the shape"));
            }
            Assert.Contains(Role.Pressure, Playbook.PenaltyKillRoles("aggressive", 4));
            Assert.DoesNotContain(Role.Pressure, Playbook.PenaltyKillRoles("box", 4));
            Assert.Equal(3, Playbook.PenaltyKillRoles("box", 3).Length);
        }

        [Fact]
        public void TheForechecksDifferInHowDeepTheyGo()
        {
            var puck = new Vec2(GL, 6);
            double Depth(string f) => new[] { Role.Contain, Role.High, Role.StrongD, Role.WeakD }.Average(r => SystemsBook.Spot(r, Situation.Forecheck, new Tactics { Forecheck = f }, Right, puck, 1)!.Value.X);
            Assert.True(Depth("aggressive") > Depth("balanced") + 2, "aggressive goes in");
            Assert.True(Depth("balanced") > Depth("trap") + 2, "the trap waits");
        }

        [Fact]
        public void ArchetypesMoveTheirSpots()
        {
            static PlayerSetup Man(string archetype) => new PlayerSetup { Archetype = archetype, Traits = new Dictionary<string, int>() };
            var point = new Vec2(BL + 2.2, 8);
            var up = Playbook.ForPlayer(point, Role.Point, Situation.OffensiveZone, Right, Man("Offensive D"), 1);
            var home = Playbook.ForPlayer(point, Role.Point, Situation.OffensiveZone, Right, Man("Shutdown D"), 1);
            Assert.True(up.X > point.X && home.X < point.X);
            var far = new Vec2(GL - 5, -5);
            Assert.True(Playbook.ForPlayer(far, Role.Far, Situation.OffensiveZone, Right, Man("Power Forward"), 1).X > far.X, "to the crease");
            var lane = new Vec2(0, -8);
            Assert.True(Playbook.ForPlayer(lane, Role.Far, Situation.Breakout, Right, Man("Speedster"), 1).X > lane.X + 2, "stretches the ice");
            Assert.Equal(lane, Playbook.ForPlayer(lane, Role.Far, Situation.Breakout, Right, Man("Two-Way"), 1));
            Assert.True(Playbook.Fit(Role.PpNetFront, Situation.OffensiveZone, Man("Power Forward")) > 0);
        }

        [Fact]
        public void PowerPlaysScoreAtNhlLikeRatesInEveryFormation()
        {
            const int N = 150;
            foreach (var formation in new[] { "umbrella", "1-3-1", "overload" })
            {
                var rs = new PowerPlayScenario[N];
                System.Threading.Tasks.Parallel.For(0, N, k =>
                {
                    var setup = Fixtures.Setup(k % 2 == 0 ? "game-243" : "game-244");
                    setup.Seed += (uint)(k * 104729);
                    rs[k] = PowerPlayScenario.Play(setup, formation, "box");
                });
                var goals = rs.Average(r => r.Goals);
                var setUp = rs.Sum(r => r.SetUp) / rs.Sum(r => r.Seconds);
                _out.WriteLine($"{formation}: {goals:P1}, {rs.Average(r => r.Shots):0.0} shots, set up {setUp:P0} of the time");
                Assert.InRange(goals, 0.08, 0.40);
                // Since 0.22.0 they get to their spots at an ordinary pace, not flat out: 18 to 25%.
                Assert.True(setUp > 0.15, $"{formation} is set up only {setUp:P0} of the time");
            }
        }

        // ------------------------------------------------------------------ the goalie

        [Fact]
        public void GoalsAgainstRattleAGoalieWithAWeakHead()
        {
            double Shaken(double mental)
            {
                var m = Ready(s => { foreach (var g in s.Away.Players.Where(p => p.Goalie != null)) g.Goalie!.Mental = mental; });
                var goalie = m.Players[m.Away.Goalie];
                Assert.Equal(0, m.Nerves(goalie));
                var steady = m.Anticipation(goalie);
                var shooter = Skater(m, Side.Home);
                foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p != shooter)) Place(p, new Vec2(-20, -RinkGeometry.HalfWidth + 1.5));
                // An empty side of the net: he's put well out of it.
                goalie.Position = new Vec2(GL - 8, 10);
                Place(shooter, new Vec2(GL - 3, 0));
                m.Puck.Carrier = -1;
                m.Puck.Position = new Vec3(GL - 1, 0, 0);
                m.Puck.Velocity = new Vec3(25, 0, 0);
                m.Puck.LastTouch = shooter.Index;
                m.Step(new TickInput());
                m.Step(new TickInput());
                m.Step(new TickInput());
                Assert.Equal(1, m.Home.Score);
                var nerves = m.Nerves(goalie);
                Assert.True(m.Anticipation(goalie) <= steady);
                return nerves;
            }
            Assert.True(Shaken(40) > Shaken(80) + 1, "a weak head feels it more");
            Assert.Equal(0, Shaken(99), 6);
        }

        [Fact]
        public void TheGoaliePlaysADumpInFromBehindHisNet()
        {
            var m = Ready();
            var goalie = m.Players[m.Away.Goalie];
            var last = Skater(m, Side.Home);
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie)) p.Position = new Vec2(-15, p.Position.Y);
            m.Puck.LastTouch = last.Index;
            m.Puck.Position = new Vec3(GL + 1.8, 1.5, 0);
            m.Puck.Velocity = Vec3.Zero;
            var went = false;
            var played = false;
            for (var t = 0; t < 600 && !played && m.Phase == MatchPhase.Play; t++)
            {
                m.Step(new TickInput());
                if (goalie.GoalieOut && !went)
                {
                    // Out of his net is part of the state: a snapshot brings it back.
                    went = true;
                    using var ms = new System.IO.MemoryStream();
                    using (var w = new System.IO.BinaryWriter(ms, System.Text.Encoding.UTF8, true)) m.WriteSnapshot(w);
                    var hash = m.StateHash();
                    goalie.GoalieOut = false;
                    Assert.NotEqual(hash, m.StateHash());
                    ms.Position = 0;
                    using var r = new System.IO.BinaryReader(ms);
                    m.ReadSnapshot(r);
                    Assert.True(goalie.GoalieOut);
                    Assert.Equal(hash, m.StateHash());
                }
                played = went && m.Puck.LastTouch == goalie.Index && m.Puck.Carrier < 0;
            }
            Assert.True(went, "he goes for it");
            Assert.True(played, "he moves it on");
            for (var t = 0; t < 300 && m.Phase == MatchPhase.Play; t++) m.Step(new TickInput());
            Assert.True(Vec2.Distance(goalie.Position, new Vec2(GL, 0)) < 2.5, $"and gets back: {goalie.Position}");
        }

        [Fact]
        public void TheGoalieStaysHomeWithAForecheckerNear()
        {
            var m = Ready();
            var goalie = m.Players[m.Away.Goalie];
            var chaser = Skater(m, Side.Home);
            Place(chaser, new Vec2(GL + 1.5, 5));
            m.Puck.LastTouch = chaser.Index;
            m.Puck.Position = new Vec3(GL + 1.8, 1.5, 0);
            m.Puck.Velocity = Vec3.Zero;
            for (var t = 0; t < 60; t++)
            {
                m.Step(new TickInput());
                Assert.False(goalie.GoalieOut);
            }
        }

        // ------------------------------------------------------------------ exploit bots

        private const double GL = RinkGeometry.GoalLineX;
        private const double BL = RinkGeometry.BlueLineX;

        /// <summary>What a bot wants this tick: where to skate, and an action once it's time. It attacks +x.</summary>
        private delegate SkaterIntent Bot(Sim.Match m, PlayerState me, PlayerState goalie, int tick);

        /// <summary>Skate to a spot as a person would: braking for it, and turning no faster than the ice allows.</summary>
        private static SkaterIntent To(PlayerState p, Vec2 at, double effort = 1)
        {
            var d = at - p.Position;
            var turn = Math.Abs(Skating.AngleBetween(p.Velocity, d));
            var fast = Math.Sqrt(2 * 3.5 * d.Length) / p.Skating.TopSpeed;
            return SkaterIntent.Skate(d.Normalized(), Math.Min(effort, Math.Max(0.35, turn > 0.6 ? Math.Min(0.4, fast) : fast)));
        }

        private static SkaterIntent Fire(PlayerState p, SkaterIntent i, ActionKind kind, double y, double loft) =>
            i.WithAction(kind, (new Vec2(GL, y) - Decisions.ReleasePoint(p, kind)).Normalized(), loft);

        /// <summary>
        /// The bot comes over the blue line with the puck, five on five, everyone else played by the AI,
        /// and does its one thing until the rush is over. Returns goals and shots on goal per rush.
        /// </summary>
        private (double Goals, double Shots) Rushes(string name, Bot bot, double startY = 6, int rushes = 300)
        {
            var goals = new int[rushes];
            var shots = new int[rushes];
            var ends = new string[rushes];
            System.Threading.Tasks.Parallel.For(0, rushes, k =>
            {
                var m = Ready(s => s.Seed += (uint)(k * 7919));
                var rng = new Rng((uint)(k + 1));
                var home = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home).OrderBy(p => p.Setup.Pos == "D" ? 1 : 0).ToList();
                var away = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Away).OrderBy(p => p.Setup.Pos == "D" ? 1 : 0).ToList();
                var sign = m.AttackSign(Side.Home);
                Assert.Equal(1, sign);
                double J() => rng.Range(-1, 1);
                Vec2[] ours = { new Vec2(BL + 1.5, startY + J()), new Vec2(BL - 2 + J(), 0), new Vec2(BL - 2 + J(), -6), new Vec2(0, 4 + J()), new Vec2(0, -4 + J()) };
                Vec2[] theirs = { new Vec2(BL - 3 + J(), 3), new Vec2(BL + 3 + J(), -4), new Vec2(BL - 4, 0), new Vec2(BL + 7 + J(), startY * 0.6 + J()), new Vec2(BL + 8 + J(), -3) };
                for (var i = 0; i < 5; i++)
                {
                    Place(home[i], ours[i], 0);
                    home[i].Velocity = new Vec2(6, 0);
                    Place(away[i], theirs[i], Math.PI);
                    away[i].Velocity = new Vec2(4, 0);
                }
                var me = home[0];
                Give(m, me);
                var goalie = m.Players[m.Away.Goalie];
                var ai = new TeamAI(m.Players.Count, (uint)k);
                ai.SetHuman(Side.Home, me.Index);
                for (var t = 0; t < 10 * CoreInfo.TickRate && m.Phase == MatchPhase.Play; t++)
                {
                    var input = new TickInput();
                    ai.Produce(m, input);
                    input.SetIntent(me.Index, m.Puck.Carrier == me.Index ? bot(m, me, goalie, t) : To(me, new Vec2(GL - 4, 0)));
                    m.Step(input);
                    // Over once the other team has it, or a teammate has kept it.
                    if (m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side == Side.Away) break;
                    if (m.Puck.Carrier >= 0 && m.Puck.Carrier != me.Index && t > 5 * CoreInfo.TickRate) break;
                }
                var att = m.Home.ShotAttempts;
                ends[k] = m.Home.Score > 0 ? "goal" : m.Phase != MatchPhase.Play ? $"whistle {m.Stoppage}" : m.Puck.Carrier < 0 ? "loose" : (m.Players[m.Puck.Carrier].Side == Side.Home ? "kept" : m.Players[m.Puck.Carrier].IsGoalie ? "goalie" : "lost") + (att > 0 ? " after shot" : $" at {(int)(m.Puck.Position.X / 5) * 5}");
                goals[k] = m.Home.Score;
                shots[k] = m.Home.Shots;
            });
            var r = (goals.Sum() / (double)rushes, shots.Sum() / (double)rushes);
            _out.WriteLine($"{name,-28} {r.Item1,6:P1} goals, {r.Item2:0.00} shots a rush; {string.Join(", ", ends.GroupBy(e => e).OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Key} {g.Count() * 100 / rushes}%"))}");
            return r;
        }

        /// <summary>
        /// No single trick beats the AI: each is tried over and over, and none scores much more often
        /// than a good NHL rush does (about one in ten).
        /// </summary>
        [Fact]
        public void NoOneTrickBeatsTheAi()
        {
            var worst = new Dictionary<string, double>();
            void Try(string name, Bot bot, double y = 6) => worst[name] = Rushes(name, bot, y).Goals;

            Try("wide drive, cut to the net", (m, me, g, t) =>
                me.Position.X < GL - 4 ? To(me, new Vec2(GL - 3, 7)) : Math.Abs(me.Position.Y) > 2 ? To(me, new Vec2(GL - 2, 0)) : Fire(me, To(me, new Vec2(GL - 2, -3)), ActionKind.WristShot, -0.6, 0.3), 9);
            Try("wraparound", (m, me, g, t) =>
                me.Position.X < GL - 0.5 && me.Position.Y > 1.8 ? To(me, new Vec2(GL + 1.8, 2.6))
                : me.Position.X > GL && me.Position.Y > -2.2 ? To(me, new Vec2(GL + 1.9, -2.8))
                : me.Position.X > GL - 0.8 ? To(me, new Vec2(GL - 1.5, -2.2)) : Fire(me, To(me, new Vec2(GL - 1, 0)), ActionKind.SnapShot, -0.5, 0.05), 9);
            Try("straight at the net", (m, me, g, t) =>
                me.Position.X < GL - 5 ? To(me, new Vec2(GL, 0)) : Fire(me, To(me, new Vec2(GL, 0)), ActionKind.SnapShot, t % 2 == 0 ? 0.6 : -0.6, 0.3), 2);
            Try("across the crease, far side", (m, me, g, t) =>
                me.Position.X < GL - 3.5 ? To(me, new Vec2(GL - 2.5, 5)) : me.Position.Y > -1.5 ? To(me, new Vec2(GL - 2.5, -4)) : Fire(me, To(me, new Vec2(GL - 2, -4)), ActionKind.WristShot, 0.7, 0.35), 7);
            Try("protect all the way in", (m, me, g, t) =>
                me.Position.X < GL - 4 ? SkaterIntent.Skate((new Vec2(GL - 2, 1) - me.Position).Normalized(), 1, IntentButtons.Protect) : Fire(me, To(me, new Vec2(GL - 2, 0)), ActionKind.WristShot, 0.6, 0.3), 4);
            Try("slap shot off the rush", (m, me, g, t) =>
                me.Position.X < BL + 6 ? To(me, new Vec2(GL, 2)) : Fire(me, SkaterIntent.Idle, ActionKind.SlapShot, 0.6, 0.15), 5);
            Try("pass to the back door", (m, me, g, t) =>
            {
                if (me.Position.X < GL - 5) return To(me, new Vec2(GL - 3, 7));
                var mate = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side == Side.Home && q != me && q.Position.X > GL - 9).OrderBy(q => q.Position.Y).FirstOrDefault();
                if (mate == null) return To(me, new Vec2(GL - 2, 6), 0.3);
                var (from, lead) = Decisions.Lead(me, mate, ActionKind.ForehandPass);
                return To(me, new Vec2(GL - 2, 6), 0.3).WithAction(ActionKind.ForehandPass, (lead - from).Normalized() * Decisions.PassPower(Vec2.Distance(from, lead)));
            }, 9);
            foreach (var kv in worst) Assert.True(kv.Value < 0.22, $"{kv.Key} scores on {kv.Value:P0} of rushes");
        }
    }
}
