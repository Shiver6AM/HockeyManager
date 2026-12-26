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
    /// Two people about to play each other, or together, from different computers (stage S13). One opens a room on the website and the other joins
    /// with its six letters; the website tells each where the other is, and from there on they talk to each other directly
    /// (<see cref="OnlineMatch"/>). All on the main thread, <see cref="Update"/> once a frame.
    /// </summary>
    public sealed class OnlineRoom
    {
        /// <summary>Public servers that say what address this computer has from outside. They're told nothing else. (None in tests.)</summary>
        public static string[] Tellers = { "stun.l.google.com:19302", "stun.cloudflare.com:3478" };
        /// <summary>The website is asked who's there this often (seconds) before the game, and while it's on.</summary>
        private const float Often = 1.5f, Seldom = 10;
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
        public int Me { get; private set; }
        /// <summary>Why it can't be played any more, or null.</summary>
        public string? Trouble => _gone ?? Match.Trouble;
        private string? _gone;
        /// <summary>The other one is in the room, and still the two computers can't hear each other.</summary>
        public bool Stuck => _trying > Patience;
        public int Port => _door.Port;

        private OnlineRoom(LeagueAccount account, Door door) => (_account, _door) = (account, door);

        /// <summary>Open a room for this game. Its people are in the setup, whoever is here first.</summary>
        public static async Task<OnlineRoom> Open(LeagueAccount account, MatchSetup setup)
        {
            var room = new OnlineRoom(account, OnlineMatch.Open());
            try
            {
                var at = await room.Addresses();
                var r = await room.Ask("online.open", new JObject
                {
                    ["version"] = CoreInfo.Version, ["addresses"] = at,
                    ["seats"] = new JArray(setup.People!.Select(p => new JObject { ["side"] = p.Side })),
                });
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
            var tellers = new List<IPEndPoint>();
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
            Sides = seats.Select(s => (string)s["side"]!).ToArray();
            if (!Hosting) return;
            var i = 0;
            foreach (var s in seats)
            {
                if (i != Me) Match.Reach(i, Where(s));
                i++;
            }
        }

        /// <summary>What a person is called on screen.</summary>
        public string Name(int person) => person >= 0 && person < Names.Length && Names[person] != "" ? Names[person] : "The other player";

        /// <summary>Once a frame, from the moment there is one. While the game is on, that hears from the other computer itself.</summary>
        public void Update(float dt, bool playing)
        {
            if (!playing) Match.Listen(dt);
            var there = Names.Where((n, i) => i != Me && n != "").Any();
            var reached = Hosting ? Enumerable.Range(0, Names.Length).All(Match.Here) : Match.Here(Me);
            _trying = there && !reached && !playing ? _trying + dt : 0;
            if (_asked is { IsCompleted: true } done)
            {
                _asked = null;
                if (!done.IsFaulted) Read(done.Result);
                else if (!reached && !playing && done.Exception!.GetBaseException() is LeagueException { Final: true } e) _gone = e.Message;
                // (Once they've found each other the website isn't needed.)
            }
            if (_asked != null || (_next -= dt) > 0) return;
            _next = playing ? Seldom : Often;
            _asked = Ask("online.look", new JObject { ["room"] = Id });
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
