using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>A career's first summer, once for all of these: the league on the first day his own team may talk to him.</summary>
public sealed class FirstSummer
{
    private readonly string _was;

    public FirstSummer()
    {
        var league = LifeRulesTests.Started();
        for (var i = 0; i < 400 && !(league.Offseason?.Stage == "re-sign"); i++)
        {
            league.Career!.Life!.Scene = null;
            if (league.Phase == "offseason")
            {
                Offseason.Step(league, true, 0);
                Careers.AfterStep(league);
            }
            else Careers.AfterDay(league, LeagueYear.Days(league, 1).Games);
        }
        league.Career!.Life!.Scene = null;
        var w = new JsWriter();
        league.Write(w);
        _was = w.ToString();
    }

    public League League() => HockeyGM.Season.League.Read(new JsReader(_was));
}

/// <summary>The business and the body (stage 3 of docs/pro-career-plan.md).</summary>
public sealed class BusinessTests : IClassFixture<FirstSummer>
{
    private readonly FirstSummer _summer;
    private readonly ITestOutputHelper _out;

    public BusinessTests(FirstSummer summer, ITestOutputHelper o) => (_summer, _out) = (summer, o);

    /// <summary>That day again, as if he were this good, this trusted, and restricted or not.</summary>
    private (League, Career, Player) Summer(double overall = 74, double trust = 60, bool restricted = true)
    {
        var league = _summer.League();
        var (c, me) = (league.Career!, Careers.Me(league));
        var by = overall - Ratings.Overall(me);
        for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++) if (k != SkaterRating.Discipline) Body.Rate(me, k, by);
        c.Trust = trust;
        me.Contract!.ExpiresAs = restricted ? "RFA" : "UFA";
        me.BirthYear -= 3;
        (c.Offers, c.Business!.Talks, me.Extension) = (null, null, null);
        Talks.Step(league);
        return (league, c, me);
    }

    private static void Day(League league)
    {
        Offseason.Step(league, true, 0);
        Careers.AfterStep(league);
    }

    private static void To(League league, Func<bool> there)
    {
        for (var i = 0; i < 40 && !there(); i++) Day(league);
        Assert.True(there());
    }

    [Fact]
    public void AskingMovesThemUntilItDoesNot()
    {
        var (league, c, _) = Summer();
        var o = c.Offers!.Single();
        var limit = Talks.Limit(o)!.Value;
        var paid = new List<double> { o.Salary };
        for (var i = 0; i < 6; i++)
        {
            Talks.Ask(league, 0, "more");
            paid.Add(o.Salary);
            _out.WriteLine($"{o.Salary / 1e6:0.00} of {limit / 1e6:0.00}, {o.Patience}: {c.Business!.Talks!.Said}");
        }
        Assert.True(paid[1] > paid[0] * 1.03, "the first time, they come up");
        Assert.True(paid.Max() <= limit);
        Assert.True(paid[^1] < paid.Max(), "and asking for ever costs him");
        // More years are cheaper years, and clauses are paid for.
        var (at, years) = (o.Salary, o.Years);
        Talks.Ask(league, 0, "longer");
        Assert.True(o.Salary < at && o.Years == years + 1);
        at = o.Salary;
        Talks.Ask(league, 0, "stay");
        Assert.True(o.NoTrade == true && o.Salary < at);
        Talks.Ask(league, 0, "bonus");
        Assert.True(o.Bonus is { Need: >= 12, Pays: > 0 });
        Careers.Accept(league, 0);
        To(league, () => league.Phase == "regular-season");
        var b = c.Business!;
        Assert.Equal((true, true, true), (b.NoTrade == true, b.Bonus != null, b.Talks == null && c.Offers == null));
        Assert.Equal((o.Salary, o.Years, o.TeamId), (Careers.Me(league).Contract!.Salary, Careers.Me(league).Contract!.YearsLeft, Careers.Me(league).TeamId));
        // They have to ask him now.
        c.Life!.Scene = null;
        c.Life.Clocks.Clear();
        c.Life.Clocks.Add(new CareerClock { Id = "trade", Name = "Trade talk", At = 6, Of = 6 });
        league.Day = 40;
        Careers.AfterDay(league, LeagueYear.Days(league, 1).Games);
        for (var i = 0; i < 6 && c.Life.Scene?.Id != "waive"; i++)
        {
            c.Life.Scene = null;
            Careers.AfterDay(league, LeagueYear.Days(league, 1).Games);
        }
        Assert.Equal("waive", c.Life.Scene?.Id);
        Scenes.Answer(league, 1);
        Assert.Equal(o.TeamId, Careers.Me(league).TeamId);
    }

    /// <summary>What he leaves on the table is what they pay his friend with.</summary>
    [Fact]
    public void ADiscountKeepsAFriend()
    {
        var (league, c, me) = Summer();
        var team = league.Teams[me.TeamId!];
        var friend = team.Roster.Select(id => league.Players[id]).Where(p => p.Id != me.Id && p.Pos != "G" && p.Contract != null && Ratings.Overall(p) is >= 64 and < 74).OrderBy(p => p.Id, StringComparer.Ordinal).First();
        (friend.Contract!.YearsLeft, friend.Contract.ExpiresAs, friend.Extension) = (1, "UFA", null);
        league.Offseason!.Expiring[friend.Id] = Contracts.Asking(league, friend);
        c.Life!.People[friend.Id] = 70;
        (c.Offers, c.Business!.Talks) = (null, null);
        Talks.Step(league);
        var o = c.Offers!.Single();
        Assert.Equal(friend.Id, o.Friend);
        var full = o.Salary;
        Talks.Ask(league, 0, "keep");
        Assert.Equal(full - o.Cut, o.Salary);
        Careers.Accept(league, 0);
        To(league, () => league.Offseason!.Stage == "free-agency");
        Assert.Equal((team.Id, true), (friend.TeamId, friend.Contract!.YearsLeft >= 1));
        Assert.True(Life.Regard(c.Life, friend.Id) >= 90);
    }

    [Fact]
    public void AStrangerDecides()
    {
        var (league, c, me) = Summer();
        To(league, () => c.Business!.Talks!.Stage == "restricted");
        Assert.Contains(c.Offers!, o => o.Kind == "qualifying");
        Talks.File(league);
        To(league, () => c.Life!.Scene != null);
        Assert.Equal("hearing", c.Life!.Scene!.Id);
        var page = Scenes.Page(league)!;
        foreach (var l in page.Lines) _out.WriteLine($"{l.Who}: {l.Text}");
        Assert.Contains(page.Lines, l => l.Text.Contains(" points in "));
        var gm = Life.Regard(c.Life, "gm");
        Scenes.Answer(league, 0);
        _out.WriteLine($"{me.Contract!.Salary}, expected {RestrictedFreeAgents.ExpectedAward(league, me)}");
        Assert.InRange(me.Contract.Salary / RestrictedFreeAgents.ExpectedAward(league, me), 0.8, 1.2);
        Assert.True(Life.Regard(c.Life, "gm") < gm);
        var pay = me.Contract.Salary;
        To(league, () => league.Phase == "regular-season");
        Assert.Equal((pay, c.TeamId), (me.Contract!.Salary, me.TeamId));
    }

    /// <summary>A rival's sheet: they match it, or he's gone and it cost picks. Nobody signs him while he makes up his mind.</summary>
    [Fact]
    public void ARivalSendsSomething()
    {
        var ends = new HashSet<bool>();
        for (var seed = 0; seed < 12 && ends.Count < 2; seed++)
        {
            var (league, c, me) = Summer(overall: 70 + seed);
            c.Business!.Agent = "firm";
            league.Season += seed;
            var from = me.TeamId!;
            for (var i = 0; i < 20 && c.Offers != null && c.Offers.All(o => o.Kind != "sheet"); i++) Day(league);
            if (c.Offers?.FindIndex(o => o.Kind == "sheet") is not (>= 0 and var k)) continue;
            var o = c.Offers[k];
            Careers.Accept(league, k);
            _out.WriteLine(c.Story[^1].Text);
            var matched = me.TeamId == from;
            ends.Add(matched);
            Assert.Equal((matched ? from : o.TeamId, o.Salary), (me.TeamId, me.Contract!.Salary));
            Assert.Equal(1, league.Teams.Values().Count(t => t.Roster.Contains(me.Id)));
        }
        Assert.NotEmpty(ends);
    }

    [Fact]
    public void HeCanAffordToStayAtHome()
    {
        var (league, c, me) = Summer();
        To(league, () => c.Business!.Talks!.Stage == "restricted" && c.Business.Talks.Day >= 7);
        c.Business!.Saved = 0;
        Assert.False(Talks.CanHoldOut(league));
        c.Business.Saved = 20e6;
        Talks.HoldOut(league);
        _out.WriteLine(c.Story[^1].Text);
        Assert.True(c.Business.Saved < 20e6);
        To(league, () => league.Phase == "regular-season");
        Assert.Equal("Not signed", me.Injury?.Type);
        Assert.False(Careers.Dresses(league));
    }

    /// <summary>Anybody may have him: they ring, they come and go, and if he signs nothing he goes to camp on a tryout.</summary>
    [Fact]
    public void AnybodyCanCall()
    {
        var (league, c, me) = Summer(restricted: false);
        To(league, () => c.Business!.Talks!.Stage == "open");
        Assert.InRange(c.Offers!.Select(o => o.TeamId).Distinct().Count(), 3, 5);
        Assert.Null(me.TeamId);
        for (var i = 0; i < 12 && c.Offers != null; i++)
        {
            Assert.Null(me.TeamId);
            _out.WriteLine($"{c.Business!.Talks!.Day}: {string.Join(", ", c.Offers.Select(o => $"{o.TeamId} {o.Years}x{o.Salary / 1e6:0.00}"))} | {c.Business.Talks.Said}");
            Day(league);
        }
        Assert.Null(c.Offers);
        To(league, () => league.Phase == "regular-season");
        Assert.Equal((Contracts.MinSalary, true), (me.Contract!.Salary, me.TeamId != null));

        (league, c, me) = Summer(restricted: false);
        To(league, () => c.Business!.Talks!.Stage == "open");
        var k = c.Offers!.FindIndex(o => o.TeamId != c.TeamId);
        var chosen = c.Offers[k];
        Careers.Accept(league, k);
        To(league, () => league.Phase == "regular-season");
        Assert.Equal((chosen.TeamId, chosen.Salary, chosen.Years), (me.TeamId, me.Contract!.Salary, me.Contract.YearsLeft));
    }

    /// <summary>What it cost him comes off him from his late twenties, and an operation gives some of it back.</summary>
    [Fact]
    public void HowHePlaysIsHowHeAges()
    {
        var (league, c, me) = Summer();
        me.BirthYear = (int)(league.Season - 33);
        c.Business!.Wear["hands"] = 60;
        c.Business.Wear["legs"] = 0;
        c.Business.Summer = null;
        var (hands, legs) = (me.Skater!.Shooting + me.Skater.Handling, me.Skater.Skating);
        Body.Summer(league);
        _out.WriteLine($"{Body.Takes(league, "hands")}: {hands} to {me.Skater.Shooting + me.Skater.Handling}");
        Assert.True(me.Skater.Shooting + me.Skater.Handling <= hands - 3);
        Assert.Equal(legs, me.Skater.Skating);
        Assert.Equal("summer", c.Life!.Scene!.Id);
        c.Life.Nerve = 80;
        Scenes.Answer(league, 2);
        Assert.Equal(24, Body.Of(c, "hands"), 1);
        // A season of blocking shots, on a man of twenty-two: he'd never know.
        c.Business.Wear = new JsMap<double>();
        for (var i = 0; i < 82; i++) Body.AfterGame(league, new SkaterGameLine { Toi = 20 * 60, Blk = 3, Hits = 1 }, -1);
        _out.WriteLine(string.Join(", ", Body.Parts.Select(p => $"{p.Name} {Body.Of(c, p.Id)}")));
        Assert.InRange(Body.Of(c, "hands"), 5, 12);
        me.BirthYear = (int)(league.Season - 22);
        Assert.Equal(0, Body.Takes(league, "hands"));
    }

    [Fact]
    public void ABonusIsPaidWhenHeGetsThere()
    {
        var league = _summer.League();
        var (c, b) = (league.Career!, league.Career!.Business!);
        var saved = b.Saved;
        Assert.True(b.Earned > 0);
        b.Bonus = new CareerBonus { Of = "points", Need = 1, Pays = 1_000_000 };
        b.Paid = null;
        Talks.Paid(league);
        Assert.Equal(league.Season, b.Bonus.Got);
        Assert.True(b.Saved > saved + 400_000);
    }

    /// <summary>On the wire for a day: somebody has him, or nobody does. He's on one team either way.</summary>
    [Fact]
    public void ADayOnTheWire()
    {
        var gone = 0;
        for (var day = 1; day <= 8; day++)
        {
            var league = LifeRulesTests.Started();
            var (c, me) = (league.Career!, Careers.Me(league));
            c.Life!.Day = day * 7;
            c.Life.Scene = new CareerMoment { Id = "waivers", Who = new JsMap<string>() };
            var x = Scenes.Answer(league, 1);
            if (me.TeamId != "HAL") gone++;
            Assert.Equal(1, league.Teams.Values().Count(t => t.Roster.Contains(me.Id)));
            if (day < 3) _out.WriteLine(x.After);
        }
        _out.WriteLine($"{gone} of 8 claimed");
    }
}
