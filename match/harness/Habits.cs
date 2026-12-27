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
/// What a person notices watching a game (from the owner's playtests): loose pucks nobody goes for, defencemen giving up
/// the blue line, carriers standing on the puck, defenders who watch, and where the shots come from.
/// </summary>
sealed class Habits
{
    private readonly Dictionary<string, double> _sum = new Dictionary<string, double>();
    private void Add(string what, double x = 1) => _sum[what] = (_sum.TryGetValue(what, out var v) ? v : 0) + x;
    private double this[string what] => _sum.TryGetValue(what, out var v) ? v : 0;

    public static Habits Play(string json, uint k, bool person)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        if (person) (setup.ControlledSide, setup.Difficulty) = ("home", "pro");
        var ai = new TeamAI(setup);
        IInputSource source = person ? new HockeyGM.Match.Scripted.ScriptedPerson(ai, Side.Home, setup.Seed) : ai;
        var m = new Match(setup);
        var input = new TickInput();
        var h = new Habits();
        int holder = -1, held = 0, still = 0, covered = 0;
        var line = new int[2];
        var shotSeen = -1;
        var phase = m.Phase;
        while (!m.IsOver)
        {
            input.Clear();
            source.Produce(m, input);
            m.Step(input);
            if (m.Phase != MatchPhase.Play) { holder = -1; held = still = covered = 0; continue; }
            h.Add("play");
            var puck = m.Puck.Position.XY;
            var skaters = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.DownTicks == 0).ToList();
            var carrier = m.Puck.Carrier >= 0 && !m.Players[m.Puck.Carrier].IsGoalie ? m.Players[m.Puck.Carrier] : null;

            // Who skates all out, and how fast everyone goes.
            foreach (var p in skaters)
            {
                h.Add("skating"); h.Add("speed", p.Velocity.Length); h.Add("energy", p.Energy);
                if (Match.Hustling(p)) h.Add("hustle");
                if (p.Velocity.Length > 0.86 * p.Skating.TopSpeed) h.Add("flying");
                if (p == carrier) { h.Add("carrier"); h.Add("carrier speed", p.Velocity.Length); if (Match.Hustling(p)) h.Add("carrier hustle"); }
            }

            // Loose pucks a man could just take: slow, on the ice, somebody within five metres, and he isn't getting closer.
            if (m.Puck.Carrier < 0 && !m.Shot.Active && m.Puck.Velocity.XY.Length < 8 && m.Puck.Position.Z < 0.3)
            {
                h.Add("loose");
                foreach (var side in new[] { Side.Home, Side.Away })
                {
                    var near = skaters.Where(p => p.Side == side && !p.Changing).OrderBy(p => Vec2.Distance(p.Position, puck)).FirstOrDefault();
                    if (near == null || m.DelayedOffside == side) continue;
                    var d = Vec2.Distance(near.Position, puck);
                    if (d > 5) continue;
                    h.Add("loose near");
                    if (!ai.IsChasing(near.Index) && Vec2.Dot(near.Velocity - m.Puck.Velocity.XY, puck - near.Position) < 0.5 * d) h.Add("loose ignored");
                }
            }

