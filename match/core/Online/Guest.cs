using System;
using System.Collections.Generic;
using System.Text;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// Somebody playing in a game on another computer (stage S13). It sends his controls, and keeps two games: <see cref="Game"/>, which has
    /// only what the host has said, and <see cref="Shown"/>, which is that one played on through his controls that haven't got there yet,
    /// with everybody else going on as they were. So whatever he does happens at once, a shot as much as a stride. When the host says
    /// otherwise, Shown is made again from Game, and what's drawn is eased to it.
    /// <para>One thread, sixty times a second: <see cref="Press"/>, then <see cref="Update"/>, then <see cref="Draw"/>.</para>
    /// </summary>
    public sealed class Guest
    {
        /// <summary>His controls that aren't known to have arrived are sent again with the next, at most this many.</summary>
        private const int Again = 24;
        /// <summary>At most this many ticks are played ahead of the host (a connection slower than this shows), and this many are caught up in a frame.</summary>
        private const int MostAhead = 24, CatchUp = 600;
        /// <summary>A mistake this large is a jump (metres); a smaller one is gone in about this long (seconds).</summary>
        private const double Jump = 3, Ease = 0.1;

        private readonly ILink _link;
        private readonly ulong _code;
        private byte[]?[]? _pieces;
        private int _size, _have;
        private readonly Dictionary<int, Share[]> _coming = new Dictionary<int, Share[]>();
        private int _next;
        private double _hello;
        private Share[] _last = Array.Empty<Share>(), _guess = Array.Empty<Share>();
        private Vec2[] _was = Array.Empty<Vec2>(), _off = Array.Empty<Vec2>();
        private double[] _wasFacing = Array.Empty<double>(), _offFacing = Array.Empty<double>();
        private Vec3 _wasPuck, _offPuck;
        private int _wasTick = -1;
        private bool _wasRight;
        private int _number;
        private readonly uint _run;
        private readonly Dictionary<int, ulong> _mine = new Dictionary<int, ulong>();
        private int _check;
        private ulong _hash;

        /// <summary>The game as the host has it, once its setup is here: the score, the report and the sounds are its.</summary>
        public OnlineGame? Game { get; private set; }
        /// <summary>The game as it's drawn: a moment ahead of that. The same one until he has caught up.</summary>
        public OnlineGame? Shown => CatchingUp || _shown == null || _shown.Played < Game!.Played ? Game : _shown;
        private OnlineGame? _shown;
        /// <summary>How wrong the last guess turned out: the worst skater's place and the puck's, in metres.</summary>
        public double WrongMan { get; private set; }
        public double WrongPuck { get; private set; }
        /// <summary>Which of its people this is.</summary>
        public int Person { get; private set; } = -1;
        /// <summary>The host plays another version, this one.</summary>
        public string? Refused { get; private set; }
        /// <summary>This game has come out different from the host's. It can't go on.</summary>
        public bool Differs { get; private set; }
        /// <summary>The host has closed the game.</summary>
        public bool Ended { get; private set; }
        /// <summary>Why the host's game stands still, and for whom.</summary>
        public Halt Halt { get; private set; } = Halt.Setting;
        public int Who { get; private set; }
        /// <summary>He asks for it to stand still.</summary>
        public bool Pauses;
        /// <summary>Seconds since the host was last heard from.</summary>
        public double Silent { get; private set; }
        /// <summary>Ticks the host has played that haven't been here.</summary>
        public int Late => Game == null ? 0 : Math.Max(0, HostTick - Game.Played);
        public int HostTick { get; private set; }
        /// <summary>He's still being told what has happened so far.</summary>
        public bool CatchingUp => Game == null || Late > 2 * CoreInfo.TickRate;
        /// <summary>His controls that aren't in the game yet, the oldest first: what Shown is ahead by.</summary>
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

        /// <summary>Nothing is being played: only say he's still here.</summary>
        public void Idle()
        {
            if (Game != null) Send();
        }

        private void Send()
        {
            var w = new Writer(Kind.Pads, _code);
            w.Int((int)_run);
            w.Int(_have);
            w.Int(_next);
            w.Byte((byte)((Differs ? 1 : 0) | (Pauses ? 2 : 0)));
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
            for (var n = 0; n < CatchUp && Play(played); n++)
            {
            }
            if (!CatchingUp) Guess();
        }

        /// <summary>Play on from what the host has said, through his own controls.</summary>
        private void Guess()
        {
            var game = _shown!;
            game.CopyFrom(Game!);
            Check(game);
            var ahead = Math.Min(_unplayed.Count, MostAhead);
            for (var i = 0; i < ahead && !game.Match.IsOver; i++)
            {
                Array.Copy(_last, _guess, _last.Length);
                _guess[Person] = new Share { Pad = _unplayed[i].Pad };
                game.Step(_guess);
                Check(game);
            }
            var m = game.Match;
            for (var i = 0; i < _was.Length; i++) (_was[i], _wasFacing[i]) = (m.Players[i].Position, m.Players[i].Facing);
            (_wasPuck, _wasTick, _wasRight) = (m.Puck.Position, game.Played, true);
            var left = Math.Max(0, 1 - CoreInfo.Dt / Ease);
            for (var i = 0; i < _off.Length; i++) (_off[i], _offFacing[i]) = (_off[i] * left, _offFacing[i] * left);
            _offPuck *= left;
        }

        /// <summary>At the tick that was drawn last: how it was drawn and how it is now is what there is to ease.</summary>
        private void Check(OnlineGame game)
        {
            if (!_wasRight || game.Played != _wasTick) return;
            _wasRight = false;
            var m = game.Match;
            WrongMan = 0;
            for (var i = 0; i < _was.Length; i++)
            {
                var p = m.Players[i];
                var wrong = _was[i] - p.Position;
                if (p.OnIce) WrongMan = Math.Max(WrongMan, wrong.Length);
                _off[i] += wrong;
                _offFacing[i] = Skating.Normalize(_offFacing[i] + _wasFacing[i] - p.Facing);
                if (!p.OnIce || _off[i].Length > Jump) (_off[i], _offFacing[i]) = (Vec2.Zero, 0);
            }
            var puck = _wasPuck - m.Puck.Position;
            WrongPuck = puck.Length;
            _offPuck += puck;
            if (_offPuck.Length > Jump) _offPuck = Vec3.Zero;
        }

        /// <summary>What to draw now.</summary>
        public void Draw(MatchFrame frame)
        {
            var game = Shown!;
            frame.Capture(game.Match);
            if (game == Game) return;
            for (var i = 0; i < _off.Length; i++)
            {
                ref var f = ref frame.Players[i];
                // His stick goes with him.
                var d = f.Blade - f.Position;
                var (c, n) = (DetMath.Cos(_offFacing[i]), DetMath.Sin(_offFacing[i]));
                f.Position += _off[i];
                f.Facing = Skating.Normalize(f.Facing + _offFacing[i]);
                f.Blade = f.Position + new Vec2(d.X * c - d.Y * n, d.X * n + d.Y * c);
            }
            frame.Puck += _offPuck;
        }

        private bool Play(Action? played)
        {
            if (Differs || !_coming.TryGetValue(_next, out var tick)) return false;
            _coming.Remove(_next);
            _next++;
            Game!.Step(tick);
            Check(Game);
            _last = tick;
            for (var i = 0; i < _last.Length; i++) _last[i].Pad = _last[i].Pad.Held();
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
                case Kind.Bye:
                    Ended = true;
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
                    var tickNow = r.Int();
                    var (halt, who) = ((Halt)r.Byte(), (int)r.Byte());
                    if (tickNow >= HostTick) (HostTick, Halt, Who) = (tickNow, halt, who);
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
            var json = Encoding.UTF8.GetString(all);
            Game = new OnlineGame(ContractJson.ReadSetup(json));
            _shown = new OnlineGame(Game.Match.Setup);
            var n = Game.Match.Players.Count;
            (_was, _off, _wasFacing, _offFacing) = (new Vec2[n], new Vec2[n], new double[n], new double[n]);
            (_last, _guess) = (new Share[Game.People.Count], new Share[Game.People.Count]);
            if (Person < 0 || Person >= Game.People.Count) throw new BadPacket();
        }
    }
}
