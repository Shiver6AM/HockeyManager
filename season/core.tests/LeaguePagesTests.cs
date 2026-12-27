using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>The league's own pages: standings, schedule, games, numbers, news.</summary>
public sealed class LeaguePagesTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-league-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public LeaguePagesTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague Opening() => _saves.Create(new NewLeague { Seed = 9, Name = "Pages", Start = "season" }, "HAL");

    [Fact]
    public async Task TheStandingsSayWhoIsIn()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(50));
        var rows = (await league.Standings()).Rows;
        Assert.Equal(32, rows.Count);
        Assert.Equal(16, rows.Count(r => r.In));
        foreach (var conference in rows.GroupBy(r => r.Record.Team.Conference))
        {
            Assert.Equal(new[] { "WC1", "WC2" }, conference.Where(r => r.Seed.StartsWith("WC")).Select(r => r.Seed));
            Assert.Equal(6, conference.Count(r => r.WildCard == null));
            Assert.True(conference.Single(r => r.WildCard == 2).FromSpot >= 0);
            Assert.All(conference.Where(r => r.WildCard > 2), r => Assert.True(r.FromSpot <= 0));
        }
        Assert.Single(rows, r => r.Mine);
        foreach (var r in rows)
        {
            Assert.Equal(10, r.Ten.Count);
            Assert.Equal(r.Record.Last10, $"{r.Ten.Count(x => x == 'W')}-{r.Ten.Count(x => x == 'L')}-{r.Ten.Count(x => x == 'O')}");
            Assert.True(r.Rw <= r.Row && r.Row <= r.Record.W);
        }
        // His team's best scorer so far is the best of all time.
        var hal = rows.Single(r => r.Mine);
        Assert.Equal((await league.Team("HAL")).Players.Max(p => p.Skater?.P ?? 0), hal.BestPoints);
    }

    [Fact]
    public async Task TheScheduleHasEveryGameAndWhatWeDidInOurs()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(30));
        var s = await league.Schedule();
        Assert.Equal(32 * 82 / 2, s.Games.Count);
        Assert.Equal(s.Games.Select(g => g.Day).OrderBy(d => d), s.Games.Select(g => g.Day));
        var ours = s.Games.Where(g => g.Has("HAL")).ToList();
        Assert.Equal(82, ours.Count);
        var played = ours.Where(g => g.Played).ToList();
        Assert.Equal(played.Select(g => g.Id), s.Notes.Keys.OrderBy(id => played.FindIndex(g => g.Id == id)));
        foreach (var g in played)
        {
            var goals = g.Home.Id == "HAL" ? g.HomeScore : g.AwayScore;
            // (The goal a shootout adds is nobody's.)
            Assert.Equal(goals - (g.Shootout && goals > Math.Min(g.HomeScore, g.AwayScore) ? 1 : 0), s.Notes[g.Id].Scorers.Sum(x => x.Goals));
            Assert.NotEqual("", s.Notes[g.Id].Goalie);
        }
        Assert.NotNull(s.Starter);
        Assert.True(s.Playoffs!.Expected);
        Assert.Equal(8, s.Playoffs.Rounds.Single().Count);
        Assert.Equal(s.Games.Where(g => g.Day == s.Today).Select(g => g.Id).OrderBy(x => x), s.Watchable.OrderBy(x => x));
        Assert.Contains(s.Dates, d => d.What == "Trade deadline");
    }

    [Fact]
    public async Task AGameHasItsScoreSheet()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(20));
        var all = (await league.Schedule()).Games.Where(g => g.Has("HAL")).ToList();
        var last = all.Last(g => g.Played);
        var page = (await league.Game(last.Id))!;
        Assert.True(page.Kept);
        Assert.Equal(last.HomeScore + last.AwayScore - (last.Shootout ? 1 : 0), page.Goals.Count);
        Assert.Equal(last.Shootout ? 0 : 1, page.Goals.Count(g => g.Winner));
        Assert.Equal(3, page.Stars.Count);
        Assert.All(page.Stars, s => Assert.NotEqual("", s.Did));
        foreach (var t in new[] { page.Home, page.Away })
        {
            Assert.Equal(18, t.Skaters.Count);
            Assert.NotEmpty(t.Goalies);
            Assert.Equal(page.Goals.Count(g => g.TeamId == t.Team.Id), t.Skaters.Sum(s => s.G));
            Assert.Equal(t.Shots, t.Skaters.Sum(s => s.Sog));
        }
        Assert.Equal(all[all.IndexOf(last) - 1].Id, page.Before);
        Assert.Equal(all[all.IndexOf(last) + 1].Id, page.After);

        // One still to come says who to look out for.
        var next = (await league.Game(page.After!.Value))!;
        Assert.False(next.Game.Played || next.Kept);
        Assert.NotNull(next.Home.Side!.Star);
        Assert.NotNull(next.Away.Side!.Goalie);
        Assert.Equal(5, next.Home.Recent.Count);
        Assert.Null(await league.Game(-1));
    }

    [Fact]
    public async Task AGameThatIsWatchedIsTheOneTheDayPlays()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(3));
        var id = (await league.Schedule()).Watchable[0];
        var w = await league.Watch(id);
        Assert.False(w.Game.Played);
        Assert.Equal("period-start", w.Plays[0].Kind);
        Assert.Equal("final", w.Plays[^1].Kind);
        Assert.All(w.Plays, p => Assert.NotEqual("", p.Text));
        Assert.All(w.Plays.Where(p => p.Kind is "shot" or "goal" && p.X != null), p => Assert.InRange(Math.Abs(p.X!.Value), 0, 100));
        // Watching it again is the same game.
        Assert.Equal(w.Plays.Select(p => p.Text), (await league.Watch(id)).Plays.Select(p => p.Text));
        await league.Advance(AdvanceTarget.For(1));
        var g = (await league.Game(id))!.Game;
        Assert.Equal((w.Plays[^1].HomeScore, w.Plays[^1].AwayScore), (g.HomeScore, g.AwayScore));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.Watch(id));
    }

    [Fact]
    public async Task EverybodysNumbersAreThere()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(40));
        var stats = await league.Stats(new StatsAsk());
        Assert.Equal(stats.Skaters.Select(r => r.Skater?.P ?? -1).OrderByDescending(p => p), stats.Skaters.Select(r => r.Skater?.P ?? -1));
        Assert.True(stats.Skaters.Count > 800 && stats.Goalies.Count > 60);
        var team = await league.Team("HAL");
        Assert.All(team.Players, p => Assert.Contains(p.Goalie ? stats.Goalies : stats.Skaters, r => r.Player.Id == p.Id && r.Now!.Overall == p.Overall));
        Assert.Contains(stats.Skaters, r => r.Rookie);
        Assert.All(stats.Skaters.Where(r => r.Rookie), r => Assert.True(r.Age <= 26));
        Assert.Empty((await league.Stats(new StatsAsk { Playoffs = true })).Skaters);
        var ever = await league.Stats(new StatsAsk { AllTime = true });
        Assert.Equal(stats.Skaters[0].Skater!.P, ever.Skaters[0].Skater!.P);

        var prospects = await league.Minors(false);
        Assert.Equal(100, prospects.Skaters.Count);
        Assert.All(prospects.Skaters, r => Assert.True(r.Draft != null && r.Org != null && !r.CanWatch && r.LeagueName != ""));
        var kids = await league.Minors(true);
        Assert.All(kids.Skaters, r => Assert.True(r.CanWatch && !r.Watched && r.Draft == null));
        var kid = kids.Skaters[0].Player.Id;
        await league.WatchProspect(kid, true);
        var again = await league.Minors(true);
        Assert.Equal((1, true), (again.Watching, again.Skaters.Single(r => r.Player.Id == kid).Watched));
        await league.WatchProspect(kid, false);
        Assert.Equal(0, (await league.Minors(true)).Watching);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.WatchProspect(team.Players[0].Id, true));

        Assert.Equal(32, (await league.TeamStats()).Count);
        var news = await league.News();
        Assert.NotEmpty(news.Stories);
        Assert.NotEmpty(news.Moves);
        Assert.All((await league.News("HAL")).Moves.Where(m => m.Kind != "trade"), m => Assert.Equal("HAL", m.Team!.Id));
        Assert.False((await league.Summer()).On);
        Assert.Empty((await league.History()).Seasons);
    }

    [Fact]
    public async Task ASeasonEndsUpInTheHistory()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.Until(AdvanceTarget.EndOfSeason));
        var bracket = (await league.Schedule()).Playoffs!;
        Assert.Equal(new[] { 8, 4, 2, 1 }, bracket.Rounds.Select(r => r.Count));
        Assert.All(bracket.Rounds.SelectMany(r => r), s => Assert.Equal(4, Math.Max(s.HighWins, s.LowWins)));
        var final = bracket.Rounds[3][0];
        var game = (await league.Game(final.Games[^1].Id))!;
        Assert.Equal(final.Id, game.Series!.Id);

        var history = await league.History();
        var past = Assert.Single(history.Seasons);
        Assert.Equal(bracket.Champion!.Id, past.Champion!.Id);
        Assert.Contains(past.Awards, a => a.Trophy == "Hart" && a.Player != null);
        Assert.Equal(10, history.Points.Count);
        Assert.Equal((past.Champion.Id, 1), (history.Titles[0].Team.Id, history.Titles[0].Won));

        var stats = await league.Stats(new StatsAsk { Season = past.Season });
        Assert.Equal(history.Points[0].Value, stats.Skaters[0].Skater!.P);
        Assert.NotEmpty((await league.Stats(new StatsAsk { Season = past.Season, Playoffs = true })).Skaters);
        Assert.NotEmpty(stats.Awards);

        Assert.False((await league.Summer()).On); // (the awards come first)
        await league.Advance(AdvanceTarget.For(1));
        var summer = await league.Summer();
        Assert.True(summer.On);
        Assert.Single(summer.Steps, s => s.Now);
        Assert.Equal(16, summer.Lottery.Count);
        Assert.Equal(100, summer.Lottery.Sum(t => t.Odds), 1);
        Assert.NotEmpty(summer.Up);
        Assert.All(summer.Up, u => Assert.True(u.Is > u.Was));
        Assert.All(summer.Down, u => Assert.True(u.Is < u.Was));
    }
}
