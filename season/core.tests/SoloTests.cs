using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>Solo leagues: made, moved on, closed and opened again, brought from the website, and what happens when saves go wrong.</summary>
public sealed class SoloTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-saves-{Guid.NewGuid():N}");
    private double _now = 1_790_000_000_000;
    private readonly SaveFolder _saves;

    public SoloTests() => _saves = new SaveFolder(_path, () => _now);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague Opening(string team = "HAL", double seed = 9)
    {
        // Events come on the thread that opened the league if it has a message loop. The test runner's looks like one, and would raise them late.
        SynchronizationContext.SetSynchronizationContext(null);
        return _saves.Create(new NewLeague { Seed = seed, Name = "  My   league ", Start = "season" }, team);
    }
    private string Save(string id, string name = "league.save") => Path.Combine(_path, id, name);
    private static Task<string> Text(LocalLeague league) => league.Read(LeagueFile.ToJson);

    private static async Task Refused(string why, Func<Task> f) => Assert.Contains(why, (await Assert.ThrowsAnyAsync<InvalidOperationException>(f)).Message);

    [Fact]
    public async Task ALeagueIsCreatedMovedOnClosedAndOpenedAgain()
    {
        string id, text;
        List<Notice> notices;
        int game;
        using (var league = Opening())
        {
            id = league.Id;
            var o = await league.Overview();
            Assert.Equal(("My league", "Opening night", "HAL", true), (o.Name, o.StageLabel, o.MyTeam!.Id, o.CanAdvance));
            var end = await league.Advance(AdvanceTarget.For(12));
            Assert.Equal(("done", 12, 12, 1), (end.Status, end.Done, end.Day, end.Fraction));
            Assert.True(end.Games > 60);
            notices = await league.Notices();
            Assert.Matches(@"^Your team went \d-\d", notices[^1].Text);
            Assert.All(notices, n => Assert.True(n.TeamId is null or "HAL"));
            Assert.Single(await league.AdvanceLog());
            game = (int)await league.Read(L => L.Schedule.First(g => g.Result != null).Id);
            text = await Text(league);
        }
        var slot = Assert.Single(_saves.List());
        Assert.Equal((id, null, "My league", "Regular season", "HAL"), (slot.Id, slot.Problem, slot.About!.Name, slot.About.Stage, slot.About.TeamId));
        using (var league = _saves.Open(id))
        {
            Assert.Equal(text, await Text(league));
            Assert.Equal(notices.Select(n => (n.Id, n.Text, n.Link, n.Read)), (await league.Notices()).Select(n => (n.Id, n.Text, n.Link, n.Read)));
            var (result, box) = (await league.Read(L => L.Schedule.First(g => g.Id == game).Result!), await league.BoxScore(2026, game));
            Assert.Null(result.Box);
            Assert.Equal((result.HomeScore, result.AwayScore), (box!.Home.Goals, box.Away.Goals));
            await league.MarkRead();
            Assert.Equal(0, (await league.Overview()).UnreadNotices);
        }
        using (var league = _saves.Open(id)) Assert.All(await league.Notices(), n => Assert.True(n.Read));
    }

    /// <summary>In one go or in pieces, closed in between, a season comes out the same as the engine plays it (which the website's does too).</summary>
    [Fact]
    public async Task ItPlaysOutAsTheEngineDoes()
    {
        var wanted = LeagueMaker.Create(new NewLeague { Seed = 21, Name = "My league", Start = "season" });
        LeagueYear.ToDeadline(wanted);
        string id;
        using (var league = _saves.Create(new NewLeague { Seed = 21, Name = "My league", Start = "season" }))
        {
            id = wanted.Id = league.Id;
            await league.Advance(AdvanceTarget.For(30));
        }
        using (var league = _saves.Open(id))
        {
            Assert.Equal("done", (await league.Advance(AdvanceTarget.Until(AdvanceTarget.TradeDeadline))).Status);
            foreach (var g in wanted.Schedule) if (g.Result != null) g.Result.Box = null;
            Assert.Equal(LeagueFile.ToJson(wanted), await Text(league));
            Assert.Equal("Trade deadline day", (await league.Overview()).StageLabel);
            await Refused("already deadline day", () => league.Advance(AdvanceTarget.Until(AdvanceTarget.TradeDeadline)));
            await Refused("Free agency is in the offseason", () => league.Advance(AdvanceTarget.Until(AdvanceTarget.FreeAgency)));
        }
    }

    [Fact]
    public async Task AWholeYearCanBePlayed()
    {
        using var league = Opening();
        var phases = new List<string>();
        var seen = new List<AdvanceProgress>();
        league.Advancing += p =>
        {
            lock (seen) seen.Add(p);
        };
        foreach (var to in new[] { AdvanceTarget.Playoffs, AdvanceTarget.EndOfSeason, AdvanceTarget.FreeAgency, AdvanceTarget.TrainingCamp, AdvanceTarget.NextSeason })
        {
            _now += 1000;
            var end = await league.Advance(AdvanceTarget.Until(to));
            Assert.Equal(("done", null), (end.Status, end.Error));
            var o = await league.Overview();
            phases.Add($"{o.Season} {o.OffseasonStage ?? o.Phase}");
        }
        Assert.Equal(new[] { "2026 playoffs", "2026 offseason", "2026 free-agency", "2026 training-camp", "2027 regular-season" }, phases);
        Assert.Contains(await league.Notices(200), n => n.Text.EndsWith("are the champions!", StringComparison.Ordinal));
        Assert.Equal("done", seen[^1].Status);
        await league.Flush();
        // Last season's games are still there, the play-offs' too.
        Assert.True(new FileInfo(Save(league.Id, "games-2026.dat")).Length > 1_000_000);
        Assert.NotNull(await league.BoxScore(2026, 1));
    }

    [Fact]
    public async Task ItCanBeLookedAtAndStoppedWhileItMovesOn()
    {
        using var league = Opening();
        var sim = league.Advance(AdvanceTarget.Until(AdvanceTarget.EndOfSeason));
        while ((await league.Overview()).Day < 3) await Task.Delay(1);
        Assert.True(league.Progress!.Running);
        Assert.InRange(league.Progress.Fraction, 0, 0.99);
        await Refused("The league is simming right now", () => league.ReleaseTeam());
        await Refused("already simming", () => league.Advance(AdvanceTarget.For(1)));
        league.CancelAdvance();
        var end = await sim;
        Assert.Equal("cancelled", end.Status);
        Assert.InRange(end.Day, 3, 100);
        await league.ReleaseTeam();
        Assert.Null((await league.Overview()).MyTeam);
    }

    [Fact]
    public async Task AChangeThatFailsLeavesNothingBehind()
    {
        using var league = Opening();
        var before = await Text(league);
        var changes = 0;
        league.Changed += () => changes++;
        await Refused("You already manage a team", () => league.ClaimTeam("QUE"));
        await Refused("half way", () => league.Change<bool>(L =>
        {
            L.Teams["HAL"].Roster.Clear();
            throw new InvalidOperationException("half way");
        }));
        Assert.Equal(before, await Text(league));
        Assert.Equal(0, changes);
        await league.UpdateSimSettings(new Dictionary<string, double> { ["injuryRate"] = 99 });
        Assert.Equal((1, 3), (changes, (await league.SimSettings()).Single(s => s.Slider.Key == "injuryRate").Value));
        var teams = await league.Teams();
        Assert.Equal((32, "HAL"), (teams.Count, teams.Single(t => t.Mine).Team.Id));
        Assert.All(teams, t => Assert.InRange(t.Rating, 55, 90));
    }

    /// <summary>A sim that goes wrong ends as failed, and the league is as it was last saved and still works.</summary>
    [Fact]
    public async Task ASimThatFailsGoesBackToTheLastSave()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(2));
        var before = await Text(league);
        var lines = await league.Read(L =>
        {
            var t = L.Teams["HAL"];
            var was = t.Lines;
            t.Lines = null!;
            t.AutoLines = false;
            return was;
        });
        Assert.NotNull(lines);
        var end = await league.Advance(AdvanceTarget.For(5));
        Assert.Equal("failed", end.Status);
        Assert.NotNull(end.Error);
        Assert.Equal(before, await Text(league));
        Assert.Equal("done", (await league.Advance(AdvanceTarget.For(5))).Status);
    }

    [Fact]
    public async Task TheDraftClockRunsAndStopsWhileTheLeagueIsClosed()
    {
        string id;
        double left;
        string mine;
        using (var league = _saves.Create(new NewLeague { Seed = 4, Name = "Draft night", Start = "draft" }))
        {
            id = league.Id;
            await league.Change(L =>
            {
                if (L.Offseason!.Draft.LotteryHeld == false) Drafts.HoldLottery(L);
                Drafts.StartClock(L, _now);
                return true;
            });
            // A team a few picks down, so there are others to wait for.
            mine = await league.Read(L => L.Offseason!.Draft.Picks[4].TeamId);
            await league.ClaimTeam(mine);
            for (var i = 0; i < 400 && await league.Read(L => Drafts.OnTheClock(L)!.TeamId != mine); i++)
            {
                _now += 5_000;
                await league.RunDraftClock();
            }
            Assert.StartsWith("You're on the clock: round 1", (await league.Notices())[0].Text);
            _now += 1_000;
            left = await league.Read(L => L.Offseason!.Draft.Clock!.Deadline - _now);
            Assert.True(left > 0);
            await league.MarkRead();
        }
        _now += 86_400_000;
        using (var league = _saves.Open(id))
        {
            // A day later it's still this team's pick, with the time that was left.
            await league.RunDraftClock();
            Assert.Equal(mine, await league.Read(L => Drafts.OnTheClock(L)!.TeamId));
            await league.Change(L =>
            {
                Drafts.PauseClock(L, _now, false);
                return true;
            });
            Assert.Equal(left, await league.Read(L => L.Offseason!.Draft.Clock!.Deadline - _now));
            for (var i = 0; i < 2000 && (await league.Overview()).OffseasonStage == "draft"; i++)
            {
                _now += 200_000;
                await league.RunDraftClock();
            }
            Assert.Equal("re-sign", (await league.Overview()).OffseasonStage);
            Assert.StartsWith("The draft is complete", (await league.Notices())[0].Text);
        }
    }

    [Fact]
    public async Task ALeagueComesOverFromTheWebsite()
    {
        var file = File.ReadAllBytes(RoundTripTests.Fixture("league.json.gz"));
        var import = LeagueImport.Read(file);
        Assert.Contains(import.Managed, t => t.Id == "HAL");
        var roster = import.League.Teams["HAL"].Roster.ToList();
        using var league = _saves.Import(import, "HAL", "From the site");
        Assert.Equal(new[] { "HAL" }, await league.Read(L => L.Teams.Values().Where(t => t.Controller.Kind == "human").Select(t => t.Id).ToArray()));
        Assert.Equal(roster, await league.Read(L => L.Teams["HAL"].Roster.ToList()));
        Assert.Equal("From the site", (await league.Overview()).Name);
        Assert.Equal("done", (await league.Advance(AdvanceTarget.Until(AdvanceTarget.NextSeason))).Status);
        Assert.Equal("done", (await league.Advance(AdvanceTarget.For(10))).Status);

        Assert.Throws<SaveException>(() => LeagueImport.Read(new byte[] { 1, 2, 3 }));
        Assert.Throws<SaveException>(() => LeagueImport.Read(file.Take(5000).ToArray()));
        Assert.Throws<SaveException>(() => LeagueImport.Read(LeagueFile.Pack("{\"teams\":{}}")));
        Assert.Throws<SaveException>(() => LeagueImport.Read(File.ReadAllBytes(RoundTripTests.Fixture("bare.json"))));
        Assert.Throws<InvalidOperationException>(() => _saves.Import(LeagueImport.Read(file), "nobody"));
    }

    [Fact]
    public async Task ADamagedSaveFallsBackToTheOneBefore()
    {
        string id, before;
        using (var league = Opening())
        {
            id = league.Id;
            await league.Flush();
            before = await Text(league);
            await league.ReleaseTeam();
        }
        var save = File.ReadAllBytes(Save(id));
        foreach (var damaged in new[] { save.Take(save.Length / 2).ToArray(), Array.Empty<byte>(), new byte[5000] })
        {
            File.WriteAllBytes(Save(id), damaged);
            Assert.NotNull(_saves.List().Single().About);
            using var league = _saves.Open(id);
            Assert.Equal(before, await Text(league));
        }
        // With both gone, it's listed with what's wrong, and nothing else suffers.
        File.WriteAllBytes(Save(id), new byte[10]);
        File.WriteAllBytes(Save(id, "league.bak"), new byte[10]);
        using var other = Opening("QUE");
        Assert.Equal(2, _saves.List().Count);
        Assert.Contains("damaged", _saves.List().Single(s => s.Id == id).Problem);
        Assert.Contains("damaged", Assert.Throws<SaveException>(() => _saves.Open(id)).Message);
    }

    [Fact]
    public void ALeagueThatCantBeKeptIsntStarted()
    {
        File.WriteAllText(_path, "in the way");
        try
        {
            Assert.Contains("couldn't be saved", Assert.Throws<SaveException>(() => Opening()).Message);
        }
        finally
        {
            File.Delete(_path);
        }
    }

    [Fact]
    public async Task ACrashWhileSavingLosesNoLeague()
    {
        string id, before;
        using (var league = Opening())
        {
            id = league.Id;
            await league.Advance(AdvanceTarget.For(2));
            before = await Text(league);
        }
        // Half a save that never took the old one's place, and half a box score.
        File.WriteAllBytes(Save(id, "league.new"), new byte[100]);
        using (var games = new FileStream(Save(id, "games-2026.dat"), FileMode.Append)) games.Write(new byte[] { 200, 0, 0, 0, 90, 1, 0, 0, 7, 7 });
        using (var league = _saves.Open(id))
        {
            Assert.Equal(before, await Text(league));
            Assert.Equal("done", (await league.Advance(AdvanceTarget.For(2))).Status);
            await league.Flush();
            foreach (var g in await league.Read(L => L.Schedule.Where(g => g.Result != null).Select(g => g.Id).ToList())) Assert.NotNull(await league.BoxScore(2026, g));
        }
        using (_saves.Open(id)) { }
    }

    [Fact]
    public async Task AFullDiskIsReportedAndTriedAgain()
    {
        using var league = Opening();
        await league.Flush();
        using (new FileStream(Save(league.Id), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await league.Advance(AdvanceTarget.For(1));
            await Assert.ThrowsAsync<SaveException>(league.Flush);
            Assert.NotNull(league.SaveProblem);
        }
        await league.Flush();
        Assert.Null(league.SaveProblem);
        Assert.Equal(1, _saves.List().Single().About!.Season - 2025);
        Assert.NotNull(await league.BoxScore(2026, await league.Read(L => L.Schedule.First(g => g.Result != null).Id)));
    }

    [Fact]
    public async Task LeaguesAreCopiedRenamedAndDeleted()
    {
        string id;
        using (var league = Opening())
        {
            id = league.Id;
            await league.Advance(AdvanceTarget.For(1));
            Assert.Contains("open already", Assert.Throws<SaveException>(() => _saves.Open(id)).Message);
            Assert.Throws<SaveException>(() => _saves.Delete(id));
        }
        _now += 1000;
        var copy = _saves.Copy(id, "Before the big trade");
        Assert.Equal(new[] { "Before the big trade", "My league" }, _saves.List().Select(s => s.About!.Name));
        using (var league = _saves.Open(copy))
        {
            Assert.Equal(1, (await league.Overview()).Day);
            Assert.NotNull(await league.BoxScore(2026, await league.Read(L => L.Schedule.First(g => g.Result != null).Id)));
            await league.Advance(AdvanceTarget.For(1));
        }
        using (var league = _saves.Open(id)) Assert.Equal(1, (await league.Overview()).Day);
        _saves.Rename(id, "The first");
        Assert.Contains("The first", _saves.List().Select(s => s.About!.Name));
        Assert.Throws<InvalidOperationException>(() => _saves.Rename(id, " a "));
        _saves.Delete(id);
        Assert.Equal(copy, _saves.List().Single().Id);
        foreach (var bad in new[] { id, "", "..", "../..", "a/b" }) Assert.Throws<SaveException>(() => _saves.Delete(bad));
        Assert.True(Directory.Exists(_path));
    }

    [Fact]
    public void OldSavesAreBroughtUpToDateAndNewerOnesRefused()
    {
        var league = LeagueMaker.Create(new NewLeague { Seed = 3, Start = "season" });
        var file = SaveFile.Pack(new SaveAbout { Name = "Old" }, LeagueFile.ToJson(league).Replace("\"phase\":", "\"stageOfYear\":"), new SaveExtras());
        Assert.Throws<SaveException>(() => SaveFile.Unpack(file));
        // As if saves had since moved on twice.
        var upgrades = new List<Func<string, string>> { x => x.Replace("\"stageOfYear\":", "\"phase\":"), x => x.Replace("\"day\":0,", "\"day\":7,") };
        var (about, now, _) = SaveFile.Unpack(file, 3, upgrades);
        Assert.Equal((3, "regular-season", 7), (about.Format, now.Phase, now.Day));

        var newer = SaveFile.Pack(new SaveAbout { Name = "New", Format = SaveFile.Format + 1 }, LeagueFile.ToJson(league), new SaveExtras());
        Assert.Contains("newer version", Assert.Throws<SaveException>(() => SaveFile.Unpack(newer)).Message);
    }
}
