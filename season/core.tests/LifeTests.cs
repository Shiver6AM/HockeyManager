using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Season.Tests;

/// <summary>A career off the ice (stage 2 of docs/pro-career-plan.md): scenes, his word, what's coming, and a robot that lives many careers.</summary>
public sealed class LifeTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hgm-life-" + Guid.NewGuid().ToString("N"));
    private readonly SaveFolder _saves;

    public LifeTests(ITestOutputHelper o)
    {
        _out = o;
        _saves = new SaveFolder(_dir);
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class Lived
    {
        public string Pos = "", How = "", Ends = "";
        public int Seed;
        public double Trust, Overall, Level, Kept, Broken, Nerve, Least = 100;
        public List<CareerChoice> Choices = new();
        public List<string> Told = new(), Talks = new(), Spells = new();
        public HashSet<int> Years = new();
        public Dictionary<string, int> Clocks = new();
        /// <summary>By scene and answer: what the coach thought and what he had, before and ten games after.</summary>
        public List<(string Scene, string Answer, bool Moved)> Did = new();
    }

    /// <summary>Everything about a career an answer may change, in one line.</summary>
    private static string Now(CareerPage p)
    {
        var l = p.Career.Life!;
        return string.Join("|", p.Career.Trust, l.Nerve, string.Join(",", l.People.Keys().Select(k => k + l.People[k])), l.Promises.Count, string.Join(",", l.Promises.Select(x => x.Text)),
            l.Vote?.About, l.Captain, l.Lesson?.Skill, l.Fuses?.Count, string.Join(",", (l.Friends ?? new()).Select(f => f.Id + f.Step + f.End)), l.Facts.Or("home", 0), p.Career.Business?.Saved, string.Join(",", l.Effects.Select(e => e.Kind + e.Who + e.Key + e.By + e.Games)), string.Join(",", l.Clocks.Select(c => c.Id + c.At)), p.Me.Injury?.DaysLeft, p.Me.Skater!.Skating, p.Me.Skater.Checking, p.Me.TeamId, p.Me.Contract?.Salary, p.Career.Business?.Agent, p.Career.Business?.Saved, p.Scene?.Id);
    }

    private async Task<Lived> Live(int seed, string how, int seasons)
    {
        var pos = new[] { "C", "D", "RW", "LW" }[seed % 4];
        var type = pos == "D" ? Careers.DefenseTypes[seed % 3] : Careers.ForwardTypes[seed % 7];
        var lived = new Lived { Seed = seed, Pos = pos, How = how };
        var rng = new Rng((uint)(seed * 31 + 7));
        using var league = _saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Pos = pos, Archetype = type, Seed = 5000 + seed * 101, Way = Openings.Ways[(int)seed % 3].Id, Opening = Openings.Places[(int)seed % 4].Id });
        if (int.TryParse(Environment.GetEnvironmentVariable("ROBOT_OLDER"), out var older))
            await league.Change(l =>
            {
                var me = Careers.Me(l);
                me.BirthYear -= older;
                for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++) me.Skater![k] = Math.Min(95, me.Skater[k] + 14);
                return true;
            });
        var years = 0;
        for (var i = 0; i < 400 * seasons; i++)
        {
            var p = await league.MyCareer();
            lived.Least = Math.Min(lived.Least, p.Career.Life!.Nerve);
            foreach (var c in p.Career.Life.Clocks) lived.Clocks[c.Id] = 1;
            if (p.Next == "scene")
            {
                var s = p.Scene!;
                Assert.NotEmpty(s.Lines);
                Assert.DoesNotContain("{", s.Where + string.Concat(s.Lines.Select(l => l.Who + l.Text)) + string.Concat(s.Answers.Select(a => a.Text + a.Terms)));
                var can = Enumerable.Range(0, s.Answers.Count).Where(k => s.Answers[k].Text != "" && !s.Answers[k].Cannot).ToList();
                Assert.True(can.Count > 0, s.Id + " leaves nothing to say");
                var k = how == "first" ? can[0] : how == "last" ? can[^1] : rng.Pick(can);
                if (s.Calls.Count > 0 && rng.Chance(0.7))
                {
                    await league.RingFirst(rng.Pick(s.Calls).Id);
                    var rung = (await league.MyCareer()).Scene!;
                    Assert.Contains(rung.Advice!.Value, can);
                    Assert.False(string.IsNullOrWhiteSpace(rung.Said));
                    if (how == "any") k = rung.Advice.Value;
                }
                var x = await league.AnswerScene(k);
                Assert.False(string.IsNullOrWhiteSpace(x.After) || x.After.Contains('{'), s.Id);
                lived.Choices.Add(x);
                lived.Did.Add((s.Id, x.Answer, Now(await league.MyCareer()) != Now(p)));
            }
            else if (p.Next == "offers")
            {
                // (He asks for this and that, sleeps on it, files, stays at home, and signs in the end.)
                var o = p.Career.Offers!;
                lived.Talks.Add($"{p.Career.Business!.Talks!.Stage} {p.Career.Business.Talks.Day}: {string.Join(", ", o.Select(x => $"{x.TeamId} {x.Kind} {x.Years}x{x.Salary / 1e6:0.00}"))} | {p.Career.Business.Talks.Said}");
                if (seed % 6 == 3 && o.FindIndex(x => x.Kind == "abroad") is >= 0 and var abroad) await league.AcceptOffer(abroad); // (somebody has to go to Europe)
                else if (seed % 6 == 3 && p.Career.Business.Talks.Stage == "week") await league.SleepOnIt();
                else if (how != "any") { if (o.Count > 0) await league.AcceptOffer(0); else await league.SleepOnIt(); }
                else if (p.CanHoldOut && rng.Chance(0.5)) await league.HoldOut();
                else if (p.CanFile && rng.Chance(0.3)) await league.FileForArbitration();
                else if (o.Count == 0 || rng.Chance(0.45)) await league.SleepOnIt();
                else if (rng.Chance(0.25)) await league.AcceptOffer((int)rng.Int(0, o.Count - 1));
                else if (o.FindIndex(x => x.Kind == "deal") is >= 0 and var deal)
                {
                    var asks = new List<string> { "more", "more", "longer", "shorter", "stay", "bonus" };
                    if (o[deal].Friend != null) asks.Add("keep");
                    try { await league.AskFor(deal, rng.Pick(asks)); }
                    catch (InvalidOperationException e) when (e.Message.Contains("nerve")) { }
                }
            }
            else if (p.Next == "review" && lived.Years.Add(p.Before.Count) && p.Career.Business is { } b)
                lived.Talks.Add($"-- {p.Age}: {p.Team.Id} {p.Overall}, {p.Season?.Gp}gp {p.Season?.G}-{p.Season?.A}, ${p.Me.Contract?.Salary / 1e6:0.00}M, saved {b.Saved / 1e6:0.0}, worn {string.Join(" ", p.Body.Select(x => x.Worn.ToString("0")))}, takes {string.Join(" ", p.Body.Select(x => x.Takes.ToString("0.0")))}");
            else if (p.Next == "over" || p.Next == "review" && ++years >= seasons)
            {
                (lived.Trust, lived.Overall, lived.Level, lived.Kept, lived.Broken, lived.Nerve) = (p.Career.Trust, p.Overall, p.Level, p.Career.Life.Kept, p.Career.Life.Broken, p.Career.Life.Nerve);
                lived.Ends = $"{(p.Career.Ended is { } end ? $"over at {end.Age} ({end.How}) " : "")}{p.Team.Id} {p.Career.Line} {p.Season?.Gp}gp {p.Season?.G}-{p.Season?.A}";
                lived.Spells = (p.Career.Spells ?? new()).Select(s => $"{s.Season}:{s.Gp}gp {s.G}-{s.A}{(s.Won == true ? " won" : "")}").ToList();
                lived.Told = p.Career.Story.Select(s => s.Text).ToList();
                lived.Talks.Add($"-- called {string.Join(", ", p.Career.Called ?? new())}; is {p.Career.Calling?.Id ?? "nothing"} since {p.Career.Calling?.Season}: {string.Join(", ", p.Career.Calling?.Skills ?? new())}, {p.CallingPoints} left | {string.Join(", ", p.Callings.Select(k => $"{k.Kind.Id} {k.At:0}/{k.Of:0}"))} | refs {p.Career.Life.Facts.Or("refs", 0)}, {p.Book.Count} lines in the book");
                return lived;
            }
            else if (p.Types.Length > 0 && rng.Chance(0.3)) await league.BecomeSomebodyElse(p.Me.Pos, rng.Pick(p.Types));
            else
            {
                if (p.CanTell && p.Age >= 33 && rng.Chance(0.1)) await league.TellThem();
                // (He wants things, and does what he did on good nights.)
                if (p.CouldWant.Count > 0 && rng.Chance(0.4)) await league.WriteDown(rng.Pick(p.CouldWant).Id);
                if (p.Career.Life.NextStep != null && rng.Chance(0.7)) await league.AddToRoutine();
                // (Called something, he answers sooner or later, and learns what it has.)
                if (p.Career.Calling == null && p.Career.Called is { Count: > 0 } called && rng.Chance(0.3)) await league.AnswerCalling(rng.Pick(called));
                else if (p.Career.Calling is { } calling && p.CallingPoints > 0 && Callings.Kind(calling.Id).Skills.FirstOrDefault(s => !calling.Skills.Contains(s.Name)) is { } next) await league.LearnCalling(next.Name);
                // (He looks after himself as anybody would.)
                if (p.Voters.Count > 0)
                    foreach (var v in p.Voters.Where(v => v.Works != null && v.Said == null).Take(2)) if (p.Career.Life.Vote!.Talked.Keys().Count() < 3) await league.TalkRound(v.Man.Id, v.Works!);
                var plan = p.Career.Life.Nerve < 35 || p.Me.TeamId != p.Team.Id ? "rest" : rng.Pick(p.Room.Count > 0 ? new[] { "extra", "video", "mate", "rest" } : new[] { "extra", "video", "rest" });
                await league.PlanEvenings(plan, plan == "mate" ? p.Room[0].Id : null);
                await league.CareerOn(p.Voters.Count > 0 ? 1 : 10);
            }
        }
        throw new InvalidOperationException($"Career {seed} went nowhere");
    }

    /// <summary>
    /// The robot lives careers and looks for what's wrong with them: scenes nobody sees, scenes seen too often, and answers that change
    /// nothing. ROBOT=1000 for a long look, ROBOT_YEARS=15 for whole careers, and ROBOT_OLDER=11 for how they end.
    /// </summary>
    [Fact]
    public async Task ARobotLivesManyCareers()
    {
        var n = int.TryParse(Environment.GetEnvironmentVariable("ROBOT"), out var many) ? many : 11;
        var seasons = int.TryParse(Environment.GetEnvironmentVariable("ROBOT_YEARS"), out var long_) ? long_ : 2;
        var all = new ConcurrentBag<Lived>();
        using var gate = new SemaphoreSlim(6);
        await Task.WhenAll(Enumerable.Range(0, n).Select(async seed =>
        {
            await gate.WaitAsync();
            try
            {
                all.Add(await Task.Run(() => Live(seed, "any", seasons)));
            }
            finally
            {
                gate.Release();
            }
        }));
        var each = all.SelectMany(l => l.Choices).GroupBy(x => x.Scene).ToDictionary(g => g.Key, g => g.Count());
        foreach (var l in all.OrderBy(l => l.Seed)) _out.WriteLine($"{l.Seed} {l.Pos}: {l.Choices.Count} scenes, {l.Ends}, trust {l.Trust}, overall {l.Overall}, level {l.Level}, word {l.Kept}/{l.Kept + l.Broken}, nerve {l.Nerve} (least {l.Least}), clocks {string.Join(" ", l.Clocks.Keys)}, traded {l.Told.Count(t => t.Contains("traded to"))}, fired {l.Told.Count(t => t.Contains("was fired"))}, hip {l.Told.Count(t => t.StartsWith("The hip"))}, down {l.Told.Count(t => t.StartsWith("You were sent down"))}, up {l.Told.Count(t => t.Contains("called you up"))}, spells {string.Join(" ", l.Spells)}");
        foreach (var l in all.OrderBy(l => l.Seed).Take(6)) _out.WriteLine($"{l.Seed}\n  " + string.Join("\n  ", l.Talks));
        foreach (var s in Scenes.All) _out.WriteLine($"  {s.Id,-16}{(each.TryGetValue(s.Id, out var k) ? k : 0),4}  {string.Join(" / ", all.SelectMany(l => l.Choices).Where(x => x.Scene == s.Id).GroupBy(x => x.Answer).Select(g => g.Count()))}");
        Assert.True(Scenes.All.Count >= 40);
        var still = all.SelectMany(l => l.Did).Where(d => !d.Moved).Select(d => d.Scene + ": " + d.Answer).Distinct().ToList();
        Assert.True(still.Count == 0, "Changes nothing: " + string.Join("; ", still));
        // About thirty things a season to decide, and most of the book seen.
        Assert.InRange(all.Average(l => l.Choices.Count) / seasons, 18, 42);
        // (What was lit goes off years later, and the big tournament is every fourth year.)
        // (And the last of them are for old men, and for whoever comes after somebody.)
        var old = new[] { "both-up", "boyhood", "home-team", "home-town", "paper", "trap", "heir", "heir-now", "half-step", "if-mine", "tryout", "tryout-cut", "last-time", "last-morning", "that-number", "his-rink" };
        bool Late(string id) => old.Contains(id) || seasons < 5 && (id.StartsWith("f-") || id.StartsWith("co-"));
        var (seen, could) = (each.Count(x => !Late(x.Key)), Scenes.All.Count(s => !Late(s.Id)));
        Assert.True(seen >= could * 0.75, $"{seen} of {could} scenes were seen");
    }

    /// <summary>Two seasons played differently end differently.</summary>
    [Fact]
    public async Task ChoicesMakeAnotherCareer()
    {
        var two = await Task.WhenAll(Task.Run(() => Live(3, "first", 1)), Task.Run(() => Live(3, "last", 1)));
        _out.WriteLine(string.Join("\n", two.Select(l => $"{l.How}: {l.Ends} trust {l.Trust} overall {l.Overall} word {l.Kept}/{l.Kept + l.Broken}\n  " + string.Join("\n  ", l.Choices.Select(x => $"{x.Day} {x.Title}: {x.Answer} → {x.After}")))));
        Assert.NotEqual(two[0].Ends, two[1].Ends);
    }
}
