using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>After a career (stage 7 of docs/pro-career-plan.md): a team to manage, somebody else to play, and the life he didn't choose.</summary>
public sealed class SuccessionTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hgm-after-" + Guid.NewGuid().ToString("N"));

    public SuccessionTests(ITestOutputHelper o) => _out = o;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    /// <summary>He plays until he's had enough: one season or more, answering the first thing there is.</summary>
    private static async Task<CareerPage> Over(LocalLeague league, int seasons = 1, List<string>? said = null)
    {
        for (var i = 0; ; i++)
        {
            var p = await league.MyCareer();
            if (p.Next == "offers") said?.Add($"{p.Year} {p.Career.Business!.Talks!.Stage} {p.Career.Business.Talks.Stage}: {string.Join(", ", p.Career.Offers!.Select(o => $"{o.Kind} {o.TeamId} {o.Years}x{o.Salary / 1e6:0.0}"))}");
            if (p.Next == "over") return p;
            Assert.True(i < 700 * seasons, $"it ends: {p.Year} {p.Next}");
            if (p.CanStop && p.Career.Games.Select(g => g.Season).Append(p.Year).Max() - 2026 + 1 >= seasons) await league.StopPlaying();
            else if (p.Next == "scene") await league.AnswerScene(Enumerable.Range(0, p.Scene!.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot));
            // (Whoever offers least, so that there's something to wonder about.)
            else if (p.Next == "offers" && p.Career.Offers!.Count(o => o.Kind == "deal") > 1) await league.AcceptOffer(p.Career.Offers!.FindIndex(o => o == p.Career.Offers.Where(x => x.Kind == "deal").OrderBy(x => x.Salary * x.Years).First()));
            else if (p.Next == "offers" && p.Career.Business!.Talks!.Stage == "restricted") await league.AcceptOffer(p.Career.Offers!.FindIndex(o => o == p.Career.Offers.Where(x => x.Kind != "abroad").OrderBy(x => x.Years).First()));
            else if (p.Next == "offers") await league.SleepOnIt();
            else await league.CareerOn(3);
        }
    }

    [Fact]
    public async Task ThenHeRunsATeam()
    {
        using var league = new SaveFolder(Path.Combine(_dir, "careers")).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 5, TeamId = "HAL", Way = "late" });
        var p = await Over(league);
        Assert.InRange(p.Chairs.Count, 2, 3);
        _out.WriteLine(string.Join("\n", p.Chairs.Select(x => $"{x.Team.City}: {x.Pitch}")));
        // Somebody who loved him, and somebody who didn't.
        var (friend, enemy) = ("", "");
        await league.Change(l =>
        {
            var men = l.Teams.Values().Where(t => t.Id != p.Chairs[0].Team.Id).SelectMany(t => t.Roster).Where(id => id != "you" && l.Players[id].Farm != true).ToList();
            (friend, enemy) = (men[3], men[4]);
            (Life.Of(l).People[friend], Life.Of(l).People[enemy]) = (80, -80);
            return true;
        });
        var after = await league.TakeChair(p.Chairs[0].Team.Id);
        Assert.Null(after.Career);
        Assert.False(after.Players.Has("you") && !after.Retired!.Has("you"));
        var past = Assert.Single(after.Before!);
        Assert.Equal(("you-1", "Sam Holloway", p.Chairs[0].Team.Id), (past.PlayerId, past.Name, past.Chair));
        Assert.DoesNotContain("\"you\"", LeagueFile.ToJson(after));
        Assert.All(after.Teams.Values(), t => Assert.DoesNotContain("you-1", t.Roster));

        // It's a league like any other from here: another summer, and a season.
        using var gm = new SaveFolder(Path.Combine(_dir, "leagues")).Found(after);
        var run = await gm.Read(l => l.Teams.Values().Single(t => t.Controller.Kind == "human").Id);
        Assert.Equal(p.Chairs[0].Team.Id, run);
        var (good, bad, none) = await gm.Read(l =>
        {
            var t = l.Teams[past.Chair!];
            double Of(string id) => Negotiation.InterestIn(l, l.Players[id], t).Utility;
            var with = (Of(friend), Of(enemy));
            var why = Negotiation.InterestIn(l, l.Players[friend], t).Factors.Concat(Negotiation.InterestIn(l, l.Players[enemy], t).Factors).Select(f => f.Label).ToList();
            Assert.Contains("You were one of his people", why);
            Assert.Contains("Hasn't forgiven you", why);
            var before = l.Before;
            l.Before = null;
            var without = (Of(friend), Of(enemy));
            l.Before = before;
            return (with.Item1 - without.Item1, with.Item2 - without.Item2, 0);
        });
        Assert.InRange(good, 0.1, 0.17);
        Assert.InRange(bad, -0.2, -0.12);
        await gm.Change(l =>
        {
            while (l.Phase == "offseason") Offseason.Step(l, true, 0);
            LeagueYear.Days(l, 5);
            return true;
        });
        Assert.Equal("regular-season", await gm.Read(l => l.Phase));
        // His own career is where it was, and could go another way as well.
        Assert.Equal("over", (await league.MyCareer()).Next);
    }

    [Fact]
    public async Task AndThenTheNextOne()
    {
        var saves = new SaveFolder(_dir);
        using var league = saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 5, TeamId = "HAL", Way = "late", Number = 72 });
        var p = await Over(league);
        var kid = "";
        await league.Change(l =>
        {
            var c = l.Career!;
            c.Ended!.Raised = "HAL";
            var skill = SkillWeb.Nodes.First(n => n.Kind == "skill" && n.Works && n.Match != null);
            c.Taken.Add(skill.Id);
            kid = l.Teams["HAL"].Roster.First(id => l.Players[id].Skater != null && Ratings.Age(l.Players[id], l.Season) <= 23);
            Ending.Know(l, kid, "kid");
            return true;
        });
        p = await league.MyCareer();
        _out.WriteLine(string.Join("\n", p.Leaves.Select(b => $"{b.Id}: {b.Name}. {b.Text}")));
        Assert.Contains(p.Kids, k => k.Id == kid);
        NewCareer New(string team, double number) => new NewCareer { FirstName = "Robbie", LastName = "Marsh", Seed = 99, TeamId = team, Number = number };
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.NextOne(New("HAL", 72), "stick", null)); // (it's in the rafters)
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.NextOne(New("HAL", 71), "a million dollars", null));

        // Somebody new, with the old one's skill.
        var leave = p.Leaves.First(b => b.Id.StartsWith("skill:"));
        using (var next = saves.Found(await league.NextOne(New("HAL", 71), leave.Id, null)))
        {
            var q = await next.MyCareer();
            Assert.Equal(("camp", "Marsh", p.Year + 1), (q.Next, q.Me.LastName, q.Year));
            Assert.True(Careers.Has(q.Career, leave.Name) || q.Career.Life!.Taught!.Any(t => t.Skill == leave.Id.Substring(6)));
            Assert.Empty(q.Before);
            Assert.Equal("you-1", (await next.Read(l => l.Before!.Single().PlayerId)));
            for (var i = 0; i < 25; i++)
            {
                q = await next.MyCareer();
                if (q.Next == "scene") await next.AnswerScene(Enumerable.Range(0, q.Scene!.Answers.Count).First(k => q.Scene.Answers[k].Text != "" && !q.Scene.Answers[k].Cannot));
                else await next.CareerOn();
            }
            Assert.Contains((await next.MyCareer()).Career.Life!.Choices, x => x.Scene == "that-number");
        }

        // Or the kid himself.
        var name = p.Kids.First(k => k.Id == kid);
        using var his = saves.Found(await league.NextOne(New("", 12), "stick", kid));
        var h = await his.MyCareer();
        _out.WriteLine($"{h.Me.FirstName} {h.Me.LastName}, {h.Age}, {h.Overall} in {h.Team.City}: {h.Next}, {h.Points} points, {h.Before.Count} seasons before; {h.Career.Story[0].Text}");
        Assert.Equal((name.LastName, "you"), (h.Me.LastName, h.Me.Id));
        Assert.True(h.Before.Count >= 1);
        Assert.Contains(h.Career.Marks!, m => m.Id == "stick");
        for (var i = 0; i < 12; i++)
        {
            h = await his.MyCareer();
            if (h.Next == "scene") await his.AnswerScene(0);
            else await his.CareerOn();
        }
        Assert.Contains((await his.MyCareer()).Career.Games, g => g.How != "camp");
    }

    [Fact]
    public async Task TheOtherLife()
    {
        using var league = new SaveFolder(_dir).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 12, TeamId = "HAL" });
        await league.Change(l =>
        {
            var me = Careers.Me(l);
            me.BirthYear -= 7;
            for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++) me.Skater![k] = Math.Min(95, me.Skater[k] + 16);
            return true;
        }); // (old enough for anybody to ring)
        await Assert.ThrowsAsync<InvalidOperationException>(async () => { await league.SeeOther(); if (!league.HasOther) throw new InvalidOperationException(); });
        var said = new List<string>();
        var p = await Over(league, 4, said);
        Assert.True(league.HasOther, string.Join("\n", said));
        var steps = new List<double>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await league.SeeOther(x => { steps.Add(x); return true; });
        var other = (await league.MyCareer()).Career.Ended!.Other!;
        _out.WriteLine($"{clock.Elapsed.TotalSeconds:0.0} s, {steps.Count} steps; {p.Career.Ended!.Gp} games really\n{other.Season} {other.TeamId}\n" + string.Join("\n", other.Lines));
        Assert.InRange(other.Lines.Count, 3, 9);
        Assert.DoesNotContain(other.TeamId, new[] { "", "HAL" });
        Assert.True(steps.Count > 5 && steps.All(x => x is >= 0 and <= 1));
    }
}
