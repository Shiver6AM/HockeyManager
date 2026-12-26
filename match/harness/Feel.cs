using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;

/// <summary>What it's like to be a person's skater next to the computer's: how fast each goes along the same way, and who ends up on the ice when he throws a hit.</summary>
static class Feel
{
    public static void Print(string[] setups, int tries, int games)
    {
        Skate(setups[0]);
        Throw(setups[0], tries);
        Games(setups, games);
    }

    /// <summary>
    /// Whole games with a person in them, who presses hit whenever he's near the man with the puck: how fast he goes when he's pushing the
    /// stick all the way, next to the computer's skaters, how often he's all out, and who comes off worse. He never clicks for all out.
    /// </summary>
    private static void Games(string[] setups, int games)
    {
        // who: 0 the person, 1 the other team; with the puck or not: ticks pushing, speed, all out, slowed by a knock
        var sum = new double[4, 4];
        var hits = new double[8];
        System.Threading.Tasks.Parallel.For(0, games, k =>
        {
            var setup = ContractJson.ReadSetup(setups[k % setups.Length]);
            setup.Seed = setup.Seed * 2654435761u + (uint)k * 40503u + 1;
            (setup.ControlledSide, setup.Difficulty) = ("home", "pro");
            var ai = new TeamAI(setup);
            var person = new HockeyGM.Match.Scripted.ScriptedPerson(ai, Side.Home, setup.Seed);
            var m = new Match(setup);
            var input = new TickInput();
            var mine = new double[4, 4];
            var h = new double[8];
            var (seen, wait, threw) = (0, 0, new int[m.Players.Count]);
            var was = new int[m.Players.Count];
            while (!m.IsOver)
            {
                input.Clear();
                person.Produce(m, input);
                var me = person.Controlled;
                if (me >= 0 && !m.Players[me].IsGoalie && m.Phase == MatchPhase.Play)
                {
                    var p = m.Players[me];
                    var i = p.Intent;
                    foreach (var (who, what) in input.Intents) if (who == me) i = what;
                    i = new SkaterIntent(i.MoveX, i.MoveY, i.AimX, i.AimY, i.Buttons & ~IntentButtons.Hustle, i.Loft, i.Action);
                    var c = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
                    if (wait > 0) wait--;
                    else if (c != null && c.Side != p.Side && !c.IsGoalie && p.Action == ActionKind.None && Vec2.Distance(c.Position, p.Position) < 2)
                    {
                        i = i.WithAction(ActionKind.BodyCheck, (c.Position - p.Position).Normalized());
                        (wait, h[0]) = (60, h[0] + 1);
                    }
                    input.SetIntent(me, i);
                }
                m.Step(input);
                for (; seen < m.Events.Count; seen++)
                    if (m.Events[seen].Type == "hit")
                    {
                        if (me >= 0 && m.Events[seen].Player == m.Players[me].Id) h[1]++;
                        if (me >= 0 && m.Events[seen].Other == m.Players[me].Id) h[2]++;
                        if (me >= 0 && m.Events[seen].Player == m.Players[me].Id && m.Players[m.IndexOf(m.Events[seen].Other!)].DownTicks > 0) h[5]++;
                    }
                if (m.Phase != MatchPhase.Play) continue;
                foreach (var p in m.Players)
                {
                    if (!p.OnIce || p.IsGoalie) continue;
                    if (p.Index == me && p.Knock.Ticks == 0 && p.Knock.Kind == KnockKind.Stumble) h[p.Action == ActionKind.BodyCheck || wait > 40 ? 3 : 6]++;
                    if (p.Index == me && p.Knock.Ticks == 0 && p.Knock.Kind >= KnockKind.Fall) h[p.Action == ActionKind.BodyCheck || wait > 40 ? 4 : 7]++;
                    if (p.Index != me && p.Side == Side.Home || p.DownTicks > 0 || p.Intent.Move.Length < 0.9 || p.Changing) continue;
                    var at = (p.Index == me ? 0 : 1) + (m.Puck.Carrier == p.Index ? 2 : 0);
                    mine[at, 0]++;
                    mine[at, 1] += p.Velocity.Length / p.Skating.TopSpeed;
                    if (p.Intent.Has(IntentButtons.Hustle)) mine[at, 2]++;
                    if (p.StumbleTicks > 0 || p.Rocked > 0.25) mine[at, 3]++;
                }
            }
            lock (sum)
            {
                for (var a = 0; a < 4; a++) for (var b = 0; b < 4; b++) sum[a, b] += mine[a, b];
                for (var a = 0; a < 8; a++) hits[a] += h[a];
            }
        });
        Console.WriteLine($"  {games} games with a person who never clicks for all out, while the stick's pushed all the way");
        foreach (var (at, who) in new[] { (0, "person"), (1, "computer"), (2, "person with it"), (3, "computer with it") })
            Console.WriteLine($"    {who,-18} {100 * sum[at, 1] / sum[at, 0]:0}% of his top speed on average, all out {100 * sum[at, 2] / sum[at, 0]:0}% of the time, slowed by a knock {100 * sum[at, 3] / sum[at, 0]:0}%");
        double n = games;
        Console.WriteLine($"    a game: he threw {hits[0] / n:0.0} hits, {hits[1] / n:0.0} landed and {hits[5] / n:0.0} put the man down; it put himself off balance {hits[3] / n:0.0} times and down {hits[4] / n:0.0}. He was hit {hits[2] / n:0.0} times; off balance {hits[6] / n:0.0} and down {hits[7] / n:0.0} times without throwing one");
    }

