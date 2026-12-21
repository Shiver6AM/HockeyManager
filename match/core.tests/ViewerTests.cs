using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 4's core side: what the Unity viewer and live mode stand on.</summary>
    public class ViewerTests
    {
        private static byte[] Record(MatchSetup s)
        {
            using var ms = new MemoryStream();
            MatchRunner.Play(s, new IInputSource[] { new WanderBot(s.Seed), new PlaceholderDirector(s.Seed) }, ms);
            return ms.ToArray();
        }

        [Fact]
        public void TheReplayCursorScrubsBothWaysAndMatchesThePlayedGame()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var rec = Record(setup);
            var cursor = new ReplayCursor(new MemoryStream(rec));
            Assert.True(cursor.TickCount > 200000);

            // Reference frames straight from a forward replay.
            var reference = new Dictionary<int, ulong>();
            var straight = new ReplayCursor(new MemoryStream(rec));
            var marks = new[] { 0, 1, 599, 600, 601, 5000, 33333, 70000, cursor.TickCount };
            foreach (var t in marks.OrderBy(x => x))
            {
                straight.Seek(t);
                reference[t] = straight.Match.StateHash();
            }

            // Jump around: forward, back, back past keyframes, to the end and back to the start.
            foreach (var t in new[] { 70000, 5000, 33333, 600, 601, 599, cursor.TickCount, 1, 0, 33333 })
            {
                cursor.Seek(t);
                Assert.Equal(t, cursor.Tick);
                Assert.Equal(reference[t], cursor.Match.StateHash());
            }
            Assert.True(cursor.Match.Events.Count > 0);
        }

        [Fact]
        public void FramesCaptureTheMatchAndInterpolateWithoutSlidingAcrossTheRink()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var m = new Sim.Match(setup);
            var a = new MatchFrame();
            var b = new MatchFrame();
            for (var t = 0; t < 200; t++) m.Step(new TickInput());
            a.Capture(m);
            m.Step(new TickInput());
            b.Capture(m);
            Assert.Equal(m.Players.Count, b.Players.Length);
            Assert.Equal(m.Puck.Position, b.Puck);
            // 200 ticks in: one second lining up for the opening faceoff, then the clock runs.
            Assert.InRange(a.ClockLeft, 1195, 1200);
            Assert.True(b.ClockLeft <= a.ClockLeft);

            var p0 = new PlayerFrame { Position = new Vec2(0, 0), OnIce = true };
            var p1 = new PlayerFrame { Position = new Vec2(0.1, 0), OnIce = true };
            Assert.Equal(0.05, MatchFrame.Lerp(p0, p1, 0.5).X, 9);
            var far = new PlayerFrame { Position = new Vec2(20, 0), OnIce = true };
            Assert.Equal(20, MatchFrame.Lerp(p0, far, 0.5).X);
        }

        [Fact]
        public void APuckInTheNetStopsPlayThenAFaceoffFollows()
        {
            var m = SkaterPhysicsTests.Ready(options: new MatchOptions { EmptyNets = true });
            var net = RinkGeometry.Net(1);
            m.Puck.Position = new Vec3(net.GoalCentre.X - 3, 0.2, 0.2);
            m.Puck.Velocity = new Vec3(25, 0, 1);
            var stopped = -1;
            for (var t = 0; t < 400; t++)
            {
                m.Step(new TickInput());
                if (stopped < 0 && m.Phase == MatchPhase.Stoppage) stopped = m.Tick;
                if (m.Phase == MatchPhase.Faceoff) break;
            }
            Assert.True(stopped > 0, "play should stop");
            Assert.Equal(MatchPhase.Faceoff, m.Phase);
            Assert.True(m.Tick - stopped >= Sim.Match.StoppageTicks - 1);
        }

        [Fact]
        public void ThePredictedPathIsWhereALoosePuckGoes()
        {
            var m = SkaterPhysicsTests.Ready();
            m.Puck.Position = new Vec3(-5, 3, 0);
            m.Puck.Velocity = new Vec3(14, 9, 0);
            var path = new List<Vec3>();
            PuckPrediction.Predict(m.Puck.Position, m.Puck.Velocity, false, 60, path, every: 1);
            for (var t = 0; t < 60; t++) m.Step(new TickInput());
            Assert.True(Vec3Distance(path.Last(), m.Puck.Position) < 0.05 || m.Puck.Carrier >= 0, $"{path.Last()} vs {m.Puck.Position}");
        }

        private static double Vec3Distance(Vec3 a, Vec3 b) => (a - b).Length;

        /// <summary>
        /// Stage 4's exit check, played headless through the same controls Unity uses: carry the puck,
        /// pass to a still teammate, take control of him, and score on an empty net.
        /// </summary>
        [Fact]
        public void SkateCarryPassAndScoreOnAnEmptyNetWithThePad()
        {
            var options = new MatchOptions { EmptyNets = true, NoShiftChanges = true, HomeWinsFaceoffs = true };
            var setup = Fixtures.Setup(Fixtures.Regular);
            foreach (var pos in new[] { "C", "LW", "RW" })
            {
                var p = SkaterPhysicsTests.OnIce(setup, Side.Home, pos);
                p.Skater!.Handling = 85;
                p.Skater.Passing = 85;
                p.Skater.Shooting = 85;
            }
            var m = new Sim.Match(setup, options);
            while (m.Phase != MatchPhase.Play) m.Step(new TickInput());
            Assert.True(m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side == Side.Home, "home wins the draw");

            // Opponents out of the way along the far boards.
            var k = 0;
            foreach (var o in m.Players.Where(p => p.OnIce && p.Side == Side.Away)) SkaterPhysicsTests.Place(o, new Vec2(-25 + 3 * k++, -RinkGeometry.HalfWidth + 1.5));
            var sign = m.AttackSign(Side.Home);
            var carrier = m.Players[m.Puck.Carrier];
            var mate = m.Players.First(p => p.OnIce && p.Side == Side.Home && !p.IsGoalie && p != carrier && p.Setup.Pos != "D");
            SkaterPhysicsTests.Place(mate, new Vec2(sign * 14, 6), sign > 0 ? Math.PI : 0);

            var pad = new PadControl();
            void Drive(PlayerState who, PadState state)
            {
                var input = new TickInput();
                input.SetIntent(who.Index, pad.Produce(m, who.Index, state));
                m.Step(input);
            }

            // Carry it up the ice.
            for (var t = 0; t < 60; t++) Drive(carrier, new PadState { Move = new Vec2(sign, 0) });
            Assert.Equal(carrier.Index, m.Puck.Carrier);

            // Pass to the still teammate: the stick points at him.
            Drive(carrier, new PadState { Move = (mate.Position - carrier.Position).Normalized(), Pass = true });
            for (var t = 0; t < 150 && m.Puck.Carrier != mate.Index; t++) Drive(carrier, new PadState());
            Assert.Equal(mate.Index, m.Puck.Carrier);

            // Take him to the net and shoot.
            pad = new PadControl();
            var goal = RinkGeometry.Net(sign).GoalCentre;
            for (var t = 0; t < 300 && Math.Abs(goal.X - mate.Position.X) > 9; t++) Drive(mate, new PadState { Move = (goal - mate.Position).Normalized() });
            Assert.Equal(mate.Index, m.Puck.Carrier);
            for (var t = 0; t < 3; t++) Drive(mate, new PadState { Shoot = true });
            for (var t = 0; t < 120 && m.Phase == MatchPhase.Play; t++) Drive(mate, new PadState());
            Assert.Equal(MatchPhase.Stoppage, m.Phase);
            Assert.Equal(StoppageReason.InNet, m.Stoppage);
        }

        [Fact]
        public void HoldingShootGivesASlapShotAndTappingAWristShot()
        {
            var m = SkaterPhysicsTests.Ready();
            var p = SkaterPhysicsTests.Skater(m, Side.Home);
            SkaterPhysicsTests.Place(p, new Vec2(0, 0));
            SkaterPhysicsTests.Give(m, p);
            var pad = new PadControl();
            var tap = new[] { true, true, false };
            ActionKind seen = ActionKind.None;
            foreach (var s in tap)
            {
                var i = pad.Produce(m, p.Index, new PadState { Shoot = s });
                if (i.Action != ActionKind.None) seen = i.Action;
            }
            Assert.Equal(ActionKind.WristShot, seen);
            pad = new PadControl();
            seen = ActionKind.None;
            for (var t = 0; t < PadControl.SlapHoldTicks + 2; t++) pad.Produce(m, p.Index, new PadState { Shoot = true });
            var release = pad.Produce(m, p.Index, new PadState());
            Assert.Equal(ActionKind.SlapShot, release.Action);
        }
    }
}
