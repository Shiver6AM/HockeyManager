using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace HockeyGM.Match.Upkeep
{
    /// <summary>
    /// The new version in the old one's place. A program can't replace itself while it runs, so the new version does it, from the folder it was put
    /// together in, once the old one has closed. The slow part (copying) comes first; then files only change names, and if one won't, all of them go back.
    /// Nothing is touched that wasn't on the old version's list or isn't on the new one's.
    /// </summary>
    public static class Swap
    {
        /// <summary>An update's own folder, inside the game's: nothing else is ever put there.</summary>
        public const string Folder = "HockeyGM_Update";
        /// <summary>In it: the whole new version, its list, and the old version's list as far as its files are what they should be.</summary>
        public const string New = "new", NextList = "next.files", LastList = "last.files";
        private const string Ready = "ready", Old = "old";

        /// <summary>The game's folder, if this is a new version running from where it was put together; else null.</summary>
        public static string? GameOf(string running)
        {
            var here = new DirectoryInfo(running);
            return here.Name == New && here.Parent?.Name == Folder && here.Parent.Parent is { } game && File.Exists(Path.Combine(here.Parent.FullName, NextList)) ? game.FullName : null;
        }

        /// <param name="patience">How long to keep trying a file something else has open (a virus checker, say).</param>
        public static void Go(string game, double patience = 15)
        {
            var update = Path.Combine(game, Folder);
            var next = Manifest.Read(File.ReadAllText(Path.Combine(update, NextList)));
            var last = ListAt(Path.Combine(update, LastList))?.Files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase) ?? new Dictionary<string, Manifest.Entry>();
            var wanted = new HashSet<string>(next.Files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
            var changed = next.Files.Where(f => !(last.TryGetValue(f.Path, out var was) && was.Sha == f.Sha && new FileInfo(In(game, f.Path)) is { Exists: true } i && i.Length == f.Length)).ToList();

            foreach (var folder in new[] { Ready, Old })
                if (Directory.Exists(Path.Combine(update, folder))) Directory.Delete(Path.Combine(update, folder), true);
            foreach (var f in changed)
            {
                var to = In(Path.Combine(update, Ready), f.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(In(Path.Combine(update, New), f.Path), to);
            }

            Directory.CreateDirectory(Path.Combine(update, Old)); // (from here on, a stop is an interruption)
            var done = new Stack<(string From, string To)>();
            void Move(string from, string to)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                Patiently(() => File.Move(from, to), patience);
                done.Push((from, to));
            }
            void Away(string path)
            {
                if (File.Exists(In(game, path))) Move(In(game, path), In(Path.Combine(update, Old), path));
            }
            try
            {
                foreach (var f in changed)
                {
                    Away(f.Path);
                    Move(In(Path.Combine(update, Ready), f.Path), In(game, f.Path));
                }
                foreach (var gone in last.Keys.Where(p => !wanted.Contains(p))) Away(gone);
                Away(Manifest.ListName);
                Move(Path.Combine(update, NextList), Path.Combine(game, Manifest.ListName));
            }
            catch
            {
                while (done.Count > 0)
                {
                    var (from, to) = done.Pop();
                    Patiently(() => File.Move(to, from), patience);
                }
                Directory.Delete(Path.Combine(update, Old), true);
                File.Delete(Path.Combine(update, NextList));
                throw;
            }
        }

        /// <summary>The computer went off in the middle of it: some files are the new version's and some the old one's. The new version is still whole, so it can be done again.</summary>
        public static bool Interrupted(string game) => File.Exists(Path.Combine(game, Folder, NextList)) && Directory.Exists(Path.Combine(game, Folder, Old));

        /// <summary>What an update left behind, gone. The new version may still be closing, so it's tried for a while.</summary>
        public static bool Clean(string game, double patience = 20)
        {
            var update = Path.Combine(game, Folder);
            if (!Directory.Exists(update)) return true;
            try
            {
                Patiently(() => Directory.Delete(update, true), patience);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>A list that's on the disk, or null if there's none or it makes no sense.</summary>
        public static Manifest? ListAt(string path)
        {
            try
            {
                return File.Exists(path) ? Manifest.Read(File.ReadAllText(path)) : null;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        internal static string In(string folder, string path) => Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));

        private static void Patiently(Action what, double patience)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
                try
                {
                    what();
                    return;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException && clock.Elapsed.TotalSeconds < patience)
                {
                    Thread.Sleep(100);
                }
        }
    }
}
