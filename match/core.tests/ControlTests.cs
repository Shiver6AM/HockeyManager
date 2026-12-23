using System;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 8: the person's controls, the skill stick above all.</summary>
    public class ControlTests
    {
        private static void Drive(Sim.Match m, PadControl pad, PlayerState who, PadState state, int ticks = 1)
        {
            for (var t = 0; t < ticks; t++)
            {
                var input = new TickInput();
                input.SetIntent(who.Index, pad.Produce(m, who.Index, state));
                m.Step(input);
            }
        }

        /// <summary>A home skater with the puck at <paramref name="at"/>, facing the net he attacks.</summary>
        private static (Sim.Match m, PlayerState p, int sign) Carrier(Vec2 at, uint seed = 0)
        {
            var m = Ready(s => s.Seed += seed);
            var p = Skater(m, Side.Home);
            var sign = m.AttackSign(Side.Home);
            Place(p, new Vec2(at.X * sign, at.Y), sign > 0 ? 0 : Math.PI);
            Give(m, p);
            return (m, p, sign);
        }

        private static Vec2 Forehand(PlayerState p)
        {
            var f = Vec2.FromAngle(p.Facing);
            return new Vec2(-f.Y, f.X) * p.Hand;
        }

        [Fact]
        public void TheSkillStickPutsTheBladeAndThePuckAroundHimButNeverThroughHim()
        {
            var (m, p, _) = Carrier(new Vec2(0, 0));
            var pad = new PadControl();
            var f = Vec2.FromAngle(p.Facing);
            var fore = Forehand(p);

            // Full forehand: the blade out to the side at his reach, the puck on it.
            Drive(m, pad, p, new PadState { StickMode = true, Stick = fore }, 30);
            Assert.Equal(p.Index, m.Puck.Carrier);
            var off = p.Blade - p.Position;
            Assert.InRange(Vec2.Dot(off, fore), 0.85 * p.Reach, p.Reach + 0.01);
            Assert.True(Vec2.Distance(m.Puck.Position.XY, p.Blade) < 0.15);

            // Across to the backhand: less reach that way.
            Drive(m, pad, p, new PadState { StickMode = true, Stick = -fore }, 30);
            off = p.Blade - p.Position;
            Assert.True(Vec2.Dot(off, fore) < -0.5 * p.Reach && Vec2.Dot(off, fore) > -0.8 * p.Reach, $"backhand {Vec2.Dot(off, fore):F2}");

            // Pulled straight back: only a little behind the skates, and clear of his body.
            Drive(m, pad, p, new PadState { StickMode = true, Stick = -f }, 30);
            off = p.Blade - p.Position;
            Assert.True(Vec2.Dot(off, f) > -0.5 * p.Reach, "not far behind him");
            Assert.True(off.Length >= Stick.BodyClearance - 0.01, "not through his body");

            // Let go of the stick: back in front of him, handling the puck from side to side.
            var across = new System.Collections.Generic.List<double>();
            for (var t = 0; t < 120; t++)
            {
                Drive(m, pad, p, new PadState(), 1);
                off = p.Blade - p.Position;
                if (t < 30) continue;
                Assert.InRange(Vec2.Dot(off, f), 0.4 * p.Reach, 0.9 * p.Reach);
                across.Add(Vec2.Dot(off, fore));
            }
            Assert.InRange(across.Max() - across.Min(), 0.10, 1.0);
        }

        [Fact]
        public void AFlickOffTheDrawbackHasOnlyTheSwingLeftAndALongDrawbackIsASlapShot()
        {
            foreach (var (hold, expected) in new[] { (6, ActionKind.WristShot), (40, ActionKind.SlapShot) })
            {
                var (m, p, sign) = Carrier(new Vec2(15, 2));
                var pad = new PadControl();
                var f = Vec2.FromAngle(p.Facing);
                // Draw it back, then sweep it forward.
                Drive(m, pad, p, new PadState { StickMode = true, Stick = -f }, 6 + hold);
                Assert.True(p.Drawback > 0, "drawn back");
                var seen = ActionKind.None;
                var released = -1;
                foreach (var (k, t) in new[] { (-0.5, 0), (0.0, 1), (0.5, 2), (1.0, 3), (1.0, 4), (1.0, 5), (1.0, 6), (1.0, 7), (1.0, 8), (1.0, 9), (1.0, 10), (1.0, 11), (1.0, 12) })
                {
                    var intent = pad.Produce(m, p.Index, new PadState { StickMode = true, Stick = f * k });
                    if (intent.Action != ActionKind.None && seen == ActionKind.None) seen = intent.Action;
                    var input = new TickInput();
                    input.SetIntent(p.Index, intent);
                    m.Step(input);
                    if (released < 0 && m.Puck.Carrier < 0) released = t;
                }
                Assert.Equal(expected, seen);
                Assert.InRange(released, 3, ActionSpec.Of(expected).Swing + 3); // the windup was the drawback
                var v = m.Puck.Velocity.XY;
                Assert.True(v.X * sign > 15, $"toward the net, {v.X * sign:F1} m/s");
            }
        }

        [Fact]
        public void AFlickFromTheBackhandSideIsABackhand()
        {
            var (m, p, _) = Carrier(new Vec2(15, 0));
            var pad = new PadControl();
            var f = Vec2.FromAngle(p.Facing);
            Drive(m, pad, p, new PadState { StickMode = true, Stick = -Forehand(p) }, 20);
            var flick = pad.Produce(m, p.Index, new PadState { StickMode = true, Stick = f });
            Assert.Equal(ActionKind.Backhand, flick.Action);
        }

        [Fact]
        public void ASlowStickIsNotAFlickAndAStrokeBackIsNot()
        {
            var (m, p, _) = Carrier(new Vec2(15, 0));
            var pad = new PadControl();
            var f = Vec2.FromAngle(p.Facing);
            // A slow sweep from back to front over a second and a half.
            for (var t = 0; t <= 90; t++) Drive(m, pad, p, new PadState { StickMode = true, Stick = f * (-1 + 2.0 * t / 90) });
            Assert.Equal(p.Index, m.Puck.Carrier);
            // A quick pull back toward him.
            for (var t = 0; t < 4; t++)
            {
                var i = pad.Produce(m, p.Index, new PadState { StickMode = true, Stick = f * (1 - 0.6 * t) });
                Assert.Equal(ActionKind.None, i.Action);
            }
        }

        [Fact]
        public void HoldingShootDrawsThePuckBackSoALongHoldHasOnlyTheSwingLeft()
        {
            var (m, p, _) = Carrier(new Vec2(15, 0));
            var pad = new PadControl();
            var f = Vec2.FromAngle(p.Facing);
            Drive(m, pad, p, new PadState { Shoot = true }, 40);
            Assert.True(Vec2.Dot(p.Blade - p.Position, f) < 0.1 * p.Reach, "the blade is drawn back");
            Assert.Equal(p.Index, m.Puck.Carrier);
            var release = pad.Produce(m, p.Index, new PadState());
            Assert.Equal(ActionKind.SlapShot, release.Action);
            var input = new TickInput();
            input.SetIntent(p.Index, release);
            m.Step(input);
            var gone = 1;
            for (; gone < 30 && m.Puck.Carrier >= 0; gone++) m.Step(new TickInput());
            Assert.InRange(gone, ActionSpec.Of(ActionKind.SlapShot).Swing - 2, ActionSpec.Of(ActionKind.SlapShot).Swing + 2); // the windup's done: just the downswing, a tenth of a second or so
        }

        [Fact]
        public void AStickhandlerOrAProtectedPuckIsHarderToPoke()
        {
            int Knocked(Func<PlayerState, PadState> carrier)
            {
                var knocked = 0;
                for (uint seed = 0; seed < 240; seed++)
                {
                    var (m, c, _) = Carrier(new Vec2(0, 0), seed);
                    c.Facing = 0;
                    var d = Skater(m, Side.Away);
                    var pad = new PadControl();
                    Place(d, c.Blade + new Vec2(d.Reach + 0.3, 0), Math.PI);
                    for (var t = 0; t < 40; t++)
                    {
                        var input = new TickInput();
                        input.SetIntent(c.Index, pad.Produce(m, c.Index, carrier(c)));
                        if (t == 6) input.SetIntent(d.Index, SkaterIntent.Idle.WithAction(ActionKind.PokeCheck, new Vec2(-1, 0)));
                        m.Step(input);
                        c.Velocity = Vec2.Zero;
                        d.Velocity = Vec2.Zero;
                        c.Facing = 0;
                    }
                    if (m.Puck.Carrier != c.Index && m.PenaltyEvents.Count == 0 && m.DelayedPenalty == null) knocked++;
                }
                return knocked;
            }

            var still = Knocked(_ => new PadState());
            var tick = 0;
            // Side to side across his front, a full sweep every third of a second.
            var handling = Knocked(c => new PadState { StickMode = true, Stick = new Vec2(0.5, Math.Sin(++tick * 2 * Math.PI / 20)) });
            var shielded = Knocked(_ => new PadState { Protect = true });
            Assert.True(still >= 32, $"a still puck gets poked ({still}/240)");
            Assert.True(handling < still, $"a moving puck is harder to poke ({handling} vs {still} of 240)");
            Assert.True(shielded < still, $"a protected puck is harder to poke ({shielded} vs {still})");
        }

        [Fact]
        public void YouCantPokeThroughTheCarriersBody()
        {
            int Knocked(bool behind)
            {
                var knocked = 0;
                for (uint seed = 0; seed < 30; seed++)
                {
                    var (m, c, _) = Carrier(new Vec2(0, 0), seed);
                    Place(c, new Vec2(0, 0), 0);
                    Give(m, c);
                    var pad = new PadControl();
                    var d = Skater(m, Side.Away);
                    // The puck straight out in front of him at full reach. The poker's stick reaches
                    // it from right behind him (through him), or from the side.
                    var puck = new Vec2(c.Reach, 0);
                    var from = behind ? new Vec2(puck.X - d.Reach - 0.6, 0) : new Vec2(puck.X, d.Reach + 0.6);
                    var facing = behind ? 0 : -Math.PI / 2;
                    Place(d, from, facing);
                    for (var t = 0; t < 40; t++)
                    {
                        var input = new TickInput();
                        input.SetIntent(c.Index, pad.Produce(m, c.Index, new PadState { StickMode = true, Stick = new Vec2(1, 0) }));
                        if (t == 10) input.SetIntent(d.Index, SkaterIntent.Idle.WithAction(ActionKind.PokeCheck, Vec2.FromAngle(facing)));
                        m.Step(input);
                        c.Velocity = Vec2.Zero;
                        d.Velocity = Vec2.Zero;
                        c.Position = Vec2.Zero;
                        c.Facing = 0;
                        d.Position = from;
                        d.Facing = facing;
                    }
                    if (m.Puck.Carrier != c.Index && m.PenaltyEvents.Count == 0 && m.DelayedPenalty == null) knocked++;
                }
                return knocked;
            }
            Assert.True(Knocked(false) >= 4, "from the side it can be poked");
            Assert.Equal(0, Knocked(true));
        }

        [Fact]
        public void ProtectingTheKeepsItTighterAndSlower()
        {
            var (m, p, _) = Carrier(new Vec2(0, 0));
            p.Velocity = new Vec2(6, 0);
            var loose = m.WobbleAmplitude(p);
            var i = new PadControl().Produce(m, p.Index, new PadState { Protect = true, Move = new Vec2(1, 0) });
            p.Intent = i;
            Assert.True(m.WobbleAmplitude(p) < loose);

            // Skating flat out with and without protecting.
            double Top(bool protect)
            {
                var (mm, q, sign) = Carrier(new Vec2(-20, 0));
                var pad = new PadControl();
                Drive(mm, pad, q, new PadState { Move = new Vec2(sign, 0), Protect = protect }, 150);
                return q.Velocity.Length;
            }
            Assert.True(Top(true) < 0.8 * Top(false));
        }

        [Fact]
        public void APassAimedAtOpenIceGoesThereAndOneNearAMateGoesToHim()
        {
            var (m, p, sign) = Carrier(new Vec2(-5, 0));
            var mate = Skater(m, Side.Home, 1);
            Place(mate, new Vec2(sign * 3, 8));
            Assert.Equal(mate.Index, PadControl.PassTarget(m, p, new Vec2(sign * 4, 7), Vec2.Zero));
            Assert.Equal(-1, PadControl.PassTarget(m, p, new Vec2(sign * 10, -12), Vec2.Zero));
            var (kind, aim, _) = PadControl.PassTo(m, p, new Vec2(sign * 10, -12), Vec2.Zero, ActionKind.ForehandPass);
            Assert.Equal(ActionKind.ForehandPass, kind);
            var want = (new Vec2(sign * 10, -12) - p.Blade).Normalized();
            Assert.True(Vec2.Dot(aim.Normalized(), want) > 0.99);

            // Tap to pass flat, hold for a saucer: it fires on release.
            var pad = new PadControl();
            Assert.Equal(ActionKind.None, pad.Produce(m, p.Index, new PadState { Pass = true, AimAt = mate.Position }).Action);
            Assert.Equal(ActionKind.ForehandPass, pad.Produce(m, p.Index, new PadState { AimAt = mate.Position }).Action);
            pad = new PadControl();
            for (var t = 0; t < PadControl.SaucerHoldTicks + 1; t++) pad.Produce(m, p.Index, new PadState { Pass = true, AimAt = mate.Position });
            Assert.Equal(ActionKind.SaucerPass, pad.Produce(m, p.Index, new PadState { AimAt = mate.Position }).Action);
        }

        [Fact]
        public void ShotsGoToTheSideOfTheNetYouAimAt()
        {
            var (m, p, sign) = Carrier(new Vec2(15, 0));
            var net = RinkGeometry.Net(sign).GoalCentre;
            var (left, _) = PadControl.ShotAim(m, p, net + new Vec2(0, -0.6), Vec2.Zero);
            var (right, _) = PadControl.ShotAim(m, p, net + new Vec2(0, 0.6), Vec2.Zero);
            Assert.True(left.Y < right.Y);
            var (wide, _) = PadControl.ShotAim(m, p, net + new Vec2(0, 3), Vec2.Zero);
            Assert.True(Math.Abs(p.Blade.Y + wide.Y / Math.Abs(wide.X) * Math.Abs(net.X - p.Blade.X) - net.Y) <= 0.76, "kept inside the posts");
        }

        /// <summary>
        /// The owner's ask: pass, press shoot while it's on its way, and the receiver one-times it. Without
        /// the press he takes the pass, and the person has him from the moment it leaves.
        /// </summary>
        [Fact]
        public void ShootWhileYourPassIsOnItsWayIsAOneTimer()
        {
            int oneTimed = 0, unasked = 0, settled = 0;
            const int games = 30;
            for (uint seed = 0; seed < games; seed++)
            foreach (var ask in new[] { true, false })
            {
                var (m, p, sign) = Carrier(new Vec2(19, -6), seed);
                var ai = new TeamAI(m);
                var mate = Skater(m, Side.Home, 1);
                foreach (var o in m.Players.Where(q => q.OnIce && !q.IsGoalie && q != p && q != mate)) Place(o, new Vec2(-20 * sign, o.Index % 9 - 4));
                Place(mate, new Vec2(0, 3));
                m.Step(new TickInput()); // the puck is in the zone before he is: onside
                Place(mate, new Vec2(20 * sign, 3 + seed % 3), sign > 0 ? -0.6 : Math.PI + 0.6);
                var me = new PersonControl(ai, Side.Home);
                var swung = false;
                var took = false;
                for (var t = 0; t < 100 && m.Phase == MatchPhase.Play && !swung && !took; t++)
                {
                    me.Choose(m, false);
                    var pad = new PadState { AimAt = me.Receiving ? RinkGeometry.Net(sign).GoalCentre : mate.Position, Pass = t is > 2 and < 6 };
                    // A tap a little after the pass leaves, not a perfectly timed press.
                    if (ask && t > 14 && t < 19) pad.Shoot = true;
                    var input = new TickInput();
                    me.Produce(m, pad, input);
                    m.Step(input);
                    if (me.Receiving) Assert.Equal(mate.Index, me.Controlled);
                    swung = mate.Action == ActionKind.OneTimer && mate.ActionLanded;
                    took = m.Puck.Carrier == mate.Index;
                }
                if (ask && swung) oneTimed++;
                if (!ask && swung) unasked++;
                if (!ask && took) settled++;
            }
            Assert.True(oneTimed >= games * 0.8, $"{oneTimed} of {games} one-timed when asked");
            Assert.Equal(0, unasked);
            Assert.True(settled >= games * 0.8, $"{settled} of {games} taken when not asked");
        }

        [Fact]
        public void CallingForThePuckGetsTheAiCarrierToPassToYou()
        {
            var calledFor = 0;
            var quiet = 0;
            for (uint seed = 0; seed < 12; seed++)
            {
                foreach (var call in new[] { true, false })
                {
                    var setup = Fixtures.Setup(Fixtures.Regular);
                    setup.Seed += seed;
                    var m = new Sim.Match(setup, new MatchOptions { NoShiftChanges = true, HomeWinsFaceoffs = true });
                    var ai = new TeamAI(m);
                    while (m.Phase != MatchPhase.Play) m.Step(new TickInput());
                    var carrier = Skater(m, Side.Home);
                    Give(m, carrier);
                    var me = m.Players.First(p => p.OnIce && p.Side == Side.Home && !p.IsGoalie && p != carrier && p.Setup.Pos != "D");
                    ai.SetHuman(Side.Home, me.Index);
                    var pad = new PadControl();
                    var got = false;
                    for (var t = 0; t < 120 && m.Phase == MatchPhase.Play; t++)
                    {
                        var input = new TickInput();
                        ai.Produce(m, input);
                        input.SetIntent(me.Index, pad.Produce(m, me.Index, new PadState { CallForPuck = call }));
                        m.Step(input);
                        if (m.Puck.Carrier == me.Index || (m.Puck.Carrier < 0 && m.Puck.ReleasedBy == carrier.Index && m.Puck.Velocity.XY.Length > 4 && Vec2.Dot(m.Puck.Velocity.XY, me.Position - m.Puck.Position.XY) > 0.9 * m.Puck.Velocity.XY.Length * (me.Position - m.Puck.Position.XY).Length))
                        {
                            got = true;
                            break;
                        }
                    }
                    if (got && call) calledFor++;
                    if (got && !call) quiet++;
                }
            }
            Assert.True(calledFor > quiet, $"a call gets the pass more often ({calledFor} vs {quiet} of 12)");
            Assert.True(calledFor >= 6, $"a call usually gets the pass ({calledFor} of 12)");
        }
    }
}
