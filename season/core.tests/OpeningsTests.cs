using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>Twelve ways to begin (stage 6 of docs/pro-career-plan.md), and a year of junior.</summary>
public sealed class OpeningsTests
{
    private readonly ITestOutputHelper _out;

    public OpeningsTests(ITestOutputHelper o) => _out = o;

    private static League Began(string way, string from, double seed = 11, string? team = "HAL")
    {
        var league = LeagueMaker.Create(new NewLeague { Seed = seed, Start = "season" });
        LeagueYear.Ensure(league);
        Careers.Begin(league, new NewCareer { FirstName = "Sam", LastName = "Holloway", Pos = "C", Archetype = "Two-Way", Seed = seed, TeamId = team, Way = way, Opening = from });
        return league;
    }

    [Fact]
    public void EveryWayInIsADifferentPlayer()
    {
        var made = Openings.Ways.SelectMany(w => Openings.Places.Select(p => (Way: w.Id, Place: p.Id, League: Began(w.Id, p.Id)))).ToList();
        Assert.Equal(12, made.Count);
        foreach (var (way, place, league) in made)
        {
            var (me, c) = (Careers.Me(league), league.Career!);
            _out.WriteLine($"{way} {place}: {Ratings.Age(me, league.Season)}, {Ratings.Overall(me)} of {me.Hidden.Potential}, trust {c.Trust}, {me.Contract!.Salary} x {me.Contract.YearsLeft}, {c.Story[0].Text}");
            Assert.Equal((way, place), (c.Way, c.Opening));
            Assert.Equal(place == "import", me.Nationality is not ("CAN" or "USA"));
            Assert.Equal(way switch { "top" => 18, "late" => 19, _ => 20 }, Ratings.Age(me, league.Season));
            Assert.Equal((way != "undrafted", way != "undrafted" ? 3 : 1), (me.Draft != null, (int)me.Contract.YearsLeft));
        }
        double Overall(string way) => made.Where(m => m.Way == way).Average(m => Ratings.Overall(Careers.Me(m.League)));
        Assert.True(Overall("top") > Overall("undrafted") && Overall("undrafted") > Overall("late"));
        // Where he's from says what he's good at, and not how good he is.
        double Of(string place, SkaterRating r) => made.Where(m => m.Place == place).Average(m => Careers.Me(m.League).Skater![r]);
        Assert.True(Of("import", SkaterRating.Handling) > Of("name", SkaterRating.Handling) + 2);
        Assert.True(Of("late-start", SkaterRating.DefIQ) < Of("name", SkaterRating.DefIQ) - 2);
        foreach (var way in Openings.Ways)
        {
            var overall = made.Where(m => m.Way == way.Id).Select(m => Ratings.Overall(Careers.Me(m.League))).ToList();
            Assert.InRange(overall.Max() - overall.Min(), 0, 1);
        }
        Assert.Throws<InvalidOperationException>(() => Began("chosen", "rink-rat"));
    }

    /// <summary>Every one of them can be read, whoever's in it, and every answer does what it says without tripping.</summary>
    [Fact]
    public void EveryAnswerCanBeGiven()
    {
        var ids = Scenes.All.Where(s => s.Id.Length > 2 && s.Id[1] == '-' && "rnlijw".Contains(s.Id[0]) || s.Id is "go-back" or "f-list" or "f-cut" or "f-dray" or "f-pavel" or "f-bins").Select(s => s.Id).ToList();
        Assert.InRange(ids.Count, 28, 40);
        foreach (var id in ids)
            for (var k = 0; k < Scenes.Find(id)!.Answers.Length; k++)
            {
                var place = id[0] switch { 'n' => "name", 'l' => "late-start", 'i' => "import", _ => "rink-rat" };
                var league = Began("top", place);
                var c = league.Career!;
                c.Stage = "season";
                (c.Business ??= new CareerBusiness()).Saved = 500_000;
                if (id.StartsWith("j-")) Elsewhere.Down(league, "junior");
                var mate = league.Teams["HAL"].Roster.First(p => p != c.PlayerId);
                var who = new JsMap<string>();
                foreach (var part in new[] { "mate", "vet", "star", "man" }) who[part] = mate;
                Life.Of(league).Scene = new CareerMoment { Id = id, Who = who };
                Life.Of(league).Nerve = 90;
                Elsewhere.Within(league, () =>
                {
                    var page = Scenes.Page(league)!;
                    Assert.DoesNotContain("{", page.Where + string.Concat(page.Lines.Select(l => l.Who + l.Text)) + page.Answers[k].Text + page.Answers[k].Terms);
                    var done = Scenes.Answer(league, k);
                    Assert.False(string.IsNullOrWhiteSpace(done.After) || done.After.Contains('{'), id);
                });
                Assert.Equal(id == "go-back" && k > 0 || id.StartsWith("j-"), c.Away?.Kind == "junior");
            }
    }

