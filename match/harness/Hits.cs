using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;

/// <summary>What body contact does over whole games: how hard it is, who stays up, who doesn't, and why.</summary>
sealed class Hits
{
    private readonly List<(bool Check, KnockKind Kind, double Force, double Jolt, double Weight, bool Seen, bool Puck, bool Lost)> _knocks = new();
    private int _hits, _hitterDown, _trips, _nets, _walls, _wallsHard, _clashes, _caught, _tangles, _stumbles, _falls, _leaning;

    public static Hits Play(string json, uint k, double? contact = null)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        setup.Rules.Sliders.Contact = contact;
        var ai = new TeamAI(setup);
        var m = new Match(setup);
        var input = new TickInput();
        var h = new Hits();
        var seen = 0;
        var facing = new double[m.Players.Count];
        while (!m.IsOver && !m.InShootout)
        {
            input.Clear();
            ai.Produce(m, input);
            var carrier = m.Puck.Carrier;
            for (var i = 0; i < facing.Length; i++) facing[i] = m.Players[i].Facing;
            m.Step(input);
            var hits = new Dictionary<int, int>();
            for (; seen < m.Events.Count; seen++)
                if (m.Events[seen].Type == "hit") { hits[m.IndexOf(m.Events[seen].Other!)] = m.IndexOf(m.Events[seen].Player!); h._hits++; }
            if (m.Phase != MatchPhase.Play) continue;
            foreach (var p in m.Players)
            {
                if (p.OnIce && p.WallHit > Match.BoardsAt) { h._walls++; if (p.WallHit > 5) h._wallsHard++; }
                if (p.Knock.Kind == KnockKind.None || p.Knock.Ticks != 0 || !p.OnIce) continue;
                var by = hits.TryGetValue(p.Index, out var who) ? m.Players[who] : null;
                if (by == null && hits.ContainsValue(p.Index)) { if (p.DownTicks > 0) h._hitterDown++; continue; }
                var way = p.Knock.Push.Length > 1e-6 ? -p.Knock.Push.Normalized() : Vec2.FromAngle(p.Facing);
                h._knocks.Add((by != null, p.Knock.Kind, p.Knock.Force, p.Knock.Push.Length, by == null ? 0 : (by.Mass - p.Mass) / 0.4536,
                    Math.Abs(Skating.AngleBetween(Vec2.FromAngle(facing[p.Index]), way)) < (carrier == p.Index ? 1.25 : 1.85), carrier == p.Index, carrier == p.Index && m.Puck.Carrier != p.Index));
            }
        }
        (h._trips, h._nets) = (m.Trips, m.NetsOff);
        (h._clashes, h._caught, h._tangles, h._stumbles, h._falls, h._leaning) = (m.Clashes, m.Caught, m.Tangles, m.LimbStumbles, m.LimbFalls, m.Leaning);
        return h;
    }

    public static void Print(IReadOnlyList<Hits> games)
    {
        double n = games.Count;
        var all = games.SelectMany(g => g._knocks).ToList();
        Console.WriteLine($"{n} games. Per game, both teams: {games.Sum(g => g._hits) / n:0.0} hits; the hitter went down himself {games.Sum(g => g._hitterDown) / n:0.00} times");
        Console.WriteLine($"  into the boards {games.Sum(g => g._walls) / n:0.0} times, hard {games.Sum(g => g._wallsHard) / n:0.0}; over a man lying down {games.Sum(g => g._trips) / n:0.00}; nets off {games.Sum(g => g._nets) / n:0.00}");
        Console.WriteLine($"  sticks that clashed {games.Sum(g => g._clashes) / n:0.0}; legs onto a stick {games.Sum(g => g._caught) / n:0.0}; skates that touched {games.Sum(g => g._tangles) / n:0.0}; off balance from either {games.Sum(g => g._stumbles) / n:0.00}, down {games.Sum(g => g._falls) / n:0.00}; arms on a man {games.Sum(g => g._leaning) / n / 60:0} s");
        foreach (var check in new[] { true, false })
        {
            var some = all.Where(x => x.Check == check).ToList();
            Console.WriteLine(check ? "  a check" : "  two men meeting");
            foreach (var g in some.GroupBy(x => x.Kind).OrderBy(g => g.Key))
                Console.WriteLine($"    {g.Key,-8} {g.Count() / n,6:0.00} a game ({100.0 * g.Count() / some.Count:0}%), jolt {g.Average(x => x.Jolt):0.0} m/s, force {g.Average(x => x.Force):0.00}"
                    + (check ? $"; hitter {g.Average(x => x.Weight):+0;-0} lb, saw it {100.0 * g.Count(x => x.Seen) / g.Count():0}%, had the puck {100.0 * g.Count(x => x.Puck) / g.Count():0}% and lost it {100.0 * g.Count(x => x.Lost) / Math.Max(1, g.Count(x => x.Puck)):0}%" : ""));
        }
    }
}
