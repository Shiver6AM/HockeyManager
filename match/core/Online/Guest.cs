using System;
using System.Collections.Generic;
using System.Text;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// Somebody playing in a game on another computer (stage S13). It sends his controls, and plays each tick as it's told what
    /// was in it. A few ticks are kept waiting so an uneven connection doesn't show; how many follows how uneven it is.
    /// <para>One thread: <see cref="Update"/> every frame, with his controls sixty times a second in <see cref="Press"/>.</para>
    /// </summary>
    public sealed class Guest
    {
        /// <summary>His controls that aren't known to have arrived are sent again with the next, at most this many.</summary>
        private const int Again = 24;
        /// <summary>The fewest and most ticks kept waiting.</summary>
        private const double Least = 1.5, Most = 12;
        /// <summary>This far behind it doesn't play faster, it catches up; and at most this many ticks a frame.</summary>
        private const int Behind = 45, CatchUp = 600;

        private readonly ILink _link;
        private readonly ulong _code;
        private byte[]?[]? _pieces;
        private int _size, _have;
        private readonly Dictionary<int, Share[]> _coming = new Dictionary<int, Share[]>();
        private int _next;
        private double _owed, _slack = 3, _hello;
        private double _lowest = double.MaxValue, _since;
        private int _number;
        private readonly uint _run;
        private readonly Dictionary<int, ulong> _mine = new Dictionary<int, ulong>();
        private int _check;
        private ulong _hash;

        /// <summary>The game, once its setup is here.</summary>
        public OnlineGame? Game { get; private set; }
        /// <summary>Which of its people this is.</summary>
        public int Person { get; private set; } = -1;
        /// <summary>The host plays another version, this one.</summary>
        public string? Refused { get; private set; }
        /// <summary>This game has come out different from the host's. It can't go on.</summary>
        public bool Differs { get; private set; }
        /// <summary>Seconds since the host was last heard from.</summary>
        public double Silent { get; private set; }
        /// <summary>Ticks the host has played that haven't been here.</summary>
        public int Late => Game == null ? 0 : Math.Max(0, HostTick - Game.Played);
        public int HostTick { get; private set; }
        /// <summary>He's still being told what has happened so far.</summary>
        public bool CatchingUp => Game == null || Late > 2 * CoreInfo.TickRate;
        /// <summary>His controls that aren't in the game yet, the oldest first: what <see cref="Ahead"/> goes by.</summary>
        public IReadOnlyList<(int Number, Pad Pad)> Unplayed => _unplayed;
        private readonly List<(int Number, Pad Pad)> _unplayed = new List<(int, Pad)>();

        /// <summary>How many times his controls have been asked for.</summary>
        public int Pressed => _number;

        public Guest(ILink link, ulong code)
        {
            (_link, _code) = (link, code);
            _run = (uint)Guid.NewGuid().GetHashCode() | 1;
        }

        /// <summary>What his controller says now: sixty times a second.</summary>
        public void Press(Pad pad)
        {
            if (Game == null) return;
            _unplayed.Add((_number++, pad));
            if (_unplayed.Count > 120) _unplayed.RemoveAt(0);
            Send();
        }

        private void Send()
        {
            var w = new Writer(Kind.Pads, _code);
            w.Int((int)_run);
            w.Int(_have);
            w.Int(_next);
            w.Byte((byte)(Differs ? 1 : 0));
            var from = Math.Max(0, _unplayed.Count - Again);
            w.Int(from < _unplayed.Count ? _unplayed[from].Number : _number);
            w.Byte((byte)(_unplayed.Count - from));
            for (var i = from; i < _unplayed.Count; i++)
            {
                var same = i > from && _unplayed[i].Pad.Equals(_unplayed[i - 1].Pad);
                w.Byte((byte)(same ? 0 : 1));
                if (!same) _unplayed[i].Pad.Write(w);
            }
            _link.Send(w.Done());
        }

        public void Leave() => _link.Send(new Writer(Kind.Bye, _code).Done());

        /// <summary>Hear from the host and play what's due. <paramref name="played"/> is called after each tick.</summary>
        public void Update(double dt, Action? played = null)
        {
            Silent += dt;
            for (var n = 0; n < 400 && _link.Receive() is byte[] packet; n++)
                try
                {
                    Hear(packet);
                }
                catch (BadPacket)
                {
                }
            if (Refused != null) return;
            if (Game == null)
            {
                if ((_hello -= dt) > 0) return;
                _hello = 0.1;
                if (_pieces == null)
                {
                    var w = new Writer(Kind.Hello, _code);
                    w.Text(CoreInfo.Version);
                    w.Int((int)_run);
                    _link.Send(w.Done());
                }
                else Send();
                return;
            }
            Pace(dt, played);
        }

        /// <summary>Play at the speed that keeps the wait where it should be: a little faster or slower, which can't be seen.</summary>
        private void Pace(double dt, Action? played)
        {
            var ready = 0;
            while (_coming.ContainsKey(_next + ready)) ready++;
            if (ready > Behind)
            {
                for (var n = Math.Min(ready - (int)_slack, CatchUp); n > 0; n--) Play(played);
                _owed = 0;
                return;
            }
            // The least there was waiting in the last two seconds is what could have been done without.
            _lowest = Math.Min(_lowest, ready - _owed);
            if ((_since += dt) > 2)
            {
                if (_lowest > 1.5) _slack = Math.Max(Least, _slack - 0.5);
                (_since, _lowest) = (0, double.MaxValue);
            }
            var over = ready - _slack;
            var speed = 1 + Math.Max(-0.05, Math.Min(0.05, over * 0.01));
            _owed += Math.Min(dt, 0.25) * CoreInfo.TickRate * speed;
            while (_owed >= 1)
            {
                if (!Play(played))
                {
                    // Nothing to play: it's later than was allowed for.
                    if (HostTick >= _next && !Game!.Match.IsOver) _slack = Math.Min(Most, _slack + 1);
                    _owed = 0;
                    break;
                }
                _owed--;
            }
        }

        /// <summary>How far into the next tick it is, 0 to 1, for drawing.</summary>
        public double Between => Math.Max(0, Math.Min(1, _owed));

        private bool Play(Action? played)
        {
            if (Differs || !_coming.TryGetValue(_next, out var tick)) return false;
            _coming.Remove(_next);
            _next++;
            Game!.Step(tick);
            var upto = CatchingUp ? -1 : tick[Person].Upto; // (what happened before he came back isn't about these)
            while (_unplayed.Count > 0 && _unplayed[0].Number <= upto) _unplayed.RemoveAt(0);
            if (Game.Played % OnlineGame.CheckEvery == 0)
            {
                _mine[Game.Played / OnlineGame.CheckEvery] = Game.Match.StateHash();
                _mine.Remove(Game.Played / OnlineGame.CheckEvery - 30);
                Compare();
            }
            played?.Invoke();
            return true;
        }

        private void Compare()
        {
            if (_check > 0 && _mine.TryGetValue(_check, out var ours) && ours != _hash) Differs = true;
        }

        private void Hear(byte[] packet)
        {
            var kind = Reader.Open(packet, _code, out var r);
            if (kind == null) return;
            Silent = 0;
            switch (kind)
            {
                case Kind.Refused when Game == null:
                    Refused = r.Text();
                    break;
                case Kind.Welcome when _pieces == null:
                    Person = r.Byte();
                    _size = r.Int();
                    if (_size <= 0 || _size > 8_000_000) throw new BadPacket();
                    _pieces = new byte[]?[(_size + Host.PieceSize - 1) / Host.PieceSize];
                    break;
                case Kind.Piece when _pieces != null && Game == null:
                    var i = r.Int();
                    if (i < 0 || i >= _pieces.Length) throw new BadPacket();
                    _pieces[i] ??= r.Bytes(r.Left);
                    while (_have < _pieces.Length && _pieces[_have] != null) _have++;
                    if (_have == _pieces.Length) Begin();
                    else _hello = 0; // (ask for the next ones at once)
                    break;
                case Kind.Ticks when Game != null:
                    HostTick = Math.Max(HostTick, r.Int());
                    var check = r.Int();
                    var hash = r.Long();
                    if (check > _check)
                    {
                        (_check, _hash) = (check, hash);
                        Compare();
                    }
                    var from = r.Int();
                    int count = r.Byte();
                    var people = Game.People.Count;
                    var last = new Share[people];
                    for (var n = 0; n < count; n++)
                    {
                        var tick = new Share[people];
                        for (var p = 0; p < people; p++)
                        {
                            var b = r.Byte();
                            var step = b >> 2 & 7;
                            tick[p].Absent = (b & 2) != 0;
                            tick[p].Upto = step == 0 ? r.Int() : last[p].Upto + step - 1;
                            tick[p].Pad = (b & 1) != 0 ? last[p].Pad : Pad.Read(r);
                        }
                        last = tick;
                        if (from + n >= _next) _coming[from + n] = tick;
                    }
                    break;
            }
        }

        private void Begin()
        {
            var all = new byte[_size];
            var at = 0;
            foreach (var p in _pieces!)
            {
                if (at + p!.Length > _size) throw new BadPacket();
                Buffer.BlockCopy(p, 0, all, at, p.Length);
                at += p.Length;
            }
            Game = new OnlineGame(ContractJson.ReadSetup(Encoding.UTF8.GetString(all)));
            if (Person < 0 || Person >= Game.People.Count) throw new BadPacket();
        }
    }
}
