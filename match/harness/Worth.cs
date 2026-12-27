using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;

/// <summary>What a career skill is worth: the same games with and without it, and what happened while he was on the ice.</summary>
sealed class Worth
{
    private double _ice, _for, _against, _triesFor, _triesAgainst, _goals, _assists, _shots, _hits, _pim, _won;

    private static Worth Play(string json, uint k, string? skill)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        // Their first centre in the even games, a man of the first pair in the odd ones.
        var id = k % 2 == 0 ? setup.Home.Lines.Forwards[0][1] : setup.Home.Lines.Defense[0][0];
        setup.Home.Players.First(p => p.Id == id).Skills = skill == null ? new Dictionary<string, double>() : new Dictionary<string, double> { [skill] = 1 };
        var (m, w) = (new Match(setup), new Worth());
        var ai = new TeamAI(setup);
        var input = new TickInput();
        var me = m.Players[m.IndexOf(id)];
        var (home, away, tries, theirs) = (0, 0, 0, 0);
        while (!m.IsOver && !m.InShootout)
        {
            input.Clear();
            ai.Produce(m, input);
            var on = me.OnIce;
            m.Step(input);
            var (a, b) = (0, 0);
            foreach (var p in m.Players)
                if (p.Side == Side.Home) a += p.Attempts;
                else b += p.Attempts;
            if (on)
            {
                w._for += m.Home.Score - home;
                w._against += m.Away.Score - away;
                w._triesFor += a - tries;
                w._triesAgainst += b - theirs;
            }
            (home, away, tries, theirs) = (m.Home.Score, m.Away.Score, a, b);
        }
        w._ice = me.IceTicks / (double)CoreInfo.TickRate / 3600;
        (w._goals, w._assists, w._shots, w._hits, w._pim) = (me.Goals, me.Assists, me.ShotsOnGoal, me.Hits, me.Pim);
        w._won = m.Home.Score - m.Away.Score;
        return w;
    }

    public static int Run(string dir, int games, string[]? only, int threads)
    {
        var setups = Directory.GetFiles(dir, "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText).ToList();
        if (setups.Count == 0) return 2;
        var skills = new List<string?> { null };
        skills.AddRange(only ?? SkillSet.Names);
        var all = new Worth[skills.Count, games];
        Parallel.For(0, skills.Count * games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i => all[i / games, i % games] = Play(setups[i % games % setups.Count], (uint)(i % games), skills[i / games]));
        Console.WriteLine($"{games} games each. While he's on, per 60 minutes: attempts and goals for and against; a game: his ice time, goals, assists, shots, hits, penalty minutes; the difference it makes, with how sure that is");
        for (var s = 0; s < skills.Count; s++)
        {
            var g = Enumerable.Range(0, games).Select(k => all[s, k]).ToList();
            var ice = g.Sum(x => x._ice);
            double Per(Func<Worth, double> f) => g.Sum(f) / ice;
            double Mean(Func<Worth, double> f) => g.Average(f);
            (double, double) Gain(Func<Worth, double> f)
            {
                var d = Enumerable.Range(0, games).Select(k => f(all[s, k]) - f(all[0, k])).ToList();
                var mean = d.Average();
                return (mean, Math.Sqrt(d.Sum(x => (x - mean) * (x - mean)) / Math.Max(1, games - 1) / games));
            }
            var (goals, sureG) = Gain(x => x._for - x._against);
            var (tries, sureT) = Gain(x => x._triesFor - x._triesAgainst);
            Console.WriteLine($"{skills[s] ?? "(nothing)",-26} {Per(x => x._triesFor),5:0.0} {Per(x => x._triesAgainst),5:0.0}  {Per(x => x._for),5:0.00} {Per(x => x._against),5:0.00}   {Mean(x => x._ice) * 60,4:0.0} min {Mean(x => x._goals),4:0.00} g {Mean(x => x._assists),4:0.00} a {Mean(x => x._shots),4:0.0} s {Mean(x => x._hits),4:0.0} h {Mean(x => x._pim),4:0.0} pim   goals {goals,5:+0.00;-0.00} ±{sureG:0.00}  attempts {tries,5:+0.0;-0.0} ±{sureT:0.0}");
        }
        return 0;
    }
}
