using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Career;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using Xunit;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>A pro career's game: its skills, its one man all night, and the coach who watches him.</summary>
    public class CareerTests
    {
        internal static Dictionary<string, double> Skills(params string[] names) => names.ToDictionary(n => n, n => 1.0);

        /// <summary>A match with the home centre who starts carrying these skills.</summary>
        internal static (Sim.Match M, PlayerState Me, PlayerState Him) With(params string[] names)
        {
            var id = "";
            var m = Ready(s =>
            {
                var p = OnIce(s, Side.Home, "C");
                p.Skills = Skills(names);
                id = p.Id;
            });
            return (m, m.Players[m.IndexOf(id)], Skater(m, Side.Away));
        }

        private static void Skate(Sim.Match m, PlayerState p, Vec2 way, int ticks, IntentButtons b = IntentButtons.None)
        {
            for (var t = 0; t < ticks; t++)
            {
                var i = new TickInput();
                i.SetIntent(p.Index, SkaterIntent.Skate(way, way.Length, b));
                m.Step(i);
            }
        }

        [Fact]
        public void EverySkillHasItsName()
        {
            Assert.Equal(Enum.GetValues(typeof(Skill)).Length, SkillSet.Names.Length);
            Assert.Contains("start-and-stop", SkillSet.Names);
            Assert.Contains("the-puck-is-yours", SkillSet.Names);
            var set = SkillSet.Of(new PlayerSetup { Pos = "C", Skills = new Dictionary<string, double> { ["first-step"] = 3, ["what-is-this"] = 1 } })!;
            Assert.Equal(3, set[Skill.FirstStep]);
            Assert.Null(SkillSet.Of(new PlayerSetup { Pos = "C" }));
        }

        [Fact]
        public void HavingNoneYetChangesNothing()
        {
            string Play(bool career)
            {
                var s = Fixtures.Setup(Fixtures.Regular);
                s.Rules.PeriodSeconds = 60;
                if (career) s.Home.Players[2].Skills = new Dictionary<string, double>();
                return ContractJson.Write(MatchRunner.Play(s, new IInputSource[] { new TeamAI(s) }).Result);
            }
            Assert.Equal(Play(false), Play(true));
        }

        [Fact]
        public void NeverStopsBuildsAndIsLostBySlowing()
        {
            var (m, me, _) = With("never-stops");
            Place(me, new Vec2(-25, 0));
            var (a, best) = (0.0, 0.0);
            // Long ovals at speed.
            for (var t = 0; t < 900; t++)
            {
                a = Math.Atan2(me.Position.Y, me.Position.X) + 1.9;
                me.Energy = 100;
                Skate(m, me, Vec2.FromAngle(a), 1, IntentButtons.Hustle);
                best = Math.Max(best, me.Pace);
            }
            Assert.True(best > 1.06, $"{best}");
            Skate(m, me, Vec2.Zero, 120);
            Assert.Equal(1, me.Pace, 6);
        }

        [Fact]
        public void RedLineNeverSlowsUntilThereIsNothingLeft()
        {
            var (m, me, _) = With("red-line");
            me.Energy = 4;
            Assert.Equal(1, me.Wind);
            Skate(m, me, new Vec2(1, 0), 200, IntentButtons.Hustle);
            Assert.True(me.Feats.Spent);
            Assert.True(me.Wind < 0.6);
            Assert.Equal(2, me.Feats.Sits);
            Assert.DoesNotContain(me.Index, m.TargetUnit(m.Home));
        }

        [Fact]
        public void SecondWindComesOnceAPeriod()
        {
            var (m, me, _) = With("second-wind");
            me.Energy = 0.2;
            Skate(m, me, Vec2.Zero, 2);
            Assert.InRange(me.Energy, 49, 50);
            me.Energy = 0.2;
            Skate(m, me, Vec2.Zero, 2);
            Assert.True(me.Energy < 1);
        }

        [Fact]
        public void BackpedalIsAsFastAsForwardsForThreeSeconds()
        {
            double Back(params string[] skills)
            {
                var (m, me, _) = With(skills);
                Place(me, new Vec2(-25, 8), Math.PI);
                Skate(m, me, new Vec2(1, 0), 170, IntentButtons.Hustle | IntentButtons.Backskate);
                return me.Velocity.Length;
            }
            Assert.True(Back("backpedal") > Back() * 1.2);
        }

        [Fact]
        public void CoastToCoastIsFasterWithThePuckAndSlowerWithout()
        {
            var (m, me, _) = With("coast-to-coast");
            var without = m.SpeedScale(me);
            Give(m, me);
            Assert.True(m.SpeedScale(me) > without * 1.1);
        }

        [Fact]
        public void TwoSpeedsHasOnlyTwo()
        {
            var (m, me, _) = With("two-speeds");
            Place(me, new Vec2(-25, 8));
            Skate(m, me, new Vec2(1, 0), 120);
            var crawl = me.Velocity.Length;
            var had = me.Energy;
            Skate(m, me, new Vec2(1, 0), 25, IntentButtons.Hustle);
            Assert.True(crawl < me.Skating.TopSpeed * 0.5);
            Assert.True(me.Velocity.Length > me.Skating.TopSpeed * 0.9, $"{me.Velocity.Length}");
            Assert.True(me.Energy < had - 4);
        }

        [Fact]
        public void StartAndStopLeavesThemStanding()
        {
            double After(params string[] skills)
            {
                var (m, me, _) = With(skills);
                Place(me, new Vec2(-10, 8));
                me.Velocity = new Vec2(7, 0);
                Skate(m, me, new Vec2(-1, 0), 45, IntentButtons.Hustle | IntentButtons.Direct | IntentButtons.Person);
                Skate(m, me, new Vec2(-1, 0), 25, IntentButtons.Hustle | IntentButtons.Direct | IntentButtons.Person);
                return -me.Velocity.X;
            }
            Assert.True(After("start-and-stop") > After() + 0.8, $"{After("start-and-stop")} {After()}");
        }

        [Fact]
        public void SlipstreamCostsNothing()
        {
            var (m, me, _) = With("slipstream");
            var mate = Skater(m, Side.Home) == me ? Skater(m, Side.Home, 1) : Skater(m, Side.Home);
            Place(mate, new Vec2(-5, 8));
            Place(me, new Vec2(-6.6, 8));
            mate.Velocity = me.Velocity = new Vec2(6, 0);
            Give(m, mate);
            me.Energy = 60;
            for (var t = 0; t < 40; t++)
            {
                var i = new TickInput();
                i.SetIntent(me.Index, SkaterIntent.Skate(new Vec2(1, 0), 1));
                i.SetIntent(mate.Index, SkaterIntent.Skate(new Vec2(1, 0), 1));
                m.Step(i);
            }
            Assert.Equal(60, me.Energy, 3);
        }

        /// <summary>How often a poke from right in front gets it.</summary>
        private static int Poked(bool body, params string[] skills)
        {
            var got = 0;
            for (var k = 0; k < 40; k++)
            {
                var id = "";
                var m = Ready(s =>
                {
                    s.Seed = (uint)(500 + k);
                    var p = OnIce(s, Side.Home, "C");
                    p.Skills = Skills(skills);
                    id = p.Id;
                });
                var (me, him) = (m.Players[m.IndexOf(id)], Skater(m, Side.Away));
                Place(me, new Vec2(0, 0));
                Give(m, me);
                Place(him, body ? new Vec2(2.2, 0.1) : me.Blade + new Vec2(him.Reach + 0.3, 0), Math.PI);
                if (body) him.Velocity = new Vec2(-4.5, 0);
                for (var t = 0; t < 30 && m.Phase == MatchPhase.Play; t++)
                {
                    var i = new TickInput();
                    var kind = body ? ActionKind.BodyCheck : ActionKind.PokeCheck;
                    i.SetIntent(him.Index, SkaterIntent.Skate(new Vec2(-1, 0), body ? 1 : 0).WithAction(kind, body ? (me.Position - him.Position).Normalized() : new Vec2(-1, 0)));
                    i.SetIntent(me.Index, SkaterIntent.Idle);
                    m.Step(i);
                    if (m.Puck.Carrier == me.Index) continue;
                    got++;
                    break;
                }
            }
            return got;
        }

        [Fact]
        public void NoStickTakesThePuckThatIsHisButAnyBodyDoes()
        {
            Assert.True(Poked(false) > 5, $"{Poked(false)}");
            Assert.Equal(0, Poked(false, "the-puck-is-yours"));
            var (plain, his) = (Poked(true), Poked(true, "the-puck-is-yours"));
            Assert.True(his > plain + 8 || his >= 34, $"{plain} -> {his}");
        }

        /// <summary>Shots at the net from here, with nobody but the goalie in the way: how many went in, and how many stayed loose off him.</summary>
        internal static (int In, int Held) Shots(Vec2 from, ActionKind kind, Action<Sim.Match, PlayerState, PlayerState>? set, (double Y, double Z) at, params string[] skills)
        {
            var (goals, held) = (0, 0);
            for (var k = 0; k < 120; k++)
            {
                var id = "";
                var m = Ready(s =>
                {
                    s.Seed = (uint)(9000 + k);
                    var p = OnIce(s, Side.Home, "C");
                    p.Skills = new Dictionary<string, double>();
                    foreach (var x in skills) p.Skills[x.Split(':')[0]] = x.Contains(':') ? int.Parse(x.Split(':')[1]) : 1;
                    id = p.Id;
                });
                var me = m.Players[m.IndexOf(id)];
                Place(me, from, 0);
                Give(m, me);
                m.Puck.CarryTicks = 200;
                set?.Invoke(m, me, Skater(m, Side.Away));
                var spec = ActionSpec.Of(kind);
                var net = RinkGeometry.Net(m.AttackSign(Side.Home)).GoalCentre;
                for (var t = 0; t < 25; t++) m.Step(new TickInput()); // the goalie gets there
                if (m.Puck.Carrier != me.Index) continue;
                for (var t = 0; t < 110 && m.Phase == MatchPhase.Play; t++)
                {
                    var i = new TickInput();
                    var to = new Vec2(net.X, at.Y) - me.Blade;
                    var speed = m.ShotSpeed(me, spec);
                    var time = to.Length / speed;
                    var lift = Math.Asin(Math.Max(0, Math.Min(0.4, (at.Z + 4.905 * time * time) / to.Length)));
                    i.SetIntent(me.Index, SkaterIntent.Idle.WithAction(kind, to.Normalized(), Math.Max(0, (lift - spec.MinLift) / (spec.MaxLift - spec.MinLift))));
                    m.Step(i);
                }
                if (m.Home.Score > 0) goals++;
                else if (m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].IsGoalie || m.Phase != MatchPhase.Play) held++;
            }
            return (goals, held);
        }

        internal static readonly Vec2 Slot = new Vec2(RinkGeometry.GoalLineX - 8, 1.5);

        [Fact]
        public void OneSpotIsDeadlyThereAndNowhereElse()
        {
            var spot = Sim.Match.Spot(2, 1);
            var other = Sim.Match.Spot(3, 1);
            var (plain, his, elsewhere) = (Shots(Slot, ActionKind.WristShot, null, spot).In, Shots(Slot, ActionKind.WristShot, null, spot, "one-spot:2").In, Shots(Slot, ActionKind.WristShot, null, other, "one-spot:2").In);
            Assert.True(his > plain * 1.3 + 3, $"{plain} -> {his}, elsewhere {elsewhere}");
            Assert.True(elsewhere <= Shots(Slot, ActionKind.WristShot, null, other).In + 3, $"{plain} -> {his}, elsewhere {elsewhere}");
        }

        [Fact]
        public void NobodyHoldsAHeavyShot()
        {
            var (plain, heavy) = (Shots(Slot, ActionKind.WristShot, null, (0, 0.7)), Shots(Slot, ActionKind.WristShot, null, (0, 0.7), "heavy"));
            Assert.True(plain.Held > 25, $"{plain}");
            Assert.True(heavy.Held < plain.Held / 3, $"{plain} -> {heavy}");
            Assert.True(heavy.In <= plain.In + 3, $"{plain} -> {heavy}");
        }

        [Fact]
        public void AManOnTopOfHimDoesNotTroubleHim()
        {
            static void Close(Sim.Match m, PlayerState me, PlayerState him) => Place(him, me.Position + new Vec2(0.2, 1.35), Math.PI);
            var (plain, calm) = (Shots(Slot, ActionKind.WristShot, Close, (0.6, 0.8)).In, Shots(Slot, ActionKind.WristShot, Close, (0.6, 0.8), "off-the-wrong-foot").In);
            Assert.True(calm > plain, $"{plain} -> {calm}");
        }

        [Fact]
        public void EatTheShotDropsItAtHisFeet()
        {
            var (m, me, him) = With("eat-the-shot");
            Place(me, new Vec2(0, 0), 0);
            Place(him, new Vec2(6, 0), Math.PI);
            Give(m, him);
            var hits = 0;
            for (var t = 0; t < 60 && hits == 0; t++)
            {
                var i = new TickInput();
                i.SetIntent(him.Index, SkaterIntent.Idle.WithAction(ActionKind.WristShot, (me.Position - him.Blade).Normalized(), 0));
                i.SetIntent(me.Index, SkaterIntent.Idle.WithAction(ActionKind.ShotBlock, new Vec2(1, 0)));
                m.Step(i);
                hits = me.Blocks;
            }
            Assert.True(me.Blocks == 1, $"{m.Puck.Position} {me.Position} {me.Action} {me.ActionPhase} {m.Phase} {m.Shot.Active}");
            Assert.True(Vec2.Distance(m.Puck.Position.XY, me.Position) < 2);
            Assert.True(m.Puck.Velocity.Length < 2);
        }

        [Fact]
        public void StayHomeStopsAtTheirLine()
        {
            var (m, me, _) = With("stay-home");
            Place(me, new Vec2(0, 8));
            Skate(m, me, new Vec2(1, 0), 240, IntentButtons.Hustle);
            Assert.InRange(me.Position.X, 5, RinkGeometry.BlueLineX);
        }

        [Fact]
        public void PuppeteerOnlyShootsWhatHasJustArrived()
        {
            var (m, me, _) = With("puppeteer");
            Place(me, Slot);
            Give(m, me);
            m.Puck.CarryTicks = 100;
            var i = new TickInput();
            i.SetIntent(me.Index, SkaterIntent.Idle.WithAction(ActionKind.WristShot, new Vec2(1, 0)));
            m.Step(i);
            Assert.Equal(ActionKind.None, me.Action);
            i = new TickInput();
            i.SetIntent(me.Index, SkaterIntent.Idle);
            m.Step(i);
            (me.Feats.Fed, m.Puck.CarryTicks) = (true, 5);
            i = new TickInput();
            i.SetIntent(me.Index, SkaterIntent.Idle.WithAction(ActionKind.WristShot, new Vec2(1, 0)));
            m.Step(i);
            Assert.Equal(ActionKind.WristShot, me.Action);
        }

        [Fact]
        public void TheLastTenMinutesAreHisAndAllForOneIsTheirs()
        {
            var (m, me, _) = With("the-last-ten-minutes", "all-for-one");
            var mate = Skater(m, Side.Home) == me ? Skater(m, Side.Home, 1) : Skater(m, Side.Home);
            m.Step(new TickInput());
            Assert.True(me.Ratings!.Passing < me.Setup.Skater!.Passing);
            Assert.True(mate.Ratings!.Shooting >= 88);
            Assert.Equal(mate.Setup.Skater!.Passing, mate.Ratings.Passing);
            m.SetClock(3, m.PeriodLengthTicks - 600);
            me.Goals = 1;
            m.Step(new TickInput());
            Assert.True(me.Ratings!.Passing > me.Setup.Skater!.Passing);
            Assert.Same(mate.Setup.Skater, mate.Ratings);
        }

        [Fact]
        public void TheFirstCloseCallGoesHisWay()
        {
            var (m, me, _) = With("the-ear");
            m.CallFoul(me, Infraction.Hooking);
            Assert.Null(m.DelayedPenalty);
            m.CallFoul(me, Infraction.Hooking);
            Assert.Equal(Side.Home, m.DelayedPenalty);
        }

        private static MatchSetup Career(string pos, uint seed, int seconds, params string[] skills)
        {
            var s = Fixtures.Setup(Fixtures.Regular);
            (s.Seed, s.Rules.PeriodSeconds) = (seed, seconds);
            var line = pos == "D" ? s.Home.Lines.Defense[2][0] : s.Home.Lines.Forwards[2][pos == "C" ? 1 : 0];
            var me = s.Home.Players.First(p => p.Id == line);
            me.Skills = Skills(skills);
            (s.ControlledSide, s.People) = ("home", new List<Person> { new Person { Side = "home", Name = "Me", PlayerId = me.Id } });
            return s;
        }

        /// <summary>Every skill at once in a whole game, at both positions: it ends, it can be taken up from a snapshot, and it goes the same way again.</summary>
        [Theory]
        [InlineData("C")]
        [InlineData("D")]
        public void AWholeGameWithEverySkill(string pos)
        {
            var setup = Career(pos, 77, 150, SkillSet.Names.Where(n => n is not ("never-settles" or "nobody-touches-him" or "freight-train")).ToArray());
            var m = new Sim.Match(setup);
            var other = new Sim.Match(setup);
            var people = new ScriptedPeople(new TeamAI(m), setup.People!, setup.Seed);
            var me = m.IndexOf(setup.People![0].PlayerId!);
            var had = 0;
            while (!m.IsOver && m.Tick < MatchRunner.MaxTicks)
            {
                var input = new TickInput();
                people.Produce(m, input);
                Assert.True(people.People[0].Controlled == -1 || people.People[0].Controlled == me);
                if (people.People[0].Controlled == me) had++;
                m.Step(input);
                other.Step(input);
                if (m.Tick % 1500 != 0) continue;
                Assert.Equal(m.StateHash(), other.StateHash());
                using var kept = new MemoryStream();
                using (var w = new BinaryWriter(kept, System.Text.Encoding.UTF8, true)) other.WriteSnapshot(w);
                kept.Position = 0;
                using (var r = new BinaryReader(kept)) other.ReadSnapshot(r);
                Assert.Equal(m.StateHash(), other.StateHash());
            }
            Assert.True(m.IsOver);
            Assert.True(had > 30 * CoreInfo.TickRate, $"{had}");
        }

        [Fact]
        public void HeComesOffWhenHeAsks()
        {
            var setup = Career("C", 5, 600);
            var m = new Sim.Match(setup);
            var ai = new TeamAI(m);
            var people = new View.PeopleControl(ai, setup.People!);
            var me = m.Players[m.IndexOf(setup.People![0].PlayerId!)];
            var (asked, off, shift) = (-1, -1, 0);
            while (off < 0 && m.Tick < 60 * 60 * 8)
            {
                var p = people[0];
                shift = me.OnIce && m.Phase == MatchPhase.Play ? shift + 1 : me.OnIce ? shift : 0;
                var ask = asked < 0 && shift == 8 * CoreInfo.TickRate;
                if (ask) asked = m.Tick;
                p.Choose(m, ask);
                var input = new TickInput();
                people.Produce(m, new[] { default(View.PadState) }, input);
                m.Step(input);
                if (asked >= 0 && !me.OnIce) off = m.Tick;
            }
            Assert.True(asked > 0 && off > 0);
            Assert.True(off - asked < 40 * CoreInfo.TickRate, $"{(off - asked) / 60.0} s");
        }

        [Fact]
        public void TheCoachSeesHisGame()
        {
            var setup = Career("C", 21, 600);
            var m = new Sim.Match(setup);
            var alone = new Sim.Match(setup);
            var people = new ScriptedPeople(new TeamAI(m), setup.People!, setup.Seed);
            var watcher = new Watcher(m, setup.People![0].PlayerId!);
            while (!m.IsOver && m.Tick < MatchRunner.MaxTicks)
            {
                var input = new TickInput();
                people.Produce(m, input);
                m.Step(input);
                alone.Step(input);
                watcher.Look(m);
            }
            Assert.Equal(alone.StateHash(), m.StateHash());
            var me = m.Players[m.IndexOf(setup.People[0].PlayerId!)];
            var n = watcher.Numbers;
            Assert.InRange(n["shifts"], me.Shifts * 0.7, me.Shifts + 1);
            Assert.InRange(n["ice"], me.IceTicks / 60.0 - 5, me.IceTicks / 60.0 + 5);
            Assert.InRange(n["shift-seconds"] / n["shifts"], 25, 90);
            foreach (var x in new[] { "tries-for", "tries-against", "passes", "passes-made", "rushes", "back" }) Assert.True(n.ContainsKey(x), x + " not seen: " + watcher.Write());
            Assert.Equal(me.FaceoffsWon, n.TryGetValue("draws-won", out var won) ? won : 0);
            Assert.StartsWith("{\"minutes\":10,\"n\":{", watcher.Write());
        }
    }
}
