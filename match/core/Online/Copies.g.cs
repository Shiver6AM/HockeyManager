// Written by `npm run match -- copies match/core/Online/Copies.g.cs` (harness/Copies.cs). Don't edit it.
using HockeyGM.Match.Online;

namespace HockeyGM.Match.AI
{
    public sealed partial class Brawler
    {
        internal void CopyFrom(Brawler o)
        {
            _punchAt = o._punchAt;
            _planUntil = o._planUntil;
            _restUntil = o._restUntil;
            _tuckUntil = o._tuckUntil;
            _leanUntil = o._leanUntil;
            _push = o._push;
            _turn = o._turn;
            _saw = o._saw;
        }
    }

    public sealed partial class InfluenceMap
    {
        internal void CopyFrom(InfluenceMap o)
        {
            Copy.Array(o.Open, Open);
            Copy.List(o._opponents, _opponents);
        }
    }

    public sealed partial class LooseRead
    {
        internal void CopyFrom(LooseRead o)
        {
            Copy.List(o.Path, Path);
            Copy.Array(o._seconds, _seconds);
            Copy.Array(o._at, _at);
            ExpectSide = o.ExpectSide;
            Fastest = o.Fastest;
            At = o.At;
            Copy.Array(o._sideAt, _sideAt);
            Copy.Array(o._sideIn, _sideIn);
        }
    }

    public sealed partial class TeamAI
    {
        internal void CopyFrom(TeamAI o)
        {
            for (var i = 0; i < _brains.Length; i++) _brains[i].CopyFrom(o._brains[i]);
            Copy.Array(o._controls, _controls);
            for (var i = 0; i < _humans.Length; i++) Copy.List(o._humans[i], _humans[i]);
            _loose.CopyFrom(o._loose);
            Copy.Array(o._target, _target);
            Copy.Array(o._round, _round);
            Copy.Array(o._chasing, _chasing);
            Copy.Array(o._hustleUntil, _hustleUntil);
            Copy.Array(o._eased, _eased);
            Copy.Array(o._easedFor, _easedFor);
            _lastCarrier = o._lastCarrier;
            _rng.CopyFrom(o._rng);
            Copy.Array(o._nextDecide, _nextDecide);
            Copy.Array(o._cooldown, _cooldown);
            Copy.Array(o._decision, _decision);
            Copy.List(o._scratch, _scratch);
            Copy.Map(o.Picks, Picks);
            Copy.Array(o.LastPick, LastPick);
            _passFrom = o._passFrom;
            _passTo = o._passTo;
            _passTick = o._passTick;
            LastPassOdds = o.LastPassOdds;
            _idle = o._idle;
            PuckDecisions = o.PuckDecisions;
            DefensivePlays = o.DefensivePlays;
            Copy.Array(o._shotCalled, _shotCalled);
            Copy.Array(o._shotAim, _shotAim);
            _personsPass = o._personsPass;
            _tick = o._tick;
            Copy.Array(o._hadAt, _hadAt);
            Copy.Array(o._lostAt, _lostAt);
            Copy.Array(o._dumpedAt, _dumpedAt);
            _alone = o._alone;
            _move = o._move;
            _inAlone = o._inAlone;
            _inAloneAt = o._inAloneAt;
            _aloneSince = o._aloneSince;
            Copy.Array(o._draw, _draw);
            for (var i = 0; i < _brawlers.Length; i++) _brawlers[i].CopyFrom(o._brawlers[i]);
        }
    }

    public sealed partial class TeamBrain
    {
        internal void CopyFrom(TeamBrain o)
        {
            Situation = o.Situation;
            Loose = o.Loose;
            Map.CopyFrom(o.Map);
            Copy.Array(o._role, _role);
            Copy.Array(o._since, _since);
            Copy.Map(o._nudge, _nudge);
            _lastThink = o._lastThink;
            _lastCarrier = o._lastCarrier;
            _expectSide = o._expectSide;
            _onIceKey = o._onIceKey;
            _lastReceiver = o._lastReceiver;
            Special = o.Special;
            PowerPlaySide = o.PowerPlaySide;
            CarrierSlot = o.CarrierSlot;
            Tactics = o.Tactics;
            _shape = o._shape;
            _skaters = o._skaters;
            PuckSpot = o.PuckSpot;
            StrongSide = o.StrongSide;
            _zone = o._zone;
            Receiver = o.Receiver;
            AfterIt = o.AfterIt;
            LaneMan = o.LaneMan;
            _presser = o._presser;
            _step = o._step;
            _stepTick = o._stepTick;
            _stepFor = o._stepFor;
            _walk = o._walk;
            _walkTick = o._walkTick;
            _walkFor = o._walkFor;
            Copy.Array(o._mark, _mark);
            _shotAt = o._shotAt;
        }
    }
}

