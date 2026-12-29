using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using Xunit;

namespace HockeyGM.Match.Tests
{
    public class InjuryTests
    {
        /// <summary>Played by the AI, with something to look at each tick.</summary>
        private static Sim.Match Played(double rate, Action<Sim.Match>? each = null)
        {
            var setup = Fixtures.Setup("game-243");
            setup.ControlledSide = null;
            setup.Rules.PeriodSeconds = 600;
            (setup.Rules.Sliders.InjuryRate, setup.Rules.Sliders.InjuryLength) = (rate, 2);
            var m = new Sim.Match(setup);
            var ai = new TeamAI(m);
            while (!m.IsOver)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                each?.Invoke(m);
            }
            return m;
        }

        [Fact]
        public void WhoeverIsHurtGoesOffAndStaysOff()
        {
            var on = new int[64];
            var longest = 0;
            byte[]? kept = null;
            var m = Played(25, m =>
            {
                foreach (var e in m.InjuryEvents)
                {
                    var p = m.Players[m.IndexOf(e.PlayerId)];
                    if (m.Phase == MatchPhase.Play && p.OnIce && p.DownTicks == 0 && !p.IsGoalie) longest = Math.Max(longest, ++on[p.Index]);
                }
                if (kept != null || m.InjuryEvents.Count < 2) return;
                using var to = new MemoryStream();
                m.WriteSnapshot(new BinaryWriter(to));
                kept = to.ToArray();
            });
            Assert.InRange(m.InjuryEvents.Count, 3, 12);
            Assert.InRange(longest, 1, 15 * CoreInfo.TickRate); // (time to skate to the bench; a goalie plays to the whistle)
            foreach (var t in new[] { m.Home, m.Away })
            {
                Assert.True(t.Players.Count(i => !m.Players[i].IsGoalie && !t.IsHurt(i)) >= Sim.Match.FewestHealthy);
                Assert.DoesNotContain(t.Players, i => t.IsHurt(i) && m.Players[i].OnIce);
            }
            var box = ResultBuilder.Build(m).Box;
            Assert.Equal(m.InjuryEvents.Select(e => e.PlayerId), box.Injuries.Select(e => e.PlayerId).Distinct());
            foreach (var e in box.Injuries)
            {
                var kind = Sim.Match.InjuryKinds.Single(k => k.Severity == e.Severity);
                Assert.InRange(e.Days, 2 * kind.Least, 2 * kind.Most);
                Assert.Contains(e.Type, kind.Types);
            }
            Assert.Equal(box.Injuries.Count, m.Events.Count(e => e.Type == "injury"));

            // Going back to when two were, only they are.
            m.ReadSnapshot(new BinaryReader(new MemoryStream(kept!)));
            Assert.Equal(2, m.InjuryEvents.Count);
            Assert.Equal(m.InjuryEvents.Select(e => m.IndexOf(e.PlayerId)).OrderBy(i => i), m.Players.Select(p => p.Index).Where(i => m.Home.IsHurt(i) || m.Away.IsHurt(i)));
        }

        /// <summary>With men hurt from the start on the first line and the first pair, the lines still take their turns, and somebody plays where they did.</summary>
        [Fact]
        public void TheLinesStillChange()
        {
            var setup = Fixtures.Setup("game-243");
            setup.ControlledSide = null;
            setup.Rules.Sliders.InjuryRate = 0;
            var lines = setup.Home.Lines;
            var box = new BoxScore
            {
                Home = new TeamGameLine { PeriodGoals = { 0, 0, 0 } }, Away = new TeamGameLine { PeriodGoals = { 0, 0, 0 } },
                Rosters = new Rosters { Home = setup.Home.Players.Select(p => p.Id).ToList(), Away = setup.Away.Players.Select(p => p.Id).ToList() },
            };
            setup.Start = new GameStart { Period = 1, Clock = 0, Box = box, Home = new SideStart { Out = { lines.Forwards[0][1], lines.Defense[0][0] } }, Away = new SideStart() };
            var m = new Sim.Match(setup);
            Assert.Contains(m.TargetUnit(m.Home), i => m.Home.SlotOf(m.Players[i]) == LineSlot.C);
            var ai = new TeamAI(m);
            var (longest, now, unit) = (0, 0, -1);
            while (m.Period == 1 && !m.IsOver)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                now = m.Home.ForwardUnit == unit ? now + (m.Phase == MatchPhase.Play ? 1 : 0) : 0;
                unit = m.Home.ForwardUnit;
                longest = Math.Max(longest, now);
            }
            Assert.InRange(longest, 1, 330 * CoreInfo.TickRate); // (penalties stop the lines' clocks: the longest of a whole game is 230 s on average)
            foreach (var (time, share) in new[] { (m.Home.ForwardTime, 0.45), (m.Home.DefenceTime, 0.55) })
                Assert.All(time, t => Assert.InRange(t / (double)time.Sum(), 0.08, share));
        }

        /// <summary>A goalie who is hurt plays to the whistle and the backup finishes; one with five against him doesn't come out for the last period.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheBackupTakesOver(bool hurt)
        {
            var setup = Fixtures.Setup("game-243");
            setup.ControlledSide = null;
            (setup.Rules.Sliders.InjuryRate, setup.Rules.PeriodSeconds) = (0, 300);
            var m = new Sim.Match(setup);
            var ai = new TeamAI(m);
            var (first, seen) = (m.Home.Goalie, 0);
            byte[]? kept = null;
            while (!m.IsOver)
            {
                if (hurt && m.Tick == 600) m.Home.SetHurt(first);
                if (!hurt && m.Period == 1 && m.Tick == 600) m.Players[first].GoalsAgainst = m.Players[first].ShotsAgainst = 5;
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                Assert.True(m.Players.Count(p => p.IsGoalie && p.OnIce && p.Side == Side.Home) <= 1);
                if (m.Home.Goalie == first) continue;
                if (seen++ == 0) Assert.Equal(hurt ? 1 : 3, m.Period);
                Assert.False(m.Players[first].OnIce);
                if (seen != 100) continue;
                using var to = new MemoryStream();
                m.WriteSnapshot(new BinaryWriter(to));
                kept = to.ToArray();
            }
            Assert.True(seen > 0);
            var change = Assert.Single(m.Events, e => e.Type == "goalie-change" && e.Side == "home");
            Assert.Equal((m.Players[first].Id, m.Players[m.Home.Goalie].Id), (change.Player, change.Other));
            var goalies = ResultBuilder.Build(m).Box.Goalies;
            Assert.Equal(2, goalies.Keys.Count(id => setup.Home.Players.Any(p => p.Id == id)));
            Assert.Equal(2, goalies.Values.Count(g => g.Decision != null));
            m.ReadSnapshot(new BinaryReader(new MemoryStream(kept!)));
            Assert.NotEqual(first, m.Home.Goalie);
        }

        [Fact]
        public void NobodyIsWithTheSliderAtNothing() => Assert.Empty(Played(0).InjuryEvents);
    }
}
