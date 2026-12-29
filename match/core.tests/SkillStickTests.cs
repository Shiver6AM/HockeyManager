using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 15.16: the skill stick as hockey games have it. Side to side handles, back winds up, up shoots.</summary>
    public class SkillStickTests
    {
        /// <summary>Up the screen is toward +X here, so right on the stick is -Y.</summary>
        private static readonly Vec2 Up = new Vec2(1, 0);

        private sealed class Rig
        {
            public readonly Sim.Match M = Ready();
            public readonly PlayerState P;
            public readonly PadControl Pad = new PadControl();
            public readonly List<ActionKind> Seen = new List<ActionKind>();

            public Rig(double facing = 0, bool puck = true, Side side = Side.Home)
            {
                P = Skater(M, side);
                Place(P, new Vec2(0, 0), facing);
                if (puck) Give(M, P);
            }

            /// <summary>The thumb at x (right) and y (up) for some ticks, in a straight line from where it was.</summary>
            public Rig To(double x, double y, int ticks, int hold = 0, bool click = false)
            {
                var from = _at;
                for (var t = 1; t <= ticks + hold; t++)
                {
                    _at = from + (new Vec2(x, y) - from) * Math.Min(1, t / (double)ticks);
                    var intent = Pad.Produce(M, P.Index, new PadState { StickMode = _at.Length > 0.15, Stick = new Vec2(_at.Y, -_at.X), Up = Up, Toe = click });
                    // (A shot is asked for on every tick of his swing, so that it can still be aimed: that's one shot.)
                    if (intent.Action != ActionKind.None && intent.Action != _asked) Seen.Add(intent.Action);
                    _asked = intent.Action;
                    var input = new TickInput();
                    input.SetIntent(P.Index, intent);
                    M.Step(input);
                }
                return this;
            }

            private Vec2 _at;
            private ActionKind _asked;
            /// <summary>How far to his own right the blade is (his left is negative), as a part of his reach.</summary>
            public double Right => Vec2.Dot(P.Blade - P.Position, new Vec2(Math.Sin(P.Facing), -Math.Cos(P.Facing))) / P.Reach;
        }

        [Fact]
        public void UpShootsWhicheverWayHesFacingAndHoweverSlowly()
        {
            foreach (var facing in new[] { 0, 0.8, 1.57, 2.4, Math.PI, -1.57 })
            foreach (var ticks in new[] { 1, 4, 12, 40 })
            {
                var r = new Rig(facing).To(0, 0, 1, 10).To(0, 1, ticks, 10);
                Assert.True(r.Seen.Count == 1 && ActionSpec.Of(r.Seen[0]).IsShot, $"facing {facing:0.0}, {ticks} ticks: {string.Join(" ", r.Seen)}");
            }
            Assert.Equal(ActionKind.SnapShot, new Rig().To(0, 0, 1, 10).To(0, 1, 3).Seen.Single());
        }

        [Fact]
        public void BackThenUpIsASlapShotAShortPullAWristShotAndLettingGoAFake()
        {
            Assert.Equal(ActionKind.SlapShot, new Rig().To(0, -1, 3, 10).To(0, 1, 4).Seen.Single());
            Assert.Equal(ActionKind.SlapShot, new Rig().To(0, -1, 3, 60).To(0, 1, 10).Seen.Single()); // no hurry
            Assert.Equal(ActionKind.WristShot, new Rig().To(0, -0.8, 3, 1).To(0, 1, 4).Seen.Single());

            var fake = new Rig().To(0, -1, 3, 25);
            Assert.True(fake.P.Drawback > 0 && fake.Pad.Charge >= 1, "wound up");
            fake.To(0, 0, 3, 40);
            Assert.Empty(fake.Seen);
            Assert.Equal(fake.P.Index, fake.M.Puck.Carrier);
            Assert.Equal(0, fake.Pad.Charge);
            Assert.Equal(ActionKind.SnapShot, fake.To(0, 1, 3).Seen.Single()); // the fake is forgotten
        }

        /// <summary>The owner's call: pulling back is the windup, and pushing forward only swings. It used to start the windup over.</summary>
        [Fact]
        public void PushingForwardOnlySwingsHoweverLongItWasPulled()
        {
            var speeds = new List<double>();
            foreach (var hold in new[] { 7, 14, 24, 60 })
            {
                var r = new Rig().To(0, -1, 3, hold);
                Assert.True(r.P.Drawback >= ActionSpec.SlapFrom, $"held {hold}: {r.P.Drawback}");
                Assert.True(Vec2.Dot(r.P.Blade - r.P.Position, Vec2.FromAngle(r.P.Facing)) > 0.3 * r.P.Reach, "the puck waits in front of him while the stick goes up");
                var ticks = 0;
                for (; ticks < 40 && r.M.Puck.Carrier >= 0; ticks++) r.To(0, 1, 1);
                Assert.Equal(ActionKind.SlapShot, r.Seen.Single());
                Assert.InRange(ticks, 6, 10);
                speeds.Add(r.M.Puck.Velocity.XY.Length);
            }
            for (var k = 1; k < 3; k++) Assert.True(speeds[k] > speeds[k - 1] + 1, "further back, harder: " + string.Join(" ", speeds));
            Assert.InRange(speeds[3] / speeds[2], 0.98, 1.02); // it's as high as it goes
            Assert.InRange(speeds[0] / speeds[3], 0.75, 0.9);
        }

        /// <summary>The left stick picks the corner. Once the puck has gone that thumb used to be steering again, and he whipped round to face it.</summary>
        [Fact]
        public void AimingAtALowCornerDoesntSpinHimRoundAfterTheShot()
        {
            foreach (var back in new[] { 3, 25 })
            foreach (var move in new[] { new Vec2(-1, 0), new Vec2(-0.7, -0.7), new Vec2(0, 1) })
            {
                var m = Ready();
                var p = Skater(m, Side.Home);
                Place(p, new Vec2(16 * m.AttackSign(Side.Home), 1), m.AttackSign(Side.Home) > 0 ? 0 : Math.PI);
                Give(m, p);
                var pad = new PadControl();
                var (gone, facing, most) = (0, 0.0, 0.0);
                var up = new Vec2(m.AttackSign(Side.Home), 0);
                for (var t = 0; t < 120 && gone < 30; t++)
                {
                    var y = gone > 0 ? 0 : t < 3 ? -(t + 1) / 3.0 : t < back ? -1 : Math.Min(1, (t - back) * 0.5);
                    var input = new TickInput();
                    input.SetIntent(p.Index, pad.Produce(m, p.Index, new PadState { StickMode = Math.Abs(y) > 0.15, Stick = up * y, Up = up, Move = t < 2 ? Vec2.Zero : move * m.AttackSign(Side.Home) }));
                    m.Step(input);
                    if (gone == 0 && m.Puck.Carrier == p.Index) continue;
                    if (gone++ == 0) facing = p.Facing;
                    most = Math.Max(most, Math.Abs(Skating.Normalize(p.Facing - facing)));
                }
                Assert.True(gone == 30, "he shot");
                Assert.True(most < 0.9, $"pulled {back}, aiming {move.X:0.0} {move.Y:0.0}: he turned {most * 180 / Math.PI:0} degrees");
            }
        }

        [Fact]
        public void LeftIsHisLeftAndRightIsHisRightWhicheverWayHesFacing()
        {
            for (var facing = -3.0; facing < 3.3; facing += 0.5)
            {
                var r = new Rig(facing).To(1, 0, 4, 20);
                Assert.True(r.Right > 0.6, $"facing {facing:0.0}: right went {r.Right:0.00}");
                r.To(-1, 0, 6, 20);
                Assert.True(r.Right < -0.6, $"facing {facing:0.0}: left went {r.Right:0.00}");
                Assert.Empty(r.Seen);
                Assert.Equal(r.P.Index, r.M.Puck.Carrier);

                // Without the puck his blade goes the same way.
                r = new Rig(facing, puck: false).To(1, 0, 20, 20);
                Assert.True(r.Right > 0.6, $"facing {facing:0.0}, no puck: right went {r.Right:0.00}");
            }
        }

        /// <summary>The owner's call: playing the away team, left and right are the screen's, so they swap when he comes down it.</summary>
        [Fact]
        public void PlayingTheAwayTeamLeftAndRightMatchTheScreen()
        {
            foreach (var puck in new[] { true, false })
            foreach (var (facing, screen) in new[] { (0.0, 1), (0.8, 1), (-0.8, 1), (Math.PI, -1), (Math.PI - 0.8, -1), (0.8 - Math.PI, -1) })
            {
                var r = new Rig(facing, puck, Side.Away).To(1, 0, puck ? 4 : 20, 20);
                Assert.True(r.Right * screen > 0.6, $"facing {facing:0.0}, puck {puck}: right went {r.Right:0.00} to his right");
                r.To(-1, 0, puck ? 6 : 30, 20);
                Assert.True(r.Right * screen < -0.6, $"facing {facing:0.0}, puck {puck}: left went {r.Right:0.00} to his right");
            }
            // Turning while the puck is held out to a side doesn't throw it across him.
            var turning = new Rig(0, true, Side.Away).To(1, 0, 4, 20);
            for (var a = 0.0; a <= 3.1; a += 0.1)
            {
                turning.P.Facing = a;
                turning.To(1, 0, 1, 2);
                Assert.True(turning.Pad.Produce(turning.M, turning.P.Index, new PadState { StickMode = true, Stick = new Vec2(0, -1), Up = Up }).Aim.Y * -turning.P.Hand > 0, $"at {a:0.0} the blade changed sides");
            }
        }

        [Fact]
        public void HandlingItInFrontOfHimAndDraggingItAcrossNeverShoots()
        {
            var r = new Rig();
            for (var k = 0; k < 6; k++) r.To(k % 2 == 0 ? 1 : -1, 0.2, 6, 3);
            var f = Vec2.FromAngle(r.P.Facing);
            Assert.True(Vec2.Dot(r.P.Blade - r.P.Position, f) > 0.25 * r.P.Reach, "in front of him, not beside him");
            // Around the bottom from one side to the other: pulled in close, then across.
            r.To(1, 0, 4, 10);
            var nearest = 9.0;
            for (var a = 0; a <= 12; a++)
            {
                r.To(Math.Cos(Math.PI * a / 12), -Math.Sin(Math.PI * a / 12), 1);
                nearest = Math.Min(nearest, Vec2.Dot(r.P.Blade - r.P.Position, f));
            }
            r.To(-1, 0, 1, 15);
            Assert.True(nearest < 0.42 * r.P.Reach, $"pulled in to {nearest / r.P.Reach:0.00}");
            Assert.Empty(r.Seen);
            Assert.Equal(r.P.Index, r.M.Puck.Carrier);
        }

        /// <summary>Stage 15.17. The stick clicked in and pulled down, or rolled down from his forehand.</summary>
        [Fact]
        public void AToeDragHooksThePuckInToHisFeetAndNeverWindsUp()
        {
            foreach (var clicked in new[] { true, false })
            foreach (var facing in new[] { 0, 2.0 })
            {
                var r = new Rig(facing);
                var fore = -r.P.Hand;
                r.To(fore, 0, 4, 15);
                var f = Vec2.FromAngle(r.P.Facing);
                double Ahead() => Vec2.Dot(r.P.Blade - r.P.Position, f) / r.P.Reach;
                double Out() => r.Right * fore;
                Assert.True(Out() > 0.8, "out wide first");
                Assert.False(r.P.Intent.Has(IntentButtons.Toe));
                if (clicked) r.To(0, 0, 3).To(0, 0, 2, click: true).To(0, -1, 3);
                else for (var a = 1; a <= 6; a++) r.To(fore * Math.Cos(Math.PI / 2 * a / 6), -Math.Sin(Math.PI / 2 * a / 6), 1);
                Assert.True(r.P.Intent.Has(IntentButtons.Toe), $"clicked {clicked}: hooked");
                // Held there: in at his feet, in front of him, and still no slap shot coming.
                r.To(0, -1, 1, 40);
                Assert.True(r.P.Intent.Has(IntentButtons.Toe) && r.P.Drawback == 0 && r.Pad.Charge == 0, $"clicked {clicked}: {r.P.Drawback} drawn back, charge {r.Pad.Charge}");
                Assert.InRange(Ahead(), 0.35, 0.6);
                Assert.InRange(Out(), 0.0, 0.4);
                Assert.Equal(r.P.Index, r.M.Puck.Carrier);
                Assert.Empty(r.Seen);
                Assert.Equal(ActionKind.SnapShot, r.To(0, 1, 4).Seen.Single());
            }
        }

        [Fact]
        public void AToeDragTakenAcrossIsABackhandAndAStraightPullIsStillAWindup()
        {
            var r = new Rig();
            var fore = -r.P.Hand;
            r.To(fore, 0, 4, 10);
            for (var a = 1; a <= 12; a++) r.To(fore * Math.Cos(Math.PI * a / 12), -Math.Sin(Math.PI * a / 12), 1);
            r.To(-fore, 0, 1, 8);
            Assert.False(r.P.Intent.Has(IntentButtons.Toe));
            Assert.True(r.Right * fore < -0.5, $"across him, {r.Right * fore:0.00}");
            Assert.Equal(ActionKind.Backhand, r.To(0, 1, 4).Seen.Single());

            // Out wide, back through the middle and down is a windup, not a drag.
            r = new Rig().To(fore, 0, 4, 10).To(0, 0, 3).To(0, -1, 3, 12);
            Assert.False(r.P.Intent.Has(IntentButtons.Toe));
            Assert.Equal(ActionKind.SlapShot, r.To(0, 1, 4).Seen.Single());

            // A click he does nothing with is forgotten.
            r = new Rig().To(0, 0, 2, click: true).To(0, 0, 1, SkillStick.ClickWait + 2).To(0, -1, 3, 12);
            Assert.Equal(ActionKind.SlapShot, r.To(0, 1, 4).Seen.Single());
        }

        [Fact]
        public void ShotsFromTheSides()
        {
            foreach (var facing in new[] { 0, Math.PI })
            {
                var fore = new Rig(facing);
                var side = -fore.P.Hand;
                Assert.Equal(ActionKind.WristShot, fore.To(side, 0, 3, 12).To(0, 1, 4).Seen.Single());
                Assert.Equal(ActionKind.Backhand, new Rig(facing).To(-side, 0, 3, 12).To(0, 1, 4).Seen.Single());
            }
        }

        [Fact]
        public void AStickAlreadyUpWhenThePuckArrivesDoesntShoot()
        {
            var r = new Rig(0, puck: false);
            r.To(0, 1, 30, 10);
            r.Seen.Clear();
            Give(r.M, r.P);
            r.To(0, 1, 1, 30);
            Assert.Empty(r.Seen);
            Assert.Single(r.To(0, 0, 2).To(0, 1, 3).Seen);
        }

        [Fact]
        public void AGentlePushShootsAsHardAsAQuickOne()
        {
            double Speed(int ticks)
            {
                var r = new Rig().To(0, -1, 3, 40).To(0, 1, ticks);
                for (var t = 0; t < 40 && r.M.Puck.Carrier >= 0; t++) r.To(0, 1, 1);
                return r.M.Puck.Velocity.XY.Length;
            }
            Assert.InRange(Speed(14) / Speed(2), 0.95, 1.05);
        }
    }
}
