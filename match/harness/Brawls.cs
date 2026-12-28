using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;

/// <summary>Fights: how many there are, what over, how long they last, how they end, and whether the stronger man wins.</summary>
sealed class Brawls
{
    public readonly List<string> Fought = new List<string>();
    public int Asked, Refused;
    public double Seconds, Thrown, Landed, Stronger, Decided;
    public readonly List<string> Ends = new List<string>();

    public static Brawls Play(string json, uint k, double often)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        setup.Rules.Sliders.Fights = often;
        var ai = new TeamAI(setup);
        var m = new Match(setup);
        var input = new TickInput();
        var b = new Brawls();
        var was = FightStage.None;
        while (!m.IsOver)
        {
            input.Clear();
            ai.Produce(m, input);
            var last = m.Fight.Stage;
            var ticks = m.Fight.Ticks;
            m.Step(input);
            var g = m.Fight;
            if (g.Stage == FightStage.Asking && last == FightStage.None) b.Asked++;
            if (g.Stage == FightStage.None && last == FightStage.Asking) b.Refused++;
            if (g.Stage == FightStage.Over && last == FightStage.Fighting)
            {
                b.Seconds += ticks / 60.0;
                b.Thrown += g.A.Thrown + g.B.Thrown;
                b.Landed += g.A.Landed + g.B.Landed;
                var (p, q) = (m.Players[g.A.Man], m.Players[g.B.Man]);
                b.Fought.Add($"{g.Cause}: {p.Setup.Archetype} v {q.Setup.Archetype}");
                b.Ends.Add(g.End.ToString());
                if (g.Winner >= 0 && Math.Abs(Fights.Strength(p) - Fights.Strength(q)) > 0.05)
                {
                    b.Decided++;
                    if (Fights.Strength(m.Players[g.Winner]) > Fights.Strength(m.Players[g.Other(g.Winner)])) b.Stronger++;
                }
            }
            was = g.Stage;
        }
        return b;
    }

    public static void Print(Brawls[] all)
    {
        double n = all.Length, f = Math.Max(1, all.Sum(b => b.Fought.Count));
        Console.WriteLine($"  asked {all.Sum(b => b.Asked) / n:0.00} a game, turned down {all.Sum(b => b.Refused) / n:0.00}, fights {all.Sum(b => b.Fought.Count) / n:0.00}");
        Console.WriteLine($"  {all.Sum(b => b.Seconds) / f:0.0} s each, {all.Sum(b => b.Thrown) / f:0.0} thrown, {all.Sum(b => b.Landed) / f:0.0} landed; the stronger man wins {all.Sum(b => b.Stronger) / Math.Max(1, all.Sum(b => b.Decided)):P0} of {all.Sum(b => b.Decided)}");
        foreach (var g in all.SelectMany(b => b.Ends).GroupBy(x => x).OrderByDescending(x => x.Count())) Console.WriteLine($"  {g.Count() / f:P0} {g.Key}");
        foreach (var g in all.SelectMany(b => b.Fought).GroupBy(x => x.Split(':')[0]).OrderByDescending(x => x.Count())) Console.WriteLine($"  over {g.Key}: {g.Count()}");
        foreach (var g in all.SelectMany(b => b.Fought).SelectMany(x => x.Split(": ")[1].Split(" v ")).GroupBy(x => x).OrderByDescending(x => x.Count())) Console.Write($"  {g.Key} {g.Count()}");
        Console.WriteLine();
    }
}
