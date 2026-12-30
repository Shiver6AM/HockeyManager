using System;
using System.Linq;
using HockeyGM.Match.AI;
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
    /// <summary>The skills with a button of their own (Match.Calls.cs) and the list they're called from (CallMenu).</summary>
    public class CallTests
    {
        private static void Say(Sim.Match m, PlayerState me, SkaterIntent x)
        {
            var i = new TickInput();
            i.SetIntent(me.Index, x);
            m.Step(i);
        }

        /// <summary>A game with both teams' thinking in it, up to its first whistle.</summary>
        private static (Sim.Match M, TeamAI Ai, PlayerState Me) Whistle(params string[] skills) => Whistled(0, skills);

        private static (Sim.Match M, TeamAI Ai, PlayerState Me) Whistled(uint seed, params string[] skills)
        {
            var id = "";
            var setup = Fixtures.Setup(Fixtures.Regular);
            setup.Seed += seed;
            var man = setup.Home.Players.First(p => p.Id == setup.Home.Lines.Forwards[0][1]);
            (man.Skills, id) = (Skills(skills), man.Id);
            var m = new Sim.Match(setup);
            var ai = new TeamAI(m);
            for (var t = 0; t < 60 * 60 * 10 && !(m.Phase == MatchPhase.Stoppage && m.Tick > 1500); t++) Tick(m, ai);
            return (m, ai, m.Players[m.IndexOf(id)]);
        }

        private static void Tick(Sim.Match m, TeamAI ai)
        {
            var i = new TickInput();
            ai.Produce(m, i);
            m.Step(i);
        }

        [Fact]
        public void TheNearestManGoesThere()
        {
            var (m, me, him) = With("go-there");
            Place(me, new Vec2(-5, 0));
            Give(m, me);
            var mate = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me);
            Place(mate, new Vec2(5, 5));
            Say(m, me, SkaterIntent.Idle.Calling(Call.Go, new Vec2(12, 9)));
            var there = m.SentTo(mate)!.Value;
            Assert.True(Vec2.Distance(there, new Vec2(12, 9)) < 0.3);
            var ai = new TeamAI(m);
            ai.SetHuman(Side.Home, me.Index);
            for (var t = 0; t < 180 && m.Puck.Carrier == me.Index; t++)
            {
                var i = new TickInput();
                ai.Produce(m, i);
                foreach (var q in m.Players.Where(q => q.Side == Side.Away)) i.SetIntent(q.Index, SkaterIntent.Idle);
                i.SetIntent(me.Index, SkaterIntent.Idle);
                m.Step(i);
            }
            Assert.True(Vec2.Distance(mate.Position, there) < 1.5, $"{mate.Position}");
            // Without the skill nobody listens.
            var (n, he, _) = With();
            Say(n, he, SkaterIntent.Idle.Calling(Call.Go, new Vec2(12, 9)));
            Assert.All(n.Players, p => Assert.Null(n.SentTo(p)));
        }

        [Fact]
        public void HeRunsTheTeamAndTheCoachDoesNot()
        {
            var (m, me, _) = With("coach-on-the-ice");
            Assert.Equal(m.Home.Setup.Tactics.Forecheck, m.CalledBy(Side.Home)!.Forecheck);
            Say(m, me, SkaterIntent.Idle.Calling(Call.Forecheck, Array.IndexOf(Calls.Forechecks, "trap")));
            Say(m, me, SkaterIntent.Idle);
            Say(m, me, SkaterIntent.Idle.Calling(Call.PowerPlay, 2));
            Assert.Equal(("trap", Calls.PowerPlays[2]), (m.CalledBy(Side.Home)!.Forecheck, m.CalledBy(Side.Home)!.Pp));
            Assert.Null(m.CalledBy(Side.Away));
            var ai = new TeamAI(m);
            Tick(m, ai);
            Assert.Equal("trap", ai.Brain(Side.Home).Tactics!.Forecheck);
        }

        [Fact]
        public void TheTimeoutIsOnceAtAWhistle()
        {
            var (m, _, me) = Whistle("timeout");
            foreach (var p in m.Players) p.Energy = 40;
            var other = m.Players.First(p => p.OnIce && p.Side == Side.Away && !p.IsGoalie);
            Say(m, me, SkaterIntent.Idle.Calling(Call.Timeout));
            Assert.InRange(other.Energy, 69, 71);
            Say(m, me, SkaterIntent.Idle);
            Say(m, me, SkaterIntent.Idle.Calling(Call.Timeout));
            Assert.InRange(other.Energy, 69, 71);
            var (play, he, _) = With("timeout");
            he.Energy = 40;
            Say(play, he, SkaterIntent.Idle.Calling(Call.Timeout));
            Assert.InRange(he.Energy, 39, 41);
        }

        [Fact]
        public void HeComesAfterTheManWhoTalkedToHim()
        {
            double Off(bool talks, uint seed)
            {
                var (m, ai, me) = Whistled(seed, "chirp");
                var him = m.Players[m.Away.DefencePairs[0][0]];
                him.OnIce = true;
                if (talks) Say(m, me, SkaterIntent.Idle.Calling(Call.Chirp, him.Index));
                var (sum, n) = (0.0, 0);
                for (var t = 0; t < 60 * 420 && !m.IsOver; t++)
                {
                    Tick(m, ai);
                    if (m.Phase != MatchPhase.Play || !him.OnIce || !me.OnIce) continue;
                    (sum, n) = (sum + Vec2.Distance(him.Position, me.Position), n + 1);
                    if (n > 60 * 30) break;
                }
                return sum / Math.Max(1, n);
            }
            double Over(bool talks) => Enumerable.Range(100, 160).AsParallel().Average(k => Off(talks, (uint)k)); // (30 seconds of one game says little)
            var (quiet, talked) = (Over(false), Over(true));
            Assert.True(talked < quiet * 0.9, $"{quiet:0.0} -> {talked:0.0}");
        }

        [Fact]
        public void TheLineHeCallsIsTheLineThatGoes()
        {
            var (firsts, evens, late) = (0, 0, 0);
            for (var k0 = 0; k0 < 16; k0++)
            {
                var (m, ai, me) = Whistled((uint)k0, "never-off-duty");
                var line = (m.Home.ForwardUnit + 2) % m.Home.ForwardLines.Length;
                Say(m, me, SkaterIntent.Idle.Calling(Call.Forwards, line));
                var on = false;
                // (After an icing, or stuck in their own end, they wait for a chance to change.)
                for (var t = 0; t < 60 * 240 && !on; t++)
                {
                    Tick(m, ai);
                    if (t == 60 * 40) late++;
                    on = m.Home.ForwardLines[line].All(i => m.Players[i].OnIce);
                }
                if (!on && m.SkatersFor(Side.Home) != m.SkatersFor(Side.Away)) continue; // (a penalty: his line waits for it to be over)
                Assert.True(on);
                // And one of ours whenever theirs is out.
                for (var k = 0; k < 4; k++)
                {
                    Say(m, me, SkaterIntent.Idle.Calling(Call.Against, 1, k));
                    Say(m, me, SkaterIntent.Idle);
                }
                var (first, even) = (0, 0);
                for (var t = 0; t < 60 * 240 && !m.IsOver; t++)
                {
                    Tick(m, ai);
                    if (m.Phase != MatchPhase.Play || m.SkatersFor(Side.Home) != 5 || m.SkatersFor(Side.Away) != 5) continue;
                    even++;
                    if (m.Home.ForwardUnit % 4 == 0) first++;
                }
                (firsts, evens) = (firsts + first, evens + even);
            }
            Assert.True(late <= 6, $"{late} of 16 had to wait"); // (a quarter of them over 32, before 0.53.0 and since)
            Assert.True(firsts > 0.4 * evens, $"{firsts} of {evens}");
        }

        [Fact]
        public void HeSeesThePassAndTheyMakeItHalfASecondLater()
        {
            var id = "";
            var m = Ready(s =>
            {
                (OnIce(s, Side.Home, "C").Skills, id) = (Skills("the-thief"), OnIce(s, Side.Home, "C").Id);
                s.Rules.Sliders.InjuryRate = 0; // (hurt, he sees nothing more)
            });
            var me = m.Players[m.IndexOf(id)];
            var ai = new TeamAI(m);
            var them = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Away).ToList();
            var (seen, made, first, wait) = (0, 0, -1, 0);
            var from = -1;
            for (var t = 0; t < 60 * 90 && !m.IsOver; t++)
            {
                if (m.Phase == MatchPhase.Play && me.OnIce && m.Puck.Carrier < 0 && t % 600 == 0) Give(m, them.First(p => p.OnIce));
                Tick(m, ai);
                if (m.Sees(me) is (var a, var b))
                {
                    if (first < 0) (first, from, seen) = (t, a.Index, seen + 1);
                    Assert.Equal(Side.Away, b.Side);
                }
                else if (first >= 0)
                {
                    if (m.Puck.Carrier < 0 && m.Puck.LastTouch == from) (made, wait) = (made + 1, wait + t - first);
                    first = -1;
                }
            }
            Assert.True(seen > 3 && made > seen / 3, $"{seen} seen, {made} made");
            Assert.True(wait / made >= 28, $"{wait / made}");
            // And he can't throw a check.
            Say(m, me, SkaterIntent.Idle.WithAction(ActionKind.BodyCheck, new Vec2(1, 0)));
            Assert.NotEqual(ActionKind.BodyCheck, me.Action);
        }

        [Fact]
        public void TheMarkIsWhereItStops()
        {
            var (m, me, _) = With("read-the-bounce");
            m.Puck.Position = new Vec3(-10, 6, 0);
            m.Puck.Velocity = new Vec3(9, 9, 0);
            var there = m.Bounces(me)!.Value;
            for (var t = 0; t < 150 && m.Puck.Velocity.Length > 1; t++) m.Step(new TickInput());
            Assert.True(Vec2.Distance(there, m.Puck.Position.XY) < 0.5, $"{there} {m.Puck.Position}");
            Assert.Null(With().M.Bounces(me));
        }

        [Fact]
        public void ACleanDrawGoesToWhomeverHeSays()
        {
            int To(int which)
            {
                var id = "";
                var setup = Fixtures.Setup(Fixtures.Regular);
                var probe = new Sim.Match(setup, new MatchOptions { NoShiftChanges = true });
                id = probe.DrawMan(Side.Home).Id;
                setup.Home.Players.First(p => p.Id == id).Skills = Skills("won-clean");
                setup.Home.Players.First(p => p.Id == id).Skater!.Faceoffs = 99;
                var m = new Sim.Match(setup, new MatchOptions { NoShiftChanges = true });
                var me = m.Players[m.IndexOf(id)];
                Say(m, me, SkaterIntent.Idle.Calling(Call.Draws, which));
                for (var t = 0; t < 400 && m.Phase != MatchPhase.Play; t++)
                {
                    var i = new TickInput();
                    i.SetIntent(me.Index, m.Draw.Ticks < m.Draw.LandTick - 1 ? SkaterIntent.Skate(new Vec2(-1, 0), 1) : SkaterIntent.Skate(new Vec2(-1, 0), 1, IntentButtons.Draw));
                    m.Step(i);
                }
                Assert.Equal(Side.Home, m.Draw.Winner);
                Assert.True(m.Draw.Clean >= Sim.Match.CleanWin, $"{m.Draw.Clean}");
                var to = m.Players[m.Draw.To];
                Assert.Equal(which <= 2, to.Setup.Pos == "D");
                return to.Index;
            }
            Assert.Equal(4, new[] { 1, 2, 3, 4 }.Select(To).Distinct().Count());
        }

        [Fact]
        public void HisStickHisGoalieAndTheFilm()
        {
            var (m, me, _) = With("tape-job");
            var reach = me.Reach;
            Say(m, me, SkaterIntent.Idle.Calling(Call.Stick, 3));
            Assert.Equal(reach, me.Reach); // not in the middle of a period
            var fresh = new Sim.Match(m.Setup);
            var he = fresh.Players[me.Index];
            Say(fresh, he, SkaterIntent.Idle.Calling(Call.Stick, 3));
            Assert.Equal(reach + Sim.Match.LongerStick, he.Reach, 6);

            // A goal against, and he goes over.
            var (game, ai, mate) = Whistle("settle-down");
            for (var t = 0; t < 60 * 60 * 60 && !game.CanTap(mate) && !game.IsOver; t++) Tick(game, ai);
            var goalie = game.Players[game.Home.Goalie];
            Assert.True(game.CanTap(mate) && game.Nerves(goalie) > 0);
            Say(game, mate, SkaterIntent.Idle.Calling(Call.Tap));
            Assert.False(game.CanTap(mate));

            // Where he's weakest, somebody who has watched film of him beats him more.
            var spot = Sim.Match.Spot(2, 1);
            static void Weak(Sim.Match x, PlayerState a, PlayerState b) => x.Players[x.Away.Goalie].Setup.Skills = new() { ["weak-spot"] = 2 };
            var (plain, film) = (Shots(Slot, ActionKind.WristShot, Weak, spot).In, Shots(Slot, ActionKind.WristShot, Weak, spot, "film-room").In);
            Assert.True(film > plain, $"{plain} -> {film}");
        }

        [Fact]
        public void TheListOnTheDPad()
        {
            var (m, me, _) = With("coach-on-the-ice", "won-clean", "go-there", "timeout");
            var menu = new CallMenu();
            void Tap(PadKeys k)
            {
                menu.Look(m, me, k, Vec2.Zero, 0.02);
                menu.Look(m, me, PadKeys.None, Vec2.Zero, 0.02);
            }
            Tap(PadKeys.Down);
            Assert.False(menu.Open);
            Tap(PadKeys.Right);
            Assert.True(menu.Open);
            Assert.Equal(5, menu.Rows.Count); // (no timeout in the middle of play)
            Tap(PadKeys.Down);
            Assert.Equal(Call.Attack, menu.Rows[menu.At].Call);
            Tap(PadKeys.Right);
            Tap(PadKeys.Down);
            var says = menu.Rows[menu.At].Options[menu.Option];
            Tap(PadKeys.Right);
            Say(m, me, menu.Say(SkaterIntent.Idle));
            Assert.Equal(says.Text.ToLowerInvariant(), m.CalledBy(Side.Home)!.Offense);
            Assert.Equal(ActionKind.None, menu.Say(SkaterIntent.Idle).Action); // said once
            Tap(PadKeys.Left);
            Assert.False(menu.Open);
            // Pointing.
            for (var k = 0; k < 20; k++) menu.Look(m, me, PadKeys.Up, new Vec2(1, 0), 0.02);
            Assert.True(menu.Pointing!.Value.X > me.Position.X + 5);
            menu.Look(m, me, PadKeys.None, Vec2.Zero, 0.02);
            Say(m, me, menu.Say(SkaterIntent.Idle));
            Assert.Contains(m.Players, p => m.SentTo(p) != null);
            // Nothing to call, no list.
            var (n, he, _) = With("strike-back");
            menu = new CallMenu();
            menu.Look(n, he, PadKeys.Right, Vec2.Zero, 0.02);
            Assert.False(menu.Open);
        }
    }
}
