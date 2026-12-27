using System;
using System.Linq;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>His people (stage 4 of docs/pro-career-plan.md): the five, lessons, votes, the letter, one phone call, and what comes back years later.</summary>
public sealed class PeopleTests
{
    private readonly ITestOutputHelper _out;

    public PeopleTests(ITestOutputHelper o) => _out = o;

    private static (League League, Career C, CareerLife Life, Team Team) Begun()
    {
        var league = LifeRulesTests.Started();
        var c = league.Career!;
        Life.AfterDay(league, null);
        c.Life!.Scene = null;
        return (league, c, c.Life, league.Teams[c.TeamId]);
    }

    private static string[] Mates(League league, Team team) => Farm.NhlRoster(league, team).Where(p => p.Id != league.Career!.PlayerId && p.Pos != "G").Select(p => p.Id).ToArray();

    private static CareerChoice Play(League league, string scene, int answer, params (string Part, string Id)[] who)
    {
        var cast = new JsMap<string>();
        foreach (var (part, id) in who) cast[part] = id;
        league.Career!.Life!.Scene = new CareerMoment { Id = scene, Who = cast };
        return Scenes.Answer(league, answer);
    }

    [Fact]
    public void FiveAtMostAndTheyGoWhenHeForgetsThem()
    {
        var (league, _, life, team) = Begun();
        var men = Mates(league, team);
        foreach (var id in men.Take(7)) life.People[id] = 50;
        Life.AfterDay(league, null);
        Assert.Equal(People.Most, life.Friends!.Count);
        Assert.All(life.Friends, f => Assert.True(People.Wants.ContainsKey(f.Want)));
        Assert.True(life.Friends.Select(f => f.Want).Distinct().Count() >= 3, "they don't all want the same");
        var one = life.Friends[0].Id;
        life.People[one] = 0;
        life.People[men[5]] = life.People[men[6]] = 0;
        Life.AfterDay(league, null);
        Assert.DoesNotContain(life.Friends, f => f.Id == one);
        Assert.Equal(4, life.Friends.Count);
    }

    [Fact]
    public void ALessonIsASkillNoPointBought()
    {
        var (league, c, life, team) = Begun();
        var from = league.Players[Mates(league, team)[0]];
        var skill = People.Teaches(league, from)!;
        var points = Careers.PointsLeft(c);
        Assert.False(Careers.Has(c, skill.Name));
        Play(league, "lesson", 0, ("friend", from.Id));
        for (var i = 0; i < 12; i++) People.AfterGame(league, new CareerGame { How = "played" });
        Assert.True(Careers.Has(c, skill.Name));
        Assert.Equal(points, Careers.PointsLeft(c));
        Assert.DoesNotContain(skill.Id, c.Taken);
        Assert.Contains(skill.Match!, Marks.ForMatch(league, c.PlayerId, new Night("MTL", true, false, false))!.Keys);
        Assert.NotEqual(skill.Id, People.Teaches(league, from)?.Id);
        Assert.Null(life.Lesson);
    }

    [Fact]
    public void TheRoomVotesAndHeCanBringThemRound()
    {
        var (league, c, life, team) = Begun();
        foreach (var id in Mates(league, team)) life.People[id] = 20;
        Votes.Call(league, "coach", 1);
        var vote = life.Vote!;
        foreach (var id in vote.Lean.Keys().ToList()) vote.Lean[id] = -10;
        var (yes, _) = Votes.Stand(vote);
        Assert.Equal(1, yes);
        foreach (var id in vote.Lean.Keys().Take(People.Talks).ToList()) Votes.Talk(league, id, Votes.Works(league.Players[id]));
        Assert.Equal(1 + People.Talks, Votes.Stand(vote).For);
        Assert.Throws<InvalidOperationException>(() => Votes.Talk(league, vote.Lean.Keys().Last(), "room"));
        // It fails, and the coach knows.
        var (coach, trust) = (Life.Coach(team), c.Trust);
        Votes.Count(league, team);
        Assert.Equal(coach, Life.Coach(team));
        Assert.True(c.Trust < trust - 5);
        // It passes, and he's gone. It'll come back.
        Votes.Call(league, "coach", 1);
        foreach (var id in life.Vote!.Lean.Keys().ToList()) life.Vote.Lean[id] = 30;
        Votes.Count(league, team);
        Assert.NotEqual(coach, Life.Coach(team));
        Assert.Contains(life.Fuses!, f => f.Id == "f-coach");
        Assert.Null(life.Vote);
    }

    [Fact]
    public void TheLetterIsHisIfTheyWantHim()
    {
        var (league, c, life, team) = Begun();
        Votes.Call(league, "letter", 1, c.PlayerId);
        foreach (var id in life.Vote!.Lean.Keys().ToList()) life.Vote.Lean[id] = 30;
        Votes.Count(league, team);
        Assert.Equal((c.PlayerId, "C"), (life.Captain, life.Letter));
        Votes.Call(league, "letter", 1, c.PlayerId);
        foreach (var id in life.Vote!.Lean.Keys().ToList()) life.Vote.Lean[id] = -30;
        Votes.Count(league, team);
        Assert.NotEqual(c.PlayerId, life.Captain);
        Assert.NotEqual("C", life.Letter);
    }

