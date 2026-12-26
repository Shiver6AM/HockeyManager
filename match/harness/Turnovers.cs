using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

/// <summary>
/// What happens when the puck changes hands: how many of the team that lost it are back, and how often the other way becomes a breakaway
/// (nobody between the man with it and the goalie at the blue line, or within three metres of him) or an odd-man rush.
/// </summary>
sealed class Turnovers
{
    private static readonly string[] Where = { "in our end", "through the middle", "in their end" };
    private readonly int[] _lost = new int[3], _back = new int[3], _entered = new int[3], _alone = new int[3], _odd = new int[3], _beside = new int[3];
    /// <summary>With --trace: each one alone, from when it was lost, in metres toward the other net.</summary>
    public static List<string>? Trace;
    private readonly double[] _depth = new double[3];

    public static Turnovers Play(string json, uint k, bool person)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        if (person) (setup.ControlledSide, setup.Difficulty) = ("home", "pro");
        var ai = new TeamAI(setup);
        IInputSource source = person ? new HockeyGM.Match.Scripted.ScriptedPerson(ai, Side.Home, setup.Seed) : ai;
        var m = new Match(setup);
        var input = new TickInput();
        var t = new Turnovers();
        int holder = -1, held = 0, zone = -1, since = 0;
        var story = "";
        var had = -1; // the side that last had it for good
        while (!m.IsOver)
        {
            input.Clear();
            source.Produce(m, input);
            m.Step(input);
            if (m.Phase != MatchPhase.Play) { (holder, held, zone, had) = (-1, 0, -1, -1); continue; }
            var c = m.Puck.Carrier >= 0 && !m.Players[m.Puck.Carrier].IsGoalie ? m.Players[m.Puck.Carrier] : null;
            if (c == null) { since++; continue; }
            held = c.Index == holder ? held + 1 : 1;
            holder = c.Index;
            since++;
            var side = (int)c.Side;
            var them = c.Side == Side.Home ? Side.Away : Side.Home;
            if (m.SkatersFor(c.Side) != m.SkatersFor(them)) { had = side; zone = -1; continue; }
            var f = new AttackFrame(m.AttackSign(c.Side)); // the way the man who has it now is going
            var men = m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == them).ToList();
            string Men() => $"puck {f.U(c.Position):0},{c.Position.Y:0} v {f.U(c.Velocity):0} | " + string.Join("; ", m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == them).OrderByDescending(p => f.U(p.Position))
                .Select(p => $"{ai.Brain(them).RoleOf(p.Index)}{(p.Changing ? " OFF" : "")}{(p.DownTicks > 0 ? " DOWN" : "")} {p.Setup.Pos} {f.U(p.Position):0},{p.Position.Y:0} v {f.U(p.Velocity):0}"));
            double Home(PlayerState p) => Vec2.Distance(p.Position, f.TheirNet);
            if (had >= 0 && had != side && held == 18)
            {
                var u = f.U(c.Position);
                zone = u > RinkGeometry.BlueLineX ? 0 : u > -RinkGeometry.BlueLineX ? 1 : 2; // where the team that lost it had it
                since = 0;
                story = $"#{m.Tick} {Where[zone]}: {Men()}";
                t._lost[zone]++;
                t._back[zone] += men.Count(p => Home(p) < Home(c) - 1);
                t._depth[zone] += men.Max(p => Home(c) - Home(p));
            }
            if (held >= 18) had = side;
            if (zone > 0 && had == side && f.U(c.Position) > RinkGeometry.BlueLineX + 1)
            {
                if (since < 8 * CoreInfo.TickRate)
                {
                    var between = men.Count(p => Home(p) < Home(c) - 0.5);
                    var mates = m.Players.Count(p => p.OnIce && !p.IsGoalie && p.Side == c.Side && f.U(p.Position) > f.U(c.Position) - 6);
                    t._entered[zone]++;
                    if (between == 0 && men.All(p => Vec2.Distance(p.Position, c.Position) > 3))
                    {
                        t._alone[zone]++;
                        if (Trace != null) lock (Trace) Trace.Add($"{story}\n   after {since / (double)CoreInfo.TickRate:0.0} s {Men()}");
                    }
                    else if (between == 0) t._beside[zone]++;
                    else if (between < mates) t._odd[zone]++;
                }
                zone = -1;
            }
        }
        return t;
    }

    public static void Print(IReadOnlyList<Turnovers> all)
    {
        int Sum(Func<Turnovers, int> f) => all.Sum(f);
        for (var z = 2; z >= 1; z--)
        {
            var i = z;
            double lost = Math.Max(1, Sum(t => t._lost[i]));
            Console.WriteLine($"lost {Where[i],-19} {lost / all.Count,5:0.0} a game; {Sum(t => t._back[i]) / lost:0.0} men back, the last {all.Sum(t => t._depth[i]) / lost:0.0} m behind the puck; "
                + $"in over our line {Sum(t => t._entered[i]) / (double)all.Count:0.0} a game, alone {Sum(t => t._alone[i]) / (double)all.Count:0.00}, past them all with a man on him {Sum(t => t._beside[i]) / (double)all.Count:0.00}, odd-man {Sum(t => t._odd[i]) / (double)all.Count:0.00}");
        }
    }
}
