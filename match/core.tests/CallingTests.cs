using System;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Career;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using static HockeyGM.Match.Tests.CareerTests;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>What a calling gives him, what goalies learn about him, and the referees (Match.Callings.cs).</summary>
    public class CallingTests
    {
        private static void Does(Sim.Match m, PlayerState p, SkaterIntent x)
        {
            var i = new TickInput();
            i.SetIntent(p.Index, x);
            m.Step(i);
        }

        /// <summary>A whole game with both teams' thinking and this man of the first line in it.</summary>
        private static (Sim.Match M, PlayerState Me) Night(uint seed, Action<Sim.Match, PlayerState> each, int seconds, params (string, double)[] skills)
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            setup.Seed = seed;
            setup.Rules.PeriodSeconds = seconds;
            var man = setup.Home.Players.First(p => p.Id == setup.Home.Lines.Forwards[0][1]);
            man.Skills = skills.ToDictionary(s => s.Item1, s => s.Item2);
            var m = new Sim.Match(setup);
            var (ai, me, input) = (new TeamAI(m), m.Players[m.IndexOf(man.Id)], new TickInput());
            while (!m.IsOver)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
                each(m, me);
            }
            return (m, me);
        }

        [Fact]
        public void GoaliesWaitWhereHeAlwaysPutsIt()
        {
            (double React, double Off) Shot(double book)
            {
                var (react, off) = (0.0, 0.0);
                for (uint k = 1; k <= 12; k++)
                {
                    var id = "";
                    var m = Ready(s =>
                    {
                        s.Seed = k;
                        var p = OnIce(s, Side.Home, "C");
                        (p.Skills, id) = (Skills("nerve"), p.Id);
                        foreach (var g in s.Away.Players.Where(x => x.Pos == "G")) g.Skills = Enumerable.Range(1, 5).ToDictionary(i => "book-" + i, _ => book);
                    });
                    var me = m.Players[m.IndexOf(id)];
                    Place(me, new Vec2(17, 2));
                    Give(m, me);
                    Does(m, me, SkaterIntent.Idle.WithAction(ActionKind.WristShot, (new Vec2(RinkGeometry.GoalLineX, 0) - me.Position).Normalized(), 0.3));
                    for (var t = 0; t < 60 && !m.Shot.Active; t++) Does(m, me, SkaterIntent.Idle);
                    Assert.True(m.Shot.Active);
                    react += m.Shot.React;
                    off += Math.Abs(m.Shot.MisreadY);
                }
                return (react, off);
            }
            var (known, nobody, never) = (Shot(2), Shot(1), Shot(0));
            Assert.True(known.React < 0.85 * nobody.React && nobody.React < 0.95 * never.React, $"{known} {nobody} {never}");
            Assert.True(known.Off < nobody.Off && nobody.Off < never.Off, $"{known} {nobody} {never}");
        }

        [Fact]
        public void EveryShotIsNearestOneOfTheFive()
        {
            foreach (var side in new[] { 1, -1 })
                for (var i = 1; i <= 5; i++)
                {
                    var (y, z) = Sim.Match.Spot(i, side);
                    Assert.Equal(i, Sim.Match.SpotOf(y + 0.05, z + 0.05, side));
                }
        }

        [Fact]
        public void HisTwoMovesTogetherFoolThem()
        {
            var id = "";
            var m = Ready(s =>
            {
                var p = OnIce(s, Side.Home, "C");
                (p.Skills, id) = (new() { ["signature"] = Sim.Match.Signature(1, 4) }, p.Id);
            });
            var (me, him) = (m.Players[m.IndexOf(id)], Skater(m, Side.Away));
            Place(me, new Vec2(-4, 0), 0);
            Place(him, new Vec2(-1.2, 0.6), Math.PI);
            Give(m, me);
            void For(int ticks, IntentButtons b) { for (var t = 0; t < ticks; t++) Does(m, me, SkaterIntent.Skate(new Vec2(1, 0), 0.3, b | IntentButtons.Person)); }
            For(5, 0);
            For(12, IntentButtons.Protect); // (the second alone is nothing)
            Assert.Equal(0, me.Feats.Signatures);
            For(12, IntentButtons.Toe);
            For(4, IntentButtons.Protect);
            Assert.Equal(1, me.Feats.Signatures);
            Assert.True(him.StumbleTicks > 0 && me.Feats.Signed > 0);
            For(12, IntentButtons.Toe);
            For(4, IntentButtons.Protect);
            Assert.Equal(1, me.Feats.Signatures); // not again so soon
        }

        [Fact]
        public void TheGoalieGoesFirstWhenHeIsAlone()
        {
            bool Goes(string skill)
            {
                var (m, me, him) = With(skill);
                Place(me, new Vec2(17, 0), 0);
                Place(him, new Vec2(-10, 5));
                Give(m, me);
                var g = m.Players[m.Away.Goalie];
                for (var t = 0; t < 200 && me.Position.X < RinkGeometry.GoalLineX - 1.5; t++)
                {
                    Does(m, me, SkaterIntent.Skate(new Vec2(1, 0), 0.8, IntentButtons.Person));
                    if (g.Keeper.Committed > 20 && m.Puck.Carrier == me.Index) return true;
                }
                return false;
            }
            Assert.True(Goes("he-bites-first"));
            Assert.False(Goes("nerve"));
        }

        [Fact]
        public void AHardPassSettlesWhenHeIsOpen()
        {
            bool Settles(string skill, double near)
            {
                var (m, me, him) = With(skill);
                me.Setup.Skater!.Handling = 40;
                var mate = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me);
                Place(me, new Vec2(0, 0), 0);
                Place(mate, new Vec2(-15, 0), 0);
                Place(him, new Vec2(0, near));
                m.Puck.Carrier = -1;
                m.Puck.Position = new Vec3(me.Blade + new Vec2(-6, 0.3), 0);
                m.Puck.Velocity = new Vec3(new Vec2(24, 0), 0);
                m.Puck.LastTouch = mate.Index;
                for (var t = 0; t < 40; t++)
                {
                    Does(m, me, SkaterIntent.Idle);
                    if (m.Puck.Carrier == me.Index) return true;
                }
                return false;
            }
            Assert.True(Settles("soft-landing", 9));
            Assert.False(Settles("nerve", 9));
            Assert.False(Settles("soft-landing", 2.2));
        }

        [Fact]
        public void TheyLoseAManWhoHasNotTouchedIt()
        {
            var (m, me, _) = With("nobody-home");
            Give(m, m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me));
            Assert.False(m.Unmarked(me));
            for (var t = 0; t < Sim.Match.UnseenAfter + 5 && m.Phase == MatchPhase.Play; t++) Does(m, me, SkaterIntent.Idle);
            Assert.True(m.Unmarked(me));
            Give(m, me);
            Does(m, me, SkaterIntent.Idle);
            Assert.False(m.Unmarked(me));
        }

        [Fact]
        public void HisLineComesWithHim()
        {
            var (m, me, him) = With("follow-me");
            var mate = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me);
            Give(m, him);
            Does(m, me, SkaterIntent.Idle);
            Assert.Equal(1, mate.Push);
            me.Feats.Follow = Sim.Match.FollowFor;
            Does(m, me, SkaterIntent.Idle);
            Assert.True(mate.Push > 1.2 && him.Push == 1);
        }

        [Fact]
        public void HeChoosesTheFiveForTheLastMinute()
        {
            var (there, looked) = (0.0, 0);
            var (named, five) = (false, new int[0]);
            for (uint k = 1; k <= 3; k++)
            {
                named = false;
                Night(k, (m, me) =>
                {
                    if (!named)
                    {
                        named = true;
                        five = m.Home.ForwardLines[3].Concat(m.Home.DefencePairs[2]).ToArray();
                        foreach (var i in five)
                        {
                            var row = CallMenu.For(m, me).First(r => r.Call == Call.Last);
                            Assert.Contains(row.Options, o => o.Which == i);
                            // (Called as he'd call it: said, and then not saying it.)
                            Does(m, me, SkaterIntent.Idle.Calling(Call.Last, i));
                            Does(m, me, SkaterIntent.Idle);
                        }
                        Assert.Equal(5, Sim.Match.Named(me.Feats.Five));
                    }
                    if (!m.LastMinute || m.IsOver || m.Phase != MatchPhase.Play || m.PeriodLengthTicks - m.PeriodTicks > 25 * CoreInfo.TickRate || m.SkatersFor(Side.Home) != 5 || m.SkatersFor(Side.Away) != 5) return;
                    looked++;
                    there += five.Count(i => m.Players[i].OnIce) / 5.0;
                }, 180, ("last-word", 1));
            }
            Assert.True(looked > 600 && there / looked > 0.7, $"{there / looked:0.00} of {looked}");
        }

        [Fact]
        public void HeIsShownAPlayHeHasSeenTwice()
        {
            var (shown, right) = (0, 0);
            (int From, int To)? seen = null;
            Night(5, (m, me) =>
            {
                if (seen is { } was && m.Puck.Carrier >= 0 && m.Puck.Carrier != was.From)
                {
                    if (m.Puck.Carrier == was.To) right++;
                    seen = null;
                }
                if (seen != null || !(m.Sees(me) is { } s)) return;
                Assert.True(me.Feats.SeenTwice != 0 && s.From.Side != me.Side && s.To.Side == s.From.Side);
                shown++;
                seen = (s.From.Index, s.To.Index);
            }, 900, ("seen-this-before", 1)); // (he's right a bit more than half the time over 1,500)
            Assert.True(shown >= 5 && right >= 0.3 * shown, $"{right} of {shown}");
        }

        [Fact]
        public void MenHeHasHitHaveLessLeftInTheThird()
        {
            var (m, me, him) = With("grind-them-down");
            me.Feats.Ground = 1ul << him.Index;
            Does(m, me, SkaterIntent.Idle);
            Assert.Equal(1, him.Pace);
            m.Setup.Rules.Periods = 1; // (it is the last)
            Does(m, me, SkaterIntent.Idle);
            Assert.True(him.Pace < 1 && him.Thrift > 1.1);
        }

        [Fact]
        public void HeCanArgueAndHeCanGoDown()
        {
            var (dives, own, argued) = (0, 0, 0);
            for (uint k = 1; k <= 3; k++)
            {
                var (m, me) = Night(k, (g, p) =>
                {
                    p.Feats.Falls = 1;
                    if (g.CanArgue(p)) Does(g, p, SkaterIntent.Idle.Calling(Call.Argue, 0));
                }, 420, ("referees", 4));
                dives += me.Feats.Dives;
                argued += me.Feats.Argued;
                own += m.PenaltyEvents.Count(e => e.PlayerId == me.Id && e.Infraction is "Embellishment" or "Unsportsmanlike conduct");
            }
            Assert.True(dives is > 2 and < 60, $"{dives} times down");
            Assert.True(argued is >= 6 and <= 12, $"{argued} arguments");
            Assert.True(own > 0, "Nobody ever minded");
        }

        [Fact]
        public void TheWatcherKnowsWhereHePutsThem()
        {
            Watcher? w = null;
            var (_, me) = Night(3, (m, p) => (w ??= new Watcher(m, p.Id)).Look(m), 600, ("nerve", 1));
            var spots = Enumerable.Range(1, 5).Sum(i => w!.Numbers.TryGetValue("spot-" + i, out var n) ? n : 0);
            Assert.Equal(me.ShotsOnGoal - me.Goals + 3 * me.Goals, spots);
        }
    }
}
