using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>The farm (stage 6 of docs/pro-career-plan.md): a league of its own that a career goes down to, and comes back from.</summary>
public sealed class ElsewhereTests
{
    private readonly ITestOutputHelper _out;

    public ElsewhereTests(ITestOutputHelper o) => _out = o;

    private static string Json(League league)
    {
        var w = new JsWriter();
        league.Write(w);
        return w.ToString();
    }

    private static League Down()
    {
        var league = LifeRulesTests.Started();
        Elsewhere.Down(league);
        return league;
    }

    [Fact]
    public void HeIsOnTheFarmOnlyWhileHeIsLookedAt()
    {
        var league = Down();
        var me = Careers.Me(league);
        Assert.True(me.Farm);
        Assert.Equal("HAL", me.TeamId);
        Assert.Null(Careers.Pins(league, league.Teams["HAL"]));
        var before = Json(league);
        Elsewhere.Within(league, () =>
        {
            Assert.Equal("farm:HAL", league.Career!.TeamId);
            var team = Careers.MyTeam(league)!;
            Assert.Equal(league.Teams["HAL"].Affiliate!.City, team.City);
            Assert.True(Farm.ActiveRoster(league, team).Count >= 20);
            Assert.Contains(me.Id, team.Lines.Forwards.SelectMany(u => u));
            Assert.True(team.Roster.Count(id => !Elsewhere.Extra(id)) >= 10, "The real farm players are there");
            Assert.True(Careers.Dresses(league));
            // (Asked again inside, it's the same place.)
            Elsewhere.Within(league, () => Assert.Same(team, Careers.MyTeam(league)));
        });
        Assert.Equal(before, Json(league));
        // Whatever goes wrong in there, he comes back out of it.
        Assert.Throws<InvalidOperationException>(() => Elsewhere.Within(league, () => throw new InvalidOperationException()));
        Assert.Equal(before, Json(league));
    }

    [Fact]
    public void ASeasonThereAddsUp()
    {
        var league = Down();
        var a = league.Career!.Away!;
        for (var day = 0; day < 170; day++)
        {
            league.Day = day;
            if (Elsewhere.Due(league) is { } g) Elsewhere.Over(league, g, 3, 2, false, false, new SkaterGameLine { G = 1, Toi = 900 }, null, "simmed");
        }
        Assert.InRange(a.Stats.Gp, 66, 78);
        Assert.Equal((a.Stats.Gp, a.Games), (a.Stats.G, a.Stats.Gp));
        Assert.Equal(32, a.Table.Count);
        var rows = a.Table.Keys().Select(k => a.Table[k]).ToList();
        Assert.All(rows, r => Assert.Equal(a.Stats.Gp, r.W + r.L + r.Otl));
        Assert.Equal(rows.Sum(r => r.Gf), rows.Sum(r => r.Ga));
        Assert.Equal(rows.Sum(r => r.W), rows.Sum(r => r.L + r.Otl));
        _out.WriteLine(string.Join(", ", Elsewhere.Table(a).Select(x => $"{x.Team} {x.Row.W}-{x.Row.L}-{x.Row.Otl}")) + $"; {rows.Sum(r => r.Gf) / rows.Sum(r => r.W + r.L + r.Otl):0.00} a game");
        Assert.InRange(rows.Sum(r => r.Gf) / rows.Sum(r => r.W + r.L + r.Otl), 2.6, 3.7);
        // It's in the league's own year, and his record there isn't the big league's.
        Assert.False(league.SkaterStats.Has(Careers.PlayerId));
    }

    [Fact]
    public void UpAgainHeHasALineOfHisRecord()
    {
        var league = Down();
        var c = league.Career!;
        c.Trust = 80;
        for (var day = 0; day < 30; day++)
        {
            league.Day = day;
            if (Elsewhere.Due(league) is { } g) Elsewhere.Over(league, g, 1, 4, false, false, new SkaterGameLine { A = 1, Toi = 900 }, null, "simmed");
        }
        // (Called up from in there, he goes once whatever was being done is done.)
        Elsewhere.Within(league, () =>
        {
            Elsewhere.Up(league, "called");
            Assert.NotNull(c.Away);
        });
        Assert.Null(c.Away);
        Assert.Equal(("HAL", "HAL"), (c.TeamId, Careers.Me(league).TeamId));
        Assert.NotEqual(true, Careers.Me(league).Farm);
        Assert.InRange(c.Trust, 42, 60);
        var spell = Assert.Single(c.Spells!);
        Assert.Equal(spell.Gp, spell.A);
        Assert.True(spell.Gp > 8);
        Assert.True(Farm.ActiveRoster(league, league.Teams["HAL"]).Count <= Farm.ActiveMax);
        Assert.DoesNotContain(league.Players.Keys(), Elsewhere.Extra);
        // What the big team's games are called is still there for his page.
        Assert.StartsWith("farm:", c.Games[^1].Opponent);
    }

