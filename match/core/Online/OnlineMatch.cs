using System;
using System.Collections.Generic;
using System.Net;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// A match online as one of its computers sees it, the host's or a guest's: what the screens and the game loop need to know, the same for
    /// both. <see cref="Listen"/> once a frame, from the moment the room is open until everybody has left, and <see cref="Tick"/> sixty times a
    /// second once it has <see cref="Started"/>.
    /// </summary>
    public sealed class OnlineMatch : IDisposable
    {
        /// <summary>The port tried first, so that it can be opened on a router by hand.</summary>
        public const int UsualPort = 27440;
        /// <summary>A guest who hasn't heard from the host for this long (seconds) has lost him.</summary>
        public const double Lost = 20;
        private const double KnockEvery = 0.2;

        private readonly Door _door;
        private readonly Host? _host;
        private readonly Guest? _guest;
        private readonly Search? _search;
        private readonly List<IPEndPoint>[] _at;
        private double _knock, _due;
        private bool _begun;
        private Relay? _relay;

        /// <summary>Host it: the setup has everybody in its people, and <paramref name="mine"/> of them is here.</summary>
        public OnlineMatch(Door door, MatchSetup setup, int mine, IReadOnlyList<ulong> codes)
        {
            _door = door;
            _host = new Host(setup, mine, codes) { Halt = Halt.Setting };
            Person = mine;
            _at = new List<IPEndPoint>[codes.Count];
            for (var i = 0; i < _at.Length; i++) _at[i] = new List<IPEndPoint>();
        }

        /// <summary>Join one, whose host may be at any of these addresses.</summary>
        public OnlineMatch(Door door, IEnumerable<IPEndPoint> host, ulong code)
        {
            _door = door;
            _guest = new Guest(_search = new Search(door, host), code);
            _at = Array.Empty<List<IPEndPoint>>();
        }

        /// <summary>A door at the usual port, or at any if that one is taken.</summary>
        public static Door Open()
        {
            try
            {
                return new Door(UsualPort);
            }
            catch (System.Net.Sockets.SocketException)
            {
                return new Door();
            }
        }

        /// <summary>A relay the others can come by, or he can, when there's no straight way.</summary>
        public Relay? Relay
        {
            get => _relay;
            set
            {
                _relay = value;
                if (_search != null) _search.Spare = value?.ToHost;
            }
        }

        /// <summary>A guest whose game comes by the relay now.</summary>
        public bool ByRelay => _search is { ByRelay: true };

        public bool Hosting => _host != null;
        private int _person = -1;
        /// <summary>Which of the match's people is at this computer. A guest is told.</summary>
        public int Person { get => _guest?.Person ?? _person; private set => _person = value; }
        /// <summary>The game as the host has it: the score, the report and the sounds are its. Null until a guest has been sent it.</summary>
        public OnlineGame? Game => _host != null ? _host.Game : _guest!.Game;
        /// <summary>The game as it's drawn here: a guest's is a moment ahead.</summary>
        public OnlineGame? Shown => _host != null ? _host.Game : _guest!.Shown;
        /// <summary>The puck has been dropped, and a guest has seen everything up to now.</summary>
        public bool Started => _host != null ? _begun : _guest!.HostTick > 0 && !_guest.CatchingUp;
        /// <summary>A guest who's coming back is being shown what he missed.</summary>
        public bool CatchingUp => _guest is { HostTick: > 0, CatchingUp: true };

        /// <summary>Why the game stands still, and which of its people it's for.</summary>
        public Halt Halt => _host?.Halt ?? (_guest!.Silent > Host.Quiet ? Halt.Missing : _guest.Halt);
        public int Who => _host?.Who ?? (_guest!.Silent > Host.Quiet ? 0 : _guest.Who);

        /// <summary>He wants it to stand still: a menu is up here, or the page between periods.</summary>
        public bool Pauses;

        /// <summary>This one is here and has the game.</summary>
        public bool Here(int person) => _host != null ? _host.Here(person) : _guest!.Game != null;

        /// <summary>Why it can't go on, in words to show, or null.</summary>
        public string? Trouble =>
            (_host?.Differs ?? _guest!.Differs) ? "The two games came out different, so this one can't go on"
            : _guest == null ? null
            : _guest.Refused != null ? $"The host plays version {_guest.Refused} and you have {CoreInfo.Version}. Everyone needs the same one"
            : _guest.Ended ? "The host has left, so the game is over"
            : _guest.Game != null && _guest.Silent > Lost ? "The connection to the host is lost"
            : null;

        /// <summary>Where one of the guests may be: his router lets us in once he has sent something here, and ours lets him in once we have.</summary>
        public void Reach(int person, IEnumerable<IPEndPoint> addresses, ulong code)
        {
            _host!.Invite(person, code);
            _at[person].Clear();
            _at[person].AddRange(addresses);
        }

        /// <summary>Where the host may be, for a guest who hasn't got to him yet: his router may have given him another address meanwhile.</summary>
        public void Reach(IEnumerable<IPEndPoint> host) => _search?.Also(_door, host);

        /// <summary>Hear from the others and answer them. <paramref name="missed"/> is called after each tick a guest who had fallen behind catches up on.</summary>
        public void Listen(double dt, Action? missed = null)
        {
            if (_host != null)
            {
                _door.Listen(_host.Knock);
                _relay?.Listen(dt, _host.Knock);
                if ((_knock -= dt) <= 0)
                {
                    _knock = KnockEvery;
                    for (var i = 0; i < _at.Length; i++)
                        if (!_host.Heard(i))
                            foreach (var a in _at[i]) _door.Open(a);
                }
                Why();
                _host.Listen(dt);
                Why();
                return;
            }
            _door.Listen((_, __) => { });
            _relay?.Listen(dt, (_, __) => false);
            _search!.Wait(dt);
            _guest!.Pauses = Pauses;
            if (Started) return; // (its ticks do the rest)
            // Not playing yet: the setup is on its way, or the start, or what he missed.
            _due = Math.Min(_due + dt, 5 * CoreInfo.Dt);
            for (; _due >= CoreInfo.Dt; _due -= CoreInfo.Dt)
            {
                _guest.Idle();
                _guest.Update(CoreInfo.Dt, missed);
            }
        }

        private void Why()
        {
            var (paused, missing) = (Pauses ? Person : _host!.Pausing, _host!.Missing);
            (_host.Halt, _host.Who) = !_begun ? (Halt.Setting, Person) : missing >= 0 ? (Halt.Missing, missing) : paused >= 0 ? (Halt.Paused, paused) : (Halt.None, 0);
        }

        /// <summary>The host drops the puck.</summary>
        public void Start()
        {
            if (_host == null) throw new InvalidOperationException("Only the host starts it");
            _begun = true;
            Why();
        }

        /// <summary>One tick's time has gone by here, with these controls. <paramref name="played"/> is called after each tick the real game has moved on.</summary>
        public void Tick(Pad pad, Action? played = null)
        {
            if (_host != null)
            {
                if (_host.Halt != Halt.None || _host.Game.Match.IsOver) return;
                _host.Step(pad);
                played?.Invoke();
                return;
            }
            if (Halt == Halt.None && !_guest!.CatchingUp) _guest.Press(pad);
            else _guest!.Idle();
            _guest.Update(CoreInfo.Dt, played);
        }

        /// <summary>What to draw now.</summary>
        public void Draw(View.MatchFrame frame)
        {
            if (_guest != null) _guest.Draw(frame);
            else frame.Capture(_host!.Game.Match);
        }

        /// <summary>Leave it. When the host does, it's over for everybody.</summary>
        public void Leave()
        {
            _host?.Close();
            for (var n = 0; n < 4; n++) _guest?.Leave();
        }

        public void Dispose()
        {
            _relay?.Close();
            _door.Dispose();
        }
    }
}