namespace HockeyGM.Match.Maths
{
    public sealed partial class Rng
    {
        internal void CopyFrom(Rng o)
        {
            State = o.State;
        }
    }
}

namespace HockeyGM.Match.Sim
{
    public sealed partial class DrawState
    {
        internal void CopyFrom(DrawState o)
        {
            Ticks = o.Ticks;
            DropTick = o.DropTick;
            Home = o.Home;
            Away = o.Away;
            Winner = o.Winner;
            Clean = o.Clean;
            To = o.To;
            WonTick = o.WonTick;
        }
    }

    public sealed partial class FightState
    {
        internal void CopyFrom(FightState o)
        {
            Stage = o.Stage;
            Cause = o.Cause;
            Over = o.Over;
            Ticks = o.Ticks;
            A = o.A;
            B = o.B;
            Jumped = o.Jumped;
            AtTheDraw = o.AtTheDraw;
            Winner = o.Winner;
            End = o.End;
            GrudgeBy = o.GrudgeBy;
            GrudgeOver = o.GrudgeOver;
            Grudge = o.Grudge;
            GrudgeTick = o.GrudgeTick;
            Answers = o.Answers;
            Refused = o.Refused;
            RefusedBy = o.RefusedBy;
            RefusedTick = o.RefusedTick;
            Raised = o.Raised;
        }
    }

    public sealed partial class Match
    {
        internal void CopyFrom(Match o)
        {
            Copy.Array(o.NetKnocked, NetKnocked);
            _netOffTicks = o._netOffTicks;
            _netByAttack = o._netByAttack;
            Trips = o.Trips;
            NetsOff = o.NetsOff;
            _plan = o._plan;
            _planKey = o._planKey;
            _planSide = o._planSide;
            Copy.Array(o._level, _level);
            Home.CopyFrom(o.Home);
            Away.CopyFrom(o.Away);
            Puck.CopyFrom(o.Puck);
            Phase = o.Phase;
            Stoppage = o.Stoppage;
            Tick = o.Tick;
            Period = o.Period;
            PeriodTicks = o.PeriodTicks;
            PeriodLengthTicks = o.PeriodLengthTicks;
            ElapsedBeforePeriod = o.ElapsedBeforePeriod;
            ShootoutWinner = o.ShootoutWinner;
            for (var i = 0; i < _players.Count; i++) _players[i].CopyFrom(o._players[i]);
            Copy.Map(o._indexOf, _indexOf);
            Copy.Told(o._events, _events);
            Copy.Told(o._goals, _goals);
            _rng.CopyFrom(o._rng);
            _phaseTicks = o._phaseTicks;
            Draw.CopyFrom(o.Draw);
            Fight.CopyFrom(o.Fight);
            KnockDowns = o.KnockDowns;
            Copy.List(o._goaliePath, _goaliePath);
            Copy.Told(o._injuries, _injuries);
            Copy.Array(o.HurtRisk, HurtRisk);
            Clashes = o.Clashes;
            Caught = o.Caught;
            Tangles = o.Tangles;
            LimbStumbles = o.LimbStumbles;
            LimbFalls = o.LimbFalls;
            Leaning = o.Leaning;
            ClashPlace = o.ClashPlace;
            ClashForce = o.ClashForce;
            LastPuckContact = o.LastPuckContact;
            Copy.Array(o._obstacles, ref _obstacles);
            _obstacleCount = o._obstacleCount;
            Lifts = o.Lifts;
            Pins = o.Pins;
            PinsBroken = o.PinsBroken;
            PinWhistles = o.PinWhistles;
            Copy.Told(o._penaltyEvents, _penaltyEvents);
            Copy.Each(o._pending, _pending, (a, b) => b.CopyFrom(a));
            _faceoffSpot = o._faceoffSpot;
            Copy.Array(o._puckInZone, _puckInZone);
            _delayedOffside = o._delayedOffside;
            _offsideTouch = o._offsideTouch;
            _icingSide = o._icingSide;
            _icingFrom = o._icingFrom;
            _icingY = o._icingY;
            _pendingSide = o._pendingSide;
            _cleanRelease = o._cleanRelease;
            _stillTicks = o._stillTicks;
            _deadTicks = o._deadTicks;
            Copy.Array(o._gear, _gear);
            _soRound = o._soRound;
            _soTurn = o._soTurn;
            _soTicks = o._soTicks;
            _soShooter = o._soShooter;
            _soShot = o._soShot;
            _soPause = o._soPause;
            Copy.Array(o._soMade, _soMade);
            Copy.Array(o._soTaken, _soTaken);
            Shot.CopyFrom(o.Shot);
            _lastSave = o._lastSave;
            for (var i = 0; i < _touches.Length; i++) Copy.Array(o._touches[i], ref _touches[i]);
            Tips = o.Tips;
            _froze = o._froze;
            Copy.Array(o._skilled, _skilled);
            _marks = o._marks;
        }
    }

