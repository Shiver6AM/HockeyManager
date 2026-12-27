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
        public List<string> Told = new();
        public Dictionary<string, int> Clocks = new();
        /// <summary>By scene and answer: what the coach thought and what he had, before and ten games after.</summary>
        public List<(string Scene, string Answer, bool Moved)> Did = new();
    }

    /// <summary>Everything about a career an answer may change, in one line.</summary>
    private static string Now(CareerPage p)
    {
        var l = p.Career.Life!;
        return string.Join("|", p.Career.Trust, l.Nerve, string.Join(",", l.People.Keys().Select(k => k + l.People[k])), l.Promises.Count, string.Join(",", l.Promises.Select(x => x.Text)),
            string.Join(",", l.Effects.Select(e => e.Kind + e.Who + e.Key + e.By + e.Games)), string.Join(",", l.Clocks.Select(c => c.Id + c.At)), p.Me.Injury?.DaysLeft);
    }

    private async Task<Lived> Live(int seed, string how, int seasons)
    {
        var pos = new[] { "C", "D", "RW", "LW" }[seed % 4];
        var type = pos == "D" ? Careers.DefenseTypes[seed % 3] : Careers.ForwardTypes[seed % 7];
        var lived = new Lived { Seed = seed, Pos = pos, How = how };
        var rng = new Rng((uint)(seed * 31 + 7));
        using var league = _saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Pos = pos, Archetype = type, Seed = 5000 + seed * 101 });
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
                var x = await league.AnswerScene(k);
                Assert.False(string.IsNullOrWhiteSpace(x.After) || x.After.Contains('{'), s.Id);
                lived.Choices.Add(x);
                lived.Did.Add((s.Id, x.Answer, Now(await league.MyCareer()) != Now(p)));
            }
            else if (p.Next == "offers") await league.AcceptOffer(0);
            else if (p.Next == "review" && ++years >= seasons)
            {
                (lived.Trust, lived.Overall, lived.Level, lived.Kept, lived.Broken, lived.Nerve) = (p.Career.Trust, p.Overall, p.Level, p.Career.Life.Kept, p.Career.Life.Broken, p.Career.Life.Nerve);
                lived.Ends = $"{p.Team.Id} {p.Career.Line} {p.Season?.Gp}gp {p.Season?.G}-{p.Season?.A}";
                lived.Told = p.Career.Story.Select(s => s.Text).ToList();
                return lived;
            }
            else
            {
                // (He looks after himself as anybody would.)
                var plan = p.Career.Life.Nerve < 35 ? "rest" : rng.Pick(new[] { "extra", "video", "mate", "rest" });
                await league.PlanEvenings(plan, plan == "mate" ? p.Room[0].Id : null);
                await league.CareerOn(10);
            }
        }
        throw new InvalidOperationException($"Career {seed} went nowhere");
    }

    /// <summary>
    /// The robot lives careers and looks for what's wrong with them: scenes nobody sees, scenes seen too often, and answers that change
    /// nothing. ROBOT=1000 for a long look.
    /// </summary>
    [Fact]
    public async Task ARobotLivesManyCareers()
    {
        var n = int.TryParse(Environment.GetEnvironmentVariable("ROBOT"), out var many) ? many : 11;
        var all = new ConcurrentBag<Lived>();
        using var gate = new SemaphoreSlim(6);
        await Task.WhenAll(Enumerable.Range(0, n).Select(async seed =>
        {
            await gate.WaitAsync();
            try
            {
                all.Add(await Task.Run(() => Live(seed, "any", 2)));
            }
            finally
            {
                gate.Release();
            }
        }));
        var each = all.SelectMany(l => l.Choices).GroupBy(x => x.Scene).ToDictionary(g => g.Key, g => g.Count());
        foreach (var l in all.OrderBy(l => l.Seed)) _out.WriteLine($"{l.Seed} {l.Pos}: {l.Choices.Count} scenes, {l.Ends}, trust {l.Trust}, overall {l.Overall}, level {l.Level}, word {l.Kept}/{l.Kept + l.Broken}, nerve {l.Nerve} (least {l.Least}), clocks {string.Join(" ", l.Clocks.Keys)}, traded {l.Told.Count(t => t.Contains("traded to"))}, fired {l.Told.Count(t => t.Contains("was fired"))}, hip {l.Told.Count(t => t.StartsWith("The hip"))}");
        foreach (var s in Scenes.All) _out.WriteLine($"  {s.Id,-16}{(each.TryGetValue(s.Id, out var k) ? k : 0),4}  {string.Join(" / ", all.SelectMany(l => l.Choices).Where(x => x.Scene == s.Id).GroupBy(x => x.Answer).Select(g => g.Count()))}");
        Assert.True(Scenes.All.Count >= 40);
        var still = all.SelectMany(l => l.Did).Where(d => !d.Moved).Select(d => d.Scene + ": " + d.Answer).Distinct().ToList();
        Assert.True(still.Count == 0, "Changes nothing: " + string.Join("; ", still));
        // About thirty things a season to decide, and most of the book seen.
        Assert.InRange(all.Average(l => l.Choices.Count) / 2, 18, 42);
        Assert.True(each.Count >= Scenes.All.Count * 0.7, $"{each.Count} of {Scenes.All.Count} scenes were seen");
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
