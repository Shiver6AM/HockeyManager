using System;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>
    /// The computer takes what's there (0.49.0, from the owner watching it play itself): a man in the clear goes in and shoots, a man
    /// open up the ice gets the puck, nobody passes it into somebody's stick, a side that has lost it turns round, and the first man
    /// goes all out for a loose one. Whole games of it: match-harness chances.
    /// </summary>
    public class ChancesTests
    {
        private readonly ITestOutputHelper _out;
        public ChancesTests(ITestOutputHelper output) => _out = output;

        private const double GL = RinkGeometry.GoalLineX, HW = RinkGeometry.HalfWidth;
        private const double Edge = Sim.Match.ZoneEdge;
        private const int Tries = 12;

        private static void Moving(PlayerState p, Vec2 at, Vec2 velocity)
        {
            Place(p, at, velocity.Length > 0.1 ? velocity.Angle : 0);
            p.Velocity = velocity;
        }

        /// <summary>If he starts with it in their zone, it went in with everybody onside.</summary>
        private static void BringItIn(Sim.Match m, PlayerState[] ours)
        {
            if (ours[0].Position.X < Edge) return;
            foreach (var p in ours.Skip(1)) Place(p, V(-10, p.Index % 5 * 3 - 6));
            Give(m, ours[0]);
            m.Step(new TickInput());
        }

        private static PlayerState[] Men(Sim.Match m, Side side) => m.OnIce(side).Where(p => !p.IsGoalie).ToArray();

        /// <summary>Everybody where he's put (the home side attacks toward +x), the puck with the first of ours; then the computer plays it until <paramref name="until"/> says so.</summary>
        private static (Sim.Match M, TeamAI Ai, PlayerState[] Ours, PlayerState[] Theirs) Start(int k, (Vec2 At, Vec2 V)[] ours, (Vec2 At, Vec2 V)[] theirs)
        {
            var m = Ready(s => s.Seed = (uint)(900 + k), new MatchOptions { NoShiftChanges = true });
            var (home, away) = (Men(m, Side.Home), Men(m, Side.Away));
            void Set() { for (var i = 0; i < 5; i++) { Moving(home[i], ours[i].At, ours[i].V); Moving(away[i], theirs[i].At, theirs[i].V); } }
            Set();
            BringItIn(m, home);
            Set();
            Give(m, home[0]);
            return (m, new TeamAI(m.Players.Count, (uint)k), home, away);
        }

        private static void Run(Sim.Match m, TeamAI ai, double seconds, Func<bool> until)
        {
            var input = new TickInput();
            for (var t = 0; t < seconds * CoreInfo.TickRate && m.Phase == MatchPhase.Play; t++)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
                if (until()) return;
            }
        }

        private static Vec2 V(double x, double y) => new Vec2(x, y);

        /// <summary>A man past them all at centre, with a teammate waiting just short of the line and another open behind him.</summary>
        private static (Sim.Match M, TeamAI Ai, PlayerState[] Ours, PlayerState[] Theirs) Breakaway(int k, double mateAt) => Start(k,
            new[] { (V(-1, 1 - 0.2 * k), V(6, 0)), (V(mateAt, -8), V(0, 0)), (V(-8, 7), V(5, 0)), (V(-12, -5), V(4, 0)), (V(-15, 3), V(4, 0)) },
            new[] { (V(-6, 2), V(5, 0)), (V(-7, -4), V(5, 0)), (V(-12, 0), V(4, 0)), (V(-14, 6), V(4, 0)), (V(-14, -7), V(4, 0)) });

        [Fact]
        public void AManInTheClearGoesInAndShootsIt()
        {
            int shots = 0, slowed = 0;
            for (var k = 0; k < Tries; k++)
            {
                var (m, ai, ours, _) = Breakaway(k, Edge - 0.8);
                var slowest = 99.0;
                Run(m, ai, 6, () =>
                {
                    var c = ours[0];
                    if (m.Puck.Carrier == c.Index && c.Position.X > 2 && c.Position.X < GL - 12) slowest = Math.Min(slowest, c.Velocity.X / c.Skating.TopSpeed);
                    return m.Home.ShotAttempts > 0 || m.Puck.Carrier >= 0 && m.Puck.Carrier != c.Index;
                });
                if (m.Home.ShotAttempts > 0) shots++;
                if (slowest < 0.6) slowed++;
            }
            _out.WriteLine($"{shots} of {Tries} got a shot off, {slowed} slowed down on the way");
            Assert.True(shots >= Tries - 2, $"{shots} of {Tries} got a shot off");
            Assert.True(slowed <= 1, $"{slowed} of {Tries} slowed down with a teammate still onside");
        }

        [Fact]
        public void HeLetsAManWhoIsOverTheLineGetBackOut()
        {
            var offside = 0;
            for (var k = 0; k < Tries; k++)
            {
                var (m, ai, _, _) = Breakaway(k, Edge + 1.5);
                Run(m, ai, 4, () => m.Puck.Position.X > Edge + 2);
                if (m.Home.Offsides > 0) offside++;
            }
            Assert.True(offside <= 1, $"{offside} of {Tries} were offside");
        }

        [Fact]
        public void AManInTheLaneIsRead()
        {
            var m = Ready();
            var (home, away) = (Men(m, Side.Home), Men(m, Side.Away));
            for (var i = 0; i < 5; i++) { Moving(home[i], V(-20 - i, HW - 2), V(0, 0)); Moving(away[i], V(-20 - i, 2 - HW), V(0, 0)); }
            double Odds(double off)
            {
                Moving(away[0], V(6, off), V(0, 0));
                return Decisions.LaneOdds(m, Side.Home, V(0, 0), V(12, 0));
            }
            Assert.InRange(Odds(0), 0, 0.3);
            Assert.True(Odds(4.5) > 0.9, $"{Odds(4.5):0.00} with nobody near it");
        }

        [Fact]
        public void AManOpenWellUpTheIceGetsIt()
        {
            int up = 0, back = 0;
            for (var k = 0; k < Tries; k++)
            {
                var (m, ai, ours, _) = Start(k,
                    new[] { (V(-16, 4), V(2, 0)), (V(1, -6), V(3, 0)), (V(-15, -8), V(1, 0)), (V(-23, 5), V(0, 0)), (V(-22, -4), V(0, 0)) },
                    new[] { (V(-11.5, 6), V(-1, 0)), (V(-11, 1), V(-1, 0)), (V(-12, -8), V(-1, 0)), (V(8, 6), V(0, 0)), (V(10, 0), V(0, 0)) });
                Run(m, ai, 3, () => ai.LastPass.From == ours[0].Index && m.Puck.Carrier < 0);
                if (ai.LastPass.From != ours[0].Index) continue;
                if (ai.LastPass.To == ours[1].Index) up++;
                if (ours[0].Position.X - m.Players[ai.LastPass.To].Position.X > 2) back++;
            }
            _out.WriteLine($"up {up}, back {back} of {Tries}");
            Assert.True(up >= 0.75 * Tries, $"found him {up} of {Tries} times");
            Assert.True(back <= Tries / 4, $"passed it back {back} of {Tries} times");
        }

        [Fact]
        public void OnThePowerPlayAManAloneInTheSlotGetsIt()
        {
            int found = 0, tried = 0;
            for (var k = 0; k < Tries; k++)
            {
                var m = Ready(s => s.Seed = (uint)(500 + k), new MatchOptions { NoShiftChanges = true });
                var ai = new TeamAI(m.Players.Count, (uint)k);
                m.CallFoul(Skater(m, Side.Away), Infraction.Hooking);
                var input = new TickInput();
                for (var t = 0; t < 3000 && (m.Away.Box.Count == 0 || m.Phase != MatchPhase.Play); t++) { input.Clear(); ai.Produce(m, input); m.Step(input); }
                var (home, away) = (Men(m, Side.Home), Men(m, Side.Away));
                Assert.Equal((5, 4), (home.Length, away.Length));
                var at = new[] { V(18, 9.5), V(GL - 7, -1.5), V(10, 0), V(17, -9), V(GL - 1.5, 5) };
                for (var i = 0; i < 5; i++) Moving(home[i], at[i], V(0, 0));
                BringItIn(m, home);
                for (var i = 0; i < 5; i++) Moving(home[i], at[i], V(0, 0));
                // They've all gone to the puck side or the point, and the way to him is clear.
                var kill = new[] { V(15, 6.5), V(13, 1), V(14, -7.5), V(GL - 1.5, 2.8) };
                for (var i = 0; i < 4; i++) Moving(away[i], kill[i], V(0, 0));
                m.Puck.LastTouch = home[0].Index;
                Give(m, home[0]);
                if (!Decisions.IsOpen(m, home[0], home[1])) continue;
                tried++;
                Run(m, ai, 1.2, () => m.Puck.Carrier < 0);
                if (ai.LastPass.From == home[0].Index && ai.LastPass.To == home[1].Index) found++;
            }
            _out.WriteLine($"found him {found} of {tried}");
            Assert.True(tried >= Tries / 2 && found >= 0.6 * tried, $"found him {found} of {tried} times");
        }

        [Fact]
        public void ASideThatIsStrippedTurnsRound()
        {
            int men = 0, up = 0, tries = 0;
            for (var k = 0; k < Tries; k++)
            {
                var (m, ai, ours, theirs) = Start(k,
                    new[] { (V(14, 3), V(5, 0)), (V(12, -6), V(5, 0)), (V(10, 9), V(4, 0)), (V(4, 4), V(4, 0)), (V(2, -5), V(4, 0)) },
                    new[] { (V(22, 3), V(-2, 0)), (V(18, -4), V(0, 0)), (V(20, 7), V(0, 0)), (V(17, 9), V(0, 0)), (V(14, -8), V(0, 0)) });
                var ticks = 0;
                Run(m, ai, 0.2, () => ++ticks == 6);
                Assert.False(ai.JustLostIt(m, Side.Home));
                Give(m, theirs[0]);
                m.Puck.LastTouch = theirs[0].Index;
                ticks = 0;
                Run(m, ai, 2, () => ++ticks == 45 || m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side == Side.Home);
                if (ticks < 45) continue; // won straight back
                tries++;
                foreach (var p in ours.Where(p => !ai.IsChasing(p.Index) && Vec2.Distance(p.Position, m.Puck.Position.XY) > 4)) // the men round it are fighting for it
                {
                    men++;
                    if (p.Velocity.X > 0.5) up++;
                }
            }
            _out.WriteLine($"{up} of {men} men still going up the ice, {tries} tries");
            Assert.True(tries >= Tries / 2, $"{tries} tries");
            Assert.True(up <= 0.1 * men, $"{up} of {men} men still going up the ice three quarters of a second after losing it");
        }

        [Fact]
        public void TheFirstManGoesAllOutForALooseOneDeep()
        {
            for (var k = 0; k < 5; k++)
            {
                var (m, ai, ours, _) = Start(k,
                    new[] { (V(12, 5), V(3, 0)), (V(10, -6), V(3, 0)), (V(9, 0), V(3, 0)), (V(8.5, 8), V(0, 0)), (V(8.5, -8), V(0, 0)) },
                    // Nobody of theirs anywhere near it: that's no reason to stroll.
                    new[] { (V(-4, 3), V(0, 0)), (V(-5, -4), V(0, 0)), (V(-6, 0), V(0, 0)), (V(-8, 6), V(0, 0)), (V(-8, -7), V(0, 0)) });
                (m.Puck.Carrier, m.Puck.Velocity, m.Puck.Position, m.Puck.LastTouch) = (-1, Vec3.Zero, new Vec3(V(GL - 3, 9 - 4 * k), 0), -1);
                var n = 0;
                Run(m, ai, 0.4, () => ++n == 20);
                var first = ours.OrderBy(p => ai.Loose.SecondsFor(p.Index)).First();
                Assert.True(ai.IsChasing(first.Index) && Sim.Match.Hustling(first), $"puck at {m.Puck.Position}: {ai.RoleOf(first.Index, Side.Home)} at {first.Position}, {first.Velocity.Length:0.0} m/s");
            }
        }
    }
}
