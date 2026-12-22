#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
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
    }

    /// <summary>One of your leagues, and your team's next game there.</summary>
    public sealed class LeagueRow
    {
        public string LeagueId = "", Name = "", Team = "", TeamId = "";
        /// <summary>"at Milwaukee" or "Milwaukee visits"; empty when there's no game.</summary>
        public string Opponent = "";
        public bool Home;
        public int GameId = -1;
        /// <summary>ready, playing, played, taken, late, given-up or no.</summary>
        public string State = "";
        public string Why = "";
        public string MinDifficulty = "rookie", Difficulty = "";
        public int MinMinutes = 5;
        public double Hours = 3;
        public DateTime? Deadline;
    }

    /// <summary>
    /// The desktop app's side of a league on the website: signing in with a code, your games, and sending results. A
    /// result goes to disk before it goes anywhere, and stays there until the league has it or has refused it.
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
            public readonly TaskCompletionSource<(int Status, string Text)> Done = new TaskCompletionSource<(int, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private readonly Queue<Ask> _asked = new Queue<Ask>();
        private readonly List<Ask> _out = new List<Ask>();
        private readonly SemaphoreSlim _sending = new SemaphoreSlim(1, 1);
        private Saved _saved = new Saved();

        /// <summary>Where it's all kept; null keeps nothing (tests of other things).</summary>
        public string? Folder { get; }
        public string Server => _saved.Server;
        public string Name => _saved.Name;
        public bool SignedIn => _saved.Token != "";
        /// <summary>How sending is going, for the screens.</summary>
        public string Note { get; private set; } = "";
        /// <summary>The note is bad news.</summary>
        public bool Trouble { get; private set; }

        public LeagueAccount(string? folder)
        {
            Folder = folder;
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
            if (Folder == null) return;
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
                    a.Web = new UnityWebRequest(a.Url, a.Body == null ? "GET" : "POST") { downloadHandler = new DownloadHandlerBuffer(), timeout = TimeoutSeconds, redirectLimit = 0 };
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
                if (!web.isDone) continue;
                _out.RemoveAt(i);
                // (An answer of 400 or 500 is still an answer; no status at all is nobody there.)
                if (web.responseCode > 0 && web.result != UnityWebRequest.Result.DataProcessingError) a.Done.TrySetResult(((int)web.responseCode, web.downloadHandler.text ?? ""));
                else a.Done.TrySetException(new IOException(web.error ?? "no answer"));
                web.Dispose();
            }
        }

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
                (status, text) = await ask.Done.Task.ConfigureAwait(false);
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
                throw new LeagueException(status == 401 && token != "" ? "Your sign-in has run out. Sign in again." : said, status == 400 || status == 403 || status == 404);
            }
            return body["result"]?["data"] ?? throw new LeagueException("There's no Hockey GM at that address");
        }

        private Task<JToken> Call(string what, JObject? input, bool change) =>
            SignedIn ? Call(_saved.Server, _saved.Token, what, input, change) : Task.FromException<JToken>(new LeagueException("Sign in first"));

        // ------------------------------------------------------------------ signing in

        /// <summary>Sign in with a one-time code from the website's Play page.</summary>
        public async Task SignIn(string address, string code)
        {
            var server = Address(address);
            if (code.Trim() == "") throw new LeagueException("Type the code from the website");
            var r = await Call(server, "", "play.link", new JObject { ["code"] = code.Trim() }, true).ConfigureAwait(false);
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
                if (token != "") await Call(server, token, "auth.logout", null, true).ConfigureAwait(false);
            }
            catch (LeagueException)
            {
                // It runs out by itself.
            }
        }

        // ------------------------------------------------------------------ games

        public async Task<List<LeagueRow>> Games()
        {
            var r = await Call("play.mine", null, false).ConfigureAwait(false);
            return r["leagues"]!.Select(Read).ToList();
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
            }, true).ConfigureAwait(false);
            return ContractJson.ReadSetup(r["setup"]!.ToString(Formatting.None));
        }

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
        public async Task Send()
        {
            if (Waiting().Count == 0) return;
            await _sending.WaitAsync().ConfigureAwait(false);
            try
            {
                foreach (var file in Waiting()) await Send(file).ConfigureAwait(false);
            }
            finally
            {
                _sending.Release();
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
                    await Call("play.submit", (JObject)kept["send"]!, true).ConfigureAwait(false);
                    File.Delete(file);
                    Tell($"{league} has the result. It counts when the league sims this day.");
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
