using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage S11: any number of people in one match, on either side.</summary>
    public class PeopleTests
    {
        private static readonly string[] Slots = { "LW", "C", "RW", "LD", "RD" };

        private static List<Person> Some(int home, int away, bool keep) =>
            Enumerable.Range(0, home + away).Select(i => new Person
            {
                Side = i < home ? "home" : "away",
                Name = "P" + i,
                Position = keep ? Slots[i < home ? i : i - home] : null,
            }).ToList();

        private static MatchSetup Setup(List<Person>? people, int seconds = 180)
        {
            var s = Fixtures.Setup("game-243");
            s.Rules.PeriodSeconds = seconds;
            s.People = people;
            return s;
        }

        [Theory]
        [InlineData(1, 1, false)]
        [InlineData(2, 0, false)]
        [InlineData(2, 2, false)]
        [InlineData(5, 5, false)]
        [InlineData(2, 2, true)]
        [InlineData(5, 5, true)]
        public void NobodySharesASkater(int home, int away, bool keep)
        {
            var setup = Setup(Some(home, away, keep));
            var m = new Sim.Match(setup);
            var people = new ScriptedPeople(new TeamAI(m), setup.People!, setup.Seed);
            var had = new int[home + away];
            var play = 0;
            while (!m.IsOver)
            {
                Assert.True(m.Tick < MatchRunner.MaxTicks);
                var input = new TickInput();
                people.Produce(m, input);
                var full = m.Phase == MatchPhase.Play && m.SkatersFor(Side.Home) == 5 && m.SkatersFor(Side.Away) == 5;
                var men = Enumerable.Range(0, people.People.Count).Select(i => people.People[i].Controlled).ToArray();
                Assert.Equal(men.Count(c => c >= 0), men.Where(c => c >= 0).Distinct().Count());
                for (var i = 0; i < men.Length; i++)
                {
                    if (men[i] < 0) continue;
                    var p = m.Players[men[i]];
                    Assert.Equal(i < home ? Side.Home : Side.Away, p.Side);
                    Assert.True(!p.IsGoalie || m.Puck.Carrier == p.Index); // his goalie only while he has the puck
                    if (keep) Assert.Equal(Slots[i < home ? i : i - home], m.Team(p.Side).SlotOf(p).ToString());
                    if (full) had[i]++;
                }
                if (full) play++;
                m.Step(input);
            }
            // Everyone has somebody to play nearly all the time at full strength (less at five a side: changes). Penalties can take half of a game this short.
            foreach (var h in had) Assert.True(h > play * 0.45, $"{h} of {play} ticks");
        }

        [Fact]
        public void OnePersonPlaysAsHeDidOnHisOwn()
        {
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                var setup = Setup(null);
                setup.ControlledSide = side == Side.Home ? "home" : "away";
                setup.Difficulty = "allstar";
                var alone = MatchRunner.Play(setup, new IInputSource[] { new ScriptedPerson(new TeamAI(setup), side, setup.Seed) });
                var listed = MatchRunner.Play(setup, new IInputSource[] { new ScriptedPeople(new TeamAI(setup), PeopleControl.In(setup), setup.Seed) });
                Assert.Equal(alone.FinalHash, listed.FinalHash);
                Assert.Equal(ContractJson.Write(alone.Result), ContractJson.Write(listed.Result));
                Assert.DoesNotContain("\"people\"", ContractJson.Write(alone.Result));
            }
        }

        [Fact]
        public void AGameWithSeveralPeopleReplaysAndSaysWhoPlayed()
        {
            var setup = Setup(Some(2, 2, false));
            setup.People![1].Position = "C";
            setup = ContractJson.ReadSetup(ContractJson.Write(setup));
            using var ms = new MemoryStream();
            var played = MatchRunner.Play(setup, new IInputSource[] { new ScriptedPeople(new TeamAI(setup), PeopleControl.In(setup), setup.Seed) }, ms);
            ms.Position = 0;
            Assert.Equal(played.FinalHash, MatchRunner.Replay(ms).FinalHash);
            var result = ContractJson.ReadResult(ContractJson.Write(played.Result));
            Assert.Equal(new[] { "home P0 ", "home P1 C", "away P2 ", "away P3 " }, result.People!.Select(p => $"{p.Side} {p.Name} {p.Position}"));
        }

        [Fact]
        public void BothSidesPlayTheSetupsLevelWithPeopleOnBoth()
        {
            var s = Setup(Some(1, 1, false));
            s.Difficulty = "superstar";
            Assert.Same(Difficulty.Superstar, Difficulty.For(s, Side.Home));
            Assert.Same(Difficulty.Superstar, Difficulty.For(s, Side.Away));
            s.People = Some(2, 0, false);
            s.ControlledSide = "home";
            Assert.Same(Difficulty.Pro, Difficulty.For(s, Side.Home));
            Assert.Same(Difficulty.Superstar, Difficulty.For(s, Side.Away));
        }

        /// <summary>A pass from one person to the man another has: it's the other's to take, and the passer stays with his own.</summary>
        [Fact]
        public void APassToAnotherPersonGoesToHim()
        {
            var arrived = 0;
            for (uint seed = 0; seed < 10; seed++)
            {
                var m = Ready(s => s.Seed += seed);
                var p = Skater(m, Side.Home);
                var sign = m.AttackSign(Side.Home);
                Place(p, new Vec2(0, -4), sign > 0 ? 0 : Math.PI);
                Give(m, p);
                var mate = Skater(m, Side.Home, 1);
                foreach (var o in m.Players.Where(q => q.OnIce && !q.IsGoalie && q != p && q != mate)) Place(o, new Vec2(-20 * sign, o.Index % 9 - 4));
                Place(mate, new Vec2(2 * sign, 5));
                var people = new PeopleControl(new TeamAI(m), Some(2, 0, false));
                // The first has the carrier. The second is nearest the puck of the rest: the mate.
                var left = false;
                for (var t = 0; t < 90 && m.Phase == MatchPhase.Play; t++)
                {
                    people[0].Choose(m, false);
                    people[1].Choose(m, false);
                    Assert.Equal(p.Index, people[0].Controlled);
                    Assert.Equal(mate.Index, people[1].Controlled);
                    Assert.False(people[0].Receiving);
                    var input = new TickInput();
                    people.Produce(m, new[] { new PadState { AimAt = mate.Position, Pass = t is > 2 and < 6 }, default }, input);
                    m.Step(input);
                    left |= m.Puck.Carrier < 0;
                    if (m.Puck.Carrier != mate.Index) continue;
                    arrived++;
                    break;
                }
                Assert.True(left);
            }
            Assert.True(arrived >= 8, $"{arrived} of 10");
        }

        [Fact]
        public void OnlyOneTakesTheDraw()
        {
            var setup = Setup(Some(3, 0, false));
            var m = new Sim.Match(setup);
            var people = new ScriptedPeople(new TeamAI(m), setup.People!, setup.Seed);
            var draws = 0;
            while (!m.IsOver)
            {
                var input = new TickInput();
                people.Produce(m, input);
                if (m.Phase == MatchPhase.Faceoff)
                {
                    draws++;
                    Assert.Equal(1, Enumerable.Range(0, 3).Count(i => people.People[i].Controlled == m.DrawMan(Side.Home).Index));
                }
                m.Step(input);
            }
            Assert.True(draws > 0);
        }
    }
}
