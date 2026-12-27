using System;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>The systems a team chooses: everybody has a place and a job, and what's drawn is what's played.</summary>
    public class SystemsTests
    {
        [Theory]
        [InlineData("forecheck", "aggressive")]
        [InlineData("forecheck", "balanced")]
        [InlineData("forecheck", "trap")]
        [InlineData("offense", "cycle")]
        [InlineData("offense", "crash")]
        [InlineData("offense", "perimeter")]
        [InlineData("offense", "rush")]
        [InlineData("pp", "umbrella")]
        [InlineData("pp", "1-3-1")]
        [InlineData("pp", "overload")]
        [InlineData("pk", "box")]
        [InlineData("pk", "diamond")]
        [InlineData("pk", "aggressive")]
        public void EveryBoardHasEverybodyOnItWithAJob(string group, string option)
        {
            foreach (var phase in SystemsBook.Show(group, option))
            foreach (var board in phase.Boards)
            {
                var at = $"{option}, {phase.Name}, {board.Puck}";
                Assert.Equal(group == "pk" ? 4 : 5, board.Men.Count);
                Assert.True(board.Men.Select(m => m.Tag).Distinct().Count() == board.Men.Count, at + ": two men with one name");
                foreach (var m in board.Men)
                {
                    Assert.True(m.Job.Length > 10, $"{at}: {m.Tag} has no job");
                    Assert.True(m.At.X > phase.From - 1 && m.At.X < phase.To, $"{at}: {m.Tag} is off the picture");
                    foreach (var o in board.Men) Assert.True(o == m || Vec2.Distance(o.At, m.At) > 1.2, $"{at}: {m.Tag} and {o.Tag} on top of each other");
                }
            }
        }

        [Fact]
        public void SomebodyIsAlwaysWellBehindThePuck()
        {
            var f = new AttackFrame(1);
            foreach (var offense in new[] { "cycle", "crash", "perimeter", "rush" })
                for (var u = -7.0; u <= 7; u += 1)
                for (var v = -10.0; v <= 10; v += 5)
                {
                    var last = SystemsBook.Spot(Role.Cover, Situation.Regroup, new Tactics { Offense = offense }, f, new Vec2(u, v), v < 0 ? -1 : 1)!.Value;
                    Assert.True(last.X < u - 10 && Math.Abs(last.Y) < 5, $"{offense}, puck {u} {v}: the last man is at {last}");
                }
        }

        [Fact]
        public void ADefencemanWhoGoesDownTheWallIsCoveredFor()
        {
            var men = SystemsBook.Show("forecheck", "aggressive")[0].Boards.Single(b => b.Puck == "Up the wall").Men;
            Assert.True(men.Single(m => m.Tag == "D1").At.X > RinkGeometry.BlueLineX + 5);
            Assert.True(men.Single(m => m.Tag == "F3").At.X < RinkGeometry.BlueLineX + 2.5);
        }

        [Fact]
        public void TheOtherSideIsTheSamePageTurnedOver()
        {
            var f = new AttackFrame(1);
            foreach (var r in new[] { Role.Contain, Role.High, Role.StrongD, Role.WeakD })
            {
                var (a, b) = (SystemsBook.Spot(r, Situation.Forecheck, new Tactics(), f, new Vec2(24, 9), 1)!.Value, SystemsBook.Spot(r, Situation.Forecheck, new Tactics(), f, new Vec2(24, -9), -1)!.Value);
                Assert.Equal(a.X, b.X, 6);
                Assert.Equal(a.Y, -b.Y, 6);
            }
        }
    }
}
