using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Match.Tests
{
    /// <summary>Sticks, legs and arms that meet (stage 15.25), and the slider for how much it matters.</summary>
    public class LimbTests
    {
        private readonly ITestOutputHelper _out;
        public LimbTests(ITestOutputHelper output) => _out = output;

        private static Sim.Match Ready(double? contact, uint seed = 1)
        {
            var s = Fixtures.Setup(Fixtures.Regular);
            s.Seed = seed;
            s.Rules.Sliders.Contact = contact;
            var m = new Sim.Match(s, new MatchOptions { NoShiftChanges = true });
            var ai = new TeamAI(m);
            for (var t = 0; t < 2000 && m.Phase != MatchPhase.Play; t++)
            {
                var i = new TickInput();
                ai.Produce(m, i);
                m.Step(i);
            }
            var k = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie)) Put(p, new Vec2(-12 + 2.6 * k++, -11), Vec2.Zero, 0);
            m.Puck.Carrier = -1;
            m.Puck.Position = new Vec3(20, 9, 0);
            m.Puck.Velocity = Vec3.Zero;
            return m;
        }

        private static void Put(PlayerState p, Vec2 at, Vec2 going, double facing)
        {
            (p.Position, p.Velocity, p.Facing) = (at, going, facing);
            p.Blade = Stick.Target(p);
            p.BladeVelocity = Vec2.Zero;
            (p.Knock, p.Rocked, p.DownTicks, p.StumbleTicks, p.Action, p.HandOff) = (default, 0, 0, 0, ActionKind.None, 0);
            (p.Jarred, p.StickWait, p.LegWait) = (0, 0, 0);
        }

        private static PlayerState One(Sim.Match m, Side side) => m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == side);

        /// <summary>He sweeps his stick from one side to the other; how far it gets.</summary>
        private static double Swept(double contact, Action<Sim.Match, PlayerState> put)
        {
            var m = Ready(contact);
            var p = One(m, Side.Home);
            Put(p, new Vec2(0, 4), Vec2.Zero, 0);
            p.Blade = p.Position + new Vec2(1.0, -0.9);
            put(m, One(m, Side.Away));
            for (var t = 0; t < 20; t++)
            {
                var i = new TickInput();
                i.SetIntent(p.Index, SkaterIntent.Skate(Vec2.Zero, 0, IntentButtons.Stick).WithAction(ActionKind.None, new Vec2(0.6, 0.55 * p.Hand)));
                m.Step(i);
            }
            return p.Blade.Y - p.Position.Y;
        }

        [Fact]
        public void AStickStopsAtALeg()
        {
            void Leg(Sim.Match m, PlayerState o) => Put(o, new Vec2(0.9, 4.0 + Limbs.Stance), Vec2.Zero, Math.PI);
            var (through, stopped) = (Swept(0, Leg), Swept(1, Leg));
            _out.WriteLine($"swept to {through:0.00} m with nothing in the way, {stopped:0.00} m with a man's legs there");
            Assert.True(through > 0.5);
            Assert.True(stopped < 0.05, $"{stopped}");
        }

        [Fact]
        public void TwoSticksDontGoThroughEachOther()
        {
            // The other man faces him, his blade on the ice between them.
            void Stand(Sim.Match m, PlayerState o)
            {
                Put(o, new Vec2(2.4, 4), Vec2.Zero, Math.PI);
                o.Blade = new Vec2(1.0, 4);
            }
            var m = Ready(1);
            var (a, b) = (One(m, Side.Home), One(m, Side.Away));
            Put(a, new Vec2(0, 4), Vec2.Zero, 0);
            Stand(m, b);
            a.Blade = new Vec2(1.0, 3.4);
            var was = b.Blade.Y;
            var pushed = 0.0;
            for (var t = 0; t < 8; t++)
            {
                var i = new TickInput();
                i.SetIntent(a.Index, SkaterIntent.Skate(Vec2.Zero, 0, IntentButtons.Stick).WithAction(ActionKind.None, new Vec2(0.6, 0.6 * a.Hand)));
                m.Step(i);
                pushed = Math.Max(pushed, b.Blade.Y - was);
            }
            Assert.True(m.Clashes >= 1, "they meet");
            Assert.True(a.Jarred > 0 && b.Jarred > 0, "both feel it");
            Assert.True(pushed > 0.02, "and his is pushed aside");
        }

        [Fact]
        public void AnArmLeansOnAManBesideHim()
        {
            double Apart(double contact)
            {
                var m = Ready(contact);
                var (a, b) = (One(m, Side.Home), One(m, Side.Away));
                Put(a, new Vec2(0, 3), new Vec2(5, 0), 0);
                Put(b, new Vec2(0, 3 + a.Radius + b.Radius + 0.05), new Vec2(5, 0), 0);
                for (var t = 0; t < 30; t++)
                {
                    var i = new TickInput();
                    i.SetIntent(a.Index, SkaterIntent.Skate(new Vec2(1, 0), 0));
                    i.SetIntent(b.Index, SkaterIntent.Skate(new Vec2(1, 0), 0));
                    m.Step(i);
                }
                return Math.Abs(b.Position.Y - a.Position.Y);
            }
            var (none, some, more) = (Apart(0), Apart(1), Apart(2));
            _out.WriteLine($"half a second side by side: {none:0.000} m apart with it off, {some:0.000} at normal, {more:0.000} at the most");
            Assert.True(some > none + 0.02);
            Assert.True(more > some);
        }

        [Fact]
        public void TheSliderIsHowMuchItMatters()
        {
            var (off, normal, most) = (Game(0), Game(null), Game(2));
            _out.WriteLine($"off {off}\nnormal {normal}\nmost {most}");
            Assert.Equal(0, off.Clashes + off.Stumbles + off.Falls);
            Assert.True(normal.Clashes > 200);
            // Over an hour at normal: a man is put off balance now and then, and hardly ever goes down.
            Assert.InRange(normal.Stumbles, 4, 45);
            Assert.InRange(normal.Falls, 0, 7);
            Assert.True(most.Stumbles + most.Falls > normal.Stumbles + normal.Falls);
            // What it's for: sticks aren't in other people's legs.
            Assert.True(normal.Inside < off.Inside * 0.25, $"{normal.Inside:P2} against {off.Inside:P2}");
        }

        private readonly record struct Told(int Clashes, int Stumbles, int Falls, double Inside);

        /// <summary>An hour of play in eight short games, and the share of the men near an opponent whose stick is well inside one of his legs.</summary>
        private static Told Game(double? contact)
        {
            var (told, near, inside) = (new Told(), 0, 0);
            var all = new object();
            System.Threading.Tasks.Parallel.For(1, 9, seed =>
            {
                var (near_, inside_) = (0, 0);
                var s = Fixtures.Setup(Fixtures.Regular);
                (s.Seed, s.Rules.Sliders.Contact, s.Rules.PeriodSeconds) = ((uint)seed, contact, 150);
                var m = new Sim.Match(s);
                var ai = new TeamAI(m);
                var i = new TickInput();
                while (!m.IsOver)
                {
                    i.Clear();
                    ai.Produce(m, i);
                    m.Step(i);
                    if (m.Phase != MatchPhase.Play || m.Tick % 5 != 0) continue;
                    var men = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.DownTicks == 0).ToList();
                    foreach (var p in men)
                        foreach (var q in men)
                        {
                            if (p.Side == q.Side || Vec2.Distance(p.Position, q.Position) > 2) continue;
                            near_++;
                            var stick = new Limbs.Shaft(Limbs.Hand(p, p.Position, p.Blade), p.Blade);
                            for (var k = 0; k < 2; k++)
                                if (Limbs.Against(stick, Limbs.Skate(q, k), Limbs.Leg, 0, Limbs.KneeHigh, out _, out _, out var deep) && deep > 0.04) { inside_++; break; }
                        }
                }
                lock (all)
                {
                    told = new Told(told.Clashes + m.Clashes, told.Stumbles + m.LimbStumbles, told.Falls + m.LimbFalls, 0);
                    (near, inside) = (near + near_, inside + inside_);
                }
            });
            return told with { Inside = inside / (double)near };
        }

        [Fact]
        public void AStateSavedInTheMiddleGoesOnTheSame()
        {
            var s = Fixtures.Setup(Fixtures.Regular);
            s.Rules.Sliders.Contact = 1.5;
            var back = ContractJson.ReadSetup(ContractJson.Write(s));
            Assert.Equal(1.5, back.Rules.Sliders.Contact);
            s.Rules.Sliders.Contact = null;
            Assert.DoesNotContain("contact", ContractJson.Write(s));
            var p = new PlayerState(0, Side.Home, s.Home.Players[0], false) { Jarred = 0.4, StickWait = 3, LegWait = 7 };
            var bytes = new MemoryStream();
            p.Write(new BinaryWriter(bytes));
            bytes.Position = 0;
            var q = new PlayerState(0, Side.Home, s.Home.Players[0], false);
            q.Read(new BinaryReader(bytes));
            Assert.Equal((0.4, 3, 7), (q.Jarred, q.StickWait, q.LegWait));
            Assert.Equal(bytes.Length, bytes.Position);
        }
    }
}
