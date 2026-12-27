#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine.Networking;

namespace HockeyGM.Game
{
    /// <summary>Something the league said no to, or that kept us from asking.</summary>
    public sealed class LeagueException : Exception
    {
        /// <summary>Asking again won't help: the league has decided.</summary>
        public readonly bool Final;
        public LeagueException(string message, bool final = false, Exception? inner = null) : base(message, inner) => Final = final;
    }

    /// <summary>The game being played for a league: where its result goes.</summary>
    public sealed class LeagueGame
    {
        public string LeagueId = "";
        public string LeagueName = "";
        public int GameId;
        /// <summary>It belongs to the solo league that's open on this computer, not to one on the website.</summary>
        public bool Solo;
        /// <summary>It's one of a pro career's.</summary>
        public bool Career;
        /// <summary>Nobody plays in it: it was only watched.</summary>
        public bool Watched;
        /// <summary>Taken up from its simcast, whose result counts if this one isn't finished.</summary>
        public bool Taken;
    }

    /// <summary>One of your leagues, and your team's next game there.</summary>
    public sealed class LeagueRow
    {
        public string LeagueId = "", Name = "", Team = "", TeamId = "";
        /// <summary>"at Milwaukee" or "Milwaukee visits"; empty when there's no game.</summary>
        public string Opponent = "";
        public bool Home;
        public int GameId = -1;
        /// <summary>ready, playing, played, taken, late, given-up or no; or against another manager invited, agree or waiting.</summary>
        public string State = "";
        /// <summary>The room that manager is waiting in, or empty; and their name.</summary>
        public string Room = "", Rival = "";
        public string Why = "";
        public string MinDifficulty = "rookie", Difficulty = "";
        public int MinMinutes = 5;
        public double Hours = 3;
        public DateTime? Deadline;
    }

    /// <summary>
    /// The match's side of a league on the website: signing in, your games, and sending results. Inside the website the
    /// page's own sign-in is used (the browser sends its cookie); on the desktop a code from the website is. A result
    /// goes to disk before it goes anywhere, and stays there until the league has it or has refused it.
    /// Files are in one folder: account.json (the session) and results/.
    /// </summary>
    public sealed class LeagueAccount
    {
        private sealed class Saved
        {
            public string Server = "", Token = "", Name = "";
        }

        /// <summary>A sleeping server takes a minute to wake.</summary>
        private const int TimeoutSeconds = 100;

