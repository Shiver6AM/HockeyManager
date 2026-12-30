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
/// Does the AI go for the net (from the owner watching it: "they just stop and make a stupid pass")? Every time a man with the puck has
/// a lane to the net or a good shot, five on five: what he did with it, and what he thought was better. Beside it, how the whole game
/// went: shots and where from, passes back, pucks lost, and how often it leaves nobody back.
/// </summary>
sealed class Attack
{
    private readonly Dictionary<string, double> _sum = new Dictionary<string, double>();
    private void Add(string what, double x = 1) => _sum[what] = (_sum.TryGetValue(what, out var v) ? v : 0) + x;

    /// <summary>A shot anybody watching would want him to take: near enough, not from the side, a way through, and nobody on his stick.</summary>
    public static bool GoodShot(Match m, PlayerState p, AttackFrame f)
    {
        var net = RinkGeometry.Net(f.Sign);
        var (dist, angle) = ShotQuality.Geometry(p.Position, net);
        return f.U(p.Position) < RinkGeometry.GoalLineX - 1 && dist < 13 && angle < 0.95 && Decisions.SkaterLane(m, p, net.GoalCentre) >= 0.6 && m.Hurried(p) < 0.75;
    }

    /// <summary>Ice to skate on all the way in front of the net, or the next ten metres of it: nobody in it, or near enough to get across.</summary>
    public static bool Lane(Match m, PlayerState p, AttackFrame f)
    {
        var u = f.U(p.Position);
        if (u < 0 || u > RinkGeometry.GoalLineX - 5) return false;
        var d = f.At(RinkGeometry.GoalLineX - 3.5, p.Position.Y * 0.25) - p.Position;
        var len = d.Length;
        if (len < 2) return false;
        var way = d / len;
        foreach (var q in m.Players)
        {
            if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0) continue;
            var at = q.Position + q.Velocity * 0.3 - p.Position;
            var along = Vec2.Dot(at, way);
            if (along > 0.3 && along < Math.Min(len, 10) && Math.Abs(at.X * way.Y - at.Y * way.X) < 1.5 + 0.2 * along) return false;
        }
        return true;
    }

    private sealed class Chance { public int Who, Since; public double From, Slowest = 99; public bool Shot; public string Last = ""; public List<string> Log = new List<string>(); }

    public static int Traces, Stood;
    private static readonly List<string> Told = new List<string>();

    public static MatchSetup Watched(string json, uint k, string? level)
    {
        // As a game is watched: nobody plays in it.
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        setup.ControlledSide = null;
        setup.People = null;
        if (level != null)
        {
            // Both sides at a level: as if there were a person on each.
            setup.Difficulty = level;
            setup.People = new List<Person> { new Person { Side = "home" }, new Person { Side = "away" } };
        }
        return setup;
    }

    public static Attack Play(string json, uint k, string? level)
    {
        var setup = Watched(json, k, level);
        var ai = new TeamAI(setup);
        var m = new Match(setup);
        var input = new TickInput();
        var h = new Attack();
        Chance? now = null;
        int last = -1, lastSide = -1, seen = 0, done = -1;
        var had = 0;
        var got = new string[m.Players.Count]; // how each man came by the puck
        var lastTurn = -999;
        var lastShot = new[] { -999, -999 };
        var tried = new int[m.Players.Count];
        (Side Side, int Tick)? rush = null;
        ai.Decided = (p, options, pick) =>
        {
            if (pick.To >= 0)
            {
                // Why it went back: nothing else was left to him, or he thought better of it than of keeping it.
                var fb = new AttackFrame(m.AttackSign(p.Side));
                if (f_(fb, m.Players[pick.To]) < f_(fb, p) - 3)
                {
                    var kept = options.Where(o => o.Label == "carry").Select(o => (double?)o.Value).FirstOrDefault();
                    var near = Decisions.Space(m, p.Side, p.Position);
                    var place = f_(fb, p) > Match.ZoneEdge ? "their zone" : "outside";
                    h.Add($"why {place}: " + (kept == null ? "made to" : pick.Value > kept ? "worth more" : "by chance"));
                    h.Add($"why {place}: man {(near < 1.8 ? "on him" : near < 3 ? "near" : "far off")}");
                    if (kept is double kv) h.Add($"why {place} by", pick.Value - kv);
                    h.Add($"why {place}: had it {(m.Puck.CarryTicks < 30 ? "under half a second" : m.Puck.CarryTicks < 75 ? "a second" : "longer")}");
                }
            }
            if (now == null || now.Who != p.Index) return;
            var shot = options.Where(o => o.Label == "shoot").Select(o => (double?)o.Value).FirstOrDefault();
            var carry = options.Where(o => o.Label == "carry").Select(o => (double?)o.Value).FirstOrDefault();
            var way = "";
            if (pick.To >= 0)
            {
                var f = new AttackFrame(m.AttackSign(p.Side));
                var by = f.U(m.Players[pick.To].Position) - f.U(p.Position);
                way = by > 3 ? " up" : by < -3 ? " back" : " across";
            }
            now.Last = pick.Label + way;
            if (now.Log.Count < 40) now.Log.Add($"      {(m.Tick - now.Since) / 60.0:0.00}s {pick.Label}{way} {pick.Value:0.000} (shoot {shot:0.000}, carry {carry:0.000}) at {p.Velocity.Length:0.0} m/s, {Vec2.Distance(p.Position, RinkGeometry.Net(m.AttackSign(p.Side)).GoalCentre):0.0} m out, lane {Decisions.SkaterLane(m, p, RinkGeometry.Net(m.AttackSign(p.Side)).GoalCentre):0.00}");
            var key = now.Shot ? "S" : "L";
            h.Add(key + " choices"); h.Add(key + " chose " + pick.Label + way);
            if (shot is double s && pick.Label != "shoot") { h.Add(key + " short"); h.Add(key + " short by", pick.Value - s); }
            if (carry is double c && pick.Label != "carry") { h.Add(key + " cshort"); h.Add(key + " cshort by", pick.Value - c); }
        };
        static double f_(AttackFrame f, PlayerState p) => f.U(p.Position);
        void End(string how)
        {
            var n = now!;
            now = null;
            var p = m.Players[n.Who];
            var nearer = n.From - Vec2.Distance(p.Position, RinkGeometry.Net(m.AttackSign(p.Side)).GoalCentre);
            var key = n.Shot ? "S" : "L";
            h.Add(key); h.Add($"{key} {how}");
            if (nearer >= 4) h.Add(key + " drove first");
            if (n.Slowest < 1.5) h.Add(key + " stopped");
            if (nearer >= 4 || how == "shot") h.Add(key + " went");
            lock (Told)
                if (Told.Count < Traces && (k + m.Tick) % 3 == 0) Told.Add($"  game {k}, period {m.Period} {m.PeriodTicks / 60}s, {p.Setup.Pos} {(n.Shot ? "had a shot" : "had a lane")} from {n.From:0.0} m: {how}, {nearer:0.0} m nearer, slowest {n.Slowest:0.0} m/s, after {(m.Tick - n.Since) / 60.0:0.0}s\n{string.Join("\n", n.Log.TakeLast(9))}");
        }
        while (!m.IsOver)
        {
            input.Clear();
            ai.Produce(m, input);
            m.Step(input);
            h.Add("ticks");
            var even0 = m.SkatersFor(Side.Home) == 5 && m.SkatersFor(Side.Away) == 5;
            foreach (var q in m.Players)
                if (q.Attempts > tried[q.Index])
                {
                    tried[q.Index] = q.Attempts;
                    if (m.InShootout) continue;
                    var (dist, _) = ShotQuality.Geometry(m.Shot.From, RinkGeometry.Net(m.AttackSign(q.Side)));
                    h.Add("from " + (dist < 6 ? "0-6" : dist < 10 ? "6-10" : dist < 15 ? "10-15" : "15+"));
                    if (q.Action == ActionKind.OneTimer) h.Add("one-timers");
                    // What it was like when he let it go.
                    var side = (int)q.Side;
                    h.Add("shot " + (m.Tick - lastShot[side] < 120 ? "again" : "first"));
                    lastShot[side] = m.Tick;
                    h.Add("shot with " + (Decisions.SkaterLane(m, q, RinkGeometry.Net(m.AttackSign(q.Side)).GoalCentre) is var way && way > 0.85 ? "a clear way" : way > 0.6 ? "most of one" : "bodies in it"));
                    h.Add("shot " + (m.Hurried(q) > 0.75 ? "covered" : m.Hurried(q) > 0.3 ? "hurried" : "with time"));
                    var fs = new AttackFrame(m.AttackSign(q.Side));
                    var home = m.Players.Count(x => x.OnIce && !x.IsGoalie && x.Side != q.Side && Vec2.Distance(x.Position, fs.TheirNet) < dist);
                    h.Add($"shot got it by {got[q.Index]}");
                    h.Add($"shot men goal side {Math.Min(home, 4)}");
                    var them = q.Side == Side.Home ? Side.Away : Side.Home;
                    if (even0 && dist < 10 && way > 0.85 && m.Hurried(q) < 0.4)
                    {
                        h.Add("loose looks " + ai.Brain(them).Situation + (home == 0 ? " nobody home" : ""));
                        lock (Told) if (Stood > 0 && (k * 7 + m.Tick) % 5 == 0) { Stood--; Told.Add($"  LOOK game {k} #{m.Tick} {q.Setup.Pos} at {fs.U(q.Position):0},{q.Position.Y:0} v {fs.U(q.Velocity):0},{q.Velocity.Y:0} ({got[q.Index]}) {ai.Brain(them).Situation}{(m.Tick - lastTurn < 240 ? $", won {(m.Tick - lastTurn) / 60.0:0.0}s ago" : "")}: " + string.Join("; ", m.Players.Where(x => x.OnIce && x.Side == them).Select(x => x.IsGoalie ? $"G {fs.U(x.Position):0.0},{x.Position.Y:0.0}" : $"{ai.RoleOf(x.Index, them)}{(ai.Brain(them).LaneMan == x.Index ? "*" : "")}{(ai.Brain(them).MarkOf(x.Index) >= 0 ? "(" + (ai.Brain(them).MarkOf(x.Index) == q.Index ? "HIM" : "man") + ")" : "")}{(x.DownTicks > 0 ? " down" : "")}{(x.Changing ? " off" : "")} {fs.U(x.Position):0},{x.Position.Y:0} v {fs.U(x.Velocity):0},{x.Velocity.Y:0}"))); }
                    }
                    if (m.Shot.OnNet) h.Add("shot on net " + (dist < 6 ? "0-6" : dist < 10 ? "6-10" : "10+"));
                }
            var even = m.Phase == MatchPhase.Play && m.SkatersFor(Side.Home) == 5 && m.SkatersFor(Side.Away) == 5;
            if (m.Phase != MatchPhase.Play) { now = null; last = -1; lastSide = -1; continue; }
            var c = m.Puck.Carrier;
            var carrier = c >= 0 && !m.Players[c].IsGoalie ? m.Players[c] : null;
            // Every pass, by which way it goes.
            if (last >= 0 && c < 0)
            {
                var p = m.Players[last];
                var f = new AttackFrame(m.AttackSign(p.Side));
                var gone = m.Puck.ReleasedBy == last && p.Action != ActionKind.None && p.ActionLanded;
                var spec = p.Action != ActionKind.None ? ActionSpec.Of(p.Action) : null;
                var how = "lost it";
                if (gone && spec!.IsShot) how = "shot";
                else if (gone && spec!.IsPass && ai.LastPass.From == last && ai.LastPass.To >= 0)
                {
                    var by = f.U(m.Players[ai.LastPass.To].Position) - f.U(p.Position);
                    how = by > 3 ? "passed up" : by < -3 ? "passed back" : "passed across";
                    var zone = f.U(p.Position) > Match.ZoneEdge ? "their zone" : f.U(p.Position) > -Match.ZoneEdge ? "neutral" : "own zone";
                    h.Add("passes"); h.Add(how); h.Add($"{zone} {how}");
                }
                else if (gone) how = "dumped it";
                if (now != null && now.Who == last) End(how);
                done = -1;
            }
            else if (last >= 0 && c != last) { if (now != null && now.Who == last) End("lost it"); done = -1; }
            if (carrier != null)
            {
                var f = new AttackFrame(m.AttackSign(carrier.Side));
                var u = f.U(carrier.Position);
                if (c != last)
                    got[c] = (m.Puck.CarryTicks > 3 && got[c] != null ? got[c].Replace(", carried in", "") : ai.LastPass.To == c && m.Tick - ai.LastPass.Tick < 150 ? "a pass" : lastSide == (int)carrier.Side ? "a loose one kept" : lastSide >= 0 ? "taking it" : "the draw") + (u < Match.ZoneEdge ? " outside" : u < RinkGeometry.GoalLineX - 11 ? " up high" : " down low");
                if (u > Match.ZoneEdge) { h.Add("zone"); if (carrier.Velocity.Length < 1.5) h.Add("zone still"); if (f.U(carrier.Velocity) < -1 && u < RinkGeometry.GoalLineX - 1) h.Add("zone back"); }
                // It has changed hands.
                if (lastSide >= 0 && lastSide != (int)carrier.Side)
                {
                    h.Add("changed hands");
                    lastTurn = m.Tick;
                    if (had > 30) h.Add("given up");
                    // A rush the other way: how many of theirs are ahead of the puck, against ours on the way up, two seconds on.
                    rush = (carrier.Side, m.Tick);
                }
                had = lastSide == (int)carrier.Side ? had + 1 : 0;
                lastSide = (int)carrier.Side;
                if (even)
                {
                    var (shot, lane) = (GoodShot(m, carrier, f), Lane(m, carrier, f));
                    seen = shot || lane ? seen + 1 : 0;
                    if (now == null && seen >= 8 && done != c)
                        now = new Chance { Who = c, Since = m.Tick, Shot = shot, From = Vec2.Distance(carrier.Position, f.TheirNet) };
                    if (now != null && now.Who == c)
                    {
                        if (shot && !now.Shot) { now.Shot = true; }
                        now.Slowest = Math.Min(now.Slowest, carrier.Velocity.Length);
                        if (carrier.Action == ActionKind.None)
                        {
                            h.Add("chance ticks");
                            if (Vec2.Dot((ai.TargetOf(c) - carrier.Position).Normalized(), (f.At(RinkGeometry.GoalLineX - 2, 0) - carrier.Position).Normalized()) > 0.8) h.Add("at the net");
                        }
                        if (m.Tick - now.Since > 150) { done = c; End("kept it"); }
                    }
                }
                else now = null;
            }
            if (rush is { } r && carrier != null && m.Tick > r.Tick)
            {
                var f = new AttackFrame(m.AttackSign(r.Side));
                var u = f.U(carrier.Position);
                if (carrier.Side != r.Side || m.Tick - r.Tick > 480) rush = null;
                else if (u > Match.ZoneEdge)
                {
                    int back = 0, up = 0;
                    foreach (var q in m.Players)
                    {
                        if (!q.OnIce || q.IsGoalie) continue;
                        if (q.Side != r.Side && f.U(q.Position) > u - 0.5) back++;
                        if (q.Side == r.Side && f.U(q.Position) > u - 6) up++;
                    }
                    if (up > back) h.Add("odd-man rushes");
                    if (back == 0) h.Add("nobody back");
                    rush = null;
                }
            }
            // Men at the net while it's in the zone.
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                var f = new AttackFrame(m.AttackSign(side));
                if (carrier == null || carrier.Side != side || !even || f.U(carrier.Position) < Match.ZoneEdge + 3) continue;
                h.Add("set"); h.Add("at net", m.Players.Count(q => q.OnIce && !q.IsGoalie && q.Side == side && q != carrier && Vec2.Distance(q.Position, f.TheirNet) < 6.5 && f.U(q.Position) < RinkGeometry.GoalLineX));
            }
            last = carrier != null ? c : -1;
        }
        foreach (var kv in ai.Picks) h.Add("pick " + kv.Key, kv.Value);
        h.Add("shots", m.Players.Sum(p => p.ShotsOnGoal)); h.Add("attempts", m.Home.ShotAttempts + m.Away.ShotAttempts); h.Add("goals", m.Home.Score + m.Away.Score);
        h.Add("goals squared", (m.Home.Score + m.Away.Score) * (double)(m.Home.Score + m.Away.Score));
        h.Add("offsides", m.Home.Offsides + m.Away.Offsides); h.Add("icings", m.Home.Icings + m.Away.Icings);
        return h;
    }

    public static void Print(IReadOnlyCollection<Attack> all)
    {
        var s = new Dictionary<string, double>();
        foreach (var h in all) foreach (var kv in h._sum) s[kv.Key] = (s.TryGetValue(kv.Key, out var v) ? v : 0) + kv.Value;
        double G(string k) => s.TryGetValue(k, out var v) ? v : 0;
        string Per(string k) => $"{G(k) / all.Count:0.0}";
        string Of(string k, string of) => $"{100 * G(k) / Math.Max(1, G(of)):0}%";
        var mean = G("goals") / all.Count;
        Console.WriteLine($"{all.Count} games, both sides: goals {mean:0.00} (give or take {Math.Sqrt((G("goals squared") / all.Count - mean * mean) / all.Count):0.00}), shots {Per("shots")}, attempts {Per("attempts")}, goals a shot {Of("goals", "shots")}, offsides {Per("offsides")}, icings {Per("icings")}");
        Console.WriteLine($"  attempts from (m): " + string.Join(", ", new[] { "0-6", "6-10", "10-15", "15+" }.Select(d => $"{d}: {Per("from " + d)}")) + $"; one-timers {Per("one-timers")}");
        Console.WriteLine("  each " + string.Join(", ", s.Keys.Where(k => k.StartsWith("shot ")).OrderBy(k => k).Select(k => $"{k.Substring(5)} {Per(k)}")));
        foreach (var (key, name) in new[] { ("S", "a good shot"), ("L", "a lane and no shot yet") })
        {
            Console.WriteLine($"{name}: {Per(key)} a game; went for it {Of(key + " went", key)}; shot {Of(key + " shot", key)}, passed up {Of(key + " passed up", key)}, across {Of(key + " passed across", key)}, back {Of(key + " passed back", key)}, dumped {Of(key + " dumped it", key)}, lost {Of(key + " lost it", key)}, still had it 2.5 s on {Of(key + " kept it", key)}; got 4 m nearer {Of(key + " drove first", key)}, came to a stop {Of(key + " stopped", key)}");
            Console.WriteLine("  chose: " + string.Join(", ", s.Keys.Where(k => k.StartsWith(key + " chose ")).OrderByDescending(G).Select(k => $"{k.Substring(8)} {Of(k, key + " choices")}")) + $"; the shot was short by {G(key + " short by") / Math.Max(1, G(key + " short")):0.000}, carrying it by {G(key + " cshort by") / Math.Max(1, G(key + " cshort")):0.000}");
        }
        Console.WriteLine($"with a chance, heading at the net {Of("at the net", "chance ticks")} of the time");
        Console.WriteLine($"with the puck in their zone: {G("zone") / all.Count / 60:0} s a game, standing {Of("zone still", "zone")}, going back out {Of("zone back", "zone")}; {G("at net") / Math.Max(1, G("set")):0.00} others at the net");
        Console.WriteLine($"passes {Per("passes")}: up {Of("passed up", "passes")}, across {Of("passed across", "passes")}, back {Of("passed back", "passes")} ({Per("passed back")}); " + string.Join("; ", new[] { "own zone", "neutral", "their zone" }.Select(z => $"{z} back {Per(z + " passed back")}, up {Per(z + " passed up")}, across {Per(z + " passed across")}")));
        Console.WriteLine("  back because: " + string.Join(", ", s.Keys.Where(k => k.StartsWith("why ") && k.Contains(": ")).OrderBy(k => k).Select(k => $"{k.Substring(4)} {Per(k)}")));
        Console.WriteLine($"changed hands {Per("changed hands")}; odd-man rushes after that {Per("odd-man rushes")}, with nobody back {Per("nobody back")}");
        Console.WriteLine("  picks: " + string.Join(", ", s.Keys.Where(k => k.StartsWith("pick ")).OrderByDescending(G).Select(k => $"{k.Substring(5)} {Per(k)}")));
        foreach (var t in Told) Console.WriteLine(t);
    }
}
