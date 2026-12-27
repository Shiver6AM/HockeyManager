using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>What an answer does, one rule at a time. (A robot lives whole careers in LifeTests.)</summary>
public sealed class LifeRulesTests
{
    private static League Started(double seed = 11)
    {
        var league = LeagueMaker.Create(new NewLeague { Seed = seed, Start = "season" });
        LeagueYear.Ensure(league);
        Careers.Begin(league, new NewCareer { FirstName = "Sam", LastName = "Holloway", Pos = "C", Archetype = "Two-Way", Seed = seed, TeamId = "HAL" });
        league.Career!.Stage = "season";
        return league;
    }

    private static SceneAnswer Ask(League league, string scene, int answer, params (string Part, string Id)[] who)
    {
        var cast = new JsMap<string>();
        foreach (var (part, id) in who) cast[part] = id;
        Life.Of(league).Scene = new CareerMoment { Id = scene, Who = cast };
        Scenes.Answer(league, answer);
        return Scenes.Find(scene)!.Answers[answer];
    }

    private static void Night(League league, params (string, double)[] did)
    {
        var n = did.ToDictionary(d => d.Item1, d => d.Item2);
        Life.Count(league, k => n.TryGetValue(k, out var x) ? x : 0, true);
    }

    [Fact]
    public void HisWordIsCounted()
    {
        var league = Started();
        var c = league.Career!;
        Ask(league, "first-word", 0);
        var p = Assert.Single(c.Life!.Promises);
        Assert.Equal(("coach", "back", 8.0), (p.To, p.Kind, p.Games));
        Assert.InRange(p.Need, 4, 6);
        var trust = c.Trust;
        for (var i = 0; i < p.Need; i++) Night(league, ("rushes", 5), ("back", 5));
        Assert.Empty(c.Life.Promises);
        Assert.Equal((1.0, 0.0), (c.Life.Kept, c.Life.Broken));
        Assert.True(c.Trust > trust);
        Assert.Contains(c.Life.Effects, e => e.Kind == "line" && e.By > 0);
        // And broken as soon as it can't be kept.
        Ask(league, "first-word", 0);
        trust = c.Trust;
        var nights = 0;
        while (c.Life.Promises.Count > 0)
        {
            Night(league, ("rushes", 5), ("back", 0));
            nights++;
        }
        Assert.InRange(nights, 1, 7);
        Assert.Equal(1.0, c.Life.Broken);
        Assert.True(c.Trust < trust);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTapeSettlesAnArgument(bool right)
    {
        var league = Started();
        var c = league.Career!;
        c.Games.Add(new CareerGame
        {
            Season = league.Season, Opponent = "MTL", How = "played", Score = "L 2-3", Done = right,
            Notes = new List<CareerNote> { new() { Good = false, Text = "In the third, 4:10: they scored and you were the last one back." } },
        });
        var trust = c.Trust;
        Ask(league, "tape", 1);
        Assert.Equal(right, c.Trust > trust);
    }

    [Fact]
    public void ThingsHeChoseGoOutOnTheIceWithHim()
    {
        var league = Started();
        var team = league.Teams["HAL"];
        var me = Careers.Me(league);
        SkaterRatings Tonight(string id) => Careers.Tonight(league, "BOS", false).TryGetValue(id, out var r) ? r : league.Players[id].Skater!;
        var before = Tonight(me.Id);
        Ask(league, "stick", 0);
        var after = Tonight(me.Id);
        Assert.Equal((before.Shooting + 4, before.Passing - 4), (after.Shooting, after.Passing));
        // A man who has his back plays better beside him.
        var unit = team.Lines.Forwards[2];
        if (!unit.Contains(me.Id)) unit[0] = me.Id;
        var mate = unit.First(id => id != me.Id);
        var iq = league.Players[mate].Skater!.OffIQ;
        Life.Regard(Life.Of(league), mate, 200);
        Assert.Equal(Math.Min(99, iq + 2), Tonight(mate).OffIQ);
    }

    [Fact]
    public void WornOutHeCanStillSaySomething()
    {
        foreach (var s in Scenes.All) Assert.Contains(s.Answers, a => a.Nerve == 0 && a.If == null);
        var league = Started();
        var life = Life.Of(league);
        life.Nerve = 1;
        life.Scene = new CareerMoment { Id = "first-word", Who = new JsMap<string>() };
        Assert.True(Scenes.Page(league)!.Answers[1].Cannot);
        Assert.Throws<InvalidOperationException>(() => Scenes.Answer(league, 1));
        Assert.True(Careers.Waits(league));
        Scenes.Answer(league, 2);
        Assert.Null(life.Scene);
    }

    [Fact]
    public void TradedAndANewCoach()
    {
        var league = Started();
        var c = league.Career!;
        var coach = Life.Coach(league.Teams["HAL"]);
        c.Trust = 90;
        Life.Fire(league, league.Teams["HAL"]);
        Assert.NotEqual(coach, Life.Coach(league.Teams["HAL"]));
        Assert.InRange(c.Trust, 45, 60);
        Life.Trade(league, league.Teams["HAL"]);
        Assert.NotEqual("HAL", Careers.Me(league).TeamId);
        Assert.All(league.Teams.Values(), t => Assert.Contains(t.Roster, id => league.Players[id].Pos == "G"));
        Assert.Contains(Careers.Me(league).Id, league.Teams[Careers.Me(league).TeamId!].Roster);
    }

    [Fact]
    public void AnOlderCareerGetsALifeToo()
    {
        var league = Started();
        league.Career!.Life = null;
        Assert.Equal(60, Life.Of(league).Nerve);
        Assert.NotEmpty(Life.Of(league).Names.Keys());
    }
}
