using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    /// <summary>The website, as a friends' league needs it. (The game does the talking: this library knows nothing of networks.)</summary>
    public interface IWebsite
    {
        /// <summary>Ask one of its questions (a tRPC procedure): JSON in, the JSON of its answer out. <paramref name="change"/> if it does something there.</summary>
        /// <exception cref="InvalidOperationException">It said no, or can't be reached. The message is for the player.</exception>
        Task<string> Ask(string what, string input, bool change);
        /// <summary>The same for one of its plain addresses, "/api/...".</summary>
        Task<string> Post(string path, string body);
        /// <summary>Hear every message of a live address until disposed, connecting again whenever that ends. Says when it's connected and when it no longer is.</summary>
        IDisposable Listen(string path, Action<string> heard, Action<bool> connected);
    }

    /// <summary>
    /// A friends' league on the website. This computer keeps a copy of it (without what other managers keep to themselves: see the server's
    /// mirror.ts), and every page is made from that as in a solo league. Whatever is done is asked of the website, whose word is final; then the
    /// copy is brought up to date. The website says when somebody else has changed something.
    /// </summary>
    public sealed partial class ServerLeague : LeagueReads, ILeague
    {
        private const string Busy = "The league is simming right now. Try again when it finishes.";
        /// <summary>The most box scores to ask for at once.</summary>
        private const int MostBoxes = 100;

        private readonly IWebsite _site;
        private readonly string _folder, _match;
        private readonly Func<double> _clock;
        private readonly SynchronizationContext? _home = SynchronizationContext.Current;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly BoxScores _boxes;
        /// <summary>Box scores the league hasn't got, so they aren't asked for again.</summary>
        private readonly HashSet<(double Season, double Game)> _none = new HashSet<(double, double)>();
        private readonly List<(double Season, double Game)> _wanted = new List<(double, double)>();
        private IDisposable? _listening;

        // The copy: the league's JSON in pieces, by name, and the league they make.
        private Dictionary<string, string> _pieces = new Dictionary<string, string>();
        private League? _league;
        private Dictionary<string, object?> _about = new Dictionary<string, object?>();
        private int _version;
        private bool _unsaved;

        private readonly object _turn = new object();
        private Task _refreshing = Task.CompletedTask;
        private Task? _next;

        private volatile AdvanceProgress? _progress;
        private string _job = "";
        private long _heard;
        private TaskCompletionSource<bool> _news = Fresh();
        private volatile bool _closed;

        public event Action? Changed;
        public event Action<AdvanceProgress>? Advancing;

        public string Id { get; }
        public string Name { get; private set; } = "";
        public string? Trouble { get; private set; }
        public AdvanceProgress? Progress => _progress;

        private ServerLeague(IWebsite site, string id, string folder, string match, Func<double> clock)
        {
            (_site, Id, _folder, _match, _clock) = (site, id, folder, match, clock);
            Directory.CreateDirectory(folder);
            _boxes = new BoxScores(folder);
        }

        /// <param name="folder">This league's own, for what needn't be sent again.</param>
        /// <param name="match">The version of the match, which the website asks for before a game is played.</param>
        public static Task<ServerLeague> Open(IWebsite site, string id, string folder, string match, Func<double> clock)
        {
            var league = new ServerLeague(site, id, folder, match, clock);
            return Task.Run(async () =>
            {
                league.Load();
                await league.Fetch().ConfigureAwait(false);
                league.Save();
                league._listening = site.Listen($"/api/leagues/{id}/events", league.Hear, league.Connected);
                return league;
            });
        }

        public Task Close()
        {
            if (_closed) return Task.CompletedTask;
            _closed = true;
            _listening?.Dispose();
            _news.TrySetResult(true);
            return Task.Run(Save);
        }

        private void Tell(Action raise)
        {
            if (_closed) return;
            if (_home == null) raise();
            else _home.Post(_ => raise(), null);
        }

        // ---- The copy ----

        /// <summary>Bring the copy up to date. Asked while that's being done, it's done once more, as the answer may already be on its way.</summary>
        private Task Refresh()
        {
            lock (_turn)
            {
                if (_next != null) return _next;
                var before = _refreshing;
                return _next = _refreshing = Task.Run(async () =>
                {
                    try
                    {
                        await before.ConfigureAwait(false);
                    }
                    catch (Exception)
                    {
                        // (Whoever asked for that one has heard.)
                    }
                    lock (_turn) _next = null;
                    if (!_closed) await Fetch().ConfigureAwait(false);
                });
            }
        }

        /// <summary>The same, when nobody is waiting to hear that it went wrong.</summary>
        private async Task Try()
        {
            try
            {
                await Refresh().ConfigureAwait(false);
            }
            catch (InvalidOperationException e)
            {
                Trouble ??= e.Message;
                Tell(() => Changed?.Invoke());
            }
        }

        private async Task Fetch()
        {
            var ask = new JsWriter();
            ask.BeginObject();
            ask.Key("have");
            ask.List(_pieces.Keys.ToList(), (w, id) => w.Value(id));
            if (_league != null)
            {
                ask.Key("version");
                ask.Value(_version);
            }
            ask.EndObject();
            var answer = Dict(await _site.Post($"/api/leagues/{Id}/mirror", ask.ToString()).ConfigureAwait(false));
            var about = (Dictionary<string, object?>)answer["about"]!;
            League? league = null;
            Dictionary<string, string>? pieces = null;
            if (answer["pieces"] is List<object?> order) // (null: the league is the one we have)
            {
                var sent = (Dictionary<string, object?>)answer["text"]!;
                pieces = new Dictionary<string, string>();
                var all = new StringBuilder();
                foreach (string? id in order)
                {
                    var text = sent.TryGetValue(id!, out var x) ? (string)x! : _pieces[id!];
                    pieces[id!] = text;
                    all.Append(text);
                }
                try
                {
                    league = LeagueFile.Parse(all.ToString());
                }
                catch (JsFormatException e)
                {
                    throw new InvalidOperationException("The website is newer than this version of the game. Get the latest one.", e);
                }
                // The draft's clock is told by the website's.
                var ahead = N(about, "now") - _clock();
                if (league.Offseason?.Draft?.Clock is { } clock && Math.Abs(ahead) > 2000) clock.Deadline -= ahead;
            }
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (league != null) (_league, _pieces, _unsaved) = (league, pieces!, true);
                (_about, _version, Name) = (about, (int)N(about, "version"), S(about, "name") ?? Name);
            }
            finally
            {
                _gate.Release();
            }
            Trouble = null;
            if (about["job"] is Dictionary<string, object?> job && (S(job, "status") == "running" || _progress?.Running == true)) Job(job);
            Tell(() => Changed?.Invoke());
        }

        private string Kept => Path.Combine(_folder, "league.gz");

        private void Load()
        {
            try
            {
                if (!File.Exists(Kept)) return;
                using var r = new BinaryReader(new GZipStream(File.OpenRead(Kept), CompressionMode.Decompress));
                var pieces = new Dictionary<string, string>();
                for (var n = r.ReadInt32(); n > 0; n--) pieces[r.ReadString()] = r.ReadString();
                _pieces = pieces;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // (It's all sent again.)
            }
        }

        private void Save()
        {
            if (!_unsaved) return;
            _unsaved = false;
            var pieces = _pieces;
            try
            {
                using (var w = new BinaryWriter(new GZipStream(File.Create(Kept + ".new"), CompressionLevel.Fastest)))
                {
                    w.Write(pieces.Count);
                    foreach (var x in pieces)
                    {
                        w.Write(x.Key);
                        w.Write(x.Value);
                    }
                }
                File.Delete(Kept);
                File.Move(Kept + ".new", Kept);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // (It only saves asking for it again.)
            }
        }

        // ---- Reading it ----

        /// <summary>Look something up. If it needed box scores that aren't here yet, they're fetched and it's looked up again.</summary>
        internal override async Task<T> Read<T>(Func<League, T> f)
        {
            while (true)
            {
                List<(double Season, double Game)> wanted;
                T result;
                await _gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    if (_closed) throw new ObjectDisposedException(Name);
                    _wanted.Clear();
                    result = await Task.Run(() => f(_league!)).ConfigureAwait(false);
                    wanted = _wanted.Distinct().ToList();
                }
                finally
                {
                    _gate.Release();
                }
                if (wanted.Count == 0) return result;
                try
                {
                    await Boxes(wanted).ConfigureAwait(false);
                }
                catch (InvalidOperationException)
                {
                    return result; // (without them, then)
                }
            }
        }

        private protected override BoxScore? Box(double season, double gameId)
        {
            if (_none.Contains((season, gameId))) return null;
            var box = _boxes.Read(season, (int)gameId);
            if (box == null) _wanted.Add((season, gameId));
            return box;
        }

        private async Task Boxes(List<(double Season, double Game)> wanted)
        {
            foreach (var of in wanted.GroupBy(x => x.Season))
                for (var games = of.Select(x => x.Game).ToList(); games.Count > 0; games.RemoveRange(0, Math.Min(MostBoxes, games.Count)))
                {
                    var now = games.Take(MostBoxes).ToList();
                    var ask = new JsWriter();
                    ask.BeginObject();
                    ask.Key("season");
                    ask.Value(of.Key);
                    ask.Key("games");
                    ask.List(now, (w, id) => w.Value(id));
                    ask.EndObject();
                    var r = new JsReader(await _site.Post($"/api/leagues/{Id}/boxes", ask.ToString()).ConfigureAwait(false));
                    var got = r.Map(BoxScore.Read);
                    var there = now.Where(id => got.Has(Js.Text(id))).ToList();
                    await _gate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        _boxes.Add(of.Key, there.Select(id => ((int)id, got[Js.Text(id)])).ToList());
                        foreach (var id in now.Except(there)) _none.Add((of.Key, id));
                    }
                    finally
                    {
                        _gate.Release();
                    }
                }
        }

        public Task<LeagueOverview> Overview() => Read(league =>
        {
            var (o, a) = (OverviewOf(league, _clock()), _about);
            (o.Name, o.Version, o.UnreadNotices, o.CanAdvance) = (Name, _version, (int)N(a, "unread"), B(a, "canAdvance"));
            var f = o.Friends = new Friends
            {
                Commissioner = B(a, "commissioner"), InviteCode = S(a, "inviteCode") ?? "", Ready = B(a, "ready"), Early = B(a, "early"), NextAdvance = a["nextAdvanceAt"] as double?,
            };
            foreach (var m in All(a, "members")) f.Members.Add(new Friend { Name = S(m, "name") ?? "", TeamId = S(m, "teamId"), Ready = B(m, "ready"), Me = B(m, "me"), Id = S(m, "id") ?? "", Boss = B(m, "boss"), Helps = B(m, "helps") });
            if (a.TryGetValue("clock", out var k) && k is Dictionary<string, object?> at)
                f.Clock = new LeagueClock { Cron = S(at, "cron") ?? "", Zone = S(at, "timezone") ?? "", Days = N(at, "daysPerTick"), Early = B(at, "advanceEarlyWhenAllReady") };
            foreach (var g in All(a, "playing")) f.Playing.Add(new HeldGame { Id = N(g, "gameId"), By = S(g, "by") ?? "", Mine = B(g, "mine") });
            if (a.TryGetValue("simcast", out var x) && x is Dictionary<string, object?> live && B(live, "live"))
                f.Live = new LiveGame { Id = N(live, "gameId"), Host = S(live, "host") ?? "", Of = $"{City(live, "away")} at {City(live, "home")}" };
            return o;
            string City(Dictionary<string, object?> of, string side) => of.TryGetValue(side, out var t) && t is Dictionary<string, object?> team ? S(team, "city") ?? "" : "";
        });

        /// <summary>The website knows more about the player's next game: that somebody else has it, or that its time has run out.</summary>
        public override Task<HomePage> Home() => Read(league =>
        {
            var page = HomePage.Of(league, Mine(league));
            if (page.Own is { } own && _about["next"] is Dictionary<string, object?> next && N(next, "gameId") == own.Id)
            {
                own.State = S(next, "state") ?? "no";
                own.Why = own.State is "ready" or "playing" ? null : S(next, "why") ?? own.Why;
                (own.Rival, own.Online, own.Room) = (S(next, "rival"), own.State == "playing" || B(next, "online"), S(next, "room"));
            }
            return page;
        });

        // ---- Being told ----

        private void Connected(bool on)
        {
            if (_closed) return;
            if (on) _ = Try(); // (whatever happened meanwhile)
            else if (Trouble == null)
            {
                Trouble = "The website can't be reached. Trying again…";
                Tell(() => Changed?.Invoke());
            }
        }

        private void Hear(string message)
        {
            if (_closed) return;
            Dictionary<string, object?> m;
            try
            {
                m = Dict(message);
            }
            catch (JsFormatException)
            {
                return;
            }
            switch (S(m, "type"))
            {
                // (While it sims, every day changes it: it's fetched once that's done.)
                case "changed" when _progress?.Running != true: _ = Try(); break;
                case "sim" when m["job"] is Dictionary<string, object?> job: Job(job); break;
                case "deleted":
                    Trouble = "The commissioner has deleted this league";
                    _listening?.Dispose();
                    Tell(() => Changed?.Invoke());
                    break;
            }
        }

        /// <summary>How a sim is going, whoever started it.</summary>
        private void Job(Dictionary<string, object?> job)
        {
            var (id, was) = (S(job, "id") ?? "", _progress);
            _heard = Environment.TickCount;
            if (id == _job && was?.Running == false) return; // (old news)
            var p = new AdvanceProgress
            {
                Status = S(job, "status") ?? "running", Label = S(job, "label") ?? "", Error = S(job, "error"), Season = N(job, "season"), Day = N(job, "day"),
                FromDay = id == _job && was != null ? was.FromDay : _league?.Day ?? 0, Phase = S(job, "phase") ?? "", Stage = S(job, "stage"),
                Done = N(job, "done"), Total = N(job, "total"), Games = (int)N(job, "games"),
            };
            (_job, _progress) = (id, p);
            if (!p.Running) _ = Try();
            Tell(() => Advancing?.Invoke(p));
            Interlocked.Exchange(ref _news, Fresh()).TrySetResult(true);
        }

        private static TaskCompletionSource<bool> Fresh() => new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        // ---- Small JSON ----

        private static Dictionary<string, object?> Dict(string json) => new JsReader(json).Any() as Dictionary<string, object?> ?? new Dictionary<string, object?>();
        private static string? S(Dictionary<string, object?> of, string key) => of.TryGetValue(key, out var x) ? x as string : null;
        private static double N(Dictionary<string, object?> of, string key) => of.TryGetValue(key, out var x) && x is double d ? d : 0;
        private static bool B(Dictionary<string, object?> of, string key) => of.TryGetValue(key, out var x) && x is true;
        private static IEnumerable<Dictionary<string, object?>> All(Dictionary<string, object?> of, string key) =>
            of.TryGetValue(key, out var x) && x is List<object?> list ? list.OfType<Dictionary<string, object?>>() : Enumerable.Empty<Dictionary<string, object?>>();
    }
}