    [Fact]
    public void ThreeLossesEndItAndTwelveWinsAreACup()
    {
        foreach (var wins in new[] { true, false })
        {
            var league = Down();
            var c = league.Career!;
            var a = c.Away!;
            foreach (var id in league.Teams.Keys()) a.Table[id] = new CareerAwayRow { W = id == "HAL" ? 50 : 20 };
            league.Phase = "playoffs";
            league.Day = 180;
            Elsewhere.AfterDay(league);
            Assert.NotNull(a.Run);
            var points = c.Extra;
            var games = 0;
            for (; c.Away != null && games < 40; league.Day++)
                if (Elsewhere.Due(league) is { } g)
                {
                    games++;
                    var home = g.Home == "farm:HAL";
                    Elsewhere.Over(league, g, home == wins ? 3 : 1, home == wins ? 1 : 3, false, false, new SkaterGameLine { G = 1, Toi = 900 }, null, "played");
                }
            Assert.Null(c.Away);
            Assert.Equal(wins ? 12 : 3, games);
            Assert.Equal(wins ? points + 1 : points, c.Extra);
            Assert.Equal(wins ? true : null, c.Spells![0].Won);
        }
    }

    /// <summary>Their playoffs, or watching somebody else's: it does what it says.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void HeStaysToFinishOrHeGoes(int answer)
    {
        var league = Down();
        var c = league.Career!;
        league.Phase = "playoffs";
        var trust = c.Trust;
        Life.Of(league).Scene = new CareerMoment { Id = "farm-run", Who = new JsMap<string>() };
        Elsewhere.Within(league, () => Scenes.Answer(league, answer));
        Assert.Equal(answer == 0, c.Away == null);
        if (answer == 1) Assert.True(c.Trust > trust);
    }

    [Fact]
    public void TwoWintersLeaveAMark()
    {
        var league = Down();
        var c = league.Career!;
        c.Away!.Stats.Gp = 30;
        Elsewhere.Up(league, "called");
        Assert.Null(c.Marks);
        league.Season++;
        league.Day = 0;
        Elsewhere.Down(league);
        c.Away!.Stats.Gp = 30;
        Elsewhere.Up(league, "called");
        Assert.Equal("bus-legs", Assert.Single(c.Marks!).Id);
    }

    [Fact]
    public async Task APlayedGameThereCounts()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hgm-farm-" + Guid.NewGuid().ToString("N"));
        try
        {
            var saves = new SaveFolder(dir);
            using var league = saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 77, TeamId = "HAL" });
            for (var i = 0; i < 400; i++)
            {
                var p = await league.MyCareer();
                if (p.Upstairs != null && p.Next == "game") break;
                if (p.Next == "scene")
                {
                    var down = p.Scene!.Id is "last-cut" or "sent-down";
                    await league.AnswerScene(down ? 0 : Enumerable.Range(0, p.Scene.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot));
                }
                else await league.CareerOn();
            }
            var page = await league.MyCareer();
            Assert.Equal("Halifax", page.Upstairs!.City);
            Assert.NotEqual("Halifax", page.Team.City);
            Assert.NotNull(page.Opponent);
            Assert.Equal(32, page.Table.Count);
            var setup = await league.CareerGame();
            Assert.Contains($"\"city\":\"{page.Team.City}\"", setup);
            Assert.Contains($"\"city\":\"{page.Opponent!.City}\"", setup);
            Assert.Contains("\"playerId\":\"you\"", setup);
            var games = page.Season!.Gp;
            await league.CareerOn();
            page = await league.MyCareer();
            Assert.Equal(games + 1, page.Career.Spells?.Sum(s => s.Gp) ?? page.Season!.Gp);
            // Back up again, his page has it as a line of what he's done.
            for (var i = 0; i < 300 && page.Upstairs != null; i++)
            {
                if (page.Next != "scene") await league.CareerOn();
                else await league.AnswerScene(Enumerable.Range(0, page.Scene!.Answers.Count).First(k => page.Scene.Answers[k].Text != "" && !page.Scene.Answers[k].Cannot));
                page = await league.MyCareer();
            }
            Assert.Null(page.Upstairs);
            Assert.Equal(("Halifax", true), (page.Team.City, page.Career.Spells!.Count > 0));
            _out.WriteLine($"{page.Team.City} {page.Record}: {string.Join(", ", page.Career.Games.Select(g => g.Score))}");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
