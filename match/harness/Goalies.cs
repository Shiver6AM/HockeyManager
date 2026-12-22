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

/// <summary>What goalies do over whole games: which gear stops shots, what comes off it and how hard, how plays end up in their hands, and the stances and moves they use.</summary>
sealed class Goalies
{
    public readonly Dictionary<string, double> Sum = new Dictionary<string, double>();
    private void Add(string what, double x = 1) => Sum[what] = (Sum.TryGetValue(what, out var v) ? v : 0) + x;
    private double this[string what] => Sum.TryGetValue(what, out var v) ? v : 0;

    /// <summary>Set to collect the last moments of goals that went in off the goalie (one game at a time).</summary>
    public static List<string>? Trace;

    public static Goalies Play(string json, uint k)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        var ai = new TeamAI(setup);
        var m = new Match(setup);
        var input = new TickInput();
        var h = new Goalies();
        int seen = 0, save = -1;
        var kind = SaveKind.None;
        var stance = new GoalieStance[2];
        var trail = new List<string>();
        while (!m.IsOver)
        {
            input.Clear();
            ai.Produce(m, input);
            m.Step(input);
            if (Trace != null)
            {
                var g = m.Players[(m.Puck.Position.X * m.AttackSign(Side.Home) > 0 ? m.Away : m.Home).Goalie];
                var at = GoalieGear.In(g, m.Puck.Position);
                trail.Add($"    {(m.Shot.Active ? m.Shot.Beats ? "beats" : "shot" : m.Puck.Carrier >= 0 ? "held" : "loose"),-6}{m.LastPuckContact} last {(m.Puck.LastTouch == g.Index ? "G" : "-")} puck {at.X:0.00} {at.Y:0.00} {at.Z:0.00} line {RinkGeometry.GoalLineX - Math.Abs(m.Puck.Position.X):0.00} v {m.Puck.Velocity.XY.Length:0.0} | {g.Keeper.Stance} {g.Keeper.Down:0.0} {g.Keeper.Move} at {RinkGeometry.GoalLineX - Math.Abs(g.Position.X):0.00} {g.Position.Y:0.00}");
                if (trail.Count > 24) trail.RemoveAt(0);
            }
            if (m.InShootout) break;
            var now = m.Tick;
            for (; seen < m.Events.Count; seen++)
            {
                var e = m.Events[seen];
                if (e.Type == "shot")
                {
                    if (save >= 0 && now - save < 90) h.Add("second shots");
                    (save, kind) = (now, m.Shot.Save);
                    h.Add("saves"); h.Add("save " + kind);
                    h.Add("in " + kind, m.Shot.Speed);
                }
                if (e.Type == "goal" && e.Strength != "EN")
                {
                    h.Add("goals");
                    if (e.Rebound == true) h.Add("goals on a rebound");
                    if (save >= 0 && now - save < 40 && e.Rebound != true) { h.Add("goals off the goalie"); Trace?.Add($"  {kind} save {now - save} ticks before\n" + string.Join("\n", trail.Skip(Math.Max(0, trail.Count - (now - save) - 3)))); }
                }
            }
            if (save >= 0 && now - save == 6)
            {
                h.Add("out " + kind, m.Puck.Carrier >= 0 ? 0 : m.Puck.Velocity.Length);
                if (m.Puck.Carrier < 0) { h.Add("loose " + kind); h.Add("speed " + kind, m.Puck.Velocity.Length); }
            }
            foreach (var side in new[] { m.Home, m.Away })
            {
                var g = m.Players[side.Goalie];
                if (!g.OnIce || m.Phase != MatchPhase.Play) continue;
                h.Add("ticks"); h.Add("stance " + g.Keeper.Stance); h.Add("move " + g.Keeper.Move);
                if (g.Keeper.Stance != stance[(int)g.Side]) { stance[(int)g.Side] = g.Keeper.Stance; h.Add("into " + g.Keeper.Stance); }
                h.Sum["top speed"] = Math.Max(h["top speed"], g.GoalieOut ? 0 : g.Velocity.Length);
                if (m.Puck.Carrier == g.Index && m.Puck.CarryTicks == 1) h.Add("holds " + g.Keeper.Hold);
            }
        }
        return h;
    }

    public static void Print(IReadOnlyList<Goalies> all)
    {
        var n = all.Count;
        var t = new Goalies();
        foreach (var g in all) foreach (var (k, v) in g.Sum) if (k == "top speed") t.Sum[k] = Math.Max(t[k], v); else t.Add(k, v);
        Console.WriteLine($"{n} games. Per game, both goalies: {t["saves"] / n:0.0} saves, {t["goals"] / n:0.00} goals ({t["goals on a rebound"] / n:0.00} on rebounds, {t["goals off the goalie"] / n:0.00} in off him), {t["second shots"] / n:0.0} second shots within 1.5 s");
        foreach (var k in Enum.GetNames(typeof(SaveKind)).Where(k => t["save " + k] > 0))
            Console.WriteLine($"  {k,-10} {t["save " + k] / t["saves"],5:P0} of saves, shot at {t["in " + k] / t["save " + k]:0.0} m/s; {t["loose " + k] / t["save " + k]:P0} came loose, at {t["speed " + k] / Math.Max(1, t["loose " + k]):0.0} m/s");
        Console.WriteLine("  has it: " + string.Join(", ", t.Sum.Keys.Where(k => k.StartsWith("holds ")).OrderBy(k => k).Select(k => $"{k.Substring(6)} {t[k] / n:0.0}")));
        Console.WriteLine("  stance: " + string.Join(", ", t.Sum.Keys.Where(k => k.StartsWith("stance ")).OrderBy(k => k).Select(k => $"{k.Substring(7)} {t[k] / t["ticks"]:P1} ({t["into " + k.Substring(7)] / n:0} times)")));
        Console.WriteLine("  edges: " + string.Join(", ", t.Sum.Keys.Where(k => k.StartsWith("move ")).OrderBy(k => k).Select(k => $"{k.Substring(5)} {t[k] / t["ticks"]:P1}")) + $"; top speed {t["top speed"]:0.0} m/s");
    }
}
