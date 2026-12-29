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
/// Does the AI take what's there (from the owner watching it play)? What a man with nobody in front of him does with it, which way
/// passes go and who gets them, how soon a side that has lost the puck turns round, and who goes for a loose one deep in the zone.
/// Five on five only.
/// </summary>
sealed class Chances
{
    private readonly Dictionary<string, double> _sum = new Dictionary<string, double>();
    private void Add(string what, double x = 1) => _sum[what] = (_sum.TryGetValue(what, out var v) ? v : 0) + x;

    /// <summary>Nobody between him and the net who could get in his way: nobody ahead of him and nearer the net's line than he can beat.</summary>
    public static bool Clear(Match m, PlayerState p, AttackFrame f)
    {
        var net = f.At(RinkGeometry.GoalLineX, 0);
        var mine = Vec2.Distance(p.Position, net);
        foreach (var q in m.Players)
        {
            if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0) continue;
            if (Vec2.Distance(q.Position + q.Velocity * 0.4, net) < mine + 0.5 - f.U(p.Velocity) * 0.4) return false;
        }
        return true;
    }

    private sealed class Run { public int Who, Since; public double Slowest = 99; }

    public static Chances Play(string json, uint k)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        var ai = new TeamAI(setup);
        var m = new Match(setup);
        var input = new TickInput();
        var h = new Chances();
        Run? run = null;
        var last = -1;
        (int From, int To, int Tick, double U, double To_, bool Ahead, double Odds, bool Space, bool Clear)? pass = null;
        (Side Lost, int Tick, double U, int[] Men, Vec2[] At)? turn = null;
        var turned = new HashSet<int>();
        (Side Side, int Tick)? dump = null;
        var seenDump = new[] { false, false };
        while (!m.IsOver)
        {
            input.Clear();
            ai.Produce(m, input);
            m.Step(input);
            h.Add("ticks");
            if (m.Phase != MatchPhase.Play || m.SkatersFor(Side.Home) != 5 || m.SkatersFor(Side.Away) != 5) { run = null; pass = null; turn = null; dump = null; last = -1; continue; }
            h.Add("play");
            var c = m.Puck.Carrier;
            var carrier = c >= 0 && !m.Players[c].IsGoalie ? m.Players[c] : null;

            // A man in the clear, from past our own blue line until he shoots it, gives it up or somebody gets back.
            if (carrier != null)
            {
                var f = new AttackFrame(m.AttackSign(carrier.Side));
                var u = f.U(carrier.Position);
                var clear = u > -RinkGeometry.BlueLineX && u < RinkGeometry.GoalLineX - 3 && Clear(m, carrier, f);
                if (run != null && run.Who != c) run = null;
                if (run == null && clear) { run = new Run { Who = c, Since = m.Tick }; }
                if (run != null)
                {
                    var s = carrier.Velocity.Length / carrier.Skating.TopSpeed;
                    if (m.Tick - run.Since > 30) run.Slowest = Math.Min(run.Slowest, u < RinkGeometry.GoalLineX - 8 ? s : 99);
                    if (m.Tick - run.Since == 60) { h.Add("clear 1 s"); if (s < 0.55) h.Add("clear 1 s slow"); }
                    if (!clear && m.Tick - run.Since < 20) run = null;
                }
                // Room: nobody within four metres and nobody in his way, outside the slot.
                if (u < RinkGeometry.GoalLineX - 10 && u > -RinkGeometry.BlueLineX && Decisions.Space(m, carrier.Side, carrier.Position) > 4 && !Decisions.Challenged(m, carrier, f))
                {
                    h.Add("room"); h.Add("room pace", f.U(carrier.Velocity) / carrier.Skating.TopSpeed);
                    if (f.U(carrier.Velocity) < 0.4 * carrier.Skating.TopSpeed) h.Add("room dawdling");
                }
            }
            if (carrier == null && last >= 0)
            {
                var p = m.Players[last];
                var f = new AttackFrame(m.AttackSign(p.Side));
                var gone = m.Puck.ReleasedBy == last && p.Action != ActionKind.None && p.ActionLanded;
                if (run != null && run.Who == last && m.Tick - run.Since >= 20)
                {
                    h.Add("clear");
                    if (gone && ActionSpec.Of(p.Action).IsShot) h.Add("clear shot");
                    else if (gone && ActionSpec.Of(p.Action).IsPass && ai.LastPass.From == last && ai.LastPass.To >= 0)
                    {
                        var back = f.U(m.Players[ai.LastPass.To].Position) - f.U(p.Position);
                        h.Add(back < -1.5 ? "clear back" : "clear pass");
                    }
                    else h.Add(gone ? "clear other" : "clear lost");
                    if (run.Slowest < 0.5) h.Add("clear pulled up");
                }
                run = null;
                if (gone && ActionSpec.Of(p.Action).IsPass && ai.LastPass.From == last && ai.LastPass.To >= 0 && m.Tick - ai.LastPass.Tick < 40)
                {
                    var to = m.Players[ai.LastPass.To];
                    var ahead = false;
                    foreach (var q in m.Players)
                        if (q.OnIce && !q.IsGoalie && q.Side == p.Side && q != p && f.U(q.Position) > f.U(p.Position) + 6 && Decisions.IsOpen(m, p, q)) ahead = true;
                    pass = (last, to.Index, m.Tick, f.U(p.Position), f.U(to.Position), ahead, ai.LastPassOdds, Decisions.Space(m, p.Side, p.Position) > 4, false);
                }
                else pass = null;
                // Stripped: it didn't leave on purpose.
                if (!gone) { turn = (p.Side, m.Tick, f.U(p.Position), null!, null!); turned.Clear(); }
            }
            if (carrier != null && last >= 0 && last != c && m.Players[last].Side != carrier.Side)
            {
                var f = new AttackFrame(m.AttackSign(m.Players[last].Side));
                turn = (m.Players[last].Side, m.Tick, f.U(m.Players[last].Position), null!, null!); turned.Clear();
                if (run != null && run.Who == last) { h.Add("clear"); h.Add("clear lost"); }
                run = null;
            }

            if (pass is { } a && c >= 0)
            {
                var from = m.Players[a.From];
                var zone = a.U < -RinkGeometry.BlueLineX ? "own" : a.U < RinkGeometry.BlueLineX ? "mid" : "att";
                var way = a.To_ < a.U - 3 ? "back" : a.To_ > a.U + 3 ? "up" : "across";
                var who = m.Players[c].Side != from.Side ? "theirs" : c == a.To ? "his" : "ours";
                h.Add($"pass {zone} {way}"); h.Add($"pass {zone} {way} {who}");
                h.Add("passes"); h.Add("passes " + who); h.Add("odds", a.Odds);
                if (who == "theirs" && m.Tick - a.Tick < 45) h.Add("picked off");
                if (way == "back") { h.Add("back"); if (a.Ahead) h.Add("back, open ahead"); if (a.Space) h.Add("back, with room"); }
                if (a.U > Match.ZoneEdge && a.To_ < Match.ZoneEdge + 0.5) h.Add("out of the zone");
                pass = null;
            }

            // Lost it: how long until each man is on his way back, or at the man who has it?
            if (turn is { } t)
            {
                var f = new AttackFrame(m.AttackSign(t.Lost));
                var n = m.Tick - t.Tick;
                if (c >= 0 && m.Players[c].Side == t.Lost || n > 150 || t.U < 0) turn = null;
                else if (n == 30 || n == 60 || n == 90)
                {
                    foreach (var q in m.Players)
                    {
                        if (!q.OnIce || q.IsGoalie || q.Side != t.Lost || q.DownTicks > 0 || q.Changing) continue;
                        var puck = m.Puck.Position.XY;
                        var near = Vec2.Distance(q.Position, puck) < 4;
                        h.Add($"lost {n}");
                        if (!near && f.U(q.Velocity) > 1.0) h.Add($"lost {n} still going up");
                        if (!near && f.U(q.Position) > f.U(puck) + 1) h.Add($"lost {n} behind the play");
                    }
                    if (c >= 0) { h.Add($"theirs {n}"); if (m.Players.Any(q => q.OnIce && q.Side == t.Lost && !q.IsGoalie && Vec2.Distance(q.Position, m.Players[c].Position) < 2.5)) h.Add($"theirs {n} pressed"); }
                }
            }

            // Loose deep in the zone: who's after it, and who wins it?
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                var i = (int)side;
                var f = new AttackFrame(m.AttackSign(side));
                var after = ai.AfterIt(m, side);
                if (after && !seenDump[i]) { h.Add("dumps"); dump = (side, m.Tick); }
                seenDump[i] = after;
                if (c < 0 && !m.Shot.Active && f.U(m.Puck.Position.XY) > RinkGeometry.BlueLineX + 2)
                {
                    var first = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side == side && q.DownTicks == 0).OrderBy(q => Vec2.Distance(q.Position, m.Puck.Position.XY)).FirstOrDefault();
                    if (first == null) continue;
                    h.Add("deep loose");
                    var way = (ai.Loose.AtFor(first.Index) - first.Position);
                    if (way.Length > 2) { h.Add("deep loose far"); h.Add("deep closing", Vec2.Dot(first.Velocity, way.Normalized()) / first.Skating.TopSpeed); if (Match.Hustling(first)) h.Add("deep hustle"); }
                }
            }
            if (dump is { } d && c >= 0) { if (m.Players[c].Side == d.Side) h.Add("dumps won"); dump = null; }
            last = c >= 0 && !m.Players[c].IsGoalie ? c : -1;
        }
        h.Add("shots", m.Players.Sum(p => p.ShotsOnGoal)); h.Add("goals", m.Home.Score + m.Away.Score); h.Add("offsides", m.Home.Offsides + m.Away.Offsides); h.Add("icings", m.Home.Icings + m.Away.Icings);
        return h;
    }

    public static void Print(IReadOnlyCollection<Chances> all)
    {
        var s = new Dictionary<string, double>();
        foreach (var h in all) foreach (var kv in h._sum) s[kv.Key] = (s.TryGetValue(kv.Key, out var v) ? v : 0) + kv.Value;
        double G(string k) => s.TryGetValue(k, out var v) ? v : 0;
        string Per(string k) => $"{G(k) / all.Count:0.0}";
        string Of(string k, string of) => $"{100 * G(k) / Math.Max(1, G(of)):0}%";
        Console.WriteLine($"{all.Count} games, both sides: goals {Per("goals")}, shots {Per("shots")}, offsides {Per("offsides")}, icings {Per("icings")}, five on five {100 * G("play") / G("ticks"):0}% of it");
        Console.WriteLine($"in the clear: {Per("clear")} a game; shot {Of("clear shot", "clear")}, passed back {Of("clear back", "clear")}, passed up or across {Of("clear pass", "clear")}, lost {Of("clear lost", "clear")}, other {Of("clear other", "clear")}; pulled up {Of("clear pulled up", "clear")}; slow after a second {Of("clear 1 s slow", "clear 1 s")}");
        Console.WriteLine($"with room: {G("room") / all.Count / CoreInfo.TickRate:0} s a game, going up ice at {Of("room pace", "room")} of top speed; dawdling {Of("room dawdling", "room")}");
        Console.WriteLine($"passes: {Per("passes")}; to his man {Of("passes his", "passes")} (he thought {Of("odds", "passes")}), to another of ours {Of("passes ours", "passes")}, theirs {Of("passes theirs", "passes")}; picked off at once {Of("picked off", "passes")} ({Per("picked off")})");
        foreach (var zone in new[] { "own", "mid", "att" })
            Console.WriteLine($"  {zone,-4}" + string.Join("; ", new[] { "back", "across", "up" }.Select(w => $"{w} {Per($"pass {zone} {w}")} ({Of($"pass {zone} {w} theirs", $"pass {zone} {w}")} theirs)")));
        Console.WriteLine($"  back with somebody open well up ice {Of("back, open ahead", "back")}, with room {Of("back, with room", "back")}; back out of the zone {Per("out of the zone")}");
        foreach (var n in new[] { 30, 60, 90 })
            Console.WriteLine($"lost in their half, {n / 60.0:0.0} s on: still going up {Of($"lost {n} still going up", $"lost {n}")}, behind the play {Of($"lost {n} behind the play", $"lost {n}")}, their carrier pressed {Of($"theirs {n} pressed", $"theirs {n}")}");
        Console.WriteLine($"loose deep: first man closing at {Of("deep closing", "deep loose far")} of top speed, all out {Of("deep hustle", "deep loose far")}; dump-ins {Per("dumps")}, won back {Of("dumps won", "dumps")}");
    }
}
