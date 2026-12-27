using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HockeyGM.Match.Career
{
    /// <summary>A career's clips on disk, beside its save. The best stay for as long as the career does; the coach's go when there's another game.</summary>
    public sealed class ReelShelf
    {
        /// <summary>This many of his own, at about 50 KB each.</summary>
        public const int Most = 60;
        /// <summary>And of every year at least these.</summary>
        public const int OfAYear = 2;
        private const string Ending = ".clip";

        private readonly string _folder;

        public ReelShelf(string folder) => _folder = folder;

        private IEnumerable<string> Files => Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*" + Ending) : Array.Empty<string>();

        /// <summary>Everything that's kept, the newest first. One that can't be read is left out.</summary>
        public List<(string File, ClipInfo Info)> List()
        {
            var all = new List<(string File, ClipInfo Info)>();
            foreach (var f in Files)
                try
                {
                    using var s = File.OpenRead(f);
                    all.Add((f, Clip.ReadInfo(s)));
                }
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is FormatException)
                {
                }
            return all.OrderByDescending(x => x.Info.Season).ThenByDescending(x => x.Info.Day).ThenByDescending(x => x.Info.Period).ThenByDescending(x => x.Info.Second).ToList();
        }

        /// <summary>What a game left. The coach's from the one before go, and the least of his own when there are too many.</summary>
        public void Keep(IReadOnlyList<Clip> clips)
        {
            foreach (var (file, _) in List().Where(x => Reel.IsTheCoachs(x.Info.Kind))) File.Delete(file);
            foreach (var c in clips)
            {
                var name = Path.Combine(_folder, $"reel-{c.Info.Season}-{c.Info.Day:000}-{c.Info.At}{(Reel.IsTheCoachs(c.Info.Kind) ? "-coach" : "")}");
                using (var s = File.Create(name + ".new")) c.Write(s);
                if (File.Exists(name + Ending)) File.Delete(name + Ending);
                File.Move(name + ".new", name + Ending);
            }
            var his = List().Where(x => !Reel.IsTheCoachs(x.Info.Kind)).ToList();
            // (List has the newest first, so of two worth the same the older goes. The best of every year stay, whatever comes after: they're the
            // film of it all, when it's over.)
            var years = new HashSet<string>(his.GroupBy(x => x.Info.Season).SelectMany(y => y.OrderByDescending(x => x.Info.Worth).Take(OfAYear)).Select(x => x.File));
            foreach (var (file, _) in his.OrderByDescending(x => x.Info.Worth).Skip(Most)) if (!years.Contains(file)) File.Delete(file);
        }

        public static Clip Open(string file)
        {
            using var s = File.OpenRead(file);
            return Clip.Read(s);
        }
    }
}
