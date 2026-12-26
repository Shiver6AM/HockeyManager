#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Online;
using Newtonsoft.Json.Linq;

namespace HockeyGM.Game
{
    /// <summary>
    /// People about to play each other, or together, from different computers (stages S13 and S14). One opens a room on the website and the others join
    /// with its six letters; the website tells each where the host is, and from there on they talk to each other directly
    /// (<see cref="OnlineMatch"/>). All on the main thread, <see cref="Update"/> once a frame.
    /// </summary>
    public sealed class OnlineRoom
    {
        /// <summary>Public servers that say what address this computer has from outside. They're told nothing else. (None in tests.)</summary>
        public static string[] Tellers = { "stun.l.google.com:19302", "stun.cloudflare.com:3478" };
        /// <summary>The website is asked who's there this often (seconds) before the game, and while it's on.</summary>
        private const float Often = 1.5f, Seldom = 10;
        /// <summary>A router forgets a way out that isn't used, some within half a minute. Until the game is on it's used this often (seconds).</summary>
        private const float KeepOpen = 12;
        private float _open = KeepOpen;
        private readonly List<IPEndPoint> _tellers = new List<IPEndPoint>();
        private string _told = "";
        /// <summary>By person: the website has heard from them lately. A program that crashed or was closed stays in its place, and nobody waits for it.</summary>
        private bool[] _there = Array.Empty<bool>();
        /// <summary>The league hasn't answered yet that the puck was dropped.</summary>
        private bool _begun;
        private Task? _beginning;
        /// <summary>Two routers that let each other in do it well within this many seconds.</summary>
        private const float Patience = 20;

        private readonly LeagueAccount _account;
        private readonly Door _door;
        private float _next = Often, _trying;
        private Task<JToken>? _asked;

        /// <summary>The six letters the other one types.</summary>
        public string Id { get; private set; } = "";
        public OnlineMatch Match { get; private set; } = null!;
        public bool Hosting => Match.Hosting;
        /// <summary>By person: the name, empty while nobody has the place, and the side.</summary>
        public string[] Names { get; private set; } = Array.Empty<string>();
        public string[] Sides { get; private set; } = Array.Empty<string>();
        /// <summary>And the position kept all game, empty for somebody who switches.</summary>
        public string[] Positions { get; private set; } = Array.Empty<string>();
        /// <summary>And whose it is and nobody else's, in a league's game: the other team's manager. Empty for the rest.</summary>
        public string[] KeptFor { get; private set; } = Array.Empty<string>();
        /// <summary>
        /// The league's game it is, on the computers its result comes from: the host's, and the other manager's if they play against each other.
        /// </summary>
        public LeagueGame? League { get; private set; }
        /// <summary>Who has been in the game at some time: a place nobody has had yet hasn't been left by anybody.</summary>
        private readonly HashSet<int> _been = new HashSet<int>();
        public bool Was(int person) => _been.Contains(person);
        /// <summary>More than two people are playing it now.</summary>
        public bool Many => Match.Game is { } g && Enumerable.Range(0, g.People.Count).Count(i => !g.People[i].Absent) > 2;
        /// <summary>Everybody who has joined has the game, and there's somebody besides the host. The computer plays in the places left.</summary>
        public bool Ready => Hosting && Everybody.Any(i => i != Me && Match.Here(i)) && Everybody.All(i => Match.Here(i) || KeptFor[i] == "" && !There(i));
        private IEnumerable<int> Everybody => Enumerable.Range(0, Names.Length);
        /// <summary>Somebody has this place, and their program is running.</summary>
        public bool There(int person) => Names[person] != "" && _there[person];
        public int Me { get; private set; }
        /// <summary>Why it can't be played any more, or null.</summary>
        public string? Trouble => _gone ?? Match.Trouble;
        private string? _gone;
        /// <summary>The other one is in the room, and still the two computers can't hear each other.</summary>
        public bool Stuck => _trying > Patience;
        public int Port => _door.Port;

        private OnlineRoom(LeagueAccount account, Door door) => (_account, _door) = (account, door);

