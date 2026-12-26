using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>Games the player plays on the ice: what the match is sent, and what the league does with its result.</summary>
public sealed class PlayedGameTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-played-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public PlayedGameTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    /// <summary>A league on the day of its team's next game.</summary>
    private async Task<LocalLeague> GameDay()
    {
        var league = _saves.Create(new NewLeague { Seed = 9, Name = "Played", Start = "season" }, "HAL");
        var own = (await league.Home()).Own!;
        if (own.InDays > 0) await league.Advance(AdvanceTarget.For((int)own.InDays));
        return league;
    }

    /// <summary>A result as the match sends it: the game as the sim plays it, in the contract's words.</summary>
    private static Task<string> Result(LocalLeague league, Action<GameSummary>? spoil = null, string level = "pro") => league.Read(l =>
    {
        var copy = LeagueFile.Parse(LeagueFile.ToJson(l));
        var own = PlayedGames.Next(copy, LocalLeague.Mine(copy))!;
        var (_, r, events) = LeagueYear.Presim(copy, own.Id);
        r.Box!.Injuries.Clear();
        spoil?.Invoke(r);
        var w = new JsWriter();
        void Raw(string key, string json)
        {
            w.Key(key);
            w.Raw(json);
        }
        w.BeginObject();
        Raw("kind", "\"MatchResult\"");
        Raw("schemaVersion", "1");
        Raw("matchId", $"\"{copy.Id}:{copy.Season}:{own.Id}\"");
        Raw("seed", Js.Text(HockeyGM.Season.GameDay.Seed(copy, own.Id)));
        Raw("producer", "{\"name\":\"match-core\",\"version\":\"0\"}");
        Raw("difficulty", $"\"{level}\"");
        Raw("controlledSide", own.Home ? "\"home\"" : "\"away\"");
        Raw("homeScore", Js.Text(r.HomeScore));
        Raw("awayScore", Js.Text(r.AwayScore));
        Raw("overtime", r.Overtime ? "true" : "false");
        Raw("shootout", r.Shootout ? "true" : "false");
        w.Key("box");
        r.Box.Write(w);
        w.Key("events");
        w.List(events, (to, e) => e.Write(to));
        w.EndObject();
        return w.ToString();
    });

    [Fact]
    public async Task AGameLeftHalfWayIsStillThere()
    {
        using var league = await GameDay();
        var before = await league.Read(LeagueFile.ToJson);
        var setup = await league.PlayOwnGame("pro", 5);
        Assert.Equal(setup, await league.PlayOwnGame("pro", 5));
        Assert.Equal(before, await league.Read(LeagueFile.ToJson));
        Assert.Contains("\"periodSeconds\":300", setup);
    }

    [Fact]
    public async Task ItCountsOnceOnTheDay()
    {
        using var league = await GameDay();
        var result = await Result(league);
        await league.BookOwnGame(result);
        var home = await league.Home();
        var own = home.Own!;
        Assert.True(own.Done);
        Assert.Equal(0, home.Mine!.Gp);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.BookOwnGame(result));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.PlayOwnGame("pro", 5));

        await league.Advance(AdvanceTarget.For(1));
        home = await league.Home();
        Assert.Equal(1, home.Mine!.Gp);
        var game = home.Recent.Last();
        Assert.Equal((own.Id, own.HomeScore, own.AwayScore), (game.Id, game.HomeScore, game.AwayScore));
        Assert.Equal(("HAL", "pro"), game.PlayedFor);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.BookOwnGame(result));
    }

    [Fact]
    public async Task TheLeaguesRulesHold()
    {
        using var league = await GameDay();
        await league.SetPlaying(true, "allstar", 10);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.PlayOwnGame("pro", 10));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.PlayOwnGame("allstar", 5));
        await league.PlayOwnGame("superstar", 20);
        var easy = await Result(league);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.BookOwnGame(easy));
        await league.SetPlaying(false, "rookie", 5);
        Assert.NotNull((await league.Home()).Own!.Why);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.PlayOwnGame("pro", 10));
    }

    [Fact]
    public async Task AResultThatCantBeRightChangesNothing()
    {
        using var league = await GameDay();
        var before = await league.Read(LeagueFile.ToJson);
        foreach (var spoil in new Action<GameSummary>[]
                 {
                     r => r.HomeScore++,
                     r => r.Box!.Home.Shots = 200,
                     r => r.Box!.Goals[0].Scorer = "nobody",
                     r => r.Box!.Rosters.Away[0] = "nobody",
                     r => r.Box!.Skaters.Values().First().Toi = 9000,
                 })
        {
            var bad = await Result(league, spoil);
            await Assert.ThrowsAsync<InvalidOperationException>(() => league.BookOwnGame(bad));
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.BookOwnGame("{nonsense"));
        Assert.Equal(before, await league.Read(LeagueFile.ToJson));
    }
}
