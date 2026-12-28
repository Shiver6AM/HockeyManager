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
    public void Dispose() => Directory.Delete(_folder, true);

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
