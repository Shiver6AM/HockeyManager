using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;

namespace HockeyGM.Match.Online
{
    /// <summary>A place on Unity Relay, as its service hands it out (<see cref="RelayDesk"/>): the host has one, and everybody who joins with his code another.</summary>
    public sealed class RelayPlace
    {
        /// <summary>Which it is, 16 bytes; what its packets are signed with; and what the relay knows it by.</summary>
        public byte[] Id = Array.Empty<byte>(), Key = Array.Empty<byte>(), Data = Array.Empty<byte>();
        /// <summary>The host's <see cref="Data"/>, for somebody who joins.</summary>
        public byte[]? Host;
        public IPEndPoint At = new IPEndPoint(IPAddress.None, 0);
        /// <summary>What the others type to get to it.</summary>
        public string Code = "";
        public string Region = "";
        /// <summary>Whose it is, the same each time on the same computer.</summary>
        public ulong Person;
    }

    /// <summary>
    /// Unity Relay: a server on the internet that everybody's packets can go through when two home routers won't let each other in. Both
    /// sides send to it, so nothing has to be opened. It's spoken to as its documentation has it ("Relay message protocol"), with our own
    /// packets inside, by the same door as everything else.
    /// <para><see cref="Listen"/> once a frame for as long as it's wanted: somebody who says nothing for ten seconds is dropped.</para>
    /// </summary>
    public sealed class Relay
    {
        internal enum Say : byte { Bind = 0, Bound = 1, Ping = 2, Connect = 3, Accepted = 6, Disconnect = 9, Carry = 10, Close = 11, Error = 12 }
        internal enum Wrong : byte { Version = 0, Timeout = 1, Unauthorized = 2, Mismatch = 3, NotFound = 4, NotConnected = 5, Self = 6 }

        /// <summary>The most it carries in one packet, and what it puts before it.</summary>
        internal const int Most = 1400, Before = 38;
        private const double AskEvery = 0.25, PingEvery = 1, Deaf = 4;

        private sealed class Way : ILink
        {
            private readonly Relay _relay;
            public byte[]? To;
            public readonly Queue<byte[]> In = new Queue<byte[]>();

            public Way(Relay relay, byte[]? to) => (_relay, To) = (relay, to);
            public byte[]? Receive() => In.Count > 0 ? In.Dequeue() : null;

            public void Send(byte[] packet)
            {
                if (To == null || !_relay.Bound || packet.Length > Most) return;
                var p = New(Say.Carry, Before + packet.Length);
                _relay._place.Id.CopyTo(p, 4);
                To.CopyTo(p, 20);
                (p[36], p[37]) = ((byte)(packet.Length >> 8), (byte)packet.Length);
                packet.CopyTo(p, Before);
                _relay.Carried += p.Length;
                _relay._wire.Send(p);
            }
        }

        private readonly ILink _wire;
        private readonly RelayPlace _place;
        private readonly Dictionary<Guid, Way> _ways = new Dictionary<Guid, Way>();
        private readonly Way? _host;
        private double _ask, _silent;
        private ushort _nonce, _pings;
        private int _lost;

        /// <summary>The relay knows where this computer is.</summary>
        public bool Bound { get; private set; }
        /// <summary>Everything can be sent: for somebody who joins, that's once he's connected to the host.</summary>
        public bool Open => Bound && _host is not { To: null };
        /// <summary>The relay has let the place go, and it can't be had back.</summary>
        public bool Gone => _lost >= 8;
        /// <summary>The way to the host, for somebody who joins: the same one however often it has to be connected again.</summary>
        public ILink? ToHost => _host;
        /// <summary>What has gone through it both ways, in bytes: there's only so much of it free.</summary>
        public long Carried { get; private set; }
        /// <summary>Whoever wants a place in the room, and what he's told: those packets aren't the game's (<see cref="Lobby"/>, <see cref="Caller"/>).</summary>
        public Action<byte[], ILink>? Desk;

        /// <param name="wire">The way to the relay itself.</param>
        public Relay(ILink wire, RelayPlace place)
        {
            (_wire, _place) = (wire, place);
            if (place.Host != null) _host = new Way(this, null);
        }

        private static byte[] New(Say kind, int size)
        {
            var p = new byte[size];
            (p[0], p[1], p[2], p[3]) = (0xDA, 0x72, 0, (byte)kind);
            return p;
        }

