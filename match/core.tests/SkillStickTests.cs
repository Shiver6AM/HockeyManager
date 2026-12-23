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

            public Rig(double facing = 0, bool puck = true)
            {
                P = Skater(M, Side.Home);
                Place(P, new Vec2(0, 0), facing);
                if (puck) Give(M, P);
            }

            /// <summary>The thumb at x (right) and y (up) for some ticks, in a straight line from where it was.</summary>
            public Rig To(double x, double y, int ticks, int hold = 0)
            {
                var from = _at;
                for (var t = 1; t <= ticks + hold; t++)
                {
                    _at = from + (new Vec2(x, y) - from) * Math.Min(1, t / (double)ticks);
                    var intent = Pad.Produce(M, P.Index, new PadState { StickMode = _at.Length > 0.15, Stick = new Vec2(_at.Y, -_at.X), Up = Up });
                    if (intent.Action != ActionKind.None) Seen.Add(intent.Action);
                    var input = new TickInput();
                    input.SetIntent(P.Index, intent);
                    M.Step(input);
                }
                return this;
            }

            private Vec2 _at;
            /// <summary>Which side of him, across the screen, the blade is (right is positive), as a part of his reach.</summary>
            public double Right => -(P.Blade - P.Position).Y / P.Reach;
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

        [Fact]
        public void ThePuckGoesToTheSideYouPushWhicheverWayHesSkating()
        {
            foreach (var facing in new[] { 0, 0.9, -0.9, Math.PI, Math.PI - 0.9 })
            {
                var r = new Rig(facing).To(1, 0, 4, 20);
                var right = r.Right;
                r.To(-1, 0, 6, 20);
                Assert.True(right - r.Right > 0.9, $"facing {facing:0.0}: right went {right:0.00}, left {r.Right:0.00}");
                Assert.Empty(r.Seen);
                Assert.Equal(r.P.Index, r.M.Puck.Carrier);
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
            Assert.True(nearest < 0.35 * r.P.Reach, $"pulled in to {nearest / r.P.Reach:0.00}");
            Assert.Empty(r.Seen);
            Assert.Equal(r.P.Index, r.M.Puck.Carrier);
        }

        [Fact]
        public void ShotsFromTheSides()
        {
            foreach (var facing in new[] { 0, Math.PI })
            {
                var fore = new Rig(facing);
                var side = (facing == 0 ? 1 : -1) * -fore.P.Hand;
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
