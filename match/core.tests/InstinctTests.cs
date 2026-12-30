using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>
    /// Killer instinct (0.53.0, from the owner watching the computer play itself: "any time they have a lane to the net or an opportunity
    /// for a shot they just stop and make a stupid pass"): the shot if there is one, then the lane, then a better chance, and only then
    /// back with it. And how quick they are about it goes by the level. Whole games of it: match-harness attack.
    /// </summary>
    public class InstinctTests
    {
        private const double GL = RinkGeometry.GoalLineX;
        private const int Tries = 12;

        private static Vec2 V(double x, double y) => new Vec2(x, y);

        private static void Moving(PlayerState p, Vec2 at, Vec2 velocity)
        {
            Place(p, at, velocity.Length > 0.1 ? velocity.Angle : 0);
            p.Velocity = velocity;
        }

        private static PlayerState[] Men(Sim.Match m, Side side) => m.OnIce(side).Where(p => !p.IsGoalie).ToArray();

        /// <summary>Everybody where he's put, in the home side's attacking end (toward +x), onside, with the puck on the first of ours.</summary>
        private static (Sim.Match M, TeamAI Ai, PlayerState[] Ours, PlayerState[] Theirs) Start(int k, (Vec2 At, Vec2 V)[] ours, (Vec2 At, Vec2 V)[] theirs, string? level = null)
        {
            var m = Ready(s =>
            {
                s.Seed = (uint)(700 + k);
                if (level == null) return;
                // Both sides at a level: as if there were a person on each.
                s.Difficulty = level;
                s.People = new List<Person> { new Person { Side = "home" }, new Person { Side = "away" } };
            }, new MatchOptions { NoShiftChanges = true });
            var (home, away) = (Men(m, Side.Home), Men(m, Side.Away));
            void Set() { for (var i = 0; i < 5; i++) { Moving(home[i], ours[i].At, ours[i].V); Moving(away[i], theirs[i].At, theirs[i].V); } }
            Set();
            foreach (var p in home.Skip(1)) Place(p, V(-10, p.Index % 5 * 3 - 6));
            Give(m, home[0]);
            m.Step(new TickInput());
            Set();
            Give(m, home[0]);
            return (m, new TeamAI(m.Players.Count, (uint)k), home, away);
        }

        private static void Run(Sim.Match m, TeamAI ai, double seconds, Func<bool> until)
        {
            var input = new TickInput();
            for (var t = 0; t < seconds * CoreInfo.TickRate && m.Phase == MatchPhase.Play; t++)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
                if (until()) return;
            }
        }

        private static readonly (Vec2, Vec2)[] Wide = { (V(12, 11), V(0, 0)), (V(12, -11), V(0, 0)), (V(10, 6), V(0, 0)), (V(26, 11), V(0, 0)), (V(26, -11), V(0, 0)) };

        [Fact]
        public void AManWithAShotFromTheSlotTakesIt()
        {
            int shots = 0, back = 0;
            for (var k = 0; k < Tries; k++)
            {
                var (m, ai, ours, _) = Start(k, new[] { (V(GL - 8, 1 - 0.2 * k), V(2, 0)), (V(10, 6), V(0, 0)), (V(10, -6), V(0, 0)), (V(GL - 9, 9), V(0, 0)), (V(GL - 4, -8), V(0, 0)) }, Wide);
                Run(m, ai, 2.5, () => m.Home.ShotAttempts > 0 || m.Puck.Carrier != ours[0].Index && m.Puck.Carrier >= 0);
                if (m.Home.ShotAttempts > 0) shots++;
                else if (ai.LastPass.From == ours[0].Index && m.Players[ai.LastPass.To].Position.X < ours[0].Position.X - 3) back++;
            }
            Assert.True(shots >= Tries - 2, $"{shots} of {Tries} shot it");
            Assert.True(back == 0, $"{back} passed it back out");
        }

        [Fact]
        public void AManWithALaneSkatesItToTheNet()
        {
            int went = 0, stopped = 0;
            for (var k = 0; k < Tries; k++)
            {
                // Just over the line and moving, a defender out wide on each side of him, and a man open behind him at the point.
                var (m, ai, ours, _) = Start(k, new[] { (V(9.5, 3 - 0.5 * k), V(5, 0)), (V(8.8, -8), V(0, 0)), (V(8.8, 9), V(0, 0)), (V(8.8, -4), V(0, 0)), (V(8.8, 12), V(0, 0)) },
                    new[] { (V(15, 10), V(0, 0)), (V(15, -10.5), V(0, 0)), (V(5, 0), V(4, 0)), (V(25, 11), V(0, 0)), (V(4, 6), V(4, 0)) });
                var c = ours[0];
                var (nearest, slowest) = (99.0, 99.0);
                Run(m, ai, 4, () =>
                {
                    if (m.Puck.Carrier == c.Index)
                    {
                        nearest = Math.Min(nearest, Vec2.Distance(c.Position, V(GL, 0)));
                        if (nearest > 10) slowest = Math.Min(slowest, c.Velocity.Length);
                    }
                    return m.Home.ShotAttempts > 0 || m.Puck.Carrier >= 0 && m.Puck.Carrier != c.Index;
                });
                if (nearest < 11 && m.Home.ShotAttempts > 0) went++;
                if (slowest < 3) stopped++;
            }
            Assert.True(went >= 0.75 * Tries, $"{went} of {Tries} took it to the net and shot");
            Assert.True(stopped <= 1, $"{stopped} of {Tries} pulled up on the way");
        }

        [Fact]
        public void ALaneIsOneNobodyCanGetInto()
        {
            var (m, _, ours, theirs) = Start(1, new[] { (V(14, 0), V(0, 0)), (V(10, 6), V(0, 0)), (V(10, -6), V(0, 0)), (V(10, 9), V(0, 0)), (V(10, -9), V(0, 0)) }, Wide);
            var c = ours[0];
            Assert.True(Decisions.LaneIn(m, c, c.Position).Open > 0.9);
            var far = Decisions.LaneIn(m, c, V(9, 0)).Worth;
            Assert.True(Decisions.LaneIn(m, c, V(18, 0)).Worth > far && far > 0, "the nearer the better");
            // A man standing in it, and then all three ways shut.
            Place(theirs[0], V(19, 0));
            Assert.Equal(0, Decisions.WayTo(m, Side.Home, V(14, 0), V(GL - 3.5, 0)));
            Place(theirs[1], V(19, 2.5)); Place(theirs[2], V(19, -2.5));
            Assert.True(Decisions.LaneIn(m, c, c.Position).Open < Decisions.LaneOpen);
            // One beside him isn't in it.
            foreach (var q in theirs) Place(q, V(12, 11));
            Place(theirs[0], V(13.8, 1.5));
            Assert.True(Decisions.LaneIn(m, c, c.Position).Open > 0.9);
        }

        [Fact]
        public void ATeammatesShotIsMeasuredLikeHisOwn()
        {
            // The same spot is worth less with somebody in the way, or on him, whoever is in it.
            var (m, _, ours, theirs) = Start(2, new[] { (V(14, 0), V(0, 0)), (V(10, 6), V(0, 0)), (V(10, -6), V(0, 0)), (V(10, 9), V(0, 0)), (V(10, -9), V(0, 0)) }, Wide);
            var at = V(GL - 7, 0);
            var open = Decisions.ShotFrom(m, ours[1], at);
            Place(theirs[0], V(GL - 5, 0));
            var blocked = Decisions.ShotFrom(m, ours[1], at);
            Place(theirs[0], V(GL - 7.5, 1.2));
            var covered = Decisions.ShotFrom(m, ours[1], at);
            Assert.True(blocked < 0.5 * open && covered < 0.9 * open, $"open {open:0.000}, blocked {blocked:0.000}, covered {covered:0.000}");
        }

        [Fact]
        public void NobodyIsMadeToPassItBack()
        {
            // Covered in the corner of their zone, going nowhere: keeping it is always one of his choices.
            var looks = 0;
            for (var k = 0; k < 4; k++)
            {
                var (m, ai, ours, _) = Start(k, new[] { (V(GL - 6, 9), V(0, 0)), (V(10, 6), V(0, 0)), (V(10, -6), V(0, 0)), (V(GL - 9, 0), V(0, 0)), (V(GL - 3, -4), V(0, 0)) },
                    new[] { (V(GL - 6.5, 7.8), V(0, 0)), (V(12, -11), V(0, 0)), (V(10, 4), V(0, 0)), (V(GL - 3, -2), V(0, 0)), (V(GL - 8, 0), V(0, 0)) });
                ai.Decided = (p, options, _) =>
                {
                    if (p != ours[0]) return;
                    looks++;
                    Assert.Contains(options, o => o.Label == "carry");
                };
                Run(m, ai, 2.5, () => m.Puck.Carrier >= 0 && m.Puck.Carrier != ours[0].Index);
            }
            Assert.True(looks > 10, $"{looks} looks");
        }

        [Fact]
        public void SomebodyGoesToTheNetAndMoreWhenItsShot()
        {
            int there = 0, two = 0;
            for (var k = 0; k < Tries; k++)
            {
                // Up at the point with a defenceman, everybody else in the high half of the zone.
                var (m, ai, _, _) = Start(k, new[] { (V(10, 7), V(0, 0)), (V(12, -6), V(2, 0)), (V(12, 3), V(2, 0)), (V(13, -2), V(2, 0)), (V(9.5, -4), V(0, 0)) }, Wide);
                int most = 0;
                Run(m, ai, 4, () =>
                {
                    most = Math.Max(most, Men(m, Side.Home).Count(p => p.Index != m.Puck.Carrier && Vec2.Distance(p.Position, V(GL, 0)) < 8));
                    return false;
                });
                if (most > 0) there++;
                if (most > 1) two++;
            }
            Assert.True(there >= 0.75 * Tries, $"somebody at the net {there} of {Tries} times");
            Assert.True(two >= 0.25 * Tries, $"two of them {two} times");
        }

        [Fact]
        public void TheBetterTheLevelTheQuickerTheyAre()
        {
            for (var i = 1; i < Difficulty.All.Length; i++)
            {
                var (easier, harder) = (Difficulty.All[i - 1], Difficulty.All[i]);
                Assert.True(harder.Snap < easier.Snap && harder.Reaction < easier.Reaction && harder.Rethink < easier.Rethink && harder.Zip > easier.Zip, harder.Name);
            }
            Assert.True(Difficulty.Rookie.Nose < 0.5 && Difficulty.Pro.Nose == 1, "a rookie doesn't smell blood");
            // A man who has just been given it: how long until he has made up his mind.
            double Wait(string level)
            {
                var sum = 0.0;
                for (var k = 0; k < Tries; k++)
                {
                    var (m, ai, ours, _) = Start(k, new[] { (V(GL - 7, 1), V(1, 0)), (V(10, 6), V(0, 0)), (V(10, -6), V(0, 0)), (V(10, 9), V(0, 0)), (V(10, -9), V(0, 0)) }, Wide, level);
                    var ticks = 0;
                    var decided = false;
                    ai.Decided = (p, _, _) => decided |= p.Index == ours[0].Index;
                    Run(m, ai, 4, () => { ticks++; return decided; });
                    sum += ticks / (double)CoreInfo.TickRate;
                }
                return sum / Tries;
            }
            var (rookie, star) = (Wait("rookie"), Wait("superstar"));
            Assert.True(star < 0.7 * rookie, $"superstar {star:0.00} s, rookie {rookie:0.00} s");
        }
    }
}
