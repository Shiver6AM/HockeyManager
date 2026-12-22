using System.Diagnostics;
using HockeyGM.Season;

// The season engine without Unity. See season/README.md; the usual way in is `npm run season:check`.
//
//   season-harness reference <reference.txt>     check the arithmetic
//   season-harness roundtrip <league.json...>    read each document and write it back beside it as <name>.out
//   season-harness games <league.json...>        play each one's schedule and write what happened beside it as <name>.games
//   season-harness calibrate <folder> <n>        play a season of n new leagues and write them there, for tools/calibrate.ts
//   season-harness years <file> <spec> [step]    play a league's years (ReferenceYears.cs) and write each step's hash, or one step's text
switch (args.FirstOrDefault())
{
    case "reference" when args.Length == 2:
    {
        var wrong = Reference.Check(File.ReadAllText(args[1]), out var checks);
        foreach (var line in wrong.Take(20)) Console.WriteLine(line);
        Console.WriteLine($"{checks - wrong.Count} of {checks} answers agree");
        return wrong.Count == 0 && checks > 0 ? 0 : 1;
    }
    case "roundtrip" when args.Length > 1:
    {
        var ok = true;
        foreach (var path in args.Skip(1))
        {
            var clock = Stopwatch.StartNew();
            var league = LeagueFile.Parse(LeagueFile.Unpack(File.ReadAllBytes(path)), out var notes);
            var read = clock.ElapsedMilliseconds;
            File.WriteAllText(path + ".out", LeagueFile.ToJson(league));
            Console.WriteLine($"{Path.GetFileName(path)}: read in {read} ms, written in {clock.ElapsedMilliseconds - read} ms");
            foreach (var note in notes.Take(10)) Console.WriteLine($"  {note}");
            ok &= notes.Count == 0;
        }
        return ok ? 0 : 1;
    }
    case "games" when args.Length > 1:
    {
        Parallel.ForEach(args.Skip(1), path =>
        {
            var league = LeagueFile.Load(File.ReadAllBytes(path));
            var clock = Stopwatch.StartNew();
            using var file = new StreamWriter(path + ".games");
            foreach (var (name, text) in ReferenceSeason.Play(league)) file.Write($"{name}\t{text}\n");
            Console.WriteLine($"{Path.GetFileName(path)}: {league.Schedule.Count} games in {clock.Elapsed.TotalSeconds:0.0} s");
        });
        return 0;
    }
    case "years" when args.Length is 3 or 4:
    {
        using var file = new StreamWriter(args[1]);
        foreach (var (name, text) in ReferenceYears.Play(args[2]))
            if (args.Length == 3) file.Write($"{name}\t{Rng.HashString(text)}\n");
            else if (name == args[3])
            {
                file.Write(text);
                break;
            }
        return 0;
    }
    case "calibrate" when args.Length == 3:
    {
        Parallel.For(0, int.Parse(args[2]), i =>
        {
            var league = LeagueMaker.Generate(new NewLeague { Seed = 1000 + i }, 2026);
            LeagueYear.ToEndOfSeason(league);
            File.WriteAllText(Path.Combine(args[1], $"{i}.json"), LeagueFile.ToJson(league));
        });
        return 0;
    }
    default:
        Console.Error.WriteLine("season-harness reference <reference.txt> | roundtrip <league.json...> | games <league.json...> | calibrate <folder> <n> | years <file> <spec> [step]");
        return 2;
}
