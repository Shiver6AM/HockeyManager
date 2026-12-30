// Headless match runner.
//
//   play   <setup.json> [--out <dir>] [--no-record]   play one game: writes <name>.result.json and <name>.hgmr
//   batch  <dir of *.setup.json> --out <dir>          play every setup; copies each setup beside its result for check-match
//   verify <recording.hgmr>                           replay a recording and check every tick's state hash
//   soak   <dir of *.setup.json> [--games N]           play N games (default 1000) in parallel on reseeded setups:
//                                                     stuck games, too many men, rules and shift figures
//   pp     <dir of *.setup.json> [--games N]           N power plays (default 300) for each formation against each kill
//   attack <dir of *.setup.json> [--games N] [--level L] [--trace N]  what the AI does with a lane to the net or a good shot, and what it thought was better (default 48 games)
//   slot   <dir of *.setup.json> [--games N]           what men with the puck in the slot do with it (default 48 games)
//   habits <dir of *.setup.json> [--games N] [--person]  what a person watching sees (default 96 games)
//   dumps <dir of *.setup.json> [--games N]   pucks dumped in: who gets there, and what the goalies do about it (default 96 games)
//   fouls  <dir of *.setup.json> [--games N] [--person]  penalties called by kind, pucks over the glass, and pokes and lifts by where they come from
//   hurt   <dir of *.setup.json> [--games N] [--person] [--minutes M] [--sliders nets=0,hitting=2]  who gets hurt and from what, and how often a net comes off
//   draws  <dir of *.setup.json> [--games N] [--person]  who wins faceoffs, and what happens after one is won in his own end
//   tactics <dir of *.setup.json> [--games N]      each tactic against the default on equal rosters: none should run away with it
//   person <dir of *.setup.json> [--games N] [--level L] [--opponents X] [--goalie X] [--teammates X] [--aim X] [--nets X]  a scripted person at each difficulty, against the same games without one
//   copies <core/Online/Copies.g.cs>                 write how a game is copied (after adding a field to anything a match keeps)
//   friend [code] [--name N] [--relay-only] [--seconds N]  somebody to play online with, over the real Unity Relay: joins a room by its code, or hosts
//   release <build folder> --out <dir>               the three files of a release on GitHub, from a Windows build
//   between <list> <list>                            how much an update from one version to another downloads
//   design <design.json> --parts <parts.json> --out <png> [--wear home|away|third]  a team's logo and uniform, laid flat
//
// Inputs: the team AI plays both teams: positioning (stage 5), puck decisions, stick and body
// play (stage 6). Every shot and goal comes from play.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;

static int Usage()
{
    Console.Error.WriteLine("usage: match-harness play <setup.json> [--out dir] [--no-record] | batch <dir> --out <dir> | verify <file.hgmr> | soak <dir> [--games N] | goalies <dir> [--games N] | hits <dir> [--games N] | skills <dir> [--games N] [--only a,b] | draws <dir> [--games N] | pp <dir> [--games N] | slot <dir> [--games N] | tactics <dir> [--games N] | person <dir> [--games N] | design <design.json> --parts <parts.json> --out <png> | sounds <dir>");
    return 2;
}

static string? Opt(string[] a, string name)
{
    var i = Array.IndexOf(a, name);
    return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
}

static IReadOnlyList<IInputSource> Sources(MatchSetup s) => new IInputSource[] { new TeamAI(s) };

static string BaseName(string setupPath) => Path.GetFileName(setupPath).Replace(".setup.json", "").Replace(".json", "");

static MatchRunner.Outcome PlayOne(string setupPath, string outDir, bool record)
{
    var setup = ContractJson.ReadSetup(File.ReadAllText(setupPath));
    Directory.CreateDirectory(outDir);
    var name = BaseName(setupPath);
    MatchRunner.Outcome outcome;
    if (record)
    {
        using var rec = File.Create(Path.Combine(outDir, name + ".hgmr"));
        outcome = MatchRunner.Play(setup, Sources(setup), rec);
    }
    else outcome = MatchRunner.Play(setup, Sources(setup));
    File.WriteAllText(Path.Combine(outDir, name + ".result.json"), ContractJson.Write(outcome.Result) + "\n");
    return outcome;
}

static string Describe(MatchSetup s, MatchResult r) =>
    $"{s.Away.Abbr} {r.AwayScore} @ {s.Home.Abbr} {r.HomeScore}{(r.Shootout ? " (SO)" : r.Overtime ? " (OT)" : "")}  shots {r.Box.Away.Shots}-{r.Box.Home.Shots}";

