using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

/// <summary>What gets called, and what sticks do to the man with the puck from in front of him, beside him and behind him.</summary>
sealed class Fouls
{
    private readonly SortedDictionary<string, double> _sum = new SortedDictionary<string, double>(StringComparer.Ordinal);
    private void Add(string what, double x = 1) => _sum[what] = (_sum.TryGetValue(what, out var v) ? v : 0) + x;

    /// <summary>Where he is from the man with the puck: by the way that man's going, or facing if he's standing.</summary>
    private static string From(PlayerState c, Vec2 at)
    {
        var way = c.Velocity.Length > 2 ? c.Velocity : Vec2.FromAngle(c.Facing);
        var a = Math.Abs(Skating.AngleBetween(way, at - c.Position));
        return a < 1.05 ? "front" : a < 1.92 ? "side" : "behind";
    }

    public static Fouls Play(string json, uint k, bool person)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        var ai = new TeamAI(setup);
        IInputSource source = person ? new HockeyGM.Match.Scripted.ScriptedPerson(ai, Side.Home, setup.Seed) : ai;
        var m = new Match(setup);
        var input = new TickInput();
        var t = new Fouls();
        int called = 0;
        var landed = new bool[m.Players.Count];
        var last = ActionKind.None;
        while (!m.IsOver)
        {
            input.Clear();
            source.Produce(m, input);
            var c = m.Phase == MatchPhase.Play && m.Puck.Carrier >= 0 && !m.Players[m.Puck.Carrier].IsGoalie ? m.Players[m.Puck.Carrier] : null;
            if (c != null && c.Action != ActionKind.None) last = c.Action;
            string? where = null;
            for (var i = 0; i < landed.Length; i++) landed[i] = m.Players[i].ActionLanded;
            var spots = c == null ? null : m.Players.Select(p => p.OnIce && p.Side != c.Side ? From(c, p.Position) : "").ToArray();
            if (c != null)
            {
                t.Add("carry");
                if (m.Players.Any(p => p.OnIce && !p.IsGoalie && p.Side != c.Side && Vec2.Distance(p.Position, c.Position) < 1.6 && spots![p.Index] == "behind")) t.Add("carry draped");
            }
            var phase = m.Phase;
            var hits = m.Players.Sum(p => p.Hits);
            m.Step(input);
            t.Add("hits", m.Players.Sum(p => p.Hits) - hits);
            for (; called < m.PenaltyEvents.Count; called++)
            {
                var e = m.PenaltyEvents[called];
                t.Add("P " + e.Infraction);
                if (person && m.Players[m.IndexOf(e.PlayerId)].Side == Side.Home) t.Add("Q " + e.Infraction);
                if (e.Infraction == "Delay of game") t.Add("delay off " + last);
            }
            if (m.Stoppage == StoppageReason.OutOfPlay && m.Phase == MatchPhase.Stoppage && phase == MatchPhase.Play) t.Add("over the glass");
            if (c == null) continue;
            if (c.Action != ActionKind.None && c.ActionPhase == ActionPhase.Release && c.ActionTicks == 0 && (c.Action == ActionKind.FlipDump || c.Action == ActionKind.Dump || c.Action == ActionKind.Chip)) t.Add("sent " + c.Action);
            foreach (var p in m.Players)
            {
                if (landed[p.Index] || !p.ActionLanded || !p.OnIce || p.Side == c.Side || p.Action != ActionKind.PokeCheck && p.Action != ActionKind.StickLift) continue;
                where = (p.Action == ActionKind.PokeCheck ? "poke " : "lift ") + spots![p.Index];
                t.Add(where);
                if (m.Puck.Carrier != c.Index) t.Add(where + " won");
            }
        }
        t.Add("pins", m.Pins);
        t.Add("pins broken", m.PinsBroken);
        t.Add("pin whistles", m.PinWhistles);
        t.Add("goals", m.GoalEvents.Count);
        foreach (var x in m.InjuryEvents) t.Add(person ? m.Players[m.IndexOf(x.PlayerId)].Side == Side.Home ? "hurt his" : "hurt theirs" : "hurt");
        return t;
    }

    public static void Print(Fouls[] all)
    {
        var t = new Fouls();
        foreach (var f in all) foreach (var x in f._sum) t.Add(x.Key, x.Value);
        double n = all.Length;
        double Of(string s) => t._sum.TryGetValue(s, out var v) ? v : 0;
        Console.WriteLine($"  called     {t._sum.Where(x => x.Key.StartsWith("P ")).Sum(x => x.Value) / n:0.0} a game, both teams: " + string.Join(", ", t._sum.Where(x => x.Key.StartsWith("P ")).OrderByDescending(x => x.Value).Select(x => $"{x.Key.Substring(2).ToLowerInvariant()} {x.Value / n:0.00}")));
        if (t._sum.Keys.Any(k => k.StartsWith("Q "))) Console.WriteLine("  his team   " + string.Join(", ", t._sum.Where(x => x.Key.StartsWith("Q ")).OrderByDescending(x => x.Value).Select(x => $"{x.Key.Substring(2).ToLowerInvariant()} {x.Value / n:0.00}")));
        Console.WriteLine($"  glass      over it {Of("over the glass") / n:0.00} a game; penalties for it: " + string.Join(", ", t._sum.Where(x => x.Key.StartsWith("delay off ")).Select(x => $"{x.Key.Substring(10)} {x.Value / n:0.000}")));
        foreach (var what in new[] { "poke", "lift" })
            Console.WriteLine($"  {what}s      " + string.Join("; ", new[] { "front", "side", "behind" }.Select(w => $"from {w} {Of($"{what} {w}") / n:0.0} a game, puck off him {Of($"{what} {w} won") / Math.Max(1, Of($"{what} {w}")):P0}")));
        Console.WriteLine($"  sent       " + string.Join(", ", t._sum.Where(x => x.Key.StartsWith("sent ")).Select(x => $"{x.Key.Substring(5)} {x.Value / n:0.0}")) + $" a game; pins {Of("pins") / n:0.0} a game, he got out of {Of("pins broken") / Math.Max(1, Of("pins")):P0}, whistled {Of("pin whistles") / Math.Max(1, Of("pins")):P0}");
        Console.WriteLine($"  behind him somebody within 1.6 m {Of("carry draped") / Math.Max(1, Of("carry")):P0} of the time; hits {Of("hits") / n:0.0}, goals {Of("goals") / n:0.00} a game; hurt {string.Join(", ", t._sum.Where(x => x.Key.StartsWith("hurt")).Select(x => $"{x.Key} {x.Value / n:0.00}"))}");
    }
}
