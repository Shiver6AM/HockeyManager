using System;
using System.Linq;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>Callings, the book on him, the referees and the league's stars (stage 4 of docs/pro-career-plan.md).</summary>
public sealed class CallingTests
{
    private readonly ITestOutputHelper _out;

    public CallingTests(ITestOutputHelper o) => _out = o;

    /// <summary>Somebody they play, and a night at home against them.</summary>
    private string Them = "";
    private Night Tonight => new(Them, true, false, false);

    private (League League, Career C, CareerLife Life, Team Team) Begun()
    {
        var league = LifeRulesTests.Started();
        var c = league.Career!;
        Them = league.Teams.Keys().First(id => id != c.TeamId);
        Life.AfterDay(league, null);
        c.Life!.Scene = null;
        return (league, c, c.Life, league.Teams[c.TeamId]);
    }


    [Fact]
    public void OneIsAnsweredOnceAndItsSkillsCostBigMoments()
    {
        var (league, c, life, _) = Begun();
        Assert.Throws<InvalidOperationException>(() => Callings.Answer(league, "iron"));
        life.Facts["straight"] = Callings.Straight - 1;
        var game = new CareerGame { How = "simmed", Score = "W 3-2", Opponent = Them };
        Callings.AfterGame(league, game);
        Assert.Contains("iron", c.Called!);
        Assert.Null(c.Calling);
        Callings.Answer(league, "iron");
        Assert.Equal(1, Callings.Points(c));
        Assert.Throws<InvalidOperationException>(() => Callings.Learn(league, "Bait"));
        Callings.Learn(league, "Grind Them Down");
        Assert.Throws<InvalidOperationException>(() => Callings.Learn(league, "Every Night"));
        Assert.Equal(1, Marks.ForMatch(league, c.PlayerId, Tonight)!["grind-them-down"]);
        // Four wins against one team in the playoffs.
        league.Phase = "playoffs";
        for (var i = 0; i < 4; i++) Callings.AfterGame(league, game);
        Assert.Equal(1, Callings.Points(c));
        var nerve = Marks.ForMatch(league, c.PlayerId, Tonight)!.TryGetValue("nerve", out var n) ? n : 0;
        Callings.Learn(league, "Every Night");
        Assert.Equal(nerve + 6, Marks.ForMatch(league, c.PlayerId, Tonight)!["nerve"]);
        Assert.Throws<InvalidOperationException>(() => Callings.Answer(league, "iron"));
    }

    [Fact]
    public void EachComesForWhatHeDid()
    {
        var (league, c, life, team) = Begun();
        var others = league.Teams.Keys().Where(id => id != team.Id).Take(10).ToList();
        CareerGame Game(string at) => new() { How = "played", Score = "W 5-1", Opponent = at, Goals = 2 };
        foreach (var id in others) Callings.Count(league, Game(id), k => k == "beauties" ? 1 : 0, true, true);
        life.Facts["right"] = Callings.Right;
        life.Facts["goals"] = 30;
        life.Letter = "C";
        Callings.AfterGame(league, Game(others[0]));
        Assert.Equal(new[] { "captain", "ghost", "professor", "showman", "villain" }, c.Called!.OrderBy(x => x));
        Callings.NewSeason(league);
        Assert.Equal(30, life.Facts["best"]);
        league.Season += 2;
        Assert.Equal(0, Callings.Toward(league, "villain").At); // they've somebody else to boo
        Assert.Equal(0, Callings.Toward(league, "ghost").At); // they've seen him now
    }

    [Fact]
    public void GoaliesLearnWhereHeShoots()
    {
        var (league, c, life, team) = Begun();
        var goalie = league.Players.Values().First(p => p.Goalie != null && p.TeamId != null && p.TeamId != team.Id);
        var ours = league.Players[team.Lines.Goalies[0]];
        Assert.True(Marks.ForMatch(league, goalie.Id, Tonight)?.ContainsKey("book-1") != true);
        for (var i = 0; i < 40; i++) Callings.Count(league, new CareerGame { How = "played", Score = "L 1-2", Opponent = Them, Home = true }, k => k == "spot-1" ? 3 : k == "spot-3" ? 1 : 0, true, null);
        var book = Marks.ForMatch(league, goalie.Id, Tonight)!;
        Assert.True(book["book-1"] > 1.8 && book["book-5"] < 0.7, $"{book["book-1"]} {book["book-5"]}");
        Assert.True(Marks.ForMatch(league, ours.Id, Tonight)?.ContainsKey("book-1") != true);
        Assert.Contains(Callings.Told(c), s => s.Contains("high on your left"));
        c.Calling = new CareerCalling { Id = "professor", Season = 2026, Skills = new() { "No Book On Me" } };
        Assert.InRange(Marks.ForMatch(league, goalie.Id, Tonight)!["book-1"], 1.35, 1.65);
        // He changes, and so does the book.
        for (var i = 0; i < 60; i++) Callings.Count(league, new CareerGame { How = "played", Score = "L 1-2", Opponent = Them, Home = true }, k => k == "spot-5" ? 3 : 0, true, null);
        Assert.True(Callings.Book(c)[5] > Callings.Book(c)[1]);
    }