        /// <summary>
        /// One question for the website. Unity's own web requests are used because .NET's HttpClient can't check
        /// a site's certificate inside Unity (every https address failed), and they only work on the main thread:
        /// calls wait here for <see cref="Tick"/>.
        /// </summary>
        private sealed class Ask
        {
            public string Url = "", Token = "";
            public string? Body;
            public UnityWebRequest? Web;
            /// <summary>An address that keeps talking, instead of one answer.</summary>
            public Live? Live;
            /// <summary>Makes that, on the main thread, which is where it has to be made.</summary>
            public Func<Live>? Makes;
            public readonly TaskCompletionSource<(int Status, string Text)> Done = new TaskCompletionSource<(int, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private readonly Queue<Ask> _asked = new Queue<Ask>();
        private readonly List<Ask> _out = new List<Ask>();
        private readonly object _line = new object();
        private Task _sending = Task.CompletedTask;
        private bool _busy, _again;

#if UNITY_WEBGL && !UNITY_EDITOR
        /// <summary>A browser gives Unity one thread, so what follows an answer has to come back to it.</summary>
        private const bool Here = true;
#else
        /// <summary>What follows an answer runs on any thread, so it doesn't wait for a frame.</summary>
        private const bool Here = false;
#endif
        private Saved _saved = new Saved();

        /// <summary>Where it's all kept; null keeps nothing (tests of other things).</summary>
        public string? Folder { get; }
        public string Server => _saved.Server;
        public string Name => _saved.Name;
        public bool SignedIn => Website || _saved.Token != "";
        /// <summary>Running inside the website, signed in as whoever is using it.</summary>
        public bool Website { get; }
        /// <summary>How sending is going, for the screens.</summary>
        public string Note { get; private set; } = "";
        /// <summary>A result is on its way.</summary>
        public bool Sending => _busy;
        /// <summary>The note is bad news.</summary>
        public bool Trouble { get; private set; }

        /// <param name="website">The address of the website this is running in, if it is.</param>
        public LeagueAccount(string? folder, string? website = null)
        {
            Folder = folder;
            if (website != null)
            {
                (Website, _saved) = (true, new Saved { Server = website });
                return;
            }
            try
            {
                if (File.Exists(AccountFile)) _saved = JsonConvert.DeserializeObject<Saved>(File.ReadAllText(AccountFile)) ?? new Saved();
            }
            catch (Exception)
            {
                _saved = new Saved(); // unreadable: sign in again
            }
        }

        private string AccountFile => Path.Combine(Folder ?? "", "account.json");
        private string ResultsDir => Path.Combine(Folder ?? "", "results");

        private void Save()
        {
            if (Folder == null || Website) return;
            Directory.CreateDirectory(Folder);
            Replace(AccountFile, JsonConvert.SerializeObject(_saved));
        }

        /// <summary>Write beside it and swap, so a crash never leaves half a file.</summary>
        private static void Replace(string path, string text)
        {
            var temp = path + ".new";
            File.WriteAllText(temp, text);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
            Site.Save();
        }

        // ------------------------------------------------------------------ talking to the server

        /// <summary>Send what's been asked and hand back what's been answered. Every frame, on the main thread.</summary>
        public void Tick()
        {
            while (true)
            {
                Ask a;
                lock (_asked)
                {
                    if (_asked.Count == 0) break;
                    a = _asked.Dequeue();
                }
                try
                {
                    a.Live = a.Makes?.Invoke();
                    a.Web = new UnityWebRequest(a.Url, a.Body == null ? "GET" : "POST") { downloadHandler = a.Live ?? (DownloadHandler)new DownloadHandlerBuffer(), timeout = a.Live != null ? 0 : TimeoutSeconds };
                    if (!Website) a.Web.redirectLimit = 0;
                    // (No redirects: the session goes to the server you typed and nowhere else.)
                    if (a.Body != null)
                    {
                        a.Web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(a.Body));
                        a.Web.SetRequestHeader("Content-Type", "application/json");
                    }
                    if (a.Token != "") a.Web.SetRequestHeader("Authorization", "Bearer " + a.Token);
                    a.Web.SendWebRequest();
                    _out.Add(a);
                }
                catch (Exception e)
                {
                    a.Web?.Dispose();
                    a.Done.TrySetException(new IOException(e.Message, e));
                }
            }
            for (var i = _out.Count - 1; i >= 0; i--)
            {
                var (a, web) = (_out[i], _out[i].Web!);
                if (a.Live is { Over: true } && !web.isDone) web.Abort();
                if (!web.isDone) continue;
                _out.RemoveAt(i);
                // (An answer of 400 or 500 is still an answer; no status at all is nobody there.)
                if (a.Live != null) a.Done.TrySetResult(((int)web.responseCode, ""));
                else if (web.responseCode > 0 && web.result != UnityWebRequest.Result.DataProcessingError) a.Done.TrySetResult(((int)web.responseCode, web.downloadHandler.text ?? ""));
                else a.Done.TrySetException(new IOException(web.error ?? "no answer"));
                web.Dispose();
            }
        }

        /// <summary>The game is closing and there are no more frames: a moment for what has been asked to get there.</summary>
        public void Finish(int milliseconds)
        {
            var end = System.Diagnostics.Stopwatch.StartNew();
            for (Tick(); _out.Exists(a => a.Live == null) && end.ElapsedMilliseconds < milliseconds; Tick()) System.Threading.Thread.Sleep(5);
        }

        /// <summary>
        /// Messages as the website sends them (server-sent events): each is a line that begins with "data: ". The website says something every
        /// 25 seconds even when there's nothing to say, so silence means the connection has gone.
        /// </summary>
        private sealed class Live : DownloadHandlerScript
        {
            private readonly Action<string> _heard;
            private readonly List<byte> _line = new List<byte>();
            private readonly System.Diagnostics.Stopwatch _quiet = System.Diagnostics.Stopwatch.StartNew();
            private bool _over;

            public Live(Action<string> heard) : base(new byte[4096]) => _heard = heard;

            public bool Over
            {
                get => _over || _quiet.Elapsed.TotalSeconds > 70;
                set => _over = value;
            }

            protected override bool ReceiveData(byte[] data, int length)
            {
                _quiet.Restart();
                for (var i = 0; i < length && !_over; i++)
                {
                    if (data[i] != '\n')
                    {
                        _line.Add(data[i]);
                        continue;
                    }
                    var line = Encoding.UTF8.GetString(_line.ToArray()).TrimEnd('\r');
                    _line.Clear();
                    if (line.StartsWith("data: ")) _heard(line.Substring(6));
                }
                return !_over;
            }
        }

