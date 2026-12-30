using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>What a person's skater feels like next to the computer's, from the owner's playtest: "way slower than the AI", and "knocked over far more than actually hitting someone".</summary>
    public class FeelTests
    {
        private static Sim.Match InPlay(uint seed)
        {
            var setup = Fixtures.Setup("game-243");
            (setup.Seed, setup.ControlledSide) = (seed * 40503u + 7, "home");
            var m = new Sim.Match(setup);
            var ai = new TeamAI(setup);
            var input = new TickInput();
            while (m.Phase != MatchPhase.Play || m.PeriodTicks < 90)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
            }
            return m;
        }

        private static double After(IntentButtons buttons, int ticks)
        {
            var p = InPlay(1).Players.First(q => q.OnIce && !q.IsGoalie);
            (p.Position, p.Velocity, p.Facing, p.Energy) = (new Vec2(-20, 0), Vec2.Zero, 0, 100);
            for (var k = 0; k < ticks; k++)
            {
                p.Intent = SkaterIntent.Skate(new Vec2(1, 0), 1, buttons);
                Skating.Step(p, 1, CoreInfo.Dt);
            }
            return p.Velocity.Length / p.Skating.TopSpeed;
        }

        [Fact]
        public void HisOrdinaryPaceIsNearlyHisBest()
        {
            var (person, person2) = (IntentButtons.Direct | IntentButtons.Person, IntentButtons.Direct | IntentButtons.Person | IntentButtons.Hustle);
            Assert.True(After(person, 150) > 0.92, $"{After(person, 150):0.00}");
            Assert.True(After(person2, 150) > 0.98);
            // He's never behind a computer's man going all out until that one's nearly flat out, and the harder levels don't get it with his steering.
            foreach (var t in new[] { 20, 40, 60, 80 }) Assert.True(After(person, t) >= After(IntentButtons.Hustle, t), $"after {t} ticks");
            Assert.True(After(IntentButtons.Direct, 150) < 0.86);
            Assert.True(After(IntentButtons.None, 150) < 0.86);
        }

        [Fact]
        public void HeldOverHeGoesAllOutByHimself()
        {
            var m = InPlay(2);
            var p = m.Players.First(q => q.OnIce && !q.IsGoalie && q.Side == Side.Home && q.Index != m.Puck.Carrier);
            p.Energy = 90;
            var pad = new PadControl();
            bool Out(Vec2 move) => pad.Produce(m, p.Index, new PadState { Move = move }).Has(IntentButtons.Hustle);
            for (var k = 0; k < PadControl.RunsAfter; k++) Assert.False(Out(new Vec2(1, 0)));
            Assert.True(Out(new Vec2(1, 0)));
            Assert.True(Out(Vec2.FromAngle(0.2)), "a small correction is the same run");
            Assert.False(Out(Vec2.FromAngle(1.5)), "a cut isn't");
            for (var k = 0; k < 90; k++) Assert.False(Out(new Vec2(0.7, 0)), "nor is easing off");
            p.Energy = 10;
            for (var k = 0; k < 90; k++) Assert.False(Out(new Vec2(1, 0)), "with nothing left he paces himself");
        }

        /// <summary>Pressed with the man right there, it used to leave the hitter standing in his own windup for the collision.</summary>
        [Theory]
        [InlineData(1.2, false)]
        [InlineData(1.6, false)]
        [InlineData(2.2, false)]
        [InlineData(3.0, false)]
        [InlineData(1.6, true)]
        public void AHitHePressesIsHisHit(double gap, bool carrying)
        {
            int landed = 0, hurt = 0, worse = 0;
            const int Tries = 60;
            for (var k = 0; k < Tries; k++)
            {
                var m = InPlay((uint)(k % 6) + 1);
                var rng = new Random(k);
                var men = m.Players.Where(q => q.OnIce && !q.IsGoalie).ToList();
                var mine = men.Where(q => q.Side == Side.Home).ElementAt(k % 5);
                var his = men.Where(q => q.Side == Side.Away).ElementAt(k / 5 % 5);
                foreach (var q in men) if (q != mine && q != his) (q.Position, q.Velocity) = (new Vec2(-20 + q.Index % 20, q.Side == Side.Home ? 11 : -11), Vec2.Zero);
                (his.Position, his.Facing, his.Velocity) = (Vec2.Zero, 0, new Vec2(3 + 3 * rng.NextDouble(), 0));
                mine.Position = Vec2.FromAngle(rng.NextDouble() * 2.4 - 1.2) * gap;
                mine.Facing = (-mine.Position).Angle;
                mine.Velocity = Vec2.FromAngle(mine.Facing) * (2 + 3 * rng.NextDouble());
                (mine.Blade, his.Blade) = (mine.Position, his.Position);
                var has = carrying ? mine : his;
                (m.Puck.Carrier, m.Puck.Position, m.Puck.Velocity) = (has.Index, new Vec3(has.Position, 0), Vec3.Zero);
                var events = m.Events.Count;
                var pad = new PadControl();
                var input = new TickInput();
                bool off = false, him = false;
                for (var t = 0; t < 45; t++)
                {
                    input.Clear();
                    foreach (var q in men) if (q != mine && q != his) input.SetIntent(q.Index, SkaterIntent.Idle);
                    input.SetIntent(his.Index, SkaterIntent.Skate(new Vec2(1, 0), 1));
                    input.SetIntent(mine.Index, pad.Produce(m, mine.Index, new PadState { Move = (his.Position - mine.Position).Normalized(), Check = t is >= 1 and < 8 }));
                    m.Step(input);
                    off |= mine.DownTicks > 0 || mine.StumbleTicks > 0;
                    him |= his.DownTicks > 0 || his.StumbleTicks > 0;
                }
                if (m.Events.Skip(events).Any(e => e.Type == "hit" && e.Player == mine.Id)) landed++;
                if (off) worse++;
                if (him) hurt++;
            }
            Assert.True(landed > 0.75 * Tries, $"landed {landed} of {Tries}");
            Assert.True(hurt > 0.7 * Tries, $"did something {hurt} of {Tries}");
            Assert.True(worse < 0.08 * Tries, $"left the hitter off balance {worse} of {Tries}");
        }
    }
}
