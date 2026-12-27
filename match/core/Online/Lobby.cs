using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace HockeyGM.Match.Online
{
    /// <summary>One place in a room, as one of the people in it may know it.</summary>
    public sealed class RoomSeat
    {
        public string Side = "home", Position = "", KeptFor = "", Name = "";
        /// <summary>He has been heard from lately.</summary>
        public bool Here;
        /// <summary>What his packets begin with, or 0: only he and the host are told. And where he may be: the host is told, and everybody is told where the host is.</summary>
        public ulong Code;
        public List<IPEndPoint> At = new List<IPEndPoint>();
    }

    /// <summary>Who's in a room.</summary>
    public sealed class RoomNews
    {
        public string Room = "";
        public int Seat;
        public List<RoomSeat> Seats = new List<RoomSeat>();
        /// <summary>The code of a relay they can all reach each other by, if they come to need it.</summary>
        public string Relay = "";
    }

    /// <summary>It can't be done, in words to show.</summary>
    public sealed class RoomException : Exception
    {
        public RoomException(string message, Exception? inner = null) : base(message, inner)
        {
        }
    }

    /// <summary>What the people in a room ask of its host, and are told: not the game's packets.</summary>
    internal static class Talk
    {
        public enum Want : byte { Join = 1, Look, Sit, Leave }

        public static bool Is(byte[] p) => p.Length >= Writer.Header && p[0] == 'H' && p[1] == 'G' && (Kind)p[2] is Kind.Ask or Kind.Answer;

        public static void Write(Writer w, IEnumerable<IPEndPoint> at)
        {
            var all = at.Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).Take(5).ToList();
            w.Byte((byte)all.Count);
            foreach (var a in all)
            {
                w.Bytes(a.Address.GetAddressBytes(), 0, 4);
                w.Short((ushort)a.Port);
            }
        }

        public static List<IPEndPoint> At(Reader r)
        {
            var all = new List<IPEndPoint>();
            for (int n = r.Byte(); n > 0; n--) all.Add(new IPEndPoint(new IPAddress(r.Bytes(4)), r.Short()));
            return all;
        }

        /// <summary>A name as it's shown to the others.</summary>
        public static string Name(string s)
        {
            s = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (s.Length > 20) s = s.Substring(0, char.IsHighSurrogate(s[19]) ? 19 : 20);
            return s == "" ? "Player" : s;
        }
    }

    /// <summary>
    /// The room at the host's: who sits where. It's what the website does for a friends' league's game (server/src/rooms.ts), on the host's own
    /// computer, so nobody needs an account anywhere. The others get here by the relay, with its code.
    /// </summary>
    public sealed class Lobby
    {
        /// <summary>Somebody who hasn't asked for this long (seconds) has gone quiet.</summary>
        private const double Quiet = 30;

        private sealed class Place
        {
            public string Side = "home", Position = "", Name = "";
            public ulong Code, Person;
            public List<IPEndPoint> At = new List<IPEndPoint>();
            public double Seen;
        }

        private readonly Place[] _places;
        private readonly string _room;
        private double _now;

        public Lobby(string room, string name, IEnumerable<(string Side, string? Position)> seats)
        {
            _room = room;
            _places = seats.Select(s => new Place { Side = s.Side, Position = s.Position ?? "", Code = Fresh() }).ToArray();
            _places[0].Name = Talk.Name(name);
        }

        private static ulong Fresh()
        {
            var b = new byte[8];
            using var r = RandomNumberGenerator.Create();
            r.GetBytes(b);
            return BitConverter.ToUInt64(b, 0) | 1;
        }

        public void Wait(double dt) => _now += dt;

        /// <summary>Where the host may be, which everybody is told.</summary>
        public void Host(IEnumerable<IPEndPoint> at) => _places[0].At = at.ToList();

        /// <summary>The room as the host knows it, who knows everything.</summary>
        public RoomNews News() => For(0);

        private RoomNews For(int me) => new RoomNews
        {
            Room = _room, Seat = me, Seats = _places.Select((p, i) => new RoomSeat
            {
                Side = p.Side, Position = p.Position, Name = p.Name, Here = i == 0 || p.Name != "" && _now - p.Seen < Quiet,
                Code = me == 0 || i == me ? p.Code : 0, At = me == 0 || i == 0 ? p.At : new List<IPEndPoint>(),
            }).ToList(),
        };

        /// <summary>Somebody asks something. Asked twice, it's answered twice and done once.</summary>
        public void Hear(byte[] packet, ILink link)
        {
            try
            {
                var r = new Reader(packet);
                r.Bytes(2);
                if ((Kind)r.Byte() != Kind.Ask) return;
                var person = r.Long();
                if (person == 0) return;
                var w = new Writer(Kind.Answer, person);
                w.Int(r.Int());
                try
                {
                    var me = Do(person, r);
                    w.Byte(1);
                    if (me >= 0) Write(w, For(me));
                }
                catch (RoomException e)
                {
                    w.Byte(0);
                    w.Text(e.Message);
                }
                link.Send(w.Done());
            }
            catch (BadPacket)
            {
            }
        }

        private int Do(ulong person, Reader r)
        {
            var want = (Talk.Want)r.Byte();
            var (version, name, to, at) = (r.Text(), Talk.Name(r.Text()), (int)r.Byte(), Talk.At(r));
            var me = Array.FindIndex(_places, 1, p => p.Person == person);
            void Take(int i) => (_places[i].Person, _places[i].Name, _places[i].At, _places[i].Seen) = (person, name, at, _now);
            switch (want)
            {
                case Talk.Want.Join:
                    if (version != CoreInfo.Version) throw new RoomException($"The host plays version {CoreInfo.Version} and you have {version}. Everyone needs the same one");
                    if (me < 0) me = Array.FindIndex(_places, 1, p => p.Person == 0);
                    // (Whoever has gone quiet has his place kept for him, but not from somebody who's here when there's no other.)
                    if (me < 0) me = Array.FindIndex(_places, 1, p => _now - p.Seen >= Quiet);
                    if (me < 0) throw new RoomException("The game is full");
                    if (_places[me].Person != person) Empty(me);
                    Take(me);
                    return me;
                case Talk.Want.Leave:
                    if (me > 0) Empty(me);
                    return -1;
            }
            if (me < 0) throw new RoomException("You're not in that game any more");
            if (want == Talk.Want.Sit && to != me)
            {
                if (to == 0 || to >= _places.Length) throw new RoomException("There's no such place");
                if (_places[to].Person != 0) throw new RoomException("Somebody has that place already");
                Empty(me);
                me = to;
            }
            Take(me);
            return me;
        }

        /// <summary>(With a new code, so whoever sits there next isn't taken for him.)</summary>
        private void Empty(int i) => _places[i] = new Place { Side = _places[i].Side, Position = _places[i].Position, Code = Fresh() };

        private static void Write(Writer w, RoomNews news)
        {
            w.Byte((byte)news.Seat);
            w.Byte((byte)news.Seats.Count);
            foreach (var s in news.Seats)
            {
                w.Byte((byte)((s.Side == "home" ? 1 : 0) | (s.Here ? 2 : 0)));
                w.Text(s.Position);
                w.Text(s.Name);
            }
            w.Long(news.Seats[news.Seat].Code);
            Talk.Write(w, news.Seats[0].At);
        }

        internal static RoomNews Read(Reader r)
        {
            var news = new RoomNews { Seat = r.Byte() };
            for (int n = r.Byte(); n > 0; n--)
            {
                var b = r.Byte();
                news.Seats.Add(new RoomSeat { Side = (b & 1) != 0 ? "home" : "away", Here = (b & 2) != 0, Position = r.Text(), Name = r.Text() });
            }
            if (news.Seat >= news.Seats.Count) throw new BadPacket();
            news.Seats[news.Seat].Code = r.Long();
            news.Seats[0].At = Talk.At(r);
            return news;
        }
    }

    /// <summary>Somebody at the door of a <see cref="Lobby"/>: he asks until he's answered, one thing at a time.</summary>
    public sealed class Caller
    {
        private const double Every = 0.25;
        /// <summary>No answer for this long (seconds) and there's nobody there.</summary>
        private const double Patience = 10;

        private readonly ILink _link;
        private readonly ulong _me;
        private readonly string _name;
        private int _number;
        private byte[]? _asking;
        private TaskCompletionSource<RoomNews>? _answer;
        private double _next, _waited;

        public Caller(ILink link, ulong me, string name) => (_link, _me, _name) = (link, me | 1, name);

        public Task<RoomNews> Join(IEnumerable<IPEndPoint> at) => Ask(Talk.Want.Join, 0, at);
        public Task<RoomNews> Look(IEnumerable<IPEndPoint> at) => Ask(Talk.Want.Look, 0, at);
        public Task<RoomNews> Sit(int seat, IEnumerable<IPEndPoint> at) => Ask(Talk.Want.Sit, seat, at);

        /// <summary>Nobody waits for an answer to this.</summary>
        public void Leave()
        {
            for (var n = 0; n < 3; n++) _link.Send(Say(Talk.Want.Leave, 0, Array.Empty<IPEndPoint>()));
        }

        private byte[] Say(Talk.Want want, int seat, IEnumerable<IPEndPoint> at)
        {
            var w = new Writer(Kind.Ask, _me);
            w.Int(++_number);
            w.Byte((byte)want);
            w.Text(CoreInfo.Version);
            w.Text(_name);
            w.Byte((byte)seat);
            Talk.Write(w, at);
            return w.Done();
        }

        private Task<RoomNews> Ask(Talk.Want want, int seat, IEnumerable<IPEndPoint> at)
        {
            _answer?.TrySetException(new RoomException("Something else was asked"));
            (_asking, _next, _waited) = (Say(want, seat, at), 0, 0);
            _answer = new TaskCompletionSource<RoomNews>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _answer.Task;
        }

        /// <summary>Once a frame.</summary>
        public void Wait(double dt)
        {
            if (_asking == null) return;
            if ((_waited += dt) > Patience)
            {
                _asking = null;
                _answer!.TrySetException(new RoomException("The host doesn't answer. The game may have ended"));
                return;
            }
            if ((_next -= dt) > 0) return;
            _next = Every;
            _link.Send(_asking);
        }

        public void Hear(byte[] packet)
        {
            try
            {
                if (Reader.Open(packet, _me, out var r) != Kind.Answer || _asking == null || r.Int() != _number) return;
                var ok = r.Byte() == 1;
                var news = ok ? Lobby.Read(r) : null;
                _asking = null;
                if (news != null) _answer!.TrySetResult(news);
                else _answer!.TrySetException(new RoomException(r.Text()));
            }
            catch (BadPacket)
            {
            }
        }
    }
}
