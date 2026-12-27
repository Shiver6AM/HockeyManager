using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    /// <summary>A solo league in the list of them.</summary>
    public sealed class SaveSlot
    {
        public string Id = "";
        /// <summary>Null if it can't be read.</summary>
        public SaveAbout? About;
        /// <summary>Why it can't be opened.</summary>
        public string? Problem;
    }

    /// <summary>
    /// Where solo leagues are kept: a folder for each, with the league (league.save), the save before it (league.bak) and a file
    /// of box scores for each season.
    /// </summary>
    public sealed class SaveFolder
    {
        private const string Save = "league.save", Backup = "league.bak", Unfinished = "league.new", Lock = "open.lock";

        private readonly string _path;
        private readonly Func<double> _clock;

        /// <param name="clock">The time in milliseconds since 1970, for tests.</param>
        public SaveFolder(string path, Func<double>? clock = null)
        {
            _path = path;
            _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        /// <summary>
        /// Do something slow with the folder (make a league, open one) on another thread. A league opened this way still raises
        /// its events on the caller's thread.
        /// </summary>
        public Task<T> Away<T>(Func<SaveFolder, T> work)
        {
            var home = SynchronizationContext.Current;
            return Task.Run(() =>
            {
                var here = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(home);
                try
                {
                    return work(this);
                }
                finally
                {
                    SynchronizationContext.SetSynchronizationContext(here);
                }
            });
        }

        /// <summary>Every league, the last one played first.</summary>
        public List<SaveSlot> List()
        {
            if (!Directory.Exists(_path)) return new List<SaveSlot>();
            var slots = new List<SaveSlot>();
            foreach (var folder in Directory.GetDirectories(_path))
            {
                if (!File.Exists(Path.Combine(folder, Save)) && !File.Exists(Path.Combine(folder, Backup))) continue;
                var slot = new SaveSlot { Id = Path.GetFileName(folder) };
                try
                {
                    slot.About = About(folder);
                    if (slot.About.Format > SaveFile.Format) slot.Problem = "Saved by a newer version of the game.";
                }
                catch (Exception e) when (e is SaveException || e is IOException || e is UnauthorizedAccessException)
                {
                    slot.Problem = e.Message;
                }
                slots.Add(slot);
            }
            return slots.OrderByDescending(s => s.About?.Saved ?? 0).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
        }

        private static SaveAbout About(string folder)
        {
            static SaveAbout Read(string file)
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return SaveFile.About(stream);
            }
            try
            {
                return Read(Path.Combine(folder, Save));
            }
            catch (Exception e) when ((e is SaveException || e is FileNotFoundException) && File.Exists(Path.Combine(folder, Backup)))
            {
                return Read(Path.Combine(folder, Backup));
            }
        }

        /// <summary>Make a new league. This takes a few seconds.</summary>
        /// <param name="teamId">The team to manage from the start, if it has been chosen.</param>
        public LocalLeague Create(NewLeague o, string? teamId = null)
        {
            o.Name = CleanName(o.Name);
            var league = LeagueMaker.Create(o);
            LeagueYear.Ensure(league); // (coaches, scouts, farm teams: there from the start, not from the first day played)
            if (teamId != null) LocalLeague.Take(league, teamId);
            return Start(league);
        }

        /// <summary>Begin a pro career, in a league of its own.</summary>
        public LocalLeague Begin(NewCareer o)
        {
            var league = LeagueMaker.Create(new NewLeague { Seed = o.Seed, Name = CleanName($"{o.FirstName} {o.LastName}"), Start = "season" });
            LeagueYear.Ensure(league);
            Careers.Begin(league, o);
            return Start(league);
        }

        /// <summary>Keep a league that came out of another one: the chair he took, or the next one's career.</summary>
        public LocalLeague Found(League league) => Start(league);

        /// <summary>
        /// Bring a league over from the website, with everything in it but its box scores, which the site keeps apart.
        /// </summary>
        /// <param name="teamId">The team to manage. The AI takes over any other that had a manager.</param>
        public LocalLeague Import(LeagueImport import, string? teamId = null, string? name = null)
        {
            var league = import.League;
            var mine = teamId == null ? null : league.Teams.TryGet(teamId, out var t) ? t : throw new InvalidOperationException("No such team");
            // (The player's own team keeps its lines and how they're set.)
            var lines = mine?.Controller.Kind == "human" ? mine.AutoLines : true;
            foreach (var team in league.Teams.Values())
                if (team.Controller.Kind == "human") LocalLeague.GiveUp(team);
            if (mine != null)
            {
                LocalLeague.Take(league, mine.Id);
                mine.AutoLines = lines;
            }
            league.Name = CleanName(name ?? league.Name);
            // There's nobody to wait for or to ask: the player moves it on, and trades go through.
            league.Settings.Advance = new AdvanceMode { Mode = "commissioner" };
            league.Settings.TradeReview = null;
            foreach (var g in league.Schedule.Concat((league.Playoffs?.Rounds ?? new List<List<PlayoffSeries>>()).SelectMany(r => r).SelectMany(s => s.Games)))
                if (g.Result != null) g.Result.Box = null;
            return Start(league);
        }

        private LocalLeague Start(League league)
        {
            var now = _clock();
            string folder;
            do folder = Path.Combine(_path, $"league-{Guid.NewGuid().ToString("N").Substring(0, 8)}");
            while (Directory.Exists(folder));
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new SaveException($"The league couldn't be saved: {e.Message}");
            }
            var opened = new LocalLeague(folder, Hold(folder), league, new SaveExtras(), new SaveAbout { Name = league.Name, Created = now, Saved = now }, _clock);
            try
            {
                // A league that can't be kept isn't started: better to say so now than after an evening's play.
                opened.WriteFirst();
                Task.Run(opened.Flush).GetAwaiter().GetResult();
                return opened;
            }
            catch
            {
                opened.Abandon();
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Whatever stops it saving may stop this too. The folder has no league in it, so it isn't listed.
                }
                throw;
            }
        }

        /// <exception cref="SaveException">It can't be opened: the message says why.</exception>
        public LocalLeague Open(string id)
        {
            var folder = Folder(id);
            var hold = Hold(folder);
            try
            {
                var (about, league, extras) = Load(folder);
                return new LocalLeague(folder, hold, league, extras, about, _clock);
            }
            catch
            {
                hold.Dispose();
                throw;
            }
        }

        private static (SaveAbout, League, SaveExtras) Load(string folder)
        {
            (SaveAbout, League, SaveExtras) Read(string name) => SaveFile.Unpack(File.ReadAllBytes(Path.Combine(folder, name)));
            try
            {
                return Read(Save);
            }
            catch (Exception e) when (e is SaveException || e is FileNotFoundException)
            {
                // The save before it is a few minutes older at most.
                if (File.Exists(Path.Combine(folder, Backup)))
                    try
                    {
                        return Read(Backup);
                    }
                    catch (SaveException)
                    {
                        // (What was wrong with the first is what matters.)
                    }
                throw e as SaveException ?? new SaveException("This league's save is missing.", e);
            }
        }

        /// <summary>Copy a league under another name: somewhere to go back to. Returns the copy's id.</summary>
        public string Copy(string id, string name)
        {
            using var league = Open(id);
            var from = Folder(id);
            string folder;
            do folder = Path.Combine(_path, $"league-{Guid.NewGuid().ToString("N").Substring(0, 8)}");
            while (Directory.Exists(folder));
            Directory.CreateDirectory(folder);
            foreach (var file in Directory.GetFiles(from))
                if (Path.GetFileName(file) != Lock) File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
            var copy = Path.GetFileName(folder);
            Rename(copy, name);
            return copy;
        }

        public void Rename(string id, string name)
        {
            using var league = Open(id);
            league.Rename(name).GetAwaiter().GetResult();
        }

        /// <summary>Delete a league for good.</summary>
        public void Delete(string id)
        {
            var folder = Folder(id);
            Hold(folder).Dispose(); // (not while it's open)
            Directory.Delete(folder, true);
        }

        private string Folder(string id)
        {
            var folder = Path.Combine(_path, id);
            // (An id is a name in this folder, never a way out of it.)
            if (id.Length == 0 || Path.GetFileName(id) != id || id.Trim('.').Length == 0 || !Directory.Exists(folder)) throw new SaveException("That league isn't there any more.");
            return folder;
        }

        /// <summary>Take a league for this copy of the game: two at once would save over each other.</summary>
        private static FileStream Hold(string folder)
        {
            try
            {
                return new FileStream(Path.Combine(folder, Lock), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException e)
            {
                throw new SaveException("This league is open already, perhaps in another copy of the game.", e);
            }
        }

        /// <summary>Write a save so that there's always a whole one: the new one is finished before it takes the old one's place.</summary>
        internal static void WriteLeague(string folder, byte[] save)
        {
            string next = Path.Combine(folder, Unfinished), current = Path.Combine(folder, Save);
            using (var file = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(save, 0, save.Length);
                file.Flush(true);
            }
            if (File.Exists(current)) File.Replace(next, current, Path.Combine(folder, Backup));
            else File.Move(next, current);
        }

        internal static string CleanName(string name)
        {
            name = string.Join(" ", name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (name.Length < 3) throw new InvalidOperationException("Give the league a name of at least 3 letters");
            return name.Length > 60 ? name.Substring(0, 60).TrimEnd() : name;
        }
    }
}
