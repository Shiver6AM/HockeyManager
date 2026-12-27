using System.Text.RegularExpressions;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>A pro career: how it begins, its skill web, the coach, and a whole season and summer of it.</summary>
public sealed class CareerTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-careers-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;
    private readonly ITestOutputHelper _out;

    public CareerTests(ITestOutputHelper output)
    {
        (_saves, _out) = (new SaveFolder(_path, () => 1_790_000_000_000), output);
        SynchronizationContext.SetSynchronizationContext(null);
    }

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private static NewCareer Someone(string pos = "C", string type = "Two-Way", double seed = 11, string? team = "HAL") =>
        new() { FirstName = " Sam ", LastName = "Holloway", Pos = pos, Archetype = type, Seed = seed, TeamId = team };

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..");

    [Fact]
    public void TheWebHangsTogether()
    {
        Assert.Equal(280, SkillWeb.Nodes.Count);
        Assert.Equal(40, SkillWeb.Nodes.Count(n => n.IsKey));
        // Every keystone and skill that works can be reached from every start.
        foreach (var start in SkillWeb.Regions.Select(r => r.Start))
            foreach (var n in SkillWeb.Nodes.Where(n => n.Works && n.Kind != "start")) Assert.NotNull(SkillWeb.Road(new List<string> { start.Id }, n));
        Assert.Equal(40, SkillWeb.Nodes.Count(n => n.IsKey && n.Works));
        Assert.All(SkillWeb.Nodes.Where(n => n.Kind == "small"), n => Assert.False(string.IsNullOrEmpty(n.Does)));
        // The match has a rule for each it's told of, and tells of none the web hasn't got.
        var there = Regex.Match(File.ReadAllText(Path.Combine(Root(), "match", "core", "Sim", "Skills.cs")), @"public enum Skill\s*\{(.*?)\n    \}", RegexOptions.Singleline).Groups[1].Value;
        var names = Regex.Matches(Regex.Replace(there, "//.*", ""), @"\b[A-Z]\w+(?=,)").Select(m => Regex.Replace(m.Value, "(?<!^)([A-Z])", "-$1").ToLowerInvariant()).ToHashSet();
        names.Remove("known"); // what the other man has, for Played With Him
        names.Remove("referees"); // how he stands with them, which nobody buys
        foreach (var s in Callings.Kinds.SelectMany(k => k.Skills).Where(s => s.Match != null)) Assert.True(names.Remove(s.Match!), s.Name); // (nor these)
        Assert.Equal(names.OrderBy(x => x), SkillWeb.Nodes.Where(n => n.Match != null).Select(n => n.Match!).Distinct().OrderBy(x => x));
    }

    [Fact]
    public void KeystonesCostMoreEachTimeAndRoadsGoRoundThem()
    {
        var keys = SkillWeb.Nodes.Where(n => n.IsKey).Take(3).Select(n => n.Id).ToList();
        Assert.Equal(1 + 2 + 3, SkillWeb.Cost(keys));
        var road = SkillWeb.Road(new List<string> { "wheels.s" }, SkillWeb.Find("wheels.k2")!)!;
        Assert.Equal("wheels.k2", road[^1].Id);
        Assert.Equal(1, road.Count(n => n.IsKey));
    }

    /// <summary>A scene is filmed with him in it, also on the nights he sits or is hurt.</summary>
    [Fact]
    public void HeIsDressedForEveryScene()
    {
        foreach (var (how, trust, hurt) in new[] { ("dressed", 100, false), ("sitting", 0, false), ("hurt", 50, true) })
        {
            var league = LeagueMaker.Create(new NewLeague { Seed = 11, Start = "season" });
            LeagueYear.Ensure(league);
            Careers.Begin(league, Someone());
            (league.Career!.Stage, league.Career.Trust) = ("season", trust);
            var me = Careers.Me(league);
            if (hurt) me.Injury = new Injury { Type = "Knee", Severity = "major", DaysLeft = 20, SinceDay = 0 };
            Rosters.PrepareForGame(league, league.Teams["HAL"]);
            Assert.True(PlayedGames.Dressed(league.Teams["HAL"]).Contains(me.Id) == (how == "dressed"), how);
            var home = Regex.Match(PlayedGames.Scene(league), "\"home\":\\{.*?\"away\":\\{", RegexOptions.Singleline).Value;
            var lines = Regex.Match(home, "\"lines\":\\{.*", RegexOptions.Singleline).Value;
            Assert.True(lines.Contains($"\"{me.Id}\""), how);
        }
    }

    [Fact]
    public void HeComesToCampTheLastOfThem()
    {
        var league = LeagueMaker.Create(new NewLeague { Seed = 11, Start = "season" });
        LeagueYear.Ensure(league);
        Careers.Begin(league, Someone());
        var me = Careers.Me(league);
        var team = league.Teams["HAL"];
        Assert.Equal(("Sam", "Holloway", "HAL", 20.0), (me.FirstName, me.LastName, me.TeamId, Ratings.Age(me, league.Season)));
        var others = Farm.ActiveRoster(league, team).Where(p => p.Id != me.Id && p.Pos is not ("G" or "D")).Select(Ratings.Overall).OrderByDescending(x => x).ToList();
        Assert.True(Ratings.Overall(me) < others[11], $"{Ratings.Overall(me)} of {others[11]}");
        Assert.InRange(others[11] - Ratings.Overall(me), 1, 3);
        Assert.Equal(Farm.ActiveMax, Farm.ActiveRoster(league, team).Count);
        Assert.Equal("L3", Careers.Spot(league, team));
        Assert.All(league.Teams.Values(), t => Assert.Equal("ai", t.Controller.Kind));
        Assert.Throws<InvalidOperationException>(() => Careers.Begin(LeagueMaker.Create(new NewLeague { Seed = 1, Start = "season" }), Someone("D", "Sniper")));
    }

    [Fact]
    public async Task PointsAreSpentAndGivenBack()
    {
        using var league = _saves.Begin(Someone());
        var page = await league.MyCareer();
        Assert.Equal((1, Careers.StartPoints), (page.Level, page.Points));
        var before = page.Me.Skater!;
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => league.TakeSkill("shutdown.k2"));
        await league.TakeSkill("shutdown.h1");
        page = await league.MyCareer();
        Assert.Equal(Careers.StartPoints - 2, page.Points);
        var gained = Enumerable.Range(0, 10).Select(k => (SkaterRating)k).Sum(k => page.Me.Skater![k] - before[k]);
        Assert.Equal(2 * page.Career.Taken.Count(id => SkillWeb.Find(id)!.Rating != null), gained);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => league.GiveSkillBack("shutdown.a")); // (the other hangs on it)
        await league.GiveSkillBack("shutdown.h1");
        await league.GiveSkillBack("shutdown.a");
        page = await league.MyCareer();
        Assert.Equal((Careers.StartPoints, 1.0), (page.Points, page.Career.Back));
        Assert.Equal(before.Checking, page.Me.Skater!.Checking);
    }

    [Fact]
    public async Task HisGameIsHisAndTheMatchIsToldOfHisSkills()
    {
        using var league = _saves.Begin(Someone());
        await league.TakeSkill("shutdown.a");
        var setup = await league.CareerGame();
        Assert.Contains("\"people\":[{\"side\":\"home\",\"name\":\"Holloway\",\"playerId\":\"you\"}]", setup);
        Assert.Single(Regex.Matches(setup, "\"referees\":")); // (stars have skills as well, but only he has a name with the referees)
        // He's asked for the same thing however often he looks.
        Assert.Equal((await league.MyCareer()).Job!.Text, (await league.MyCareer()).Job!.Text);
        Assert.Equal("camp", (await league.MyCareer()).Next);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => league.Advance(AdvanceTarget.For(1)));
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => league.ClaimTeam("HAL"));
    }

    /// <summary>His page, once he's said the least he can to whoever is waiting.</summary>
    private static async Task<CareerPage> Answered(LocalLeague league)
    {
        var page = await league.MyCareer();
        while (page.Next == "scene")
        {
            await league.AnswerScene(page.Scene!.Answers.FindLastIndex(a => a.Text != "" && !a.Cannot));
            page = await league.MyCareer();
        }
        return page;
    }

    /// <summary>A season and a summer, and into the next one, without playing any of it.</summary>
    [Theory]
    [InlineData("C", "Two-Way", 11)]
    [InlineData("D", "Shutdown D", 12)]
    [InlineData("RW", "Sniper", 13)]
    public async Task AWholeSeasonOfIt(string pos, string type, double seed)
    {
        using var league = _saves.Begin(Someone(pos, type, seed, null));
        for (var i = 0; i < Careers.CampGames; i++) await league.CareerOn();
        var page = await Answered(league);
        Assert.Equal("season", page.Career.Stage);
        var presses = 0;
        var (played, sat) = (0, 0);
        var levels = page.Level;
        while (page.Next != "review")
        {
            Assert.True(++presses < 130, page.NextText);
            var progress = await league.CareerOn(pos == "C" ? 1 : 6);
            Assert.Equal("done", progress!.Status);
            page = await Answered(league);
            if (page.Points > 0 && SkillWeb.Nodes.FirstOrDefault(n => Careers.Check(page.Career, n.Id, out _) != null && n.Name != "One Spot") is { } next) await league.TakeSkill(next.Id);
        }
        var games = page.Career.Games;
        (played, sat) = (games.Count(g => g.How == "simmed"), games.Count(g => g.How == "scratched"));
        _out.WriteLine($"{pos} {type}: {page.Team.City}, overall {page.Overall}, trust {page.Career.Trust}, level {page.Level}, {played} played, {sat} sat, {page.Season?.G}-{page.Season?.A}, last line {page.Career.Line}, presses {presses}");
        foreach (var x in page.Career.Story) _out.WriteLine($"  {x.Day}: {x.Text}");
        foreach (var x in games.Last(g => g.How == "simmed").Learned ?? new()) _out.WriteLine($"  {x.Text} {x.Xp}");
        Assert.InRange(played, 25, 82 + 28);
        Assert.InRange(page.Level - levels, 1, 7);
        // The summer: his contract is up, and he chooses.
        await league.CareerOn();
        page = await league.MyCareer();
        Assert.Equal(("scene", "summer"), (page.Next, page.Scene?.Id));
        page = await Answered(league);
        if (page.Next == "on")
        {
            await league.CareerOn();
            page = await league.MyCareer();
        }
        Assert.Equal("offers", page.Next);
        while (page.Career.Offers!.Count == 0)
        {
            await league.SleepOnIt();
            page = await league.MyCareer();
        }
        foreach (var o in page.Career.Offers!) _out.WriteLine($"  {o.TeamId} {o.Years} x {o.Salary} {o.Line}: {o.Pitch}");
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => league.CareerOn());
        var chosen = page.Career.Offers![^1];
        await league.AcceptOffer(page.Career.Offers.Count - 1);
        await league.CareerOn();
        page = await Answered(league);
        Assert.True(page.Next == "game", page.Next + " " + page.NextText);
        Assert.Equal((chosen.TeamId, chosen.Salary, chosen.Years), (page.Me.TeamId, page.Me.Contract!.Salary, page.Me.Contract.YearsLeft));
        Assert.Equal((21.0, 3.0), (page.Age, page.Career.Back));
        Assert.Single(page.Before);
        // It's all there when it's opened again.
        var id = league.Id;
        await league.Close();
        using var again = _saves.Open(id);
        Assert.Equal(page.Career.Xp, (await again.MyCareer()).Career.Xp);
    }
}
