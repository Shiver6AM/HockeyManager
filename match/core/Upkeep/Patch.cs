using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace HockeyGM.Match.Upkeep
{
    /// <summary>
    /// A new version put together beside the one that's running: from the pieces it has already, and the rest downloaded. What's been downloaded
    /// is kept, so one that was cut off carries on from there. The running version isn't touched (<see cref="Swap"/> does that).
    /// </summary>
    public sealed class Patch
    {
        /// <summary>Part of the pack to ask for at once, with the pieces in it.</summary>
        public sealed class Ask
        {
            public long From, Length;
            public readonly List<Manifest.Piece> Pieces = new List<Manifest.Piece>();
        }

        /// <summary>Pieces this near each other in the pack are asked for together: a question costs more than what's between them.</summary>
        private const int Near = 48 * 1024, MostAtOnce = 1 << 20;

        public readonly Manifest Next;
        /// <summary>Still to be downloaded.</summary>
        public readonly List<Ask> Asks = new List<Ask>();
        public long ToDownload => Asks.Sum(a => a.Length);

        private readonly string _game, _update;
        private readonly Dictionary<string, (string Path, long At)> _here = new Dictionary<string, (string, long)>();

        private Patch(string game, Manifest next) => (_game, Next, _update) = (game, next, Path.Combine(game, Swap.Folder));

        private string Kept(string piece) => Path.Combine(_update, "pieces", piece);

        /// <summary>See what's here already. Every piece is looked at: a file that isn't what its list says is replaced too.</summary>
        public static Patch Look(string game, Manifest next, CancellationToken stop = default)
        {
            var p = new Patch(game, next);
            Directory.CreateDirectory(Path.Combine(p._update, "pieces"));
            var last = Swap.ListAt(Path.Combine(game, Manifest.ListName));
            var there = new List<(Manifest.Entry File, Manifest.Piece Piece, long At)>();
            foreach (var f in last?.Files ?? new List<Manifest.Entry>())
            {
                var at = 0L;
                foreach (var n in f.Pieces)
                {
                    there.Add((f, last!.Pieces[n], at));
                    at += last.Pieces[n].Length;
                }
            }
            var good = new bool[there.Count];
            Parallel.For(0, there.Count, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
                i => good[i] = Take(Swap.In(game, there[i].File.Path), there[i].At, there[i].Piece) != null);
            var bad = new HashSet<Manifest.Entry>();
            for (var i = 0; i < good.Length; i++)
                if (good[i]) p._here[there[i].Piece.Name] = (Swap.In(game, there[i].File.Path), there[i].At);
                else bad.Add(there[i].File);
            last?.Files.RemoveAll(bad.Contains);
            File.WriteAllText(Path.Combine(p._update, Swap.LastList), last?.Write() ?? "");

            Ask? ask = null;
            foreach (var piece in next.Pieces.Where(x => !p._here.ContainsKey(x.Name)))
            {
                if (Take(p.Kept(piece.Name), 0, piece) != null) continue;
                if (ask == null || piece.At - (ask.From + ask.Length) > Near || piece.At + piece.Packed - ask.From > MostAtOnce) p.Asks.Add(ask = new Ask { From = piece.At });
                ask.Length = piece.At + piece.Packed - ask.From;
                ask.Pieces.Add(piece);
            }
            return p;
        }

        /// <summary>A piece out of a file, or null if that isn't what's there.</summary>
        private static byte[]? Take(string path, long at, Manifest.Piece piece)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (at + piece.Length > f.Length) return null;
                f.Position = at;
                var data = new byte[piece.Length];
                for (var have = 0; have < data.Length;)
                {
                    var n = f.Read(data, have, data.Length - have);
                    if (n == 0) return null;
                    have += n;
                }
                return Pieces.Name(data, 0, data.Length) == piece.Name ? data : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>What an <see cref="Ask"/> was answered with. Each piece in it has to be what its name says, or this throws <see cref="InvalidDataException"/>.</summary>
        public void Got(Ask ask, byte[] data)
        {
            if (data.Length != ask.Length) throw new InvalidDataException("The download isn't as long as it should be");
            foreach (var piece in ask.Pieces)
            {
                var d = Pieces.Unpack(data, (int)(piece.At - ask.From), piece.Packed, piece.Length);
                if (Pieces.Name(d, 0, d.Length) != piece.Name) throw new InvalidDataException("The download was damaged");
                // (Under another name until it's whole, for if everything stops here.)
                var to = Kept(piece.Name);
                File.WriteAllBytes(to + ".part", d);
                if (File.Exists(to)) File.Delete(to);
                File.Move(to + ".part", to);
            }
        }

        /// <summary>The room it takes on the disk until it's done: the whole new version, and its changed files twice.</summary>
        public long Room => 2 * Next.Files.Sum(f => f.Length) + ToDownload;

        /// <summary>Put the whole new version together, and check every file of it.</summary>
        public void Assemble(Action<double>? progress = null, CancellationToken stop = default)
        {
            var into = Path.Combine(_update, Swap.New);
            if (Directory.Exists(into)) Directory.Delete(into, true);
            double whole = Math.Max(1, Next.Files.Sum(f => f.Length)), done = 0;
            foreach (var f in Next.Files)
            {
                var to = Swap.In(into, f.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                using var sha = SHA256.Create();
                using var w = File.Create(to);
                foreach (var piece in f.Pieces.Select(n => Next.Pieces[n]))
                {
                    stop.ThrowIfCancellationRequested();
                    var d = (_here.TryGetValue(piece.Name, out var at) ? Take(at.Path, at.At, piece) : Take(Kept(piece.Name), 0, piece)) ?? throw new InvalidDataException("A piece of the new version has gone");
                    sha.TransformBlock(d, 0, d.Length, null, 0);
                    w.Write(d, 0, d.Length);
                    progress?.Invoke((done += d.Length) / whole);
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                if (Pieces.Hex(sha.Hash!) != f.Sha) throw new InvalidDataException($"{f.Path} didn't come out right");
            }
            // (Last: without it the new version isn't one that may take the old one's place.)
            File.WriteAllText(Path.Combine(_update, Swap.NextList), Next.Write());
        }
    }
}
