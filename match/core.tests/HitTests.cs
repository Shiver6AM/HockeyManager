using System;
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
    /// <summary>Stage 15.10: a hit is the collision itself, worked out from both men.</summary>
    public class HitTests
    {
        private readonly ITestOutputHelper _out;
        public HitTests(ITestOutputHelper output) => _out = output;

        /// <summary>A check thrown at <paramref name="speed"/> m/s at a man standing <paramref name="faces"/> radians away from looking at the hitter. What it did to each.</summary>
        private static (Knock Target, Knock Hitter, PlayerState T, PlayerState H) Check(double speed, Action<PlayerSetup>? hitter = null, Action<PlayerSetup>? target = null, double faces = Math.PI / 2, uint seed = 1, bool check = true)
        {
            var m = Ready(s =>
            {
                s.Seed = seed;
                foreach (var (p, edit) in new[] { (OnIce(s, Side.Home, "D"), hitter), (OnIce(s, Side.Away, "C"), target) })
                {
                    (p.WeightLb, p.HeightIn) = (200, 73);
                    (p.Skater!.Checking, p.Skater.Skating) = (65, 65);
                    edit?.Invoke(p);
                }
            });
            var h = m.Players.First(p => p.OnIce && p.Side == Side.Home && p.Setup.Pos == "D");
            var t = m.Players.First(p => p.OnIce && p.Side == Side.Away && p.Setup.Pos == "C");
            Place(t, new Vec2(0, 0), Math.PI + faces);
            Place(h, new Vec2(-(h.Radius + t.Radius) - speed / 60 * 1.5, 0));
            h.Velocity = new Vec2(speed, 0);
            if (check) (h.Action, h.ActionPhase, h.ActionTicks, h.ActionLanded, h.ActionAim) = (ActionKind.BodyCheck, ActionPhase.Release, 0, false, new Vec2(1, 0));
            for (var k = 0; k < 8 && t.Knock.Kind == KnockKind.None; k++) m.Step(new TickInput());
            return (t.Knock, h.Knock, t, h);
        }

        /// <summary>How hard it is on him, averaged over luck.</summary>
        private static double Force(double speed, Action<PlayerSetup>? hitter = null, Action<PlayerSetup>? target = null, double faces = Math.PI / 2, bool check = true) =>
            Enumerable.Range(1, 24).Average(k => Check(speed, hitter, target, faces, (uint)k, check).Target.Force);

        [Fact]
        public void HarderHitsGoFromABumpToARagdoll()
        {
            var last = KnockKind.None;
            foreach (var v in new[] { 1.0, 4.0, 8.0, 13.0 })
            {
                var kinds = Enumerable.Range(1, 24).Select(k => Check(v, seed: (uint)k).Target.Kind).OrderBy(k => k).ToList();
                _out.WriteLine($"{v} m/s: {string.Join(", ", kinds.GroupBy(k => k).Select(g => $"{g.Key} {g.Count()}"))}");
                Assert.True(kinds[12] >= last, $"{v} m/s: {kinds[12]} after {last}");
                last = kinds[12];
            }
            Assert.Equal(KnockKind.Ragdoll, last);
            Assert.True(Check(1.0).Target.Kind <= KnockKind.Bump);
        }

        [Fact]
        public void WeightStrengthCheckingSpeedAndSeeingItAllCount()
        {
            var even = Force(5);
            void More(string why, double force) { _out.WriteLine($"{why}: {force:0.00} against {even:0.00}"); Assert.True(force > even * 1.05, $"{why}: {force:0.00} against {even:0.00}"); }
            void Less(string why, double force) { _out.WriteLine($"{why}: {force:0.00} against {even:0.00}"); Assert.True(force < even * 0.95, $"{why}: {force:0.00} against {even:0.00}"); }
            More("faster", Force(6.5));
            More("a heavier hitter", Force(5, h => h.WeightLb = 240));
            More("a better hitter", Force(5, h => h.Skater!.Checking = 95));
            More("a lighter target", Force(5, null, t => t.WeightLb = 170));
            More("a target who can't take a hit", Force(5, null, t => t.Skater!.Checking = 40));
            More("a blind side", Force(5, null, null, Math.PI * 0.9));
            Less("a heavier target", Force(5, null, t => t.WeightLb = 235));
            Less("a target strong on his skates", Force(5, null, t => (t.Skater!.Checking, t.Skater.Skating) = (90, 90)));
            Less("nobody throwing a check", Force(5, check: false));
        }

        [Fact]
        public void TheyTradeMomentumAndASmallManCanBounceOffABigOne()
        {
            // The shove is equal and opposite, drive and all.
            var m = Ready();
            var a = Skater(m, Side.Home);
            var b = Skater(m, Side.Away);
            Place(a, new Vec2(-0.3, 0));
            Place(b, new Vec2(0.3, 0));
            a.Velocity = new Vec2(6, 1);
            b.Velocity = new Vec2(-2, 0);
            (a.Action, a.ActionPhase, a.ActionAim) = (ActionKind.BodyCheck, ActionPhase.Release, new Vec2(1, 0));
            var before = a.Velocity * a.Mass + b.Velocity * b.Mass;
            Assert.True(BodyContact.Resolve(a, b, true, out var met));
            var after = a.Velocity * a.Mass + b.Velocity * b.Mass;
            Assert.True((after - before).Length < 1e-6, $"{before} to {after}");
            Assert.True(met.Shove > (1 + BodyContact.Restitution) * met.Closing / (1 / a.Mass + 1 / b.Mass) + 50, "his legs are in it");

            var fell = Enumerable.Range(1, 24).Count(k => Check(9, h => (h.WeightLb, h.Skater!.Checking) = (165, 40), t => (t.WeightLb, t.Skater!.Checking) = (245, 95), 0, (uint)k).Hitter.Kind >= KnockKind.Fall);
            var fellBig = Enumerable.Range(1, 24).Count(k => Check(9, h => (h.WeightLb, h.Skater!.Checking) = (245, 95), t => (t.WeightLb, t.Skater!.Checking) = (165, 40), 0, (uint)k).Hitter.Kind >= KnockKind.Fall);
            _out.WriteLine($"the small hitter goes down {fell} times in 24, the big one {fellBig}");
            Assert.True(fell > fellBig + 5, $"{fell} and {fellBig}");
        }

        [Fact]
        public void AFlattenedManIsDownLongerAndAStumbleSlowsHim()
        {
            Knock K(KnockKind kind, double force) => new Knock { Kind = kind, Force = force };
            Assert.True(BodyContact.Lasts(K(KnockKind.Ragdoll, 1.6)) > BodyContact.Lasts(K(KnockKind.Fall, 1.5)));
            Assert.True(BodyContact.Lasts(K(KnockKind.Fall, 1.0)) > BodyContact.Lasts(K(KnockKind.Stumble, 0.99)));
            Assert.InRange(BodyContact.Lasts(K(KnockKind.Ragdoll, 5)), 120, 240);

            var m = Ready();
            var p = Skater(m, Side.Home);
            Place(p, new Vec2(-10, 0));
            p.StumbleTicks = 40;
            var input = new TickInput();
            for (var t = 0; t < 30; t++)
            {
                input.SetIntent(p.Index, SkaterIntent.Skate(new Vec2(1, 0), 1).WithAction(ActionKind.PokeCheck, Vec2.Zero));
                m.Step(input);
                Assert.Equal(ActionKind.None, p.Action);
            }
            for (var t = 0; t < 20; t++) m.Step(input);
            Assert.Equal(0, p.StumbleTicks);
            Assert.NotEqual(ActionKind.None, p.Action); // still asking for it, he does it once he can
        }

        [Fact]
        public void WholeGamesHaveAFewBigOnes()
        {
            var count = new int[5];
            var gate = new object();
            System.Threading.Tasks.Parallel.For(0, 4, k =>
            {
                var setup = Fixtures.Setup(Fixtures.Regular);
                setup.Seed += (uint)k * 7919;
                var ai = new TeamAI(setup);
                var m = new Sim.Match(setup);
                var input = new TickInput();
                while (!m.IsOver)
                {
                    input.Clear();
                    ai.Produce(m, input);
                    m.Step(input);
                    foreach (var p in m.Players)
                        if (p.OnIce && p.Knock.Kind != KnockKind.None && p.Knock.Ticks == 0) lock (gate) count[(int)p.Knock.Kind]++;
                }
            });
            _out.WriteLine($"in 4 games: {count[1]} bumps, {count[2]} stumbles, {count[3]} falls, {count[4]} flattened");
            Assert.True(count[1] + count[2] > count[3] * 2, "most men stay up");
            Assert.InRange(count[3], 16, 110);
            Assert.InRange(count[4], 1, 28);
        }
    }
}
