using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>The long run (stage 7 of docs/pro-career-plan.md): becoming somebody else, the last years, and how it ends.</summary>
public sealed class EndingTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hgm-ending-" + Guid.NewGuid().ToString("N"));

    public EndingTests(ITestOutputHelper o) => _out = o;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static League Begun(int seed = 21)
    {
        var league = LeagueMaker.Create(new NewLeague { Seed = seed, Start = "season" });
        LeagueYear.Ensure(league);
        Careers.Begin(league, new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = seed, TeamId = "HAL", Archetype = "Sniper" });
        league.Career!.Stage = "season";
        return league;
    }

    private async Task<CareerPage> Until(LocalLeague league, Func<CareerPage, bool> so, Func<CareerPage, int>? sign = null, int most = 900)
    {
        for (var i = 0; ; i++)
        {
            var p = await league.MyCareer();
            if (so(p)) return p;
            Assert.True(i < most, $"it comes to that: {p.Year} {p.Label}, next {p.Next}");
            if (p.Next == "scene") await league.AnswerScene(Enumerable.Range(0, p.Scene!.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot));
            else if (p.Next == "offers")
            {
                var at = sign?.Invoke(p) ?? (p.Career.Offers!.Count > 0 ? 0 : -1);
                if (at < 0) await league.SleepOnIt();
                else await league.AcceptOffer(at);
            }
            else await league.CareerOn();
        }
    }

    [Fact]
    public void ScorerToChecker()
    {
        var league = Begun();
        var (c, me) = (league.Career!, Careers.Me(league));
        c.Xp = 60000;
        foreach (var n in SkillWeb.Nodes.Where(n => n.Rating != null)) if (Careers.Check(c, n.Id, out _) != null && c.Taken.Count < 12) Careers.Take(league, n.Id);
        var (points, taken, before, checking, shooting) = (Careers.PointsLeft(c), c.Taken.Count, Ratings.Overall(me), me.Skater!.Checking, me.Skater.Shooting);
        Assert.True(taken > 5);
        Assert.False(Becoming.Can(league)); // (not in the season)
        me.BirthYear = league.Season - 31;
        league.Phase = "offseason";
        league.Offseason = new OffseasonState { Stage = "re-sign" };
        Assert.True(Becoming.Can(league));
        Assert.Throws<InvalidOperationException>(() => Becoming.Become(league, me.Pos, "Sniper"));
        Assert.Throws<InvalidOperationException>(() => Becoming.Become(league, "D", "Shutdown D"));
        Becoming.Become(league, "LW", "Grinder");
        _out.WriteLine($"{before} -> {Ratings.Overall(me)}, points {points} -> {Careers.PointsLeft(c)}, checking {checking} -> {me.Skater.Checking}, shooting {shooting} -> {me.Skater.Shooting}; {c.Story.Last().Text}");
        Assert.Equal(("LW", "Grinder", 1), (me.Pos, me.Archetype, c.Taken.Count));
        Assert.Equal(Careers.LevelAt(c.Xp).Level - 1 + c.Extra, Careers.PointsLeft(c));
        Assert.InRange(before - Ratings.Overall(me), 2, 16);
        Assert.True(me.Skater.Checking - me.Skater.Shooting > checking - shooting + 5);
        Assert.False(Becoming.Can(league)); // (not again for years)
        Life.NewSeason(league);
        Assert.Contains(Life.Of(league).Effects, e => e.Kind == "learn");
    }

    /// <summary>He says it's the last one, plays it out, and it's over: with a count, and what became of them.</summary>
    [Fact]
    public async Task TheLastOne()
    {
        var saves = new SaveFolder(_dir);
        using var league = saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 5, TeamId = "HAL" });
        await league.Change(l => { Careers.Me(l).BirthYear -= 15; return true; });
        await Until(league, p => p.CanTell && p.Next == "game");
        await league.TellThem();
        var p = await Until(league, x => x.Next == "over");
        var e = p.Career.Ended!;
        var seen = p.Career.Life!.Choices.Select(x => x.Scene).ToList();
        _out.WriteLine($"{e.How} at {e.Age}: {e.Seasons} season, {e.Gp}gp {e.G}-{e.A}; {string.Join(" ", seen)}\n  " + string.Join("\n  ", e.Fates.Select(f => $"{f.Name} ({f.Was}): {f.Text}")));
        Assert.Equal(("chosen", 1.0), (e.How, e.Seasons));
        Assert.True(e.Gp > 20 && e.Fates.Count >= 1);
        Assert.Contains("last-morning", seen);
        Assert.Contains("last-time", seen);
        Assert.All(e.Fates, f => Assert.DoesNotContain("{", f.Text));
        Assert.Null(e.Raised);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.CareerOn());
        Assert.False(p.CanStop || p.CanTell || p.Types.Length > 0);
        // It's still over when it's opened again.
        var id = league.Id;
        league.Dispose();
        using var again = saves.Open(id);
        Assert.Equal("over", (await again.MyCareer()).Next);
    }

    /// <summary>He hadn't meant to: the season ends, and he finds that it was the last.</summary>
    [Fact]
    public async Task OneHeDidNotKnowWasTheLast()
    {
        using var league = new SaveFolder(_dir).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 6, TeamId = "HAL" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.StopPlaying());
        var p = await Until(league, x => x.Next == "review");
        Assert.True(p.CanStop);
        await league.StopPlaying();
        p = await league.MyCareer();
        Assert.Equal(("over", "chosen"), (p.Next, p.Career.Ended!.How));
        Assert.True(p.Spent.Count >= 1 || p.Career.Ended.Gp == 0);
    }

    /// <summary>At 38 there's one call, for two weeks at camp. It's a team that wins, or an empty rink.</summary>
    [Fact]
    public async Task OneMore()
    {
        var ends = new List<string>();
        foreach (var seed in new[] { 7, 8 })
        {
            using var league = new SaveFolder(Path.Combine(_dir, seed.ToString())).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = seed, TeamId = "HAL" });
            await league.Change(l => { Careers.Me(l).BirthYear -= 18; return true; });
            var tried = 0;
            var p = await Until(league, x => x.Career.Ended != null || tried > 0 && x.Year > tried && (x.Career.Life?.Choices.Any(k => k.Season == x.Year && k.Scene is "tryout" or "tryout-cut" or "last-cut") == true || x.Career.Games.Count(g => g.Season == x.Year && g.How != "camp") > 6), x =>
            {
                var at = x.Career.Offers!.FindIndex(o => o.Kind == "tryout");
                if (at >= 0) tried = x.Year;
                return at;
            }, 1200);
            Assert.True(tried > 0);
            Assert.Contains(p.Career.Life!.Choices, k => k.Season == p.Year && k.Scene is "tryout" or "tryout-cut");
            ends.Add($"{p.Career.Ended?.How ?? "made it"} {string.Join(" ", p.Career.Life!.Choices.TakeLast(3).Select(k => k.Scene))}: {p.Year} {string.Join(" | ", p.Career.Story.TakeLast(9).Select(s => s.Text))}");
        }
        foreach (var e in ends) _out.WriteLine(e);
    }

    /// <summary>A long career at one place hangs in its rafters, and the doctor can end one.</summary>
    [Fact]
    public void TheRaftersAndTheDoctor()
    {
        var league = Begun();
        var (c, me) = (league.Career!, Careers.Me(league));
        var life = Life.Of(league);
        me.Injury = new Injury { Type = "Concussion", Severity = "major", DaysLeft = 20, SinceDay = 0 };
        Body.Wear(league, "head", 95);
        life.Scene = new CareerMoment { Id = "if-mine", Who = new JsMap<string>() };
        var page = Scenes.Page(league)!;
        Assert.Equal("", page.Answers[2].Text); // (this doctor won't sign)
        Scenes.Answer(league, 0);
        (league.CareerStats ??= new JsMap<List<CareerLine>>())[me.Id] = Enumerable.Range(0, 9).Select(i => new CareerLine
        {
            Season = league.Season - 9 + i, TeamId = i < 7 ? "HAL" : "KC", Overall = 80, Skater = new SkaterSeasonStats { Gp = 78, G = 31, A = 40 },
        }).ToList();
        foreach (var p in Farm.NhlRoster(league, league.Teams["HAL"]).Where(p => p.Id != me.Id).Take(9)) Ending.Know(league, p.Id, "friend");
        league.Phase = "offseason";
        Assert.True(Ending.Summer(league));
        var e = c.Ended!;
        _out.WriteLine($"{e.How}: {e.Gp}gp {e.G}-{e.A}, raised {e.Raised}, hall {e.Hall}\n  " + string.Join("\n  ", e.Fates.Select(f => $"{f.Name} ({f.Was}): {f.Text}")));
        Assert.Equal(("head", "HAL", 702.0), (e.How, e.Raised, e.Gp));
        Assert.Equal(8, e.Fates.Count);
    }

    [Fact]
    public void EveryAnswerOfTheLongRunCanBeGiven()
    {
        foreach (var id in new[] { "both-up", "boyhood", "home-team", "home-town", "paper", "trap", "heir", "heir-now", "half-step", "if-mine", "tryout", "tryout-cut", "last-time", "last-morning" })
            for (var k = 0; k < Scenes.Find(id)!.Answers.Length; k++)
                for (var seed = 21; seed < 24; seed++) // (who talked is another man each time)
                {
                    var league = Begun(seed);
                    var life = Life.Of(league);
                    var mates = league.Teams["HAL"].Roster.Where(p => p != "you" && league.Players[p].Pos != "G").ToList();
                    var who = new JsMap<string> { ["mate"] = mates[0], ["star"] = mates[1], ["kid"] = mates[2] };
                    if (id == "if-mine") Careers.Me(league).Injury = new Injury { Type = "Concussion", Severity = "major", DaysLeft = 20, SinceDay = 0 };
                    (life.Scene, life.Nerve, life.Facts["paper"]) = (new CareerMoment { Id = id, Who = who }, 90, seed);
                    var page = Scenes.Page(league)!;
                    Assert.DoesNotContain("{", page.Where + string.Concat(page.Lines.Select(l => l.Who + l.Text)) + page.Answers[k].Text + page.Answers[k].Terms);
                    var done = Scenes.Answer(league, k);
                    Assert.False(string.IsNullOrWhiteSpace(done.After) || done.After.Contains('{'), id);
                }
    }
}
