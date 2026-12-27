using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>What an answer does, one rule at a time. (A robot lives whole careers in LifeTests.)</summary>
public sealed class LifeRulesTests
{
    internal static League Started(double seed = 11)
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
    public void AMarkBendsTheSkillsNearIt()
    {
        var league = Started();
        var (c, me) = (league.Career!, Careers.Me(league));
        var game = Careers.Today(league)!;
        var (home, other) = (game.Home == "HAL", game.Home == "HAL" ? game.Away : game.Home);
        // The Shot socket, a small Shooting skill near it and another by it for the match, as if he'd walked there.
        var socket = SkillWeb.Find("shot.o")!;
        var near = SkillWeb.Nodes.Where(n => n.Kind == "small" && Marks.Near(socket, n)).ToList();
        var (rating, spread) = (near.First(n => n.Name == "Shooting +2"), near.First(n => n.Match != null && n.Region.Id == "shot"));
        c.Taken.AddRange(new[] { socket.Id, rating.Id, spread.Id });
        (double Shooting, double Handling, double Endurance, SortedDictionary<string, double> Skills) Night(bool playoff = false) => Careers.AsTonight(league, game, playoff, () => (me.Skater!.Shooting, me.Skater.Handling, me.Skater.Endurance, Careers.ForMatch(league, me.Id)!));
        var plain = Night();
        Assert.Equal(1, plain.Skills[spread.Match!]);
        void Wear(string mark, string? team = null, string? who = null, string? skill = null)
        {
            Marks.Give(league, mark, who, team);
            Marks.Set(league, c.Marks!.FindIndex(m => m.Id == mark && m.Team == team), socket.Id, skill);
        }
        Wear("been-there");
        Assert.Equal((plain.Shooting + 2, 2.0), (Night(true).Shooting, Night(true).Skills[spread.Match!]));
        Assert.Equal((plain.Shooting - 1, 0.5), (Night().Shooting, Night().Skills[spread.Match!]));
        Wear("grudge", other);
        Assert.Equal(plain.Shooting + 2, Night().Shooting);
        Assert.Null(c.Marks![0].At); // (one to a socket)
        Wear("song", "HAL");
        Assert.Equal(home ? 2 : 0, Night().Skills.TryGetValue(spread.Match!, out var x) ? x : 0);
        Wear("bad-wrist");
        Assert.Equal((plain.Shooting - 2, plain.Handling + 2), (Night().Shooting, Night().Handling));
        Wear("press-box");
        Assert.Equal(plain.Endurance + 2, Night().Endurance);
        // A friend's stick is one skill without its road; the kid has what he was taught.
        var lent = Marks.InReach(socket).First();
        Wear("stick", skill: lent.Id);
        Assert.Equal(1, Night().Skills[lent.Match!]);
        c.Taken.Add(lent.Id);
        var kid = league.Teams["HAL"].Roster.First(id => id != me.Id);
        Wear("kid", who: kid, skill: lent.Id);
        Assert.Equal(new[] { lent.Match! }, Careers.AsTonight(league, game, false, () => Careers.ForMatch(league, kid)!.Keys.ToArray()));
        Assert.Throws<InvalidOperationException>(() => Marks.Set(league, 0, "hands.o"));
        // And he's himself again afterwards.
        Assert.Equal(plain, Taken(plain, () => { foreach (var m in c.Marks!) m.At = null; }, () => Night()));
    }

    private static (double, double, double, SortedDictionary<string, double>) Taken((double Shooting, double Handling, double Endurance, SortedDictionary<string, double> Skills) was, Action undo, Func<(double Shooting, double Handling, double Endurance, SortedDictionary<string, double> Skills)> night)
    {
        undo();
        var now = night();
        return (now.Shooting, now.Handling, now.Endurance, was.Skills);
    }

    /// <summary>Skills that need to know something of the league: whom he follows, whom he has played beside, what's on film. And they count in a game he skips.</summary>
    [Fact]
    public void TheMatchIsToldWhoIsWho()
    {
        var league = Started();
        var (c, me) = (league.Career!, Careers.Me(league));
        void Take(params string[] names) => c.Taken.AddRange(names.Select(n => SkillWeb.Nodes.First(x => x.Name == n).Id));
        var game = Careers.Today(league)!;
        var other = league.Teams[game.Home == "HAL" ? game.Away : game.Home];
        SortedDictionary<string, double>? For(string id) => Careers.AsTonight(league, game, false, () => Careers.ForMatch(league, id));
        var goalie = other.Lines.Goalies[0];
        var point = other.Lines.Defense[0][0];
        Assert.Null(For(goalie));
        Assert.Empty(Careers.Film(league).Where(l => l.Contains("never")));
        Take("The Shadow", "Film Room", "Played With Him");
        Assert.Equal(1, For(me.Id)!["the-shadow"]);
        var man = Careers.CouldChoose(league, true)[1];
        c.Shadow = man.Id;
        var both = new[] { game.Home, game.Away }.SelectMany(t => PlayedGames.Dressed(league.Teams[t])).ToList();
        Assert.Equal(2 + both.IndexOf(man.Id), For(me.Id)!["the-shadow"]);
        Assert.InRange(For(goalie)!["weak-spot"], 1, 5);
        Assert.InRange(For(point)!["bad-turn"], 1, 2);
        Assert.Contains(Careers.Film(league), l => l.StartsWith(league.Players[goalie].LastName + " is weakest", StringComparison.Ordinal));
        c.Mates = new List<string> { man.Id };
        Assert.Equal(1, For(man.Id)!["known"]);

        double Iq(bool skipped) => Careers.AsTonight(league, game, false, () => me.Skater!.DefIQ, skipped);
        Assert.True(Iq(true) > Iq(false), $"{Iq(false)} {Iq(true)}");
    }

    [Fact]
    public void MarksAreComeByHonestly()
    {
        var league = Started();
        var c = league.Career!;
        CareerGame Game(string score, double goals = 0, double assists = 0, string how = "simmed", bool home = false) => new() { Season = league.Season, Opponent = "MTL", How = how, Score = score, Goals = goals, Assists = assists, Home = home };
        league.Phase = "playoffs";
        for (var i = 1; i <= 7; i++) Marks.AfterGame(league, Game(i % 2 == 0 ? "L 1-2" : "W 3-2"));
        Marks.AfterGame(league, Game("L 1-2 OT"));
        league.Phase = "regular-season";
        Marks.AfterGame(league, Game("W 5-2", 2, 1, home: true));
        c.Rested = 20;
        Marks.AfterGame(league, Game("W 5-2", how: "scratched"));
        Assert.Equal(new[] { "been-there", "overtime", "song", "press-box" }, c.Marks!.Select(m => m.Id));
        // The one he missed is made up for, once it's in the web.
        c.Taken.Add("shot.o");
        Marks.Set(league, 1, "shot.o");
        Marks.AfterGame(league, Game("W 3-2 OT", 1));
        Assert.True(c.Marks![1].Done);
        // Traded without being asked, and then for having asked.
        Life.Trade(league, league.Teams[c.TeamId]);
        league.Phase = "regular-season";
        Careers.AfterDay(league, new List<ScheduledGame>());
        Assert.Contains(c.Marks!, m => m.Id == "grudge" && m.Team == "HAL");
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
