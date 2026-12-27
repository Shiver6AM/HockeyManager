using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 3: the puck in flight, bounces off the rink and the net.</summary>
    public class PuckPhysicsTests
    {
        private const double Mph = 0.44704;

        /// <summary>
        /// Stage 3's exit check: a million random shots, from anywhere on the ice in any direction,
        /// speed and angle, never leave the rink except over the glass, never sink into the ice, and
        /// never get into a goal except through its mouth.
        /// </summary>
        [Fact]
        public void AMillionRandomShotsOnlyLeaveTheRinkOverTheGlass()
        {
            const int shots = 1_000_000;
            var failures = 0;
            string? first = null;
            var overGlass = 0;
            var inNets = 0;
            Parallel.For(0, shots, i =>
            {
                var rng = new Rng((uint)i * 2654435761u + 17);
                Vec2 start;
                do start = new Vec2(rng.Range(-RinkGeometry.HalfLength, RinkGeometry.HalfLength), rng.Range(-RinkGeometry.HalfWidth, RinkGeometry.HalfWidth));
                while (!RinkGeometry.Contains(start, 0.3) || RinkGeometry.Net(1).Contains(new Vec3(start, 0.01)) || RinkGeometry.Net(-1).Contains(new Vec3(start, 0.01))
                       || Math.Abs(Math.Abs(start.X) - RinkGeometry.GoalLineX) < NetGeometry.Depth + 0.2 && Math.Abs(start.Y) < 1.2);
                var speed = rng.Range(3, 50);
                var yaw = rng.Range(-Math.PI, Math.PI);
                var lift = rng.Range(-0.2, 1.2);
                var pos = new Vec3(start, rng.Range(0, 1.5));
                var vel = new Vec3(Vec2.FromAngle(yaw) * (speed * Math.Cos(lift)), speed * Math.Sin(lift));
                var inNet = false;
                for (var t = 0; t < 900; t++)
                {
                    var c = PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt);
                    string? bad = null;
                    if ((c & PuckContact.OutOfPlay) != 0)
                    {
                        if (pos.Z < PuckPhysics.GlassTop(pos.XY)) bad = "out of play below the glass";
                        else Interlocked.Increment(ref overGlass);
                    }
                    else if (RinkGeometry.BoardDistance(pos.XY) > PuckState.Radius + 1e-9 && pos.Z < PuckPhysics.GlassTop(pos.XY)) bad = "through the boards";
                    if (pos.Z < -1e-9) bad = "under the ice";
                    if (!inNet && (RinkGeometry.Net(1).Contains(pos) || RinkGeometry.Net(-1).Contains(pos))) bad = "into the goal through the frame";
                    if (double.IsNaN(pos.X + pos.Y + pos.Z + vel.X + vel.Y + vel.Z)) bad = "NaN";
                    if (bad != null)
                    {
                        if (Interlocked.Increment(ref failures) == 1) first = $"shot {i}: {bad} at tick {t}, {pos}";
                        return;
                    }
                    if ((c & PuckContact.OutOfPlay) != 0) return;
                    if (inNet)
                    {
                        Interlocked.Increment(ref inNets);
                        return;
                    }
                    if (pos.Z == 0 && vel.XY.Length < 0.3) return;
                }
            });
            Assert.True(failures == 0, $"{failures} shots misbehaved; first: {first}");
            Assert.True(overGlass > 1000, $"only {overGlass} went over the glass");
            Assert.True(inNets > 100, $"only {inNets} went in");
        }

        private static (PuckContact all, bool inNet, Vec3 vel, double speedAfterContact) ShootAt(Vec3 from, Vec3 target, double speed, PuckContact watch, int ticks = 120)
        {
            var dir = target - from;
            var len = dir.Length;
            var pos = from;
            // Aim so it reaches the target's height: ignore the small drop over a few metres, then correct for gravity.
            var flight = len / speed;
            var vel = new Vec3(dir.X / len * speed, dir.Y / len * speed, dir.Z / len * speed + PuckPhysics.Gravity * flight / 2);
            var inNet = false;
            var all = PuckContact.None;
            var after = -1.0;
            for (var t = 0; t < ticks; t++)
            {
                var c = PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt);
                if ((c & watch) != 0 && after < 0 && !inNet) after = vel.Length;
                all |= c;
                if (inNet || (c & PuckContact.OutOfPlay) != 0) break;
            }
            return (all, inNet, vel, after);
        }

        /// <summary>The owner's playtest: pucks slowed on an invisible wall at the goal line. Nothing touches it until the mesh does.</summary>
        [Fact]
        public void AGoalKeepsItsSpeedOverTheLine()
        {
            var rng = new Random(5);
            for (var i = 0; i < 2000; i++)
            {
                var speed = 4 + 40 * rng.NextDouble();
                var pos = new Vec3(RinkGeometry.GoalLineX - 1 - rng.NextDouble(), rng.NextDouble() - 0.5, 0);
                var vel = new Vec3(speed, 0, 0);
                var inNet = false;
                var deepest = 0.0;
                for (var t = 0; t < 90; t++)
                {
                    PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt);
                    var past = pos.X - RinkGeometry.GoalLineX;
                    if (inNet && past < NetGeometry.Depth * 0.5) Assert.True(vel.Length > 0.7 * speed, $"{speed:0.0} m/s in, {vel.Length:0.0} at {past:0.00} m past the line");
                    deepest = Math.Max(deepest, past);
                }
                Assert.True(inNet);
                Assert.True(deepest > NetGeometry.Depth * 0.8, $"{speed:0.0} m/s only got {deepest:0.00} m in");
            }
        }

        [Fact]
        public void PostsRingOutAndSometimesIn()
        {
            var net = RinkGeometry.Net(1);
            var post = net.LeftPost;
            var from = new Vec3(net.GoalCentre.X - 9, 1.5, 0.05);
            int outs = 0, ins = 0;
            // Sweep the aim across the post, from just outside it to just inside.
            for (var k = -12; k <= 12; k++)
            {
                var y = post.Y + k * 0.006;
                var (all, inNet, _, after) = ShootAt(from, new Vec3(post.X, y, 0.3), 35, PuckContact.Post);
                if ((all & PuckContact.Post) == 0) continue;
                if (after >= 0) Assert.InRange(after, 0.3 * 35, 0.98 * 35); // it rings: loses some speed, keeps most
                if (inNet) ins++;
                else outs++;
            }
            Assert.True(outs > 0, "no post shot rang out");
            Assert.True(ins > 0, "no post shot rang in");
        }

        [Fact]
        public void TheCrossbarSendsShotsUpOrDown()
        {
            var net = RinkGeometry.Net(-1);
            var from = new Vec3(net.GoalCentre.X + 8, 0, 0.0);
            int over = 0, down = 0;
            for (var k = -10; k <= 10; k++)
            {
                var z = NetGeometry.Height + k * 0.004;
                var (all, inNet, vel, after) = ShootAt(from, new Vec3(net.GoalCentre.X, 0.2, z), 38, PuckContact.Crossbar);
                if ((all & PuckContact.Crossbar) == 0) continue;
                if ((all & PuckContact.Glass) != 0 && after < 5) continue; // over the bar, and dropped on it coming back off the glass
                if (after >= 0 && !inNet) Assert.True(after > 0.25 * 38 && after < 0.99 * 38, $"k {k}: {after}, {all}, {vel}"); // (the mesh stops one that goes in)
                if (inNet) down++;
                else over++;
            }
            Assert.True(over > 0, "nothing deflected out off the bar");
            Assert.True(down > 0, "nothing went in off the bar");
        }

        [Fact]
        public void TheMeshCatchesAShotAndTheOutsideOfTheNetDoesNot()
        {
            var net = RinkGeometry.Net(1);
            var (all, inNet, vel, _) = ShootAt(new Vec3(net.GoalCentre.X - 10, 0, 0), new Vec3(net.GoalCentre.X, 0.4, 0.6), 40, PuckContact.EnteredNet);
            Assert.True(inNet);
            Assert.True((all & PuckContact.EnteredNet) != 0);

            // From behind the net, at the back of it: it bounces off.
            var behind = new Vec3(net.GoalCentre.X + NetGeometry.Depth + 1.5, 0, 0);
            var (all2, inNet2, vel2, _) = ShootAt(behind, new Vec3(net.GoalCentre.X, 0, 0.3), 20, PuckContact.NetOutside, 30);
            Assert.False(inNet2);
            Assert.True((all2 & PuckContact.NetOutside) != 0);
        }

        [Fact]
        public void BoardsAreLivelierThanGlassAndAHighPuckGoesOver()
        {
            // Straight at the side boards, low and high.
            double Bounce(double z)
            {
                var pos = new Vec3(0, RinkGeometry.HalfWidth - 2, z);
                var vel = new Vec3(0, 20, 0);
                var inNet = false;
                for (var t = 0; t < 30; t++)
                {
                    // Hold the height so gravity doesn't change which surface it meets.
                    PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt);
                    pos = new Vec3(pos.X, pos.Y, z);
                    vel = new Vec3(vel.X, vel.Y, 0);
                    if (vel.Y < 0) return -vel.Y / 20;
                }
                return double.NaN;
            }
            var boards = Bounce(0.3);
            var glass = Bounce(RinkGeometry.BoardHeight + 0.5);
            Assert.True(boards > glass, $"boards {boards:0.00}, glass {glass:0.00}");

            // A flip from near the boards that clears the glass is out of play.
            var p = new Vec3(10, RinkGeometry.HalfWidth - 3, 0);
            var v = new Vec3(0, 12, 12);
            var n = false;
            var outOfPlay = false;
            for (var t = 0; t < 120 && !outOfPlay; t++) outOfPlay = (PuckPhysics.Step(ref p, ref v, ref n, CoreInfo.Dt) & PuckContact.OutOfPlay) != 0;
            Assert.True(outOfPlay);
        }

        [Fact]
        public void ASlidingPuckSlowsAndStops()
        {
            var pos = new Vec3(-20, 0, 0);
            var vel = new Vec3(10, 0, 0);
            var inNet = false;
            var t = 0;
            for (; t < 60 * 60 && vel.XY.Length > 0; t++) PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt);
            // A 10 m/s pass on clean ice keeps going a long way.
            Assert.True(pos.X - -20 > 60 || t < 3600, "it should travel or stop");
            Assert.True(vel.XY.Length < 10);
        }
    }

    /// <summary>Stage 3: skating, bodies, sticks, puck control and actions inside a real match.</summary>
    public class SkaterPhysicsTests
    {
        private readonly Xunit.Abstractions.ITestOutputHelper _out;

        public SkaterPhysicsTests(Xunit.Abstractions.ITestOutputHelper output) => _out = output;

        private const double Mph = 0.44704;

        /// <summary>A match at the start of play with every skater parked out of the way along the far boards.</summary>
        internal static Sim.Match Ready(Action<MatchSetup>? edit = null, MatchOptions? options = null)
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            edit?.Invoke(setup);
            var m = new Sim.Match(setup, options ?? new MatchOptions { NoShiftChanges = true });
            while (m.Phase != MatchPhase.Play) m.Step(new TickInput());
            var k = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie))
            {
                p.Position = new Vec2(-20 + 4 * k++, -RinkGeometry.HalfWidth + 1.5);
                p.Velocity = Vec2.Zero;
                p.Facing = 0;
                p.Blade = Stick.Target(p);
                p.LiftedTicks = p.StumbleTicks = 0; // the draw is over
            }
            m.Puck.Carrier = m.Puck.LastTouch = m.Puck.ReleasedBy = -1;
            m.Puck.Position = new Vec3(0, 15, 0);
            m.Puck.Velocity = Vec3.Zero;
            return m;
        }

        /// <summary>The setup of the first skater at this position who starts on the ice, to edit before the match is built.</summary>
        internal static PlayerSetup OnIce(MatchSetup s, Side side, string pos)
        {
            var m = new Sim.Match(s);
            while (m.Phase != MatchPhase.Play) m.Step(new TickInput());
            var id = m.Players.First(p => p.OnIce && p.Side == side && p.Setup.Pos == pos).Id;
            return (side == Side.Home ? s.Home : s.Away).Players.First(p => p.Id == id);
        }

        internal static PlayerState Skater(Sim.Match m, Side side, int k = 0) => m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == side).ElementAt(k);

        internal static void Place(PlayerState p, Vec2 at, double facing = 0)
        {
            p.Position = at;
            p.Velocity = Vec2.Zero;
            p.Facing = facing;
            p.Blade = Stick.Target(p);
        }

        internal static void Give(Sim.Match m, PlayerState p)
        {
            m.Puck.Carrier = p.Index;
            m.Puck.Position = new Vec3(p.Blade, 0);
            m.Puck.Velocity = Vec3.Zero;
        }

        private static void Run(Sim.Match m, int ticks, Func<int, TickInput>? input = null)
        {
            for (var t = 0; t < ticks; t++) m.Step(input?.Invoke(t) ?? new TickInput());
        }

        private static TickInput Intent(PlayerState p, SkaterIntent i)
        {
            var t = new TickInput();
            t.SetIntent(p.Index, i);
            return t;
        }

        private static double TopSpeed(double skating, double energy = 100)
        {
            var m = Ready(s => OnIce(s, Side.Home, "C").Skater!.Skating = skating);
            var p = m.Players.First(q => q.OnIce && q.Side == Side.Home && q.Setup.Pos == "C");
            Place(p, new Vec2(-25, 8)); // clear of the nets
            p.Energy = energy;
            var best = 0.0;
            Run(m, 300, t =>
            {
                if (p.Position.X > 22) return new TickInput();
                return Intent(p, SkaterIntent.Skate(new Vec2(1, 0), 1, IntentButtons.Hustle));
            });
            // Speed after a long straight sprint.
            Place(p, new Vec2(-28, 8));
            p.Energy = energy;
            for (var t = 0; t < 240; t++)
            {
                m.Step(Intent(p, SkaterIntent.Skate(new Vec2(1, 0), 1, IntentButtons.Hustle)));
                p.Energy = energy;
                best = Math.Max(best, p.Velocity.Length);
            }
            return best;
        }

        /// <summary>Stage 15.5: a goal frame stops a man skating straight at it, from any side, and the AI goes round it.</summary>
        [Fact]
        public void SkatersGoRoundTheNetNotThroughIt()
        {
            var net = RinkGeometry.Net(1);
            Vec2 At(double behind, double y) => new Vec2(RinkGeometry.GoalLineX + behind, y);
            foreach (var (from, to) in new[] { (At(2.2, 0.1), At(-4, 0)), (At(0.5, 3), At(0.5, -3)), (At(-4, 0.2), At(2.2, 0)), (At(2.0, 1.4), At(-1.2, -0.6)) })
            {
                foreach (var ai in new[] { false, true })
                {
                    var m = Ready();
                    var p = Skater(m, Side.Home);
                    Place(p, from);
                    var there = -1;
                    for (var t = 0; t < 300 && there < 0; t++)
                    {
                        var go = SkaterIntent.Skate(to - p.Position, 0.8);
                        m.Step(Intent(p, ai ? AI.Steering.RoundNet(p, go, to) : go));
                        var room = net.Outside(p.Position, 0, true, out _, out _, out _);
                        Assert.True(room > Sim.Match.NetRoom - 1e-6, $"{from} to {to}: {room:0.00} m from the frame at tick {t}");
                        if (Vec2.Distance(p.Position, to) < 0.8) there = t;
                    }
                    if (ai) Assert.True(there is >= 0 and < 300, // (the goalie on his post is in the short way across)
                         $"{from} to {to}: {there}, he got to {p.Position}");
                }
            }
        }

        [Fact]
        public void BetterSkatersAreFasterAndFatigueSlowsEveryone()
        {
            var slow = TopSpeed(45);
            var fast = TopSpeed(95);
            var tired = TopSpeed(95, energy: 20);
            Assert.True(fast > slow + 1.5, $"fast {fast:0.00} vs slow {slow:0.00}");
            Assert.True(tired < fast * 0.9, $"tired {tired:0.00} vs fresh {fast:0.00}");
            // NHL skaters at full stride: roughly 27-38 km/h.
            Assert.InRange(slow, 7.0, 10.6);
            Assert.InRange(fast, 7.0, 10.6);
        }

        [Fact]
        public void BackwardIsSlowerAndFacesTheOtherWay()
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            Place(p, new Vec2(-25, 0), Math.PI);
            Run(m, 240, _ => Intent(p, SkaterIntent.Skate(new Vec2(1, 0), 1, IntentButtons.Backskate)));
            Assert.InRange(p.Velocity.Length, 0.55 * p.Skating.TopSpeed, 0.7 * p.Skating.TopSpeed);
            Assert.True(Math.Cos(p.Facing) < -0.95, "he should face back the way he came");
        }

        [Fact]
        public void TurnsAreWiderAtSpeedAndStopsTakeDistance()
        {
            var lim = new SkatingLimits(Fixtures.Setup(Fixtures.Regular).Home.Players.First(p => p.Pos == "C"));
            Assert.True(lim.TurnRadius(9, 100) > lim.TurnRadius(4, 100) * 4);
            // From full speed, a hockey stop takes a few metres.
            Assert.InRange(lim.StoppingDistance(lim.TopSpeed, 100), 3.0, 9.0);

            // Measured on the ice: a U-turn from full speed covers more ground across than one from half speed.
            double TurnWidth(double effort)
            {
                var m = Ready();
                var p = Skater(m, Side.Home);
                Place(p, new Vec2(-25, -5));
                Run(m, 150, _ => Intent(p, SkaterIntent.Skate(new Vec2(1, 0), effort)));
                var x0 = p.Position.X;
                Run(m, 150, _ => Intent(p, SkaterIntent.Skate(new Vec2(-0.2, 1), effort)));
                return p.Position.X - x0;
            }
            // The faster skater carries further along x before he has turned.
            Assert.True(TurnWidth(1.0) > TurnWidth(0.4) + 1.0);

            // Measured: stopping from full speed.
            var mm = Ready();
            var s = Skater(mm, Side.Home);
            Place(s, new Vec2(-28, 0));
            Run(mm, 240, _ => Intent(s, SkaterIntent.Skate(new Vec2(1, 0), 1)));
            var x0 = s.Position.X;
            var v0 = s.Velocity.Length;
            Run(mm, 120, _ => Intent(s, SkaterIntent.Skate(new Vec2(-1, 0), 1)));
            var stopped = mm.Players[s.Index];
            Assert.True(stopped.Position.X - x0 < s.Skating.StoppingDistance(v0, 100) + 1.5 || stopped.Velocity.X < 0);
        }

        /// <summary>
        /// From the owner's playtest: the skater a person steers must go where he's told. At speed, a new
        /// direction is taken up in half a second or so, and turning right round is stop-and-go rather than
        /// a wide loop. The same request from the AI keeps real momentum.
        /// </summary>
        [Theory]
        [InlineData(45, 0.3)]
        [InlineData(90, 0.55)]
        [InlineData(130, 0.75)]
        [InlineData(180, 1.0)]
        public void ASkaterAPersonSteersGoesWhereHeIsTold(int degrees, double within)
        {
            (double time, double drift, double faced) Turn(IntentButtons b)
            {
                var m = Ready();
                var p = Skater(m, Side.Home);
                Place(p, new Vec2(-15, -4));
                void Clear() // nobody in his way
                {
                    foreach (var q in m.Players.Where(q => q.OnIce && q != p && !q.IsGoalie)) Place(q, new Vec2(-27 + q.Index % 10, 12));
                    m.Puck.Position = new Vec3(-28, 0, 0);
                    m.Puck.Velocity = Vec3.Zero;
                }
                for (var t = 0; t < 120; t++) { Clear(); m.Step(Intent(p, SkaterIntent.Skate(new Vec2(1, 0), 1, b))); }
                Assert.True(p.Velocity.Length > 5, $"only {p.Velocity.Length:0.0} m/s");
                var from = p.Position;
                var want = Vec2.FromAngle(degrees * Math.PI / 180);
                double time = -1, faced = -1, drift = 0;
                for (var t = 1; t <= 180 && time < 0; t++)
                {
                    Clear();
                    m.Step(Intent(p, SkaterIntent.Skate(want, 1, b)));
                    drift = Math.Max(drift, p.Position.X - from.X);
                    if (faced < 0 && Math.Abs(Skating.AngleBetween(Vec2.FromAngle(p.Facing), want)) < 0.35) faced = t / 60.0;
                    if (p.Velocity.Length > 1.5 && Math.Abs(Skating.AngleBetween(p.Velocity, want)) < 0.35) time = t / 60.0;
                }
                return (time, drift, faced);
            }
            var person = Turn(IntentButtons.Direct);
            var ai = Turn(IntentButtons.None);
            _out.WriteLine($"{degrees} deg: person {person.time:0.00}s (faces it in {person.faced:0.00}s, {person.drift:0.0} m on), AI {ai.time:0.00}s ({ai.drift:0.0} m on)");
            Assert.InRange(person.time, 0, within);
            Assert.InRange(person.faced, 0, 0.5);
            Assert.True(ai.time < 0 || person.time < ai.time);
        }

        [Fact]
        public void BodiesDontOverlapAndTheHeavierManWinsTheCollision()
        {
            var m = Ready(s =>
            {
                OnIce(s, Side.Home, "C").WeightLb = 240;
                OnIce(s, Side.Away, "C").WeightLb = 170;
            });
            var big = m.Players.First(p => p.OnIce && p.Side == Side.Home && p.Setup.Pos == "C");
            var small = m.Players.First(p => p.OnIce && p.Side == Side.Away && p.Setup.Pos == "C");
            Place(big, new Vec2(-6, 0), 0);
            Place(small, new Vec2(6, 0), Math.PI);
            for (var t = 0; t < 120; t++)
            {
                var input = new TickInput();
                input.SetIntent(big.Index, SkaterIntent.Skate(new Vec2(1, 0), 1));
                input.SetIntent(small.Index, SkaterIntent.Skate(new Vec2(-1, 0), 1));
                m.Step(input);
                foreach (var a in m.Players.Where(p => p.OnIce))
                    foreach (var b in m.Players.Where(p => p.OnIce && p.Index > a.Index))
                        Assert.True(Vec2.Distance(a.Position, b.Position) >= a.Radius + b.Radius - 0.02, $"{a.Id} and {b.Id} overlap");
            }
            // After the meeting, the big man has pushed the small one back past where they met.
            Assert.True(big.Position.X > 0, $"big {big.Position}, small {small.Position}");
        }

        [Fact]
        public void AHardBodyCheckKnocksALighterManDown()
        {
            int downs = 0;
            var dbg = "";
            for (uint seed = 0; seed < 20; seed++)
            {
                var m = Ready(s =>
                {
                    s.Seed = 77 + seed;
                    var h = OnIce(s, Side.Home, "D");
                    h.WeightLb = 235;
                    h.Skater!.Checking = 95;
                    var a = OnIce(s, Side.Away, "C");
                    a.WeightLb = 170;
                    a.Skater!.Checking = 40;
                });
                var hitter = m.Players.First(p => p.OnIce && p.Side == Side.Home && p.Setup.Pos == "D");
                var target = m.Players.First(p => p.OnIce && p.Side == Side.Away && p.Setup.Pos == "C");
                Place(hitter, new Vec2(-14, 0), 0);
                Place(target, new Vec2(0, 0), 0);
                var checkAt = -1;
                for (var t = 0; t < 300; t++)
                {
                    var input = new TickInput();
                    var near = Vec2.Distance(hitter.Position, target.Position) < 3.5;
                    if (near && checkAt < 0) checkAt = t;
                    var action = checkAt >= 0 ? ActionKind.BodyCheck : ActionKind.None;
                    input.SetIntent(hitter.Index, SkaterIntent.Skate(target.Position - hitter.Position, 1, IntentButtons.Hustle).WithAction(action, Vec2.Zero));
                    m.Step(input);
                    if (target.DownTicks > 0) break;
                }
                if (target.DownTicks > 0) downs++;
                dbg = $"checkAt {checkAt} hitter {hitter.Position} {hitter.Action}/{hitter.ActionPhase} landed {hitter.ActionLanded} target {target.Position} masses {hitter.Mass:0}/{target.Mass:0} phase {m.Phase}";
            }
            Assert.True(downs >= 10, $"only {downs}/20 hard hits knocked him down; {dbg}");
        }

        [Fact]
        public void TheBladeIsOnTheShootingSideAndReachGrowsWithHeight()
        {
            var m = Ready(s =>
            {
                OnIce(s, Side.Home, "C").Shoots = "L";
                OnIce(s, Side.Away, "C").Shoots = "R";
            });
            var left = m.Players.First(p => p.OnIce && p.Side == Side.Home && p.Setup.Pos == "C");
            var right = m.Players.First(p => p.OnIce && p.Side == Side.Away && p.Setup.Pos == "C");
            Place(left, new Vec2(0, 0), 0);
            Place(right, new Vec2(0, 8), 0);
            Assert.True(left.Blade.Y > left.Position.Y, "a left shot carries on his left (+y when facing +x)");
            Assert.True(right.Blade.Y < right.Position.Y, "a right shot carries on his right");
            var tall = new PlayerSetup { HeightIn = 78 };
            var small = new PlayerSetup { HeightIn = 68 };
            Assert.True(Stick.Reach(tall) > Stick.Reach(small));

            // Skating, the blade follows the body.
            Run(m, 60, _ => Intent(left, SkaterIntent.Skate(new Vec2(0, -1), 1)));
            Assert.True(Vec2.Distance(left.Blade, left.Position) < left.Reach + 0.05);
        }

        private static double MeanWobble(double handling, uint seed)
        {
            var m = Ready(s =>
            {
                s.Seed = seed;
                OnIce(s, Side.Home, "C").Skater!.Handling = handling;
            });
            var c = m.Players.First(p => p.OnIce && p.Side == Side.Home && p.Setup.Pos == "C");
            Place(c, new Vec2(-20, 0));
            Give(m, c);
            var total = 0.0;
            var n = 0;
            for (var t = 0; t < 240 && m.Puck.Carrier == c.Index; t++)
            {
                m.Step(Intent(c, SkaterIntent.Skate(new Vec2(1, 0.1 * Math.Sin(t / 20.0)), 1)));
                total += Vec2.Distance(m.Puck.Position.XY, c.Blade);
                n++;
            }
            return n == 0 ? double.MaxValue : total / n;
        }

        [Fact]
        public void ACarriedPuckWobblesLessForGoodHandlers()
        {
            var good = MeanWobble(95, 5);
            var poor = MeanWobble(40, 5);
            Assert.True(good < poor, $"good {good:0.000} vs poor {poor:0.000}");
            Assert.True(good < 0.1);
        }

        [Fact]
        public void PressureAndSpeedMakeAPoorHandlerLoseThePuck()
        {
            var lost = 0;
            var dbg = "";
            for (uint seed = 0; seed < 10; seed++)
            {
                var m = Ready(s =>
                {
                    s.Seed = 300 + seed;
                    OnIce(s, Side.Home, "C").Skater!.Handling = 35;
                });
                var c = m.Players.First(p => p.OnIce && p.Side == Side.Home && p.Setup.Pos == "C");
                var d = Skater(m, Side.Away);
                Place(c, new Vec2(-20, 0));
                Give(m, c);
                for (var t = 0; t < 180 && m.Puck.Carrier == c.Index; t++)
                {
                    // A defender skates alongside, stick on the puck.
                    d.Position = c.Position + new Vec2(0.6, -1.2);
                    d.Velocity = c.Velocity;
                    d.Blade = m.Puck.Position.XY + new Vec2(0.3, 0);
                    m.Step(Intent(c, SkaterIntent.Skate(new Vec2(1, 0), 1)));
                }
                if (m.Puck.Carrier != c.Index) lost++;
                dbg = $"amp {m.WobbleAmplitude(c):0.000} v {c.Velocity} phase {m.Phase} carrier {m.Puck.Carrier}/{c.Index} handling {c.Setup.Skater!.Handling} tick {m.Tick}";
            }
            Assert.True(lost >= 3, $"lost it {lost}/10 times; {dbg}");
        }

        [Fact]
        public void ALoosePuckIsPickedUpWithinReach()
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            Place(p, new Vec2(0, 0), 0);
            m.Puck.Position = new Vec3(p.Blade + new Vec2(0.15, 0), 0);
            m.Puck.Velocity = Vec3.Zero;
            m.Step(new TickInput());
            Assert.Equal(p.Index, m.Puck.Carrier);

            // Out of reach: it stays loose.
            var m2 = Ready();
            var q = Skater(m2, Side.Home);
            Place(q, new Vec2(0, 0), 0);
            m2.Puck.Position = new Vec3(q.Position + new Vec2(4, 0), 0);
            m2.Step(new TickInput());
            Assert.Equal(-1, m2.Puck.Carrier);
        }

        [Fact]
        public void APassReachesAStillTeammate()
        {
            var m = Ready();
            var passer = Skater(m, Side.Home, 0);
            var mate = Skater(m, Side.Home, 1);
            Place(passer, new Vec2(-10, 0), 0);
            Place(mate, new Vec2(5, 3), Math.PI);
            Give(m, passer);
            var aim = mate.Blade - passer.Blade;
            for (var t = 0; t < 120 && m.Puck.Carrier != mate.Index; t++)
            {
                var action = t < 2 ? ActionKind.ForehandPass : ActionKind.None;
                m.Step(Intent(passer, SkaterIntent.Idle.WithAction(action, aim.Normalized() * 0.6)));
                mate.Velocity = Vec2.Zero;
            }
            Assert.Equal(mate.Index, m.Puck.Carrier);
        }

        [Fact]
        public void ASaucerPassLeavesTheIceAndLandsFlat()
        {
            var m = Ready();
            var passer = Skater(m, Side.Home, 0);
            Place(passer, new Vec2(-10, 0), 0);
            Give(m, passer);
            var maxZ = 0.0;
            var landed = false;
            for (var t = 0; t < 90; t++)
            {
                m.Step(Intent(passer, SkaterIntent.Idle.WithAction(t < 2 ? ActionKind.SaucerPass : ActionKind.None, new Vec2(0.7, 0), 0.4)));
                maxZ = Math.Max(maxZ, m.Puck.Position.Z);
                if (maxZ > 0.1 && m.Puck.Position.Z == 0) landed = true;
            }
            Assert.InRange(maxZ, 0.15, 1.5);
            Assert.True(landed);
        }

        /// <summary>The puck's speed right off the stick for a shot of this kind by a shooter rated this.</summary>
        internal static double ReleaseSpeed(ActionKind kind, double shooting, double checking = 70)
        {
            var m = Ready(s =>
            {
                var c = OnIce(s, Side.Home, "C");
                c.Skater!.Shooting = shooting;
                c.Skater.Checking = checking;
            });
            var p = m.Players.First(q => q.OnIce && q.Side == Side.Home && q.Setup.Pos == "C");
            p.Energy = 100;
            Place(p, new Vec2(0, 0), 0);
            Give(m, p);
            for (var t = 0; t < 120; t++)
            {
                // Lifted a little: a flat one can skim the ice in its first tick, and this is the speed off the stick.
                m.Step(Intent(p, SkaterIntent.Idle.WithAction(kind, new Vec2(1, 0), 0.5)));
                if (m.Puck.Carrier == -1) return m.Puck.Velocity.Length;
            }
            throw new Exception("the shot never left the stick");
        }

        /// <summary>Stage 3's exit check: shot speeds by rating fall in NHL ranges.</summary>
        [Fact]
        public void ShotSpeedsByRatingAreInNhlRanges()
        {
            foreach (var (kind, lo, hi) in new[] { (ActionKind.WristShot, 58.0, 78.0), (ActionKind.SlapShot, 78.0, 102.0) })
            {
                var speeds = new[] { 40.0, 60, 80, 99 }.Select(r => ReleaseSpeed(kind, r, r) / Mph).ToArray();
                foreach (var s in speeds) Assert.InRange(s, lo - 0.5, hi);
                for (var i = 1; i < speeds.Length; i++) Assert.True(speeds[i] > speeds[i - 1], $"{kind}: {string.Join(", ", speeds.Select(x => x.ToString("0.0")))} mph");
                Assert.True(speeds.Last() > hi - 3, $"{kind}: the best shooter should be near the top of the range ({speeds.Last():0.0} mph)");
            }
            Assert.True(ReleaseSpeed(ActionKind.Backhand, 80) < ReleaseSpeed(ActionKind.WristShot, 80));
        }

        [Fact]
        public void ActionsRunThroughTheirPhasesAndNeedAButtonPressToRepeat()
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            Place(p, new Vec2(0, 0), 0);
            var spec = ActionSpec.Of(ActionKind.PokeCheck);
            var phases = new System.Collections.Generic.List<ActionPhase?>();
            for (var t = 0; t < spec.Total + 10; t++)
            {
                m.Step(Intent(p, SkaterIntent.Idle.WithAction(ActionKind.PokeCheck, new Vec2(1, 0))));
                phases.Add(p.Action == ActionKind.None ? (ActionPhase?)null : p.ActionPhase);
            }
            Assert.Equal(spec.Windup, phases.Count(x => x == ActionPhase.Windup) + 1);
            Assert.Equal(spec.Release, phases.Count(x => x == ActionPhase.Release));
            Assert.Equal(ActionKind.None, p.Action); // held, it doesn't fire again
            // A shot without the puck doesn't start.
            m.Step(Intent(p, SkaterIntent.Idle));
            m.Step(Intent(p, SkaterIntent.Idle.WithAction(ActionKind.WristShot, new Vec2(1, 0))));
            Assert.Equal(ActionKind.None, p.Action);
        }

        [Fact]
        public void APokeCheckCanKnockThePuckLoose()
        {
            var knocked = 0;
            for (uint seed = 0; seed < 20; seed++)
            {
                var m = Ready(s => s.Seed = 900 + seed);
                var c = Skater(m, Side.Home);
                var d = Skater(m, Side.Away);
                Place(c, new Vec2(0, 0), 0);
                Give(m, c);
                Place(d, c.Blade + new Vec2(d.Reach + 0.3, 0), Math.PI);
                for (var t = 0; t < 40; t++)
                {
                    var input = new TickInput();
                    input.SetIntent(d.Index, SkaterIntent.Idle.WithAction(ActionKind.PokeCheck, new Vec2(-1, 0)));
                    m.Step(input);
                    c.Velocity = Vec2.Zero;
                    d.Velocity = Vec2.Zero;
                }
                if (m.Puck.Carrier != c.Index) knocked++;
            }
            Assert.InRange(knocked, 3, 19);
        }
    }
}
