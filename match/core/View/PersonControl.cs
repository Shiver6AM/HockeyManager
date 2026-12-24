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
    /// </summary>
    public sealed class PersonControl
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

        public PersonControl(TeamAI? ai, Side side)
        {
            _ai = ai;
            _side = side;
        }

        public int Controlled { get; private set; } = -1;
        public PadControl Pad => _pad;
        /// <summary>His pass is on its way to the man he now has.</summary>
        public bool Receiving => _away;
        /// <summary>He has asked for a one-timer off the pass on its way.</summary>
        public bool OneTimerCalled => _away && _called;
        /// <summary>Where the shot he's getting off is aimed (his own, or the one-timer he has asked for), or nothing if he isn't aiming one.</summary>
        public NetSpot? Aim => Controlled < 0 ? null : !_away ? _pad.Aim : _called && _picker.On ? _picker.Spot : (NetSpot?)null;

        /// <summary>Pick the skater for this tick, before the pad is read. Returns true if it changed.</summary>
        public bool Choose(Sim.Match m, bool switchNow)
        {
            FollowThePass(m, switchNow);
            var pick = m.Phase == MatchPhase.Faceoff ? m.DrawMan(_side).Index : _away ? _passTo : PlayerSwitch.Pick(m, _side, Controlled, switchNow);
            if (pick == Controlled) return false;
            // The skater he leaves stops: intents last until replaced, so he'd skate on otherwise.
            _released = Controlled;
            Controlled = pick;
            _pad = new PadControl();
            return true;
        }

        /// <summary>Everyone's input for this tick: the AI's players, and his from the pad.</summary>
        public void Produce(Sim.Match m, PadState pad, TickInput into, bool othersPlay = true)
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
            _ai?.SetHuman(_side, _away ? -1 : Controlled); // the AI takes him to the puck
            if (othersPlay) _ai?.Produce(m, into);
            if (_released >= 0 && _released != Controlled) into.SetIntent(_released, SkaterIntent.Idle);
            _released = -1;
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
            var hadPuck = m.Puck.Carrier == Controlled;
            var intent = _pad.Produce(m, Controlled, pad);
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
            if (loose && !_away)
            {
                _away = true;
                _ai?.ExpectPass(m, _passer, _passTo);
            }
        }
    }
}
