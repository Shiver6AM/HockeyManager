using System.Text;
using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>A friends' league as the game sees it, against a website of paper: the copy it keeps, what it asks, and what it's told.</summary>
public sealed class FriendsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"hockeygm-friends-{Guid.NewGuid():N}");
    private readonly Website _site = new();

    public FriendsTests() => SynchronizationContext.SetSynchronizationContext(null);
    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private sealed class Website : IWebsite
    {
        public readonly League League = LeagueMaker.Create(new NewLeague { Seed = 3, Name = "Thursday", Start = "season" });
        public readonly List<(string What, string Input)> Asked = new();
        public readonly Dictionary<string, string> Answers = new();
        public readonly List<string> Boxes = new();
        public int Version = 1, Sent;
        public string? No;
        public string About = "";
        public Action<string>? Say;
        public Action<bool>? Connected;

        public Website()
        {
            League.Teams["ATL"].Controller = new TeamController { Kind = "human", UserId = "another" };
            League.Teams["HAL"].Controller = new TeamController { Kind = "human", UserId = "me" };
        }

        public Task<string> Ask(string what, string input, bool change)
        {
            if (No != null) throw new InvalidOperationException(No);
            Asked.Add((what, input));
            return Task.FromResult(Answers.TryGetValue(what, out var a) ? a : "{\"ok\":true}");
        }

        public Task<string> Post(string path, string body)
        {
            if (path.EndsWith("/boxes"))
            {
                Boxes.Add(body);
                return Task.FromResult("{}");
            }
            // (In pieces of any size: only that they make the league again matters.)
            var text = LeagueFile.ToJson(League);
            var (names, sent) = (new List<string>(), new StringBuilder());
            Sent = 0;
            for (var i = 0; i < text.Length; i += 5000)
            {
                var piece = text.Substring(i, Math.Min(5000, text.Length - i));
                var id = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(piece)))[..12];
                names.Add($"\"{id}\"");
                if (body.Contains(id)) continue;
                Sent++;
                sent.Append(sent.Length > 0 ? "," : "").Append($"\"{id}\":").Append(System.Text.Json.JsonSerializer.Serialize(piece));
            }
            var same = body.Contains($"\"version\":{Version}");
            return Task.FromResult($"{{\"pieces\":{(same ? "null" : $"[{string.Join(",", names)}]")},\"text\":{{{(same ? "" : sent)}}},\"about\":{{\"version\":{Version},\"now\":1000,\"name\":\"Thursday\",\"inviteCode\":\"ABC\",\"commissioner\":false,\"canAdvance\":false,"
                + $"\"ready\":false,\"early\":false,\"nextAdvanceAt\":null,\"unread\":2,\"members\":[{{\"name\":\"Sam\",\"teamId\":\"ATL\",\"ready\":true,\"me\":false}},{{\"name\":\"Pat\",\"teamId\":\"HAL\",\"ready\":false,\"me\":true}}],"
                + $"\"playing\":[{{\"by\":\"Sam\",\"mine\":false,\"gameId\":4}}],\"job\":null{(About == "" ? ",\"next\":null" : About)}}}}}");
        }

        private sealed class Nothing : IDisposable
        {
            public void Dispose() { }
        }

        public IDisposable Listen(string path, Action<string> heard, Action<bool> connected)
        {
            (Say, Connected) = (heard, connected);
            return new Nothing();
        }
    }

    private Task<ServerLeague> Open() => ServerLeague.Open(_site, "L1", _folder, "0.36.0", () => 1000);

    private static async Task Until(Func<bool> so)
    {
        for (var i = 0; i < 500 && !so(); i++) await Task.Delay(10);
        Assert.True(so());
    }

    [Fact]
    public async Task ItsPagesAreMadeFromTheCopyAndKnowWhoIsWho()
    {
        var league = await Open();
        var o = await league.Overview();
        Assert.Equal(("Thursday", "HAL", false, 2), (o.Name, o.MyTeam!.Id, o.CanAdvance, o.UnreadNotices));
        Assert.Equal(new[] { ("Sam", "ATL", true, false), ("Pat", "HAL", false, true) }, o.Friends!.Members.Select(m => (m.Name, m.TeamId!, m.Ready, m.Me)));
        Assert.Equal("Sam", o.Friends.Playing.Single().By);
        var teams = await league.Teams();
        Assert.Equal("HAL", teams.Single(t => t.Mine).Team.Id);
        Assert.Equal(2, teams.Count(t => t.Taken));
        await league.Close();
        Assert.True(_site.Sent > 100);

        // Opened again, only what has changed comes over. (As long as it was, since this website cuts by length.)
        _site.League.Day = _site.League.Day == 3 ? 4 : 3;
        _site.Version++;
        await (await Open()).Close();
        Assert.InRange(_site.Sent, 1, 3);
    }

    [Fact]
    public async Task WhatIsDoneIsAskedOfTheWebsiteAndWhatItRefusesIsSaid()
    {
        var league = await Open();
        var man = (await league.Team("HAL")).Players.First(p => p.Pos == "C").Id;
        Assert.Contains("the coach", await league.Place(man, "L2", null), StringComparison.OrdinalIgnoreCase);
        var (what, input) = _site.Asked.Single();
        Assert.Equal(("data.setLinePins", $"{{\"leagueId\":\"L1\",\"pins\":{{\"{man}\":{{\"slot\":\"L2\"}}}}}}"), (what, input));
        Assert.Null(_site.League.Teams["HAL"].LinePins); // (it was only tried on a copy)

        // What the rules don't allow isn't even asked, and the website's own refusals are passed on.
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.Place(man, "G1", null));
        Assert.Single(_site.Asked);
        _site.No = "Only the commissioner can do that";
        Assert.Equal(_site.No, (await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetDeadline(90))).Message);
        await league.Close();
    }

    [Fact]
    public async Task ASimcastIsWatchedTogether()
    {
        var game = _site.League.Schedule.First(g => g.Day == _site.League.Day);
        var (scorer, helper, goalie) = (_site.League.Teams[game.Home].Roster[0], _site.League.Teams[game.Home].Roster[1], _site.League.Teams[game.Away].Roster[^1]);
        string State(string sid, int from, bool done, string plays, string who, string dressed) => $"{{\"sid\":\"{sid}\",\"gameId\":{game.Id},\"host\":\"Sam\",\"viewers\":[\"Sam\",\"Pat\"],\"speed\":4,\"paused\":false,\"done\":{(done ? "true" : "false")},"
            + $"\"progress\":0.25,\"playoff\":false,\"seriesNote\":null,\"canControl\":false,\"from\":{from},\"plays\":[{plays}],\"app\":{{\"at\":310.5,\"pace\":32,\"who\":[{who}],\"dressed\":{dressed},\"ended\":null}}}}";
        const string start = "{\"t\":0,\"period\":1,\"clock\":0,\"type\":\"period-start\",\"side\":null,\"text\":\"Start\",\"homeScore\":0,\"awayScore\":0,\"homeShots\":0,\"awayShots\":0}";
        const string nobody = "{\"by\":null,\"to\":null,\"helped\":[],\"minutes\":0,\"home\":[],\"away\":[],\"pulled\":null}";
        _site.About = $",\"next\":null,\"simcast\":{{\"gameId\":{game.Id},\"host\":\"Sam\",\"live\":true,\"home\":{{\"city\":\"Halifax\"}},\"away\":{{\"city\":\"Ottawa\"}}}}";
        _site.Answers["simcast.state"] = State("s1", 0, false, start, nobody, $"{{\"home\":[\"{scorer}\",\"{helper}\"],\"away\":[\"{goalie}\"]}}");
        var league = await Open();
        var live = (await league.Overview()).Friends!.Live!;
        Assert.Equal((game.Id, "Sam", "Ottawa at Halifax"), (live.Id, live.Host, live.Of));

        // It's on already, so it's joined and not started again.
        var w = await league.Watch(game.Id);
        Assert.DoesNotContain(_site.Asked, a => a.What == "simcast.start");
        Assert.Equal((310.5, 32, false, false), (w.Shared!.At, w.Shared.Pace, w.Shared.Runs, w.Shared.Done));
        Assert.Equal((1, 3), (w.Plays.Count, w.Men.Count));
        Assert.Equal(game.Home, w.Home.Team.Id);

        // Only what's new is asked for, and it comes with who did it.
        _site.Answers["simcast.state"] = State("s1", 1, false, "{\"t\":400,\"period\":1,\"clock\":400,\"type\":\"goal\",\"side\":\"home\",\"text\":\"GOAL!\",\"x\":70,\"y\":-4,\"homeScore\":1,\"awayScore\":0,\"homeShots\":1,\"awayShots\":0}",
            $"{{\"by\":\"{scorer}\",\"to\":\"{goalie}\",\"helped\":[\"{helper}\"],\"minutes\":0,\"home\":[],\"away\":[88],\"pulled\":\"away\"}}", "null");
        await league.WatchOn(w);
        Assert.Contains("\"sid\":\"s1\",\"after\":1", _site.Asked[^1].Input);
        var goal = w.Plays[1];
        Assert.Equal(("goal", true, scorer, goalie, helper), (goal.Kind, goal.Home!.Value, goal.By, goal.To, goal.Helped.Single()));
        Assert.Equal((70.0, -4.0, 88.0, false), (goal.X!.Value, goal.Y!.Value, goal.AwayBox.Single(), goal.HomePulled!.Value));
        Assert.Equal(3, w.Men.Count);

        await league.RunWatch("speed", 10);
        Assert.Equal(("simcast.control", "{\"leagueId\":\"L1\",\"action\":\"speed\",\"speed\":10}"), _site.Asked[^1]);
        // Another can't be started over it, and once it's gone that's known.
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.Watch(game.Id + 1));
        _site.Answers["simcast.state"] = "null";
        await league.WatchOn(w);
        Assert.True(w.Shared.Gone);
        await league.Close();
    }

    /// <summary>Who's who, who may help, the code and the hours: the commissioner's from here too.</summary>
    [Fact]
    public async Task TheCommissionerLooksAfterWhosInItAndWhenItMovesOn()
    {
        _site.About = ",\"next\":null,\"clock\":{\"mode\":\"scheduled\",\"cron\":\"0 20 * * 0\",\"timezone\":\"America/Halifax\",\"daysPerTick\":7,\"advanceEarlyWhenAllReady\":true}";
        var league = await Open();
        var clock = (await league.Overview()).Friends!.Clock!;
        Assert.Equal(("0 20 * * 0", "America/Halifax", 7, true), (clock.Cron, clock.Zone, clock.Days, clock.Early));
        await league.SetHelper("u1", true);
        await league.TakeTeam("u1");
        await league.NewInvite();
        await league.SetClock(clock);
        await league.SetClock(null);
        Assert.Equal(new[]
        {
            ("leagues.setCoCommissioner", "{\"leagueId\":\"L1\",\"userId\":\"u1\",\"value\":true}"), ("leagues.releaseTeam", "{\"leagueId\":\"L1\",\"userId\":\"u1\"}"), ("leagues.regenerateInvite", "{\"leagueId\":\"L1\"}"),
            ("leagues.updateAdvance", "{\"leagueId\":\"L1\",\"advance\":{\"mode\":\"scheduled\",\"cron\":\"0 20 * * 0\",\"timezone\":\"America/Halifax\",\"daysPerTick\":7,\"advanceEarlyWhenAllReady\":true}}"),
            ("leagues.updateAdvance", "{\"leagueId\":\"L1\",\"advance\":{\"mode\":\"commissioner\"}}"),
        }, _site.Asked);
        await league.Close();
    }

    [Theory]
    [InlineData("Atlantic Standard Time", -4, "America/Halifax")]
    [InlineData("Europe/Oslo", 1, "Europe/Oslo")]
    [InlineData("Somewhere Standard Time", 5, "Etc/GMT-5")]
    [InlineData("Elsewhere Standard Time", -3, "Etc/GMT+3")]
    public void AWindowsTimeZoneIsNamedAsTheWebsiteDoes(string windows, int hours, string site) =>
        Assert.Equal(site, LeagueClock.ZoneOf(TimeZoneInfo.CreateCustomTimeZone(windows, TimeSpan.FromHours(hours), windows, windows)));

    [Fact]
    public async Task TheCommissionerDecidesOnTradesAndHowItsPlayed()
    {
        _site.League.Trades = new List<TradeProposal> { new() { Id = "T9", Status = "awaiting-approval", FromTeam = "ATL", ToTeam = _site.League.Teams.Keys().First(t => t is not ("ATL" or "HAL")), Season = _site.League.Season } };
        var league = await Open();
        var trades = await league.TradeCenter();
        Assert.Equal("T9", Assert.Single(trades.ToApprove).Id);
        Assert.Empty(trades.Offers.Concat(trades.Sent).Concat(trades.Before));
        await league.ReviewDeal("T9", false);
        await league.SetReview(true);
        await league.SetPlaying(true, "pro", 5, 6, true);
        Assert.Equal(new[] { "{\"leagueId\":\"L1\",\"tradeId\":\"T9\",\"approve\":false}", "{\"leagueId\":\"L1\",\"review\":\"commissioner\"}" }, _site.Asked.Take(2).Select(a => a.Input));
        Assert.Contains("\"hours\":6", _site.Asked[2].Input);
        Assert.Contains("\"versusManagers\":true", _site.Asked[2].Input);
        await league.Close();
    }

    [Fact]
    public async Task ADesignGoesToTheWebsiteAfterThePicturesItHasntGot()
    {
        var league = await Open();
        _site.Answers["design.missing"] = "{\"ids\":[\"0123456789abcdef\"]}";
        await league.SaveDesign("{\"version\":1}", new[] { "fedcba9876543210", "0123456789abcdef" }, id => id[0] == '0' ? "cG5n" : null);
        Assert.Equal(new[]
        {
            ("design.missing", "{\"leagueId\":\"L1\",\"ids\":[\"fedcba9876543210\",\"0123456789abcdef\"]}"),
            ("design.addPicture", "{\"leagueId\":\"L1\",\"png\":\"cG5n\"}"),
            ("design.save", "{\"leagueId\":\"L1\",\"json\":\"{\\\"version\\\":1}\"}"),
        }, _site.Asked);

        // Without one of them nothing is saved, and a team that goes back to what it started with has none to send.
        _site.Asked.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SaveDesign("{}", new[] { "0123456789abcdef" }, _ => null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SaveDesign("{}", new[] { "0123456789abcdef" }, _ => new string('A', 5_000_000)));
        await league.SaveDesign(null, Array.Empty<string>(), _ => null);
        Assert.Equal(new[] { "design.missing", "design.missing", "design.save" }, _site.Asked.Select(a => a.What));
        Assert.EndsWith("\"json\":null}", _site.Asked[^1].Input);

        _site.Answers["design.picture"] = "{\"png\":\"cG5n\"}";
        Assert.Equal("cG5n", await league.Picture("0123456789abcdef"));
        _site.Answers["design.picture"] = "{\"png\":null}";
        Assert.Null(await league.Picture("0123456789abcdef"));
        await league.Close();
    }

    /// <summary>Stage S15: the two managers whose teams meet can play it online, and both have to agree to the result.</summary>
    [Fact]
    public async Task AGameAgainstAnotherManagerIsOfferedPlayedAndAnswered()
    {
        var own = PlayedGames.Next(_site.League, _site.League.Teams["HAL"])!;
        void Next(string state, string rest) => (_site.Version, _site.About) = (_site.Version + 1, $",\"next\":{{\"gameId\":{own.Id},\"state\":\"{state}\",\"why\":\"so\",\"rival\":\"Sam\",{rest}}}");
        Next("no", "\"online\":true,\"room\":null");
        var league = await Open();
        var page = (await league.Home()).Own!;
        Assert.Equal(("no", "so", "Sam", true, null), (page.State, page.Why, page.Rival, page.Online, page.Room));

        _site.Answers["play.open"] = "{\"setup\":{\"kind\":\"match-setup\"},\"deadline\":null}";
        Assert.Equal("{\"kind\":\"match-setup\"}", await league.PlayOwnGame("pro", 10, new[] { new Chair { Home = own.Home, Position = "LD" }, new Chair { Home = !own.Home } }));
        var (mine, theirs) = own.Home ? ("home", "away") : ("away", "home");
        Assert.EndsWith($"\"people\":[{{\"side\":\"{mine}\",\"position\":\"LD\"}},{{\"side\":\"{theirs}\"}}]}}", _site.Asked.Last(a => a.What == "play.open").Input);
        await league.CallOff(own.Id);
        Assert.Equal(("play.release", $"{{\"leagueId\":\"L1\",\"gameId\":{own.Id},\"unstarted\":true}}"), _site.Asked.Last());
        await league.Close();

        Next("invited", "\"online\":false,\"room\":\"QWERTY\"");
        league = await Open();
        page = (await league.Home()).Own!;
        Assert.Equal(("invited", "QWERTY", false), (page.State, page.Room, page.Online));
        await league.Answer(own.Id, true);
        Assert.Equal(("play.answer", $"{{\"leagueId\":\"L1\",\"gameId\":{own.Id},\"agreed\":true}}"), _site.Asked.Last());
        await league.Close();
    }

    [Fact]
    public async Task WhatOthersDoComesInByItself()
    {
        var league = await Open();
        var changed = 0;
        league.Changed += () => changed++;
        _site.League.Day = 7;
        _site.Version++;
        _site.Say!("{\"type\":\"changed\"}");
        await Until(() => changed > 0);
        Assert.Equal(7, (await league.Overview()).Day);

        // Somebody sims: everybody sees how far it is, and nothing can be done meanwhile.
        const string job = "{\"type\":\"sim\",\"job\":{\"id\":\"j\",\"status\":\"STATUS\",\"label\":\"5 days\",\"season\":2026,\"day\":8,\"phase\":\"regular-season\",\"stage\":null,\"done\":1,\"total\":5,\"games\":9,\"error\":null}}";
        _site.Say(job.Replace("STATUS", "running"));
        Assert.Equal((true, "5 days", 9), (league.Progress!.Running, league.Progress.Label, league.Progress.Games));
        Assert.Contains("simming", (await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetReady(true))).Message);
        _site.Say(job.Replace("STATUS", "done"));
        Assert.False(league.Progress.Running);

        _site.Connected!(false);
        Assert.Contains("can't be reached", league.Trouble);
        _site.Connected(true);
        await Until(() => league.Trouble == null);
        _site.Say("{\"type\":\"deleted\"}");
        Assert.Contains("deleted", league.Trouble);
        await league.Close();
    }

    [Fact]
    public async Task BoxScoresAreFetchedWhenAPageNeedsThemAndOnlyOnce()
    {
        LeagueYear.Days(_site.League, 3);
        foreach (var g in _site.League.Schedule.Where(g => g.Result != null)) g.Result!.Box = null;
        var league = await Open();
        await league.Schedule();
        Assert.Single(_site.Boxes);
        await league.Schedule();
        Assert.Single(_site.Boxes); // (this league hasn't got them, and that's remembered too)
        await league.Close();
    }
}
