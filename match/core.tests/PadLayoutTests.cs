using System;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 15.12: what a gamepad's buttons and its right stick mean.</summary>
    public class PadLayoutTests
    {
        [Fact]
        public void AButtonKeepsTheMeaningItWasPressedWith()
        {
            var pad = new PadLayout();
            Assert.Equal(PadActs.Pass, pad.Read(PadKeys.RT, true, out var pressed));
            Assert.Equal(PadActs.Pass, pressed);
            // The pass is broken up with the trigger still down: it's still that pass, not a switch.
            Assert.Equal(PadActs.Pass, pad.Read(PadKeys.RT, false, out pressed));
            Assert.Equal(PadActs.None, pressed);
            Assert.Equal(PadActs.None, pad.Read(PadKeys.None, false, out _));
            // Pressed without the puck it picks another man, and if he then gets the puck it doesn't pass it away.
            Assert.Equal(PadActs.Switch, pad.Read(PadKeys.RT, false, out pressed));
            Assert.Equal(PadActs.Switch, pressed);
            Assert.Equal(PadActs.Switch, pad.Read(PadKeys.RT, true, out pressed));
            Assert.Equal(PadActs.None, pressed);
        }

        [Fact]
        public void NothingHeldThroughAMenuCountsUntilItsPressedAgain()
        {
            var pad = new PadLayout();
            pad.Release();
            Assert.Equal(PadActs.None, pad.Read(PadKeys.A, true, out _));
            Assert.Equal(PadActs.Pass, pad.Read(PadKeys.A | PadKeys.RT, true, out _));
            Assert.Equal(PadActs.None, pad.Read(PadKeys.None, true, out _));
            Assert.Equal(PadActs.Shoot, pad.Read(PadKeys.A, true, out _));
        }

        [Fact]
        public void EveryActionHasAButtonInBothLayouts()
        {
            foreach (PadScheme scheme in Enum.GetValues(typeof(PadScheme)))
                foreach (PadActs act in Enum.GetValues(typeof(PadActs)))
                {
                    if (act == PadActs.None || scheme == PadScheme.Buttons && act is PadActs.Saucer or PadActs.Toe) continue; // there, holding pass is the saucer, and a toe drag is only rolled
                    Assert.True(PadLayout.KeyFor(scheme, act, true) != PadKeys.None || PadLayout.KeyFor(scheme, act, false) != PadKeys.None, $"{act} in {scheme}");
                }
        }

        [Fact]
        public void AFreshPushWhileThePassIsComingIsASwing()
        {
            var pad = new PadLayout();
            Assert.False(pad.Swings(1, false));
            Assert.False(pad.Swings(1, true)); // held since before
            Assert.False(pad.Swings(0, true));
            Assert.True(pad.Swings(1, true));
        }

        private static ActionKind FlickWithout(bool hits, bool poke, Func<PlayerState, Vec2> way)
        {
            var m = Ready();
            var p = Skater(m, Side.Home);
            Place(p, new Vec2(0, 3), 0);
            Give(m, Skater(m, Side.Away));
            var pad = new PadControl();
            var got = ActionKind.None;
            for (var t = 0; t < 14 && got == ActionKind.None; t++)
            {
                var push = way(p) * Math.Min(1, Math.Max(0, (t - 6) / 3.0));
                got = pad.Produce(m, p.Index, new PadState { StickMode = true, Stick = push, Up = Vec2.FromAngle(p.Facing), FlickHits = hits, Poke = poke }).Action;
                if (got == ActionKind.PokeCheck && t == 0) got = ActionKind.None; // the poke button's own jab
            }
            return got;
        }

        [Fact]
        public void WithoutThePuckAFlickHitsOrPokes()
        {
            Assert.Equal(ActionKind.BodyCheck, FlickWithout(true, false, p => Vec2.FromAngle(p.Facing)));
            Assert.Equal(ActionKind.BodyCheck, FlickWithout(true, false, p => Vec2.FromAngle(p.Facing + 1.5)));
            Assert.Equal(ActionKind.None, FlickWithout(true, false, p => Vec2.FromAngle(p.Facing + Math.PI)));
            Assert.Equal(ActionKind.PokeCheck, FlickWithout(true, true, p => Vec2.FromAngle(p.Facing))); // his stick is out
            Assert.Equal(ActionKind.PokeCheck, FlickWithout(false, false, p => Vec2.FromAngle(p.Facing)));
        }

        [Fact]
        public void TheRightStickPicksADrawAndGoesForItInOne()
        {
            var m = new Sim.Match(Fixtures.Setup(Fixtures.Regular));
            var me = m.DrawMan(Side.Home);
            var pad = new PadControl();
            while (m.Phase == MatchPhase.Faceoff)
            {
                var input = new TickInput();
                var flick = m.Draw.Ticks + 1 >= m.Draw.LandTick;
                input.SetIntent(me.Index, pad.Produce(m, me.Index, new PadState { StickMode = flick, Stick = flick ? m.DrawStick(Side.Home, DrawMove.TieUp) : Vec2.Zero }));
                m.Step(input);
            }
            Assert.Equal(DrawMove.TieUp, m.Draw.Home.Pick);
            Assert.True(m.Draw.Home.Timing > 0.9, $"timed {m.Draw.Home.Timing:0.00}");
            Assert.Equal(Side.Home, m.Draw.Winner);
        }

        [Fact]
        public void SwingingTheStickAtAPassIsAOneTimer()
        {
            var m = Ready();
            var sign = m.AttackSign(Side.Home);
            var men = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side == Side.Home).Take(2).ToArray();
            var (me, mate) = (men[0], men[1]);
            Place(me, new Vec2(17 * sign, 3), sign > 0 ? -0.8 : Math.PI + 0.8);
            Place(mate, new Vec2(17 * sign, -7), Math.PI / 2);
            m.Puck.Carrier = -1;
            m.Puck.Position = new Vec3(new Vec2(17 * sign, -5), 0);
            m.Puck.Velocity = new Vec3((me.Blade - m.Puck.Position.XY).Normalized() * 14, 0);
            m.Puck.LastTouch = mate.Index;
            var pad = new PadControl();
            var swung = false;
            for (var t = 0; t < 90 && !swung; t++)
            {
                var push = new Vec2(sign, 0) * Math.Min(1, Math.Max(0, (t - 6) / 3.0));
                var intent = pad.Produce(m, me.Index, new PadState { StickMode = true, Stick = push, FlickHits = true });
                Assert.NotEqual(ActionKind.BodyCheck, intent.Action);
                swung = intent.Action == ActionKind.OneTimer;
                var input = new TickInput();
                input.SetIntent(me.Index, intent);
                m.Step(input);
            }
            Assert.True(swung, "no one-timer");
        }

        [Fact]
        public void TheLeftStickAimsAFlickedShotOnAGamepad()
        {
            double Aim(double across)
            {
                var m = Ready();
                var p = Skater(m, Side.Home);
                var sign = m.AttackSign(Side.Home);
                Place(p, new Vec2(18 * sign, 0), sign > 0 ? 0 : Math.PI);
                Give(m, p);
                var pad = new PadControl();
                for (var t = 0; t < 30; t++)
                {
                    var ahead = t < 20 ? -0.8 : Math.Min(1, -0.8 + (t - 19) * 0.6);
                    var intent = pad.Produce(m, p.Index, new PadState { Move = new Vec2(0, t < 5 ? 0 : across), StickMode = true, Stick = new Vec2(ahead * sign, 0) });
                    if (intent.Action != ActionKind.None) return intent.Aim.Normalized().Y;
                    if (t >= 20) continue; // (he stays put: only the aim is being looked at)
                    var input = new TickInput();
                    input.SetIntent(p.Index, new PadControl().Produce(m, p.Index, new PadState { StickMode = true, Stick = new Vec2(ahead * sign, 0) }));
                    m.Step(input);
                }
                return double.NaN;
            }
            Assert.True(Aim(1) > Aim(0) + 0.02 && Aim(-1) < Aim(0) - 0.02, $"{Aim(-1):0.000} {Aim(0):0.000} {Aim(1):0.000}");
        }
    }
}
