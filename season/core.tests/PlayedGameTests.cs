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
    private static Task<string> Result(LocalLeague league, Action<GameSummary>? spoil = null, string level = "pro", double? watched = null) => league.Read(l =>
    {
        var copy = LeagueFile.Parse(LeagueFile.ToJson(l));
        var own = PlayedGames.Next(copy, LocalLeague.Mine(copy))!;
        var id = watched ?? own.Id;
        var (_, r, events) = LeagueYear.Presim(copy, id);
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
        Raw("matchId", $"\"{copy.Id}:{copy.Season}:{id}\"");
        Raw("seed", Js.Text(HockeyGM.Season.GameDay.Seed(copy, id)));
        Raw("producer", "{\"name\":\"match-core\",\"version\":\"0\"}");
        Raw("difficulty", $"\"{level}\"");
        Raw("controlledSide", watched != null ? "null" : own.Home ? "\"home\"" : "\"away\"");
        Raw("homeScore", Js.Text(r.HomeScore));
        Raw("awayScore", Js.Text(r.AwayScore));
        Raw("overtime", r.Overtime ? "true" : "false");
        Raw("shootout", r.Shootout ? "true" : "false");
        w.Key("box");
        r.Box!.Write(w);
        w.Key("events");
        w.List(events, (to, e) => e.Write(to));
        w.EndObject();
        return w.ToString();
    });

    /// <summary>The league's sliders go to the ice with its games: injuries there on their own, and how the match plays, but only what was changed.</summary>
    [Fact]
    public async Task ALeaguesSlidersGoToItsGames()
    {
        using var league = await GameDay();
        Assert.Contains("\"randomness\":1}", await league.PlayOwnGame("pro", 5));
        await league.UpdateSimSettings(new Dictionary<string, double> { ["injuryRate"] = 2, ["matchInjuries"] = 0.5, ["nets"] = 0, ["pace"] = 1.1, ["hitting"] = 1.4 });
        var setup = await league.PlayOwnGame("pro", 5);
        Assert.Contains("\"sliders\":{\"injuryRate\":1,", setup);
        Assert.Contains("\"randomness\":1,\"hitting\":1.4,\"skating\":1.1,\"nets\":0}", setup);
    }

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

    /// <summary>For the show before it: each team's record, and what everybody has done this season, as the league has it.</summary>
    [Fact]
    public async Task TheMatchIsToldTheSeasonSoFar()
    {
        using var league = await GameDay();
        await league.Advance(AdvanceTarget.For(12));
        await league.Read(l =>
        {
            var g = l.Schedule.First(x => x.Result == null);
            using var doc = System.Text.Json.JsonDocument.Parse(PlayedGames.Setup(l, g.Id, "pro", null, null));
            var home = doc.RootElement.GetProperty("home");
            var row = Standings.Of(l).First(x => x.TeamId == g.Home);
            Assert.True(row.Gp > 3);
            var record = home.GetProperty("record");
            Assert.Equal((row.W, row.L, row.Otl), (record.GetProperty("w").GetDouble(), record.GetProperty("l").GetDouble(), record.GetProperty("otl").GetDouble()));
            var goalies = 0;
            foreach (var p in home.GetProperty("players").EnumerateArray())
            {
                var id = p.GetProperty("id").GetString()!;
                var has = p.TryGetProperty("season", out var s);
                if (l.GoalieStats.TryGet(id, out var n) && n.Gp > 0)
                {
                    goalies++;
                    Assert.Equal((n.Gp, n.W, n.Sa, n.Ga, n.Toi), (s.GetProperty("gp").GetDouble(), s.GetProperty("w").GetDouble(), s.GetProperty("sa").GetDouble(), s.GetProperty("ga").GetDouble(), s.GetProperty("toi").GetDouble()));
                }
                else if (l.SkaterStats.TryGet(id, out var k) && k.Gp > 0) Assert.Equal((k.Gp, k.G, k.A), (s.GetProperty("gp").GetDouble(), s.GetProperty("g").GetDouble(), s.GetProperty("a").GetDouble()));
                else Assert.False(has);
            }
            Assert.True(goalies > 0);
            return 0;
        });
    }

    [Fact]
    public async Task ItCountsOnceOnTheDay()
    {
        using var league = await GameDay();
        // Somebody was hurt in it, and misses the games after it. (One who's out for a day with a torn knee ligament isn't believed.)
        var hurt = await league.Read(l => l.Teams["HAL"].Lines.Forwards[0][0]);
        Action<GameSummary> Hurt(double days) => r => r.Box!.Injuries.Add(new InjuryEvent
        {
            Period = 2, Time = 300, TeamId = "HAL", Type = "Torn ACL", Severity = "season-ending", Days = days,
            PlayerId = hurt,
        });
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await league.BookOwnGame(await Result(league, Hurt(1))));
        var result = await Result(league, Hurt(150));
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
        Assert.Equal("Torn ACL", await league.Read(l => l.Players[hurt].Injury?.Type));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.BookOwnGame(result));
    }

    /// <summary>A game the match plays by itself: any of the day's, and the league only changes when it's over.</summary>
    [Fact]
    public async Task AnyGameOfTheDayCanBeWatched()
    {
        using var league = await GameDay();
        var before = await league.Read(LeagueFile.ToJson);
        var other = (await league.Home()).Today.First(g => !g.Has("HAL")).Id;
        var setup = await league.WatchOnIce(other, null);
        Assert.Contains("\"controlledSide\":null", setup);
        Assert.DoesNotContain("\"start\":", setup);
        Assert.Equal(before, await league.Read(LeagueFile.ToJson));

        // One with a different end from the sim's.
        var result = await Result(league, r => r.Box!.Stars.Reverse(), watched: other);
        await league.BookWatched(result);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.WatchOnIce(other, null));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await league.BookWatched(await Result(league)));
        var stars = await league.Read(l => l.Presimmed!.Single().Result.Box!.Stars.ToList());
        await league.Advance(AdvanceTarget.For(1));
        Assert.Equal(stars, (await league.Game(other))!.Stars.Select(s => s.Player.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.BookWatched(result));
    }

    /// <summary>A simcast stopped anywhere is the same game up to there, and what's sent to the match says all of it.</summary>
    [Fact]
    public async Task ASimcastIsTakenUpWhereItHasGot()
    {
        using var league = await GameDay();
        var today = (await league.Home()).Today.Take(5).ToList();
        int boxes = 0, starts = 0;
        foreach (var game in today)
        {
            var watched = await league.Watch(game.Id);
            var end = watched.Plays[^1].T;
            foreach (var share in new[] { 0, 0.2, 0.45, 0.7, 0.97 })
            {
                var at = Math.Floor(end * share);
                var root = System.Text.Json.JsonDocument.Parse(await league.WatchOnIce(game.Id, at)).RootElement;
                var start = root.GetProperty("start");
                var last = watched.Plays.Last(p => p.T <= at);
                var box = start.GetProperty("box");
                double N(string side, string what) => box.GetProperty(side).GetProperty(what).GetDouble();
                Assert.Equal((last.HomeScore, last.AwayScore, last.HomeShots, last.AwayShots), (N("home", "goals"), N("away", "goals"), N("home", "shots"), N("away", "shots")));
                var length = last.Period <= 3 ? 1200 : 300;
                Assert.Equal(at, (start.GetProperty("period").GetDouble() - 1) * 1200 + start.GetProperty("clock").GetDouble());
                Assert.InRange(start.GetProperty("clock").GetDouble(), 0, length - 1);
                Assert.Equal(watched.Plays.Count(p => p.T <= at), start.GetProperty("events").GetArrayLength());
                foreach (var side in new[] { "home", "away" })
                {
                    var served = start.GetProperty(side).GetProperty("penalties").EnumerateArray().ToList();
                    boxes += served.Count;
                    Assert.All(served, p => Assert.InRange(p.GetProperty("left").GetDouble(), 1, p.GetProperty("minutes").GetDouble() * 60));
                }
                starts++;
            }
            await Assert.ThrowsAsync<InvalidOperationException>(() => league.WatchOnIce(game.Id, end));
        }
        Assert.Equal(25, starts);
        Assert.True(boxes > 0);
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
