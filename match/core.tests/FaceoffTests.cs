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
    /// <summary>Stage 15.11, the owner's third playtest: faceoffs are timed and out-thought, and nobody gives the puck away off them.</summary>
    public class FaceoffTests
    {
        private readonly ITestOutputHelper _out;
        public FaceoffTests(ITestOutputHelper output) => _out = output;

        /// <summary>The opening draw, each man going for it this many ticks after the puck lands (null: he never does), with even ratings unless told.</summary>
        private static Sim.Match Take(uint seed, int? home, int? away, DrawMove homePick = DrawMove.Pull, DrawMove awayPick = DrawMove.Pull, double rating = 60, double awayRating = 60)
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            setup.Seed += seed * 7919;
            foreach (var (team, r) in new[] { (setup.Home, rating), (setup.Away, awayRating) })
                foreach (var p in team.Players) if (p.Skater != null) p.Skater.Faceoffs = r;
            var m = new Sim.Match(setup);
            while (m.Phase == MatchPhase.Faceoff)
            {
                var input = new TickInput();
                foreach (var (side, off, pick) in new[] { (Side.Home, home, homePick), (Side.Away, away, awayPick) })
                    input.SetIntent(m.DrawMan(side).Index, SkaterIntent.Skate(m.DrawStick(side, pick), 1, off is int t && m.Draw.Ticks + 1 == m.Draw.LandTick + t ? IntentButtons.Draw : IntentButtons.None));
                m.Step(input);
            }
            return m;
        }

        private static double Wins(int n, Func<uint, Sim.Match> take) => Enumerable.Range(0, n).Count(k => take((uint)k).Draw.Winner == Side.Home) / (double)n;

        [Fact]
        public void TheOneWhoTimesItWinsIt()
        {
            Assert.InRange(Wins(200, k => Take(k, 0, 0)), 0.4, 0.6);
            Assert.True(Wins(60, k => Take(k, 0, 5)) > 0.9, "on time beats a twelfth of a second late");
            Assert.True(Wins(60, k => Take(k, 1, -6)) > 0.9, "on time beats early");
            Assert.True(Wins(60, k => Take(k, -DrawState.FallTicks - 3, 6)) < 0.1, "going before it's dropped is the worst of all");
            Assert.True(Wins(60, k => Take(k, null, 6)) < 0.1, "so is never going");
            Assert.True(Wins(60, k => Take(k, 0, null)) == 1);
        }

        [Fact]
        public void ThePickIsWorthAnEdgeAndNoneIsBest()
        {
            var kinds = new[] { DrawMove.Pull, DrawMove.TieUp, DrawMove.SweepLeft };
            foreach (var a in kinds)
            {
                Assert.Equal(1, kinds.Count(b => DrawState.Beats(a, b) > 0));
                Assert.Equal(1, kinds.Count(b => DrawState.Beats(a, b) < 0));
                foreach (var b in kinds) Assert.Equal(-DrawState.Beats(a, b), DrawState.Beats(b, a));
            }
            Assert.Equal(0, DrawState.Beats(DrawMove.SweepLeft, DrawMove.SweepRight));
            Assert.True(Wins(60, k => Take(k, 0, 0, DrawMove.TieUp, DrawMove.Pull)) > 0.95);
            Assert.True(Wins(60, k => Take(k, 0, 0, DrawMove.Pull, DrawMove.SweepRight)) > 0.95);
            Assert.True(Wins(60, k => Take(k, 0, 0, DrawMove.SweepLeft, DrawMove.TieUp)) > 0.95);
            // Out-thought, he still wins it if he times it much better.
            Assert.True(Wins(60, k => Take(k, 0, 8, DrawMove.Pull, DrawMove.TieUp)) > 0.7);
            // And a better man has a little in hand.
            Assert.InRange(Wins(200, k => Take(k, 0, 0, rating: 80, awayRating: 60)), 0.6, 0.95);
        }

        [Fact]
        public void ThePuckFallsWhenNobodyKnowsAndGoesWhereItWasMeantTo()
        {
            var drops = Enumerable.Range(0, 40).Select(k => Take((uint)k, 0, 5).Draw.DropTick).ToList();
            Assert.All(drops, d => Assert.InRange(d, DrawState.EarliestDrop, DrawState.LatestDrop));
            Assert.True(drops.Distinct().Count() > 15);

            var m = new Sim.Match(Fixtures.Setup(Fixtures.Regular));
            var high = m.Puck.Position.Z;
            while (m.Phase == MatchPhase.Faceoff)
            {
                m.Step(new TickInput());
                if (m.Phase != MatchPhase.Faceoff) break;
                if (!m.Draw.Dropped) Assert.Equal(DrawState.Hand, m.Puck.Position.Z);
                else Assert.True(m.Puck.Position.Z <= high);
                Assert.Equal(m.Draw.Ticks >= m.Draw.LandTick, m.Puck.Position.Z < 0.02);
                high = m.Puck.Position.Z;
            }

            // Clean wins: back to a defenceman, across to the wing on that side, or on ahead of him.
            foreach (var pick in new[] { DrawMove.Pull, DrawMove.SweepLeft, DrawMove.SweepRight, DrawMove.TieUp })
                for (uint k = 0; k < 10; k++)
                {
                    var t = Take(k, 0, null, pick);
                    var v = t.Puck.Velocity.XY;
                    var ahead = t.AttackSign(Side.Home);
                    if (pick == DrawMove.Pull) Assert.Equal("D", t.Players[t.Draw.To].Setup.Pos);
                    if (pick == DrawMove.TieUp) Assert.True(v.X * ahead > 2 && t.Draw.To == t.DrawMan(Side.Home).Index);
                    else Assert.True(v.X * ahead < 0, $"{pick} goes back a little");
                    if (pick == DrawMove.SweepLeft) Assert.True(v.Y > 4);
                    if (pick == DrawMove.SweepRight) Assert.True(v.Y < -4);
                }
        }

        [Fact]
        public void APersonTakesHisOwnDrawAndThePressDoesNothingElse()
        {
            int shots = 0, ours = 0;
            for (uint seed = 0; seed < 20; seed++)
            {
                var setup = Fixtures.Setup(Fixtures.Regular);
                setup.Seed += seed * 7919;
                (setup.ControlledSide, setup.Difficulty) = ("home", "pro");
                var m = new Sim.Match(setup);
                var ai = new TeamAI(m);
                var person = new PersonControl(ai, Side.Home);
                void Step(PadState pad)
                {
                    person.Choose(m, false);
                    var input = new TickInput();
                    person.Produce(m, pad, input);
                    m.Step(input);
                }
                var back = m.DrawStick(Side.Home, DrawMove.Pull);
                Step(default);
                Assert.Equal(m.DrawMan(Side.Home).Index, person.Controlled);
                // A flick of the stick picks it, well before the drop; the button goes down as the puck lands and stays down a while.
                Step(new PadState { Move = back });
                while (m.Phase == MatchPhase.Faceoff) Step(new PadState { Shoot = m.Draw.Ticks + 1 >= m.Draw.LandTick });
                Assert.Equal(DrawMove.Pull, m.Draw.Home.Pick);
                Assert.Equal(m.Draw.LandTick, m.Draw.Home.SwungAt);
                Assert.Equal(1, m.Draw.Home.Timing);
                if (m.Draw.Winner == Side.Home) ours++;
                for (var t = 0; t < 90 && m.Phase == MatchPhase.Play; t++)
                {
                    Step(new PadState { Shoot = t < 45 });
                    if (person.Controlled >= 0 && ActionSpec.Of(m.Players[person.Controlled].Action).IsShot) shots++;
                }
            }
            Assert.Equal(0, shots);
            Assert.InRange(ours, 11, 20);
        }

        [Fact]
        public void ASlowPuckInTheAirIsKnockedDownByADefenderAndAHardOneIsNot()
        {
            double Down(double speed, double iq)
            {
                var got = 0;
                for (uint seed = 0; seed < 80; seed++)
                {
                    var m = Ready(s => s.Seed += seed);
                    var d = m.OnIce(Side.Home).First(p => p.Setup.Pos == "D");
                    d.Setup.Skater!.DefIQ = d.Setup.Skater.Handling = iq;
                    Place(d, new Vec2(0, 0), 0);
                    // Coming at him and past, chest high.
                    m.Puck.LastTouch = m.OnIce(Side.Away).First(p => !p.IsGoalie).Index;
                    m.Puck.LooseTicks = 30;
                    m.Puck.Position = new Vec3(speed * 0.3, 0.75, 1.1);
                    m.Puck.Velocity = new Vec3(-speed, 0, 1.4);
                    for (var t = 0; t < 45; t++) m.Step(new TickInput());
                    if (m.KnockDowns > 0)
                    {
                        got++;
                        Assert.True(Vec2.Distance(m.Puck.Position.XY, d.Position) < 1.6, "it drops at his feet");
                    }
                }
                return got / 80.0;
            }
            double slow = Down(7, 70), better = Down(7, 95), worse = Down(7, 45), quick = Down(12, 70), hard = Down(20, 70);
            _out.WriteLine($"slow {slow:P0} (good hands {better:P0}, bad {worse:P0}), quicker {quick:P0}, hard {hard:P0}");
            Assert.InRange(slow, 0.45, 0.9);
            Assert.True(better > worse && quick < slow, $"{better} {worse} {quick} {slow}");
            Assert.Equal(0, hard);
        }

        [Fact]
        public void ATeamThatWinsADrawInItsOwnEndPlaysItOut()
        {
            const int N = 12;
            var own = new int[N];
            var chipped = new int[N];
            var chips = new int[N];
            System.Threading.Tasks.Parallel.For(0, N, k =>
            {
                var setup = Fixtures.Setup(k % 2 == 0 ? Fixtures.Regular : Fixtures.Playoff);
                setup.Seed += (uint)k * 7919;
                setup.Rules.PeriodSeconds = 600;
                var ai = new TeamAI(setup);
                var m = new Sim.Match(setup);
                var input = new TickInput();
                var seen = 0;
                Side? won = null;
                var since = 0;
                while (!m.IsOver)
                {
                    input.Clear();
                    ai.Produce(m, input);
                    m.Step(input);
                    for (; seen < m.Events.Count; seen++)
                        if (m.Events[seen].Type == "faceoff" && m.Draw.Winner is Side w && m.FaceoffSpot.X * m.AttackSign(w) < -RinkGeometry.BlueLineX)
                        {
                            (won, since) = (w, 0);
                            own[k]++;
                        }
                    var chip = m.Players.FirstOrDefault(p => p.OnIce && p.Action == ActionKind.Chip && p.ActionPhase == ActionPhase.Windup && p.ActionTicks == 1);
                    if (chip != null) chips[k]++;
                    if (won == null) continue;
                    if (chip?.Side == won) { chipped[k]++; won = null; }
                    else if (++since > 480 || m.Phase != MatchPhase.Play) won = null;
                }
            });
            _out.WriteLine($"{own.Sum()} won in their own end, {chipped.Sum()} chipped out; {chips.Sum() / (double)N:0} chips a half-length game");
            Assert.True(own.Sum() > 30);
            Assert.True(chipped.Sum() < 0.35 * own.Sum(), $"{chipped.Sum()} of {own.Sum()} chipped out"); // it was 70%, and 370 chips a game
            Assert.InRange(chips.Sum() / (double)N, 5, 95); // half of what it was: about 140 a game, where a pressed man has nothing better
        }
    }
}
