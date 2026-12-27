using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// This computer's way out to the others: one UDP port for the whole game. A home router lets packets in from an address once
    /// something has been sent to it from here, so both sides send to each other until one gets through (<see cref="Search"/>). What
    /// address this door has from outside is asked of a public STUN server (RFC 5389), which is free and is told nothing else.
    /// </summary>
    public sealed class Door : IDisposable
    {
        private static readonly byte[] Cookie = { 0x21, 0x12, 0xA4, 0x42 };

        private sealed class Way : ILink
        {
            private readonly Door _door;
            public readonly IPEndPoint To;
            public readonly Queue<byte[]> In = new Queue<byte[]>();

            public Way(Door door, IPEndPoint to) => (_door, To) = (door, to);
            public void Send(byte[] packet) => _door.Send(packet, To);
            public byte[]? Receive() => In.Count > 0 ? In.Dequeue() : null;
        }

        private readonly Socket _socket;
        private readonly byte[] _room = new byte[2048];
        private readonly Dictionary<IPEndPoint, Way> _ways = new Dictionary<IPEndPoint, Way>();
        private readonly byte[] _asked = new byte[12];

        /// <param name="port">Zero for any that's free. A chosen one can be opened on a router by hand.</param>
        public Door(int port = 0)
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, ReceiveBufferSize = 1 << 18, SendBufferSize = 1 << 18 };
            _socket.Bind(new IPEndPoint(IPAddress.Any, port));
            Guid.NewGuid().ToByteArray().AsSpan(0, 12).CopyTo(_asked);
        }

        public int Port => ((IPEndPoint)_socket.LocalEndPoint!).Port;
        /// <summary>Its address from outside, once a server has said.</summary>
        public IPEndPoint? Outside { get; private set; }

        /// <summary>Its addresses inside the house, for somebody on the same network.</summary>
        public List<IPEndPoint> Inside()
        {
            var all = new List<IPEndPoint>();
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var a in n.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && all.Count < 4) all.Add(new IPEndPoint(a.Address, Port));
                }
            }
            catch (NetworkInformationException)
            {
            }
            return all;
        }

        /// <summary>Ask a STUN server what this door's address is. Ask again if it says nothing: the question can get lost.</summary>
        public void Ask(IPEndPoint server)
        {
            var q = new byte[20];
            q[1] = 1;
            Cookie.CopyTo(q, 4);
            _asked.CopyTo(q, 8);
            Send(q, server);
        }

        public ILink To(IPEndPoint address) => _ways.TryGetValue(address, out var w) ? w : _ways[address] = new Way(this, address);

        /// <summary>Take in what has come: once a frame, before anything else. Whoever isn't known yet is <paramref name="stranger"/>'s to look at.</summary>
        public void Listen(Func<byte[], ILink, bool> stranger)
        {
            for (var n = 0; n < 2000; n++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int size;
                try
                {
                    if (_socket.Available == 0) return;
                    size = _socket.ReceiveFrom(_room, ref from);
                }
                catch (SocketException)
                {
                    continue; // (Windows says here that an earlier packet found nobody, or that one was too long)
                }
                var packet = new byte[size];
                Buffer.BlockCopy(_room, 0, packet, 0, size);
                if (Told(packet)) continue;
                var at = (IPEndPoint)from;
                if (_ways.TryGetValue(at, out var way))
                {
                    if (way.In.Count < 1000) way.In.Enqueue(packet);
                    continue;
                }
                way = new Way(this, at);
                if (stranger(packet, way)) _ways[at] = way;
            }
        }

        public void Listen(Action<byte[], ILink> stranger) => Listen((packet, link) =>
        {
            stranger(packet, link);
            return false;
        });

        /// <summary>It's a server's answer to where this door is.</summary>
        private bool Told(byte[] p)
        {
            if (p.Length < 20 || p[0] != 1 || p[1] != 1) return false;
            for (var i = 0; i < 4; i++) if (p[4 + i] != Cookie[i]) return false;
            for (var i = 0; i < 12; i++) if (p[8 + i] != _asked[i]) return true; // (an answer, but not to us)
            for (var at = 20; at + 4 <= p.Length;)
            {
                var (kind, size) = (p[at] << 8 | p[at + 1], p[at + 2] << 8 | p[at + 3]);
                at += 4;
                if (at + size > p.Length) break;
                // XOR-MAPPED-ADDRESS, or the older MAPPED-ADDRESS.
                if ((kind == 0x20 || kind == 1) && size >= 8 && p[at + 1] == 1)
                {
                    var port = p[at + 2] << 8 | p[at + 3];
                    var ip = new[] { p[at + 4], p[at + 5], p[at + 6], p[at + 7] };
                    if (kind == 0x20)
                    {
                        port ^= 0x2112;
                        for (var i = 0; i < 4; i++) ip[i] ^= Cookie[i];
                    }
                    if (port != 0) Outside = new IPEndPoint(new IPAddress(ip), port);
                    if (kind == 0x20) break;
                }
                at += size + 3 & ~3;
            }
            return true;
        }

        private void Send(byte[] packet, IPEndPoint to)
        {
            try
            {
                _socket.SendTo(packet, to);
            }
            catch (SocketException)
            {
                // Lost, like any other packet can be.
            }
        }

        /// <summary>
        /// Send something that means nothing to where a guest may be, so this side's router lets his packets in. The host does this about five
        /// times a second to each address of everybody who isn't here yet.
        /// </summary>
        public void Open(IPEndPoint address) => Send(new byte[] { 0 }, address);

        public void Dispose() => _socket.Dispose();
    }

    /// <summary>
    /// A guest's way to the host, who may be at any of several addresses: it goes to all of them until one answers, and then only there. If none
    /// has in a moment, or the one that did goes quiet, it goes by the relay as well.
    /// </summary>
    public sealed class Search : ILink
    {
        /// <summary>The straight way is tried alone for this long, and has to have been quiet for this long, before the relay carries anything (seconds).</summary>
        public const double Straight = 2.5, Quiet = 1.5;

        private readonly List<(IPEndPoint At, ILink Link)> _ways = new List<(IPEndPoint, ILink)>();
        private ILink? _on;
        private double _waited, _quiet;

        /// <summary>Where the host turned out to be. (Null as well when he's only reached by the relay.)</summary>
        public IPEndPoint? Found { get; private set; }
        /// <summary>The relay's way to him, if there is one.</summary>
        public ILink? Spare;
        /// <summary>What came last came by the relay.</summary>
        public bool ByRelay { get; private set; }

        public Search(Door door, IEnumerable<IPEndPoint> addresses)
        {
            foreach (var a in addresses) _ways.Add((a, door.To(a)));
        }

        /// <summary>He may be at these too, or by now. (Once he's found it doesn't matter.)</summary>
        public void Also(Door door, IEnumerable<IPEndPoint> addresses)
        {
            if (Found != null) return;
            foreach (var a in addresses)
                if (_ways.Count < 20 && !_ways.Exists(w => w.At.Equals(a))) _ways.Add((a, door.To(a)));
        }

        /// <summary>Time goes by.</summary>
        public void Wait(double dt) => (_waited, _quiet) = (_waited + dt, _quiet + dt);

        public void Send(byte[] packet)
        {
            // (The host answers by the way he heard from last. So that he keeps to the straight one, it's sent to last.)
            if (Spare != null && (_on == null ? _waited > Straight : _on == Spare || _quiet > Quiet)) Spare.Send(packet);
            if (_on == Spare && _on != null && _quiet <= Quiet) return;
            foreach (var w in _ways) w.Link.Send(packet);
        }

        public byte[]? Receive()
        {
            foreach (var w in _ways)
                while (w.Link.Receive() is byte[] packet)
                {
                    if (packet.Length < Writer.Header) continue; // (only opening the way)
                    if (Found == null)
                    {
                        Found = w.At;
                        _ways.RemoveAll(x => x.At != w.At);
                    }
                    (_on, _quiet, ByRelay) = (w.Link, 0, false);
                    return packet;
                }
            if (Spare?.Receive() is byte[] far)
            {
                // (Late ones by the relay don't matter while the straight way works.)
                if (_on == null || _quiet > Quiet) _on = Spare;
                if (_on == Spare) (_quiet, ByRelay) = (0, true);
                return far;
            }
            return null;
        }
    }
}