            // The attacking line: puck in the zone, ours or loose. Where are the two men furthest back?
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                var f = new AttackFrame(m.AttackSign(side));
                line[(int)side] = f.U(puck) < RinkGeometry.BlueLineX + 1 ? 0 : line[(int)side] + 1;
                if (line[(int)side] < 3 * CoreInfo.TickRate || m.SkatersFor(side) < m.SkatersFor(side == Side.Home ? Side.Away : Side.Home)) continue;
                if (carrier != null && carrier.Side != side)
                {
                    h.Add("fore");
                    if (skaters.Count(p => p.Side == side && f.U(p.Position) < RinkGeometry.BlueLineX - 1) >= 2) h.Add("fore gone");
                    continue;
                }
                h.Add("zone");
                if (skaters.Count(p => p.Side == side && f.U(p.Position) < RinkGeometry.BlueLineX) >= 2) h.Add("zone gone");
            }

            // The carrier.
            if (carrier == null || carrier.Index != holder) { holder = carrier?.Index ?? -1; held = still = covered = 0; }
            if (carrier != null)
            {
                var pp = m.SkatersFor(carrier.Side) > m.SkatersFor(carrier.Side == Side.Home ? Side.Away : Side.Home);
                var f = new AttackFrame(m.AttackSign(carrier.Side));
                var inZone = f.U(carrier.Position) > RinkGeometry.BlueLineX;
                held++;
                var near = skaters.Where(p => p.Side != carrier.Side).Select(p => Vec2.Distance(p.Position, carrier.Position)).DefaultIfEmpty(30).Min();
                h.Add("carry"); h.Add("carry gap", near);
                if (inZone) { h.Add("carry in"); h.Add("carry in gap", near); if (pp) { h.Add("pp carry"); h.Add("pp gap", near); } }
                if (inZone && held > CoreInfo.TickRate) { h.Add("kept"); h.Add("kept gap", near); if (near > 3.5) h.Add("kept free"); }
                still = carrier.Velocity.Length < 1.2 && carrier.Action == ActionKind.None ? still + 1 : 0;
                if (still > 0) { h.Add("still"); if (inZone && pp) h.Add("pp still"); }
                if (still == CoreInfo.TickRate) h.Add("stood a second");
                covered = near < 1.8 && carrier.Velocity.Length < 2 && carrier.Action == ActionKind.None ? covered + 1 : 0;
                if (covered == CoreInfo.TickRate * 3 / 4) h.Add("draped");
                if (inZone && pp)
                    foreach (var q in skaters.Where(q => q.Side == carrier.Side && q != carrier)) { h.Add("pp mates"); if (q.Velocity.Length < 0.8) h.Add("pp mates still"); }
            }

            // Dump-ins: a man past centre fires it deep. Was anyone in his way?
            foreach (var p in skaters)
            {
                if (p.Action != ActionKind.Dump || p.ActionPhase != ActionPhase.Windup || p.ActionTicks != 1) continue;
                var f = new AttackFrame(m.AttackSign(p.Side));
                if (f.U(p.Position) < 0 || m.SkatersFor(p.Side) < m.SkatersFor(p.Side == Side.Home ? Side.Away : Side.Home)) continue;
                h.Add("dumps");
                if (!skaters.Any(q => q.Side != p.Side && f.U(q.Position) > f.U(p.Position) && Vec2.Distance(q.Position, p.Position) < 6.5)) h.Add("dumps free");
            }

            if (m.Shot.Active && m.Shot.Tick != shotSeen)
            {
                shotSeen = m.Shot.Tick;
                var by = m.Players[m.Shot.Shooter];
                var net = RinkGeometry.Net(m.AttackSign(by.Side));
                var (dist, _) = ShotQuality.Geometry(m.Shot.From, net);
                h.Add("shots");
                if (by.Setup.Pos == "D") h.Add("shots D");
                h.Add(dist < 6 ? "shots close" : dist < 11 ? "shots slot" : dist < 14.5 ? "shots high" : "shots point");
                if (m.Shot.OnNet) h.Add("shots on");
                if (person && by.Side == Side.Home) { h.Add("person"); if (m.Shot.OnNet) h.Add("person on"); }
            }
        }
        h.Add("hits", m.Players.Sum(p => p.Hits));
        h.Add("blocks", m.Players.Sum(p => p.Blocks));
        h.Add("goals", m.GoalEvents.Count);
        h.Add("assists", m.GoalEvents.Sum(g => g.Assists.Count));
        h.Add("penalties", m.PenaltyEvents.Count);
        h.Add("shots on goal", m.Home.Shots + m.Away.Shots);
        h.Add("pp goals", m.Home.PpGoals + m.Away.PpGoals);
        h.Add("pps", m.Home.PpOpps + m.Away.PpOpps);
        h.Add("tips", m.Tips);
        h.Add("hurt", m.InjuryEvents.Count);
        return h;
    }

    public static void Print(Habits[] all)
    {
        var t = new Habits();
        foreach (var h in all) foreach (var x in h._sum) t.Add(x.Key, x.Value);
        double n = all.Length;
        string Share(string a, string b) => $"{t[a] / Math.Max(1, t[b]):P0}";
        Console.WriteLine($"  loose pucks      {t["loose"] / 60 / n:0} s a game lying about; a man within 5 m does nothing about it {Share("loose ignored", "loose near")}");
        if (t["skating"] > 0) Console.WriteLine($"  skating          all out {Share("hustle", "skating")} of the time (the carrier {Share("carrier hustle", "carrier")}), {t["speed"] / t["skating"]:0.0} m/s on average (the carrier {t["carrier speed"] / Math.Max(1, t["carrier"]):0.0}), over 86% of top speed {Share("flying", "skating")}, energy {t["energy"] / t["skating"]:0}");
        Console.WriteLine($"  the line         both defenders out of the zone with the puck in it: {Share("zone gone", "zone")} ours or loose, {Share("fore gone", "fore")} theirs");
        Console.WriteLine($"  carriers         standing {Share("still", "carry")} ({t["stood a second"] / n:0.0} times a game for a second), a man on him and nothing done {t["draped"] / n:0.0} times a game");
        Console.WriteLine($"  defenders        nearest to the carrier {t["carry gap"] / t["carry"]:0.0} m, in his attacking zone {t["carry in gap"] / t["carry in"]:0.0} m, after he has had it a second {t["kept gap"] / t["kept"]:0.0} m and nobody within 3.5 m {Share("kept free", "kept")}; hits {t["hits"] / n / 2:0.0} a team, blocks {t["blocks"] / n / 2:0.0}");
        Console.WriteLine($"  dump-ins         {t["dumps"] / n / 2:0.0} a team, {t["dumps free"] / n / 2:0.0} of them with no defender within 6.5 m ahead");
        Console.WriteLine($"  power play       carrier standing {Share("pp still", "pp carry")}, the others standing {Share("pp mates still", "pp mates")}, nearest killer {t["pp gap"] / Math.Max(1, t["pp carry"]):0.0} m, {Share("pp goals", "pps")} scored of {t["pps"] / n / 2:0.0}");
        Console.WriteLine($"  shots            {t["shots"] / n / 2:0.0} tried a team, {Share("shots on", "shots")} on net; by D {Share("shots D", "shots")}; from <6 m {Share("shots close", "shots")}, 6-11 {Share("shots slot", "shots")}, 11-14.5 {Share("shots high", "shots")}, further {Share("shots point", "shots")}; tips {t["tips"] / n / 2:0.0} a team");
        if (t["person"] > 0) Console.WriteLine($"  the person's side {Share("person on", "person")} of shots on net");
        Console.WriteLine($"  game             goals {t["goals"] / n / 2:0.00} a team with {t["assists"] / Math.Max(1, t["goals"]):0.00} assists each, shots {t["shots on goal"] / n / 2:0.0}, penalties {t["penalties"] / n:0.0}, hurt {t["hurt"] / n / 2:0.00} a team");
    }
}