if (args.Length < 2) return Usage();
var sw = Stopwatch.StartNew();
switch (args[0])
{
    case "play":
    {
        var outDir = Opt(args, "--out") ?? Path.GetDirectoryName(Path.GetFullPath(args[1]))!;
        var o = PlayOne(args[1], outDir, !args.Contains("--no-record"));
        Console.WriteLine($"{Describe(o.Match.Setup, o.Result)}  {o.Match.Tick} ticks in {sw.Elapsed.TotalSeconds:0.00}s  hash {o.FinalHash:x16}");
        return 0;
    }
    case "batch":
    {
        var outDir = Opt(args, "--out");
        if (outDir == null) return Usage();
        var files = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).ToList();
        long ticks = 0;
        System.Threading.Tasks.Parallel.ForEach(files, f =>
        {
            var o = PlayOne(f, outDir, record: false);
            File.Copy(f, Path.Combine(outDir, Path.GetFileName(f)), overwrite: true);
            System.Threading.Interlocked.Add(ref ticks, o.Match.Tick);
        });
        Console.WriteLine($"Played {files.Count} games ({ticks} ticks) in {sw.Elapsed.TotalSeconds:0.0}s");
        return 0;
    }
    case "soak":
    {
        var games = int.Parse(Opt(args, "--games") ?? "1000");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var results = new Soak[games];
        System.Threading.Tasks.Parallel.For(0, games, k =>
        {
            var setup = ContractJson.ReadSetup(setups[k % setups.Count]);
            setup.Seed = (uint)(setup.Seed * 2654435761u + (uint)k * 40503u + 1);
            if (Opt(args, "--contact") is string much) setup.Rules.Sliders.Contact = double.Parse(much, System.Globalization.CultureInfo.InvariantCulture);
            results[k] = Soak.Play(setup);
        });
        var ok = results.Where(r => r.Error == null).ToList();
        double Mean(Func<Soak, double> f) => ok.Count == 0 ? 0 : ok.Average(f);
        Console.WriteLine($"Soaked {games} games in {sw.Elapsed.TotalSeconds:0.0}s");
        Console.WriteLine($"  stuck or failed      {results.Count(r => r.Error != null)}");
        foreach (var r in results.Where(r => r.Error != null).Take(5)) Console.WriteLine($"    seed {r.Seed}: {r.Error}");
        Console.WriteLine($"  too many men (½ s+) {ok.Sum(r => r.TooManyTicks)} in {ok.Count(r => r.TooManyTicks > 0)} games");
        foreach (var r in ok.Where(r => r.TooManyNote != null).Take(4)) Console.WriteLine($"    seed {r.Seed}: {r.TooManyNote}");
        Console.WriteLine($"  longest play without a whistle {ok.Max(r => r.LongestPlay):0}s (mean of game maxima {Mean(r => r.LongestPlay):0}s)");
        Console.WriteLine($"  stoppages/game       {Mean(r => r.Stoppages):0.0}");
        Console.WriteLine($"  offsides/game        {Mean(r => r.Offsides):0.00}   icings/game {Mean(r => r.Icings):0.00}");
        Console.WriteLine($"  penalties/game       {Mean(r => r.Penalties):0.00}   PP/team {Mean(r => r.PpOpps) / 2:0.00}   PIM/team {Mean(r => r.Pim) / 2:0.00}");
        Console.WriteLine($"  goals/game           {Mean(r => r.Goals):0.00}   shots/team {Mean(r => r.Shots) / 2:0.0}   OT {ok.Count(r => r.Overtime) / (double)Math.Max(1, ok.Count):P1}   SO {ok.Count(r => r.Shootout) / (double)Math.Max(1, ok.Count):P1}");
        foreach (var g in ok.SelectMany(r => r.Why).GroupBy(w => w).OrderBy(g => g.Key)) Console.WriteLine($"    {g.Key,-44} {g.Count() / (double)ok.Count:0.00}/game");
        Console.WriteLine($"  most shots by a team {ok.Max(r => r.MaxShots)} (games over 60: {ok.Count(r => r.MaxShots > 60)})");
        Console.WriteLine($"  shift F {Mean(r => r.ForwardShift):0.0}s   D {Mean(r => r.DefenceShift):0.0}s");
        return results.Any(r => r.Error != null) || ok.Any(r => r.TooManyTicks > 0) || ok.Any(r => r.MaxShots > 90) ? 1 : 0;
    }
    case "slot":
    {
        // Men with the puck in the slot: how many, and what they do with it.
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Take(int.Parse(Opt(args, "--games") ?? "48")).Select(f => File.ReadAllText(f)).ToList();
        int visits = 0, shot = 0, passed = 0, parked = 0, wait = 0; var gate = new object();
        System.Threading.Tasks.Parallel.ForEach(setups, json =>
        {
            var setup = ContractJson.ReadSetup(json); var ai = new TeamAI(setup); var m = new Match(setup); var input = new TickInput();
            int who = -1, since = 0, done = -1, v = 0, s = 0, p = 0, pk = 0, w = 0;
            while (!m.IsOver)
            {
                input.Clear(); ai.Produce(m, input); m.Step(input);
                var c = m.Phase == MatchPhase.Play ? m.Puck.Carrier : -1;
                var inSlot = c >= 0 && !m.Players[c].IsGoalie && Decisions.InSlot(m, m.Players[c]);
                if (!inSlot || c != who) (who, since) = (inSlot ? c : -1, m.Tick);
                if (!inSlot) { done = -1; continue; }
                if (done == c) continue;
                if (since == m.Tick) v++;
                if (m.Tick - since == CoreInfo.TickRate) pk++;
                var act = m.Players[c].Action;
                if (act == ActionKind.None) continue;
                done = c;
                if (ActionSpec.Of(act).IsShot) { s++; w += m.Tick - since; }
                else if (ActionSpec.Of(act).IsPass) p++;
            }
            lock (gate) { visits += v; shot += s; passed += p; parked += pk; wait += w; }
        });
        double n = setups.Count;
        Console.WriteLine($"slot: {visits / n:0} looks a game, {shot / n:0.0} shot after {wait / (double)Math.Max(1, shot) / CoreInfo.TickRate:0.00} s, {passed / n:0.0} passed, {parked / n:0.0} still there after a second");
        return 0;
    }
    case "habits":
    {
        // What a person watching sees: pucks left lying, the line given up, carriers standing still, where shots come from.
        var n = int.Parse(Opt(args, "--games") ?? "96");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var rs = new Habits[n];
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Habits.Play(setups[k % setups.Count], (uint)k, args.Contains("--person")));
        Habits.Print(rs);
        Console.WriteLine($"  ({n} games in {sw.Elapsed.TotalSeconds:0} s)");
        return 0;
    }
    case "dumps":
    {
        // Pucks dumped in: who gets them, and what the goalie does about it.
        var n = int.Parse(Opt(args, "--games") ?? "96");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var rs = new Dumps[n];
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Dumps.Play(setups[k % setups.Count], (uint)k, args.Contains("--person")));
        Dumps.Print(rs);
        Console.WriteLine($"  ({n} games in {sw.Elapsed.TotalSeconds:0} s)");
        return 0;
    }
    case "fouls":
    {
        // What gets called, and what sticks win from in front, beside and behind.
        var n = int.Parse(Opt(args, "--games") ?? "96");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var rs = new Fouls[n];
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Fouls.Play(setups[k % setups.Count], (uint)k, args.Contains("--person")));
        Fouls.Print(rs);
        Console.WriteLine($"  ({n} games in {sw.Elapsed.TotalSeconds:0} s)");
        return 0;
    }
    case "brawls":
    {
        // Fights: how many, over what, how they go and who wins. --often sets the league's slider.
        var n = int.Parse(Opt(args, "--games") ?? "96");
        var often = double.Parse(Opt(args, "--often") ?? "1", System.Globalization.CultureInfo.InvariantCulture);
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var rs = new Brawls[n];
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Brawls.Play(setups[k % setups.Count], (uint)k, often));
        Brawls.Print(rs);
        Console.WriteLine($"  ({n} games in {sw.Elapsed.TotalSeconds:0} s)");
        return 0;
    }
    case "hurt":
    {
        // Who gets hurt and from what, and how often a net comes off.
        var n = int.Parse(Opt(args, "--games") ?? "96");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var rs = new Hurt[n];
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Hurt.Play(setups[k % setups.Count], (uint)k, args.Contains("--person"), int.Parse(Opt(args, "--minutes") ?? "20"), Opt(args, "--sliders")));
        Hurt.Print(rs, args.Contains("--person"));
        Console.WriteLine($"  ({n} games in {sw.Elapsed.TotalSeconds:0} s)");
        return 0;
    }
    case "draws":
    {
        // Who wins faceoffs, and what a team does with the ones it wins in its own end.
        var n = int.Parse(Opt(args, "--games") ?? "96");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var rs = new Draws[n];
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Draws.Play(setups[k % setups.Count], (uint)k, args.Contains("--person")));
        Draws.Print(rs);
        Console.WriteLine($"  ({n} games in {sw.Elapsed.TotalSeconds:0} s)");
        return 0;
    }
    case "feel":
        // A person's skater next to the computer's: speed along the same way, and hits thrown from different distances.
        Feel.Print(Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToArray(), int.Parse(Opt(args, "--tries") ?? "200"), int.Parse(Opt(args, "--games") ?? "48"));
        return 0;
    case "skills":
        // What each career skill does to a game (or only those named: --only a,b).
        return Worth.Run(args[1], int.Parse(Opt(args, "--games") ?? "120"), Opt(args, "--only")?.Split(','), int.Parse(Opt(args, "--threads") ?? "14"));
    case "hits":
    {
        // How hard men meet, and what it does to them.
        var n = int.Parse(Opt(args, "--games") ?? "96");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var rs = new Hits[n];
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Hits.Play(setups[k % setups.Count], (uint)k, Opt(args, "--contact") is string much ? double.Parse(much, System.Globalization.CultureInfo.InvariantCulture) : (double?)null));
        Hits.Print(rs);
        Console.WriteLine($"  ({n} games in {sw.Elapsed.TotalSeconds:0} s)");
        return 0;
    }
    case "chances":
    {
        // Does the AI take what's there: clear ice, open men up the ice, loose pucks, and turning round when it's lost.
        var n = int.Parse(Opt(args, "--games") ?? "48");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        Chances.Causes = args.Contains("--causes");
        var rs = new Chances[n];
        System.Threading.Tasks.Parallel.For(0, n, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 3) }, k => rs[k] = Chances.Play(setups[k % setups.Count], (uint)k));
        Chances.Print(rs);
        return 0;
    }
    case "attack":
    {
        // Does the AI go for the net: what it does with a lane or a good shot, as a game is watched (or with both sides at a level).
        var n = int.Parse(Opt(args, "--games") ?? "48");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        Attack.Traces = int.Parse(Opt(args, "--trace") ?? "0");
        Attack.Stood = int.Parse(Opt(args, "--looks") ?? "0"); // where they all stood when somebody had one with time
        var rs = new Attack[n];
        System.Threading.Tasks.Parallel.For(0, n, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, k => rs[k] = Attack.Play(setups[k % setups.Count], (uint)k, Opt(args, "--level")));
        Attack.Print(rs);
        return 0;
    }
    case "turnovers":
    {
        // When the puck changes hands: who's back, and what comes of it.
        var n = int.Parse(Opt(args, "--games") ?? "48");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        if (args.Contains("--trace")) Turnovers.Trace = new List<string>();
        var rs = new Turnovers[n];
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Turnovers.Play(setups[k % setups.Count], (uint)k, args.Contains("--person")));
        if (Turnovers.Trace != null) Console.WriteLine(string.Join("\n", Turnovers.Trace));
        Turnovers.Print(rs);
        return 0;
    }
    case "goalies":
    {
        // Which gear stops shots, what comes off it, how he freezes it, and how he moves.
        var n = int.Parse(Opt(args, "--games") ?? "96");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        var rs = new Goalies[n];
        if (args.Contains("--trace"))
        {
            Goalies.Trace = new List<string>();
            for (var k = 0; k < n; k++) rs[k] = Goalies.Play(setups[k % setups.Count], (uint)k);
            Console.WriteLine(string.Join("\n", Goalies.Trace));
            return 0;
        }
        Goalies.Person = args.Contains("--person");
        if (args.Contains("--goals")) Goalies.Past = new List<string>();
        System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = Goalies.Play(setups[k % setups.Count], (uint)k));
        if (Goalies.Past != null) Console.WriteLine(string.Join("\n", Goalies.Past));
        Goalies.Print(rs);
        Console.WriteLine($"  ({n} games in {sw.Elapsed.TotalSeconds:0} s)");
        return 0;
    }
    case "shootout":
    {
        // How often a shootout attempt goes in (the NHL: just under a third), and how they end.
        var n = int.Parse(Opt(args, "--games") ?? "60");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        var ends = new System.Collections.Concurrent.ConcurrentBag<string>();
        System.Threading.Tasks.Parallel.For(0, n, k =>
        {
            var setup = ContractJson.ReadSetup(setups[k % setups.Count]);
            setup.Seed = setup.Seed * 2654435761u + (uint)k * 40503u + 1;
            var ai = new HockeyGM.Match.AI.TeamAI(setup);
            var m = new HockeyGM.Match.Sim.Match(setup);
            var input = new TickInput();
            for (var t = 0; t < 600; t++) { input.Clear(); ai.Produce(m, input); m.Step(input); }
            m.Home.Score = m.Away.Score = 0;
            m.StartShootout();
            var last = "";
            var kind = "";
            var seen = m.Events.Count;
            while (!m.IsOver)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
                for (; seen < m.Events.Count; seen++)
                    if (m.Events[seen] is { Type: "shootout", Text: "scores" or "stopped" } e) { ends.Add(e.Text + " " + last + " " + kind); kind = ""; }
                if (m.ShootoutShooter >= 0 && m.Players[m.ShootoutShooter].Action != ActionKind.None) kind = m.Players[m.ShootoutShooter].Action.ToString();
                last = (m.Shot.Active ? m.Shot.OnNet ? "on net" : "wide" : "no shot") + (m.Puck.Carrier < 0 ? "" : m.Players[m.Puck.Carrier].IsGoalie ? ", goalie has it" : ", carried");
            }
        });
        Console.WriteLine($"{ends.Count} attempts, {ends.Count(e => e.StartsWith("scores")) / (double)ends.Count:P0} in");
        foreach (var g in ends.GroupBy(e => e.Substring(e.LastIndexOf(' ') + 1))) Console.WriteLine($"  {g.Key}: {g.Count(e => e.StartsWith("scores")) / (double)g.Count():P0} of {g.Count()} in");
        foreach (var g in ends.GroupBy(e => e).OrderByDescending(g => g.Count())) Console.WriteLine($"  {g.Count(),4} {g.Key}");
        return 0;
    }
    case "pp":
    {
        var n = int.Parse(Opt(args, "--games") ?? "300");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        if (Opt(args, "--trace") is string seed)
        {
            var one = ContractJson.ReadSetup(setups[0]);
            one.Seed = uint.Parse(seed);
            PowerPlayScenario.Play(one, Opt(args, "--formation") ?? "1-3-1", Opt(args, "--kill") ?? "box", Console.WriteLine);
            return 0;
        }
        Console.WriteLine($"{"formation",-10} {"kill",-11} {"PP%",6} {"shots",6} {"att",6} {"sh%",6} {"set up",7} {"SHG",6} {"1T hit",11}  shots from");
        foreach (var formation in new[] { "umbrella", "1-3-1", "overload" })
        foreach (var kill in new[] { "box", "diamond", "aggressive" })
        {
            var rs = new PowerPlayScenario[n];
            System.Threading.Tasks.Parallel.For(0, n, k =>
            {
                var setup = ContractJson.ReadSetup(setups[k % setups.Count]);
                setup.Seed = (uint)(setup.Seed * 2654435761u + (uint)k * 40503u + 1);
                rs[k] = PowerPlayScenario.Play(setup, formation, kill);
            });
            var spots = rs.SelectMany(r => r.ShotsBySpot).GroupBy(x => x.Key).OrderByDescending(g => g.Sum(x => x.Value));
            Console.WriteLine($"{formation,-10} {kill,-11} {rs.Average(r => r.Goals),6:P1} {rs.Average(r => r.Shots),6:0.00} {rs.Average(r => r.Attempts),6:0.00} {rs.Sum(r => r.Goals) / (double)Math.Max(1, rs.Sum(r => r.Shots)),6:P1} {rs.Sum(r => r.SetUp) / rs.Sum(r => r.Seconds),7:P0} {rs.Average(r => r.ShortHandedGoals),6:P1} {rs.Average(r => r.OneTimed),5:0.00}/{rs.Average(r => r.OneTimers),-5:0.00}  "
                + string.Join(" ", spots.Select(g => $"{g.Key.ToString().Replace("Pp", "")} {g.Sum(x => x.Value) / (double)n:0.00}")));
            Console.WriteLine("    " + string.Join("  ", rs.SelectMany(r => r.Time).GroupBy(x => x.Key).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Sum(x => x.Value) / rs.Sum(r => r.Seconds):P0}")));
            if (args.Contains("--picks"))
            {
                Console.WriteLine("    spells: " + string.Join("  ", rs.SelectMany(r => r.Spells).GroupBy(x => x.Key).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Sum(x => x.Value) / (double)n:0.0}")));
                Console.WriteLine("    passer's odds -> made: " + string.Join("  ", Enumerable.Range(0, 5).Select(b => $"{b * 20}-{b * 20 + 20}%: {rs.Sum(r => r.Reads[b].Made) / (double)Math.Max(1, rs.Sum(r => r.Reads[b].Tried)):P0} of {rs.Sum(r => r.Reads[b].Tried)}")));
                Console.WriteLine("    passes: " + string.Join("  ", rs.SelectMany(r => r.Passes).GroupBy(x => x.Key).OrderByDescending(g => g.Sum(x => x.Value)).Take(24).Select(g => $"[{g.Key}] {g.Sum(x => x.Value) / (double)n:0.00}")));
                Console.WriteLine("    zone lost: " + string.Join("  ", rs.SelectMany(r => r.Ends).GroupBy(x => x.Key).OrderByDescending(g => g.Sum(x => x.Value)).Take(14).Select(g => $"[{g.Key}] {g.Sum(x => x.Value) / (double)n:0.00}")));
            }
            if (args.Contains("--picks"))
                Console.WriteLine("    " + string.Join("  ", rs.SelectMany(r => r.Picks).GroupBy(x => x.Key).OrderByDescending(g => g.Sum(x => x.Value)).Select(g => $"{g.Key} {g.Sum(x => x.Value) / (double)n:0.0}")));
        }
        return 0;
    }
    case "tactics":
    {
        // Each tactic against the default, the same roster on both sides, half the games at each end.
        var n = int.Parse(Opt(args, "--games") ?? "100");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        Console.WriteLine($"{"tactic",-22} {"goals for",9} {"against",8} {"shots for",9} {"against",8}  points %");
        foreach (var (kind, value) in new[] { ("offense", "cycle"), ("offense", "crash"), ("offense", "perimeter"), ("offense", "rush"), ("forecheck", "aggressive"), ("forecheck", "trap") })
        {
            if (Opt(args, "--only") is string only && !only.Split(',').Contains(value)) continue;
            var rs = new (double Gf, double Ga, double Sf, double Sa, double Pts)[n];
            System.Threading.Tasks.Parallel.For(0, n, k =>
            {
                var setup = ContractJson.ReadSetup(setups[k % setups.Count]);
                setup.Seed = (uint)(setup.Seed * 2654435761u + (uint)k * 40503u + 1);
                var twin = ContractJson.ReadSetup(setups[k % setups.Count]);
                var (from, to) = k / setups.Count % 2 == 0 ? (twin.Home, setup.Away) : (twin.Away, setup.Home);
                for (var i = 0; i < Math.Min(from.Players.Count, to.Players.Count); i++)
                {
                    // Same men, same order: only the tactics differ.
                    var a = from.Players.Where(p => (p.Goalie != null) == (to.Players[i].Goalie != null) && (p.Pos == "D") == (to.Players[i].Pos == "D")).ToList();
                    var b = to.Players.Where(p => (p.Goalie != null) == (to.Players[i].Goalie != null) && (p.Pos == "D") == (to.Players[i].Pos == "D")).ToList();
                    var j = b.IndexOf(to.Players[i]);
                    if (j >= a.Count) continue;
                    to.Players[i].Skater = a[j].Skater;
                    to.Players[i].Goalie = a[j].Goalie;
                }
                foreach (var t in new[] { setup.Home.Tactics, setup.Away.Tactics }) { t.Offense = "cycle"; t.Forecheck = "balanced"; t.Pp = "umbrella"; t.Pk = "box"; }
                var mine = k % 2 == 0 ? Side.Home : Side.Away;
                var tactics = (mine == Side.Home ? setup.Home : setup.Away).Tactics;
                if (kind == "offense") tactics.Offense = value; else tactics.Forecheck = value;
                var o = MatchRunner.Play(setup, Sources(setup), null);
                var (me, them) = mine == Side.Home ? (o.Match.Home, o.Match.Away) : (o.Match.Away, o.Match.Home);
                rs[k] = (me.Score, them.Score, me.Shots, them.Shots, me.Score > them.Score ? 1 : 0);
            });
            Console.WriteLine($"{kind + " " + value,-22} {rs.Average(r => r.Gf),9:0.00} {rs.Average(r => r.Ga),8:0.00} {rs.Average(r => r.Sf),9:0.0} {rs.Average(r => r.Sa),8:0.0}  {rs.Average(r => r.Pts):P0} wins");
        }
        return 0;
    }
    case "person":
    {
        // A scripted person on the home side at each difficulty, and the same games with no person in them.
        var n = int.Parse(Opt(args, "--games") ?? "100");
        var setups = Directory.GetFiles(args[1], "*.setup.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToList();
        if (setups.Count == 0) return Usage();
        double? Dial(string name) => Opt(args, name) is string v ? double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : (double?)null;
        void Tip(Sliders on) => (on.Opponents, on.OpponentGoalie, on.Teammates, on.AimHelp, on.Nets) = (Dial("--opponents"), Dial("--goalie"), Dial("--teammates"), Dial("--aim"), Dial("--nets"));
        Console.WriteLine($"{"level",-10} {"goals for",9} {"against",8} {"shots for",9} {"against",8} {"wins",6} {"sh% for",8} {"against",8} {"open/look",10} {"nobody",7}   theirs");
        foreach (var level in Opt(args, "--level") is string only ? new[] { only } : new[] { "(no person)" }.Concat(Difficulty.All.Select(d => d.Name)).ToArray())
        {
            var rs = new PersonGame[n];
            System.Threading.Tasks.Parallel.For(0, n, k => rs[k] = PersonGame.Play(setups[k % setups.Count], level == "(no person)" ? null : level, (uint)k, Tip));
            double Sum(Func<PersonGame, double> f) => rs.Sum(f);
            var line = $"{level,-10} {Sum(r => r.Gf) / n,9:0.00} {Sum(r => r.Ga) / n,8:0.00} {Sum(r => r.Sf) / n,9:0.0} {Sum(r => r.Sa) / n,8:0.0} {Sum(r => r.Gf > r.Ga ? 1 : 0) / n,6:P0} {Sum(r => r.Gf) / Sum(r => r.Sf),8:P1} {Sum(r => r.Ga) / Sum(r => r.Sa),8:P1}";
            if (level != "(no person)") line += $" {Sum(r => r.Open) / Sum(r => r.Looks),10:0.00} {Sum(r => r.Nobody) / Sum(r => r.Looks),7:P0}   {Sum(r => r.AiOpen) / Sum(r => r.AiLooks):0.00} {Sum(r => r.AiNobody) / Sum(r => r.AiLooks):P0}   called off {Sum(r => r.Called) / n:P0}, energy {Sum(r => r.Energy) / n:0.00}";
            Console.WriteLine(line);
        }
        return 0;
    }
    case "friend":
    {
        var root = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath("match/contract/match.schema.json")))!;
        var setup = ContractJson.ReadSetup(File.ReadAllText(Path.Combine(root, "fixtures", "game-243.setup.json")));
        setup.Rules.PeriodSeconds = 60;
        return Friend.Play(args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null, Path.Combine(root, "unity", "ProjectSettings", "ProjectSettings.asset"), setup, Opt(args, "--name") ?? "Sam", !args.Contains("--relay-only"), double.Parse(Opt(args, "--seconds") ?? "3600", System.Globalization.CultureInfo.InvariantCulture));
    }
    case "release":
        return Shipping.Make(args[1], Opt(args, "--out")!);
    case "between":
        return Shipping.Between(args[1], args[2]);
    case "copies":
        File.WriteAllText(args[1], Copies.Write());
        return 0;
    case "design":
    {
        DesignSheet.Write(args[1], Opt(args, "--parts")!, Opt(args, "--wear") ?? "home", Opt(args, "--out")!);
        return 0;
    }
    case "verify":
    {
        using var f = File.OpenRead(args[1]);
        try
        {
            var o = MatchRunner.Replay(f);
            Console.WriteLine($"OK: {o.Match.Tick} ticks replay exactly. {Describe(o.Match.Setup, o.Result)}");
            return 0;
        }
        catch (UnfinishedGameException e)
        {
            Console.WriteLine($"OK: {e.Message}");
            return 0;
        }
        catch (ReplayMismatchException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
    case "sounds":
    {
        // Every sound as a .wav to listen to, and its figures.
        Directory.CreateDirectory(args[1]);
        Console.WriteLine($"{"sound",-10} {"secs",6} {"peak",6} {"rms",6} {"pitch",7}  made in ms");
        foreach (var x in HockeyGM.Match.Sound.SoundBank.All)
        {
            var t0 = sw.ElapsedMilliseconds;
            var d = HockeyGM.Match.Sound.SoundBank.Make(x);
            var took = sw.ElapsedMilliseconds - t0;
            using (var w = new BinaryWriter(File.Create(Path.Combine(args[1], x + ".wav"))))
            {
                const int rate = HockeyGM.Match.Sound.Synth.Rate;
                w.Write("RIFF"u8.ToArray()); w.Write(36 + d.Length * 2); w.Write("WAVEfmt "u8.ToArray()); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write("data"u8.ToArray()); w.Write(d.Length * 2);
                foreach (var v in d) w.Write((short)(Math.Clamp(v, -1, 1) * 32767));
            }
            var turns = 0;
            for (var i = 1; i < d.Length; i++) if (d[i - 1] < 0 && d[i] >= 0) turns++;
            Console.WriteLine($"{x,-10} {d.Length / 44100.0,6:0.00} {d.Max(v => Math.Abs(v)),6:0.00} {Math.Sqrt(d.Average(v => (double)v * v)),6:0.000} {turns / (d.Length / 44100.0),7:0}  {took}");
        }
        return 0;
    }
    default:
        return Usage();
}

/// <summary>One soak game's figures: anything stuck or illegal, and the rules counts.</summary>
sealed class Soak
{
    public uint Seed;
    public string? Error, TooManyNote;
    public readonly List<string> Why = new List<string>();
    public int MaxShots, TooManyTicks, Stoppages, Offsides, Icings, Penalties, PpOpps, Pim, Goals, Shots;
    public double LongestPlay, ForwardShift, DefenceShift;
    public bool Overtime, Shootout;

    public static Soak Play(MatchSetup setup)
    {
        var s = new Soak { Seed = setup.Seed };
        try
        {
            var m = new HockeyGM.Match.Sim.Match(setup);
            var ai = new TeamAI(setup);
            var input = new TickInput();
            var playRun = 0;
            var prevPos = new HockeyGM.Match.Maths.Vec2[m.Players.Count];
            var tooMany = new int[2];
            var prevDelayed = (Side?)null;
            while (!m.IsOver)
            {
                if (m.Tick >= MatchRunner.MaxTicks) throw new InvalidOperationException($"stuck at tick {m.Tick}, phase {m.Phase}");
                input.Clear();
                ai.Produce(m, input);
                var wasPlay = m.Phase == MatchPhase.Play;
                var prevCarrier = m.Puck.Carrier;
                for (var i = 0; i < prevPos.Length; i++) prevPos[i] = m.Players[i].Position;
                m.Step(input);
                if (m.Phase == MatchPhase.Play) playRun++;
                else
                {
                    if (wasPlay)
                    {
                        s.Stoppages++;
                        if (m.Stoppage == StoppageReason.Icing) s.Why.Add("icing after " + (ai.LastPick[m.Puck.LastTouch] ?? "no pick"));
                        if (m.Stoppage == StoppageReason.Offside) {
                            var fr = new AttackFrame(m.AttackSign(m.Players[m.Puck.LastTouch].Side));
                            var off = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side == m.Players[m.Puck.LastTouch].Side && fr.U(prevPos[q.Index]) > HockeyGM.Match.Sim.Match.ZoneEdge && q.Index != prevCarrier).OrderByDescending(q => fr.U(prevPos[q.Index])).FirstOrDefault();
                            if (off != null) s.Why.Add($"  offside man {ai.Brain(off.Side).RoleOf(off.Index)}{(off.Changing ? " changing" : "")} {(fr.U(prevPos[off.Index]) - HockeyGM.Match.Sim.Match.ZoneEdge < 3 ? "just over" : "deep")}");
                        }
                        if (m.Stoppage == StoppageReason.Offside) s.Why.Add(prevDelayed != null ? "offside: delayed, then touched" : prevCarrier >= 0 ? "offside: carried in" : "offside: passed in");
                    }
                    playRun = 0;
                }
                s.LongestPlay = Math.Max(s.LongestPlay, playRun / (double)CoreInfo.TickRate);
                if (m.Phase != MatchPhase.Play) continue;
                if (prevDelayed == null && m.DelayedOffside != null) s.Why.Add("delayed offside starts after " + (ai.LastPick[m.Puck.LastTouch] ?? "no pick"));
                prevDelayed = m.DelayedOffside;
                foreach (var side in new[] { Side.Home, Side.Away })
                {
                    var n = m.OnIce(side).Count(p => !p.IsGoalie && !p.Changing); // a man skating off is legal while he stays out of the play
                    // A tick's lag as a penalty runs out is the bench reacting; half a second is too many men.
                    tooMany[(int)side] = n > m.SkatersAllowed(side) ? tooMany[(int)side] + 1 : 0;
                    if (tooMany[(int)side] == CoreInfo.TickRate / 2 && s.TooManyTicks++ == 0)
                    {
                        var t = m.Team(side);
                        s.TooManyNote = $"tick {m.Tick} {side} {n}>{m.SkatersAllowed(side)} pulled {t.GoaliePulled} goalieOn {m.Players[t.Goalie].OnIce} box {t.Box.Count} shortBy {t.ShortBy} period {m.Period} " +
                            string.Join(" ", m.OnIce(side).Where(p => !p.IsGoalie).Select(p => $"#{p.Index}{p.Setup.Pos}{(p.Changing ? "c" : "")}@{p.Position}"));
                    }
                }
            }
            s.Offsides = m.Home.Offsides + m.Away.Offsides;
            s.Icings = m.Home.Icings + m.Away.Icings;
            s.Penalties = m.PenaltyEvents.Count;
            s.PpOpps = m.Home.PpOpps + m.Away.PpOpps;
            s.Pim = m.Home.Pim + m.Away.Pim;
            s.Goals = m.GoalEvents.Count;
            s.Shots = m.Home.Shots + m.Away.Shots;
            s.MaxShots = Math.Max(m.Home.Shots, m.Away.Shots);
            s.Overtime = m.Period > setup.Rules.Periods;
            s.Shootout = m.ShootoutScore.HomeTaken > 0;
            double Mean(bool d)
            {
                var ps = m.Players.Where(p => !p.IsGoalie && (p.Setup.Pos == "D") == d && p.Shifts > 0).ToList();
                return ps.Count == 0 ? 0 : ps.Sum(p => p.IceTicks) / (double)ps.Sum(p => p.Shifts) / CoreInfo.TickRate;
            }
            s.ForwardShift = Mean(false);
            s.DefenceShift = Mean(true);
        }
        catch (Exception e)
        {
            s.Error = e.Message;
        }
        return s;
    }
}

/// <summary>One game with a scripted person on the home side (or nobody), from the home side's view.</summary>
sealed class PersonGame
{
    public double Called, Energy, Gf, Ga, Sf, Sa, Looks, Open, Nobody, AiLooks, AiOpen, AiNobody;

    public static PersonGame Play(string json, string? level, uint k, Action<Sliders> tip)
    {
        var setup = ContractJson.ReadSetup(json);
        setup.Seed = setup.Seed * 2654435761u + k * 40503u + 1;
        setup.ControlledSide = level == null ? null : "home";
        if (level != null) setup.Difficulty = level;
        tip(setup.Rules.Sliders);
        var ai = new TeamAI(setup);
        var person = level == null ? null : new HockeyGM.Match.Scripted.ScriptedPerson(ai, Side.Home, setup.Seed);
        var o = MatchRunner.Play(setup, new IInputSource[] { (IInputSource?)person ?? ai });
        var g = new PersonGame { Gf = o.Match.Home.Score, Ga = o.Match.Away.Score, Sf = o.Match.Home.Shots, Sa = o.Match.Away.Shots };
        if (person == null) return g;
        (g.Looks, g.Open, g.Nobody) = (person.Looks, person.OpenMates, person.LooksWithNobody);
        (g.Called, g.Energy) = (person.CalledOffTicks / (double)person.Ticks, person.EnergySum / person.Ticks);
        (g.AiLooks, g.AiOpen, g.AiNobody) = (person.AiLooks, person.AiOpenMates, person.AiLooksWithNobody);
        return g;
    }
}
