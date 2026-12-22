using System.Diagnostics;
using HockeyGM.Season;

// The season engine without Unity. See season/README.md; the usual way in is `npm run season:check`.
//
//   season-harness reference <reference.txt>     check the arithmetic
//   season-harness roundtrip <league.json...>    read each document and write it back beside it as <name>.out
//   season-harness games <league.json...>        play each one's schedule and write what happened beside it as <name>.games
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
    default:
        Console.Error.WriteLine("season-harness reference <reference.txt> | roundtrip <league.json...> | games <league.json...>");
        return 2;
}