    /// <summary>Whoever he rings has it right about what they know: it's tried on a copy, and nothing has happened yet.</summary>
    [Fact]
    public void OneCallAndTheyAreRightAboutOneThing()
    {
        var (league, c, life, team) = Begun();
        life.Nerve = 80;
        var star = Mates(league, team)[0];
        life.Clocks.Add(new CareerClock { Id = "coach", Name = "The coach's job", At = 4, Of = 8 });
        var cast = new JsMap<string>();
        cast["star"] = star;
        life.Scene = new CareerMoment { Id = "vote-coach", Who = cast };
        var page = Scenes.Page(league)!;
        Assert.Contains(page.Calls, x => x.Id == "father");
        Assert.Contains(page.Calls, x => x.Id == "agent");
        var before = LeagueFile.ToJson(league);
        League Copy() => LeagueFile.Parse(before);
        Scenes.Ring(league, "agent", Copy);
        Assert.Null(life.Vote);
        page = Scenes.Page(league)!;
        Assert.Empty(page.Calls);
        Assert.Equal(1, page.Advice); // (the agent knows what the coach would think)
        Assert.Throws<InvalidOperationException>(() => Scenes.Ring(league, "father", Copy));
        var said = Scenes.Answer(league, 1);
        Assert.Equal(("agent", true), (said.Rang, said.Took));
    }

    [Fact]
    public void WhatHeDidComesBackYearsLater()
    {
        var (league, c, life, team) = Begun();
        var kid = Mates(league, team)[0];
        Play(league, "kid", 0, ("kid", kid));
        var fuse = life.Fuses!.Single(f => f.Id == "f-kid");
        Assert.InRange(fuse.Due - league.Season, 4, 8);
        Assert.Contains(league.Players[kid].LastName, fuse.Text);
        CareerMoment? Next()
        {
            for (var i = 0; i < 6; i++) c.Games.Add(new CareerGame { Season = league.Season, How = "simmed", Score = "W 3-2" });
            life.Day += 10;
            return Scenes.Next(league);
        }
        Assert.NotEqual("f-kid", Next()?.Id);
        league.Season = fuse.Due;
        for (var i = 0; i < 12 && life.Scene?.Id != "f-kid"; i++) life.Scene = Next();
        Assert.Equal("f-kid", life.Scene?.Id);
        Assert.Contains("grocery bag", Scenes.Page(league)!.From);
        Assert.DoesNotContain(life.Fuses!, f => f.Id == "f-kid");
        Scenes.Answer(league, 0);
    }

    /// <summary>Every scene can be shown, and every answer in it does something, whoever's in it.</summary>
    [Fact]
    public void EverySceneCanBePlayed()
    {
        var n = 0;
        foreach (var s in Scenes.All.Where(s => s.Id != "hearing")) // (BusinessTests plays that one: it needs a whole summer)
            for (var i = 0; i < s.Answers.Length; i++)
            {
                var (league, c, life, team) = Begun();
                var men = Mates(league, team);
                life.Nerve = 100;
                Careers.Me(league).Injury = new Injury { Type = "Wrist", Severity = "moderate", DaysLeft = 12, SinceDay = 0 };
                (life.Wants, life.Routine) = (new() { new CareerWant { Id = "terms", Text = "Stop before anybody tells you to", State = "open" } }, new() { "The green tie", "Left skate first", "Ring home at four" });
                life.Names["tape"] = "Win it here";
                c.Business = Talks.Of(league);
                c.Business.Saved = 1_000_000;
                c.Business.Bonus = new CareerBonus { Of = "goals", Need = 20, Pays = 500_000 };
                foreach (var id in men.Take(3)) life.People[id] = 50;
                life.Friends = men.Take(3).Select(id => new CareerFriend { Id = id, Since = league.Season, Want = "brother" }).ToList();
                c.Games.Add(new CareerGame { Season = league.Season, How = "played", Score = "L 1-4", Opponent = league.Teams.Keys().First(t => t != team.Id), Notes = new() { new CareerNote { Text = "It came off your stick" } } });
                var cast = new JsMap<string>();
                var parts = new[] { "friend", "mate", "star", "vet", "kid", "rival", "goalie", "foe", "beside", "man" };
                for (var k = 0; k < parts.Length; k++) cast[parts[k]] = men[k];
                life.Scene = new CareerMoment { Id = s.Id, Who = cast };
                var page = Scenes.Page(league)!;
                if (page.Answers[i].Text == "" || page.Answers[i].Cannot) continue;
                CareerChoice x;
                try { x = Scenes.Answer(league, i); }
                catch (NullReferenceException e) { throw new InvalidOperationException($"{s.Id} {i}", e); }
                Assert.False(string.IsNullOrWhiteSpace(x.After) || (x.After + x.Answer + page.Where + string.Concat(page.Lines.Select(l => l.Text))).Contains('{'), s.Id + " " + i);
                n++;
            }
        _out.WriteLine($"{Scenes.All.Count} scenes, {n} answers");
        Assert.True(Scenes.All.Count >= 95);
    }
}
