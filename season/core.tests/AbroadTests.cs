using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>A year in Europe, and two weeks for his country (stage 6 of docs/pro-career-plan.md).</summary>
public sealed class AbroadTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hgm-abroad-" + Guid.NewGuid().ToString("N"));

    public AbroadTests(ITestOutputHelper o) => _out = o;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    /// <summary>He lives until something is so. The first answer he can give, unless there's one to choose.</summary>
    private async Task<CareerPage> Until(LocalLeague league, Func<CareerPage, bool> so, Dictionary<string, int>? say = null, Func<CareerPage, int>? sign = null, Action<CareerPage>? see = null, int most = 900)
    {
        for (var i = 0; ; i++)
        {
            var p = await league.MyCareer();
            if (i > most - 4) _out.WriteLine($"{p.Year} {p.Label} next {p.Next} {p.NextText}, team '{p.Me.TeamId}', stage {p.Career.Stage}; {string.Join(" | ", p.Career.Story.TakeLast(8).Select(s => s.Text))}");
            Assert.True(i < most, "it comes to that");
            see?.Invoke(p);
            if (so(p)) return p;
            if (p.Next == "scene")
            {
                Assert.DoesNotContain("{", p.Scene!.Where + string.Concat(p.Scene.Lines.Select(l => l.Who + l.Text)) + string.Concat(p.Scene.Answers.Select(a => a.Text + a.Terms)));
                var first = Enumerable.Range(0, p.Scene.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot);
                await league.AnswerScene(say != null && say.TryGetValue(p.Scene.Id, out var k) ? k : first);
            }
            else if (p.Next == "offers")
            {
                var at = sign?.Invoke(p) ?? 0;
                if (at < 0 || p.Career.Offers!.Count == 0) await league.SleepOnIt();
                else await league.AcceptOffer(at);
            }
            else await league.CareerOn();
        }
    }

    [Fact]
    public async Task TheUnderTwentiesAtChristmas()
    {
        var medals = new List<string>();
        for (var seed = 0; seed < 4; seed++)
        {
            using var league = new SaveFolder(_dir).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 40 + seed, TeamId = "HAL", Way = "top", Opening = seed % 2 == 0 ? "import" : "name" });
            // (Two go from junior, and two from the big team.)
            var say = new Dictionary<string, int> { ["go-back"] = seed < 2 ? 1 : 0, ["jw-call"] = 0 };
            var p = await Until(league, p => p.Career.Away?.Kind == "juniors", say);
            var (from, nation) = (p.Career.Away!.Back?.Kind, p.Me.Nationality);
            Assert.Equal(seed < 2 ? "junior" : null, from);
            Assert.Equal(($"juniors:{nation}", 4), (p.Team.Id, p.Table.Count));
            Assert.All(p.Mates, m => Assert.StartsWith("extra:", m.Id));
            var trust = p.Career.Away.Trust;
            var began = p.Career.Away.Since!.Value;
            var labels = new List<string>();
            p = await Until(league, p => p.Career.Away?.Kind != "juniors", say, see: x => labels.Add(x.Label));
            Assert.InRange(p.Career.Games[^1].Day - began, 4, 12);
            Assert.Equal((from, trust), (p.Career.Away?.Kind, p.Career.Trust));
            Assert.Equal("Halifax", (p.Upstairs ?? p.Team).City);
            var there = p.Career.Games.Where(g => g.Opponent.StartsWith("juniors:")).ToList();
            var medal = p.Career.Life!.Facts["medal"];
            Assert.Equal(medal == 5 ? 3 : 5, there.Count);
            Assert.Equal(there.Count, there.Select(g => g.Day).Distinct().Count());
            Assert.Equal(medal == 1, p.Career.Spells?.Any(s => s.Kind == "juniors" && s.Won == true) == true);
            Assert.Contains(p.Career.Life.Effects, e => e.Text == "Two weeks for your country");
            medals.Add($"{nation} {medal} {string.Join(" ", there.Select(g => $"{g.Score} {g.Opponent[8..]}"))} | {string.Join("; ", labels.Distinct())}");
            // And only once.
            await Until(league, p => p.Career.Games.Count > 0 && p.Career.Games[^1].Day > began + 25, new Dictionary<string, int>(say) { ["jw-call"] = 99 });
        }
        foreach (var m in medals) _out.WriteLine(m);
    }

    [Fact]
    public async Task AYearInEuropeAndBack()
    {
        using var league = new SaveFolder(_dir).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 9, TeamId = "HAL", Opening = "rink-rat" });
        // His own team's offers aren't what he wants, and the one from abroad is.
        var p = await Until(league, p => p.Career.Away?.Kind == "europe", sign: p =>
        {
            var at = p.Career.Offers!.FindIndex(o => o.Kind == "abroad");
            if (at >= 0) Assert.True(p.Teams.ContainsKey(p.Career.Offers[at].TeamId));
            return at;
        });
        _out.WriteLine($"{p.Team.City} {p.Team.Name}, {p.Overall}, {p.Career.Business!.Abroad!.Salary}, {p.Label}; {p.UpHead}: {p.UpSays}");
        Assert.Equal((14, "season"), (p.Table.Count, p.Career.Stage));
        Assert.Equal(14, p.Table.Select(x => x.Team.Abbr).Distinct().Count());
        Assert.All(p.Table, x => Assert.DoesNotContain(p.Teams.Values, t => !t.Id.Contains(':') && t.Abbr == x.Team.Abbr));
        Assert.True(string.IsNullOrEmpty((await league.MyCareer()).Me.Contract?.ExpiresAs));
        var (town, saved, year) = (p.Team.City, p.Career.Business.Saved, p.Year);
        var (holes, spots, scenes) = (0, new List<string>(), new HashSet<string>());
        p = await Until(league, p => p.Next == "review", see: x =>
        {
            if (x.Scene != null) scenes.Add(x.Scene.Id);
            if (x.Scene?.Lines.Any(l => l.Text.Contains("____")) == true) holes++;
            if (x.Spot != "") spots.Add(x.Spot);
            Assert.Equal(town, x.Team.City);
        });
        _out.WriteLine($"{p.Record}, {p.Season!.Gp}gp {p.Season.G}-{p.Season.A}, {p.Label}, holes in {holes}; {string.Join(" ", scenes)}");
        Assert.InRange(p.Season.Gp, 40, 66);
        Assert.True(spots.Count(s => s is "L1" or "L2") > spots.Count * 0.7, "big minutes");
        Assert.True(holes > 0, "it isn't his language");
        Assert.Contains("e-first", scenes);
        // The summer: he belongs to nobody, and he's paid for the year. Then he signs with whoever calls, and it's camp.
        p = await Until(league, p => p.Career.Stage == "camp" && p.Year > year, sign: p => p.Career.Offers!.FindIndex(o => o.Kind != "abroad"));
        _out.WriteLine($"back with {p.Team.City}, {p.Me.Contract!.Salary}, trust {p.Career.Trust}; {string.Join(" | ", p.Career.Story.TakeLast(6).Select(s => s.Text))}");
        Assert.Null(p.Career.Away);
        Assert.Null(p.Career.Business!.Abroad);
        Assert.True(p.Career.Business.Saved > saved);
        Assert.False(p.Career.Life!.Facts.Has("words"));
        Assert.Contains(p.Career.Spells!, s => s.Kind == "europe" && s.Gp >= 40 && s.Team.StartsWith(town));
        await Until(league, p => p.Career.Stage != "camp");
    }

    /// <summary>From the farm, in the middle of a winter: the contract's torn up, and the league goes on without him.</summary>
    [Fact]
    public void OutOfAContract()
    {
        var league = LeagueMaker.Create(new NewLeague { Seed = 12, Start = "season" });
        LeagueYear.Ensure(league);
        Careers.Begin(league, new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 12, TeamId = "HAL", Opening = "import" });
        var c = league.Career!;
        (c.Stage, league.Day) = ("season", 60);
        Elsewhere.Down(league);
        Elsewhere.Within(league, () => Elsewhere.ToEurope(league));
        var me = Careers.Me(league);
        Assert.Equal(("europe", null, null), (c.Away!.Kind, me.TeamId, me.Contract));
        Assert.DoesNotContain(me.Id, league.Teams["HAL"].Roster);
        Assert.InRange(c.Business!.Abroad!.Salary, 100_000, 900_000);
        Assert.Contains(c.Away.Table.Values(), r => r.W > 5);
        Assert.False(c.Life!.Facts.Has("words")); // (over there it's the others who are hard to follow)
        Elsewhere.FromEurope(league);
        Assert.Equal(Tongue.AtFirst, c.Life.Facts["words"]);
    }

    /// <summary>Every fourth winter, with the ones he plays against all year.</summary>
    [Fact]
    public void TheBigOne()
    {
        var league = LeagueMaker.Create(new NewLeague { Seed = 14, Start = "season" });
        LeagueYear.Ensure(league);
        while ((int)league.Season % 4 != 1) league.Season++;
        Careers.Begin(league, new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 14, TeamId = "HAL", Opening = "import" });
        var (c, me) = (league.Career!, Careers.Me(league));
        c.Stage = "season";
        for (var i = 0; i < 12; i++) c.Games.Add(new CareerGame { Season = league.Season, Day = i, Opponent = "BOS", Score = "W 2-1", How = "simmed" });
        foreach (var k in Enum.GetValues<SkaterRating>()) me.Skater![k] = 84;
        league.Day = 128; // (the last day they ring)
        Assert.Equal("country", Elsewhere.Asked(league));
        Life.Of(league).Promises.Add(new CareerPromise { To = "coach", Kind = "back", Games = 3, Need = 2, Text = "x" });
        Elsewhere.ForCountry(league, "country");
        Assert.Empty(c.Life!.Promises);
        Elsewhere.Within(league, () =>
        {
            var team = league.Teams[c.TeamId];
            _out.WriteLine($"{team.City}: {string.Join(", ", team.Roster.Select(id => $"{league.Players[id].LastName} {Ratings.Overall(league.Players[id])}{(Elsewhere.Extra(id) ? "*" : "")}"))}");
            Assert.All(team.Roster, id => Assert.Equal(me.Nationality, league.Players[id].Nationality));
            Assert.Contains(team.Roster, id => id != me.Id && !Elsewhere.Extra(id));
            Assert.InRange(Farm.ActiveRoster(league, team).Count, 20, 23);
        });
        // (Everybody's back where he was.)
        Assert.All(league.Teams.Values(), t => Assert.All(t.Roster, id => Assert.Equal(t.Id, league.Players[id].TeamId)));
        Assert.Equal((true, "HAL"), (me.Farm == true, me.TeamId));
        for (var i = 0; i < 12 && c.Away != null; i++)
        {
            // (He misses nothing at home: nobody's playing.)
            Assert.True(Elsewhere.Stopped(league));
            Assert.Contains("stopped", Elsewhere.Says(league));
            league.Day++;
            Elsewhere.AfterDay(league);
        }
        Assert.Null(c.Away);
        Assert.InRange(league.Day, 130, Elsewhere.Stops + Elsewhere.Still);
        Assert.Single(c.Life!.Promises);
        Assert.NotEqual(true, me.Farm);
        Assert.InRange(c.Life.Facts["medal"], 1, 5);
    }

    /// <summary>The league stops for it, in a career, in the winters it's played; and everybody still plays 82, in the same order.</summary>
    [Fact]
    public void TheLeagueStops()
    {
        foreach (var big in new[] { true, false })
        {
            var league = LeagueMaker.Create(new NewLeague { Seed = 16, Start = "season" });
            LeagueYear.Ensure(league);
            while ((int)league.Season % 4 == 1 != big) league.Season++;
            var before = league.Schedule.Select(g => (g.Id, g.Day)).ToList();
            var last = GameDay.LastDay(league);
            Careers.Begin(league, new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 16, TeamId = "HAL" });
            Elsewhere.Stop(league);
            Elsewhere.Stop(league); // (once is enough)
            Assert.Equal(before.Select(b => (b.Id, b.Day + (big && b.Day >= Elsewhere.Stops ? Elsewhere.Still : 0))), league.Schedule.Select(g => (g.Id, g.Day)));
            Assert.Equal(last + (big ? Elsewhere.Still : 0), GameDay.LastDay(league));
            Assert.All(league.Teams.Keys(), t => Assert.Equal(82, league.Schedule.Count(g => g.Home == t || g.Away == t)));
            Assert.Equal(big, Calendar.Ahead(league).Any(d => d.What.Contains("world tournament")));
            league.Day = Elsewhere.Stops;
            Assert.Equal(big, Elsewhere.Stopped(league));
            // (Too late to move anything now.)
            Elsewhere.Stop(league);
            Assert.Equal(last + (big ? Elsewhere.Still : 0), GameDay.LastDay(league));
        }
        // Nobody else's league does.
        var other = LeagueMaker.Create(new NewLeague { Seed = 16, Start = "season" });
        LeagueYear.Ensure(other);
        while ((int)other.Season % 4 != 1) other.Season++;
        Assert.DoesNotContain(Calendar.Ahead(other), d => d.What.Contains("world tournament"));
        Assert.Contains(other.Schedule, g => g.Day == Elsewhere.Stops);
    }

    /// <summary>Whoever isn't asked has twelve days, and the days go by until the league plays again.</summary>
    [Fact]
    public async Task TwelveDaysOff()
    {
        using var league = new SaveFolder(_dir).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 17 });
        await league.Change(l =>
        {
            // (The winter it's played, straight away.)
            while ((int)l.Season % 4 != 1) l.Season++;
            Elsewhere.Stop(l);
            return true;
        });
        var (saw, on) = (new List<(string Scene, double Day)>(), new HashSet<double>());
        async Task Look()
        {
            await league.Read(l =>
            {
                if ((int)l.Season % 4 == 1) on.UnionWith(l.Schedule.Where(g => g.Result != null).Select(g => g.Day));
                if (l.Career!.Life?.Scene is { } s && s.Id == "still-days") saw.Add((s.Id, l.Day));
                return true;
            });
        }
        var done = false;
        while (!done)
        {
            await Until(league, p => p.Next == "scene" && p.Scene!.Title == "Twelve days" || p.Year % 4 == 1 && p.Career.Games.Any(g => g.Season == p.Year && g.How != "camp" && g.Day >= Elsewhere.Stops));
            await Look();
            done = saw.Count == 0 || saw.Count == 1 && on.Any(d => d >= Elsewhere.Stops);
            if (!done) await league.AnswerScene(0);
            if (!done) await Until(league, p => p.Career.Games.Any(g => g.Season == p.Year && g.How != "camp" && g.Day >= Elsewhere.Stops));
        }
        Assert.InRange(Assert.Single(saw).Day, Elsewhere.Stops, Elsewhere.Stops + 3);
        Assert.Contains(on, d => d >= 120 && d < Elsewhere.Stops);
        Assert.DoesNotContain(on, d => d >= Elsewhere.Stops && d < Elsewhere.Stops + Elsewhere.Still);
    }

    [Fact]
    public void EveryAnswerThereCanBeGiven()
    {
        var places = new Dictionary<string, string> { ["jw"] = "juniors", ["co"] = "country", ["e-"] = "europe", ["fa"] = "farm", ["f-"] = "europe", ["st"] = "" };
        foreach (var id in new[] { "jw-call", "jw-room", "jw-night", "f-soup", "co-call", "co-room", "co-anthem", "still-days", "farm-abroad", "e-first", "e-market", "e-old", "e-songs", "e-scout", "f-market" })
            for (var k = 0; k < Scenes.Find(id)!.Answers.Length; k++)
            {
                var league = LeagueMaker.Create(new NewLeague { Seed = 15, Start = "season" });
                LeagueYear.Ensure(league);
                Careers.Begin(league, new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 15, TeamId = "HAL", Way = "top" });
                var c = league.Career!;
                (c.Stage, league.Day) = ("season", 90);
                var place = id.EndsWith("-call") ? "" : places[id.Substring(0, 2)];
                if (place == "farm") Elsewhere.Down(league);
                else if (place == "europe") Elsewhere.ToEurope(league);
                else if (place != "") Elsewhere.ForCountry(league, place);
                Elsewhere.Within(league, () =>
                {
                    var who = new JsMap<string> { ["mate"] = league.Teams[c.TeamId].Roster.First(p => p != c.PlayerId) };
                    (Life.Of(league).Scene, Life.Of(league).Nerve) = (new CareerMoment { Id = id, Who = who }, 90);
                    var page = Scenes.Page(league)!;
                    Assert.DoesNotContain("{", page.Where + string.Concat(page.Lines.Select(l => l.Who + l.Text)) + page.Answers[k].Text + page.Answers[k].Terms);
                    var done = Scenes.Answer(league, k);
                    Assert.False(string.IsNullOrWhiteSpace(done.After) || done.After.Contains('{'), id);
                });
                var now = (id, k) switch { ("jw-call", 0) => "juniors", ("co-call", < 2) => "country", ("farm-abroad", 0) => "europe", _ => place == "" ? null : place };
                Assert.Equal(now, c.Away?.Kind);
            }
    }
}
