using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

public class GameTests
{
    private static League Start() => LeagueFile.Load(File.ReadAllBytes(RoundTripTests.Fixture("start.json.gz")));

    [Fact]
    public void ASeasonPlaysOutAsInTheTypeScriptEngine()
    {
        var wanted = File.ReadAllText(RoundTripTests.Fixture("season.txt")).Replace("\r", "").TrimEnd('\n').Split('\n');
        var i = 0;
        foreach (var (name, text) in ReferenceSeason.Play(Start()))
            Assert.Equal(wanted[i++], $"{name}\t{Rng.HashString(text)}");
        Assert.Equal(wanted.Length, i);
    }

    [Fact]
    public void AYearWithManagersPlaysOutAsInTheTypeScriptEngine()
    {
        var wanted = File.ReadAllText(RoundTripTests.Fixture("years.txt")).Replace("\r", "").TrimEnd('\n').Split('\n');
        var i = 0;
        foreach (var (name, text) in ReferenceYears.Play(ReferenceYears.Fixture))
            Assert.Equal(wanted[i++], $"{name}\t{Rng.HashString(text)}");
        Assert.Equal(wanted.Length, i);
    }

    [Fact]
    public void WatchingAGameDoesntChangeIt()
    {
        var L = Start();
        var teams = L.Teams.Values();
        for (var i = 0; i < 20; i++)
        {
            string Text(List<PlayEvent>? events)
            {
                var w = new JsWriter();
                GameSim.Play(L, teams[i], teams[i + 1], i, i % 2 == 0, events: events).Write(w);
                return w.ToString();
            }
            var watched = new List<PlayEvent>();
            Assert.Equal(Text(null), Text(watched));
            Assert.Equal("final", watched[^1].Type);
        }
    }

    [Fact]
    public void AnInjuredPlayerIsReplacedAndTheManagersLinesStay()
    {
        var L = Start();
        var team = L.Teams["HAL"];
        Rosters.PrepareForGame(L, team);
        var before = team.Lines.Forwards.Select(x => x.ToList()).ToList();
        var hurt = L.Players[before[1][1]];
        hurt.Injury = new Injury { Type = "Knee", Severity = "long-term", DaysLeft = 50 };
        Rosters.PrepareForGame(L, team);
        Assert.DoesNotContain(hurt.Id, team.Lines.Skaters());
        for (var line = 0; line < 4; line++)
            for (var spot = 0; spot < 3; spot++)
                if (before[line][spot] != hurt.Id) Assert.Equal(before[line][spot], team.Lines.Forwards[line][spot]);
        Assert.Equal(18, team.Lines.Skaters().Distinct().Count());
        Assert.All(team.Lines.Skaters(), id => Assert.Null(L.Players[id].Injury));
    }

    [Fact]
    public void ACoachPutsPlayersWhereTheManagerWantsThem()
    {
        var L = Start();
        var team = L.Teams["QUE"];
        var lines = Rosters.CoachLines(L, team);
        foreach (var x in team.LinePins!.Entries())
        {
            if (x.Value.Slot == "scratch") Assert.DoesNotContain(x.Key, lines.Skaters());
            if (x.Value.Slot == "P3") Assert.Contains(x.Key, lines.Defense[2]);
            if (x.Value.Slot == "bottom6") Assert.Contains(x.Key, lines.Forwards[2].Concat(lines.Forwards[3]));
            if (x.Value.Slot == "G1") Assert.Equal(x.Key, lines.Goalies[0]);
            if (x.Value.Pos == "RW") Assert.Contains(x.Key, lines.Forwards.Select(f => f[2]));
        }
    }

    [Fact]
    public void EveryTeamPlays82Games()
    {
        var L = Start();
        var games = ScheduleMaker.Build(L.Teams.Values(), new Rng(3));
        foreach (var t in L.Teams.Keys())
        {
            Assert.Equal(41, games.Count(g => g.Home == t));
            Assert.Equal(41, games.Count(g => g.Away == t));
        }
        Assert.All(games.GroupBy(g => g.Day), day => Assert.Equal(2 * day.Count(), day.SelectMany(g => new[] { g.Home, g.Away }).Distinct().Count()));
    }

    [Fact]
    public void TheCheapestPlacesAreFound()
    {
        var random = new Random(9);
        for (var n = 0; n < 200; n++)
        {
            var cost = Enumerable.Range(0, 5).Select(_ => Enumerable.Range(0, 7).Select(_ => (double)random.Next(20)).ToArray()).ToArray();
            double Best(int row, int used) => row == 5 ? 0 : Enumerable.Range(0, 7).Where(c => (used & 1 << c) == 0).Min(c => cost[row][c] + Best(row + 1, used | 1 << c));
            var pick = Lineups.Assign(cost);
            Assert.Equal(5, pick.Distinct().Count());
            Assert.Equal(Best(0, 0), pick.Select((c, r) => cost[r][c]).Sum());
        }
    }
}