    private static Match InPlay(string json, uint seed)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = seed * 40503u + 7;
        setup.ControlledSide = "home";
        var m = new Match(setup);
        var ai = new TeamAI(setup);
        var input = new TickInput();
        while (m.Phase != MatchPhase.Play || m.PeriodTicks < 90) { input.Clear(); ai.Produce(m, input); m.Step(input); }
        return m;
    }

    private static void Skate(string json)
    {
        Console.WriteLine("  the same man, speed in m/s after 0.5, 1, 1.5, 2, 3 and 5 s, and how far he got");
        foreach (var (way, turn) in new (string, Func<double, double>)[] {
            ("straight", t => 0),
            ("swerving 35 degrees each way", t => 0.6 * Math.Sin(2 * Math.PI * t / 2.5)),
            ("one turn of 60 degrees after 2 s", t => t < 2 ? 0 : 1.05),
            ("a big circle", t => t * 0.8) })
            foreach (var (who, buttons, scale) in new[] {
                ("computer", IntentButtons.None, 1.0), ("computer, all out", IntentButtons.Hustle, 1.0),
                ("person", IntentButtons.Direct | IntentButtons.Person, 1.0), ("person, all out", IntentButtons.Direct | IntentButtons.Person | IntentButtons.Hustle, 1.0), ("person, all out with it", IntentButtons.Direct | IntentButtons.Person | IntentButtons.Hustle, Match.CarryPace) })
            {
                var m = InPlay(json, 1);
                var p = m.Players.First(q => q.OnIce && !q.IsGoalie);
                (p.Position, p.Velocity, p.Facing, p.Energy) = (new Vec2(-12, way == "a big circle" ? -8 : 0), Vec2.Zero, 0, 100);
                var said = new List<string>();
                var far = 0.0;
                for (var k = 1; k <= 300; k++)
                {
                    var a = turn(k / 60.0);
                    p.Intent = SkaterIntent.Skate(Vec2.FromAngle(a), 1, buttons);
                    Skating.Step(p, scale, CoreInfo.Dt);
                    far += p.Velocity.Length * CoreInfo.Dt;
                    if (Math.Abs(p.Position.X) > 14 || Math.Abs(p.Position.Y) > 9) p.Position = new Vec2(-p.Position.X * 0.8, -p.Position.Y * 0.8); // (no boards in it)
                    if (k is 30 or 60 or 90 or 120 or 180 or 300) said.Add($"{p.Velocity.Length:0.0}");
                }
                Console.WriteLine($"    {way,-33} {who,-24} {string.Join("  ", said)}   {far:0} m");
            }
    }

    private static void Throw(string json, int tries)
    {
        Console.WriteLine($"  a hit thrown at a man with the puck, by how far off he is when it's pressed ({tries} each)");
        foreach (var carrying in new[] { false, true })
        {
            if (carrying) Console.WriteLine("  carrying it himself, and pressing hit as a man comes at him");
            foreach (var gap in new[] { 0.8, 1.2, 1.6, 2.2, 3.0, 4.0 })
            {
                int landed = 0, down = 0, off = 0, me = 0, stagger = 0;
                for (var k = 0; k < tries; k++)
                {
                    var m = InPlay(json, (uint)(k % 12) + 1);
                    var rng = new Random(k);
                    var men = m.Players.Where(q => q.OnIce && !q.IsGoalie).ToList();
                    var mine = men.Where(q => q.Side == Side.Home).ElementAt(k % 5);
                    var his = men.Where(q => q.Side == Side.Away).ElementAt(k / 5 % 5);
                    foreach (var q in men) if (q != mine && q != his) (q.Position, q.Velocity) = (new Vec2(-20 + q.Index % 20, q.Side == Side.Home ? 11 : -11), Vec2.Zero);
                    // Closing at an angle, each at an ordinary pace.
                    var from = rng.NextDouble() * 2.4 - 1.2;
                    his.Position = Vec2.Zero;
                    his.Facing = 0;
                    his.Velocity = new Vec2(3 + 3 * rng.NextDouble(), 0);
                    mine.Position = Vec2.FromAngle(from) * gap;
                    mine.Facing = (his.Position - mine.Position).Angle;
                    mine.Velocity = Vec2.FromAngle(mine.Facing) * (2 + 3 * rng.NextDouble());
                    (mine.Blade, his.Blade) = (mine.Position, his.Position);
                    var has = carrying ? mine : his;
                    (m.Puck.Carrier, m.Puck.Position, m.Puck.Velocity) = (has.Index, new Vec3(has.Position, 0), Vec3.Zero);
                    var events = m.Events.Count;
                    var pad = new PadControl();
                    var input = new TickInput();
                    bool d = false, s = false, i = false, st = false;
                    for (var t = 0; t < 45; t++)
                    {
                        input.Clear();
                        foreach (var q in men) if (q != mine && q != his) input.SetIntent(q.Index, SkaterIntent.Idle);
                        var way = (his.Position - mine.Position).Normalized();
                        input.SetIntent(his.Index, SkaterIntent.Skate(new Vec2(1, 0), 1, IntentButtons.None));
                        input.SetIntent(mine.Index, pad.Produce(m, mine.Index, new PadState { Move = way, Check = t is >= 1 and < 8 }));
                        m.Step(input);
                        d |= his.DownTicks > 0;
                        s |= his.StumbleTicks > 0;
                        i |= mine.DownTicks > 0;
                        st |= mine.StumbleTicks > 0;
                    }
                    if (m.Events.Skip(events).Any(e => e.Type == "hit" && e.Player == mine.Id)) landed++;
                    if (d) down++;
                    else if (s) off++;
                    if (i) me++;
                    else if (st) stagger++;
                }
                string P(int x) => $"{100.0 * x / tries,3:0}%";
                Console.WriteLine($"    {gap:0.0} m: counted as a hit {P(landed)}; he went down {P(down)}, off balance {P(off)}; the hitter went down {P(me)}, off balance {P(stagger)}");
            }
        }
    }
}
