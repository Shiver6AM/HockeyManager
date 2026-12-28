using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace HockeyGM.Match.Upkeep
{
    /// <summary>
    /// What a version of the game is made of: every file with its SHA-256 and the pieces it's put together from, and where each piece is in the
    /// one big file they're all packed into (<see cref="PackName"/>). A release on GitHub has both, beside the zip for whoever has no game yet.
    /// </summary>
    public sealed class Manifest
    {
        public const string ListName = "HockeyGM.files", PackName = "HockeyGM.pack";
        private const string Mark = "hockey-gm-files 1";
        /// <summary>No version is anywhere near this big, and a list that says so isn't believed.</summary>
        private const long MostBytes = 4L << 30;

        public sealed class Piece
        {
            public string Name = "";
            /// <summary>Its length, and where it is in the pack and how long there.</summary>
            public int Length, Packed;
            public long At;
        }

        public sealed class Entry
        {
            public string Path = "", Sha = "";
            public long Length;
            public List<int> Pieces = new List<int>();
        }

        public string Version = "";
        /// <summary>What's started: the game itself.</summary>
        public string Exe = "";
        public readonly List<Piece> Pieces = new List<Piece>();
        public readonly List<Entry> Files = new List<Entry>();

        // ------------------------------------------------------------------ making one

        /// <summary>Not part of the game: what Unity says isn't to be shipped, and an update's own things.</summary>
        public static bool Ships(string path) =>
            path.IndexOf("DoNotShip", StringComparison.OrdinalIgnoreCase) < 0 && path.IndexOf("BackUpThisFolder", StringComparison.OrdinalIgnoreCase) < 0 && !path.StartsWith(Swap.Folder + "/", StringComparison.OrdinalIgnoreCase) && !string.Equals(path, ListName, StringComparison.OrdinalIgnoreCase);

        /// <summary>Every file under a folder that ships, by its path with forward slashes, in order.</summary>
        public static List<string> Under(string folder)
        {
            var root = System.IO.Path.GetFullPath(folder).TrimEnd('/', '\\');
            return Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(f => f.Substring(root.Length + 1).Replace('\\', '/')).Where(Ships).OrderBy(f => f, StringComparer.Ordinal).ToList();
        }

        /// <summary>Cut a build up, and write its pieces to the pack.</summary>
        public static Manifest Make(string build, string exe, string version, Stream pack)
        {
            var m = new Manifest { Version = version, Exe = exe };
            var paths = Under(build);
            var cut = new (Entry File, List<(string Name, byte[]? Packed, int Length)> Pieces)[paths.Count];
            var seen = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
            Parallel.For(0, paths.Count, k =>
            {
                using var sha = SHA256.Create();
                using var f = File.OpenRead(System.IO.Path.Combine(build, paths[k]));
                var list = new List<(string, byte[]?, int)>();
                foreach (var (data, from, length) in Upkeep.Pieces.Of(f))
                {
                    sha.TransformBlock(data, from, length, null, 0);
                    var name = Upkeep.Pieces.Name(data, from, length);
                    list.Add((name, seen.TryAdd(name, true) ? Upkeep.Pieces.Pack(data, from, length) : null, length));
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                cut[k] = (new Entry { Path = paths[k], Sha = Upkeep.Pieces.Hex(sha.Hash!), Length = f.Length }, list);
            });
            var number = new Dictionary<string, int>();
            foreach (var (_, list) in cut)
                foreach (var (name, packed, length) in list)
                    if (packed != null)
                    {
                        number[name] = m.Pieces.Count;
                        m.Pieces.Add(new Piece { Name = name, Length = length, Packed = packed.Length, At = pack.Position });
                        pack.Write(packed, 0, packed.Length);
                    }
            foreach (var (file, list) in cut)
            {
                file.Pieces.AddRange(list.Select(p => number[p.Name]));
                m.Files.Add(file);
            }
            return m;
        }

        // ------------------------------------------------------------------ written and read

        public string Write()
        {
            var w = new System.Text.StringBuilder();
            string N(long n) => n.ToString(CultureInfo.InvariantCulture);
            w.Append(Mark).Append('\n').Append(Version).Append('\n').Append(Exe).Append('\n').Append(N(Pieces.Count)).Append('\n');
            // (They're packed one after another, so where each is follows from the lengths.)
            foreach (var p in Pieces) w.Append(p.Name).Append(' ').Append(N(p.Length)).Append(' ').Append(N(p.Packed)).Append('\n');
            foreach (var f in Files) w.Append(f.Sha).Append(' ').Append(N(f.Length)).Append(' ').Append(string.Join(",", f.Pieces.Select(i => N(i)))).Append(' ').Append(f.Path).Append('\n');
            return w.ToString();
        }

        /// <summary>A list as it came from the internet. Anything in it that can't be right throws <see cref="InvalidDataException"/>.</summary>
        public static Manifest Read(string text)
        {
            Exception Bad(string what) => new InvalidDataException("The list of files can't be right: " + what);
            var lines = text.Split('\n');
            if (lines.Length < 6 || lines[0] != Mark) throw Bad("it's another kind of file");
            long N(string s, long most) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= most ? n : throw Bad("a number");
            string Name(string s, int length) => s.Length == length && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ? s : throw Bad("a name");
            var m = new Manifest { Version = lines[1], Exe = lines[2] };
            var pieces = (int)N(lines[3], 1 << 20);
            if (lines.Length < 5 + pieces || lines[lines.Length - 1] != "") throw Bad("it's cut short");
            var at = 0L;
            for (var i = 0; i < pieces; i++)
            {
                var x = lines[4 + i].Split(' ');
                if (x.Length != 3) throw Bad("a piece");
                var p = new Piece { Name = Name(x[0], 32), Length = (int)N(x[1], Upkeep.Pieces.Most), Packed = (int)N(x[2], 2 * Upkeep.Pieces.Most), At = at };
                m.Pieces.Add(p);
                at += p.Packed;
            }
            var whole = 0L;
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 4 + pieces; i < lines.Length - 1; i++)
            {
                var x = lines[i].Split(new[] { ' ' }, 4);
                if (x.Length != 4 || !Safe(x[3]) || !paths.Add(x[3])) throw Bad("a file");
                var f = new Entry { Sha = Name(x[0], 64), Length = N(x[1], MostBytes), Path = x[3] };
                if (x[2] != "") f.Pieces.AddRange(x[2].Split(',').Select(n => (int)N(n, pieces - 1)));
                if (f.Pieces.Sum(n => (long)m.Pieces[n].Length) != f.Length || (whole += f.Length) > MostBytes) throw Bad("a file's length");
                m.Files.Add(f);
            }
            if (!paths.Contains(m.Exe) || m.Exe.Contains('/') || !m.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw Bad("there's no game in it");
            return m;
        }

        private static readonly string[] Reserved = { "con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9" };

        /// <summary>A path that stays inside the game's folder, and is what it looks like on Windows.</summary>
        public static bool Safe(string path)
        {
            if (path.Length is 0 or > 200 || !Ships(path)) return false;
            foreach (var part in path.Split('/'))
            {
                if (part.Length == 0 || part.Trim() != part || part.EndsWith(".", StringComparison.Ordinal)) return false;
                if (part.Any(c => c < ' ' || c > '~' || "\\:*?\"<>|".IndexOf(c) >= 0)) return false;
                if (Array.IndexOf(Reserved, part.Split('.')[0].ToLowerInvariant()) >= 0) return false;
            }
            return true;
        }
    }
}