    [Fact]
    public void OneOfTheFirstGoesToABadTeam()
    {
        var league = Began("top", "name", team: null);
        double Strong(Team t) => Farm.ActiveRoster(league, t).Average(Ratings.Overall);
        Assert.InRange(league.Teams.Values().Count(t => Strong(t) < Strong(league.Teams[league.Career!.TeamId])), 0, 6);
    }

    [Fact]
    public void TheHolesClose()
    {
        var league = Began("undrafted", "import");
        var life = Life.Of(league);
        const string said = "Listen. When their winger goes low you switch with your center and take the slot, and never, never chase him behind the net. Okay?";
        var before = 99;
        for (var day = 0; day < 180; day++)
        {
            var heard = Tongue.Heard(life, said);
            var holes = heard.Split("____").Length - 1;
            if (day == 0)
            {
                _out.WriteLine(heard);
                Assert.InRange(holes, 4, 11);
            }
            if (day == 60) _out.WriteLine(heard);
            Assert.True(holes <= before, "a word he knows stays known");
            before = holes;
            Openings.AfterDay(life);
        }
        Assert.Equal((said, 0), (Tongue.Heard(life, said), before));
        // Somebody who grew up with it hears all of it, always.
        Assert.Equal(said, Tongue.Heard(Life.Of(Began("undrafted", "name")), said));
        // A name is a name.
        life.Facts["words"] = 0;
        Assert.Equal("____ Lindqvist and me.", Tongue.Heard(life, "Behind Lindqvist and me."));
    }

    [Fact]
    public async Task AYearOfJuniorAndThenCampAgain()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hgm-junior-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var late = new SaveFolder(dir).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 32, TeamId = "HAL", Way = "late", Opening = "name" }))
            {
                var day = (await late.MyCareer()).Class;
                Assert.InRange(day.Count, 20, 60);
                Assert.Equal(("Sam Holloway", "Halifax"), (day[^1].Name, day[^1].Team));
                Assert.True(day.Zip(day.Skip(1)).All(x => x.First.Pick < x.Second.Pick));
            }
            using var league = new SaveFolder(dir).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 31, TeamId = "HAL", Way = "top", Opening = "import" });
            CareerPage p;
            string town = "", record = "";
            var (seen, camps) = (new HashSet<string>(), 0);
            Assert.InRange((await league.MyCareer()).Class.Count, 2, 4);
            for (var i = 0; ; i++)
            {
                Assert.True(i < 900, "a year goes by");
                p = await league.MyCareer();
                Assert.DoesNotContain("{", p.Scene?.Title ?? "");
                if (p.Career.Away?.Kind == "juniors") Assert.Equal("junior", p.Career.Away.Back!.Kind); // (Christmas)
                else if (p.Upstairs != null)
                {
                    Assert.Equal("junior", p.Career.Away!.Kind);
                    Assert.Single(p.Table, x => x.Team.Id == p.Team.Id && x.Team.City == p.Team.City);
                    (town, record) = (p.Team.City, p.Record);
                }
                if (p.Career.Stage == "camp" && p.Year > 2026 || p.Career.Stage == "camp" && town != "") camps++;
                if (camps > 0) break;
                if (p.Next == "scene")
                {
                    seen.Add(p.Scene!.Id);
                    await league.AnswerScene(p.Scene.Id == "go-back" ? 1 : Enumerable.Range(0, p.Scene.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot));
                }
                else await league.CareerOn();
            }
            _out.WriteLine($"{town} {record}: {string.Join(", ", p.Career.Spells!.Select(s => $"{s.Team} {s.Gp}gp {s.G}-{s.A}"))}; {string.Join(" ", seen)}; now {p.Overall}, level {p.Level}");
            Assert.Contains("go-back", seen);
            Assert.Contains("j-stall", seen);
            var spell = p.Career.Spells!.Single(s => s.Kind == "junior");
            Assert.InRange(spell.Gp, 50, 95);
            Assert.StartsWith(town, spell.Team);
            Assert.True(spell.G + spell.A > spell.Gp * 0.7, "he's the best player they've ever seen");
            Assert.Equal(("Halifax", "camp", 0.0), (p.Team.City, p.Career.Stage, p.Career.CampGames));
            // He isn't asked twice.
            while ((p = await league.MyCareer()).Career.Stage == "camp") await league.CareerOn();
            Assert.NotEqual("go-back", p.Scene?.Id);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