        /// <summary>The website as a friends' league wants it: what it refuses comes back as an InvalidOperationException.</summary>
        private sealed class Web : HockeyGM.Season.IWebsite
        {
            private readonly LeagueAccount _of;
            public Web(LeagueAccount of) => _of = of;

            public async Task<string> Ask(string what, string input, bool change)
            {
                try
                {
                    using var r = new JsonTextReader(new StringReader(input)) { DateParseHandling = DateParseHandling.None };
                    return (await _of.Call(what, JObject.Load(r), change).ConfigureAwait(Here)).ToString(Formatting.None);
                }
                catch (LeagueException e)
                {
                    throw new InvalidOperationException(e.Message, e);
                }
            }

            public async Task<string> Post(string path, string body)
            {
                var ask = new Ask { Url = _of.Server + path, Token = _of._saved.Token, Body = body };
                lock (_of._asked) _of._asked.Enqueue(ask);
                int status;
                string text;
                try
                {
                    (status, text) = await ask.Done.Task.ConfigureAwait(Here);
                }
                catch (IOException e)
                {
                    throw new InvalidOperationException("Can't reach the website. Check your connection and try again.", e);
                }
                if (status == 200) return text;
                throw new InvalidOperationException(status switch
                {
                    401 => "Your sign-in has run out. Sign in again.",
                    403 => "You aren't in this league any more",
                    404 => "The website can't open leagues in the game yet",
                    _ => "The website is having trouble. Try again in a minute.",
                });
            }

            private sealed class Listening : IDisposable
            {
                public bool Over;
                public Live? Now;
                public void Dispose()
                {
                    Over = true;
                    if (Now != null) Now.Over = true;
                }
            }

            public IDisposable Listen(string path, Action<string> heard, Action<bool> connected)
            {
                var l = new Listening();
                Keep(l, path, heard, connected);
                return l;
            }

            private async void Keep(Listening l, string path, Action<string> heard, Action<bool> connected)
            {
                for (var wait = 1000; !l.Over; wait = Math.Min(wait * 2, 30_000))
                {
                    var on = false;
                    // (Its first words are that it's there.)
                    Live Make() => l.Now = new Live(said =>
                    {
                        if (!on) connected(on = true);
                        heard(said);
                    });
                    var ask = new Ask { Url = _of.Server + path, Token = _of._saved.Token, Makes = Make };
                    lock (_of._asked) _of._asked.Enqueue(ask);
                    try
                    {
                        await ask.Done.Task.ConfigureAwait(Here);
                    }
                    catch (IOException)
                    {
                        // (Again in a moment.)
                    }
                    if (l.Over) return;
                    connected(false);
                    if (on) wait = 1000;
                    await Task.Delay(wait).ConfigureAwait(Here);
                }
            }
        }

        /// <summary>The website, for a friends' league that's open in the game. It's asked as whoever is signed in.</summary>
        public HockeyGM.Season.IWebsite ForLeagues() => new Web(this);

        /// <summary>The address as typed, made whole: https, unless it's this computer.</summary>
        public static string Address(string typed)
        {
            var s = typed.Trim();
            if (s == "") throw new LeagueException("Type the website's address first");
            if (!s.Contains("://")) s = (s.StartsWith("localhost") || s.StartsWith("127.0.0.1") ? "http://" : "https://") + s;
            if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Host == "" || (u.Scheme != "https" && u.Scheme != "http")) throw new LeagueException("That isn't a website address");
            if (u.Scheme == "http" && !u.IsLoopback) throw new LeagueException("The address has to start with https://");
            return u.GetLeftPart(UriPartial.Authority);
        }

