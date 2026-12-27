using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Online;

namespace HockeyGM.Match.Scripted
{
    /// <summary>
    /// Unity Relay as its documentation has it, on this computer and for tests: the web service that hands out places and codes, and the
    /// server itself, as strict as the real one. Lag and loss can be asked for. <see cref="Step"/> as often as whoever uses it.
    /// </summary>
    public sealed class PretendRelay : IDisposable
    {
        private sealed class Place
        {
            public byte[] Id = Guid.NewGuid().ToByteArray(), Key = Bytes(64), Data = Bytes(255);
            public string Code = "", Region = "";
            public IPEndPoint? From;
            public int Nonce = -1;
            public double Heard;
            public readonly HashSet<Guid> With = new HashSet<Guid>();
        }

        private readonly Socket _socket;
        private readonly byte[] _room = new byte[2048];
        private readonly Dictionary<Guid, Place> _places = new Dictionary<Guid, Place>();
        private readonly List<(double At, byte[] Packet, IPEndPoint To)> _late = new List<(double, byte[], IPEndPoint)>();
        private readonly Rng _rng = new Rng(77);
        private double _now;
        private int _people;

        public double Delay, Uneven, Lost;
        /// <summary>It's down: nothing goes in or out.</summary>
        public bool Down;
        public int Carried, Bound, Refused;
        /// <summary>What has been asked of the web service, the last part of each address.</summary>
        public readonly List<string> Asked = new List<string>();
        /// <summary>The web service answers this and nothing else, if it's given.</summary>
        public int Status;