    public sealed partial class Penalty
    {
        internal void CopyFrom(Penalty o)
        {
            Player = o.Player;
            TicksLeft = o.TicksLeft;
            Minutes = o.Minutes;
            Counts = o.Counts;
            Infraction = o.Infraction;
        }
    }

    public sealed partial class PlayerState
    {
        internal void CopyFrom(PlayerState o)
        {
            Position = o.Position;
            Velocity = o.Velocity;
            Facing = o.Facing;
            OnIce = o.OnIce;
            Energy = o.Energy;
            Intent = o.Intent;
            Blade = o.Blade;
            BladeVelocity = o.BladeVelocity;
            Cradle = o.Cradle;
            CradleWidth = o.CradleWidth;
            Drawback = o.Drawback;
            DrawbackGrace = o.DrawbackGrace;
            Action = o.Action;
            ActionPhase = o.ActionPhase;
            ActionTicks = o.ActionTicks;
            ActionAim = o.ActionAim;
            ActionLoft = o.ActionLoft;
            ActionLanded = o.ActionLanded;
            LastRequest = o.LastRequest;
            DownTicks = o.DownTicks;
            StumbleTicks = o.StumbleTicks;
            Knock = o.Knock;
            Rocked = o.Rocked;
            Jarred = o.Jarred;
            StickWait = o.StickWait;
            LegWait = o.LegWait;
            WallHit = o.WallHit;
            LiftedTicks = o.LiftedTicks;
            HadIt = o.HadIt;
            PinnedBy = o.PinnedBy;
            PinTicks = o.PinTicks;
            PinLost = o.PinLost;
            PinFree = o.PinFree;
            PinWait = o.PinWait;
            HandOff = o.HandOff;
            GripWait = o.GripWait;
            SweepWait = o.SweepWait;
            GloveTicks = o.GloveTicks;
            GloveWait = o.GloveWait;
            Fights = o.Fights;
            SaidNo = o.SaidNo;
            CallTicks = o.CallTicks;
            Track = o.Track;
            GoalieOut = o.GoalieOut;
            Keeper = o.Keeper;
            Changing = o.Changing;
            ChangeTicks = o.ChangeTicks;
            Goals = o.Goals;
            Assists = o.Assists;
            PlusMinus = o.PlusMinus;
            ShotsOnGoal = o.ShotsOnGoal;
            Attempts = o.Attempts;
            FaceoffsWon = o.FaceoffsWon;
            FaceoffsLost = o.FaceoffsLost;
            Hits = o.Hits;
            Blocks = o.Blocks;
            IceTicks = o.IceTicks;
            Shifts = o.Shifts;
            Pim = o.Pim;
            Ppg = o.Ppg;
            Ppa = o.Ppa;
            Shg = o.Shg;
            ShotsAgainst = o.ShotsAgainst;
            GoalsAgainst = o.GoalsAgainst;
            Feats = o.Feats;
            _now = o._now;
            Pace = o.Pace;
            Push = o.Push;
            Thrift = o.Thrift;
        }
    }

    public sealed partial class PuckState
    {
        internal void CopyFrom(PuckState o)
        {
            Position = o.Position;
            Velocity = o.Velocity;
            Carrier = o.Carrier;
            InNet = o.InNet;
            LastTouch = o.LastTouch;
            ReleasedBy = o.ReleasedBy;
            ReleaseTicks = o.ReleaseTicks;
            CarryTicks = o.CarryTicks;
            WobblePhase = o.WobblePhase;
            LooseTicks = o.LooseTicks;
            Flipped = o.Flipped;
        }
    }

    public sealed partial class ShotState
    {
        internal void CopyFrom(ShotState o)
        {
            Active = o.Active;
            Shooter = o.Shooter;
            Side = o.Side;
            Tick = o.Tick;
            From = o.From;
            Speed = o.Speed;
            OnNet = o.OnNet;
            TargetY = o.TargetY;
            TargetZ = o.TargetZ;
            ReadFrom = o.ReadFrom;
            React = o.React;
            MisreadY = o.MisreadY;
            MisreadZ = o.MisreadZ;
            Save = o.Save;
            Rebound = o.Rebound;
            Chance = o.Chance;
            Tipped = o.Tipped;
            Tried = o.Tried;
        }
    }

