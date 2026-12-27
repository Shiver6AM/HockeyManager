using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>The draft, the scouts, the fantasy draft and the league's rules, as the screens use them.</summary>
public sealed class DraftPageTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-draft-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public DraftPageTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague MakeLeague(string start, bool fantasy = false) => _saves.Create(new NewLeague { Seed = 9, Name = "Draft", Start = start, Fantasy = fantasy }, "HAL");

    [Fact]
    public async Task TheDraftIsHeldPickByPick()
    {
        using var league = MakeLeague("draft");
        var page = await league.Draft();
        Assert.True(page is { On: true, Over: false, Current: 0 });
        Assert.Equal(7 * 32, page.Picks.Count);
        Assert.True(page.Class.Count >= page.Picks.Count);
        Assert.Contains(page.Class, r => r.Rank == 1);
        Assert.All(page.Class.Where(r => !r.Player.Scouted), r => Assert.True(r.Player is { Overall: 0, Grade: "", Ratings.Length: 0 }));
        Assert.NotEmpty(page.Own);

        // The player's list, in their order. Whoever isn't in the class stays off it.
        var wanted = page.Class.Where(r => r.Player.Scouted).Take(3).Select(r => r.Player.Id).Reverse().ToList();
        await league.SetDraftList(wanted.Append("nobody").ToList());
        Assert.Equal(wanted, (await league.Draft()).MyList);

        // Nobody picks out of turn.
        await league.RunDraft(DraftMove.ToMe);
        page = await league.Draft();
        Assert.True(page.MyTurn && page.LotteryHeld && page.Deadline != null);
        Assert.All(page.Picks.Take(page.Current), p => Assert.True(p.Player != null && !p.Mine));
        await league.RunDraft(DraftMove.Pause);
        Assert.NotNull((await league.Draft()).Paused);
        await league.RunDraft(DraftMove.Resume);
        var mine = page.Class[0].Player.Id;
        var at = page.Current;
        await league.MakePick(mine);
        page = await league.Draft();
        Assert.Equal(at + 1, page.Current);
        Assert.Equal(mine, page.Picks[at].Player!.Id);
        Assert.DoesNotContain(page.Class, r => r.Player.Id == mine);
        if (!page.MyTurn) await Assert.ThrowsAsync<InvalidOperationException>(() => league.MakePick(page.Class[0].Player.Id));

        // The scouts finish it, and the week before free agency begins.
        await league.RunDraft(DraftMove.Finish);
        page = await league.Draft();
        Assert.True(page is { On: false, Over: true });
        Assert.Equal("re-sign", (await league.Overview()).OffseasonStage);
        Assert.All(page.Picks, p => Assert.NotNull(p.Player));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetDraftList(wanted));
    }

    [Fact]
    public async Task ScoutsGoWhereTheyAreSent()
    {
        using var league = MakeLeague("season");
        var page = await league.Scouts();
        Assert.NotEmpty(page.Scouts);
        Assert.NotEmpty(page.Pool);
        Assert.Equal(8, page.Regions.Count);
        Assert.All(page.Scouts, s => Assert.True(s.Knows.Length == 8 && s.Best > 0));
        Assert.True(page.CanFollow && page.Window is { NextSeason: false });
        var draft = await league.Draft();
        Assert.True(draft is { On: false, Over: false } && draft.Class.Count > 100 && draft.MyPicks.Count > 0);
        Assert.Equal(draft.Class.Count, page.Regions.Sum(r => r.Prospects));

        var scout = page.Scouts[0].Id;
        await league.AssignScout(scout, "sweden");
        Assert.Equal("sweden", (await league.Scouts()).Scouts[0].RegionId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.AssignScout(scout, "mars"));

        var two = draft.Class.GroupBy(r => r.LeagueName).First(g => g.Count() > 1).Take(2).Select(r => r.Player.Id).ToList();
        await league.FollowProspects(scout, two);
        Assert.Equal(two, (await league.Scouts()).Scouts[0].Following.Select(x => x.Player.Id));
        Assert.Equal(2, (await league.Draft()).Class.Count(r => r.FollowedBy.Count == 1));

        await league.PlanTrips(scout, new (double, string, IReadOnlyList<string>?)[] { (2, "russia", null), (3, "players", two), (1, "auto", null) });
        var trips = (await league.Scouts()).Scouts[0];
        Assert.Equal("russia", trips.RegionId);
        Assert.Equal(new[] { true, false, false }, trips.Trips.Select(t => t.Now));
        Assert.Equal(two, trips.Trips[1].Players.Select(p => p.Id));
        await league.Advance(AdvanceTarget.For(16));
        var then = (await league.Scouts()).Scouts[0];
        Assert.True(then.Trips[0].Done && then.Trips[1].Now && then.Following.Count == 2);
        await league.PlanTrips(scout, Array.Empty<(double, string, IReadOnlyList<string>?)>());
        Assert.Empty((await league.Scouts()).Scouts[0].Trips);
    }

    [Fact]
    public async Task AFantasyDraftFillsEveryTeam()
    {
        using var league = MakeLeague("season", true);
        var page = (await league.Fantasy())!;
        Assert.True(page is { Started: false, Done: false, Rounds: 23 } && page.Players.Count >= page.Picks.Count && page.Mine.Count == 0);
        await league.RunFantasy();
        page = (await league.Fantasy())!;
        Assert.True(page.MyTurn);
        var man = page.Players.First(r => r.Problem == null).Player.Id;
        var next = page.Players.Last(r => r.Player.Id != man).Player.Id;
        await league.FantasyList(new[] { next });
        await league.FantasyPick(man);
        page = (await league.Fantasy())!;
        Assert.Equal(man, Assert.Single(page.Mine).Id);
        Assert.Equal(next, page.MyList.FirstOrDefault() ?? next);
        await league.FantasyAuto(true);
        page = (await league.Fantasy())!;
        Assert.True(page.Done);
        Assert.Equal("training-camp", (await league.Overview()).OffseasonStage);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.FantasyPick(man));
    }

    [Fact]
    public async Task TheLeaguesRulesCanBeChanged()
    {
        using var league = MakeLeague("season");
        var rules = await league.Rules();
        Assert.True(rules is { Play: true, Easiest: "rookie", Shortest: 5 } && rules.DeadlineDay == rules.UsualDeadline);
        await league.SetDeadline(100);
        await league.SetPlaying(true, "allstar", 10);
        rules = await league.Rules();
        Assert.True(rules is { DeadlineDay: 100, Play: true, Easiest: "allstar", Shortest: 10 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetDeadline(0));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetDeadline(9999));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetPlaying(true, "impossible", 5));
        await league.SetDeadline(null);
        Assert.Equal(rules.UsualDeadline, (await league.Rules()).DeadlineDay);
    }
}
