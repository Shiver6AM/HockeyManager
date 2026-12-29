using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Career;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Match.Tests
{
    /// <summary>Fights: asked for and refused, fought with balance and wind, and paid for (docs/fighting-plan.md).</summary>
    public class FightTests
    {
        private readonly ITestOutputHelper _out;
        public FightTests(ITestOutputHelper output) => _out = output;

        /// <summary>A match at its first whistle, and the computer that plays the rest of it.</summary>
        private static (Sim.Match M, TeamAI Ai) Whistle(uint seed, string? side = null, double often = 1, Action<MatchSetup>? with = null)
        {
            var s = Fixtures.Setup("game-243");
            (s.Seed, s.ControlledSide, s.Rules.Sliders.Fights, s.Rules.Sliders.InjuryRate) = (seed, side, often, 0);
            with?.Invoke(s);
            var m = new Sim.Match(s);
            var ai = new TeamAI(m);
            var input = new TickInput();
            while (m.Phase != MatchPhase.Stoppage || m.Stoppage == StoppageReason.InNet || m.Fight.On || m.OnIce(Side.Home).Count(p => !p.IsGoalie) < 5 || m.OnIce(Side.Away).Count(p => !p.IsGoalie) < 5)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
            }
            return (m, ai);
        }

        private static PlayerState Man(Sim.Match m, Side side, Func<PlayerState, double> best) => m.OnIce(side).Where(p => !p.IsGoalie).OrderByDescending(best).First();

        /// <summary>Two men at it, whoever they are, the computer for both.</summary>
        private static (Sim.Match M, PlayerState A, PlayerState B) Bout(uint seed, Func<PlayerState, double>? a = null, Func<PlayerState, double>? b = null, Action<Sim.Match>? each = null, Func<Sim.Match, TickInput, bool>? hands = null)
        {
            var (m, ai) = Whistle(seed);
            var (p, q) = (Man(m, Side.Home, a ?? Fights.Willing), Man(m, Side.Away, b ?? Fights.Willing));
            m.Fight.Begin(p.Index, q.Index, FightCause.BigHit, -1, false);
            (m.Fight.A.Says, m.Fight.B.Says) = (FightAnswer.Yes, FightAnswer.Yes);
            var input = new TickInput();
            for (var i = 0; i < 3000 && m.Fight.On && m.Fight.Stage != FightStage.Over; i++)
            {
                input.Clear();
                ai.Produce(m, input);
                hands?.Invoke(m, input);
                m.Step(input);
                each?.Invoke(m);
            }
            return (m, p, q);
        }

        [Fact]
        public void TheyDropThemFightAndSitFor5()
        {
            var last = 0;
            var (m, a, b) = Bout(5, each: m =>
            {
                var g = m.Fight;
                if (g.Stage != FightStage.Fighting) return;
                var (p, q) = (m.Players[g.A.Man], m.Players[g.B.Man]);
                if (g.Ticks > 5) Assert.InRange(Vec2.Distance(p.Position, q.Position), 0.85, 1.45);
                Assert.True(RinkGeometry.Contains(p.Position, 0.5) && RinkGeometry.Contains(q.Position, 0.5));
                foreach (var o in m.Players) if (o.OnIce && !g.Has(o.Index) && g.Ticks > 60) Assert.True(Vec2.Distance(o.Position, p.Position) > 1.8, "somebody else is in it");
                last = g.Ticks;
            });
            Assert.Equal(FightStage.Over, m.Fight.Stage);
            Assert.InRange(last, 60, Sim.Match.FightLimit);
            Assert.True(m.Fight.A.Landed + m.Fight.B.Landed > 2);
            Assert.True(a.OnIce && b.OnIce);
            for (var i = 0; i < Sim.Match.BreakTicks + 5; i++) m.Step(new TickInput());
            Assert.False(m.Fight.On);
            Assert.Equal(2, m.PenaltyEvents.Count(e => e.Infraction == "Fighting" && e.Minutes == 5));
            Assert.True(m.Home.InBox(a.Index) && m.Away.InBox(b.Index));
            Assert.Equal(m.SkatersFor(Side.Home), m.SkatersFor(Side.Away));
            Assert.Single(m.Events, e => e.Type == "fight");
            Assert.Single(m.Events, e => e.Type == "fight-over");
            for (var i = 0; i < 400 && m.Phase != MatchPhase.Faceoff; i++) m.Step(new TickInput());
            Assert.Equal(MatchPhase.Faceoff, m.Phase);
        }

        /// <summary>The stronger man usually wins, and the other one has a chance. They don't all end the same way.</summary>
        [Fact]
        public void TheBetterManUsuallyWins()
        {
            var ends = new List<FightEnd>();
            int won = 0, lost = 0;
            double seconds = 0;
            System.Threading.Tasks.Parallel.For(1, 101, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
            {
                var n = 0;
                var (m, a, b) = Bout((uint)k, Fights.Strength, p => -Fights.Strength(p), m => n += m.Fight.Stage == FightStage.Fighting ? 1 : 0);
                lock (ends)
                {
                    ends.Add(m.Fight.End);
                    seconds += n / 60.0;
                    if (m.Fight.Winner == a.Index) won++;
                    else if (m.Fight.Winner == b.Index) lost++;
                }
            });
            _out.WriteLine($"stronger {won}, weaker {lost}, even {100 - won - lost}; {seconds / 100:0.0} s; {string.Join(", ", ends.GroupBy(e => e).Select(g => $"{g.Key} {g.Count()}"))}");
            Assert.InRange(won, 55, 90);
            Assert.True(lost >= 3, "the weaker man never wins");
            Assert.InRange(seconds / 100, 6, 18);
            Assert.Contains(FightEnd.Down, ends);
            Assert.True(ends.Count(e => e != FightEnd.Down) >= 4);
        }

        /// <summary>What beats what: a tucked chin stops one over the top and not one from underneath, a lean makes it miss a man nobody's holding.</summary>
        [Fact]
        public void EveryPunchHasAnAnswer()
        {
            double Hurt(ActionKind punch, bool tuck, bool lean, bool grip)
            {
                double all = 0;
                for (uint k = 1; k <= 12; k++)
                {
                    double before = 1, after = 1;
                    Bout(k, each: m =>
                    {
                        if (m.Fight.A.Spent && after == 1) after = m.Fight.B.Balance;
                        else if (!m.Fight.A.Spent) before = m.Fight.B.Balance;
                        if (after < 1 || m.Fight.Stage == FightStage.Fighting && m.Fight.Ticks > 80) m.Fight.Go(FightStage.Over);
                    }, hands: (m, into) =>
                    {
                        if (m.Fight.Stage != FightStage.Fighting) return true;
                        var toward = (m.Players[m.Fight.B.Man].Position - m.Players[m.Fight.A.Man].Position).Normalized();
                        var at = m.Fight.Ticks;
                        var a = SkaterIntent.Skate(Vec2.Zero, 0, grip ? IntentButtons.Check : IntentButtons.None);
                        into.SetIntent(m.Fight.A.Man, at == 30 ? a.WithAction(punch, Vec2.Zero) : a);
                        into.SetIntent(m.Fight.B.Man, SkaterIntent.Skate(toward, lean && at > 34 ? 1 : 0, (tuck ? IntentButtons.Protect : IntentButtons.None) | IntentButtons.Check));
                        return true;
                    });
                    all += before - after;
                }
                return all / 12;
            }
            var (over, under) = (Hurt(ActionKind.Overhand, false, false, true), Hurt(ActionKind.Uppercut, false, false, true));
            var (overTucked, underTucked) = (Hurt(ActionKind.Overhand, true, false, true), Hurt(ActionKind.Uppercut, true, false, true));
            var (leaned, held) = (Hurt(ActionKind.Overhand, false, true, false), Hurt(ActionKind.Overhand, false, true, true));
            _out.WriteLine($"overhand {over:0.000}, uppercut {under:0.000}; tucked {overTucked:0.000}, {underTucked:0.000}; leaning away {leaned:0.000}, held {held:0.000}");
            Assert.True(over > under && over > 4 * overTucked);
            Assert.True(underTucked > under && underTucked > 3 * overTucked);
            Assert.True(leaned < 0.02 && held > 0.02 && held < over);
        }

        /// <summary>Nobody asks with the league's setting at nothing, and more of them do the higher it goes.</summary>
        [Fact]
        public void TheLeagueSaysHowOften()
        {
            int Count(double often, int games)
            {
                var n = 0;
                System.Threading.Tasks.Parallel.For(0, games, k =>
                {
                    var s = Fixtures.Setup("game-243");
                    (s.Seed, s.ControlledSide, s.Rules.Sliders.Fights, s.Rules.PeriodSeconds) = ((uint)k + 1, null, often, 700);
                    var m = new Sim.Match(s);
                    var ai = new TeamAI(m);
                    var input = new TickInput();
                    while (!m.IsOver)
                    {
                        input.Clear();
                        ai.Produce(m, input);
                        m.Step(input);
                    }
                    System.Threading.Interlocked.Add(ref n, m.PenaltyEvents.Count(e => e.Infraction == "Fighting") / 2);
                });
                return n;
            }
            Assert.Equal(0, Count(0, 10));
            // (About one in four of these short games has one, so ten of them can go by without: 0.45 a full game over 96.)
            Assert.InRange(Count(3, 24), 2, 48);
        }

        private static readonly PadState Nothing = default, Yes = new PadState { CallForPuck = true };

        /// <summary>A person's own man, somebody after him, and what he does about it.</summary>
        private static (Sim.Match M, PersonControl Me, PlayerState Mine, PlayerState His) Wanted(uint seed, Func<Sim.Match, PadState> does, int ticks)
        {
            var (m, ai) = Whistle(seed, "home");
            var me = new PersonControl(ai, Side.Home);
            var (mine, his) = (Man(m, Side.Home, Fights.Willing), Man(m, Side.Away, Fights.Willing));
            m.Fight.Begin(his.Index, mine.Index, FightCause.FromBehind, -1, false);
            Run(m, me, does, ticks);
            return (m, me, mine, his);
        }

        private static void Run(Sim.Match m, PersonControl me, Func<Sim.Match, PadState> does, int ticks)
        {
            var input = new TickInput();
            for (var i = 0; i < ticks; i++)
            {
                input.Clear();
                me.Choose(m, false);
                me.Produce(m, does(m), input);
                m.Step(input);
            }
        }

        [Fact]
        public void APersonWhoDoesNothingSkatesAway()
        {
            var (m, me, mine, his) = Wanted(3, _ => Nothing, Sim.Match.AskTicks - 5);
            Assert.True(m.Fight.On);
            Assert.Equal(mine.Index, me.Controlled); // the man they want is his to answer for
            Run(m, me, _ => Nothing, 10);
            Assert.False(m.Fight.On);
            Assert.Empty(m.PenaltyEvents.Where(e => e.Infraction == "Fighting"));
            Assert.True(m.SaidNo(mine, his) && m.SaidNo(his, mine)); // and that's the last of it
            Assert.True(mine.OnIce);
        }

        [Fact]
        public void APersonWhoWasAlreadyHoldingTheButtonHasntAnswered()
        {
            var (m, _, _, _) = Wanted(3, _ => Yes, Sim.Match.AskTicks + 5);
            Assert.False(m.Fight.On);
            Assert.DoesNotContain(m.Events, e => e.Type == "fight");
        }

        [Fact]
        public void APersonFightsWithTheSticksAndTriggers()
        {
            PadState Hands(Sim.Match m) => m.Fight.Stage == FightStage.Asking ? m.Fight.Ticks < 40 ? Nothing : Yes : m.Fight.Stage != FightStage.Fighting ? Nothing
                : new PadState { Backskate = true, StickMode = m.Fight.Ticks % 30 < 8, Stick = new Vec2(0, 1), Up = m.Fight.Ticks % 60 < 30 ? new Vec2(0, 1) : new Vec2(0, -1) };
            var (m, me, mine, _) = Wanted(3, Hands, 60);
            var fighting = 0;
            for (var i = 0; i < 2000 && m.Fight.Stage != FightStage.Over; i++)
            {
                Run(m, me, Hands, 1);
                if (m.Fight.Stage == FightStage.Fighting) fighting++;
            }
            var f = m.Fight.Of(mine.Index);
            _out.WriteLine($"threw {f.Thrown}, landed {f.Landed}; {m.Fight.End}, won by him {m.Fight.Winner == mine.Index}");
            Assert.Contains(m.Events, e => e.Type == "fight");
            Assert.True(f.Thrown >= Math.Min(6, fighting / 75), $"threw {f.Thrown} in {fighting} ticks");
            Assert.True(f.Thrown >= 3);
            Assert.True(f.Grip > 0.5);
        }

        /// <summary>He holds the button at a whistle: the nearest man is asked, and gives an answer of his own. Told no, he can go after him, and pays for it.</summary>
        [Fact]
        public void APersonCanAskAndAnInstigatorPays()
        {
            int yes = 0, no = 0, instigated = 0;
            for (uint k = 1; k <= 40; k++)
            {
                var (m, ai) = Whistle(k, "home");
                var me = new PersonControl(ai, Side.Home);
                Run(m, me, _ => Nothing, 2);
                var mine = m.Players[me.Controlled];
                var who = m.WouldAsk(mine);
                if (who < 0) continue;
                Run(m, me, _ => Yes, Sim.Match.HoldToAsk + 1);
                if (m.Phase != MatchPhase.Stoppage || !m.Fight.On && m.WouldAsk(mine) < 0) continue; // (they were lining up already, or he had skated away)
                Assert.True(m.Fight.On, $"seed {k}: nobody was asked (would {who}, now {m.WouldAsk(mine)}, him {m.Players[me.Controlled].Index} for {mine.Index}, jump {m.CouldJump(mine)}, held {mine.CallTicks}, down {mine.DownTicks})");
                if (m.Fight.Cause != FightCause.Asked) continue; // (somebody had a score of his own to settle first: a goalie run into, say)
                Assert.Equal(mine.Index, m.Fight.A.Man);
                Run(m, me, _ => Nothing, 60);
                if (m.Fight.Dropped) { yes++; continue; }
                no++;
                Assert.False(m.Fight.On);
                Assert.True(m.SaidNo(mine, m.Players[m.Fight.B.Man]));
                if (m.Phase != MatchPhase.Stoppage || m.CouldJump(mine) < 0) continue;
                var (home, away) = (m.SkatersFor(Side.Home), m.SkatersFor(Side.Away)); // (somebody may be in the box already)
                Run(m, me, _ => Yes, Sim.Match.HoldToJump + 1);
                if (!m.Fight.On) continue;
                Assert.True(m.Fight.Jumped);
                for (var i = 0; i < 2500 && m.Fight.On; i++) Run(m, me, _ => Nothing, 1);
                var mins = m.PenaltyEvents.Where(e => e.PlayerId == mine.Id).ToList();
                Assert.Contains(mins, e => e.Infraction == "Instigating" && e.Minutes == 2);
                Assert.Contains(mins, e => e.Infraction == "Misconduct" && e.Minutes == 10);
                Assert.Equal(Math.Max(3, home - 1), m.SkatersFor(Side.Home));
                Assert.Equal(away, m.SkatersFor(Side.Away));
                instigated++;
            }
            _out.WriteLine($"asked {yes + no}: yes {yes}, no {no}, gone after {instigated}");
            Assert.True(yes > 0 && no > yes && instigated > 0);
        }

        /// <summary>Kinds of men: an enforcer nearly always will, a sniper nearly never, and nobody with a lead to look after.</summary>
        [Fact]
        public void WhoFightsIsUpToWhoHeIs()
        {
            var (m, _) = Whistle(1);
            var by = m.Players.First(p => !p.IsGoalie);
            double Of(string kind) => m.Players.Where(p => p.Setup.Archetype == kind).Select(p => m.Accepts(p, by, FightCause.Asked)).DefaultIfEmpty(-1).Average();
            _out.WriteLine(string.Join(", ", m.Players.Where(p => !p.IsGoalie).GroupBy(p => p.Setup.Archetype).Select(g => $"{g.Key} {g.Average(p => m.Accepts(p, by, FightCause.Asked)):0.00}")));
            Assert.True(Of("Enforcer") > 0.5);
            Assert.True(Of("Sniper") < 0.08);
            Assert.All(m.Players.Where(p => p.IsGoalie), g => Assert.Equal(0, Fights.Willing(g)));
        }

        /// <summary>The same buttons in a fight whichever layout he likes, and a trigger held since before he was in one is let be.</summary>
        [Fact]
        public void TheTriggersHoldOnAndTuckInEitherLayout()
        {
            foreach (var scheme in new[] { PadScheme.SkillStick, PadScheme.Buttons })
            {
                var l = new PadLayout { Scheme = scheme };
                Assert.Equal(PadActs.Backskate, l.Read(PadKeys.LT, false, out _));
                Assert.Equal(PadActs.Backskate, l.Read(PadKeys.LT, false, out _, true)); // (which holds on too)
                l.Read(PadKeys.None, false, out _, true);
                Assert.Equal(PadActs.Check | PadActs.Protect, l.Read(PadKeys.LT | PadKeys.RT, false, out _, true));
                l.Read(PadKeys.None, false, out _, true);
                l.Read(PadKeys.A, false, out var pressed, true);
                Assert.Equal(PadActs.Shoot, pressed);
            }
        }

        [Fact]
        public void PunchesAreHeard()
        {
            var cues = new Sound.Cues();
            var into = new List<Sound.Cue>();
            var heard = 0;
            var (m, _, _) = Bout(5, each: m =>
            {
                cues.Read(m, into);
                if (m.Fight.Stage == FightStage.Fighting) heard += into.Count(c => c.Sound == Sound.Sfx.Hit);
            });
            Assert.InRange(heard, m.Fight.A.Landed + m.Fight.B.Landed - 3, m.Fight.A.Landed + m.Fight.B.Landed);
        }

        /// <summary>Taken up from the middle of one, it goes exactly as it did.</summary>
        [Fact]
        public void AFightCanBeTakenUpFromTheMiddle()
        {
            byte[]? kept = null;
            var said = new List<SkaterIntent[]>();
            ulong end = 0;
            var (m, _, _) = Bout(9, each: m =>
            {
                if (kept == null)
                {
                    if (m.Fight.Stage != FightStage.Fighting || m.Fight.Ticks < 100) return;
                    using var to = new MemoryStream();
                    m.WriteSnapshot(new BinaryWriter(to));
                    kept = to.ToArray();
                    return;
                }
                said.Add(m.Players.Select(p => p.Intent).ToArray());
                end = m.StateHash();
            });
            m.ReadSnapshot(new BinaryReader(new MemoryStream(kept!)));
            Assert.Equal(FightStage.Fighting, m.Fight.Stage);
            foreach (var all in said)
            {
                var input = new TickInput();
                for (var i = 0; i < all.Length; i++) input.SetIntent(i, all[i]);
                m.Step(input);
            }
            Assert.Equal(end, m.StateHash());
        }

        /// <summary>Two men with something from the last time: he comes over at the first whistle, once, and it says why.</summary>
        [Fact]
        public void AnOldScoreIsBroughtUpOnce()
        {
            var s = Fixtures.Setup("game-243");
            var (by, on) = (s.Away.Lines.Forwards[0][0], s.Home.Lines.Forwards[0][0]);
            (s.Seed, s.ControlledSide, s.Rules.Sliders.InjuryRate, s.Rules.PeriodSeconds) = (4, null, 0, 600);
            s.BadBlood = new List<BadBlood> { new BadBlood { By = by, On = on } };
            Assert.Equal(by, ContractJson.ReadSetup(ContractJson.Write(s)).BadBlood![0].By);
            var m = new Sim.Match(s);
            var ai = new TeamAI(m);
            var input = new TickInput();
            var asked = 0;
            var was = false;
            while (!m.IsOver)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
                var now = m.Fight.On && m.Fight.Cause == FightCause.LastTime;
                if (now && !was)
                {
                    asked++;
                    Assert.Equal((by, on), (m.Players[m.Fight.A.Man].Id, m.Players[m.Fight.B.Man].Id));
                }
                was = now;
            }
            Assert.Equal(1, asked);
        }

        /// <summary>What a league is sent has how it came out in the fight itself, and nothing a league of before wouldn't know.</summary>
        [Fact]
        public void TheResultSaysWhoWon()
        {
            Watcher? w = null;
            var (m, a, b) = Bout(5, each: x => (w ??= new Watcher(x, x.Players[x.Fight.A.Man].Id)).Look(x));
            var r = ResultBuilder.Told(m);
            Assert.DoesNotContain(r, e => e.Type == "fight-over");
            var fight = Assert.Single(r, e => e.Type == "fight");
            _out.WriteLine(fight.Text);
            Assert.StartsWith("Fighting, 5 minutes each; ", fight.Text);
            Assert.Equal("Fighting, 5 minutes each", m.Events.First(e => e.Type == "fight").Text); // (the match's own is left alone)
            var won = m.Fight.Winner;
            if (won >= 0) Assert.Contains(m.Players[won].Setup.LastName, fight.Text);
            Assert.Equal(1, w!.Numbers["fights"]);
            Assert.Equal(won == a.Index, w.Numbers.ContainsKey("fights-won"));
            Assert.Equal(won == b.Index, w.Numbers.ContainsKey("fights-lost"));
        }

        /// <summary>A career's skills count here too: one man catches himself once, and the man who loses to another thinks about it.</summary>
        [Fact]
        public void BounceUpAndRattleCountInAFight()
        {
            var caught = 0;
            for (uint k = 1; k <= 12; k++)
            {
                var (m, ai) = Whistle(k, with: s =>
                {
                    foreach (var p in s.Home.Players.Where(p => p.Pos != "G")) p.Skills = new Dictionary<string, double> { ["bounce-up"] = 1, ["rattle"] = 1 };
                });
                var (p, q) = (Man(m, Side.Home, Fights.Willing), Man(m, Side.Away, Fights.Willing));
                m.Fight.Begin(p.Index, q.Index, FightCause.BigHit, -1, false);
                (m.Fight.A.Says, m.Fight.B.Says) = (FightAnswer.Yes, FightAnswer.Yes);
                var input = new TickInput();
                for (var i = 0; i < 3000 && m.Fight.On && m.Fight.Stage != FightStage.Over; i++)
                {
                    input.Clear();
                    ai.Produce(m, input);
                    m.Step(input);
                }
                Assert.False(m.Fight.B.Caught); // he hasn't the skill
                if (m.Fight.A.Caught) caught++;
                if (m.Fight.End == FightEnd.Down && m.Fight.Winner == q.Index) Assert.True(m.Fight.A.Caught, "down at the first time of asking");
                Assert.Equal(m.Fight.Winner == p.Index, (p.Feats.Rattled & 1ul << q.Index) != 0 && p.Feats.RattledIn == m.Period);
            }
            Assert.True(caught > 0);
        }
    }
}
