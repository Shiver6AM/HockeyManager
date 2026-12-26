using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>What the pages of a league show, all year round. (That a player's numbers are the website's is in the reference years.)</summary>
public sealed class PageTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-pages-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public PageTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague Opening(string? team = "HAL") => _saves.Create(new NewLeague { Seed = 9, Name = "Pages", Start = "season" }, team);

    /// <summary>In the summer the home page says what there is to do, and doesn't let your own men's deals run out without a word.</summary>
    [Fact]
    public async Task TheSummerSaysWhatThereIsToDo()
    {
        using var league = Opening();
        Assert.Null((await league.Home()).Summer);
        await league.Advance(AdvanceTarget.Until(AdvanceTarget.EndOfSeason));
        for (var i = 0; i < 12 && (await league.Overview()).OffseasonStage != "re-sign"; i++)
        {
            var before = (await league.Home()).Summer!;
            if ((await league.Overview()).OffseasonStage == "draft") Assert.Equal((SummerNext.Place.Draft, true), (before.Where, before.First));
            await league.Advance(AdvanceTarget.For(1));
        }
        var now = (await league.Home()).Summer!;
        Assert.Equal((SummerNext.Place.Own, true), (now.Where, now.First));
        Assert.StartsWith(now.Undecided.ToString(), now.Say);
        Assert.Equal(now.Undecided, (await league.Summer()).Next!.Undecided);

        // Each one decided about is one less, and after the last nothing is lost by going on.
        foreach (var r in (await league.OwnDeals()).Players)
        {
            if (r.Status == "RFA") await league.Qualify(r.Player.Id, true);
            else await league.LetGo(r.Player.Id, true);
        }
        now = (await league.Home()).Summer!;
        Assert.Equal((SummerNext.Place.Own, false, 0), (now.Where, now.First, now.Undecided));
        await league.Advance(AdvanceTarget.Until(AdvanceTarget.FreeAgency));
        Assert.Equal(SummerNext.Place.FreeAgents, (await league.Home()).Summer!.Where);
        await league.Advance(AdvanceTarget.Until(AdvanceTarget.TrainingCamp));
        Assert.Equal(SummerNext.Place.Team, (await league.Home()).Summer!.Where);
    }

    [Fact]
    public async Task HomeFollowsTheSeason()
    {
        using var league = Opening();
        var first = await league.Home();
        Assert.Equal(("HAL", 0d, 0), (first.Mine!.Team.Id, first.Mine.Gp, first.Results.Count));
        Assert.Null(first.ResultsDay);
        Assert.True(first.Next!.Has("HAL"));
        Assert.NotNull(first.Us!.Star); // (nobody has scored yet: the best skater)
        Assert.Equal(8, first.Division.Count);
        Assert.All(first.Today, g => Assert.Equal((0d, false), (g.Day, g.Played)));

        await league.Advance(AdvanceTarget.For(30));
        var home = await league.Home();
        var day = (await league.Overview()).Day;
        Assert.True(home.Mine!.Gp > 8);
        Assert.Equal(home.Mine.W + home.Mine.L + home.Mine.Otl, home.Mine.Gp);
        Assert.Equal(Enumerable.Range(1, 8), home.Division.Select(r => r.DivisionRank));
        Assert.Contains(home.Division, r => r.Team.Id == "HAL" && r.Rank == home.Mine.Rank);
        Assert.Equal(5, home.Recent.Count);
        Assert.All(home.Recent, g => Assert.True(g.Played && g.Has("HAL")));
        Assert.True(home.Recent[^1].Day < home.Next!.Day && home.Next.Day >= day);
        Assert.Equal(home.Opponent!.Team.Id, home.Next.Home.Id == "HAL" ? home.Next.Away.Id : home.Next.Home.Id);
        // Who the next game leans on, on each side.
        foreach (var (side, team) in new[] { (home.Us!, "HAL"), (home.Them!, home.Opponent.Team.Id) })
        {
            var men = (await league.Team(team)).Players.Where(p => !p.Farm).ToList();
            Assert.Equal(men.Select(p => p.Id).OrderBy(id => id), side.Men.Select(m => m.Id).OrderBy(id => id));
            Assert.Equal(side.Men.Select(m => m.Pos == "G" ? 2 : m.Pos == "D" ? 1 : 0).OrderBy(k => k), side.Men.Select(m => m.Pos == "G" ? 2 : m.Pos == "D" ? 1 : 0));
            Assert.Equal(men.Where(p => !p.Goalie && p.Injury == null).Max(p => p.Skater?.P ?? 0), side.Star!.Skater!.P);
            Assert.True(side.Goalie is { Goalie: true, Injury: null });
        }
        Assert.InRange(home.ResultsDay!.Value, day - 3, day - 1);
        Assert.All(home.Results, g => Assert.True(g.Played && g.HomeScore != g.AwayScore));
        foreach (var games in new[] { home.Today, home.Results })
            if (games.Any(g => g.Has("HAL"))) Assert.True(games[0].Has("HAL"));
        Assert.Equal(7, home.Scorers.Count);
        Assert.Equal(home.Scorers.OrderByDescending(s => s.Value).Select(s => s.Value), home.Scorers.Select(s => s.Value));
        Assert.All(home.News, n => Assert.All(n.Players, p => Assert.Contains(p.Name, n.Headline)));
    }

    /// <summary>A player's looks, once chosen, are kept with the league. No choice leaves no trace in the document.</summary>
    [Fact]
    public async Task ALookIsKeptWithTheLeague()
    {
        string id, name;
        using (var league = Opening())
        {
            id = (await league.Team("HAL")).Players[0].Id;
            name = league.Id;
            Assert.Null((await league.Player(id))!.Look);
            await league.SetLook(id, "chosen");
            Assert.Equal("chosen", (await league.Player(id))!.Look);
            await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetLook(id, new string('x', 261)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetLook("nobody", "chosen"));
            Assert.Equal("chosen", (await league.Player(id))!.Look);
        }
        using (var again = _saves.Open(name))
        {
            Assert.Equal("chosen", (await again.Player(id))!.Look);
            await again.SetLook(id, "");
            Assert.Null((await again.Player(id))!.Look);
        }
    }

    [Fact]
    public async Task HomeAndTeamsCanBeSeenAtEveryStageOfAYear()
    {
        using var league = Opening();
        foreach (var to in new[] { AdvanceTarget.Playoffs, AdvanceTarget.EndOfSeason, AdvanceTarget.FreeAgency, AdvanceTarget.TrainingCamp, AdvanceTarget.NextSeason })
        {
            if (to == AdvanceTarget.EndOfSeason)
            {
                await league.Advance(AdvanceTarget.For(3));
                Assert.InRange((await league.Home()).Scorers[0].Gp, 1, 4); // the play-offs' own
            }
            Assert.Equal("done", (await league.Advance(AdvanceTarget.Until(to))).Status);
            var (o, home) = (await league.Overview(), await league.Home());
            if (o.Phase == "offseason") Assert.True(home.Next == null && home.Today.Count == 0);
            foreach (var t in o.Teams) Assert.NotEmpty((await league.Team(t.Id)).Players);
        }
        // Last season's overall is there to compare with.
        Assert.Contains((await league.Team("HAL")).Players, p => p.Change is > 0);
    }

    [Fact]
    public async Task ATeamShowsItsPlayers()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(20));
        var mine = await league.Team("HAL");
        var other = await league.Team("QUE");
        Assert.Equal((true, false), (mine.Mine, other.Mine));
        Assert.InRange(mine.Players.Count(p => !p.Farm), 20, 26);
        Assert.InRange(mine.Payroll, 40e6, mine.SalaryCap * 1.05);
        Assert.InRange(mine.Active, 18, mine.ActiveMax);
        foreach (var p in mine.Players.Concat(other.Players))
        {
            Assert.InRange(p.Overall, 40, 99);
            Assert.InRange(p.Height, 67, 80);
            Assert.InRange(p.TradeValue, 0, 100);
            Assert.Equal((p.Goalie ? 4 : 10, p.Goalie ? 0 : 10), (p.Ratings.Length, p.Roles.Length));
            Assert.True(p.Salary > 0 && p.YearsLeft > 0);
            Assert.NotEqual("", p.Projection);
        }
        Assert.Contains(mine.Players, p => p.Skater?.P > 5);
        Assert.Contains(mine.Players, p => p.GoalieStats?.SavePct is > 0.8 and < 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.Team("nobody"));
        // Anybody can see how another team lines up and what it plays.
        Assert.Equal(new[] { "Line 1", "Line 2", "Line 3", "Line 4", "Pair 1", "Pair 2", "Pair 3", "Goalies", "Power play 1", "Power play 2", "Penalty kill 1", "Penalty kill 2" }, other.Units.Select(u => u.Unit));
        Assert.Equal(new[] { 5, 4 }, new[] { other.Units[8].Men.Count, other.Units[10].Men.Count });
        Assert.Equal(new[] { "forecheck", "offense", "pp", "pk" }, other.Systems.Select(g => g.Id));
        Assert.All(other.Systems, g => Assert.True(g.Choices.Single().On && g.Choices[0].Note != ""));
        // What a page holds doesn't change as the league moves on.
        var games = mine.Record.Gp;
        var scorer = mine.Players.First(p => p.Skater?.Gp > 5);
        var before = scorer.Skater!.Gp;
        await league.Advance(AdvanceTarget.For(5));
        Assert.Equal((games, before), (mine.Record.Gp, scorer.Skater.Gp));
        Assert.True((await league.Player(scorer.Id))!.Skater!.Gp >= before);
        Assert.Null(await league.Player("nobody"));
    }

    [Fact]
    public async Task PlayersAndTeamsAreFoundByName()
    {
        using var league = Opening();
        var star = (await league.Team("HAL")).Players.OrderByDescending(p => p.Overall).First();
        foreach (var text in new[] { star.Name, star.Name.ToUpperInvariant(), $"  {star.LastName[..3]}  {star.FirstName[..2]} " })
            Assert.Contains((await league.Search(text)).Players, p => p.Id == star.Id);
        var known = await league.Search(star.LastName);
        Assert.StartsWith(star.LastName, known.Players[0].LastName);
        Assert.Equal("HAL", (await league.Search("hal")).Teams[0].Id);
        Assert.Equal((0, 0), ((await league.Search("  ")).Players.Count, (await league.Search("zzzz")).Players.Count));
        Assert.Equal(3, (await league.Search("a", 3)).Players.Count);
    }

    /// <summary>A team that made the play-offs sees its series from the first day to the end of it; one that missed them sees none.</summary>
    [Fact]
    public async Task ThePlayoffsShowTheTeamsOwnSeries()
    {
        using var league = Opening(null);
        await league.Advance(AdvanceTarget.Until(AdvanceTarget.Playoffs));
        var teams = (await league.Teams()).Select(t => t.Team.Id).ToList();
        var (inIt, missed) = (new List<string>(), new List<string>());
        foreach (var id in teams)
        {
            await league.ClaimTeam(id);
            var home = await league.Home();
            (home.Series == null ? missed : inIt).Add(id);
            if (home.Series is { } s) Assert.Equal((1, 0, 0, null, true), (s.Round, s.Wins, s.Losses, s.Won, home.Opponent != null));
            await league.ReleaseTeam();
        }
        Assert.Equal((16, 16), (inIt.Count, missed.Count));
        await league.ClaimTeam(inIt[0]);
        for (var n = 0; n < 60; n++)
        {
            var home = await league.Home();
            Assert.Equal((home.Series!.Wins == 4 ? true : home.Series.Losses == 4 ? false : (bool?)null), home.Series.Won);
            if (home.Series.Won != null) return;
            await league.Advance(AdvanceTarget.For(1));
        }
        Assert.Fail("the series never ended");
    }

    /// <summary>What scouts are paid to find out isn't given away by looking a player up.</summary>
    [Fact]
    public async Task ADraftProspectNobodyHasScoutedKeepsHisSecrets()
    {
        using var league = Opening();
        var found = new List<PlayerInfo>();
        foreach (var letter in "abcdefghijklmnopqrstuvwxyz") found.AddRange((await league.Search(letter.ToString(), 5000)).Players);
        var hidden = found.Where(p => !p.Scouted).ToList();
        Assert.NotEmpty(hidden);
        Assert.All(hidden, p => Assert.True(p.Prospect && p.Overall == 0 && p.Grade == "" && p.Projection == "" && p.TradeValue == 0 && p.Ratings.Length + p.Roles.Length + p.Traits.Count == 0, p.Name));
        Assert.All(found.Where(p => !p.Prospect), p => Assert.True(p.Scouted && p.Overall > 0, p.Name));
        var one = await league.Player(hidden[0].Id);
        Assert.Equal((false, 0), (one!.Scouted, one.Ratings.Length));
    }

    [Fact]
    public async Task ALeagueWithoutATeamStillHasAHomePage()
    {
        using var league = Opening(null);
        await league.Advance(AdvanceTarget.For(3));
        var home = await league.Home();
        Assert.Null(home.Mine);
        Assert.Null(home.Next);
        Assert.Equal((8, 1), (home.Division.Count, home.Division[0].Rank));
        Assert.False((await league.Team("HAL")).Mine);
    }

    [Theory]
    [InlineData(2026, 0, "2026-10-06")]
    [InlineData(2027, 0, "2027-10-05")]
    [InlineData(2024, 0, "2024-10-01")]
    [InlineData(2026, 90, "2027-01-04")]
    public void DaysHaveDates(double season, double day, string date) => Assert.Equal(date, Calendar.DateOf(season, day).ToString("yyyy-MM-dd"));

    /// <summary>A league made on another thread still tells the thread that asked for it.</summary>
    [Fact]
    public async Task ALeagueOpenedOnAnotherThreadReportsToThisOne()
    {
        var here = new Loop();
        SynchronizationContext.SetSynchronizationContext(here);
        var making = _saves.Away(s => s.Create(new NewLeague { Seed = 9, Name = "Pages", Start = "season" }, "HAL"));
        SynchronizationContext.SetSynchronizationContext(null);
        using var league = await making;
        var changes = 0;
        league.Changed += () => changes++;
        await league.Rename("Another name");
        Assert.Equal(0, changes);
        here.Run();
        Assert.Equal(1, changes);
    }

    private sealed class Loop : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _due = new();
        public override void Post(SendOrPostCallback d, object? state) => _due.Enqueue(() => d(state));
        public void Run()
        {
            while (_due.TryDequeue(out var next)) next();
        }
    }
}
