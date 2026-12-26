using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>A game taken up part of the way through, from a simcast.</summary>
    public class StartTests
    {
        /// <summary>The third period with two and a half minutes left: 3-2, the away side a man short, and one of the home centres hurt.</summary>
        private static MatchSetup UnderWay(out string scorer, out string boxed, out string hurt)
        {
            var setup = Fixtures.Setup("game-243");
            setup.ControlledSide = null;
            setup.Rules.PeriodSeconds = 1200;
            var (h, a) = (setup.Home, setup.Away);
            (scorer, boxed, hurt) = (h.Lines.Forwards[0][0], a.Lines.Defense[0][0], h.Lines.Forwards[0][1]);
            var box = new BoxScore
            {
                Home = new TeamGameLine { Goals = 3, Shots = 30, Attempts = 55, Hits = 1, Pim = 2, PpGoals = 1, PpOpps = 3, Fow = 30, PeriodGoals = new List<int> { 2, 1, 0 } },
                Away = new TeamGameLine { Goals = 2, Shots = 22, Attempts = 41, Pim = 8, PpOpps = 1, Fow = 25, PeriodGoals = new List<int> { 0, 1, 1 } },
                Rosters = new Rosters { Home = h.Players.Select(p => p.Id).ToList(), Away = a.Players.Select(p => p.Id).ToList() },
            };
            var other = a.Lines.Forwards[1][2];
            foreach (var (team, by, n) in new[] { (h, scorer, 3), (a, other, 2) })
                for (var i = 0; i < n; i++) box.Goals.Add(new GoalEvent { Period = 1 + i, Time = 100 + i, TeamId = team.Id, Scorer = by, Strength = "EV" });
            box.Penalties.Add(new PenaltyEvent { Period = 3, Time = 1000, TeamId = a.Id, PlayerId = boxed, Minutes = 2, Infraction = "Hooking" });
            box.Injuries.Add(new InjuryEvent { Period = 2, Time = 50, TeamId = h.Id, PlayerId = hurt, Type = "Knee", Severity = "minor", Days = 9 });
            foreach (var p in h.Players.Concat(a.Players).Where(p => !p.IsGoalie)) box.Skaters[p.Id] = new SkaterGameLine { Toi = 800 };
            (box.Skaters[scorer].G, box.Skaters[scorer].Sog, box.Skaters[scorer].Att, box.Skaters[scorer].Hits) = (3, 5, 7, 1);
            (box.Skaters[other].G, box.Skaters[other].Sog, box.Skaters[other].Att) = (2, 2, 2);
            // The home side changed goalies after two periods.
            var backup = h.Players.First(p => p.IsGoalie && p.Id != h.StartingGoalie).Id;
            box.Goalies[h.StartingGoalie] = new GoalieGameLine { Sa = 20, Ga = 2, Toi = 2400 };
            box.Goalies[backup] = new GoalieGameLine { Sa = 2, Ga = 0, Toi = 1050 };
            box.Goalies[a.StartingGoalie] = new GoalieGameLine { Sa = 30, Ga = 3, Toi = 3450 };
            h.StartingGoalie = backup;
            setup.Start = new GameStart
            {
                Period = 3, Clock = 1050, Box = box,
                Home = new SideStart { Out = { hurt } }, Away = new SideStart { Penalties = { new ServedPenalty { PlayerId = boxed, Minutes = 2, Left = 70 } } },
                Events = { new PlayEvent { T = 3400, Period = 3, Clock = 1000, Type = "penalty", Side = "away", Player = boxed, HomeScore = 3, AwayScore = 2 } },
            };
            return setup;
        }

        [Fact]
        public void ItGoesOnFromThere()
        {
            var setup = ContractJson.ReadSetup(ContractJson.Write(UnderWay(out var scorer, out var boxed, out var hurt)));
            var m = new Sim.Match(setup);
            Assert.Equal((3, 1050 * CoreInfo.TickRate, 3450, 3, 2), (m.Period, m.PeriodTicks, m.GameSeconds, m.Home.Score, m.Away.Score));
            Assert.Equal((5, 4), (m.SkatersFor(Side.Home), m.SkatersFor(Side.Away)));
            Assert.True(m.FaceoffSpot.X * m.AttackSign(Side.Home) > 15); // (a power play starts in their end)
            Assert.False(m.Players[m.IndexOf(boxed)].OnIce);

            var ai = new TeamAI(m);
            var (out_, back) = (m.IndexOf(hurt), false);
            while (!m.IsOver)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                Assert.False(m.Players[out_].OnIce);
                back |= m.Players[m.IndexOf(boxed)].OnIce;
            }
            Assert.True(back || m.GameSeconds < 3520);

            var r = ResultBuilder.Build(m);
            Assert.Equal((m.Home.Score, m.Away.Score), (r.HomeScore, r.AwayScore));
            Assert.True(r.HomeScore >= 3 && r.AwayScore >= 2 && r.Box.Home.Shots >= 30 && r.Box.Skaters[scorer].G >= 3);
            Assert.Equal(r.Box.Goals.Count + (r.Shootout ? 1 : 0), r.HomeScore + r.AwayScore);
            Assert.Equal(hurt, Assert.Single(r.Box.Injuries).PlayerId);
            Assert.Equal(new[] { "penalty" }, r.Events.Take(1).Select(e => e.Type));
            Assert.Equal("final", r.Events[^1].Type);
            // Three goalies played, and the two who played the most have the decisions.
            Assert.Equal(3, r.Box.Goalies.Count);
            Assert.Null(r.Box.Goalies[setup.Home.StartingGoalie].Decision);
            Assert.Equal(2, r.Box.Goalies.Values.Count(g => g.Decision != null));
            Assert.All(r.Box.Skaters.Values, s => Assert.True(s.Toi >= 800));
        }

        [Fact]
        public void ThereHasToBeSomethingLeft()
        {
            var setup = UnderWay(out _, out _, out _);
            setup.Start!.Clock = 1200;
            Assert.Throws<System.ArgumentException>(() => new Sim.Match(setup));
        }
    }
}
