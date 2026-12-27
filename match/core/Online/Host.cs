using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// The computer the game runs on (stage S13). It decides which of everyone's controls go into which tick, plays the tick, and
    /// tells the others. It keeps every tick there has been, so somebody who comes late, or comes back, is sent them all and
    /// plays through to where the game is.
    /// <para>One thread: <see cref="Listen"/> every frame, and <see cref="Step"/> sixty times a second.</para>
    /// </summary>
    public sealed class Host
    {
        /// <summary>A guest's controls are played as they come. When his have been waiting all through this many ticks, one is left out.</summary>
        private const int Patience = 120, MostWaiting = 6;
        /// <summary>Silent for this long (seconds) he's having trouble, and the game waits. After the second it goes on with the AI in his place.</summary>
        public const double Quiet = 1, Gone = 15;
        /// <summary>With more than two playing, one of them isn't waited for as long: he comes back into a game that has gone on.</summary>
        public const double GoneFromMany = 4;
        private double Patient => Many ? GoneFromMany : Gone;
        /// <summary>And a pause of one of them is over after this long, or somebody who's off making tea keeps everybody waiting.</summary>
        public const double PauseOfMany = 45;
        private bool Many => _seats.Count(s => !s.Absent) > 2;
        /// <summary>Pieces of the setup sent at a time, and how many ticks someone catching up is sent in one packet's worth of time.</summary>
        private const int PiecesAtOnce = 6, PacketsAtOnce = 4;
        internal const int PieceSize = 1000;

        private sealed class Place
        {
            /// <summary>The way he was last heard from, which is the one he's answered by, and all he has come by: he tries every address he was given.</summary>
            public ILink? Link;
            public readonly List<ILink> Ways = new List<ILink>();
            /// <summary>What his invitation has in it, and his packets begin with: nobody else has it.</summary>
            public ulong Code;
            public readonly Queue<(int Number, Pad Pad)> Pads = new Queue<(int, Pad)>();
            public Pad Last;
            /// <summary>The number of the newest pad he has sent, and of the last one that was played.</summary>
            public int Newest = -1, Used = -1;
            /// <summary>He's here; the first tick he hasn't got; and the first piece of the setup.</summary>
            public bool Here, Settled;
            /// <summary>Which start of his game this is: he may have closed it and come back.</summary>
            public uint Run;
            public int Needs, NeedsPiece;
            public double Silent;
            /// <summary>The fewest of his that were left waiting lately, over how many ticks, and since when he was last late.</summary>
            public int Spare = int.MaxValue, Over, SinceLate;
            public bool Told;
            /// <summary>He has asked for the game to stand still, and for how long (seconds) it has.</summary>
            public bool Pauses;
            public double Paused;
            public bool Absent = true;
            /// <summary>His game has come out different from this one: he can only start it again from the beginning.</summary>
            public bool Differs;
        }

        private readonly byte[] _setup;
        private readonly Place[] _seats;
        private readonly int _mine;
        private readonly List<Share[]> _ticks = new List<Share[]>();
        private readonly List<ulong> _hashes = new List<ulong>();
        private int _number;

        public OnlineGame Game { get; }
        /// <summary>Why the game stands still, and for whom: the others are told. Whoever plays the ticks sets it (<see cref="OnlineMatch"/>).</summary>
        public Halt Halt;
        public int Who;
        /// <summary>
        /// Someone's game has come out different from this one: it can't go on for him, and the AI has his place. It's over when he was
        /// the only other one.
        /// </summary>
        public bool Differs => _seats.Any(s => s.Differs) && _seats.Count(s => !s.Absent) < 2;

        /// <param name="setup">The game, with everybody in its people.</param>
        /// <param name="mine">Which of them is at this computer.</param>
        /// <param name="codes">Each one's invitation, hard to guess: packets without it are ignored. (This computer's own isn't used.)</param>
        public Host(MatchSetup setup, int mine, IReadOnlyList<ulong> codes)
        {
            Game = new OnlineGame(setup);
            _setup = Encoding.UTF8.GetBytes(ContractJson.Write(setup));
            _mine = mine;
            _seats = new Place[Game.People.Count];
            for (var i = 0; i < _seats.Length; i++) _seats[i] = new Place { Code = codes[i] };
            _seats[mine].Absent = false;
        }

        /// <summary>Where a guest's packets come from and go to. Given again when he comes back another way.</summary>
        public void Seat(int person, ILink link)
        {
            if (person == _mine) throw new ArgumentException("That's this computer's own place");
            _seats[person].Link = link;
            _seats[person].Ways.Clear();
            _seats[person].Ways.Add(link);
        }

        /// <summary>
        /// The invitation a place has now. The website gives it another when somebody leaves it, so whoever sat there is out and whoever comes
        /// next gets in. (The ways he came by are kept: he may have only moved to another place, and still comes by them.)
        /// </summary>
        public void Invite(int person, ulong code)
        {
            var s = _seats[person];
            if (person == _mine || s.Code == code) return;
            Leave(s);
            (s.Code, s.Link, s.Run, s.Differs) = (code, null, 0, false);
        }

        /// <summary>
        /// A packet from somewhere new. If it's from someone who was invited, that's where he is now: a guest finds the host, not the other
        /// way round, and he may turn up from another address half way through.
        /// </summary>
        public bool Knock(byte[] packet, ILink link)
        {
            for (var i = 0; i < _seats.Length; i++)
            {
                var s = _seats[i];
                if (i == _mine || !(Reader.Open(packet, s.Code, out _) is Kind.Hello or Kind.Pads)) continue;
                s.Link = link;
                s.Ways.Remove(link);
                s.Ways.Add(link);
                if (s.Ways.Count > 12) s.Ways.RemoveAt(0);
                try
                {
                    Hear(i, s, packet);
                }
                catch (BadPacket)
                {
                }
                return true;
            }
            return false;
        }

        public bool Here(int person) => person == _mine || _seats[person].Here && _seats[person].Settled;

        /// <summary>Somebody who was here has gone quiet: hold the game a moment for him.</summary>
        public bool Holding => Missing >= 0;

        /// <summary>Who has gone quiet, or -1.</summary>
        public int Missing
        {
            get
            {
                for (var i = 0; i < _seats.Length; i++) if (_seats[i].Here && _seats[i].Settled && _seats[i].Silent > Quiet) return i;
                return -1;
            }
        }

        /// <summary>Who has asked for a pause, or -1.</summary>
        public int Pausing
        {
            get
            {
                for (var i = 0; i < _seats.Length; i++) if (_seats[i].Here && _seats[i].Pauses && !(Many && _seats[i].Paused > PauseOfMany)) return i;
                return -1;
            }
        }

        /// <summary>He's here or getting here; if he isn't, his addresses are worth trying.</summary>
        public bool Heard(int person) => person == _mine || _seats[person].Here;

        /// <summary>The game is over for everybody. Said a few times, since any of them can get lost.</summary>
        public void Close()
        {
            foreach (var s in _seats)
                for (var n = 0; n < 4 && s.Link != null; n++) s.Link.Send(new Writer(Kind.Bye, s.Code).Done());
        }

        /// <summary>Hear from everyone, and send what they haven't got. Once a frame.</summary>
        public void Listen(double dt)
        {
            for (var i = 0; i < _seats.Length; i++)
            {
                var s = _seats[i];
                if (s.Ways.Count == 0) continue;
                s.Silent += dt;
                s.Paused = s.Pauses ? s.Paused + dt : 0;
                foreach (var way in s.Ways.ToArray())
                    for (var n = 0; n < 200 && way.Receive() is byte[] packet; n++)
                        try
                        {
                            if (Reader.Open(packet, s.Code, out _) == null)
                            {
                                // Somebody who has moved to another place still comes the same way.
                                Knock(packet, way);
                                continue;
                            }
                            s.Link = way;
                            Hear(i, s, packet);
                        }
                        catch (BadPacket)
                        {
                        }
                if (s.Here && s.Silent > Patient) Leave(s);
                if (s.Here && !s.Told) Tell(s);
                s.Told = false;
            }
        }

        private static void Leave(Place s)
        {
            (s.Here, s.Settled, s.Absent, s.Pauses) = (false, false, true, false);
            s.Pads.Clear();
            s.Last = default;
        }

        private void Hear(int person, Place s, byte[] packet)
        {
            switch (Reader.Open(packet, s.Code, out var r))
            {
                case Kind.Hello:
                    var version = r.Text();
                    if (version != CoreInfo.Version)
                    {
                        var no = new Writer(Kind.Refused, s.Code);
                        no.Text(CoreInfo.Version);
                        s.Link!.Send(no.Done());
                        return;
                    }
                    s.Silent = 0;
                    var run = (uint)r.Int();
                    if (!s.Here || s.Run != run)
                    {
                        // New, or back with nothing: he starts from the beginning.
                        Leave(s);
                        (s.Run, s.Differs) = (run, false);
                        (s.Here, s.Settled, s.Needs, s.NeedsPiece, s.Newest, s.Used) = (true, false, 0, 0, -1, -1);
                    }
                    var w = new Writer(Kind.Welcome, s.Code);
                    w.Byte((byte)person);
                    w.Int(_setup.Length);
                    s.Link!.Send(w.Done());
                    break;
                case Kind.Pads:
                    if ((uint)r.Int() != s.Run || s.Run == 0 || s.Differs) return;
                    var piece = r.Int();
                    if (piece < 0 || piece > (_setup.Length + PieceSize - 1) / PieceSize) throw new BadPacket();
                    s.Here = true; // (or he's back, with all he had)
                    s.Silent = 0;
                    s.NeedsPiece = Math.Max(s.NeedsPiece, piece);
                    var needs = r.Int();
                    if (needs < 0 || needs > _ticks.Count) throw new BadPacket();
                    s.Needs = Math.Max(s.Needs, needs);
                    var said = r.Byte();
                    if ((said & 1) != 0)
                    {
                        Leave(s);
                        s.Differs = true;
                        return;
                    }
                    s.Pauses = (said & 2) != 0;
                    // He's playing once he has nearly caught up.
                    if (!s.Settled && s.NeedsPiece * PieceSize >= _setup.Length && s.Needs >= _ticks.Count - CoreInfo.TickRate) (s.Settled, s.Absent) = (true, false);
                    var first = r.Int();
                    int count = r.Byte();
                    var pad = default(Pad);
                    for (var n = 0; n < count; n++)
                    {
                        if (r.Byte() != 0) pad = Pad.Read(r);
                        if (first + n <= s.Newest) continue;
                        s.Newest = first + n;
                        s.Pads.Enqueue((first + n, pad));
                    }
                    break;
                case Kind.Bye:
                    Leave(s);
                    break;
            }
        }

        /// <summary>Play one tick, with this computer's controls and the others' newest.</summary>
        public void Step(Pad mine)
        {
            if (Game.Match.IsOver) return;
            var tick = new Share[_seats.Length];
            for (var i = 0; i < _seats.Length; i++)
            {
                var s = _seats[i];
                if (i == _mine)
                {
                    tick[i] = new Share { Pad = mine, Upto = _number++ };
                    continue;
                }
                var skipped = default(Pad);
                // What's always waiting is lag: it's played down one at a time, but not a switch asked for in it. Slower if he's often late.
                var skip = s.Pads.Count > MostWaiting ? s.Pads.Count - 1 : 0;
                if (skip == 0 && s.Over >= (s.SinceLate > 5 * Patience ? Patience : 3 * Patience))
                {
                    if (s.Spare > 0 && s.Pads.Count > 1) skip = 1;
                    (s.Spare, s.Over) = (int.MaxValue, 0);
                }
                while (skip-- > 0) skipped = s.Pads.Dequeue().Pad.After(skipped);
                if (s.Pads.Count > 0)
                {
                    var (number, pad) = s.Pads.Dequeue();
                    (s.Last, s.Used) = (pad, number);
                    tick[i].Pad = pad.After(skipped);
                }
                else
                {
                    tick[i].Pad = s.Last.Held(); // late: he's still doing what he was
                    s.SinceLate = 0;
                }
                (s.Spare, s.Over, s.SinceLate) = (Math.Min(s.Spare, s.Pads.Count), s.Over + 1, s.SinceLate + 1);
                tick[i].Upto = s.Used;
                tick[i].Absent = s.Absent;
            }
            _ticks.Add(tick);
            Game.Step(tick);
            if (_ticks.Count % OnlineGame.CheckEvery == 0) _hashes.Add(Game.Match.StateHash());
            // At once: waiting for the next frame would be a sixtieth of a second on everything.
            foreach (var s in _seats)
                if (s.Here && s.Link != null) s.Told = Tell(s);
        }

        private bool Tell(Place s)
        {
            if (s.NeedsPiece * PieceSize < _setup.Length)
            {
                for (var i = 0; i < PiecesAtOnce && (s.NeedsPiece + i) * PieceSize < _setup.Length; i++)
                {
                    var at = (s.NeedsPiece + i) * PieceSize;
                    var p = new Writer(Kind.Piece, s.Code);
                    p.Int(s.NeedsPiece + i);
                    var n = Math.Min(PieceSize, _setup.Length - at);
                    p.Bytes(_setup, at, n);
                    s.Link!.Send(p.Done());
                }
                return true;
            }
            var from = s.Needs;
            for (var n = 0; n < PacketsAtOnce; n++)
            {
                from = Ticks(s, from);
                if (from >= _ticks.Count) break;
            }
            return true;
        }

        /// <summary>As many ticks from this one on as fit in a packet. Sent until he says he has them, so a lost packet costs nothing. Returns the next one.</summary>
        private int Ticks(Place s, int from)
        {
            var w = new Writer(Kind.Ticks, s.Code);
            w.Int(_ticks.Count);
            w.Byte((byte)Halt);
            w.Byte((byte)Who);
            // The newest state he can compare with his own.
            w.Int(_hashes.Count);
            w.Long(_hashes.Count > 0 ? _hashes[_hashes.Count - 1] : 0);
            w.Int(from);
            var count = w.Length;
            w.Byte(0);
            var n = 0;
            for (; n < 255 && from + n < _ticks.Count && w.Room(_seats.Length * 18); n++)
            {
                var tick = _ticks[from + n];
                for (var i = 0; i < tick.Length; i++)
                {
                    var before = n > 0 ? _ticks[from + n - 1][i] : default;
                    var same = n > 0 && before.Pad.Equals(tick[i].Pad);
                    var step = n > 0 ? tick[i].Upto - before.Upto : -1;
                    var told = step >= 0 && step < 7;
                    w.Byte((byte)((same ? 1 : 0) | (tick[i].Absent ? 2 : 0) | (told ? step + 1 : 0) << 2));
                    if (!told) w.Int(tick[i].Upto);
                    if (!same) tick[i].Pad.Write(w);
                }
            }
            w.Patch(count, (byte)n);
            s.Link!.Send(w.Done());
            return from + n;
        }
    }
}