    [Fact]
    public void TheRefereesRemember()
    {
        var (league, c, life, _) = Begun();
        double Now() => Marks.ForMatch(league, c.PlayerId, Tonight)!["referees"];
        void Night(params (string, double)[] did) => Callings.Count(league, new CareerGame { How = "played", Score = "L 1-2", Opponent = Them, Home = true }, k => did.FirstOrDefault(d => d.Item1 == k).Item2, true, null);
        Assert.Equal(10, Now());
        for (var i = 0; i < 40; i++) Night();
        var clean = Now();
        Assert.InRange(clean, 13, 15);
        for (var i = 0; i < 8; i++) Night(("penalties", 1), ("argued", 1), ("dives", 1));
        Assert.True(Now() < 6, $"{Now()}");
        Assert.NotNull(Callings.Refs(c));
    }

    [Fact]
    public void AFriendWithHeavyHandsHasHisBack()
    {
        var (league, c, life, team) = Begun();
        Assert.Null(Callings.Behind(league));
        var friend = Farm.NhlRoster(league, team).Where(p => p.Skater != null && p.Id != c.PlayerId && p.Injury == null).OrderByDescending(p => p.Skater!.Checking).First();
        life.People[friend.Id] = 70;
        Assert.Equal(friend.Id, Callings.Behind(league));
        Assert.True(Marks.ForMatch(league, friend.Id, Tonight)!["nobody-touches-him"] >= 1);
    }

    [Fact]
    public void SomeOfThemHaveAKeystone()
    {
        var (league, c, life, team) = Begun();
        var stars = league.Players.Values().Where(p => p.TeamId != null && Callings.Star(p) != null).ToList();
        _out.WriteLine($"{stars.Count} stars: {string.Join(", ", stars.Select(p => $"{p.LastName} {Ratings.Overall(p)} {Callings.Star(p)!.Name}"))}");
        Assert.InRange(stars.Count, 12, 70);
        Assert.All(stars, p => Assert.True(Callings.Star(p)!.Works));
        var one = stars.First(p => p.TeamId != team.Id);
        Assert.False(Callings.Knows(league, one));
        Assert.Contains(Callings.Star(one)!.Match!, Marks.ForMatch(league, one.Id, Tonight)!.Keys);
        Callings.AfterGame(league, new CareerGame { How = "simmed", Score = "W 3-2", Opponent = one.TeamId! });
        Assert.True(Callings.Knows(league, one) || !PlayedGames.Dressed(league.Teams[one.TeamId!]).Contains(one.Id));
    }

    [Fact]
    public void HeNamesHisMoveAndTeachesWhatHeKnows()
    {
        var (league, c, life, team) = Begun();
        c.Calling = new CareerCalling { Id = "showman", Season = 2026, Skills = new() { "Signature" } };
        Callings.Sign(league, 1, 4, "  The   Back  Alley ");
        Assert.Equal("The Back Alley", c.Calling.Name);
        Assert.Equal(12, Marks.ForMatch(league, c.PlayerId, Tonight)!["signature"]);
        Assert.Throws<InvalidOperationException>(() => Callings.Sign(league, 2, 2, "x"));
        c.Calling = new CareerCalling { Id = "professor", Season = 2026, Skills = new() { "Teach It" } };
        var skill = SkillWeb.Nodes.First(n => n.Name == "Spin");
        c.Taken.Add(skill.Id);
        var mate = Farm.NhlRoster(league, team).First(p => p.Skater != null && p.Id != c.PlayerId);
        Callings.Teach(league, mate.Id, skill.Id);
        Assert.Equal(1, Marks.ForMatch(league, mate.Id, Tonight)!["spin"]);
        // It's still there after it has been put away and taken out.
        var w = new JsWriter();
        c.Write(w);
        Assert.Equal(skill.Id, Career.Read(new JsReader(w.ToString())).Calling!.Lesson);
    }
}
