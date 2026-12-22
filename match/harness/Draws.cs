using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

/// <summary>
/// Faceoffs and what comes of them (the owner's third playtest: every draw the computer won in its own end was chipped
/// out and chased down): who wins, how a team gets out of its end after winning one there, and who gets to a chip first.
/// </summary>
sealed class Draws
{
    private readonly Dictionary<string, double> _sum = new Dictionary<string, double>();
    private void Add(string what, double x = 1) => _sum[what] = (_sum.TryGetValue(what, out var v) ? v : 0) + x;
    private double this[string what] => _sum.TryGetValue(what, out var v) ? v : 0;

    /// <summary>How long after a draw it's followed (ticks of play).</summary>
    private const int Follow = 8 * CoreInfo.TickRate;

    public static Draws Play(string json, uint k, bool person)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        if (person) (setup.ControlledSide, setup.Difficulty) = ("home", "pro");
        var ai = new TeamAI(setup);
        IInputSource source = person ? new HockeyGM.Match.Scripted.ScriptedPerson(ai, Side.Home, setup.Seed) : ai;
        var m = new Match(setup);
        var input = new TickInput();
        var h = new Draws();
        var seen = 0;
        Side? won = null;      // the side that won a draw in its own end, while it's followed
        int since = 0, own = 0;
        bool chipped = false, broke = false;
        Side? chip = null;     // a chip in the air or loose: whose
        while (!m.IsOver)
        {
            input.Clear();
            source.Produce(m, input);
            m.Step(input);
            for (; seen < m.Events.Count; seen++)
            {
                var e = m.Events[seen];
                if (e.Type != "faceoff") continue;
                var side = e.Side == "home" ? Side.Home : Side.Away;
                h.Add("draws");
                var (w, l) = (m.Players[m.IndexOf(e.Player!)], m.Players[m.IndexOf(e.Other!)]);
                var gap = (w.Setup.Skater?.Faceoffs ?? 50) - (l.Setup.Skater?.Faceoffs ?? 50);
                var band = Math.Abs(gap) < 5 ? "even" : Math.Abs(gap) < 15 ? "better" : "much";
                h.Add(band);
                if (gap > 0) h.Add(band + " won");
                if (side == Side.Home) h.Add("home won");
                if (m.FaceoffSpot.X * m.AttackSign(side) > -RinkGeometry.BlueLineX) continue;
                (won, since, own, chipped, broke) = (side, 0, 0, false, false);
                h.Add("own");
            }
            if (m.Phase != MatchPhase.Play)
            {
                if (won != null && since > 0) h.Add("whistle");
                won = null; chip = null;
                continue;
            }
            var carrier = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
            foreach (var p in m.Players)
            {
                if (!p.OnIce || p.Action != ActionKind.Chip || p.ActionPhase != ActionPhase.Windup || p.ActionTicks != 1) continue;
                h.Add("chips");
                chip = p.Side;
                if (won == p.Side && !chipped) { chipped = true; h.Add("own chip"); h.Add("own chip at", since / 60.0); }
            }
            if (chip != null && m.Puck.Carrier >= 0 && carrier!.Action != ActionKind.Chip)
            {
                h.Add(carrier.Side == chip ? "chip kept" : "chip lost");
                chip = null;
            }
            if (won is not Side s) continue;
            since++;
            var f = new AttackFrame(m.AttackSign(s));
            if (carrier != null && carrier.Side == s) own++;
            if (!broke && carrier != null && carrier.Side == s && !carrier.IsGoalie && f.U(carrier.Position) > 0)
            {
                var behind = m.Players.Count(q => q.OnIce && !q.IsGoalie && q.Side != s && f.U(q.Position) > f.U(carrier.Position) + 0.5);
                if (behind == 0) { broke = true; h.Add("own away"); if (chipped) h.Add("own away chip"); }
            }
            if (since < Follow) continue;
            h.Add("own had", own / (double)Follow);
            h.Add("own end");
            if (f.U(m.Puck.Position.XY) > -RinkGeometry.BlueLineX) h.Add("own out");
            won = null;
        }
        h.Add("gloved", m.KnockDowns);
        return h;
    }

    public static void Print(Draws[] all)
    {
        var t = new Draws();
        foreach (var h in all) foreach (var x in h._sum) t.Add(x.Key, x.Value);
        double n = all.Length;
        string Share(string a, string b) => $"{t[a] / Math.Max(1, t[b]):P0}";
        Console.WriteLine($"  draws            {t["draws"] / n:0.0} a game; home wins {Share("home won", "draws")}; the better man wins {Share("better won", "better")} when he's 5-15 better, {Share("much won", "much")} when more");
        Console.WriteLine($"  won in own end   {t["own"] / n:0.0} a game; chipped out {Share("own chip", "own")} (after {t["own chip at"] / Math.Max(1, t["own chip"]):0.0} s); alone behind the defence within 8 s {Share("own away", "own")} ({Share("own away chip", "own")} off a chip); a whistle first {Share("whistle", "own")}");
        Console.WriteLine($"                   after 8 s: out of the end {Share("own out", "own end")}, had the puck {t["own had"] / Math.Max(1, t["own end"]):P0} of the time");
        Console.WriteLine($"  chips            {t["chips"] / n:0.0} a game; the chipping side gets it back {t["chip kept"] / Math.Max(1, t["chip kept"] + t["chip lost"]):P0}; pucks gloved down {t["gloved"] / n:0.0}");
    }
}
