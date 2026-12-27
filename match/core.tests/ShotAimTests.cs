using System;
using System.Linq;
using System.Threading.Tasks;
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
    /// <summary>A person picks his spot on the net (stage 15.26), all through the pad as he would play it.</summary>
    public class ShotAimTests
    {
        private readonly ITestOutputHelper _out;
        public ShotAimTests(ITestOutputHelper output) => _out = output;

        private const double GL = RinkGeometry.GoalLineX, BL = RinkGeometry.BlueLineX;
        private static readonly Vec2 Slot = new Vec2(GL - 9, 1), Point = new Vec2(BL + 1, 4);

        private struct Tally
        {
            public int Shots, On, Goals;
            /// <summary>Where one shot on net crosses the goal line: to the shooter's right, and up.</summary>
            public double Right, Up;
        }

        /// <summary>The left stick as the thumb has it (right, up), turned the way the overhead camera turns it.</summary>
        private static Vec2 Thumb(Vec2 stick, int sign) => new Vec2(stick.Y * sign, -stick.X * sign);

        private static void Clear(Sim.Match m, params PlayerState[] but)
        {
            var k = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && !but.Contains(p))) Place(p, new Vec2(-22 - k % 3, (k++ % 2 == 0 ? 1 : -1) * (RinkGeometry.HalfWidth - 1.5)), 0);
        }

        /// <summary>One shot off the shoot button, held for this long, with the left stick pushed once he's drawing it back.</summary>
        private static Tally Fire(uint seed, Vec2 from, int held, Vec2 stick, int rating, bool hurried)
        {
            var m = Ready(s => s.Seed = seed);
            var c = Skater(m, Side.Home);
            var d = Skater(m, Side.Away);
            var sign = m.AttackSign(Side.Home);
            c.Setup.Skater!.Shooting = rating;
            Clear(m, c, d);
            var at = new Vec2(from.X * sign, from.Y);
            var net = RinkGeometry.Net(sign).GoalCentre;
            Place(c, at, (net - at).Angle);
            Give(m, c);
            var me = new PersonControl(null, Side.Home);
            var input = new TickInput();
            var up = new Vec2(sign, 0);
            var tally = new Tally();
            for (var t = 0; t < 160; t++)
            {
                // Right behind him: pressure, not a body in the way.
                Place(d, hurried ? c.Position - new Vec2(sign * 1.2, 0.2) : new Vec2(-20 * sign, 0));
                input.Clear();
                var pad = new PadState { Up = up, Shoot = t >= 2 && t < 2 + held, Move = t > 5 ? Thumb(stick, sign) : Vec2.Zero };
                if (m.Shot.Active || tally.Shots > 0) pad = new PadState { Up = up };
                me.Choose(m, false);
                me.Produce(m, pad, input);
                m.Step(input);
                if (m.Shot.Active && tally.Shots == 0)
                {
                    (tally.Shots, tally.On) = (1, m.Shot.OnNet ? 1 : 0);
                    (tally.Right, tally.Up) = Crossing(m, sign);
                }
                if (tally.Shots > 0 && !m.Shot.Active) break;
            }
            tally.Goals = m.Home.Score > 0 ? 1 : 0;
            return tally;
        }

        /// <summary>Where the puck on its way would cross the goal line with nobody there: to the shooter's right, and up. (The match keeps the spot a tick short of the line.)</summary>
        private static (double Right, double Up) Crossing(Sim.Match m, int sign)
        {
            var (pos, vel, inNet) = (m.Puck.Position, m.Puck.Velocity, false);
            for (var k = 0; k < 4000 && pos.X * sign < GL; k++) PuckPhysics.Step(ref pos, ref vel, ref inNet, 0.001);
            return (-sign * pos.Y, pos.Z);
        }

        /// <summary>His pass to a man there, and shoot pressed while it's on its way.</summary>
        private static Tally OneTime(uint seed, Vec2 from, Vec2 stick, int rating)
        {
            var m = Ready(s => s.Seed = seed);
            var c = Skater(m, Side.Home);
            var mate = Skater(m, Side.Home, 1);
            var sign = m.AttackSign(Side.Home);
            mate.Setup.Skater!.Shooting = rating;
            Clear(m, c, mate);
            var at = new Vec2(from.X * sign, from.Y);
            var net = RinkGeometry.Net(sign).GoalCentre;
            // From his forehand side, a little further up or down the ice.
            var passer = new Vec2(at.X, at.Y + (at.Y > 0 ? -10 : 10));
            Place(c, passer, (at - passer).Angle);
            Place(mate, new Vec2(0, 3));
            Give(m, c);
            var ai = new TeamAI(m);
            m.Step(new TickInput());
            Place(c, passer, (at - passer).Angle);
            Place(mate, at, (net - at).Angle);
            Give(m, c);
            var me = new PersonControl(ai, Side.Home);
            var input = new TickInput();
            var tally = new Tally();
            var away = 0;
            for (var t = 0; t < 200; t++)
            {
                if (me.Receiving) away++;
                input.Clear();
                var pad = new PadState { Up = new Vec2(sign, 0), Pass = t is > 2 and < 6, Move = away == 0 ? (mate.Position - c.Position).Normalized() * 0.5 : away > 5 ? Thumb(stick, sign) : Vec2.Zero };
                pad.Shoot = away is > 3 and < 9;
                me.Choose(m, false);
                me.Produce(m, pad, input);
                if (tally.Shots > 0) input.Clear();
                m.Step(input);
                if (m.Shot.Active && tally.Shots == 0) (tally.Shots, tally.On) = (1, m.Shot.OnNet ? 1 : 0);
                if (tally.Shots > 0 && !m.Shot.Active) break;
            }
            tally.Goals = m.Home.Score > 0 ? 1 : 0;
            return tally;
        }

        private static Tally Many(int n, Func<uint, Tally> one)
        {
            var all = new Tally[n];
            Parallel.For(0, n, k => all[k] = one((uint)(k * 104729 + 1)));
            return new Tally { Shots = all.Sum(t => t.Shots), On = all.Sum(t => t.On), Goals = all.Sum(t => t.Goals) };
        }

        private static double Share(Tally t) => 100.0 * t.On / Math.Max(1, t.Shots);

        private Tally Row(string what, Tally t)
        {
            _out.WriteLine($"{what}: {Share(t):0}% on net of {t.Shots}, {t.Goals} in");
            return t;
        }

        // ------------------------------------------------------------------ picking the spot

        /// <summary>Every corner of the stick is a corner of the net, straight down is between the legs, and the puck goes there.</summary>
        [Theory]
        [InlineData(-0.75, 0.75, -1, 1)]
        [InlineData(0.75, 0.75, 1, 1)]
        [InlineData(-0.75, -0.75, -1, -1)]
        [InlineData(0.75, -0.75, 1, -1)]
        [InlineData(0, -1, 0, -1)]
        [InlineData(0, 1, 0, 1)]
        [InlineData(1, 0, 1, 0)]
        public void TheStickPicksASpotAndThePuckGoesThere(double x, double y, int right, int up)
        {
            var wantUp = up < 0 ? ShotPicker.Low : up > 0 ? ShotPicker.High : (ShotPicker.Low + ShotPicker.High) / 2;
            var stick = new Vec2(x, y);
            foreach (var attack in new[] { 1, -1 })
            {
                var spot = ShotPicker.Pick(attack, Thumb(stick, attack), new Vec2(attack, 0), new NetSpot(0.5, 0.4));
                Assert.Equal(right * ShotPicker.Wide, -attack * spot.Y, 2);
                Assert.Equal(wantUp, spot.Z, 2);
            }
            // The best shot in the league, who puts it where he means to: near enough the spot from the slot, off a wrist and a slap shot.
            foreach (var held in new[] { 10, 24 })
            {
                var (across, high) = (0.0, 0.0);
                for (uint seed = 1; seed <= 12; seed++)
                {
                    var t = Fire(seed, Slot, held, stick, 99, false);
                    Assert.Equal(1, t.On);
                    Assert.InRange(t.Right, right * ShotPicker.Wide - 0.18, right * ShotPicker.Wide + 0.18);
                    Assert.InRange(t.Up, Math.Max(0, wantUp - 0.2), wantUp + 0.17);
                    (across, high) = (across + t.Right / 12, high + t.Up / 12);
                }
                Assert.InRange(across, right * ShotPicker.Wide - 0.06, right * ShotPicker.Wide + 0.06);
                Assert.InRange(high, wantUp - 0.08, wantUp + 0.08);
            }
        }

        [Fact]
        public void AllTheWayIsInsideThePostsAndUnderTheBar()
        {
            Assert.InRange(ShotPicker.Wide, NetGeometry.MouthWidth / 2 - 0.2, NetGeometry.MouthWidth / 2 - PuckState.Radius - 0.05);
            Assert.InRange(ShotPicker.High, NetGeometry.Height - 0.25, NetGeometry.Height - PuckState.Thickness - 0.05);
        }

        /// <summary>From the side, right on the stick is still his right as he looks at the net; from behind the net it's the screen's right.</summary>
        [Fact]
        public void RightIsHisRightFromAnyCamera()
        {
            var rest = new NetSpot(0, 0.4);
            Assert.Equal(-ShotPicker.Wide, ShotPicker.Pick(1, new Vec2(1, 0), new Vec2(0, 1), rest).Y, 6);
            Assert.Equal(ShotPicker.High, ShotPicker.Pick(1, new Vec2(0, 1), new Vec2(0, 1), rest).Z, 6);
            Assert.Equal(ShotPicker.Wide, ShotPicker.Pick(1, new Vec2(0, 1), new Vec2(-1, 0), rest).Y, 6);
        }

        /// <summary>A man in the slot with the puck, his goalie-beating side known, and a pad to drive him with.</summary>
        private static (Sim.Match m, PlayerState p, PadControl pad, int sign) Man(double goalieOff = 0.4)
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            var sign = m.AttackSign(Side.Home);
            Clear(m, p);
            Place(p, new Vec2(Slot.X * sign, 0), sign > 0 ? 0 : Math.PI);
            Give(m, p);
            var g = m.Players.First(q => q.IsGoalie && q.OnIce && q.Side == Side.Away);
            g.Position = new Vec2((GL - 1) * sign, goalieOff);
            return (m, p, new PadControl(), sign);
        }

        [Fact]
        public void AtRestItGoesToTheOpenSide()
        {
            foreach (var off in new[] { 0.4, -0.4 })
            {
                var (m, p, pad, sign) = Man(off);
                pad.Produce(m, p.Index, new PadState { Shoot = true, Up = new Vec2(sign, 0) });
                Assert.NotNull(pad.Aim);
                Assert.Equal(-Math.Sign(off) * ShotPicker.RestWide, pad.Aim!.Value.Y, 6);
                Assert.Equal(ShotPicker.RestHigh, pad.Aim!.Value.Z, 6);
                // A tremble of the thumb isn't a pick.
                pad.Produce(m, p.Index, new PadState { Shoot = true, Up = new Vec2(sign, 0), Move = new Vec2(0.1, 0.1) });
                Assert.Equal(ShotPicker.RestHigh, pad.Aim!.Value.Z, 6);
            }
        }

        [Fact]
        public void SkatingDoesntAimAndAimingDoesntSteer()
        {
            var (m, p, pad, sign) = Man();
            var up = new Vec2(sign, 0);
            var skating = Thumb(new Vec2(-0.6, 0.8), sign);
            Assert.Null(pad.Aim);
            // Pushing up and to the left as he starts the shot: he skates that way, and the shot isn't aimed by it.
            for (var t = 0; t < 5; t++)
            {
                var i = pad.Produce(m, p.Index, new PadState { Shoot = true, Up = up, Move = skating });
                Assert.True(Vec2.Distance(i.Move, skating) < 0.02);
                Assert.Equal(ShotPicker.RestHigh, pad.Aim!.Value.Z, 6);
            }
            // The thumb goes to the low right corner: that's the aim, and he holds his line.
            for (var t = 0; t < 5; t++)
            {
                var i = pad.Produce(m, p.Index, new PadState { Shoot = true, Up = up, Move = Thumb(new Vec2(0.75, -0.75), sign) });
                Assert.True(Vec2.Distance(i.Move, skating) < 0.02);
            }
            Assert.Equal(ShotPicker.Low, pad.Aim!.Value.Z, 2);
            Assert.Equal(-sign * ShotPicker.Wide, pad.Aim!.Value.Y, 2);
            // Outside the zone, drawing it back leaves the stick for skating.
            (m, p, pad, sign) = Man();
            Place(p, Vec2.Zero, sign > 0 ? 0 : Math.PI);
            Give(m, p);
            pad.Produce(m, p.Index, new PadState { Shoot = true, Up = up });
            Assert.Null(pad.Aim);
            Assert.True(Vec2.Distance(pad.Produce(m, p.Index, new PadState { Shoot = true, Up = up, Move = skating }).Move, skating) < 0.02);
        }

        /// <summary>Off the right stick, straight up from the middle there's no windup to aim in: moving the left stick as he swings still picks the corner.</summary>
        [Fact]
        public void ASnapShotIsAimedWhileHeSwings()
        {
            for (uint seed = 1; seed <= 10; seed++)
            {
                var m = Ready(s => s.Seed = seed);
                var p = Skater(m, Side.Home);
                var sign = m.AttackSign(Side.Home);
                p.Setup.Skater!.Shooting = 99;
                Clear(m, p);
                Place(p, new Vec2(Slot.X * sign, 0), sign > 0 ? 0 : Math.PI);
                Give(m, p);
                var pad = new PadControl();
                var up = new Vec2(sign, 0);
                var input = new TickInput();
                var kind = ActionKind.None;
                for (var t = 0; t < 60 && !m.Shot.Active; t++)
                {
                    input.Clear();
                    input.SetIntent(p.Index, pad.Produce(m, p.Index, new PadState { Up = up, StickMode = t is >= 5 and < 10, Stick = t is >= 5 and < 10 ? up : Vec2.Zero, Move = Thumb(t < 7 ? new Vec2(0, 1) : new Vec2(0.75, 0.75), sign) }));
                    m.Step(input);
                    if (p.Action != ActionKind.None) kind = p.Action;
                }
                Assert.Equal(ActionKind.SnapShot, kind);
                Assert.True(m.Shot.OnNet);
                Assert.InRange(-sign * m.Shot.TargetY, 0.5, 0.92);
                Assert.InRange(m.Shot.TargetZ, 0.8, 1.2);
                pad.Produce(m, p.Index, new PadState { Up = up });
                Assert.Null(pad.Aim); // it's away: the mark goes and the stick skates again
            }
        }

        [Fact]
        public void TheCursorOverTheNetPicksTheHeightToo()
        {
            var (m, p, _, sign) = Man();
            var top = ShotPicker.Under(m, p, new Vec2((GL + 1.5) * sign, 0.5));
            var low = ShotPicker.Under(m, p, new Vec2(GL * sign, -0.5));
            Assert.Equal(ShotPicker.High, top.Z, 6);
            Assert.Equal(0.5, top.Y, 6);
            Assert.Equal(ShotPicker.Low, low.Z, 6);
            Assert.Equal(-0.5, low.Y, 6);
        }

        // ------------------------------------------------------------------ hitting the net

        [Fact]
        public void MostUnhurriedPointShotsAndOneTimersHitTheNet()
        {
            const int N = 400;
            foreach (var (name, stick, least) in new[] { ("stick at rest", Vec2.Zero, 95), ("to one side", new Vec2(1, 0), 78), ("top corner", new Vec2(0.75, 0.75), 70) })
            {
                Assert.True(Share(Row($"wrist shot from the slot, {name}", Many(N, s => Fire(s, Slot, 10, stick, 75, false)))) >= least);
                Assert.True(Share(Row($"slap shot from the point, {name}", Many(N, s => Fire(s, Point, 24, stick, 75, false)))) >= least);
                Assert.True(Share(Row($"one-timer in the slot, {name}", Many(N, s => OneTime(s, Slot, stick, 75)))) >= least);
                Assert.True(Share(Row($"one-timer from the point, {name}", Many(N, s => OneTime(s, Point, stick, 75)))) >= least);
            }
        }

        [Fact]
        public void RatingsAndPressureStillMatter()
        {
            const int N = 300;
            var corner = new Vec2(0.75, 0.75);
            double Slap(int rating, bool hurried) => Share(Row($"slap shot from the point, top corner, {rating}{(hurried ? " hurried" : "")}", Many(N, s => Fire(s, Point, 24, corner, rating, hurried))));
            double One(int rating) => Share(Row($"one-timer in the slot, top corner, {rating}", Many(N, s => OneTime(s, Slot, corner, rating))));
            var (poor, good, rushed) = (Slap(50, false), Slap(90, false), Slap(75, true));
            Assert.True(good > poor + 20);
            Assert.True(rushed < Slap(75, false) - 15);
            Assert.True(One(90) > One(50) + 12);
        }

        /// <summary>The help is a person's: without his controller the same swing sprays as it always has.</summary>
        [Fact]
        public void OnlyAPersonsShotsGetTheHelp()
        {
            var (m, p, _, sign) = Man();
            var at = (RinkGeometry.Net(sign).GoalCentre - p.Blade).Normalized();
            p.Intent = SkaterIntent.Idle;
            Assert.False(m.Assisted(p, at));
            p.Intent = SkaterIntent.Idle.With(IntentButtons.Direct);
            Assert.True(m.Assisted(p, at));
            Assert.True(Sim.Match.Help(ActionKind.SlapShot, 18) < Sim.Match.Help(ActionKind.SlapShot, 9));
            Assert.True(Sim.Match.Help(ActionKind.OneTimer, 9) < Sim.Match.Help(ActionKind.SlapShot, 9));
        }
    }
}
