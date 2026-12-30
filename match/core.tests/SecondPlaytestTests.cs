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
    /// <summary>
    /// Stage 15.8, from the owner's second playtest: go and get loose pucks, hold the blue line, don't stand on the puck,
    /// shoot from the point through traffic, tip shots, and help a person's aim near the net.
    /// </summary>
    public class SecondPlaytestTests
    {
        private readonly ITestOutputHelper _out;
        public SecondPlaytestTests(ITestOutputHelper output) => _out = output;

        private const double GL = RinkGeometry.GoalLineX, BL = RinkGeometry.BlueLineX;

        /// <summary>Everyone but these men off in the far corners, out of the way.</summary>
        private static void Clear(Sim.Match m, params PlayerState[] but)
        {
            var k = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && !but.Contains(p))) Place(p, new Vec2(-22 - k % 3, (k++ % 2 == 0 ? 1 : -1) * (RinkGeometry.HalfWidth - 1.5)), 0);
        }

        /// <summary>One shot from (x, y) by a man of ours, with a teammate in front of the net or not.</summary>
        private static Sim.Match Shoot(uint seed, Vec2 from, PadState? pad = null, bool person = false, int? hands = null)
        {
            var m = Ready(s => s.Seed = seed);
            var c = Skater(m, Side.Home);
            var t = Skater(m, Side.Home, 1);
            Clear(m, c, t);
            var net = RinkGeometry.Net(1).GoalCentre;
            Place(c, from, (net - from).Angle);
            var front = net + (from - net).Normalized() * 2.5;
            Give(m, c);
            m.Step(new TickInput()); // the puck is in the zone before his teammate is: he's onside
            Place(c, from, (net - from).Angle);
            if (hands is int h)
            {
                Place(t, front + new Vec2(0, 0.6), Math.PI);
                t.Setup.Skater!.Handling = h;
                t.Setup.Skater.OffIQ = h;
            }
            Give(m, c);
            var spot = pad?.AimAt is Vec2 at ? ShotPicker.Under(m, c, at) : ShotPicker.Rest(m, c, ShotPicker.OpenSide(m, c));
            var (aim, loft) = ShotPicker.Toward(m, c, spot, ActionKind.WristShot);
            var input = new TickInput();
            for (var k = 0; k < 90 && (k < 20 || m.Shot.Active); k++)
            {
                input.Clear();
                input.SetIntent(c.Index, new SkaterIntent(0, 0, 0, 0, person ? IntentButtons.Direct : IntentButtons.None).WithAction(ActionKind.WristShot, aim, loft));
                m.Step(input);
                if (hands != null) (t.Position, t.Velocity) = (front + new Vec2(0, 0.6), Vec2.Zero);
            }
            return m;
        }

        [Fact]
        public void AManInFrontTipsShotsAndGoodHandsTipMore()
        {
            const int N = 150;
            int Tips(int? hands)
            {
                var n = new int[N];
                System.Threading.Tasks.Parallel.For(0, N, k => n[k] = Shoot((uint)(k * 7919 + 1), new Vec2(BL + 3, 2), hands: hands).Tips);
                return n.Sum();
            }
            var (nobody, poor, good) = (Tips(null), Tips(35), Tips(95));
            _out.WriteLine($"tips of {N}: nobody there {nobody}, poor hands {poor}, good hands {good}");
            Assert.Equal(0, nobody);
            Assert.True(poor > 0, "anyone gets a piece of one sometimes");
            Assert.True(good > poor * 1.4, $"{good} against {poor}");
            Assert.True(good < N * 0.6, "but never most of them");
        }

        [Fact]
        public void AScreenedGoalieStopsLess()
        {
            double Q(int screens) => ShotQuality.Chance(15, 0.1, 38, screens, 0, false, 0.5, 0.5, 0.5);
            Assert.True(Q(1) > 1.7 * Q(0));
            Assert.True(Q(2) > Q(1));
        }

        [Fact]
        public void APersonsShotsInTheZoneHitTheNetMoreOftenThanUnaidedOnes()
        {
            const int N = 150;
            int OnNet(bool person)
            {
                var n = new int[N];
                System.Threading.Tasks.Parallel.For(0, N, k => n[k] = Shoot((uint)(k * 104729 + 1), new Vec2(GL - 11, -4), new PadState { AimAt = new Vec2(GL, 0.6) }, person).Home.Shots);
                return n.Sum();
            }
            var (aided, not) = (OnNet(true), OnNet(false));
            _out.WriteLine($"on net of {N}: aided {aided}, not {not}");
            Assert.True(aided > N * 0.75, $"{aided} of {N}");
            Assert.True(aided > not + N / 10, $"{aided} against {not}");
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void HisAimAlwaysGoesAtTheNetAndLeansToTheSideHePoints(int side)
        {
            var m = Ready();
            var who = side > 0 ? Side.Home : Side.Away;
            Assert.Equal(side, m.AttackSign(who));
            var p = Skater(m, who);
            Place(p, new Vec2(side * (GL - 12), 5), side > 0 ? 0 : Math.PI);
            Give(m, p);
            var net = RinkGeometry.Net(side).GoalCentre;
            var from = Decisions.ReleasePoint(p, ActionKind.WristShot);
            double Crosses(Vec2 at)
            {
                var (aim, _) = ShotPicker.Toward(m, p, ShotPicker.Under(m, p, at), ActionKind.WristShot);
                return from.Y + aim.Y * (net.X - from.X) / aim.X;
            }
            // Pointing well short of the net and off to either side of the line to it, straight at it, and even behind him.
            var way = (net - from).Normalized();
            var left = new Vec2(-way.Y, way.X) * side; // toward +Y
            Assert.InRange(Crosses(from + way * 5 + left * 3), 0.5, 0.75);
            Assert.InRange(Crosses(from + way * 5 - left * 3), -0.75, -0.5);
            Assert.InRange(Crosses(from + way * 5), -0.05, 0.05);
            Assert.InRange(Crosses(from + way * 5 + left * 0.5), 0.1, 0.4);
            Assert.InRange(Math.Abs(Crosses(from - way * 5 + left)), 0, 0.75);
            Assert.InRange(Crosses(new Vec2(net.X, -3)), -0.75, -0.5);
        }

        [Fact]
        public void TheNearestManGoesForALoosePuckWhateverHeWasDoing()
        {
            var m = Ready(null, new MatchOptions { NoShiftChanges = true });
            var ai = new TeamAI(m) { PuckDecisions = false, DefensivePlays = false };
            var input = new TickInput();
            void Step()
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
            }
            var home = m.OnIce(Side.Home).Where(p => !p.IsGoalie).ToList();
            foreach (var near in home)
            {
                for (var k = 0; k < home.Count; k++) Place(home[k], new Vec2(-12 + 4 * k, k % 2 == 0 ? 9 : -9));
                foreach (var p in m.OnIce(Side.Away).Where(p => !p.IsGoalie)) Place(p, new Vec2(-22, 3 * (p.Index % 5) - 6));
                (m.Puck.Carrier, m.Puck.Velocity, m.Puck.Position) = (-1, Vec3.Zero, new Vec3(new Vec2(0, 0), 0));
                for (var t = 0; t < 20; t++) Step();
                // The puck turns up beside another man.
                m.Puck.Carrier = -1;
                m.Puck.LastTouch = -1;
                m.Puck.Velocity = Vec3.Zero;
                m.Puck.Position = new Vec3(near.Position + new Vec2(0, near.Position.Y > 0 ? 3 : -3), 0);
                near.Velocity = Vec2.Zero;
                for (var t = 0; t < 24; t++) Step();
                Assert.True(ai.IsChasing(near.Index) || m.Puck.Carrier == near.Index, $"{near.Setup.Pos} {near.Index} at {near.Position} left it at {m.Puck.Position} (carrier {m.Puck.Carrier}): " + string.Join(", ", home.Select(h => $"{h.Index} {h.Setup.Pos} {h.Position} chasing {ai.IsChasing(h.Index)}")));
            }
        }

        [Fact]
        public void TheDefenceHoldsTheLineWithThePuckLooseInTheZone()
        {
            var f = new AttackFrame(1);
            foreach (var style in new[] { "balanced", "aggressive" })
                foreach (var r in new[] { Role.StrongD, Role.WeakD })
                    Assert.True(f.U(SystemsBook.Spot(r, Situation.Forecheck, new Contract.Tactics { Forecheck = style }, f, new Vec2(GL - 3, 9), 1)!.Value) > BL + 0.5, $"{style} {r}");
        }

        [Fact]
        public void CarriersDontStandOnThePuckAndSomeShotsComeFromThePoint()
        {
            const int N = 8;
            var got = new (int Stood, int Shots, int Far)[N];
            System.Threading.Tasks.Parallel.For(0, N, k =>
            {
                var setup = Fixtures.Setup(k % 2 == 0 ? "game-243" : "game-244");
                setup.Seed += (uint)k * 7919;
                var ai = new TeamAI(setup);
                var m = new Sim.Match(setup);
                var input = new TickInput();
                int run = 0, shot = -1;
                while (!m.IsOver)
                {
                    input.Clear();
                    ai.Produce(m, input);
                    m.Step(input);
                    var c = m.Phase == MatchPhase.Play && m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
                    run = c != null && !c.IsGoalie && c.Velocity.Length < 1.2 && c.Action == ActionKind.None && c.PinnedBy < 0 ? run + 1 : 0;
                    if (run == CoreInfo.TickRate) got[k].Stood++;
                    if (!m.Shot.Active || m.Shot.Tick == shot || m.InShootout) continue;
                    shot = m.Shot.Tick;
                    got[k].Shots++;
                    if (Vec2.Distance(m.Shot.From, RinkGeometry.Net(m.AttackSign(m.Shot.Side)).GoalCentre) > 12) got[k].Far++;
                }
            });
            var far = got.Sum(g => g.Far) / (double)got.Sum(g => g.Shots);
            _out.WriteLine($"stood still for a second {got.Average(g => g.Stood):0.0} times a game (it was 17); {far:P0} of shots from over 12 m");
            Assert.True(got.Average(g => g.Stood) < 3); // (held on the boards by a man isn't standing on it)
            Assert.InRange(far, 0.10, 0.40);
        }
    }
}
