using System.Collections.Generic;
using System.IO;

namespace HockeyGM.Season
{
    /// <summary>
    /// A solo league's box scores, which are too much to keep in the league: a file for each season, to which games are added
    /// as they're played. Each entry is the game's number, its length and the box score, gzipped.
    /// </summary>
    internal sealed class BoxScores
    {
        private readonly string _folder;
        /// <summary>By season: where each game's box score is in the file.</summary>
        private readonly Dictionary<double, Dictionary<int, long>> _index = new Dictionary<double, Dictionary<int, long>>();
        private readonly object _lock = new object();

        public BoxScores(string folder) => _folder = folder;

        private string File(double season) => Path.Combine(_folder, $"games-{Js.Text(season)}.dat");

        /// <summary>A game that's already there is replaced: after a crash, the days since the last save are played again.</summary>
        public void Add(double season, IReadOnlyList<(int Game, BoxScore Box)> games)
        {
            if (games.Count == 0) return;
            lock (_lock)
            {
                var index = Index(season);
                using var file = new FileStream(File(season), FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
                file.Seek(0, SeekOrigin.End);
                using var w = new BinaryWriter(file);
                foreach (var (game, box) in games)
                {
                    var text = new JsWriter();
                    box.Write(text);
                    var bytes = LeagueFile.Pack(text.ToString());
                    var at = file.Position;
                    w.Write(game);
                    w.Write(bytes.Length);
                    w.Write(bytes);
                    w.Flush();
                    index[game] = at;
                }
            }
        }

        public BoxScore? Read(double season, int game)
        {
            lock (_lock)
            {
                if (!Index(season).TryGetValue(game, out var at)) return null;
                using var file = new FileStream(File(season), FileMode.Open, FileAccess.Read, FileShare.Read);
                file.Seek(at + 4, SeekOrigin.Begin);
                using var r = new BinaryReader(file);
                var text = new JsReader(LeagueFile.Unpack(r.ReadBytes(r.ReadInt32())));
                return BoxScore.Read(text);
            }
        }

        private Dictionary<int, long> Index(double season)
        {
            if (_index.TryGetValue(season, out var index)) return index;
            index = _index[season] = new Dictionary<int, long>();
            if (!System.IO.File.Exists(File(season))) return index;
            using var file = new FileStream(File(season), FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            using var r = new BinaryReader(file);
            long at = 0;
            while (at + 8 <= file.Length)
            {
                file.Seek(at, SeekOrigin.Begin);
                var game = r.ReadInt32();
                var length = r.ReadInt32();
                if (length <= 0 || at + 8 + length > file.Length) break;
                index[game] = at;
                at += 8 + length;
            }
            // (The game was closed, or crashed, half way through writing one.)
            if (at < file.Length) file.SetLength(at);
            return index;
        }
    }
}