        private async Task<JToken> Call(string server, string token, string what, JObject? input, bool change)
        {
            var url = $"{server}/trpc/{what}";
            if (!change && input != null) url += "?input=" + Uri.EscapeDataString(input.ToString(Formatting.None));
            var ask = new Ask { Url = url, Token = token, Body = change ? (input ?? new JObject()).ToString(Formatting.None) : null };
            lock (_asked) _asked.Enqueue(ask);
            int status;
            string text;
            try
            {
                (status, text) = await ask.Done.Task.ConfigureAwait(Here);
            }
            catch (IOException e)
            {
                UnityEngine.Debug.Log($"League: can't reach {server}: {e.Message}"); // (never the request: it holds the sign-in)
                throw new LeagueException("Can't reach the website. Check your connection and try again.", false, e);
            }
            JObject body;
            try
            {
                // (Dates stay as text: they're read where they're wanted.)
                using var r = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
                body = JObject.Load(r);
            }
            catch (JsonException e)
            {
                throw new LeagueException(status >= 500 ? "The website is having trouble. Try again in a minute." : "There's no Hockey GM at that address", false, e);
            }
            if (body["error"] is JObject error)
            {
                var said = (string?)error["message"] ?? "The website said no";
                if (status == 400 && said.StartsWith("[")) said = "The website couldn't read what this app sent"; // a list of field errors
                throw new LeagueException(status == 401 && Website ? "Your sign-in has run out. Go back to the website and sign in again." : status == 401 && token != "" ? "Your sign-in has run out. Sign in again." : said, status == 400 || status == 403 || status == 404);
            }
            return body["result"]?["data"] ?? throw new LeagueException("There's no Hockey GM at that address");
        }

        private Task<JToken> Call(string what, JObject? input, bool change) =>
            SignedIn ? Call(_saved.Server, _saved.Token, what, input, change) : Task.FromException<JToken>(new LeagueException("Sign in first"));

        /// <summary>Ask the website for something as whoever is signed in; <paramref name="change"/> if it does something there.</summary>
        internal Task<JToken> Question(string what, JObject input, bool change = true) => Call(what, input, change);

        // ------------------------------------------------------------------ signing in

        /// <summary>Sign in with a one-time code from the website's Play page.</summary>
        public async Task SignIn(string address, string code)
        {
            var server = Address(address);
            if (code.Trim() == "") throw new LeagueException("Type the code from the website");
            var r = await Call(server, "", "play.link", new JObject { ["code"] = code.Trim() }, true).ConfigureAwait(Here);
            _saved = new Saved { Server = server, Token = (string)r["token"]!, Name = (string)r["displayName"]! };
            Save();
        }

        /// <summary>Forget the session here, and end it on the website if it can be reached.</summary>
        public async Task SignOut()
        {
            var (server, token) = (_saved.Server, _saved.Token);
            _saved = new Saved { Server = server };
            Save();
            try
            {
                if (token != "") await Call(server, token, "auth.logout", null, true).ConfigureAwait(Here);
            }
            catch (LeagueException)
            {
                // It runs out by itself.
            }
        }

        // ------------------------------------------------------------------ games

        public async Task<List<LeagueRow>> Games()
        {
            var r = await Call("play.mine", null, false).ConfigureAwait(Here);
            return r["leagues"]!.Select(Read).ToList();
        }

        /// <summary>Every league you're in, those where you have no team yet too, the newest first.</summary>
        public async Task<List<LeagueRow>> Leagues()
        {
            var games = await Games().ConfigureAwait(Here);
            var all = await Call("leagues.mine", null, false).ConfigureAwait(Here);
            return all.Select(l => games.Find(g => g.LeagueId == (string)l["id"]!) ?? new LeagueRow { LeagueId = (string)l["id"]!, Name = (string)l["name"]!, State = "no", Why = "You have no team yet" }).ToList();
        }

        /// <summary>Into a friend's league with its invite code: which one it is.</summary>
        public async Task<string> Join(string code)
        {
            if (code.Trim() == "") throw new LeagueException("Type the invite code");
            return (string)(await Call("leagues.join", new JObject { ["inviteCode"] = code.Trim() }, true).ConfigureAwait(Here))["id"]!;
        }

