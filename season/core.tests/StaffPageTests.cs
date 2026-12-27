using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>Who works for the player's team, what the skills coaches do, and the owner's money.</summary>
public sealed class StaffPageTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-staff-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public StaffPageTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague Opening() => _saves.Create(new NewLeague { Seed = 9, Name = "Staff", Start = "season" }, "HAL");

    [Fact]
    public async Task EverybodyIsThereAndCostsWhatTheySay()
    {
        using var league = Opening();
        var page = await league.TeamStaff();
        Assert.True(page.Mine);
        var all = page.Bench.Concat(page.Teachers).Concat(page.Scouts).Where(s => s.Id != "").ToList();
        Assert.Equal(page.Payroll, all.Sum(s => s.Salary));
        Assert.Equal(new[] { "coach", "trainer" }, page.Bench.Select(s => s.Kind));
        Assert.Equal("head-scout", page.Scouts[0].Kind);
        foreach (var kind in new[] { "coach", "trainer", "skills", "goalie", "head-scout", "scout" }) Assert.Contains(page.Pool, s => s.Kind == kind);
        Assert.All(all.Concat(page.Pool), s => Assert.True(s.Name != "" && s.Note != "" && s.Rating > 0));
        Assert.Equal(4, page.Plays.Count);
        // Somebody else's staff can be looked at, but who's on the market is our business.
        var them = await league.TeamStaff("QUE");
        Assert.False(them.Mine);
        Assert.Empty(them.Pool);
        Assert.NotEmpty(them.Coaches);
    }

    [Fact]
    public async Task ANewCoachTakesTheOldOnesPlace()
    {
        using var league = Opening();
        var page = await league.TeamStaff();
        var (old, next) = (page.Bench[0], page.Pool.First(s => s.Kind == "coach"));
        Assert.Equal(old.Settlement, await league.HireStaff(next.Id));
        page = await league.TeamStaff();
        Assert.Equal(next.Name, page.Bench[0].Name);
        Assert.Contains(page.Pool, s => s.Id == old.Id);
        var goalies = page.Teachers.Single(s => s.Kind == "goalie");
        Assert.Equal(goalies.Settlement, await league.HireStaff(page.Pool.First(s => s.Kind == "goalie").Id));
    }

    [Fact]
    public async Task ThereAreOnlySoManySkillsCoaches()
    {
        using var league = Opening();
        var page = await league.TeamStaff();
        for (var n = page.Coaches.Count(c => c.Him.Kind == "skills"); n < 3; n++)
        {
            Assert.Contains(page.Teachers, s => s.Kind == "skills" && s.Id == "");
            await league.HireStaff(page.Pool.First(s => s.Kind == "skills").Id);
            page = await league.TeamStaff();
        }
        Assert.DoesNotContain(page.Teachers, s => s.Id == "");
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.HireStaff(page.Pool.First(s => s.Kind == "skills").Id));
        var gone = page.Teachers[0];
        Assert.Equal(gone.Settlement, await league.ReleaseStaff(gone.Id));
        Assert.DoesNotContain((await league.TeamStaff()).Teachers, s => s.Id == gone.Id);
        // Scouts come and go too.
        var scout = page.Pool.First(s => s.Kind == "scout");
        await league.HireStaff(scout.Id);
        Assert.Contains((await league.TeamStaff()).Scouts, s => s.Id == scout.Id);
        await league.ReleaseStaff(scout.Id);
        Assert.DoesNotContain((await league.TeamStaff()).Scouts, s => s.Id == scout.Id);
    }

    [Fact]
    public async Task ACoachWorksOnWhatHeIsTold()
    {
        using var league = Opening();
        var coach = (await league.TeamStaff()).Coaches[0];
        Assert.True(coach.Auto);
        Assert.InRange(coach.Working.Count, 1, coach.Most);
        var pupils = await league.Pupils(coach.Him.Id);
        var (first, second) = (pupils[0], pupils.First(p => p.With == null && p != pupils[0]));
        var skill = first.Skills.OrderByDescending(s => s.Pace).First();
        await league.SetCoachPlan(coach.Him.Id, false, new[] { (first.Player.Id, skill.Id), (second.Player.Id, "auto") });
        coach = (await league.TeamStaff()).Coaches[0];
        Assert.False(coach.Auto);
        Assert.Equal(2, coach.Told.Count);
        var at = coach.Working.Single(w => w.Player.Id == first.Player.Id);
        Assert.Equal((skill.Id, skill.Label, skill.Value, skill.Pace), (at.Skill, at.Label, at.Value, at.Pace));
        await league.Advance(AdvanceTarget.For(5));
        Assert.True((await league.TeamStaff()).Coaches[0].Working.Single(w => w.Player.Id == first.Player.Id).Progress > 0);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetCoachPlan(coach.Him.Id, false, new[] { (first.Player.Id, "auto"), (first.Player.Id, "auto") }));
    }

    [Fact]
    public async Task TheBooksAddUp()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(30));
        var page = await league.TeamStaff();
        var b = page.Books!;
        Assert.True(b.HomeGames > 0);
        Assert.InRange(b.Crowd, 5000, StaffPage.Capacity);
        Assert.Equal(b.Gate + b.Media + b.Sponsorship - b.Salaries - b.Staff - b.Operations, b.Made, 3);
        Assert.InRange(page.Confidence, 0, 100);
        Assert.NotEqual("", page.Goal);
    }
}
