using System;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using static HockeyGM.Match.Tests.CareerTests;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>The skills that change what other people do (Match.Minds.cs), each against the same night without it.</summary>
    public class MindsTests
    {
        /// <summary>Five a side in open play, ours with the puck at <paramref name="at"/>, theirs in front of him, and both teams' own thinking for everybody but him.</summary>
        private static double Night(string? skill, Vec2 at, Vec2 going, int ticks, Func<Sim.Match, PlayerState, TeamAI, int, double> look, Func<int, SkaterIntent>? does = null, bool with = true, int seeds = 6, double? value = null)
        {
            var sum = 0.0;
            for (var k = 0; k < seeds; k++)
            {
                var id = "";
                var m = Ready(s =>
                {
                    s.Seed = (uint)(40 + k);
                    var p = OnIce(s, Side.Home, "C");
                    p.Skills = skill == null ? Skills() : new() { [skill] = value ?? 1 };
                    id = p.Id;
                });
                var me = m.Players[m.IndexOf(id)];
                var mates = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me).ToList();
                var them = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side.Away).ToList();
                for (var i = 0; i < mates.Count; i++) Place(mates[i], RinkGeometry.ClampInside(at + new Vec2(i < 2 ? -3 : -9, i % 2 == 0 ? 7 : -7), 1));
                for (var i = 0; i < them.Count; i++) Place(them[i], RinkGeometry.ClampInside(at + new Vec2(8 + 3 * (i % 3), -8 + 4 * i), 1), Math.PI);
                Place(me, at);
                me.Velocity = going;
                if (with) Give(m, me);
                else Give(m, mates[0]);
                var ai = new TeamAI(m);
                ai.SetHuman(Side.Home, me.Index);
                var last = 0.0;
                for (var t = 0; t < ticks && m.Phase == MatchPhase.Play; t++)
                {
                    var input = new TickInput();
                    ai.Produce(m, input);
                    input.SetIntent(me.Index, does?.Invoke(t) ?? SkaterIntent.Skate(going.Length > 0.1 ? going.Normalized() : Vec2.Zero, going.Length > 0.1 ? 1 : 0));
                    m.Step(input);
                    last = look(m, me, ai, t);
                }
                sum += last;
            }
            return sum / seeds;
        }

        private static double Nearest(Sim.Match m, PlayerState me, int nth) =>
            m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side != me.Side).Select(p => Vec2.Distance(p.Position, me.Position)).OrderBy(d => d).ElementAt(nth);

        [Fact]
        public void ASecondManComes()
        {
            // Their second man, a little while after he stops with it, and with a price: he carries it slower.
            double Second(string? skill)
            {
                var least = 99.0;
                var sum = 0.0;
                Night(skill, new Vec2(1, 8), Vec2.Zero, 330, (m, me, _, t) =>
                {
                    if (t == 0) (sum, least) = (sum + (least < 99 ? least : 0), 99);
                    if (m.Puck.Carrier == me.Index || t > 120) least = Math.Min(least, Nearest(m, me, 1));
                    return 0;
                }, _ => SkaterIntent.Skate(Vec2.Zero, 0, IntentButtons.Protect));
                return sum + least;
            }
            var (plain, world, enemy) = (Second(null), Second("all-the-time-in-the-world"), Second("public-enemy"));
            Assert.True(world < plain && enemy < plain, $"{plain:0.0}, standing {world:0.0}, wanted {enemy:0.0}");
            double Far(string? skill) => Night(skill, new Vec2(-20, 14), new Vec2(6, 0), 100, (_, me, _, _) => me.Position.X);
            Assert.True(Far("all-the-time-in-the-world") < Far(null) - 0.5);
        }

        [Fact]
        public void HalfPaceBacksThemOff()
        {
            double Gap(string? skill) => Night(skill, new Vec2(RinkGeometry.BlueLineX - 1.5, 4), new Vec2(3.5, 0), 130, (m, me, _, _) => Nearest(m, me, 0), _ => SkaterIntent.Skate(new Vec2(1, 0), 0.42));
            var (plain, slow) = (Gap(null), Gap("slow-the-game"));
            Assert.True(slow > plain + 0.4, $"{plain:0.0} -> {slow:0.0}");
        }

        [Fact]
        public void TheyGoWithADecoyAndAllFiveGoWithARush()
        {
            // Skating hard without it, across the front of them in our attack.
            double Two(string? skill) => Night(skill, new Vec2(-2, 0), new Vec2(7, 0), 200, (m, me, _, _) => Nearest(m, me, 1), _ => SkaterIntent.Skate(new Vec2(1, 0.15), 1, IntentButtons.Hustle), with: false);
            var (plain, lure) = (Two(null), Two("decoy"));
            Assert.True(lure < plain, $"{plain:0.0} -> {lure:0.0}");
            // Out of our own end with it: how far up our last man is.
            double Up(string? skill) => Night(skill, new Vec2(-RinkGeometry.BlueLineX - 1, 3), new Vec2(6, 0), 260, (m, me, _, _) => m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == me.Side).Min(p => p.Position.X) - me.Position.X);
            var (usual, all) = (Up(null), Up("five-man-rush"));
            Assert.True(all > usual + 1, $"{usual:0.0} -> {all:0.0}");
        }

        [Fact]
        public void AGiveAndGoIsWorkedOutInTheEnd()
        {
            // He has just given it, and skates for the net: how near the nearest of them is. The first times nobody goes with him, and later somebody does.
            double Room(int returned) => Night("give-and-go", new Vec2(4, 6), new Vec2(6, -1), 160, (m, me, _, t) =>
            {
                (me.Feats.Returned, me.Feats.ReturnFor, me.Feats.Mate) = (returned, 100, 1);
                Assert.Equal(returned >= Sim.Match.WorkedOutAfter, m.WorkedOut(me));
                return Nearest(m, me, 0);
            }, with: false);
            var (first, later) = (Room(0), Room(Sim.Match.WorkedOutAfter));
            Assert.True(later < first, $"{first:0.0} -> {later:0.0}");

            // And it counts when he gets it back from the one he gave it to.
            var (m, me, _) = With("give-and-go");
            var mate = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == me.Side && p != me);
            Give(m, mate);
            (me.Feats.On, me.Feats.Mate, me.Feats.ReturnFor) = (true, mate.Index + 1, 300);
            Place(mate, new Vec2(0, 0));
            Place(me, new Vec2(5, 0), Math.PI);
            var i = new TickInput();
            i.SetIntent(mate.Index, default(SkaterIntent).WithAction(ActionKind.ForehandPass, new Vec2(1, 0)));
            for (var t = 0; t < 120 && me.Feats.Returned == 0; t++)
            {
                m.Step(i);
                i = new TickInput();
            }
            Assert.Equal((1, 0), (me.Feats.Returned, me.Feats.ReturnFor));
        }

        [Fact]
        public void HeLeavesItAndAManGoesWithHim()
        {
            var (m, me, him) = With("leave-it");
            Place(me, new Vec2(0, 0));
            me.Velocity = new Vec2(6, 0);
            Place(him, new Vec2(3, 1), Math.PI);
            Give(m, me);
            var i = new TickInput();
            i.SetIntent(me.Index, SkaterIntent.Skate(new Vec2(1, 0), 1).WithAction(ActionKind.ForehandPass, new Vec2(-0.6, 0)));
            for (var t = 0; t < 40 && me.Feats.FooledFor == 0; t++) m.Step(i);
            Assert.Same(me, m.Follows(him));
            Assert.True(m.Puck.Velocity.Length < 5, $"{m.Puck.Velocity.Length}");
        }

        [Fact]
        public void PlantedInFrontNobodyMovesHimAndFromOutThereItsAPass()
        {
            double Moved(params string[] skills)
            {
                var (m, me, him) = With(skills);
                var at = new Vec2(RinkGeometry.GoalLineX - 2.5, 0.8);
                Place(me, at);
                Place(him, at + new Vec2(-2.5, 0));
                him.Velocity = new Vec2(5, 0);
                for (var t = 0; t < 80; t++)
                {
                    var i = new TickInput();
                    i.SetIntent(him.Index, SkaterIntent.Skate(new Vec2(1, 0), 1));
                    i.SetIntent(me.Index, SkaterIntent.Idle);
                    m.Step(i);
                }
                return Vec2.Distance(me.Position, at);
            }
            Assert.True(Moved() > 0.6, $"{Moved()}");
            Assert.True(Moved("tenant") < 0.1, $"{Moved("tenant")}");
            var (match, he, _) = With("tenant");
            Place(he, new Vec2(RinkGeometry.GoalLineX - 14, 0));
            Assert.True(match.ShotSpeed(he, ActionSpec.Of(ActionKind.WristShot)) < 16);
        }

        [Fact]
        public void AFreightTrainStaysUpAndIsPenalizedForALateOne()
        {
            var (m, me, him) = With("freight-train");
            Place(me, new Vec2(-12, 0));
            me.Velocity = new Vec2(me.Skating.TopSpeed, 0);
            Place(him, new Vec2(0, 0.1), Math.PI);
            m.Puck.Position = new Vec3(0, 14, 0);
            var fell = false;
            for (var t = 0; t < 240 && m.Phase == MatchPhase.Play; t++)
            {
                var i = new TickInput();
                i.SetIntent(me.Index, SkaterIntent.Skate(new Vec2(1, 0), 1, IntentButtons.Hustle));
                m.Step(i);
                fell |= him.DownTicks > 0;
                Assert.Equal(0, me.DownTicks);
            }
            Assert.True(fell);
            for (var t = 0; t < 2000 && me.Pim == 0; t++) m.Step(new TickInput());
            Assert.True(me.Pim >= 2 || m.Phase == MatchPhase.Play, $"{me.Pim}"); // (the call waits for a whistle)
        }

        [Fact]
        public void WaitingBeatsAGoalieAndHurryingDoesNot()
        {
            static void Held(Sim.Match m, PlayerState me, PlayerState him) => (me.Feats.On, me.Feats.Front, m.Puck.CarryTicks) = (true, 200, 200);
            static void Quick(Sim.Match m, PlayerState me, PlayerState him) => (me.Feats.On, m.Puck.CarryTicks) = (true, 0);
            var spot = Sim.Match.Spot(2, 1);
            var plain = Shots(Slot, ActionKind.WristShot, Held, spot).In;
            var (waited, early) = (Shots(Slot, ActionKind.WristShot, Held, spot, "patience").In, Shots(Slot, ActionKind.WristShot, Quick, spot, "patience").In);
            Assert.True(waited > plain * 1.25 + 3 && early < plain, $"{plain} -> waited {waited}, at once {early}");
            var first = Shots(Slot, ActionKind.WristShot, Held, spot, "garbage-man").In;
            var beat = Shots(Slot, ActionKind.WristShot, (m, me, _) => (me.Feats.Beaten, m.Puck.CarryTicks) = (3, 200), spot, "highlight-reel").In;
            Assert.True(first < plain * 0.6 && beat > plain, $"{plain}: a first shot {first}, after three men {beat}");
        }

        [Fact]
        public void TheScrapsAreHis()
        {
            int Got(params string[] skills)
            {
                var (m, me, him) = With(skills);
                var net = RinkGeometry.Net(1).GoalCentre;
                Place(me, new Vec2(net.X - 3.6, 0.6));
                Place(him, new Vec2(net.X - 2.6, -1.2), Math.PI / 2);
                m.Puck.Position = new Vec3(net.X - 2, 0.1, 0);
                m.Puck.LastTouch = m.Players[m.Away.Goalie].Index;
                for (var t = 0; t < 12; t++)
                {
                    m.Step(new TickInput());
                    if (m.Puck.Carrier >= 0) return m.Puck.Carrier;
                }
                return -1;
            }
            var (_, he, _) = With();
            Assert.Equal(he.Index, Got("garbage-man"));
            Assert.NotEqual(he.Index, Got());
        }

        [Fact]
        public void HePlaysForTheManWhoWasHit()
        {
            var (m, me, him) = With("eye-for-an-eye");
            var mate = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me);
            var was = me.Setup.Skater!.Shooting;
            Place(mate, new Vec2(0, 0), Math.PI / 2);
            Place(him, new Vec2(-3, 0));
            void Hit(PlayerState by, PlayerState at)
            {
                by.Velocity = (at.Position - by.Position).Normalized() * 9;
                for (var t = 0; t < 40 && at.DownTicks == 0; t++)
                {
                    var i = new TickInput();
                    i.SetIntent(by.Index, SkaterIntent.Skate(by.Velocity.Normalized(), 1, IntentButtons.Hustle).WithAction(ActionKind.BodyCheck, (at.Position - by.Position).Normalized()));
                    m.Step(i);
                }
                m.Step(new TickInput());
            }
            Hit(him, mate);
            Assert.Equal(him.Index + 1, me.Feats.Foe);
            Assert.True(me.Ratings!.Shooting > was, $"{me.Ratings.Shooting}");
            me.Feats.Angry = 1;
            for (var t = 0; t < 3; t++) m.Step(new TickInput());
            Assert.Equal(was - 25, me.Ratings.Shooting, 3);
            Place(me, him.Position - new Vec2(0, 3), Math.PI / 2);
            (him.DownTicks, him.StumbleTicks, him.Velocity) = (0, 0, Vec2.Zero);
            Hit(me, him);
            Assert.True(me.Feats.Foe == 0, $"{me.Feats.Foe} {him.DownTicks} {me.Hits} {me.Position} {him.Position} {m.Phase} {me.DownTicks}");
            Assert.Equal(was, me.Ratings.Shooting, 3);
        }

        [Fact]
        public void HisShadowGoesNowhere()
        {
            double Went(bool near, params string[] skills)
            {
                var (m, me, _) = With(skills);
                var him = me.Has![Skill.TheShadow] > 0 ? m.Chosen(me, Skill.TheShadow)! : m.Players.Where(p => p.Side == Side.Away && !p.IsGoalie && p.Setup.Pos != "D").OrderByDescending(p => p.Setup.Overall).First();
                Assert.Equal(Side.Away, him.Side);
                him.OnIce = true;
                Place(him, new Vec2(-20, 0));
                for (var t = 0; t < 200; t++)
                {
                    Place(me, him.Position + new Vec2(0, near ? 2 : 14));
                    var i = new TickInput();
                    i.SetIntent(him.Index, SkaterIntent.Skate(new Vec2(1, 0), 1));
                    m.Step(i);
                }
                return him.Position.X + 20;
            }
            Assert.True(Went(true, "the-shadow") < 0.93 * Went(true), $"{Went(true)} -> {Went(true, "the-shadow")}");
            Assert.Equal(Went(false), Went(false, "the-shadow"), 3);
            // Or the one he picked.
            var (match, he, _) = With("the-shadow");
            he.Setup.Skills!["the-shadow"] = 2 + match.Players.Count - 1;
            Assert.Same(match.Players[^1], new Sim.Match(match.Setup).Chosen(new Sim.Match(match.Setup).Players[he.Index], Skill.TheShadow) is { } p ? match.Players[p.Index] : null);
        }

        [Fact]
        public void HeRestsOutThereAndNotOnTheBench()
        {
            var (m, me, _) = With("rest-on-the-ice");
            me.Energy = 50;
            Place(me, new Vec2(0, 5));
            for (var t = 0; t < 60; t++) m.Step(new TickInput());
            Assert.InRange(me.Energy, 51.2, 52);
            me.OnIce = false;
            var had = me.Energy;
            for (var t = 0; t < 120; t++) m.Step(new TickInput());
            Assert.Equal(had, me.Energy, 6);
        }

        [Fact]
        public void HePicksUpSpeedWhenTheyLoseIt()
        {
            var (m, me, him) = With("strike-back", "highlight-reel");
            var mate = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me);
            Place(him, new Vec2(0, 0));
            Give(m, him);
            Place(me, him.Blade + new Vec2(1.2, 0), Math.PI);
            m.Puck.Carrier = -1;
            m.Puck.LastTouch = him.Index;
            m.Puck.ReleasedBy = him.Index;
            m.Puck.ReleaseTicks = 60;
            m.Puck.Position = new Vec3(me.Blade, 0);
            for (var t = 0; t < 10 && m.Puck.Carrier != me.Index; t++) m.Step(new TickInput());
            m.Step(new TickInput());
            Assert.Equal(me.Index, m.Puck.Carrier);
            Assert.True(mate.Pace > 1.05 && him.Pace == 1);
            // He beats a man, and then he loses it: they're the ones who go.
            me.Feats.Beaten = 1;
            m.Puck.Carrier = -1;
            m.Puck.LastTouch = m.Puck.ReleasedBy = me.Index;
            m.Puck.ReleaseTicks = 60;
            Place(him, new Vec2(5, 5));
            m.Puck.Position = new Vec3(him.Blade, 0);
            for (var t = 0; t < 10 && m.Puck.Carrier != him.Index; t++) m.Step(new TickInput());
            m.Step(new TickInput());
            Assert.True(him.Pace > 1.05, $"{him.Pace}");
        }

        [Fact]
        public void AMissedPokeLeavesHimFlatFootedAndDownIsHalfAsLong()
        {
            var flat = 0;
            for (var k = 0; k < 20; k++)
            {
                var id = "";
                var m = Ready(s => (s.Seed, OnIce(s, Side.Home, "C").Skills, id) = ((uint)k, Skills("pull-through"), OnIce(s, Side.Home, "C").Id));
                var (me, him) = (m.Players[m.IndexOf(id)], Skater(m, Side.Away));
                Place(me, Vec2.Zero);
                Give(m, me);
                Place(him, me.Blade + new Vec2(him.Reach + 0.3, 0), Math.PI);
                for (var t = 0; t < 30; t++)
                {
                    var i = new TickInput();
                    i.SetIntent(him.Index, SkaterIntent.Idle.WithAction(ActionKind.PokeCheck, new Vec2(-1, 0)));
                    m.Step(i);
                }
                if (m.Puck.Carrier == me.Index && him.StumbleTicks > 15) flat++;

            }
            Assert.True(flat > 5, $"{flat}");
            var (match, he, _) = With("bounce-up");
            he.DownTicks = 100;
            for (var t = 0; t < 52; t++) match.Step(new TickInput());
            Assert.Equal(0, he.DownTicks);
            Assert.True(he.Feats.Start > 0);
        }

        [Fact]
        public void OffTheBoardsItComesBackToHim()
        {
            double Missed(params string[] skills)
            {
                var (m, me, _) = With(skills);
                Place(me, new Vec2(-5, 9));
                me.Velocity = new Vec2(6, 0);
                m.Puck.Position = new Vec3(-3, 11, 0);
                m.Puck.Velocity = new Vec3(12, 14, 0);
                (m.Puck.LastTouch, m.Puck.ReleasedBy, m.Puck.ReleaseTicks) = (me.Index, me.Index, 30);
                for (var t = 0; t < 120; t++)
                {
                    var i = new TickInput();
                    i.SetIntent(me.Index, SkaterIntent.Skate(new Vec2(1, 0), 0.8));
                    m.Step(i);
                    if (m.Puck.Carrier == me.Index) return 0;
                }
                return Vec2.Distance(m.Puck.Position.XY, me.Blade);
            }
            Assert.True(Missed() > 1, $"{Missed()}");
            Assert.Equal(0, Missed("off-the-wall"));
        }

        [Fact]
        public void TheGoalieDropsForAHeldWindupOncAPeriod()
        {
            var (m, me, _) = With("the-freeze");
            Place(me, new Vec2(RinkGeometry.GoalLineX - 6, 0));
            Give(m, me);
            var g = m.Players[m.Away.Goalie];
            var down = 0;
            for (var k = 0; k < 6; k++)
            {
                for (var t = 0; t < 60; t++)
                {
                    m.Step(new TickInput());
                    (me.Drawback, me.DrawbackGrace, me.Velocity) = (t < 40 ? 60 : 0, 0, Vec2.Zero);
                }
                if (k == 0) Assert.Equal(1, me.Feats.FrozeIn);
                if (g.Keeper.Guess == 1) down++;
            }
            Assert.True(down < 6);
        }

        [Fact]
        public void HeCantCutBackAndAnOldFriendKnowsHim()
        {
            var (m, me, him) = With("steer-him");
            Place(him, new Vec2(0, 8));
            Give(m, him);
            Place(me, new Vec2(-3, 5));
            Assert.True(m.KeptOutside(him));
            Place(me, new Vec2(-3, 11));
            Assert.False(m.KeptOutside(him));
        }

        [Fact]
        public void RattledHeGetsRidOfItAndTheManWhoGaveItGetsItBack()
        {
            var (m, me, him) = With("rattle", "give-and-go", "hot-hand");
            Place(him, new Vec2(0, 5));
            Give(m, him);
            Place(me, new Vec2(-5, 5));
            Assert.Equal(0, m.Nervy(him));
            (me.Feats.Rattled, me.Feats.RattledIn) = (1ul << him.Index, 1);
            Assert.Equal(1, m.Nervy(him));
            // A pass of his, and he wants it back.
            var mate = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me && p.Setup.Pos != "D");
            Place(me, new Vec2(-14, 0));
            Place(mate, new Vec2(-5, 0), Math.PI);
            Place(him, new Vec2(0, -11));
            Give(m, me);
            var ai = new TeamAI(m, Side.Home);
            ai.SetHuman(Side.Home, me.Index);
            var passed = false;
            for (var t = 0; t < 300 && !(passed && m.Puck.Carrier == me.Index); t++)
            {
                var i = new TickInput();
                ai.Produce(m, i);
                i.SetIntent(me.Index, passed ? SkaterIntent.Skate(Vec2.Zero, 0, IntentButtons.CallForPuck) : SkaterIntent.Idle.WithAction(ActionKind.ForehandPass, (mate.Blade - me.Blade).Normalized() * 0.5));
                m.Step(i);
                if (m.Puck.Carrier == mate.Index)
                {
                    if (!passed) Assert.Same(me, m.WantsItBack(mate));
                    passed = true;
                }
            }
            Assert.True(passed && m.Puck.Carrier == me.Index, $"{passed} {m.Puck.Carrier} me {me.Index} mate {mate.Index}");
        }

        [Fact]
        public void NobodyRunsAtTheManHeLooksAfter()
        {
            var (m, me, _) = With("nobody-touches-him");
            var his = m.Chosen(me, Skill.NobodyTouchesHim)!;
            Assert.Equal(me.Side, his.Side);
            Assert.True(m.HitShare(his) < 0.1);
            Assert.Equal(1, m.HitShare(me));
            var (n, he, _) = With("public-enemy");
            Assert.Equal(2, n.HitShare(he));
        }
    }
}
