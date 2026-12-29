using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using Xunit;
using Xunit.Abstractions;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>The owner's list from playtest 41: penalties for a reason, sticks from behind, the flip, pinning, and a stick lift that's heard.</summary>
    public class PlaytestListTests
    {
        private readonly ITestOutputHelper _out;
        public PlaytestListTests(ITestOutputHelper output) => _out = output;

        private static Sim.Match Strict(uint seed) => Ready(s => (s.Seed, s.Rules.Sliders.Penalties) = (seed, 6));

        private static void Give(Sim.Match m, PlayerState p)
        {
            m.Puck.Carrier = p.Index;
            m.Puck.Position = new Vec3(p.Blade, 0);
            m.Puck.CarryTicks = 30;
        }

        /// <summary>What's called when a check lands, over many games with the referees at their strictest.</summary>
        private static List<string> Called(double hitter, double target, int gone, uint n = 40)
        {
            var calls = new List<string>();
            for (uint k = 1; k <= n; k++)
            {
                var m = Strict(k);
                var h = Skater(m, Side.Home);
                var t = Skater(m, Side.Away);
                Place(h, new Vec2(-0.9, 0));
                Place(t, new Vec2(0, 0), Math.PI);
                h.Velocity = new Vec2(hitter, 0);
                t.Velocity = new Vec2(-target, 0);
                if (gone < 0) Give(m, t);
                else
                {
                    t.HadIt = m.Tick - gone;
                    m.Puck.Position = new Vec3(20, 8, 0);
                }
                (h.Action, h.ActionPhase, h.ActionTicks, h.ActionLanded, h.ActionAim) = (ActionKind.BodyCheck, ActionPhase.Release, 0, false, new Vec2(1, 0));
                var hits = h.Hits;
                for (var i = 0; i < 20 && h.Hits == hits; i++) m.Step(new TickInput());
                if (h.Hits == hits) continue;
                calls.Add(m.DelayedPenalty == Side.Home || m.PenaltyEvents.Count > 0 ? "yes" : "no");
            }
            return calls;
        }

        [Fact]
        public void AHitOnTheManWithThePuckOrOneWhoHasJustLetItGoIsClean()
        {
            foreach (var gone in new[] { -1, 0, 20, 40 })
            {
                var calls = Called(4, 1, gone);
                _out.WriteLine($"puck gone {gone} ticks: {calls.Count(c => c == "yes")} of {calls.Count} called");
                Assert.True(calls.Count > 25, $"only {calls.Count} landed");
                Assert.DoesNotContain("yes", calls);
            }
            var late = Called(4, 1, 200);
            Assert.True(late.Count(c => c == "yes") > late.Count / 3, "hitting a man who hasn't had it for three seconds is still interference");
        }

        [Fact]
        public void AManStandingStillCannotCharge()
        {
            Assert.DoesNotContain("yes", Called(0.1, 9, -1));
            Assert.Contains("yes", Called(10, 0, -1));
        }

        [Fact]
        public void APersonIsNeverCalledForOnlySkatingBehindSomebody()
        {
            int Calls(IntentButtons who)
            {
                var called = 0;
                for (uint k = 1; k <= 12; k++)
                {
                    var m = Strict(k);
                    var c = Skater(m, Side.Away);
                    var p = Skater(m, Side.Home);
                    for (var i = 0; i < 90; i++)
                    {
                        // Right on his heels, all the way.
                        Place(c, new Vec2(-10 + i * 0.1, 0));
                        Place(p, c.Position - new Vec2(1.0, 0));
                        c.Velocity = p.Velocity = new Vec2(6, 0);
                        Give(m, c);
                        var input = new TickInput();
                        input.SetIntent(p.Index, SkaterIntent.Skate(new Vec2(1, 0), 1, who));
                        input.SetIntent(c.Index, SkaterIntent.Skate(new Vec2(1, 0), 1));
                        m.Step(input);
                        if (m.DelayedPenalty != Side.Home && m.PenaltyEvents.Count == 0) continue;
                        called++;
                        break;
                    }
                }
                return called;
            }
            Assert.Equal(0, Calls(IntentButtons.Person | IntentButtons.Direct));
            Assert.True(Calls(IntentButtons.None) > 0, "the computer's man hanging on is still called");
        }

        [Fact]
        public void AFlipComesDownInPlayWhereverHeIsAndWhicheverWayHePoints()
        {
            var (landed, tops) = (new List<double>(), new List<double>());
            for (uint k = 1; k <= 60; k++)
            {
                var m = Ready(s => s.Seed = k);
                var p = Skater(m, Side.Home);
                var f = new AttackFrame(m.AttackSign(Side.Home));
                var rng = new Rng(k);
                var from = f.At(-24 + 30 * rng.Next(), -11 + 22 * rng.Next());
                foreach (var q in m.Players) if (q.OnIce && q != p) Place(q, new Vec2(-29.5, 0) * m.AttackSign(Side.Home) + Vec2.FromAngle(q.Index));
                Place(p, from, m.AttackSign(Side.Home) > 0 ? 0 : Math.PI);
                Give(m, p);
                var pad = new PadControl();
                var way = Vec2.FromAngle((m.AttackSign(Side.Home) > 0 ? 0 : Math.PI) + (rng.Next() - 0.5) * 2);
                var top = 0.0;
                var flew = false;
                for (var i = 0; i < 260 && m.Phase == MatchPhase.Play; i++)
                {
                    var input = new TickInput();
                    if (i < 25) input.SetIntent(p.Index, pad.Produce(m, p.Index, new PadState { Move = way, Block = i > 1 && i < 5 }));
                    m.Step(input);
                    top = Math.Max(top, m.Puck.Position.Z);
                    if (m.Puck.Flipped) flew = true;
                    else if (flew) break;
                }
                Assert.True(flew, $"{k}: it was never flipped");
                Assert.True(m.Stoppage != StoppageReason.OutOfPlay, $"{k}: out of play from {from}");
                tops.Add(top);
                landed.Add(f.U(m.Puck.Position.XY) - f.U(from));
            }
            _out.WriteLine($"{tops.Average():0.0} m up, {tops.Min():0.0} to {tops.Max():0.0}"); _out.WriteLine($"it comes down {landed.Average():0.0} m up the ice, {landed.Min():0.0} to {landed.Max():0.0}");
            Assert.True(tops.Min() > 2.1 && landed.Average() > 8);
        }

        [Fact]
        public void AFlipKeepsSlidingWhereItLandsAndFromHisOwnHalfItIsntIcing()
        {
            var (kept, slid) = (new List<double>(), new List<double>());
            foreach (var u in new[] { -25.0, -20, -15, -10, -5, -1, 3, 6 })
                foreach (var y in new[] { -6.0, 0, 6 })
                {
                    var m = Ready(s => s.Seed = 5);
                    var p = Skater(m, Side.Home);
                    var f = new AttackFrame(m.AttackSign(Side.Home));
                    // Nobody in its way.
                    foreach (var q in m.Players) if (q.OnIce && q != p) Place(q, f.At(-28.5, 9) + Vec2.FromAngle(q.Index) * 0.5);
                    Place(p, f.At(u, y), f.Sign > 0 ? 0 : Math.PI);
                    Give(m, p);
                    var (aim, loft) = Decisions.Flip(p, Decisions.FlipSpot(m, p, f.At(1, 0)));
                    double before = 0, after = 0, farthest = -99;
                    Vec2? landed = null;
                    for (var i = 0; i < 900 && m.Phase == MatchPhase.Play; i++)
                    {
                        var input = new TickInput();
                        if (i == 2) input.SetIntent(p.Index, SkaterIntent.Idle.WithAction(ActionKind.FlipDump, aim, loft));
                        else input.SetIntent(p.Index, SkaterIntent.Idle);
                        var flying = m.Puck.Flipped;
                        if (flying) before = m.Puck.Velocity.XY.Length;
                        m.Step(input);
                        if (flying && !m.Puck.Flipped) (landed, after) = (m.Puck.Position.XY, m.Puck.Velocity.XY.Length);
                        if (landed != null) farthest = Math.Max(farthest, f.U(m.Puck.Position.XY));
                        if (landed != null && m.Puck.Velocity.XY.Length < 0.1) break;
                    }
                    Assert.True(landed != null, $"from {u}, {y} it never came down");
                    kept.Add(after / before);
                    slid.Add(farthest - f.U(landed!.Value));
                    if (u < 0) Assert.True(farthest < RinkGeometry.GoalLineX - 1, $"from {u}, {y} it runs to {farthest:0.0}: icing");
                }
            _out.WriteLine($"keeps {kept.Average():0.00} of its speed ({kept.Min():0.00} to {kept.Max():0.00}) and slides {slid.Average():0.0} m on, {slid.Min():0.0} to {slid.Max():0.0}");
            Assert.True(kept.Min() > 0.5, "it all but stops where it lands");
            Assert.True(slid.Average() > 9 && slid.Min() > 5, "it doesn't get anywhere once it's down");
        }

        [Fact]
        public void SentTheLengthOfTheIceItStaysUnderTheGlass()
        {
            foreach (var x in new[] { -24.0, -15, -9 })
                foreach (var a in new[] { -0.3, 0, 0.3 })
                {
                    var lift = Sim.Match.UnderTheGlass(new Vec2(x, 0), Vec2.FromAngle(a), 30, 0.45);
                    Assert.InRange(lift, 0.02, 0.45);
                }
            Assert.Equal(0.1, Sim.Match.UnderTheGlass(new Vec2(0, 0), new Vec2(1, 0), 8, 0.1), 6);
        }

        /// <summary>A man on the boards with the puck, another on him with the check button down.</summary>
        private static (Sim.Match M, PlayerState Held, PlayerState By) Board(uint seed, int strongHeld, int strongBy, string? skill = null)
        {
            var m = Ready(s =>
            {
                s.Seed = seed;
                foreach (var p in s.Home.Players.Concat(s.Away.Players)) if (p.Skater != null) (p.WeightLb, p.Skater.Checking) = (200, 65);
                if (skill != null) foreach (var p in s.Away.Players) p.Skills = new Dictionary<string, double> { [skill] = 1 };
            });
            var (q, by) = (Skater(m, Side.Away), Skater(m, Side.Home));
            foreach (var p in m.Players) if (p.OnIce && p != q && p != by && !p.IsGoalie) Place(p, new Vec2(-20, 0) + Vec2.FromAngle(p.Index) * 5);
            (q.Setup.WeightLb, q.Setup.Skater!.Checking) = (strongHeld, strongHeld > 200 ? 95 : 45);
            (by.Setup.WeightLb, by.Setup.Skater!.Checking) = (strongBy, strongBy > 200 ? 95 : 45);
            Place(q, new Vec2(0, -RinkGeometry.HalfWidth + 0.6), 0);
            Place(by, q.Position + new Vec2(0, q.Radius + by.Radius + 0.1), -Math.PI / 2);
            Give(m, q);
            return (m, q, by);
        }

        private static int HeldFor(uint seed, int held, int by, bool keepsItDown = true)
        {
            var (m, q, b) = Board(seed, held, by);
            var ticks = 0;
            for (var i = 0; i < 400 && m.Phase == MatchPhase.Play; i++)
            {
                var input = new TickInput();
                input.SetIntent(b.Index, SkaterIntent.Skate(new Vec2(0, -1), 0.5, keepsItDown || i < 20 ? IntentButtons.Check : IntentButtons.None));
                input.SetIntent(q.Index, SkaterIntent.Skate(new Vec2(1, 0.2), 1));
                m.Step(input);
                if (q.PinnedBy == b.Index) ticks++;
                else if (ticks > 0) break;
                if (q.PinnedBy >= 0) Assert.True(q.Velocity.Length < 1.5, $"he's still moving at {q.Velocity.Length:0.0} m/s");
            }
            return ticks;
        }

        [Fact]
        public void AStrongManPinsAWeakerOneForLongerAndLettingGoLetsHimGo()
        {
            var weak = Enumerable.Range(1, 20).Average(k => HeldFor((uint)k, 175, 235));
            var strong = Enumerable.Range(1, 20).Average(k => HeldFor((uint)k, 235, 175));
            _out.WriteLine($"a big man holds a small one {weak / 60:0.0} s, a small one a big one {strong / 60:0.0} s");
            Assert.InRange(strong, 40, 200);
            Assert.True(weak > strong * 1.25, $"{weak} and {strong}");
            Assert.InRange(HeldFor(3, 175, 235, false), 10, 25);
        }

        [Fact]
        public void PinnedHeCannotShootAndASecondManDigsItOut()
        {
            var (m, q, by) = Board(5, 200, 200);
            for (var i = 0; i < 30; i++)
            {
                var input = new TickInput();
                input.SetIntent(by.Index, SkaterIntent.Skate(new Vec2(0, -1), 0.5, IntentButtons.Check));
                input.SetIntent(q.Index, SkaterIntent.Idle.WithAction(i % 4 < 2 ? ActionKind.WristShot : ActionKind.None, new Vec2(1, 0)));
                m.Step(input);
                if (i > 3) Assert.NotEqual(ActionKind.WristShot, q.Action);
            }
            Assert.Equal(1, m.Pins);
            Assert.Same(q, m.Holds(by));
        }

        [Fact]
        public void PinnedHeCanStillKickItFreeIfHeWinsTheWall()
        {
            bool Out(bool wins)
            {
                var (m, q, by) = Board(5, 200, 200, wins ? "win-the-wall" : null);
                for (var i = 0; i < 40; i++)
                {
                    var input = new TickInput();
                    input.SetIntent(by.Index, SkaterIntent.Skate(new Vec2(0, -1), 0.5, IntentButtons.Check));
                    input.SetIntent(q.Index, SkaterIntent.Idle.WithAction(i > 5 && i % 4 < 2 ? ActionKind.Chip : ActionKind.None, new Vec2(1, 0)));
                    m.Step(input);
                    if (q.Action == ActionKind.Chip && q.PinnedBy >= 0) return true;
                }
                return false;
            }
            Assert.False(Out(false));
            Assert.True(Out(true));
        }

        [Fact]
        public void AStickFromBehindGetsMuchLess()
        {
            double Won(double side)
            {
                var won = 0;
                for (uint k = 1; k <= 200; k++)
                {
                    var m = Ready(s => s.Seed = k);
                    var (c, p) = (Skater(m, Side.Away), Skater(m, Side.Home));
                    Place(c, new Vec2(0, 0), 0);
                    c.Velocity = new Vec2(4, 0);
                    Place(p, new Vec2(side * 1.3, 0.75), side > 0 ? Math.PI : 0);
                    p.Velocity = c.Velocity;
                    Give(m, c);
                    p.Blade = m.Puck.Position.XY;
                    (p.Action, p.ActionPhase, p.ActionTicks, p.ActionLanded, p.ActionAim) = (ActionKind.PokeCheck, ActionPhase.Release, 0, false, (m.Puck.Position.XY - p.Position).Normalized());
                    m.Step(new TickInput());
                    if (m.Puck.Carrier != c.Index) won++;
                }
                return won / 200.0;
            }
            var (front, behind) = (Won(1), Won(-1));
            _out.WriteLine($"from in front {front:P0}, from behind {behind:P0}");
            Assert.True(front > 0.2 && behind < front * 0.6, $"{front:P0} and {behind:P0}");
        }

        [Fact]
        public void AStickLiftIsHeardOnceAndSeen()
        {
            var m = Ready();
            var (c, p) = (Skater(m, Side.Away), Skater(m, Side.Home));
            Place(c, new Vec2(0, 0), 0);
            Give(m, c);
            Place(p, new Vec2(1.6, 0.3), Math.PI);
            var cues = new Cues();
            var heard = new List<Cue>();
            cues.Read(m, heard);
            p.Blade = c.Blade;
            (p.Action, p.ActionPhase, p.ActionTicks, p.ActionLanded) = (ActionKind.StickLift, ActionPhase.Release, 0, false);
            var frame = new MatchFrame();
            var (lifts, up) = (0, 0f);
            for (var i = 0; i < 30; i++)
            {
                m.Step(new TickInput());
                cues.Read(m, heard);
                lifts += heard.Count(x => x.Sound == Sfx.Lift);
                frame.Capture(m);
                up = Math.Max(up, frame.Players[c.Index].Lifted);
            }
            Assert.Equal(1, m.Lifts);
            Assert.Equal(1, lifts);
            Assert.True(up > 0.9f);
        }

        [Fact]
        public void EveryCallSaysWhatItWasFor()
        {
            foreach (var x in Sim.Match.InfractionNames.Take((int)Infraction.Fighting)) Assert.NotEqual("", Sim.Match.WhatFor(x));
        }
    }
}
