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
/// Five on five only, but for the man alone in the slot on a power play.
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
        (int From, int To, int Tick, double U, double To_, bool Ahead, double Odds, bool Space, Vec2 Was, Vec2 WasTo, ActionKind Kind, double Near, double NearTo, int Held, double Block)? pass = null;
        (Side Lost, int Tick, double U, int[] Men, Vec2[] At)? turn = null;
        var turned = new HashSet<int>();
        int carried = 0, stood = 0;
        (Side Side, int From, int Tick)? exit = null;
        (Side Side, int Tick)? dump = null;
        var seenDump = new[] { false, false };
        while (!m.IsOver)
        {
            input.Clear();
            ai.Produce(m, input);
            m.Step(input);
            h.Add("ticks");
            h.PowerPlay(m, ai);
            if (Causes) foreach (var q in m.Players) if (q.OnIce && q.Action != ActionKind.None && ActionSpec.Of(q.Action).IsShot && q.ActionTicks == 1) h.Add($"shot {q.Action} {(q.Setup.Pos == "D" ? "D" : "F")} {ai.LastPick[q.Index]}");
            h.Stretch(m, ai);
            if (Causes) h.Offsides(m, ai);
            if (m.Phase != MatchPhase.Play || m.SkatersFor(Side.Home) != 5 || m.SkatersFor(Side.Away) != 5) { run = null; pass = null; turn = null; dump = null; last = -1; exit = null; continue; }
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
                    var where = u < 0 ? "ours" : u < Match.ZoneEdge ? "theirs" : "zone";
                    h.Add("room " + where);
                    if (f.U(carrier.Velocity) < 0.4 * carrier.Skating.TopSpeed) { h.Add("room dawdling"); h.Add("room dawdling " + where); if (Causes) h.Add($"cause dawdle {where} {carrier.Setup.Pos[0] == 'D'} {(m.Puck.CarryTicks < 45 ? "early" : "late")} {(f.U(carrier.Intent.Move) > 0.4 ? "going" : f.U(carrier.Intent.Move) > -0.2 ? "across" : "back")} {(carrier.Action != ActionKind.None ? "acting" : "")}"); }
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
                    if (f.U(p.Position) > Match.ZoneEdge) exit = (p.Side, last, m.Tick);
                    pass = (last, to.Index, m.Tick, f.U(p.Position), f.U(to.Position), ahead, ai.LastPassOdds, Decisions.Space(m, p.Side, p.Position) > 4, p.Position, to.Position, p.Action,
                        Decisions.Space(m, p.Side, p.Position), Decisions.Space(m, p.Side, to.Position), carried, InTheLane(m, p, to));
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
                if (Causes)
                {
                    var far = Vec2.Distance(a.Was, a.WasTo);
                    foreach (var key in new[] { $"kind {a.Kind}", $"far {(far < 6 ? 3 : far < 12 ? 6 : far < 20 ? 12 : 20)}", $"near him {(a.Near < 1.5 ? 0 : a.Near < 2.5 ? 1.5 : a.Near < 4 ? 2.5 : 4)}", $"near the man {(a.NearTo < 1.5 ? 0 : a.NearTo < 2.5 ? 1.5 : a.NearTo < 4 ? 2.5 : 4)}", $"zone {zone} held {(a.Held < 20 ? 0 : a.Held < 40 ? 20 : a.Held < 80 ? 40 : 80)}", $"off the lane {(a.Block < 0.5 ? 0 : a.Block < 1 ? 0.5 : a.Block < 1.6 ? 1 : a.Block < 2.4 ? 1.6 : 2.4)}" })
                    {
                        h.Add("P " + key); h.Add("Podds " + key, a.Odds); if (who == "theirs") h.Add("Ptheirs " + key); if (who == "his") h.Add("Phis " + key);
                    }
                }
                h.Add("read " + Read(a.Odds)); if (who == "theirs") h.Add("read theirs " + Read(a.Odds));
                if (a.To_ > a.U + 14) { h.Add("stretch"); if (who == "his") h.Add("stretch his"); }
                pass = null;
            }
            // A pass that really takes it out of their zone, whoever it was for.
            if (exit is { } e)
            {
                var f = new AttackFrame(m.AttackSign(e.Side));
                if (c >= 0 && m.Players[c].Side != e.Side || m.Tick - e.Tick > 120) exit = null;
                else if (f.U(m.Puck.Position.XY) < RinkGeometry.BlueLineX - 0.2) { h.Add("took it out"); if (Causes) { var q = m.Players[ai.LastPass.To < 0 ? 0 : ai.LastPass.To]; h.Add($"cause out {(c == e.From ? "the passer himself" : c >= 0 ? "carried" : m.Puck.LastTouch == e.From ? "straight through" : m.Players[m.Puck.LastTouch].Side == e.Side ? "off ours" : "off theirs")} meant for {ai.RoleOf(q.Index, e.Side)} {(ai.LastPass.From == e.From ? "" : "(later one)")}"); } exit = null; }
                else if (c >= 0 && c != e.From) exit = null;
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
                        if (!near && f.U(q.Velocity) > 1.0 && f.U(q.Intent.Move) > 0.15) { h.Add($"lost {n} skating on"); if (Causes) h.Add($"cause {n} {ai.Brain(t.Lost).Situation}{(ai.Brain(t.Lost).Loose ? " loose" : "")} {ai.RoleOf(q.Index, t.Lost)} {(c < 0 ? "loose" : "theirs")}"); }
                        if (!near && f.U(q.Position) > f.U(puck) + 1) h.Add($"lost {n} behind the play");
                    }
                    if (c >= 0) { h.Add($"theirs {n}"); if (m.Players.Any(q => q.OnIce && q.Side == t.Lost && !q.IsGoalie && Vec2.Distance(q.Position, m.Players[c].Position) < 2.5)) h.Add($"theirs {n} pressed"); }
                }
            }

            // Loose deep in the zone, and nobody's pass: who's after it, and who wins it?
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                var i = (int)side;
                var f = new AttackFrame(m.AttackSign(side));
                var after = ai.AfterIt(m, side);
                if (after && !seenDump[i]) { h.Add("dumps"); dump = (side, m.Tick); }
                seenDump[i] = after;
                if (c < 0 && !m.Shot.Active && ai.Brain(Side.Home).Receiver < 0 && ai.Brain(Side.Away).Receiver < 0 && f.U(m.Puck.Position.XY) > RinkGeometry.BlueLineX + 2)
                {
                    var first = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side == side && q.DownTicks == 0).OrderBy(q => ai.Loose.SecondsFor(q.Index)).FirstOrDefault();
                    if (first == null) continue;
                    h.Add("deep loose");
                    var way = (ai.Loose.AtFor(first.Index) - first.Position);
                    if (way.Length > 2) { h.Add("deep loose far"); h.Add("deep closing", Vec2.Dot(first.Velocity, way.Normalized()) / first.Skating.TopSpeed); if (Match.Hustling(first)) h.Add("deep hustle");
                        if (Causes)
                        {
                            var pace = Vec2.Dot(first.Velocity, way.Normalized()) / first.Skating.TopSpeed;
                            var key = $"{ai.RoleOf(first.Index, side)}{(ai.Brain(side).Loose ? " ours" : "")}{(m.DelayedOffside == side ? " offside" : "")}{(m.Shot.Active ? " shot" : "")}{(first.Changing ? " changing" : "")}{(Match.Hustling(first) ? " hustling" : "")}{(first.Action != ActionKind.None ? " acting" : "")}";
                            h.Add("D " + key); h.Add("Dpace " + key, pace); h.Add("Dfar " + key, way.Length);
                        } }
                }
            }
            if (dump is { } d && c >= 0) { if (m.Players[c].Side == d.Side) h.Add("dumps won"); dump = null; }
            last = c >= 0 && !m.Players[c].IsGoalie ? c : -1;
            if (c >= 0) carried = m.Puck.CarryTicks;
            stood = carrier != null && carrier.Velocity.Length < 1.2 && carrier.Action == ActionKind.None ? stood + 1 : 0;
            if (stood == 60)
            {
                h.Add("stood");
                if (Causes) { var fs = new AttackFrame(m.AttackSign(carrier!.Side)); var us = fs.U(carrier.Position); h.Add($"cause out stood {(us > Match.ZoneEdge ? "zone" : us > Match.ZoneEdge - 4 ? "at the line" : us > -RinkGeometry.BlueLineX ? "mid" : us > -RinkGeometry.GoalLineX ? "own" : "behind our net")} {ai.LastPick[c]} {(Decisions.Space(m, carrier.Side, carrier.Position) < 1.8 ? "covered" : "free")}"); }
            }
        }
        if (Causes) foreach (var kv in ai.Picks) h.Add("pick " + kv.Key, kv.Value);
        h.Add("shots", m.Players.Sum(p => p.ShotsOnGoal)); h.Add("goals", m.Home.Score + m.Away.Score); h.Add("offsides", m.Home.Offsides + m.Away.Offsides); h.Add("icings", m.Home.Icings + m.Away.Icings);
        return h;
    }

    private int _whistles;
    /// <summary>--causes: how an offside comes about: carried in or passed in, and by how much the man was over.</summary>
    private void Offsides(Match m, TeamAI ai)
    {
        if (m.Phase == MatchPhase.Play)
        {
            var edge = Match.ZoneEdge;
            var touch = m.Puck.LastTouch;
            if (touch >= 0)
            {
                var f = new AttackFrame(m.AttackSign(m.Players[touch].Side));
                var u = f.U(m.Puck.Position.XY);
                if (u > edge - 1.5 && u < edge)
                {
                    var over = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side == m.Players[touch].Side && q.Index != m.Puck.Carrier).Select(q => (f.U(q.Position) - edge, f.U(q.Velocity), ai.RoleOf(q.Index, q.Side), f.U(q.Intent.Move))).OrderByDescending(x => x.Item1).First();
                    _story = $"{(m.Puck.Carrier >= 0 ? "carried" : ActionSpec.Of(m.Players[touch].Action).IsPass ? "passed" : "loose")} by {(m.Puck.Carrier >= 0 ? Math.Round(over.Item1) + " m " + (over.Item2 < -1 ? "coming out" : over.Item2 > 1 ? "going in" : "standing") : "")}";
                }
            }
        }
        var n = m.Home.Offsides + m.Away.Offsides;
        if (n > _whistles) Add("cause offside " + _story);
        _whistles = n;
    }
    private string _story = "";

    /// <summary>--causes: which roles are still going up the ice after it's lost, and in what situation.</summary>
    public static bool Causes;
    /// <summary>How near a stick or a body of theirs is to the straight line of a pass as it leaves (metres).</summary>
    private static double InTheLane(Match m, PlayerState p, PlayerState to)
    {
        var (from, d) = (m.Puck.Position.XY, to.Blade + to.Velocity * 0.4 - m.Puck.Position.XY);
        var best = 9.0;
        foreach (var q in m.Players)
        {
            if (!q.OnIce || q.Side == p.Side || q.IsGoalie) continue;
            foreach (var at in new[] { q.Position, q.Blade })
            {
                var t = Vec2.Dot(at - from, d) / Math.Max(1, d.LengthSquared);
                if (t > 0.05 && t < 0.95) best = Math.Min(best, Vec2.Distance(at, from + d * t));
            }
        }
        return best;
    }
    private static string Read(double odds) => odds < 0.4 ? "0" : odds < 0.6 ? "40" : odds < 0.75 ? "60" : odds < 0.85 ? "75" : "85";

    private readonly Open _slot = new Open(), _long = new Open();

    /// <summary>On a power play, a man alone in the slot with a way to him for a quarter of a second: does he get it?</summary>
    private void PowerPlay(Match m, TeamAI ai) => _slot.Watch(this, m, ai, "pp", (c, f) =>
    {
        if (m.SkatersFor(c.Side) <= m.SkatersFor(c.Side == Side.Home ? Side.Away : Side.Home) || f.U(c.Position) < Match.ZoneEdge || Decisions.InSlot(m, c)) return -1;
        foreach (var q in m.Players) if (q.OnIce && q.Side == c.Side && q != c && !q.IsGoalie && Decisions.InSlot(m, q) && Decisions.IsOpen(m, c, q) && Decisions.Space(m, q.Side, q.Position) > 2.2) return q.Index;
        return -1;
    });

    /// <summary>Bringing it out, five on five, a man open well up the ice (a dozen metres past him), with room of his own: does he get it?</summary>
    private void Stretch(Match m, TeamAI ai) => _long.Watch(this, m, ai, "up", (c, f) =>
    {
        if (m.SkatersFor(Side.Home) != m.SkatersFor(Side.Away) || f.U(c.Position) > 0) return -1;
        foreach (var q in m.Players) if (q.OnIce && q.Side == c.Side && q != c && !q.IsGoalie && f.U(q.Position) > f.U(c.Position) + 12 && Decisions.IsOpen(m, c, q) && Decisions.Space(m, q.Side, q.Position) > 4) return q.Index;
        return -1;
    });

    /// <summary>A man who was open for a quarter of a second, and what the carrier did about it.</summary>
    private sealed class Open
    {
        private (int Man, int From, int Since)? _alone;
        private int _aloneEnds;

        public void Watch(Chances h, Match m, TeamAI ai, string pp, Func<PlayerState, AttackFrame, int> who)
        {
            void Add(string what) => h.Add(what);
            var c = m.Puck.Carrier;
            if (m.Phase != MatchPhase.Play) { _alone = null; return; }
            if (_alone is { } was && c != was.From)
            {
                // It has gone somewhere since he was open.
                var p = m.Players[was.From];
                if (m.Tick - was.Since >= 15)
                {
                    Add(pp + " open");
                    if (c < 0 && p.ActionLanded && p.Action != ActionKind.None)
                        Add(ActionSpec.Of(p.Action).IsShot ? pp + " open shot" : ai.LastPass.From == was.From && ai.LastPass.To == was.Man ? pp + " open found" : pp + " open elsewhere");
                    else Add(pp + " open lost");
                }
                _alone = null;
            }
            if (c < 0 || m.Players[c].IsGoalie) return;
            var carrier = m.Players[c];
            var f = new AttackFrame(m.AttackSign(carrier.Side));
            var man = who(carrier, f);
            if (man >= 0 && (_alone == null || _alone.Value.Man != man)) _alone = (man, c, m.Tick);
            if (man >= 0) _aloneEnds = m.Tick;
            else if (_alone != null && m.Tick - _aloneEnds > 20)
            {
                // Covered again before he looked.
                if (_aloneEnds - _alone.Value.Since >= 15) { Add(pp + " open"); Add(pp + " open missed"); }
                _alone = null;
            }
        }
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
        Console.WriteLine($"with room: {G("room") / all.Count / CoreInfo.TickRate:0} s a game, going up ice at {Of("room pace", "room")} of top speed; standing on it for a second {Per("stood")} times; dawdling {Of("room dawdling", "room")} (our half {Of("room dawdling ours", "room ours")} of {G("room ours") / all.Count / CoreInfo.TickRate:0} s, theirs outside {Of("room dawdling theirs", "room theirs")} of {G("room theirs") / all.Count / CoreInfo.TickRate:0} s, their zone {Of("room dawdling zone", "room zone")} of {G("room zone") / all.Count / CoreInfo.TickRate:0} s)");
        Console.WriteLine($"passes: {Per("passes")}; to his man {Of("passes his", "passes")} (he thought {Of("odds", "passes")}), to another of ours {Of("passes ours", "passes")}, theirs {Of("passes theirs", "passes")}; picked off at once {Of("picked off", "passes")} ({Per("picked off")})");
        foreach (var zone in new[] { "own", "mid", "att" })
            Console.WriteLine($"  {zone,-4}" + string.Join("; ", new[] { "back", "across", "up" }.Select(w => $"{w} {Per($"pass {zone} {w}")} ({Of($"pass {zone} {w} theirs", $"pass {zone} {w}")} theirs)")));
        Console.WriteLine("  " + string.Join("; ", new[] { "0", "40", "60", "75", "85" }.Select(b => $"thought {b}+: {Per("read " + b)}, {Of("read theirs " + b, "read " + b)} theirs")) + $"; long ones {Per("stretch")} ({Of("stretch his", "stretch")} to him); took it out of the zone {Per("took it out")}");
        Console.WriteLine($"power play: a man alone in the slot {Per("pp open")}; found {Of("pp open found", "pp open")}, shot instead {Of("pp open shot", "pp open")}, passed elsewhere {Of("pp open elsewhere", "pp open")}, missed {Of("pp open missed", "pp open")}, lost {Of("pp open lost", "pp open")}");
        Console.WriteLine($"bringing it out: a man open up the ice {Per("up open")}; found {Of("up open found", "up open")}, passed elsewhere {Of("up open elsewhere", "up open")}, missed {Of("up open missed", "up open")}, lost {Of("up open lost", "up open")}");
        Console.WriteLine($"  back with somebody open well up ice {Of("back, open ahead", "back")}, with room {Of("back, with room", "back")}; back out of the zone {Per("out of the zone")}");
        foreach (var n in new[] { 30, 60, 90 })
            Console.WriteLine($"lost in their half, {n / 60.0:0.0} s on: still going up {Of($"lost {n} still going up", $"lost {n}")} (and meaning to {Of($"lost {n} skating on", $"lost {n}")}), behind the play {Of($"lost {n} behind the play", $"lost {n}")}, their carrier pressed {Of($"theirs {n} pressed", $"theirs {n}")}");
        if (Causes) Console.WriteLine("  picks: " + string.Join(", ", s.Keys.Where(k => k.StartsWith("pick ")).Select(k => $"{k.Substring(5)} {Per(k)}")) + "; shots by kind: " + string.Join(", ", s.Keys.Where(k => k.StartsWith("shot ")).Select(k => $"{k.Substring(5)} {Per(k)}")));
        if (Causes) foreach (var k in s.Keys.Where(k => k.StartsWith("D ")).Select(k => k.Substring(2)).OrderByDescending(k => G("D " + k)).Take(16)) Console.WriteLine($"  deep {k}: {G("D " + k) / all.Count / CoreInfo.TickRate:0.0} s, {G("Dfar " + k) / G("D " + k):0.0} m off, pace {Of("Dpace " + k, "D " + k)}");
        if (Causes) foreach (var k in s.Keys.Where(k => k.StartsWith("P ")).Select(k => k.Substring(2)).OrderBy(k => k)) Console.WriteLine($"  pass {k}: {Per("P " + k)}, thought {Of("Podds " + k, "P " + k)}, his {Of("Phis " + k, "P " + k)}, theirs {Of("Ptheirs " + k, "P " + k)}");
        if (Causes) foreach (var kv in s.Where(k => k.Key.StartsWith("cause out")).OrderByDescending(k => k.Value).Take(14)) Console.WriteLine($"  {kv.Key}: {kv.Value / all.Count:0.0}");
        if (Causes) foreach (var kv in s.Where(k => k.Key.StartsWith("cause dawdle")).OrderByDescending(k => k.Value).Take(24)) Console.WriteLine($"  {kv.Key}: {kv.Value / all.Count / 60:0.0} s");
        if (Causes) foreach (var kv in s.Where(k => k.Key.StartsWith("cause offside")).OrderByDescending(k => k.Value)) Console.WriteLine($"  {kv.Key}: {kv.Value / all.Count:0.0}");
        if (Causes) foreach (var kv in s.Where(k => k.Key.StartsWith("cause") && !k.Key.Contains("offside") && !k.Key.Contains("dawdle") && !k.Key.Contains("cause out")).OrderByDescending(k => k.Value).Take(40)) Console.WriteLine($"  {kv.Key}: {kv.Value / all.Count:0.0}");
        Console.WriteLine($"loose deep: first man closing at {Of("deep closing", "deep loose far")} of top speed, all out {Of("deep hustle", "deep loose far")}; dump-ins {Per("dumps")}, won back {Of("dumps won", "dumps")}");
    }
}