    public sealed partial class TeamState
    {
        internal void CopyFrom(TeamState o)
        {
            Copy.Array(o.Players, Players);
            Goalie = o.Goalie;
            for (var i = 0; i < ForwardLines.Length; i++) Copy.Array(o.ForwardLines[i], ref ForwardLines[i]);
            for (var i = 0; i < DefencePairs.Length; i++) Copy.Array(o.DefencePairs[i], ref DefencePairs[i]);
            for (var i = 0; i < ThreeOnThree.Length; i++) Copy.Array(o.ThreeOnThree[i], ref ThreeOnThree[i]);
            for (var i = 0; i < FourOnFour.Length; i++) Copy.Array(o.FourOnFour[i], ref FourOnFour[i]);
            for (var i = 0; i < PowerPlay.Length; i++) Copy.Array(o.PowerPlay[i], ref PowerPlay[i]);
            for (var i = 0; i < PenaltyKill.Length; i++) Copy.Array(o.PenaltyKill[i], ref PenaltyKill[i]);
            Copy.Array(o.PowerPlay4, PowerPlay4);
            Copy.Array(o.PenaltyKill3, PenaltyKill3);
            Copy.Array(o.ExtraAttacker, ExtraAttacker);
            Copy.Array(o.ShootoutOrder, ShootoutOrder);
            Copy.Array(o._hurt, _hurt);
            Copy.Array(o.Depth, Depth);
            Copy.Array(o.ForwardShare, ForwardShare);
            Copy.Array(o.DefenceShare, DefenceShare);
            Copy.Map(o._slots, _slots);
            Score = o.Score;
            Shots = o.Shots;
            ShotAttempts = o.ShotAttempts;
            FaceoffWins = o.FaceoffWins;
            Copy.Array(o.PeriodGoals, ref PeriodGoals);
            ForwardUnit = o.ForwardUnit;
            DefenceUnit = o.DefenceUnit;
            ForwardShiftTicks = o.ForwardShiftTicks;
            DefenceShiftTicks = o.DefenceShiftTicks;
            ForwardShiftLength = o.ForwardShiftLength;
            DefenceShiftLength = o.DefenceShiftLength;
            Copy.Array(o.ForwardTime, ref ForwardTime);
            Copy.Array(o.DefenceTime, ref DefenceTime);
            EvenTicks = o.EvenTicks;
            SpecialUnit = o.SpecialUnit;
            SpecialTicks = o.SpecialTicks;
            Copy.Each(o.Box, Box, (a, b) => b.CopyFrom(a));
            GoaliePulled = o.GoaliePulled;
            NoChange = o.NoChange;
            Pim = o.Pim;
            PpGoals = o.PpGoals;
            PpOpps = o.PpOpps;
            Offsides = o.Offsides;
            Icings = o.Icings;
            Penalties = o.Penalties;
        }
    }
}

namespace HockeyGM.Match.View
{
    public sealed partial class PadControl
    {
        internal void CopyFrom(PadControl o)
        {
            _prev = o._prev;
            _out = o._out;
            _shootHeld = o._shootHeld;
            _passHeld = o._passHeld;
            _cooldown = o._cooldown;
            _swing = o._swing;
            Copy.Array(o._strokes, _strokes);
            _strokeCount = o._strokeCount;
            _skill.CopyFrom(o._skill);
            _picker.CopyFrom(o._picker);
            LastFlick = o.LastFlick;
            _taken = o._taken;
            _spent = o._spent;
            _flick = o._flick;
            _was = o._was;
            _running = o._running;
            _way = o._way;
        }
    }

    public sealed partial class PeopleControl
    {
        internal void CopyFrom(PeopleControl o)
        {
            for (var i = 0; i < _all.Length; i++) _all[i].CopyFrom(o._all[i]);
            Copy.Array(o._pads, _pads);
        }
    }

    public sealed partial class PersonControl
    {
        internal void CopyFrom(PersonControl o)
        {
            _pad.CopyFrom(o._pad);
            _released = o._released;
            _passer = o._passer;
            _passTo = o._passTo;
            _passTick = o._passTick;
            _away = o._away;
            _called = o._called;
            _shootBefore = o._shootBefore;
            _drawing = o._drawing;
            _picker.CopyFrom(o._picker);
            ComingOff = o.ComingOff;
            _asks = o._asks;
            Controlled = o.Controlled;
            Absent = o.Absent;
        }
    }

    public sealed partial class ShotPicker
    {
        internal void CopyFrom(ShotPicker o)
        {
            _held = o._held;
            _picked = o._picked;
            _taken = o._taken;
            _side = o._side;
            _since = o._since;
            _shooter = o._shooter;
            _after = o._after;
            On = o.On;
            Spot = o.Spot;
        }
    }

    public sealed partial class SkillStick
    {
        internal void CopyFrom(SkillStick o)
        {
            _rested = o._rested;
            _pulled = o._pulled;
            _turned = o._turned;
            _begun = o._begun;
            _sinceBack = o._sinceBack;
            _click = o._click;
            _sinceDrag = o._sinceDrag;
            _drag = o._drag;
            _wide = o._wide;
            _clicked = o._clicked;
            _from = o._from;
            At = o.At;
            Back = o.Back;
            Pushed = o.Pushed;
        }
    }
}
