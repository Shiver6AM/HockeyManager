using System;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;

/// <summary>Who gets hurt, and from what: men a game on each side, and the risk behind it (which settles in far fewer games). Nets knocked off too.</summary>
sealed class Hurt
{
    private readonly double[,] _risk = new double[2, 3];
    private readonly int[] _men = new int[2], _downs = new int[2];
    private readonly double[] _over = new double[2];
    private int _nets, _days, _goals, _shots, _blocks, _powerPlays, _ppGoals;
    private double _energy, _seconds;

    public static Hurt Play(string json, uint k, bool person, int minutes, string? sliders)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        setup.Rules.PeriodSeconds = minutes * 60;
        // e.g. "nets=0,hitting=2", as the schema calls them.
        foreach (var x in (sliders ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')))
        {
            var to = typeof(Sliders).GetProperty(char.ToUpperInvariant(x[0][0]) + x[0].Substring(1)) ?? throw new ArgumentException($"No slider {x[0]}");
            to.SetValue(setup.Rules.Sliders, double.Parse(x[1], System.Globalization.CultureInfo.InvariantCulture));
        }
        if (person) setup.ControlledSide = k % 2 == 0 ? "home" : "away";
        var his = person && k % 2 == 1 ? Side.Away : Side.Home;
        var ai = new TeamAI(setup);
        IInputSource source = person ? new ScriptedPerson(ai, his, setup.Seed) : ai;
        var m = new Match(setup);
        var input = new TickInput();
        var h = new Hurt();
        var down = new bool[m.Players.Count];
        while (!m.IsOver)
        {
            input.Clear();
            source.Produce(m, input);
            m.Step(input);
            foreach (var p in m.Players)
            {
                if (p.OnIce && !p.IsGoalie && m.Phase == MatchPhase.Play) (h._energy, h._seconds) = (h._energy + p.Energy, h._seconds + 1);
                var now = p.DownTicks > 0 && p.Knock.Kind >= HockeyGM.Match.Physics.KnockKind.Fall;
                if (now && !down[p.Index]) (h._downs[p.Side == his ? 0 : 1], h._over[p.Side == his ? 0 : 1]) = (h._downs[p.Side == his ? 0 : 1] + 1, h._over[p.Side == his ? 0 : 1] + p.Knock.Force * p.Knock.Force);
                down[p.Index] = now;
            }
        }
        foreach (var e in m.InjuryEvents)
        {
            h._men[m.Players[m.IndexOf(e.PlayerId)].Side == his ? 0 : 1]++;
            h._days += e.Days;
        }
        for (var s = 0; s < 2; s++) for (var c = 0; c < 3; c++) h._risk[s == (int)his ? 0 : 1, c] = m.HurtRisk[s * 3 + c];
        h._nets = m.NetsOff;
        h._goals = m.GoalEvents.Count;
        h._blocks = m.Players.Sum(p => p.Blocks);
        foreach (var t in new[] { m.Home, m.Away }) (h._shots, h._powerPlays, h._ppGoals) = (h._shots + t.Shots, h._powerPlays + t.PpOpps, h._ppGoals + t.PpGoals);
        return h;
    }

    public static void Print(Hurt[] all, bool person)
    {
        double n = all.Length;
        for (var s = 0; s < 2; s++)
        {
            double R(int c) => all.Sum(h => h._risk[s, c]) / n;
            var downs = all.Sum(h => h._downs[s]);
            Console.WriteLine($"  {(person ? s == 0 ? "his team  " : "opponents " : s == 0 ? "home      " : "away      ")} hurt {all.Sum(h => h._men[s]) / n:0.00} a game; risk {R(0) + R(1) + R(2):0.000}: knocked down {R(0):0.000}, blocked shots {R(1):0.000}, saves {R(2):0.000}; put down {downs / n:0.0} times, force squared {all.Sum(h => h._over[s]) / Math.Max(1, downs):0.00}");
        }
        Console.WriteLine($"  nets off {all.Sum(h => h._nets) / n:0.00} a game; days out {all.Sum(h => h._days) / Math.Max(1.0, all.Sum(h => h._men[0] + h._men[1])):0.0} each; goals {all.Sum(h => h._goals) / n:0.00}");
        Console.WriteLine($"  shots {all.Sum(h => h._shots) / n:0.0}, blocked {all.Sum(h => h._blocks) / n:0.0}, power plays {all.Sum(h => h._powerPlays) / n:0.0} at {all.Sum(h => h._ppGoals) / Math.Max(1.0, all.Sum(h => h._powerPlays)):P0}, energy on the ice {all.Sum(h => h._energy) / Math.Max(1, all.Sum(h => h._seconds)):0}");
    }
}
