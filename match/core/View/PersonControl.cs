using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>
    /// One person playing one side: which skater he has, and what his controller does with him, tick by
    /// tick. Unity and the scripted person both play through this.
    /// <para>When he passes, he has the man it's going to at once. The AI skates that man onto the pass until
    /// it arrives, and shoot pressed (or held) on the way is a one-timer, timed for him.</para>
    /// <para>He can keep one position instead (stage S11): he plays whoever has it on the ice and never switches, and
    /// while nobody does (a change, a penalty kill without it) he has no one and the AI plays. With more than one
    /// person in the game, <see cref="PeopleControl"/> owns them all.</para>
    /// </summary>
    public sealed partial class PersonControl
    {
        /// <summary>A pass that hasn't arrived in this long isn't going to.</summary>
        public const int PassTicks = 110;

        private readonly TeamAI? _ai;
        private readonly Side _side;
        private PadControl _pad = new PadControl();
        private int _released = -1;
        private int _passer = -1, _passTo = -1, _passTick;
        private bool _away, _called, _shootBefore, _drawing;
        private readonly ShotPicker _picker = new ShotPicker();

        private readonly PeopleControl? _people;

        public PersonControl(TeamAI? ai, Side side, LineSlot? keeps = null) : this(ai, side, keeps, null) { }

        /// <summary>For a pro career: he has this one player all game.</summary>
        public PersonControl(TeamAI? ai, Side side, string man) : this(ai, side, null, null, man) { }

        internal PersonControl(TeamAI? ai, Side side, LineSlot? keeps, PeopleControl? people, string? man = null)
        {
            Man = man;
            _ai = ai;
            _side = side;
            Keeps = keeps;
            _people = people;
        }

        public Side Side => _side;
        /// <summary>The position he keeps all game, or nothing if he switches.</summary>
        public LineSlot? Keeps { get; }
        /// <summary>The one player he is all game (a pro career), or nothing.</summary>
        public string? Man { get; }
        /// <summary>He has asked to come off: the AI takes him to the bench as soon as he can go.</summary>
        public bool ComingOff { get; private set; }
        private bool _asks;
        /// <summary>The skater the AI has to leave to him: not the man his pass is on its way to, whom it takes to the puck.</summary>
        internal int Leaves => _away ? -1 : Controlled;

        public int Controlled { get; private set; } = -1;
        /// <summary>He isn't there (his connection is gone): he has nobody, and the AI plays until he's back.</summary>
        public bool Absent;
        public PadControl Pad => _pad;
        /// <summary>What a career's player can call (<see cref="CallMenu"/>).</summary>
        public CallMenu Calls { get; } = new CallMenu();
        /// <summary>His pass is on its way to the man he now has.</summary>
        public bool Receiving => _away;
        /// <summary>He has asked for a one-timer off the pass on its way.</summary>
        public bool OneTimerCalled => _away && _called;
        /// <summary>Where the shot he's getting off is aimed (his own, or the one-timer he has asked for), or nothing if he isn't aiming one.</summary>
        public NetSpot? Aim => Controlled < 0 ? null : !_away ? _pad.Aim : _called && _picker.On ? _picker.Spot : (NetSpot?)null;

        /// <summary>Pick the skater for this tick, before the pad is read. Returns true if it changed.</summary>
        public bool Choose(Sim.Match m, bool switchNow)
        {
            FollowThePass(m, switchNow || Absent);
            var pick = Absent ? -1
                : Man != null ? Himself(m, switchNow)
                : Keeps is LineSlot slot ? InPosition(m, slot)
                : Fighter(m) is var f && f >= 0 ? f
                : _people != null && _people.Shares(this) ? (_away ? _passTo : _people.Pick(m, this, switchNow))
                : m.Phase == MatchPhase.Faceoff ? m.DrawMan(_side).Index : _away ? _passTo : PlayerSwitch.Pick(m, _side, Controlled, switchNow);
            if (pick == Controlled) return false;
            // The skater he leaves stops: intents last until replaced, so he'd skate on otherwise.
            _released = Controlled;
            Controlled = pick;
            _pad = new PadControl();
            return true;
        }

        /// <summary>A pro career's player: his own man from his first shift to his last. Called off, he skates there himself, or asks (the switch button) and is taken.</summary>
        private int Himself(Sim.Match m, bool switchNow)
        {
            var i = m.IndexOf(Man!);
            if (i < 0) return -1;
            var p = m.Players[i];
            if (!p.OnIce) return Off();
            if (m.InShootout) return m.ShootoutShooter == i ? i : -1;
            if (m.Phase != MatchPhase.Play) (ComingOff, _asks) = (false, false);
            else if (switchNow && !ComingOff) (ComingOff, _asks) = (true, true);
            return ComingOff && p.Changing && m.Puck.Carrier != i ? -1 : i;
        }

        /// <summary>His side's man in a fight, or in on one: whoever switches has him.</summary>
        private int Fighter(Sim.Match m)
        {
            if (!m.Fight.On) return -1;
            var i = m.Players[m.Fight.A.Man].Side == _side ? m.Fight.A.Man : m.Fight.B.Man;
            return m.Players[i].OnIce && (_people == null || _people.Free(this, m.Players[i])) ? i : -1;
        }

        private int Off()
        {
            (ComingOff, _asks) = (false, false);
            return -1;
        }

        /// <summary>The man in his position now: the one he has until he's called off, then the next to come on. -1 while there's none.</summary>
        private int InPosition(Sim.Match m, LineSlot slot)
        {
            if (m.Phase == MatchPhase.Faceoff)
            {
                // Two of them on (a power play): he has the one taking the draw.
                var draw = m.DrawMan(_side);
                if (m.Team(_side).SlotOf(draw) == slot && Fit(m, draw) && (_people == null || _people.Free(this, draw))) return draw.Index;
            }
            if (Controlled >= 0 && Fit(m, m.Players[Controlled])) return Controlled;
            foreach (var p in m.Players)
                if (p.Side == _side && !p.IsGoalie && Fit(m, p) && m.Team(_side).SlotOf(p) == slot && (_people == null || _people.Free(this, p))) return p.Index;
            return -1;
        }

        /// <summary>On the ice and staying there, or finishing his play with the puck first.</summary>
        internal static bool Fit(Sim.Match m, PlayerState p) => p.OnIce && (!p.IsGoalie || PlayerSwitch.Keeps(m, p)) && (!p.Changing || m.Puck.Carrier == p.Index);

        /// <summary>Everyone's input for this tick: the AI's players, and his from the pad. For one person on his own: <see cref="PeopleControl"/> does it for several.</summary>
        public void Produce(Sim.Match m, PadState pad, TickInput into, bool othersPlay = true)
        {
            Ready(m, ref pad);
            _ai?.SetHuman(_side, Leaves); // the AI takes him to the puck
            if (othersPlay) _ai?.Produce(m, into);
            LetGo(into);
            Play(m, pad, into);
            // On the bench or over the boards, what he calls is heard.
            if (Man == null || !Calls.Says || m.IndexOf(Man) is var i && i < 0) return;
            var x = m.Players[i].OnIce ? m.Players[i].Intent : SkaterIntent.Idle;
            foreach (var kv in into.Intents) if (kv.Key == i) x = kv.Value;
            into.SetIntent(i, Calls.Say(x));
        }

        /// <summary>Before the AI plays: what his pad says about the pass on its way.</summary>
        internal void Ready(Sim.Match m, ref PadState pad)
        {
            if (m.Phase == MatchPhase.Faceoff) _drawing = true;
            else if (_drawing)
            {
                // The press that took the draw is spent: nothing he's still holding shoots or passes.
                if (pad.Shoot || pad.Pass || pad.Saucer || pad.Check || pad.Poke) pad.Shoot = pad.Pass = pad.Saucer = pad.Check = pad.Poke = false;
                else _drawing = false;
            }
            if (_away)
            {
                // The stick was picking the man to pass to: it aims the shot once it moves from there.
                var him = m.Players[_passTo];
                _called |= pad.Shoot;
                _picker.Step(m, him, pad, m.InAttackingZone(him));
                if (_called) _ai?.CallShot(_side, _picker.Spot);
            }
            else if (Controlled >= 0) _picker.Step(m, m.Players[Controlled], pad, false);
        }

        /// <summary>The skater he has just left stops.</summary>
        internal void LetGo(TickInput into)
        {
            if (_released >= 0 && _released != Controlled) into.SetIntent(_released, SkaterIntent.Idle);
            _released = -1;
        }

        /// <summary>His own skater's input, over whatever the AI gave him.</summary>
        internal void Play(Sim.Match m, PadState pad, TickInput into)
        {
            if (Controlled < 0) return;
            if (_away && _ai != null)
            {
                // The one-timer he asked for goes where he's aiming until the stick meets the puck.
                var him = m.Players[_passTo];
                if (!_called || him.Action != ActionKind.OneTimer || !PadControl.Swinging(him)) return;
                var (aim, loft) = ShotPicker.Toward(m, him, _picker.Spot, ActionKind.OneTimer);
                into.SetIntent(_passTo, him.Intent.With(IntentButtons.Direct).WithAction(ActionKind.OneTimer, aim, loft));
                return;
            }
            if (m.Celebrating && pad.Move.Length < 0.3) return; // he goes with the others, unless he's steered
            var hadPuck = m.Puck.Carrier == Controlled;
            var intent = _pad.Produce(m, Controlled, pad);
            if (_asks) (intent, _asks) = (intent.With(IntentButtons.ComeOff), false);
            into.SetIntent(Controlled, intent);
            if (hadPuck && ActionSpecIsPass(intent.Action))
            {
                (_passer, _passTo, _passTick) = (Controlled, PadControl.PassTarget(m, m.Players[Controlled], pad.AimAt, pad.Move), m.Tick);
                _called = false;
            }
            else if (_passer == Controlled && pad.Shoot && !_shootBefore) _called = true; // pressed while the pass is still leaving
            _shootBefore = pad.Shoot;
        }

        private static bool ActionSpecIsPass(ActionKind k) => k != ActionKind.None && ActionSpec.Of(k).IsPass;

        /// <summary>His pass: with its man from the moment it leaves until someone has it, it dies, or he switches away.</summary>
        private void FollowThePass(Sim.Match m, bool switchNow)
        {
            if (_passer < 0) return;
            var loose = m.Puck.Carrier < 0 && !m.Puck.InNet && m.Phase == MatchPhase.Play;
            var over = _passTo < 0 || switchNow || m.Tick - _passTick > PassTicks || !m.Players[_passTo].OnIce || m.Phase != MatchPhase.Play
                || (loose && m.Puck.LastTouch != _passer) || (!loose && m.Puck.Carrier != _passer);
            if (over)
            {
                _passer = -1;
                _away = false;
                return;
            }
            if (loose && !_away && (Keeps != null || Man != null || _people != null && !_people.Free(this, m.Players[_passTo])))
            {
                // It's for the man who has him, or for the AI if he can't leave his position: he stays where he is.
                _ai?.ExpectPass(m, _passer, _passTo, false);
                _passer = -1;
                return;
            }
            if (loose && !_away)
            {
                _away = true;
                _ai?.ExpectPass(m, _passer, _passTo);
            }
        }
    }
}