        /// <summary>Who this is, signed.</summary>
        internal static byte[] Bind(RelayPlace place, ushort nonce)
        {
            var n = place.Data.Length;
            var p = New(Say.Bind, 40 + n);
            (p[5], p[6], p[7]) = ((byte)(nonce >> 8), (byte)nonce, (byte)n);
            place.Data.CopyTo(p, 8);
            using var sign = new HMACSHA256(place.Key);
            sign.ComputeHash(p, 0, 8 + n).CopyTo(p, 8 + n);
            return p;
        }

        /// <summary>Take in what has come, and stay known to it. Whoever isn't known yet is <paramref name="stranger"/>'s to look at, as with the door.</summary>
        public void Listen(double dt, Func<byte[], ILink, bool> stranger)
        {
            if (Gone) return;
            _silent += dt;
            for (var n = 0; n < 2000 && _wire.Receive() is byte[] p; n++) Hear(p, stranger);
            // (It answers every ping. Nothing for this long, and one of the two has lost the other: a router that has given out another port, say.)
            if (Bound && _silent > Deaf) Again();
            if ((_ask -= dt) > 0) return;
            if (!Bound) _wire.Send(Bind(_place, _nonce));
            else
            {
                var ping = New(Say.Ping, 22);
                _place.Id.CopyTo(ping, 4);
                (ping[20], ping[21]) = ((byte)(++_pings >> 8), (byte)_pings);
                _wire.Send(ping);
                if (_host is { To: null })
                {
                    var p = New(Say.Connect, 21 + _place.Host!.Length);
                    _place.Id.CopyTo(p, 4);
                    p[20] = (byte)_place.Host.Length;
                    _place.Host.CopyTo(p, 21);
                    _wire.Send(p);
                }
            }
            _ask = Open ? PingEvery : AskEvery;
        }

        /// <summary>Say who this is from the beginning.</summary>
        private void Again()
        {
            (Bound, _silent, _ask) = (false, 0, 0);
            _nonce++;
            if (_host != null) _host.To = null;
        }

        private static byte[] Id(byte[] p, int at) => p.AsSpan(at, 16).ToArray();

        private void Hear(byte[] p, Func<byte[], ILink, bool> stranger)
        {
            if (p.Length < 4 || p[0] != 0xDA || p[1] != 0x72 || p[2] != 0) return;
            _silent = 0;
            switch ((Say)p[3])
            {
                case Say.Bound:
                    if (!Bound) (Bound, _ask) = (true, 0);
                    _lost = 0;
                    break;
                case Say.Accepted when _host != null && p.Length >= 36:
                    _host.To = Id(p, 4);
                    _ways[new Guid(_host.To)] = _host;
                    break;
                case Say.Carry when p.Length >= Before:
                    var size = p[36] << 8 | p[37];
                    if (p.Length < Before + size) return;
                    Carried += p.Length;
                    var (from, packet) = (Id(p, 4), p.AsSpan(Before, size).ToArray());
                    var known = _ways.TryGetValue(new Guid(from), out var way);
                    way ??= new Way(this, from);
                    if (Talk.Is(packet)) Desk?.Invoke(packet, way);
                    else if (known)
                    {
                        if (way.In.Count < 1000) way.In.Enqueue(packet);
                    }
                    else if (_ways.Count < 200 && stranger(packet, way)) _ways[new Guid(from)] = way;
                    break;
                case Say.Error when p.Length >= 21:
                    switch ((Wrong)p[20])
                    {
                        case Wrong.NotFound:
                        case Wrong.Unauthorized:
                            _lost++;
                            Again();
                            _ask = AskEvery;
                            break;
                        case Wrong.Timeout:
                        case Wrong.Mismatch:
                            // (Several can come for one mistake: once it's saying who it is again, the rest are old news.)
                            if (Bound) Again();
                            break;
                        case Wrong.NotConnected when _host != null:
                            _host.To = null;
                            _ask = Math.Min(_ask, AskEvery);
                            break;
                    }
                    break;
            }
        }

        /// <summary>It isn't wanted any more. Said a few times, since any of them can get lost.</summary>
        public void Close()
        {
            var p = New(Say.Close, 20);
            _place.Id.CopyTo(p, 4);
            for (var n = 0; n < 3 && Bound; n++) _wire.Send(p);
            Bound = false;
            _lost = int.MaxValue;
        }
    }
}
