// Headless match runner.
//
//   play   <setup.json> [--out <dir>] [--no-record]   play one game: writes <name>.result.json and <name>.hgmr
//   batch  <dir of *.setup.json> --out <dir>          play every setup; copies each setup beside its result for check-match
//   verify <recording.hgmr>                           replay a recording and check every tick's state hash
//
// Inputs: the team AI skates both teams (stage 5); PlaceholderDirector still supplies the shots
// and goals until puck decisions exist (stage 6).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;

static int Usage()
{
    Console.Error.WriteLine("usage: match-harness play <setup.json> [--out dir] [--no-record] | batch <dir> --out <dir> | verify <file.hgmr>");
    return 2;
}

static string? Opt(string[] a, string name)
{
    var i = Array.IndexOf(a, name);
    return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
}

static IReadOnlyList<IInputSource> Sources(MatchSetup s) => new IInputSource[] { new TeamAI(s), new PlaceholderDirector(s.Seed) };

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
        foreach (var f in files)
        {
            var o = PlayOne(f, outDir, record: false);
            File.Copy(f, Path.Combine(outDir, Path.GetFileName(f)), overwrite: true);
            ticks += o.Match.Tick;
        }
        Console.WriteLine($"Played {files.Count} games ({ticks} ticks) in {sw.Elapsed.TotalSeconds:0.0}s");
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
        catch (ReplayMismatchException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
    default:
        return Usage();
}