        /// <summary>Open a room for this game. Its people are in the setup, whoever is here first.</summary>
        /// <param name="league">The league's game it is, if it's one's.</param>
        public static async Task<OnlineRoom> Open(LeagueAccount account, MatchSetup setup, LeagueGame? league = null)
        {
            var room = new OnlineRoom(account, OnlineMatch.Open()) { League = league };
            try
            {
                var at = await room.Addresses();
                var ask = new JObject
                {
                    ["version"] = CoreInfo.Version, ["addresses"] = at,
                    ["seats"] = new JArray(setup.People!.Select(p => p.Position is { } position ? new JObject { ["side"] = p.Side, ["position"] = position } : new JObject { ["side"] = p.Side })),
                };
                if (league is { Solo: false }) ask["league"] = new JObject { ["leagueId"] = league.LeagueId, ["gameId"] = league.GameId };
                var r = await room.Ask("online.open", ask);
                room.Match = new OnlineMatch(room._door, setup, 0, r["seats"]!.Select(s => Code((string)s["code"]!)).ToList());
                room.Read(r);
                return room;
            }
            catch
            {
                room._door.Dispose();
                throw;
            }
        }

        /// <summary>Into the room somebody else has opened.</summary>
        public static async Task<OnlineRoom> Join(LeagueAccount account, string code)
        {
            code = new string(code.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            if (code.Length != 6) throw new LeagueException("Type the six letters your friend sees");
            var room = new OnlineRoom(account, new Door());
            try
            {
                var at = await room.Addresses();
                var r = await room.Ask("online.join", new JObject { ["version"] = CoreInfo.Version, ["room"] = code, ["addresses"] = at });
                var me = (int)r["seat"]!;
                if (me == 0) throw new LeagueException("That's your own room. The other player needs an account of their own");
                room.Match = new OnlineMatch(room._door, Where(r["seats"]![0]!), Code((string)r["seats"]![me]!["code"]!));
                room.Read(r);
                return room;
            }
            catch
            {
                room._door.Dispose();
                throw;
            }
        }

        private bool _moving;

        /// <summary>
        /// Take another free place before the game. To the host he's whoever sits there, so he starts again with that place's invitation: he
        /// has left the old one, and is sent the game anew.
        /// </summary>
        public async Task Sit(int seat)
        {
            if (Hosting || _moving || seat == Me) return;
            _moving = true;
            try
            {
                var r = await Ask("online.sit", new JObject { ["room"] = Id, ["seat"] = seat });
                Match.Leave();
                var me = (int)r["seat"]!;
                Match = new OnlineMatch(_door, Where(r["seats"]![0]!), Code((string)r["seats"]![me]!["code"]!));
                Read(r);
            }
            finally
            {
                _moving = false;
            }
        }

        private static ulong Code(string hex) => ulong.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        private static List<IPEndPoint> Where(JToken seat)
        {
            var all = new List<IPEndPoint>();
            foreach (var a in seat["addresses"]!.Select(a => ((string)a!).Split(':')))
                if (a.Length == 2 && IPAddress.TryParse(a[0], out var ip) && int.TryParse(a[1], NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and < 65536)
                    all.Add(new IPEndPoint(ip, port));
            return all;
        }

        private async Task<JToken> Ask(string what, JObject input)
        {
            try
            {
                return await _account.Question(what, input);
            }
            catch (LeagueException e) when (e.Message.Contains("procedure"))
            {
                throw new LeagueException("That website doesn't have online play yet. It comes with its next version", true, e);
            }
        }

        /// <summary>Where this computer can be found: inside the house, and from outside if one of the servers says so in time.</summary>
        private async Task<JArray> Addresses()
        {
            var tellers = _tellers;
            foreach (var t in Tellers)
                try
                {
                    var (name, port) = (t.Split(':')[0], int.Parse(t.Split(':')[1], CultureInfo.InvariantCulture));
                    var found = Dns.GetHostAddressesAsync(name);
                    if (await Task.WhenAny(found, Task.Delay(2000)) != found) continue;
                    if (found.Result.FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) is { } ip) tellers.Add(new IPEndPoint(ip, port));
                }
                catch (Exception e) when (e is System.Net.Sockets.SocketException or AggregateException)
                {
                    // (Then the next one.)
                }
            for (var n = 0; n < 20 && tellers.Count > 0 && _door.Outside == null; n++)
            {
                if (n % 5 == 0) foreach (var t in tellers) _door.Ask(t);
                await Task.Delay(100);
                _door.Listen((_, _) => { });
            }
            var at = At();
            _told = at.ToString();
            return at;
        }

        private JArray At()
        {
            var all = _door.Inside();
            if (_door.Outside != null) all.Add(_door.Outside);
            return new JArray(all.Select(a => a.ToString()));
        }

        private void Read(JToken r)
        {
            Id = (string)r["room"]!;
            Me = (int)r["seat"]!;
            var seats = r["seats"]!;
            Names = seats.Select(s => (bool)s["here"]! || (string?)s["name"] != null ? (string?)s["name"] ?? "" : "").ToArray();
            _there = seats.Select(s => (bool)s["here"]!).ToArray();
            Sides = seats.Select(s => (string)s["side"]!).ToArray();
            Positions = seats.Select(s => (string?)s["position"] ?? "").ToArray();
            KeptFor = seats.Select(s => (string?)s["keptFor"] ?? "").ToArray();
            if (League == null && r["league"] is JObject l) League = new LeagueGame { LeagueId = (string)l["leagueId"]!, GameId = (int)l["gameId"]!, LeagueName = (string)l["name"]! };
            if (!Hosting)
            {
                Match.Reach(Where(seats[0]!));
                return;
            }
            var i = 0;
            foreach (var s in seats)
            {
                if (i != Me) Match.Reach(i, Where(s), Code((string)s["code"]!));
                i++;
            }
        }

        /// <summary>What a person is called on screen.</summary>
        public string Name(int person) => person >= 0 && person < Names.Length && Names[person] != "" ? Names[person] : "The other player";

        /// <summary>Once a frame, from the moment there is one. While the game is on, that hears from the other computer itself.</summary>
        public void Update(float dt, bool playing)
        {
            if (!playing) Match.Listen(dt);
            if (Match.Game is { } game && playing)
                for (var i = 0; i < game.People.Count; i++) if (!game.People[i].Absent) _been.Add(i);
            Tell();
            if (!playing && _tellers.Count > 0 && (_open -= dt) <= 0)
            {
                _open = KeepOpen;
                _door.Ask(_tellers[0]);
            }
            var there = Everybody.Any(i => i != Me && There(i));
            var reached = Hosting ? Ready : Match.Here(Me);
            _trying = there && !reached && !playing ? _trying + dt : 0;
            if (_asked is { IsCompleted: true } done)
            {
                _asked = null;
                if (_moving || !done.IsFaulted && (int)done.Result["seat"]! != Me)
                {
                    // (Asked before he moved.)
                }
                else if (!done.IsFaulted) Read(done.Result);
                else if (!reached && !playing && done.Exception!.GetBaseException() is LeagueException { Final: true } e) _gone = e.Message;
                // (Once they've found each other the website isn't needed.)
            }
            if (_asked != null || (_next -= dt) > 0) return;
            _next = playing ? Seldom : Often;
            var look = new JObject { ["room"] = Id };
            var at = At();
            if (!playing && at.ToString() != _told) (_told, look["addresses"]) = (at.ToString(), at);
            _asked = Ask("online.look", look);
        }

        /// <summary>The puck is dropped. A friends' league is told, so its game isn't called off any more.</summary>
        public void Begin()
        {
            _begun = Hosting && League is { Solo: false };
            Tell();
        }

        /// <summary>Until the league has answered, whatever it says: a result isn't taken from a game that never began.</summary>
        private void Tell()
        {
            if (!_begun || _beginning is { IsCompleted: false }) return;
            if (_beginning is { } done && (!done.IsFaulted || done.Exception!.GetBaseException() is LeagueException { Final: true })) _begun = false;
            else _beginning = Telling(_beginning == null ? 0 : 5000);
        }

        private async Task Telling(int wait)
        {
            await Task.Delay(wait);
            await Ask("play.begin", new JObject { ["leagueId"] = League!.LeagueId, ["gameId"] = League.GameId });
        }

        /// <param name="keep">He may be back: his place in the room stays his. The host's room goes either way.</param>
        public void Leave(bool keep)
        {
            Match.Leave();
            Match.Dispose();
            if (Id != "" && (Hosting || !keep)) _ = Quietly(Ask("online.leave", new JObject { ["room"] = Id }));
        }

        private static async Task Quietly(Task t)
        {
            try
            {
                await t;
            }
            catch (LeagueException)
            {
                // The room runs out by itself.
            }
        }
    }
}