        public PretendRelay()
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, ReceiveBufferSize = 1 << 20, SendBufferSize = 1 << 20 };
            _socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        }

        private static byte[] Bytes(int n)
        {
            var b = new byte[n];
            using var r = RandomNumberGenerator.Create();
            r.GetBytes(b);
            return b;
        }

        /// <summary>The desk of one computer, which remembers who it is only while it's used.</summary>
        public RelayDesk Desk()
        {
            string? session = null;
            return new RelayDesk("a-project", Web, () => session, s => session = s);
        }

        public Task<(int, string)> Web(string method, string url, (string Name, string Value)[] headers, string? body)
        {
            var what = url.Substring(url.LastIndexOf('/') + 1);
            Asked.Add(what);
            return Task.FromResult(Status != 0 ? (Status, "{}") : Answer(what, headers, body ?? ""));
        }

        private (int, string) Answer(string what, (string Name, string Value)[] headers, string body)
        {
            string Of(string name) => Regex.Match(body, $"\"{name}\":\"([^\"]*)\"").Groups[1].Value;
            if (what is "anonymous" or "session-token")
            {
                if (!headers.Any(h => h.Name == "ProjectId")) return (400, "{}");
                var who = what == "anonymous" ? "p" + ++_people : Of("sessionToken").Replace("session-", "");
                return (200, $"{{\"expiresIn\": 3600, \"idToken\": \"id-{who}\", \"sessionToken\": \"session-{who}\", \"userId\": \"{who}\"}}");
            }
            if (!headers.Any(h => h.Name == "Authorization" && h.Value.StartsWith("Bearer id-", StringComparison.Ordinal))) return (401, "{}");
            switch (what)
            {
                case "allocate":
                    var mine = new Place { Heard = _now, Region = Of("region") };
                    _places[new Guid(mine.Id)] = mine;
                    return (201, Tell(mine, null));
                case "joincode":
                    if (!_places.TryGetValue(Guid.Parse(Of("allocationId")), out var its)) return (404, "{}");
                    if (its.Code == "") its.Code = new string(Bytes(6).Select(b => "6789BCDFGHJKLMNPQRTW"[b % 20]).ToArray());
                    return (201, $"{{\"data\":{{\"joinCode\":\"{its.Code}\"}}}}");
                case "join":
                    if (_places.Values.FirstOrDefault(p => p.Code != "" && p.Code == Of("joinCode")) is not { } host) return (404, "{}");
                    var place = new Place { Heard = _now, Region = host.Region };
                    _places[new Guid(place.Id)] = place;
                    return (200, Tell(place, host));
            }
            return (404, "{}");
        }

        private string Tell(Place p, Place? host)
        {
            var at = (IPEndPoint)_socket.LocalEndPoint!;
            // (Some JSON writers have a slash as \/, and it has to be read as well.)
            string Text(byte[] b) => Convert.ToBase64String(b).Replace("/", "\\/");
            return $"{{\"data\":{{\"allocation\":{{\"allocationId\":\"{new Guid(p.Id)}\",\"allocationIdBytes\":\"{Text(p.Id)}\",\"connectionData\":\"{Text(p.Data)}\",\"key\":\"{Text(p.Key)}\","
                + (host == null ? "" : $"\"hostConnectionData\":\"{Text(host.Data)}\",")
                + $"\"region\":\"{p.Region}\",\"relayServer\":{{\"ipV4\":\"{at.Address}\",\"port\":{at.Port}}},\"serverEndpoints\":[{{\"connectionType\":\"dtls\",\"port\":1}}]}}}}}}";
        }

        /// <summary>This much time goes by.</summary>
        public void Step(double dt)
        {
            _now += dt;
            for (var n = 0; n < 5000; n++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int size;
                try
                {
                    if (_socket.Available == 0) break;
                    size = _socket.ReceiveFrom(_room, ref from);
                }
                catch (SocketException)
                {
                    continue;
                }
                if (!Down) Hear(_room.AsSpan(0, size).ToArray(), (IPEndPoint)from);
            }
            foreach (var p in _places.Values.Where(p => p.Heard < _now - 10).ToList())
            {
                // It has been quiet for ten seconds: whoever it was has to say who he is again. (A host's code lasts a minute.)
                p.From = null;
                p.With.Clear();
                foreach (var o in _places.Values) o.With.Remove(new Guid(p.Id));
                if (p.Heard < _now - 60) _places.Remove(new Guid(p.Id));
            }
            for (var i = 0; i < _late.Count;)
                if (_late[i].At <= _now)
                {
                    var (_, packet, to) = _late[i];
                    _late.RemoveAt(i);
                    Out(packet, to);
                }
                else i++;
        }

        private void Out(byte[] packet, IPEndPoint to)
        {
            try
            {
                if (!Down) _socket.SendTo(packet, to);
            }
            catch (SocketException)
            {
            }
        }

        private void Send(byte[] packet, IPEndPoint to)
        {
            if (_rng.Next() < Lost) return;
            var at = _now + Delay + _rng.Next() * Uneven;
            if (at <= _now) Out(packet, to);
            else _late.Add((at, packet, to));
        }

        private static byte[] New(Relay.Say kind, params byte[][] parts)
        {
            var all = new List<byte> { 0xDA, 0x72, 0, (byte)kind };
            foreach (var p in parts) all.AddRange(p);
            return all.ToArray();
        }

        private void Hear(byte[] p, IPEndPoint from)
        {
            if (p.Length < 4 || p[0] != 0xDA || p[1] != 0x72 || p[2] != 0) return;
            var kind = (Relay.Say)p[3];
            if (kind == Relay.Say.Bind)
            {
                var n = p.Length > 7 ? p[7] : 0;
                if (p.Length != 40 + n || p[4] != 0) return;
                var who = _places.Values.FirstOrDefault(x => x.Data.AsSpan().SequenceEqual(p.AsSpan(8, n)));
                var nonce = p[5] << 8 | p[6];
                if (who == null) return;
                using var sign = new HMACSHA256(who.Key);
                var right = sign.ComputeHash(p, 0, 8 + n).AsSpan().SequenceEqual(p.AsSpan(8 + n, 32));
                if (!right || nonce < who.Nonce || nonce == who.Nonce && !from.Equals(who.From))
                {
                    Refused++;
                    return; // (silently, as the real one does)
                }
                (who.From, who.Nonce, who.Heard) = (from, nonce, _now);
                Bound++;
                Send(New(Relay.Say.Bound), from);
                return;
            }
            if (p.Length < 20) return;
            var id = p.AsSpan(4, 16).ToArray();
            void No(Relay.Wrong why) => Send(New(Relay.Say.Error, id, new[] { (byte)why }), from);
            if (!_places.TryGetValue(new Guid(id), out var me))
            {
                No(Relay.Wrong.NotFound);
                return;
            }
            if (!from.Equals(me.From))
            {
                No(Relay.Wrong.Mismatch);
                return;
            }
            me.Heard = _now;
            switch (kind)
            {
                case Relay.Say.Ping:
                    Send(p, from);
                    break;
                case Relay.Say.Connect when p.Length == 21 + p[20]:
                    if (_places.Values.FirstOrDefault(x => x.Data.AsSpan().SequenceEqual(p.AsSpan(21))) is not { From: { } } host)
                    {
                        No(Relay.Wrong.NotFound);
                        return;
                    }
                    host.With.Add(new Guid(id));
                    me.With.Add(new Guid(host.Id));
                    Send(New(Relay.Say.Accepted, host.Id, id), from);
                    break;
                case Relay.Say.Carry when p.Length >= Relay.Before && p.Length == Relay.Before + (p[36] << 8 | p[37]) && p.Length <= Relay.Before + Relay.Most:
                    var to = new Guid(p.AsSpan(20, 16).ToArray());
                    if (!me.With.Contains(to) || !_places.TryGetValue(to, out var other) || other.From == null)
                    {
                        No(Relay.Wrong.NotConnected);
                        return;
                    }
                    other.Heard = _now;
                    Carried++;
                    Send(p, other.From);
                    break;
                case Relay.Say.Close:
                    _places.Remove(new Guid(id));
                    break;
            }
        }

        /// <summary>Everybody's router has given out another port, as far as it knows.</summary>
        public void Forget()
        {
            foreach (var p in _places.Values) p.From = new IPEndPoint(IPAddress.Loopback, 1);
        }

        public void Dispose() => _socket.Dispose();
    }
}
