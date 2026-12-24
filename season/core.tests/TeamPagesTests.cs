using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>A team's other pages, a player's, and what a manager can do there.</summary>
public sealed class TeamPagesTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-team-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public TeamPagesTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague Opening() => _saves.Create(new NewLeague { Seed = 9, Name = "Pages", Start = "season" }, "HAL");

    private static async Task<string> Another(LocalLeague league) => (await league.Teams()).First(t => !t.Mine).Team.Id;

    [Fact]
    public async Task ContractsRunSeasonBySeason()
    {
        using var league = Opening();
        var team = await league.Team("HAL");
        var page = await league.TeamContracts("HAL");
        Assert.Equal(7, page.Seasons.Count);
        Assert.Equal(team.Players.Count, page.Players.Count);
        Assert.Equal(team.Payroll, page.Cap[0].Salaries + page.Cap[0].Dead, 0);
        Assert.Equal(team.SalaryCap, page.Cap[0].Cap);
        foreach (var r in page.Players)
        {
            // His salary for as long as he's signed, then what he becomes, then nothing.
            var left = (int)r.Player.YearsLeft;
            Assert.Equal(Math.Min(left, 7), r.Years.Count(y => y.Kind == DealYear.Contract && y.Salary == r.Player.Salary));
            if (left < 7) Assert.Equal(r.Player.ExpiresAs == "RFA" ? DealYear.Rfa : DealYear.Ufa, r.Years[left].Kind);
            Assert.All(r.Years.Skip(left + 1), y => Assert.Equal((null, DealYear.None), y));
            Assert.Equal(left == 1, r.CanExtend);
            Assert.NotNull(r.Interest);
        }
        // Another team's players don't say how they feel about it.
        Assert.All((await league.TeamContracts(await Another(league))).Players, r => Assert.True(r.Interest == null && !r.CanExtend));
    }

    [Fact]
    public async Task ProspectsTrendsAndRecordsFollowTheSeason()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(40));
        var team = await league.Team("HAL");
        var prospects = await league.TeamProspects("HAL");
        Assert.Equal(team.Players.Where(p => p.Farm).Select(p => p.Id).OrderBy(x => x), prospects.Where(p => !p.Unsigned).Select(p => p.Player.Id).OrderBy(x => x));
        Assert.Contains(prospects, p => p.Unsigned && p.Club.Length > 0 && p.LeagueName.Length > 0);
        Assert.Contains(prospects, p => p.Gp > 0);

        var trends = await league.TeamTrends("HAL");
        var games = (int)team.Record.Gp;
        foreach (var line in new[] { trends.Points, trends.Average, trends.InLine, trends.For, trends.Against, trends.PowerPlay, trends.PenaltyKill }) Assert.Equal(games, line.Count);
        Assert.Equal(team.Record.Pts, trends.Points[^1]);
        Assert.Equal(82, trends.Games);
        Assert.InRange(trends.Season.PpRank, 1, 32);
        Assert.Equal(team.Record.Gp, trends.Season.Games);
        Assert.InRange(trends.PowerPlay[^1]!.Value, 0, 100);

        var season = (await league.Overview()).Season;
        var records = await league.TeamRecords("HAL");
        Assert.Equal(records.Skaters.OrderByDescending(r => r.P).Select(r => r.P), records.Skaters.Select(r => r.P));
        Assert.Equal(team.Players.Max(p => p.Skater?.P ?? 0), records.Best.Where(r => r.Season == season).Max(r => r.P));
        Assert.All(records.Goalies, r => Assert.Equal("G", r.Player.Pos));
    }

    [Fact]
    public async Task APlayersPageHasHisYearsAndHisGames()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(70));
        var top = (await league.Team("HAL")).Players.Where(p => !p.Goalie && p.Injury == null).OrderByDescending(p => p.Skater?.P ?? 0).First();
        var page = (await league.PlayerPage(top.Id))!;
        Assert.True(page.Mine && page.CanSend && page.CanRelease && !page.CanCallUp && !page.CanSign);
        Assert.Contains(page.Plays, p => p.StartsWith("Line ") || p.StartsWith("Pair "));
        Assert.Equal(1, page.TeamRank);
        Assert.Equal(top.Skater!.P, page.Career[0].Skater!.P);
        Assert.Null(page.Career[0].Overall); // (it isn't over)
        Assert.Equal(6, page.Games.Count);
        Assert.Contains(page.Games, g => g.Played && g.Toi > 0);
        Assert.All(page.Games, g => Assert.True(g.Game.Played && g.Game.Has("HAL")));
        Assert.NotNull(page.SeasonLabel);
        Assert.InRange(page.SeasonParts.Sum(p => p.Weight), 0.5, 1.01);
        Assert.NotEmpty(page.Could);
        Assert.NotNull(page.Interest);
        Assert.Null(await league.PlayerPage("nobody"));

        // Another team's player: nothing can be done with him.
        var theirs = (await league.PlayerPage((await league.Team(await Another(league))).Players[0].Id))!;
        Assert.False(theirs.Mine || theirs.CanSend || theirs.CanRelease || theirs.CanExtend);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.Release(theirs.Player.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SendDown(theirs.Player.Id));
    }

    [Fact]
    public async Task AManagerSendsMenUpAndDownAndLetsThemGo()
    {
        using var league = Opening();
        var team = await league.Team("HAL");
        var kid = team.Players.Where(p => !p.Farm && !p.Goalie && p.Age <= 22).OrderBy(p => p.Overall).FirstOrDefault() ?? team.Players.Where(p => !p.Farm && !p.Goalie).OrderBy(p => p.Overall).First();
        var said = await league.SendDown(kid.Id);
        var now = (await league.Player(kid.Id))!;
        Assert.True(now.Farm || now.OnWaivers);
        Assert.Contains(now.Farm ? "goes to" : "waivers", said);
        var farm = (await league.Team("HAL")).Players.Where(p => p.Farm && !p.Goalie && p.Injury == null).OrderBy(p => p.Salary).First();
        await league.CallUp(farm.Id);
        Assert.False((await league.Player(farm.Id))!.Farm);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.CallUp(farm.Id));

        var prospect = (await league.TeamProspects("HAL")).First(p => p.Unsigned).Player.Id;
        await league.SignProspect(prospect, true);
        Assert.True((await league.Player(prospect))! is { Farm: true, EntryLevel: true });

        var paid = team.Players.Where(p => p.YearsLeft > 1 && p.Id != kid.Id && p.Id != farm.Id).OrderByDescending(p => p.Salary).First();
        var cost = (await league.PlayerPage(paid.Id))!.Buyout!.Value;
        await league.Release(paid.Id);
        Assert.Null((await league.Player(paid.Id))!.Team);
        var dead = Assert.Single((await league.TeamContracts("HAL")).Dead);
        Assert.Equal((paid.Name, cost.PerSeason), (dead.Name, dead.Amount));
        // The lines still have a team in them.
        await league.Advance(AdvanceTarget.For(5));
        Assert.Equal("done", league.Progress!.Status);
    }

    [Fact]
    public async Task AnExtensionIsTalkedOver()
    {
        using var league = Opening();
        var man = (await league.TeamContracts("HAL")).Players.First(r => r.CanExtend && !r.Player.Farm).Player;
        var terms = await league.ExtensionTerms(man.Id);
        Assert.Equal(8, terms.Estimates.Count);
        Assert.Equal(3, terms.AttemptsLeft);
        var low = await league.OfferExtension(man.Id, 800_000, 1);
        Assert.True(!low.Accepted && low.Message.Length > 0 || man.Overall < 65);
        // Paid well over what he asks, he signs, if there's the room.
        try
        {
            var yes = await league.OfferExtension(man.Id, terms.AskSalary * 1.4, terms.AskYears);
            Assert.True(yes.Accepted, yes.Message);
            Assert.Equal(terms.AskYears, (await league.Player(man.Id))!.NextYears);
            Assert.False((await league.PlayerPage(man.Id))!.CanExtend);
        }
        catch (InvalidOperationException e)
        {
            Assert.Contains("cap", e.Message);
        }
    }
}
