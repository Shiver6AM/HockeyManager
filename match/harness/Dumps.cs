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

/// <summary>
/// Pucks dumped in, and goalies who leave their net for one: who gets there first, how hard the side that dumped it goes
/// after it, what the goalie went out for, and whether it cost him.
/// </summary>
sealed class Dumps
{
    private readonly Dictionary<string, double> _sum = new Dictionary<string, double>();
    private readonly List<string> _costly = new List<string>();
    private void Add(string what, double x = 1) => _sum[what] = (_sum.TryGetValue(what, out var v) ? v : 0) + x;
    private double this[string what] => _sum.TryGetValue(what, out var v) ? v : 0;

    public static Dumps Play(string json, uint k, bool person = false)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        var ai = new TeamAI(setup);
        IInputSource source = person ? new HockeyGM.Match.Scripted.ScriptedPerson(ai, Side.Home, setup.Seed) : ai;
        var m = new Match(setup);
        var input = new TickInput();
        var d = new Dumps();
        int dumper = -1, since = 0, goals = 0;
        var chased = false;
        int side6 = -1, since6 = 0;
        var trip = new int[2];
        var after = new int[2];
        var front = new bool[2];
        var how = new string[2];
        int[] strayed = new int[2], held = new int[2];
        var told = new bool[2];
        while (!m.IsOver)
        {
            input.Clear();
            source.Produce(m, input);
            m.Step(input);
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                var g = m.Players[m.Team(side).Goalie];
                var i = (int)side;
                var home = RinkGeometry.Net(-m.AttackSign(side)).GoalCentre;
                if (m.Phase == MatchPhase.Play)
                {
                    if (g.OnIce && Vec2.Distance(g.Position, home) > 4) strayed[i]++;
                    else strayed[i] = 0;
                    if (m.Puck.Carrier == g.Index) (held[i], told[i]) = (m.Tick, m.Steered(g));
                }
                if (m.GoalEvents.Count > goals && m.GoalEvents[m.GoalEvents.Count - 1].TeamId != m.Team(side).Setup.Id && g.OnIce && Vec2.Distance(g.Position, home) > 4)
                {
                    d.Add("empty");
                    d._costly.Add($"game {k}, {m.Tick / 60.0:0} s, {side}: goal with him {Vec2.Distance(g.Position, home):0.0} m from his net, away {strayed[i] / 60.0:0.0} s; he had the puck {(held[i] > 0 ? $"{(m.Tick - held[i]) / 60.0:0.0} s before" : "never")}{(told[i] ? ", a person steering him" : "")}, down {g.DownTicks}");
                }
                if (after[i] > 0) after[i]--;
                if ((after[i] > 0 || trip[i] > 0) && m.GoalEvents.Count > goals && m.GoalEvents[m.GoalEvents.Count - 1].TeamId != m.Team(side).Setup.Id)
                {
                    d.Add(trip[i] > 0 ? "cost out" : "cost");
                    var from = RinkGeometry.Net(-m.AttackSign(side)).GoalCentre;
                    d._costly.Add($"game {k}, {m.Tick / 60.0:0} s: {(trip[i] > 0 ? $"still out after {trip[i] / 60.0:0.0} s" : $"back {(300 - after[i]) / 60.0:0.0} s")}, {Vec2.Distance(g.Position, from):0.0} m from his net; {how[i]}");
                    after[i] = 0;
                }
                if (m.Phase != MatchPhase.Play || !g.OnIce) { if (trip[i] > 0) d.Add("trip whistle"); trip[i] = 0; continue; }
                var net = RinkGeometry.Net(-m.AttackSign(side));
                var u = Vec2.Dot(m.Puck.Position.XY - net.GoalCentre, net.Facing);
                if (g.GoalieOut && trip[i] == 0)
                {
                    d.Add("trips");
                    d.Add(u < 0 ? "trip puck behind" : u < 8 ? "trip puck close" : "trip puck far");
                    if (m.Puck.LastTouch >= 0 && m.Players[m.Puck.LastTouch].Side == side) d.Add("trip ours");
                    front[i] = u > 0;
                    how[i] = $"went for one {u:0.0} m out, {Math.Abs(m.Puck.Position.Y - net.GoalCentre.Y):0.0} m across";
                }
                if (!g.GoalieOut) { if (trip[i] > 0) { d.Add(trip[i] < 0 ? "" : "trip back"); after[i] = 300; } trip[i] = 0; continue; }
                trip[i]++;
                if (front[i] && u > 0 && u < 6 && Math.Abs(m.Puck.Position.Y) < 1.5) { front[i] = false; d.Add("trip across the front"); }
                if (m.Puck.Carrier == g.Index && m.Puck.CarryTicks == 1) { d.Add("trip got it"); how[i] += $", got it {u:0.0} m out"; d.Add(u < 0 ? "got behind" : "got in front"); }
                if (m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side != side && m.Puck.CarryTicks == 1) d.Add("trip beaten");
            }
            goals = m.GoalEvents.Count;
            if (m.Phase != MatchPhase.Play) { if (dumper >= 0) d.Add("whistle"); dumper = -1; continue; }
            if (side6 >= 0)
            {
                var f6 = new AttackFrame(m.AttackSign((Side)side6));
                if (m.Puck.Carrier >= 0 && (int)m.Players[m.Puck.Carrier].Side == side6 && m.Puck.CarryTicks > 20 && f6.U(m.Puck.Position.XY) > RinkGeometry.BlueLineX) { d.Add("back"); side6 = -1; }
                else if (++since6 > 480) side6 = -1;
            }
            if (dumper >= 0)
            {
                var by = m.Players[dumper];
                var f = new AttackFrame(m.AttackSign(by.Side));
                since++;
                var mates = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == by.Side).ToList();
                if (mates.Any(p => ai.IsChasing(p.Index) && Match.Hustling(p))) chased = true;
                if (since == 90)
                {
                    d.Add("at 1.5"); d.Add("in at 1.5", mates.Count(p => f.U(p.Position) > RinkGeometry.BlueLineX));
                    d.Add("off at 1.5", mates.Count(p => p.Changing));
                    d.Add("near at 1.5", mates.Min(p => Vec2.Distance(p.Position, m.Puck.Position.XY)));
                }
                if (m.Puck.Carrier >= 0 && m.Puck.Carrier != dumper || since > 20 && m.Puck.Carrier == dumper)
                {
                    var c = m.Players[m.Puck.Carrier];
                    d.Add("reached"); d.Add("reached in", since / 60.0);
                    d.Add(c.Side == by.Side ? "won" : c.IsGoalie ? "goalie" : "lost");
                    if (c.Side != by.Side) d.Add("gap", mates.Min(p => Vec2.Distance(p.Position, c.Position)));
                    if (chased) d.Add("chased");
                    dumper = -1;
                }
                else if (since > 600) dumper = -1;
            }
            foreach (var p in m.Players)
            {
                if (!p.OnIce || p.IsGoalie || p.Action != ActionKind.Dump || p.ActionPhase != ActionPhase.Release || p.ActionTicks != 0) continue;
                var f = new AttackFrame(m.AttackSign(p.Side));
                if (f.U(p.Position) < 0 || m.SkatersFor(p.Side) < m.SkatersFor(p.Side == Side.Home ? Side.Away : Side.Home)) continue;
                (dumper, since, chased) = (p.Index, 0, false);
                d.Add("dumps");
                (side6, since6) = ((int)p.Side, 0);
            }
        }
        d.Add("goals", m.GoalEvents.Count);
        return d;
    }

    public static void Print(Dumps[] all)
    {
        var t = new Dumps();
        foreach (var d in all) foreach (var x in d._sum) t.Add(x.Key, x.Value);
        double n = all.Length;
        double Per(string a, string b) => t[a] / Math.Max(1, t[b]);
        Console.WriteLine($"  dump-ins   {t["dumps"] / n:0.0} a game; first to it: the side that dumped it {Per("won", "reached"):P0}, their skaters {Per("lost", "reached"):P0}, their goalie {Per("goalie", "reached"):P0}, after {Per("reached in", "reached"):0.0} s; they have it in the zone within 8 s {Per("back", "dumps"):P0}");
        Console.WriteLine($"             a second and a half later {Per("in at 1.5", "at 1.5"):0.0} men are in the zone and {Per("off at 1.5", "at 1.5"):0.0} going off, the nearest {Per("near at 1.5", "at 1.5"):0.0} m from it; somebody went after it all out {Per("chased", "reached"):P0}; when they lost it their nearest man was {t["gap"] / Math.Max(1, t["lost"] + t["goalie"]):0.0} m off");
        Console.WriteLine($"  goalies    out {t["trips"] / n:0.0} times a game: puck behind the net {Per("trip puck behind", "trips"):P0}, close in front {Per("trip puck close", "trips"):P0}, further out {Per("trip puck far", "trips"):P0}; off his own side {Per("trip ours", "trips"):P0}");
        Console.WriteLine($"             it came across his front while he was out {Per("trip across the front", "trips"):P0}; he got it {Per("trip got it", "trips"):P0} ({t["got behind"] / n:0.0} a game behind, {t["got in front"] / n:0.0} in front), one of theirs did {Per("trip beaten", "trips"):P0}; goals against within 5 s of a trip {t["cost"] / n:0.00} a game");
        Console.WriteLine($"             goals against while he's still out {t["cost out"] / n:0.00} a game, more than 4 m from his net for any reason {t["empty"] / n:0.00}");
        foreach (var x in all.SelectMany(d => d._costly)) Console.WriteLine("               " + x);
        Console.WriteLine($"  goals      {t["goals"] / n:0.00} a game");
    }
}
