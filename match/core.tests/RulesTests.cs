using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 7: offside, icing, penalties and strength, line changes, the goalie pull and the shootout.</summary>
    public class RulesTests
    {
        private readonly ITestOutputHelper _out;
        public RulesTests(ITestOutputHelper output) => _out = output;

        private const double Edge = Sim.Match.ZoneEdge;

        /// <summary>Everyone but the listed home skaters out of the way along the far boards, in their own half.</summary>
        private static void ClearIce(Sim.Match m, params PlayerState[] keep)
        {
            var sign = m.AttackSign(Side.Home);
            var k = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && !keep.Contains(p)))
                Place(p, new Vec2(-sign * (8 + 2.5 * k++), -RinkGeometry.HalfWidth + 1.5));
        }

        private static void Step(Sim.Match m, PlayerState? who = null, SkaterIntent? intent = null)
        {
            var input = new TickInput();
            if (who != null && intent.HasValue) input.SetIntent(who.Index, intent.Value);
            m.Step(input);
        }

        private static void Release(Sim.Match m, PlayerState p, Vec2 to, ActionKind kind = ActionKind.ForehandPass, double power = 1.0)
        {
            Step(m, p, SkaterIntent.Idle.WithAction(kind, (to - p.Blade).Normalized() * power));
            for (var t = 0; t < 60 && m.Puck.Carrier == p.Index && m.Phase == MatchPhase.Play; t++) Step(m, p, SkaterIntent.Idle);
        }

        private static void ToPlay(Sim.Match m)
        {
            for (var t = 0; t < 2000 && m.Phase != MatchPhase.Play; t++) m.Step(new TickInput());
            Assert.Equal(MatchPhase.Play, m.Phase);
        }

        [Fact]
        public void CarryingInWithATeammateAheadIsOffsideAndTheFaceoffIsOutside()
        {
            var m = Ready();
            var sign = m.AttackSign(Side.Home);
            var c = Skater(m, Side.Home, 0);
            var mate = Skater(m, Side.Home, 1);
            ClearIce(m, c, mate);
            Place(c, new Vec2(sign * (Edge - 3), 2), sign > 0 ? 0 : Math.PI);
            Place(mate, new Vec2(sign * (Edge + 6), -8));
            Give(m, c);
            for (var t = 0; t < 180 && m.Phase == MatchPhase.Play; t++) Step(m, c, SkaterIntent.Skate(new Vec2(sign, 0), 1.0));
            Assert.Equal(MatchPhase.Stoppage, m.Phase);
            Assert.Equal(StoppageReason.Offside, m.Stoppage);
            Assert.Equal(1, m.Home.Offsides);
            Assert.Equal(m.NeutralDot(Side.Home, 2), m.FaceoffSpot);
        }

        [Fact]
        public void APuckSentInWithATeammateAheadIsADelayedOffsideThatClearsWhenTheyTagUp()
        {
            var m = Ready();
            var sign = m.AttackSign(Side.Home);
            var c = Skater(m, Side.Home, 0);
            var mate = Skater(m, Side.Home, 1);
            ClearIce(m, c, mate);
            Place(c, new Vec2(sign * (Edge - 4), 6), sign > 0 ? 0 : Math.PI);
            Place(mate, new Vec2(sign * (Edge + 4), -9));
            Give(m, c);
            Release(m, c, new Vec2(sign * (Edge + 20), 9), power: 0.6);
            for (var t = 0; t < 120 && m.DelayedOffside == null && m.Phase == MatchPhase.Play; t++) Step(m);
            Assert.Equal(Side.Home, m.DelayedOffside);
            Assert.Equal(MatchPhase.Play, m.Phase);

            // The offside man stays off the puck and skates back out: it clears with no whistle.
            for (var t = 0; t < 600 && m.DelayedOffside != null; t++) Step(m, mate, SkaterIntent.Skate(new Vec2(-sign, 0), 1.0));
            Assert.Null(m.DelayedOffside);
            Assert.Equal(MatchPhase.Play, m.Phase);
            Assert.Equal(0, m.Home.Offsides);
        }

        private Sim.Match IcingSetup(out PlayerState shooter, out Vec2 target)
        {
            var m = Ready();
            var sign = m.AttackSign(Side.Home);
            shooter = Skater(m, Side.Home, 0);
            ClearIce(m, shooter);
            Place(shooter, new Vec2(-sign * 12, 4), sign > 0 ? 0 : Math.PI);
            // The defenders wait near their own goal line; the attackers are back in their own end.
            var d = 0;
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Away))
                Place(p, new Vec2(sign * (RinkGeometry.GoalLineX - 8), -11 + 2.4 * d++));
            Give(m, shooter);
            target = new Vec2(sign * (RinkGeometry.GoalLineX + 2), 9);
            return m;
        }

        [Fact]
        public void IcingFromBehindCentreIsCalledWhenADefenderWinsTheRace()
        {
            var m = IcingSetup(out var shooter, out var target);
            Release(m, shooter, target);
            Assert.Equal(Side.Home, m.IcingPending);
            for (var t = 0; t < 400 && m.Phase == MatchPhase.Play; t++) Step(m);
            _out.WriteLine($"phase {m.Phase} puck {m.Puck.Position} v {m.Puck.Velocity} carrier {m.Puck.Carrier} last {m.Puck.LastTouch} shooter {shooter.Index}");
            Assert.Equal(StoppageReason.Icing, m.Stoppage);
            Assert.Equal(1, m.Home.Icings);
            Assert.Equal(m.EndDot(Side.Home, 4), m.FaceoffSpot);

            // The team that iced it can't change.
            var before = m.OnIce(Side.Home).Select(p => p.Index).OrderBy(i => i).ToArray();
            ToPlay(m);
            Assert.Equal(before, m.OnIce(Side.Home).Select(p => p.Index).OrderBy(i => i).ToArray());
        }

        [Fact]
        public void IcingIsWavedOffWhenAnAttackerWinsTheRace()
        {
            var m = IcingSetup(out var shooter, out var target);
            var sign = m.AttackSign(Side.Home);
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Away))
                Place(p, new Vec2(-sign * 5, p.Position.Y));
            var chaser = Skater(m, Side.Home, 1);
            Place(chaser, new Vec2(sign * (Sim.Match.EndDotX - 2), 0), sign > 0 ? 0 : Math.PI);
            Release(m, shooter, target);
            for (var t = 0; t < 300 && m.Phase == MatchPhase.Play && m.IcingPending != null; t++) Step(m);
            Assert.Null(m.IcingPending);
            Assert.Equal(0, m.Home.Icings);
        }

        [Fact]
        public void APenaltyKillingTeamCanIceIt()
        {
            var m = IcingSetup(out var shooter, out var target);
            var boxed = Skater(m, Side.Home, 1);
            m.Home.Box.Add(new Penalty { Player = boxed.Index, Minutes = 2, TicksLeft = 120 * CoreInfo.TickRate, Counts = true });
            Assert.Equal(4, m.SkatersFor(Side.Home));
            Release(m, shooter, target);
            Assert.Null(m.IcingPending);
            for (var t = 0; t < 300 && m.Phase == MatchPhase.Play; t++) Step(m);
            Assert.NotEqual(StoppageReason.Icing, m.Stoppage);
            Assert.Equal(0, m.Home.Icings);
        }

        [Fact]
        public void APenaltyPutsTheTeamShortUntilItEnds()
        {
            var m = Ready();
            var offender = Skater(m, Side.Home, 1);
            Give(m, Skater(m, Side.Home, 0));
            m.CallFoul(offender, Infraction.Tripping);
            Assert.Equal(StoppageReason.Penalty, m.Stoppage);
            Assert.Single(m.Home.Box);
            Assert.Equal(1, m.Away.PpOpps);
            Assert.Equal(2, m.Home.Pim);
            Assert.Single(m.PenaltyEvents);
            Assert.Equal("Tripping", m.PenaltyEvents[0].Infraction);
            Assert.Contains(m.Events, e => e.Type == "penalty");
            Assert.Equal(m.EndDot(Side.Home, 0).X, m.FaceoffSpot.X);
            Assert.Equal(4, m.SkatersFor(Side.Home));
            Assert.Equal("PP", m.StrengthFor(Side.Away));
            Assert.Equal("SH", m.StrengthFor(Side.Home));

            ToPlay(m);
            Assert.False(offender.OnIce);
            Assert.Equal(4, m.OnIce(Side.Home).Count(p => !p.IsGoalie));
            Assert.Equal(5, m.OnIce(Side.Away).Count(p => !p.IsGoalie));

            // Two minutes of play later he's back and they're at five again.
            var ai = new TeamAI(m);
            for (var t = 0; t < 30000 && m.Home.Box.Count > 0; t++)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
            }
            Assert.Empty(m.Home.Box);
            Assert.Equal(5, m.SkatersFor(Side.Home));
            Assert.Contains(m.Events, e => e.Type == "penalty-over" || (e.Type == "goal" && e.Strength == "PP"));
        }

        [Fact]
        public void APowerPlayStartsWhenOurManComesBackWhileTheyAreStillShort()
        {
            // Four on four, then our penalty runs out first: that's a power play too, and a goal on it needs one to belong to.
            var m = Ready();
            var (ours, theirs) = (Skater(m, Side.Home, 1), Skater(m, Side.Away, 1));
            m.Home.Box.Add(new Penalty { Player = ours.Index, Minutes = 2, TicksLeft = 2, Counts = true });
            m.Away.Box.Add(new Penalty { Player = theirs.Index, Minutes = 2, TicksLeft = 60 * CoreInfo.TickRate, Counts = true });
            foreach (var p in new[] { ours, theirs }) p.OnIce = false;
            Give(m, Skater(m, Side.Home, 0));
            Assert.Equal("EV", m.StrengthFor(Side.Home));
            for (var t = 0; t < 5; t++) Step(m);
            Assert.Equal("PP", m.StrengthFor(Side.Home));
            Assert.Equal(1, m.Home.PpOpps);
            Assert.Equal(0, m.Away.PpOpps);
        }

        [Fact]
        public void ATouchByTheOtherSideDoesNotEndTheAssistsButControlDoes()
        {
            var m = Ready();
            var a = Skater(m, Side.Home, 0);
            var b = Skater(m, Side.Home, 1);
            var them = Skater(m, Side.Away, 0);
            ClearIce(m, a, b, them);
            void Has(PlayerState p, int ticks)
            {
                foreach (var q in new[] { a, b, them }) Place(q, new Vec2(20, 3.0 * q.Index % 9 - 10)); // the others out of reach
                Place(p, new Vec2(0, 0));
                m.Puck.Carrier = m.Puck.ReleasedBy = -1; // a loose puck on his blade
                m.Puck.LastTouch = -1;
                m.Puck.Position = new Vec3(p.Blade, 0);
                m.Puck.Velocity = Vec3.Zero;
                for (var t = 0; t < ticks; t++) Step(m);
                Assert.Equal(p.Index, m.Puck.Carrier);
            }
            Has(a, 5);
            Has(b, 5);
            Has(a, 5); // a give-and-go: each man once, newest first
            Assert.Equal(new[] { a.Index, b.Index, -1, -1 }, m.Touches(Side.Home));
            Has(them, Sim.Match.ControlTicks / 2);
            Assert.Equal(a.Index, m.Touches(Side.Home)[0]);
            Has(them, Sim.Match.ControlTicks + 2);
            Assert.Equal(-1, m.Touches(Side.Home)[0]);
            Assert.Equal(them.Index, m.Touches(Side.Away)[0]);
        }

        [Fact]
        public void APowerPlayGoalEndsTheMinor()
        {
            var m = Ready(options: new MatchOptions { NoShiftChanges = true, EmptyNets = true });
            Give(m, Skater(m, Side.Home, 0));
            m.CallFoul(Skater(m, Side.Home, 1), Infraction.Hooking);
            ToPlay(m);
            var sign = m.AttackSign(Side.Away);
            var shooter = Skater(m, Side.Away, 0);
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p != shooter)) Place(p, new Vec2(-sign * 20, -RinkGeometry.HalfWidth + 1.5));
            Place(shooter, new Vec2(sign * (RinkGeometry.GoalLineX - 6), 0), sign > 0 ? 0 : Math.PI);
            Give(m, shooter);
            Release(m, shooter, RinkGeometry.Net(sign).GoalCentre, ActionKind.WristShot);
            for (var t = 0; t < 200 && m.Away.Score == 0; t++) Step(m);
            _out.WriteLine(string.Join(" | ", m.Events.Select(e => $"{e.Type} {e.Side} {e.Strength}")) + $" H{m.Home.Score} A{m.Away.Score} sign {sign}");
            _out.WriteLine($"phase {m.Phase} {m.Stoppage} puck {m.Puck.Position} v {m.Puck.Velocity} carrier {m.Puck.Carrier} shooter {shooter.Index} at {shooter.Position}");
            Assert.Equal(1, m.Away.Score);
            Assert.Equal(1, m.Away.PpGoals);
            Assert.Empty(m.Home.Box);
            Assert.Equal("PP", m.GoalEvents.Last().Strength);
        }

        [Fact]
        public void ADelayedPenaltyPullsTheGoalieAndIsCalledWhenTheyTouchIt()
        {
            var m = Ready();
            var carrier = Skater(m, Side.Away, 0);
            Give(m, carrier);
            var offender = Skater(m, Side.Home, 0);
            m.CallFoul(offender, Infraction.Holding);
            Assert.Equal(MatchPhase.Play, m.Phase);
            Assert.Equal(Side.Home, m.DelayedPenalty);
            Step(m);
            Assert.True(m.Away.GoaliePulled);
            Assert.Contains(m.Events, e => e.Type == "goalie-pulled");

            Give(m, offender);
            Step(m);
            Assert.Equal(StoppageReason.Penalty, m.Stoppage);
            Assert.Single(m.Home.Box);

            // The goalie comes back for the faceoff.
            ToPlay(m);
            Assert.False(m.Away.GoaliePulled);
            Assert.True(m.Players[m.Away.Goalie].OnIce);
        }

        [Fact]
        public void ATeamDownOneLatePullsItsGoalieForAnExtraAttacker()
        {
            var m = Ready();
            m.Away.Score = 1;
            m.SetClock(3, m.PeriodLengthTicks - (Sim.Match.PullDownOneSeconds - 5) * CoreInfo.TickRate);
            var c = Skater(m, Side.Home, 0);
            Place(c, new Vec2(m.AttackSign(Side.Home) * 10, 0));
            Give(m, c);
            Step(m);
            Assert.True(m.Home.GoaliePulled);
            var g = m.Players[m.Home.Goalie];
            for (var t = 0; t < 900 && g.OnIce; t++) Step(m);
            Assert.False(g.OnIce);
            Assert.Equal(6, m.SkatersAllowed(Side.Home));
        }

        [Fact]
        public void AnExtraManGoesOffEvenWhenTheOneDueOffHasThePuck()
        {
            // Overtime, 5 on 3, and one of their two penalties runs out: we may have four. The only man
            // outside the four-man unit has the puck, and the carrier never leaves, so another must.
            var m = new Sim.Match(Fixtures.Setup(Fixtures.Regular));
            ToPlay(m);
            m.SetClock(4, 0);
            foreach (var p in m.OnIce(Side.Away).Where(p => !p.IsGoalie).Take(2).ToList())
            {
                m.Away.Box.Add(new Penalty { Player = p.Index, Minutes = 2, TicksLeft = 120 * CoreInfo.TickRate, Counts = true });
                p.OnIce = false;
            }
            var ours = m.OnIce(Side.Home).Where(p => !p.IsGoalie).ToList();
            Assert.Equal(5, ours.Count);
            Assert.Equal(5, m.SkatersAllowed(Side.Home));
            var carrier = ours[0];
            for (var i = 0; i < 4; i++) m.Home.PowerPlay4[i] = ours[i + 1].Index;
            ClearIce(m, carrier);
            Place(carrier, new Vec2(0, 0));
            Give(m, carrier);
            m.Away.Box.RemoveAt(0);
            Assert.Equal(4, m.SkatersAllowed(Side.Home));
            for (var t = 0; t < CoreInfo.TickRate / 2; t++) Step(m, carrier, SkaterIntent.Idle);
            Assert.Equal(carrier.Index, m.Puck.Carrier);
            Assert.False(carrier.Changing);
            Assert.Equal(4, m.OnIce(Side.Home).Count(p => !p.IsGoalie && !p.Changing));
        }

        /// <summary>The owner's playtest: nobody goes off while a rush is coming, and one forward stays on their puck while his line changes.</summary>
        [Fact]
        public void NobodyChangesOnARushAndOneForwardKeepsForechecking()
        {
            int men = 0, late = 0, waves = 0, held = 0;
            for (var g = 0; g < 3; g++)
            {
                var setup = Fixtures.Setup(Fixtures.Regular);
                setup.Seed += (uint)g * 977;
                var m = new Sim.Match(setup);
                var ai = new TeamAI(m);
                var changing = new bool[m.Players.Count];
                while (!m.IsOver)
                {
                    var input = new TickInput();
                    ai.Produce(m, input);
                    m.Step(input);
                    if (m.Phase == MatchPhase.Play)
                        foreach (var side in new[] { Side.Home, Side.Away })
                        {
                            var ours = m.OnIce(side).Where(p => !p.IsGoalie).ToList();
                            var off = ours.Count(p => p.Changing && !changing[p.Index]);
                            if (off == 0) continue;
                            men += off;
                            var c = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
                            var u = m.Puck.Position.X * m.AttackSign(side);
                            if (c != null && c.Side != side && (u < RinkGeometry.BlueLineX || c.Velocity.X * m.AttackSign(side) < -4)) late += off;
                            if (c != null && c.Side == side || u < 1 || m.SkatersFor(side) != 5 || ours.Count != 5) continue;
                            waves++;
                            if (ours.Any(p => p.Setup.Pos != "D" && !p.Changing)) held++;
                        }
                    foreach (var p in m.Players) changing[p.Index] = p.Changing;
                }
            }
            _out.WriteLine($"{men} men went off, {late} with a rush on; one forward stayed on it in {held} of {waves}");
            Assert.True(men > 300, $"only {men} men changed");
            Assert.True(late <= men / 50, $"{late} of {men} left with the other team coming");
            Assert.True(held >= waves * 0.95, $"a forward stayed in {held} of {waves}");
        }

        [Fact]
        public void LineChangesKeepTheBenchHonestThroughAPeriod()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var m = new Sim.Match(setup);
            var ai = new TeamAI(m);
            var onBefore = new HashSet<int>();
            var changesOnTheFly = 0;
            var unsafeStarts = 0;
            var changing = new bool[m.Players.Count];
            var tooMany = new int[2];
            while (m.Period == 1 && !m.IsOver)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                var play = m.Phase == MatchPhase.Play;
                m.Step(input);
                foreach (var side in new[] { Side.Home, Side.Away })
                {
                    // Never too many men: a man skating off to change is legal while he stays out of the play.
                    var skaters = m.OnIce(side).Count(p => !p.IsGoalie && !p.Changing);
                    // A tick's lag as a penalty runs out is the bench reacting; half a second is too many men.
                    tooMany[(int)side] = m.Phase == MatchPhase.Play && skaters > m.SkatersAllowed(side) ? tooMany[(int)side] + 1 : 0;
                    Assert.True(tooMany[(int)side] < CoreInfo.TickRate / 2, $"{side} has {skaters} skaters at tick {m.Tick}");
                }
                foreach (var p in m.Players)
                {
                    if (play && m.Phase == MatchPhase.Play && p.Changing && !changing[p.Index])
                    {
                        changesOnTheFly++;
                        if (!m.SafeToChange(p.Side)) unsafeStarts++;
                    }
                    changing[p.Index] = p.Changing;
                }
            }
            var shifts = m.Players.Where(p => !p.IsGoalie).ToList();
            var forwards = shifts.Where(p => p.Setup.Pos != "D" && p.Shifts > 0).ToList();
            var defence = shifts.Where(p => p.Setup.Pos == "D" && p.Shifts > 0).ToList();
            double Mean(List<PlayerState> ps) => ps.Sum(p => p.IceTicks) / (double)ps.Sum(p => p.Shifts) / CoreInfo.TickRate;
            _out.WriteLine($"changes on the fly {changesOnTheFly}, unsafe {unsafeStarts}; forward shift {Mean(forwards):0.0}s, defence {Mean(defence):0.0}s");
            Assert.True(changesOnTheFly >= 10, $"only {changesOnTheFly} changes on the fly");
            Assert.True(unsafeStarts <= changesOnTheFly / 10, $"{unsafeStarts} of {changesOnTheFly} changes started when it wasn't safe");
            Assert.InRange(Mean(forwards), 30, 70);
            Assert.InRange(Mean(defence), 30, 80);
            Assert.True(forwards.Select(p => p.Index).Distinct().Count() >= 10, "all four lines play");
        }

        [Fact]
        public void TheShootoutPlaysOutAndDecidesTheGame()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var before = new List<TickInput>();
            var after = new List<TickInput>();
            Sim.Match Begin(TeamAI? ai, List<TickInput> record)
            {
                var g = new Sim.Match(setup);
                for (var t = 0; t < 600; t++)
                {
                    var input = new TickInput();
                    if (ai != null) { ai.Produce(g, input); record.Add(input); }
                    else input = record[t];
                    g.Step(input);
                }
                g.Home.Score = g.Away.Score = 0;
                g.StartShootout();
                return g;
            }
            var brain = new TeamAI(setup);
            var m = Begin(brain, before);
            Assert.True(m.InShootout);
            byte[]? snap = null;
            var snapAt = -1;
            for (var t = 0; t < 200000 && !m.IsOver; t++)
            {
                if (t == 900)
                {
                    var ms = new MemoryStream();
                    using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) m.WriteSnapshot(w);
                    snap = ms.ToArray();
                    snapAt = t;
                }
                var input = new TickInput();
                brain.Produce(m, input);
                after.Add(input);
                m.Step(input);
            }
            Assert.True(m.IsOver);
            var (hm, ht, am, at) = m.ShootoutScore;
            _out.WriteLine($"shootout {hm}/{ht} - {am}/{at}; final {m.Home.Score}-{m.Away.Score}");
            Assert.True(ht >= 3 || at >= 3 || Math.Abs(hm - am) > Math.Max(3 - ht, 3 - at));
            Assert.NotEqual(hm, am);
            Assert.Equal(1, Math.Abs(m.Home.Score - m.Away.Score));
            Assert.Equal(ht + at, m.Events.Count(e => e.Type == "shootout" && e.Text != null && !e.Text.Contains("wins")));

            // The same inputs replay to the same end, and a snapshot mid-shootout restores exactly.
            var b = Begin(null, before);
            for (var t = 0; t < after.Count; t++)
            {
                if (t == snapAt)
                {
                    var hash = b.StateHash();
                    for (var k = 0; k < 50; k++) b.Step(new TickInput()); // wander off
                    using (var r = new BinaryReader(new MemoryStream(snap!))) b.ReadSnapshot(r);
                    Assert.Equal(hash, b.StateHash());
                }
                b.Step(after[t]);
            }
            Assert.Equal(m.StateHash(), b.StateHash());

            var result = ResultBuilder.Build(m);
            Assert.True(result.Shootout);
            Assert.Equal("final", result.Events.Last().Type);
        }
    }
}