        private static LeagueRow Read(JToken l)
        {
            var (team, rules) = (l["team"]!, l["rules"]!);
            var row = new LeagueRow
            {
                LeagueId = (string)l["leagueId"]!,
                Name = (string)l["name"]!,
                Team = $"{team["city"]} {team["name"]}",
                TeamId = (string)team["id"]!,
                MinDifficulty = (string)rules["minDifficulty"]!,
                MinMinutes = (int)rules["minMinutes"]!,
                Hours = (double)rules["hours"]!,
                State = "no",
                Why = "No games right now",
            };
            if (!(l["next"] is JObject n)) return row;
            row.GameId = (int)n["gameId"]!;
            row.Home = (string?)n["side"] == "home";
            var city = (string)n["opponent"]!["city"]!;
            row.Opponent = row.Home ? $"{city} visits" : $"at {city}";
            if ((bool)n["playoff"]!) row.Opponent += $", playoffs game {n["gameNumber"]}";
            row.State = (string)n["state"]!;
            row.Why = (string?)n["why"] ?? "";
            row.Difficulty = (string?)n["difficulty"] ?? "";
            (row.Room, row.Rival) = ((string?)n["room"] ?? "", (string?)n["rival"] ?? "");
            if (n["deadline"]?.Type == JTokenType.String)
                row.Deadline = DateTime.Parse((string)n["deadline"]!, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
            return row;
        }

        /// <summary>Start a game: from here the league waits for its result. Asking again gives the same game back.</summary>
        public async Task<MatchSetup> Open(LeagueRow row, string difficulty, int minutes)
        {
            var r = await Call("play.open", new JObject
            {
                ["leagueId"] = row.LeagueId,
                ["gameId"] = row.GameId,
                ["difficulty"] = difficulty,
                ["minutes"] = minutes,
                ["version"] = CoreInfo.Version,
            }, true).ConfigureAwait(Here);
            return ContractJson.ReadSetup(r["setup"]!.ToString(Formatting.None));
        }

        /// <summary>To the other manager's result: it's right, or the sim should play the game.</summary>
        public Task Answer(LeagueRow row, bool agreed) => Call("play.answer", new JObject { ["leagueId"] = row.LeagueId, ["gameId"] = row.GameId, ["agreed"] = agreed }, true);

        // ------------------------------------------------------------------ results

        /// <summary>Results not yet with their league.</summary>
        public List<string> Waiting() =>
            Folder != null && Directory.Exists(ResultsDir) ? Directory.GetFiles(ResultsDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToList() : new List<string>();

        /// <summary>Put a finished game's result on disk, to be sent.</summary>
        public void Keep(LeagueGame game, MatchResult result)
        {
            if (Folder == null) return;
            Directory.CreateDirectory(ResultsDir);
            var kept = new JObject
            {
                ["server"] = _saved.Server,
                ["leagueName"] = game.LeagueName,
                ["send"] = new JObject { ["leagueId"] = game.LeagueId, ["gameId"] = game.GameId, ["result"] = JObject.Parse(ContractJson.Write(result)) },
            };
            var name = string.Concat($"{game.LeagueId}-{game.GameId}".Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_'));
            Replace(Path.Combine(ResultsDir, name + ".json"), kept.ToString(Formatting.None));
            Tell("Sending the result to the league...");
        }

        private void Tell(string note, bool trouble = false) => (Note, Trouble) = (note, trouble);

        /// <summary>Send every result that's waiting. Never throws: <see cref="Note"/> says how it went.</summary>
        public Task Send()
        {
            if (Waiting().Count == 0) return Task.CompletedTask;
            lock (_line)
            {
                // (One at a time: asked again while sending, it goes round once more.)
                _again = _busy;
                if (!_busy)
                {
                    _busy = true;
                    _sending = SendAll();
                }
                return _sending;
            }
        }

        private async Task SendAll()
        {
            while (true)
            {
                foreach (var file in Waiting()) await Send(file).ConfigureAwait(Here);
                lock (_line)
                {
                    if (!_again)
                    {
                        _busy = false;
                        return;
                    }
                    _again = false;
                }
            }
        }

        private async Task Send(string file)
        {
            try
            {
                var kept = JObject.Parse(File.ReadAllText(file));
                var league = (string?)kept["leagueName"];
                if (!SignedIn || (string?)kept["server"] != _saved.Server)
                {
                    Tell($"The result for {league} is saved. Sign in to {kept["server"]} to send it.", true);
                    return;
                }
                Tell("Sending the result to the league...");
                try
                {
                    var answer = await Call("play.submit", (JObject)kept["send"]!, true).ConfigureAwait(Here);
                    File.Delete(file);
                    Site.Save();
                    Tell((bool?)answer["waiting"] == true ? $"{league} has your result. It counts once the other manager's computer has sent the same one." : $"{league} has the result. It counts when the league sims this day.");
                }
                catch (LeagueException e) when (e.Final)
                {
                    // Kept aside, not deleted: it's somebody's game.
                    var aside = Path.Combine(Folder!, "refused");
                    Directory.CreateDirectory(aside);
                    Replace(Path.Combine(aside, Path.GetFileName(file)), File.ReadAllText(file));
                    File.Delete(file);
                    Tell($"{league} didn't take the result: {e.Message}", true);
                }
            }
            catch (LeagueException e)
            {
                Tell($"The result is saved on this computer and not sent yet. {e.Message}", true);
            }
            catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException)
            {
                Tell($"A saved result couldn't be read: {e.Message}", true);
            }
        }
    }
}
