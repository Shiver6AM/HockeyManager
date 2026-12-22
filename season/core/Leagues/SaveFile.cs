using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace HockeyGM.Season
{
    /// <summary>A save that can't be opened, and why, in words for the player.</summary>
    public sealed class SaveException : Exception
    {
        public SaveException(string message, Exception? cause = null) : base(message, cause) { }
    }

    /// <summary>What the list of leagues shows about one. It's the first line of its save, so the league isn't read for it.</summary>
    public sealed class SaveAbout
    {
        public double Format = SaveFile.Format;
        public string Name = "";
        public double Season;
        /// <summary>Where it is in its year: "Free agency · day 4 of 10".</summary>
        public string Stage = "";
        /// <summary>The player's team, if they have one.</summary>
        public string? TeamId, Team;
        public (string, string)? Colors;
        /// <summary>Milliseconds since 1970.</summary>
        public double Created, Saved;

        internal void Write(JsWriter w)
        {
            void Text(string key, string? x)
            {
                if (x == null) return;
                w.Key(key);
                w.Value(x);
            }
            void Number(string key, double x)
            {
                w.Key(key);
                w.Value(x);
            }
            w.BeginObject();
            Number("format", Format);
            Text("name", Name);
            Number("season", Season);
            Text("stage", Stage);
            Text("teamId", TeamId);
            Text("team", Team);
            Text("color", Colors?.Item1);
            Text("color2", Colors?.Item2);
            Number("created", Created);
            Number("saved", Saved);
            w.EndObject();
        }

        internal static SaveAbout Read(string line)
        {
            var r = new JsReader(line);
            var o = new SaveAbout { Format = 0 };
            string? color = null, color2 = null;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "format": o.Format = r.Number(); break;
                    case "name": o.Name = r.String(); break;
                    case "season": o.Season = r.Number(); break;
                    case "stage": o.Stage = r.String(); break;
                    case "teamId": o.TeamId = r.String(); break;
                    case "team": o.Team = r.String(); break;
                    case "color": color = r.String(); break;
                    case "color2": color2 = r.String(); break;
                    case "created": o.Created = r.Number(); break;
                    case "saved": o.Saved = r.Number(); break;
                    default: r.Raw(); break;
                }
            r.End();
            if (color != null && color2 != null) o.Colors = (color, color2);
            return o;
        }
    }

    /// <summary>One time the league was moved on.</summary>
    public sealed class AdvanceEntry
    {
        public double FromDay, ToDay, Games, At;
        public List<string> Phases = new List<string>();
    }

    /// <summary>What a solo league keeps beside the league itself (the site has tables for it).</summary>
    public sealed class SaveExtras
    {
        /// <summary>Newest last.</summary>
        public List<Notice> Notices = new List<Notice>();
        public List<AdvanceEntry> Advances = new List<AdvanceEntry>();
        public double NextNotice = 1;

        /// <summary>How many are kept.</summary>
        private const int MaxNotices = 200, MaxAdvances = 50;

        /// <summary>For saving while the league goes on. Notices only ever change by being read.</summary>
        internal SaveExtras Copy() => new SaveExtras { Notices = Notices.ToList(), Advances = Advances.ToList(), NextNotice = NextNotice };

        internal void Trim()
        {
            if (Notices.Count > MaxNotices) Notices.RemoveRange(0, Notices.Count - MaxNotices);
            if (Advances.Count > MaxAdvances) Advances.RemoveRange(0, Advances.Count - MaxAdvances);
        }

        internal void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("nextNotice");
            w.Value(NextNotice);
            w.Key("notices");
            w.List(Notices, (x, n) =>
            {
                x.BeginObject();
                x.Key("id");
                x.Value(n.Id);
                x.Key("kind");
                x.Value(n.Kind);
                x.Key("text");
                x.Value(n.Text);
                if (n.Link != null)
                {
                    x.Key("link");
                    x.Value(n.Link);
                }
                if (n.Players.Count > 0)
                {
                    x.Key("players");
                    x.List(n.Players.SelectMany(p => new[] { p.Id, p.Name }).ToList(), (y, s) => y.Value(s));
                }
                x.Key("at");
                x.Value(n.At);
                x.Key("read");
                x.Value(n.Read);
                x.EndObject();
            });
            w.Key("advances");
            w.List(Advances, (x, a) =>
            {
                x.BeginObject();
                x.Key("from");
                x.Value(a.FromDay);
                x.Key("to");
                x.Value(a.ToDay);
                x.Key("games");
                x.Value(a.Games);
                x.Key("phases");
                x.List(a.Phases, (y, s) => y.Value(s));
                x.Key("at");
                x.Value(a.At);
                x.EndObject();
            });
            w.EndObject();
        }

        internal static SaveExtras Read(string line)
        {
            var r = new JsReader(line);
            var o = new SaveExtras();
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "nextNotice": o.NextNotice = r.Number(); break;
                    case "notices": o.Notices = r.List(ReadNotice); break;
                    case "advances": o.Advances = r.List(ReadAdvance); break;
                    default: r.Raw(); break;
                }
            r.End();
            return o;
        }

        private static Notice ReadNotice(JsReader r)
        {
            var o = new Notice();
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.Number(); break;
                    case "kind": o.Kind = r.String(); break;
                    case "text": o.Text = r.String(); break;
                    case "link": o.Link = r.String(); break;
                    case "players":
                        var names = r.List(x => x.String());
                        for (var i = 0; i + 1 < names.Count; i += 2) o.Players.Add((names[i], names[i + 1]));
                        break;
                    case "at": o.At = r.Number(); break;
                    case "read": o.Read = r.Bool(); break;
                    default: r.Raw(); break;
                }
            return o;
        }

        private static AdvanceEntry ReadAdvance(JsReader r)
        {
            var o = new AdvanceEntry();
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "from": o.FromDay = r.Number(); break;
                    case "to": o.ToDay = r.Number(); break;
                    case "games": o.Games = r.Number(); break;
                    case "phases": o.Phases = r.List(x => x.String()); break;
                    case "at": o.At = r.Number(); break;
                    default: r.Raw(); break;
                }
            return o;
        }
    }

    /// <summary>
    /// A solo league's save: gzipped text of three lines, each a JSON document. What the list of leagues shows
    /// (<see cref="SaveAbout"/>), the league as the website would export it, and the rest (<see cref="SaveExtras"/>).
    /// </summary>
    public static class SaveFile
    {
        /// <summary>
        /// The version of saves written now. When an older league document couldn't be read as it is, add one here and a step
        /// to <see cref="Upgrades"/>. (Fields that may be missing need neither: LeagueYear.Ensure fills them in.)
        /// </summary>
        public const int Format = 1;

        /// <summary>What to do to the league's text to bring it from format n + 1 to n + 2: the first is for saves of format 1.</summary>
        internal static readonly List<Func<string, string>> Upgrades = new List<Func<string, string>>();

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static byte[] Pack(SaveAbout about, string league, SaveExtras extras)
        {
            static string Line(Action<JsWriter> write)
            {
                var w = new JsWriter();
                write(w);
                return w.ToString();
            }
            if (league.IndexOf('\n') >= 0) throw new ArgumentException("The league has to be on one line", nameof(league));
            return LeagueFile.Pack($"{Line(about.Write)}\n{league}\n{Line(extras.Write)}\n");
        }

        /// <summary>The first line, without unpacking the rest.</summary>
        public static SaveAbout About(Stream file) => Guard(() =>
        {
            using var zip = new GZipStream(file, CompressionMode.Decompress, true);
            using var text = new StreamReader(zip, Utf8, false, 1024);
            return SaveAbout.Read(text.ReadLine() ?? "");
        });

        public static (SaveAbout About, League League, SaveExtras Extras) Unpack(byte[] file) => Unpack(file, Format, Upgrades);

        internal static (SaveAbout About, League League, SaveExtras Extras) Unpack(byte[] file, int current, IReadOnlyList<Func<string, string>> upgrades) => Guard(() =>
        {
            var lines = LeagueFile.Unpack(file).Split('\n');
            if (lines.Length < 3) throw new SaveException("This save is damaged: part of it is missing.");
            var about = SaveAbout.Read(lines[0]);
            if (about.Format > current) throw new SaveException("This league was saved by a newer version of the game. Update the game to open it.");
            var league = lines[1];
            for (var format = (int)about.Format; format < current; format++) league = upgrades[format - 1](league);
            about.Format = current;
            return (about, LeagueFile.Parse(league), SaveExtras.Read(lines[2]));
        });

        private static T Guard<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (Exception e) when (!(e is SaveException) && !(e is OutOfMemoryException))
            {
                throw new SaveException("This save is damaged and can't be read.", e);
            }
        }
    }
}
