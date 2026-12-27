#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Online;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace HockeyGM.Game
{
    /// <summary>
    /// People about to play each other, or together, from different computers (stages S13 and S14). One opens a room and the others join with its
    /// code. The host's computer keeps the room, and Unity Relay introduces them: nobody needs an account. A friends' league's game has its room on
    /// the website, which knows whose game it is. From there on they talk to each other directly when their routers let them, and by the relay when
    /// not (<see cref="OnlineMatch"/>). All on the main thread, <see cref="Update"/> once a frame.
    /// </summary>
    public sealed class OnlineRoom
    {
        /// <summary>Public servers that say what address this computer has from outside. They're told nothing else. (None in tests.)</summary>
        public static string[] Tellers = { "stun.l.google.com:19302", "stun.cloudflare.com:3478" };
        /// <summary>Whoever keeps the room is asked who's there this often (seconds) before the game, and while it's on.</summary>
        private const float Often = 1.5f, Seldom = 10;
        /// <summary>A router forgets a way out that isn't used, some within half a minute. Until the game is on it's used this often (seconds).</summary>
        private const float KeepOpen = 12;
        private float _open = KeepOpen;
        private readonly List<IPEndPoint> _tellers = new List<IPEndPoint>();
        private string _told = "";
        /// <summary>By person: they have been heard from lately. A program that crashed or was closed stays in its place, and nobody waits for it.</summary>
        private bool[] _there = Array.Empty<bool>();
        /// <summary>The league hasn't answered yet that the puck was dropped.</summary>
        private bool _begun;
        private Task? _beginning;
        /// <summary>Two routers that let each other in do it well within this many seconds; a league's guest tries the relay after the first.</summary>
        private const float Patience = 20, Straight = 4;

        /// <summary>Unity's web service. (Tests have one of their own.)</summary>
        public static RelayDesk.Http Http = Web;
        /// <summary>Where Unity's number for this computer is kept, or null to be somebody new each time.</summary>
        public static string? Remembered;

        private LeagueAccount? _account;
        private readonly Door _door;
        private Keeper _keeper = null!;
        private Relay? _relay;
        private Task<Relay>? _finding;
        private float _next, _trying;
        private Task<RoomNews>? _asked;

        /// <summary>The code the others type.</summary>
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

        private OnlineRoom(Door door) => _door = door;

        // ------------------------------------------------------------------ who keeps the room

        /// <summary>Whoever knows who's in the room.</summary>
        private abstract class Keeper
        {
            /// <summary>Asked this often (seconds) before the game, and while it's on.</summary>
            public virtual float Often => OnlineRoom.Often;
            public virtual float Seldom => OnlineRoom.Seldom;
            /// <param name="at">Where this computer may be found now, or null if that's what was said before.</param>
            public abstract Task<RoomNews> Look(List<IPEndPoint>? at);
            public abstract Task<RoomNews> Sit(int seat);
            public abstract void Leave();
            public virtual void Wait(float dt)
            {
            }
        }

        /// <summary>The website, for a friends' league's game.</summary>
        private sealed class Website : Keeper
        {
            private readonly OnlineRoom _room;
            private readonly LeagueAccount _account;
            private string _id = "";
            public Website(OnlineRoom room, LeagueAccount account) => (_room, _account) = (room, account);

            public static JArray Say(List<IPEndPoint> at) => new JArray(at.Select(a => a.ToString()));

            public async Task<RoomNews> Ask(string what, JObject input)
            {
                JToken r;
                try
                {
                    r = await _account.Question(what, input);
                }
                catch (LeagueException e) when (e.Message.Contains("procedure"))
                {
                    throw new LeagueException("That website doesn't have online play yet. It comes with its next version", true, e);
                }
                _id = (string)r["room"]!;
                if (_room.League == null && r["league"] is JObject l) _room.League = new LeagueGame { LeagueId = (string)l["leagueId"]!, GameId = (int)l["gameId"]!, LeagueName = (string)l["name"]! };
                return new RoomNews
                {
                    Room = _id, Seat = (int)r["seat"]!, Relay = (string?)r["relay"] ?? "", Seats = r["seats"]!.Select(s => new RoomSeat
                    {
                        Side = (string)s["side"]!, Position = (string?)s["position"] ?? "", KeptFor = (string?)s["keptFor"] ?? "", Name = (string?)s["name"] ?? "", Here = (bool)s["here"]!,
                        Code = ulong.TryParse((string?)s["code"], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code) ? code : 0, At = Where(s),
                    }).ToList(),
                };
            }

            private static List<IPEndPoint> Where(JToken seat)
            {
                var all = new List<IPEndPoint>();
                foreach (var a in seat["addresses"]!.Select(a => ((string)a!).Split(':')))
                    if (a.Length == 2 && IPAddress.TryParse(a[0], out var ip) && int.TryParse(a[1], NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and < 65536)
                        all.Add(new IPEndPoint(ip, port));
                return all;
            }

            public override Task<RoomNews> Look(List<IPEndPoint>? at)
            {
                var look = new JObject { ["room"] = _id };
                if (at != null) look["addresses"] = Say(at);
                return Ask("online.look", look);
            }

            public override Task<RoomNews> Sit(int seat) => Ask("online.sit", new JObject { ["room"] = _id, ["seat"] = seat });
            public override void Leave() => _ = Quietly(_account.Question("online.leave", new JObject { ["room"] = _id }));
        }

        /// <summary>This computer, for the host.</summary>
        private sealed class Own : Keeper
        {
            private readonly Lobby _lobby;
            public Own(Lobby lobby) => _lobby = lobby;
            public override float Often => 0.25f;
            public override float Seldom => 1;
            public override void Wait(float dt) => _lobby.Wait(dt);
            public override Task<RoomNews> Sit(int seat) => throw new LeagueException("The host's place is part of the game. Open another room to change it");
            public override void Leave()
            {
            }

            public override Task<RoomNews> Look(List<IPEndPoint>? at)
            {
                if (at != null) _lobby.Host(at);
                return Task.FromResult(_lobby.News());
            }
        }

        /// <summary>The host's computer, for the others.</summary>
        private sealed class Far : Keeper
        {
            private readonly OnlineRoom _room;
            public readonly Caller Caller;
            public Far(OnlineRoom room, Caller caller) => (_room, Caller) = (room, caller);
            public override void Wait(float dt) => Caller.Wait(dt);
            public override Task<RoomNews> Look(List<IPEndPoint>? at) => Caller.Look(at ?? _room.At());
            public override Task<RoomNews> Sit(int seat) => Caller.Sit(seat, _room.At());
            public override void Leave() => Caller.Leave();
        }

        // ------------------------------------------------------------------ the relay

        private static RelayDesk Desk() => new RelayDesk(Application.cloudProjectId, (m, u, h, b) => Http(m, u, h, b), () => Remembered != null && File.Exists(Remembered) ? File.ReadAllText(Remembered) : null, s =>
        {
            if (Remembered == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Remembered)!);
                File.WriteAllText(Remembered, s);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // (Then he's somebody new next time.)
            }
        });

        private static async Task<(int, string)> Web(string method, string url, (string Name, string Value)[] headers, string? body)
        {
            using var web = new UnityWebRequest(url, method) { downloadHandler = new DownloadHandlerBuffer(), timeout = 12, redirectLimit = 0 };
            if (body != null) web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" };
            foreach (var (name, value) in headers) web.SetRequestHeader(name, value);
            for (var asked = web.SendWebRequest(); !asked.isDone;) await Task.Delay(15);
            return ((int)web.responseCode, web.downloadHandler.text ?? "");
        }

        private Relay To(RelayPlace place) => _relay = new Relay(_door.To(place.At), place);

        /// <summary>A place on the relay for a host, with room for everybody to come back a few times.</summary>
        private static Task<RelayPlace> Place(int people) => Desk().Open(Math.Min(100, 3 * people), RelayDesk.Near(TimeZoneInfo.Local.BaseUtcOffset.TotalHours));

        /// <summary>Until this is answered there's no match yet to hear from the others: that's done here. (The relay forgets who says nothing for ten seconds.)</summary>
        private async Task<T> Meanwhile<T>(Task<T> what)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var last = 0.0; !what.IsCompleted; await Task.Delay(15))
            {
                var dt = clock.Elapsed.TotalSeconds - last;
                last += dt;
                _door.Listen((_, _) => { });
                _relay?.Listen(dt, (_, _) => false);
                _keeper?.Wait((float)dt);
            }
            return await what;
        }

        /// <summary>What went wrong, as the pages say it.</summary>
        private static async Task<T> Plainly<T>(Func<Task<T>> what)
        {
            try
            {
                return await what();
            }
            catch (RoomException e)
            {
                throw new LeagueException(e.Message, true, e);
            }
        }

        // ------------------------------------------------------------------ opening and joining

        /// <summary>Open a room for this game. Its people are in the setup, whoever is here first.</summary>
        /// <param name="league">The league's game it is, if it's one's. A friends' league's is on the website.</param>
        public static async Task<OnlineRoom> Open(LeagueAccount account, MatchSetup setup, LeagueGame? league = null)
        {
            var room = new OnlineRoom(OnlineMatch.Open()) { League = league, _account = account };
            try
            {
                var people = setup.People!;
                return await Plainly(async () =>
                {
                    RoomNews news;
                    if (league is { Solo: false })
                    {
                        // (The relay is only for when they can't reach each other: without it they can still try.)
                        var place = room.Meanwhile(Place(people.Count));
                        var at = await room.Addresses();
                        if (await Quietly(place) && room.To(place.Result) is var relay) await room.Meanwhile(Bound(relay));
                        var ask = new JObject
                        {
                            ["version"] = CoreInfo.Version, ["addresses"] = Website.Say(at),
                            ["seats"] = new JArray(people.Select(p => p.Position is { } position ? new JObject { ["side"] = p.Side, ["position"] = position } : new JObject { ["side"] = p.Side })),
                            ["league"] = new JObject { ["leagueId"] = league.LeagueId, ["gameId"] = league.GameId },
                        };
                        if (room._relay is { Bound: true }) ask["relay"] = place.Result.Code;
                        var site = new Website(room, account);
                        news = await room.Meanwhile(site.Ask("online.open", ask));
                        room._keeper = site;
                    }
                    else
                    {
                        var place = await Place(people.Count);
                        var lobby = new Lobby(place.Code, people[0].Name ?? "", people.Select(p => (p.Side, p.Position)));
                        room.To(place).Desk = lobby.Hear;
                        lobby.Host(await room.Meanwhile(room.Addresses()));
                        if (!await room.Meanwhile(Bound(room._relay!))) throw new LeagueException("Unity's relay doesn't answer. A firewall may be in the way");
                        room._keeper = new Own(lobby);
                        news = lobby.News();
                    }
                    room.Match = new OnlineMatch(room._door, setup, 0, news.Seats.Select(s => s.Code).ToList()) { Relay = room._relay };
                    room.Read(news);
                    return room;
                });
            }
            catch
            {
                room.Shut();
                throw;
            }
        }

        private static async Task<bool> Bound(Relay relay)
        {
            for (var n = 0; n < 60 && !relay.Bound; n++) await Task.Delay(100);
            return relay.Bound;
        }

        /// <summary>
        /// Into the room somebody else has opened, with the code he sees. A friends' league's room has one of the website's, for whoever has an
        /// account there.
        /// </summary>
        public static async Task<OnlineRoom> Join(LeagueAccount account, string code, string name)
        {
            code = RelayDesk.Tidy(code);
            if (code.Length < 6) throw new LeagueException("Type the code your friend sees");
            if (!RelayDesk.Could(code)) return account.SignedIn ? await Join(account, code) : throw new LeagueException(RelayDesk.NoGame);
            var room = new OnlineRoom(new Door());
            try
            {
                return await Plainly(async () =>
                {
                    var at = room.Addresses();
                    var place = await Desk().Join(code);
                    var caller = new Caller(room.To(place).ToHost!, place.Person, name);
                    room._relay!.Desk = (packet, _) => caller.Hear(packet);
                    room._keeper = new Far(room, caller);
                    var news = await room.Meanwhile(caller.Join(await room.Meanwhile(at)));
                    news.Room = code;
                    room.Into(news);
                    return room;
                });
            }
            catch (LeagueException e) when (e.Message == RelayDesk.NoGame && account.SignedIn)
            {
                room.Shut();
                return await Join(account, code);
            }
            catch
            {
                room.Shut();
                throw;
            }
        }

        /// <summary>Into a room on the website: a friends' league's game.</summary>
        public static async Task<OnlineRoom> Join(LeagueAccount account, string code)
        {
            var room = new OnlineRoom(new Door());
            try
            {
                var site = new Website(room, account);
                var at = await room.Addresses();
                var news = await site.Ask("online.join", new JObject { ["version"] = CoreInfo.Version, ["room"] = RelayDesk.Tidy(code), ["addresses"] = Website.Say(at) });
                if (news.Seat == 0) throw new LeagueException("That's your own room. The other player needs an account of their own");
                room._keeper = site;
                room.Into(news);
                return room;
            }
            catch
            {
                room.Shut();
                throw;
            }
        }

        /// <summary>He has this place now: the game is sent to him as its invitation says.</summary>
        private void Into(RoomNews news)
        {
            Match = new OnlineMatch(_door, news.Seats[0].At, news.Seats[news.Seat].Code) { Relay = _relay };
            Read(news);
        }

        private void Shut()
        {
            _relay?.Close();
            _door.Dispose();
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
                var news = await Plainly(() => _keeper.Sit(seat));
                Match.Leave();
                Into(news);
            }
            finally
            {
                _moving = false;
            }
        }

        /// <summary>Where this computer can be found: inside the house, and from outside if one of the servers says so in time.</summary>
        private async Task<List<IPEndPoint>> Addresses()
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
            _told = string.Join(" ", at);
            return at;
        }

        private List<IPEndPoint> At()
        {
            var all = _door.Inside();
            if (_door.Outside != null) all.Add(_door.Outside);
            return all;
        }

        private void Read(RoomNews news)
        {
            if (news.Room != "") Id = news.Room;
            Me = news.Seat;
            var seats = news.Seats;
            Names = seats.Select(s => s.Name).ToArray();
            _there = seats.Select(s => s.Here).ToArray();
            Sides = seats.Select(s => s.Side).ToArray();
            Positions = seats.Select(s => s.Position).ToArray();
            KeptFor = seats.Select(s => s.KeptFor).ToArray();
            _others = news.Relay;
            if (!Hosting) Match.Reach(seats[0].At);
            else for (var i = 1; i < seats.Count; i++) Match.Reach(i, seats[i].At, seats[i].Code);
        }

        /// <summary>The code of a relay the host can be reached by, in a room on the website.</summary>
        private string _others = "";

        /// <summary>The host hasn't been reached straight: get to him by his relay as well.</summary>
        private async Task<Relay> Find(string code)
        {
            var place = await Desk().Join(code);
            return new Relay(_door.To(place.At), place);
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
            _keeper.Wait(dt);
            var there = Everybody.Any(i => i != Me && There(i));
            var reached = Hosting ? Ready : Match.Here(Me);
            _trying = there && !reached && !playing ? _trying + dt : 0;
            if (_relay == null && _finding == null && !Hosting && _others != "" && _trying > Straight) _finding = Find(_others);
            if (_relay == null && _finding is { IsCompletedSuccessfully: true }) Match.Relay = _relay = _finding.Result;
            // (Nobody new can come once the relay has let the room go. Those who are here can still play.)
            if (_keeper is Own && _relay!.Gone && !reached && !playing) _gone = "The room's code has run out. Open another room";
            if (_asked is { IsCompleted: true } done)
            {
                _asked = null;
                if (_moving || !done.IsFaulted && done.Result.Seat != Me)
                {
                    // (Asked before he moved.)
                }
                else if (!done.IsFaulted) Read(done.Result);
                else if (!reached && !playing && done.Exception!.GetBaseException() is LeagueException { Final: true } or RoomException) _gone = done.Exception!.GetBaseException().Message;
                // (Once they've found each other nobody has to be asked.)
            }
            if (_asked != null || _moving || (_next -= dt) > 0) return;
            _next = playing ? _keeper.Seldom : _keeper.Often;
            var at = At();
            var now = string.Join(" ", at);
            var news = !playing && now != _told;
            if (news) _told = now;
            _asked = _keeper.Look(news ? at : null);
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
            await _account!.Question("play.begin", new JObject { ["leagueId"] = League!.LeagueId, ["gameId"] = League.GameId });
        }

        /// <param name="keep">He may be back: his place in the room stays his. The host's room goes either way.</param>
        public void Leave(bool keep)
        {
            Match.Leave();
            if (Hosting || !keep) _keeper.Leave();
            Match.Dispose();
        }

        /// <returns>It went well.</returns>
        private static async Task<bool> Quietly(Task t)
        {
            try
            {
                await t;
                return true;
            }
            catch (Exception e) when (e is LeagueException or RoomException)
            {
                // (A room runs out by itself.)
                return false;
            }
        }
    }
}
