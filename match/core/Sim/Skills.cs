using System;
using System.Collections.Generic;
using System.IO;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// What a pro career's skill web can give a man in the match (docs/pro-career-plan.md). The first ten are the small ones: how many of them he
    /// has. The rest he has or hasn't. The ones that only change his ratings from night to night (Creature of Habit and the like) are the career's
    /// business (season/core/Careers), and the match never hears of them.
    /// </summary>
    public enum Skill
    {
        // Small ones, by the number of them.
        FirstStep,
        CloseControl,
        QuickHands,
        TightSpread,
        HardShot,
        Solid,
        Nerve,
        Linemates,
        LongPoke,
        FlatPass,
        // Wheels
        StartAndStop,
        Slipstream,
        Crossunder,
        Backpedal,
        SecondWind,
        NeverStops,
        RedLine,
        CoastToCoast,
        TwoSpeeds,
        RestOnTheIce,
        WalkTheLine,
        // Hands
        Turtle,
        GetItBack,
        ThePuckIsYours,
        AroundTheBlock,
        AllTheTimeInTheWorld,
        HighlightReel,
        PullThrough,
        OffTheWall,
        // Shot
        QuickDraw,
        OffTheWrongFoot,
        ThroughTraffic,
        Knuckler,
        NeverSettles,
        /// <summary>Which of the five: 1 high left, 2 high right, 3 low left, 4 low right, as he looks at the net, or 5 between the legs.</summary>
        OneSpot,
        Heavy,
        Cannon,
        Patience,
        GarbageMan,
        PadShot,
        TheFreeze,
        // Grit and Leader
        PaidInBlood,
        FreightTrain,
        Tenant,
        BounceUp,
        WinTheWall,
        FirstOneIn,
        Rattle,
        InHisEyes,
        EyeForAnEye,
        Lift,
        TheEar,
        AllForOne,
        PublicEnemy,
        /// <summary>1, or 2 and up for the man he has chosen, counted from the first in the setup.</summary>
        NobodyTouchesHim,
        // Pro
        ShortShifts,
        TheLastTenMinutes,
        NothingFancy,
        PlayedWithHim,
        /// <summary>Not a skill of his own: a man with Played With Him was once his teammate.</summary>
        Known,
        // Shutdown
        LongArm,
        EatTheShot,
        StickInTheLane,
        StayHome,
        /// <summary>1, or 2 and up for the man he has chosen, counted from the first in the setup.</summary>
        TheShadow,
        SteerHim,
        LastMan,
        StrikeBack,
        // Vision
        LookOff,
        Puppeteer,
        GiveAndGo,
        SlowTheGame,
        HomeRun,
        Decoy,
        FiveManRush,
        LeaveIt,
        BeforeYouAsk,
        HotHand,
        // With a button, or something to see (Match.Calls.cs).
        SettleDown,
        Chirp,
        Timeout,
        CoachOnTheIce,
        NeverOffDuty,
        FilmRoom,
        TapeJob,
        ReadTheBounce,
        WonClean,
        TheThief,
        GoThere,
        // With a motion of their own (Match.Moves.cs).
        FreeArm,
        Spin,
        ReverseHit,
        SlapPass,
        // The callings (Match.Callings.cs): given, never bought.
        FollowMe,
        LookAtTheBench,
        LastWord,
        Bait,
        WideBerth,
        HeBitesFirst,
        /// <summary>His two moves, as <see cref="Match.Signature"/> has them.</summary>
        Signature,
        BringTheHouseDown,
        NobodyHome,
        BackDoor,
        SoftLanding,
        SeenThisBefore,
        GrindThemDown,
        /// <summary>Not a skill: how he stands with the referees, 10 for like anybody else.</summary>
        Referees,
    }

    /// <summary>The skills one man brought to the game. It never changes while it's played.</summary>
    public sealed class SkillSet
    {
        /// <summary>Their names in a setup: "start-and-stop".</summary>
        public static readonly string[] Names = Array.ConvertAll((string[])Enum.GetNames(typeof(Skill)), Kebab);

        private readonly double[] _has = new double[Names.Length];

        private SkillSet(Dictionary<string, double> skills)
        {
            foreach (var kv in skills)
            {
                var i = Array.IndexOf(Names, kv.Key);
                if (i >= 0) _has[i] = Math.Max(0, kv.Value); // (one this version doesn't know does nothing)
            }
        }

        /// <summary>Null for a man without any, which is nearly everybody.</summary>
        public static SkillSet? Of(PlayerSetup p) => p.Skills == null || p.Pos == "G" ? null : new SkillSet(p.Skills);

        public double this[Skill s] => _has[(int)s];

        private static string Kebab(string name)
        {
            var s = new System.Text.StringBuilder();
            foreach (var c in name)
            {
                if (char.IsUpper(c) && s.Length > 0) s.Append('-');
                s.Append(char.ToLowerInvariant(c));
            }
            return s.ToString();
        }
    }

    /// <summary>What a man with skills has going at the moment. Only his is kept in snapshots, so games without skills are what they always were.</summary>
    public struct SkillState
    {
        /// <summary>Never Stops: seconds he hasn't slowed for, and the fastest he's been lately.</summary>
        public double Streak, Fastest;
        /// <summary>Ticks: since he was last at speed, left of his flying start, spent skating backward, left to get the puck back, since a toe drag, left of his line's lift.</summary>
        public int SinceFast, Start, Back, Lost, Drag, Lift;
        /// <summary>How long he's been out there, and whether he was on the ice last tick.</summary>
        public int Shift;
        public bool On;
        /// <summary>Came off quickly enough to get his wind back twice as fast.</summary>
        public bool Quick;
        /// <summary>The period his second wind came in.</summary>
        public int WindIn;
        /// <summary>Red Line: he's got nothing left until he has had a rest.</summary>
        public bool Spent;
        /// <summary>How many more of his line's turns he sits out, counting the one he's on now.</summary>
        public int Sits;
        public bool EarUsed, Burst;
        /// <summary>The puck he has came from a teammate, and the one he last let go of was a pass, one he wasn't looking at.</summary>
        public bool Fed, Passing, LookedOff;

        // For the skills that change what others do (Match.Minds.cs).
        /// <summary>Seconds he has stood with it.</summary>
        public double Still;
        /// <summary>Opponents (by bit) he has in front of him close enough to beat, and those he has rattled.</summary>
        public ulong Ahead, Rattled;
        /// <summary>Men beaten on this carry; the periods he rattled them, froze the goalie and set up a scorer in; the times a pass has come straight back.</summary>
        public int Beaten, RattledIn, FrozeIn, HotIn, Returned;
        /// <summary>Ticks: in front of the net with it, his side has had it, left of: a break after taking it, theirs after he lost it, their backing off, the rush, his temper, a man following him, and somebody owing him the puck.</summary>
        public int Front, Ours, Struck, TheirBreak, Slowed, Rushing, Angry, FooledFor, ReturnFor;
        /// <summary>Players, counted from 1, 0 for nobody: who he owes one, who follows him, who has his pass, who scored off it, who ran at the man he looks after.</summary>
        public int Foe, Fooled, Mate, HotMan, Tester;
        /// <summary>At full speed and not to be stopped, planted in front of the net, last man back against two, and last tick with the puck outside their line and in his own end.</summary>
        public bool Flying, Planted, Last, Outside, Deep;

        // For what he calls (Match.Calls.cs).
        /// <summary>What he said last tick; the man he has sent somewhere, counted from 1, and ticks left of it; the game second he last went over to his goalie, plus one; the man he has talked to, and what's left of that.</summary>
        public int LastCall, GoMan, Going, Tapped, Prey, Hunted;
        /// <summary>What he has his team play, counted from 1, 0 for as the coach had it; who he wants over the boards next; which of our lines he wants against each of theirs (four bits each); where his draws go; the stick he's using.</summary>
        public int Fore, Attack, Pp, Pk, NextF, NextD, Against, DrawTo, StickAs;
        /// <summary>The pass he can see coming: from, to, and ticks until it's made; below 0, until he can read another.</summary>
        public int TellFrom, TellTo, Telling;
        public double GoX, GoY;
        public ulong Chirped;
        public bool TookTimeout;

        /// <summary>Ticks he has been covering the puck for; and the man he last rolled off, or didn't, counted from 1 (Match.Moves.cs).</summary>
        public int Covered, Past;

        // For his calling, and the referees (Match.Callings.cs).
        /// <summary>Ticks: left of his line's following him, since he touched it, behind somebody's back, stood still after a whistle, left of a referee's listening; and the move he's in, how long ago the first of his two was, and left of the pair (below 0, until he can again).</summary>
        public int Follow, Unseen, Behind, Quiet, Listening, Move, MoveFor, Signed;
        /// <summary>How many times he's put the two together, gone down and argued; the periods he last baited somebody and argued in; and whether he goes down.</summary>
        public int Signatures, Dives, Argued, BaitedIn, ArguedIn, Falls;
        /// <summary>By bit: men he has hit, the five he wants for the last minute, and their plays he has seen once and twice.</summary>
        public ulong Ground, Five, SeenOnce, SeenTwice;
        /// <summary>The goalie has gone for him already this time in.</summary>
        public bool Bit;

        public void Write(BinaryWriter w)
        {
            foreach (var x in new[] { LastCall, GoMan, Going, Tapped, Prey, Hunted, Fore, Attack, Pp, Pk, NextF, NextD, Against, DrawTo, StickAs, TellFrom, TellTo, Telling, Covered, Past }) w.Write(x);
            foreach (var x in new[] { Follow, Unseen, Behind, Quiet, Listening, Move, MoveFor, Signed, Signatures, Dives, Argued, BaitedIn, ArguedIn, Falls }) w.Write(x);
            foreach (var x in new[] { Ground, Five, SeenOnce, SeenTwice }) w.Write(x);
            w.Write(Bit);
            w.Write(GoX);
            w.Write(GoY);
            w.Write(Chirped);
            w.Write(TookTimeout);
            w.Write(Streak);
            w.Write(Fastest);
            foreach (var x in new[] { SinceFast, Start, Back, Lost, Drag, Lift, Shift, WindIn, Sits }) w.Write(x);
            foreach (var x in new[] { On, Quick, Spent, EarUsed, Burst, Fed, Passing, LookedOff }) w.Write(x);
            w.Write(Still);
            w.Write(Ahead);
            w.Write(Rattled);
            foreach (var x in new[] { Beaten, RattledIn, FrozeIn, HotIn, Returned, Front, Ours, Struck, TheirBreak, Slowed, Rushing, Angry, FooledFor, ReturnFor, Foe, Fooled, Mate, HotMan, Tester }) w.Write(x);
            foreach (var x in new[] { Flying, Planted, Last, Outside, Deep }) w.Write(x);
        }

        public static SkillState Read(BinaryReader r) => new SkillState
        {
            LastCall = r.ReadInt32(), GoMan = r.ReadInt32(), Going = r.ReadInt32(), Tapped = r.ReadInt32(), Prey = r.ReadInt32(), Hunted = r.ReadInt32(), Fore = r.ReadInt32(), Attack = r.ReadInt32(), Pp = r.ReadInt32(), Pk = r.ReadInt32(), NextF = r.ReadInt32(), NextD = r.ReadInt32(), Against = r.ReadInt32(), DrawTo = r.ReadInt32(), StickAs = r.ReadInt32(), TellFrom = r.ReadInt32(), TellTo = r.ReadInt32(), Telling = r.ReadInt32(), Covered = r.ReadInt32(), Past = r.ReadInt32(),
            Follow = r.ReadInt32(), Unseen = r.ReadInt32(), Behind = r.ReadInt32(), Quiet = r.ReadInt32(), Listening = r.ReadInt32(), Move = r.ReadInt32(), MoveFor = r.ReadInt32(), Signed = r.ReadInt32(), Signatures = r.ReadInt32(), Dives = r.ReadInt32(), Argued = r.ReadInt32(), BaitedIn = r.ReadInt32(), ArguedIn = r.ReadInt32(), Falls = r.ReadInt32(),
            Ground = r.ReadUInt64(), Five = r.ReadUInt64(), SeenOnce = r.ReadUInt64(), SeenTwice = r.ReadUInt64(), Bit = r.ReadBoolean(),
            GoX = r.ReadDouble(), GoY = r.ReadDouble(), Chirped = r.ReadUInt64(), TookTimeout = r.ReadBoolean(),
            Streak = r.ReadDouble(), Fastest = r.ReadDouble(),
            SinceFast = r.ReadInt32(), Start = r.ReadInt32(), Back = r.ReadInt32(), Lost = r.ReadInt32(), Drag = r.ReadInt32(), Lift = r.ReadInt32(), Shift = r.ReadInt32(),
            WindIn = r.ReadInt32(), Sits = r.ReadInt32(),
            On = r.ReadBoolean(), Quick = r.ReadBoolean(), Spent = r.ReadBoolean(), EarUsed = r.ReadBoolean(), Burst = r.ReadBoolean(), Fed = r.ReadBoolean(), Passing = r.ReadBoolean(), LookedOff = r.ReadBoolean(),
            Still = r.ReadDouble(), Ahead = r.ReadUInt64(), Rattled = r.ReadUInt64(),
            Beaten = r.ReadInt32(), RattledIn = r.ReadInt32(), FrozeIn = r.ReadInt32(), HotIn = r.ReadInt32(), Returned = r.ReadInt32(), Front = r.ReadInt32(), Ours = r.ReadInt32(), Struck = r.ReadInt32(),
            TheirBreak = r.ReadInt32(), Slowed = r.ReadInt32(), Rushing = r.ReadInt32(), Angry = r.ReadInt32(), FooledFor = r.ReadInt32(), ReturnFor = r.ReadInt32(),
            Foe = r.ReadInt32(), Fooled = r.ReadInt32(), Mate = r.ReadInt32(), HotMan = r.ReadInt32(), Tester = r.ReadInt32(),
            Flying = r.ReadBoolean(), Planted = r.ReadBoolean(), Last = r.ReadBoolean(), Outside = r.ReadBoolean(), Deep = r.ReadBoolean(),
        };
    }

    /// <summary>What a skill did to the shot in the air.</summary>
    [Flags]
    public enum ShotMarks : byte
    {
        None = 0,
        /// <summary>Out of a toe drag, by a man who can't be blocked there.</summary>
        Dragged = 1,
        Slap = 2,
        /// <summary>At the one spot he has.</summary>
        HisSpot = 4,
        /// <summary>Off a pass, before the goalie has set his feet.</summary>
        Quick = 8,
        /// <summary>He held it in front of the goalie until he came apart, or let it go too soon.</summary>
        Waited = 16,
        Early = 32,
        /// <summary>By a man who only scores off the scraps, and it wasn't one.</summary>
        FirstShot = 64,
        /// <summary>Where he knows this goalie is weakest.</summary>
        Studied = 128,
    }

    public sealed partial class PlayerState
    {
        /// <summary>His skills, or null.</summary>
        public SkillSet? Has { get; }
        /// <summary>What he has going (<see cref="Has"/>).</summary>
        public SkillState Feats;

        // Worked out afresh every tick for everybody on a side with skills (Match.Uplift): never kept.
        private SkaterRatings? _now;
        private readonly SkaterRatings?[] _moods = new SkaterRatings?[18];
        /// <summary>What skills, his or a linemate's, do to his speed, his push and what a shift takes out of him: 1 as a rule.</summary>
        internal double Pace = 1, Push = 1, Thrift = 1;

        /// <summary>His ratings as they are at this moment.</summary>
        public SkaterRatings? Ratings => _now ?? Setup.Skater;

        public bool Can(Skill s) => Has != null && Has[s] > 0;
        /// <summary>How many of a small skill he has.</summary>
        public double Level(Skill s) => Has == null ? 0 : Has[s];

        /// <summary>How much being tired leaves him: <see cref="SkatingLimits.Fatigue"/>, unless he doesn't slow down until there's nothing left.</summary>
        public double Wind => !Can(Skill.RedLine) ? Physics.SkatingLimits.Fatigue(Energy) : Feats.Spent ? 0.55 : 1;

        /// <param name="edge">0 as he is, 1 before the last ten minutes, 2 in them.</param>
        /// <param name="star">He finishes like one.</param>
        /// <param name="temper">1 with one of his just hit, 2 owing somebody for it.</param>
        internal void Feel(int edge, bool star, int temper = 0)
        {
            var mood = edge + (star ? 3 : 0) + 6 * temper;
            if (mood == 0 || Setup.Skater == null)
            {
                _now = null;
                return;
            }
            _now = _moods[mood] ??= Changed(Setup.Skater, (edge == 2 ? 1.15 : edge == 1 ? 0.93 : 1) * (temper == 1 ? 1.1 : 1), star, temper == 2 ? 25 : 0);
        }

        private static SkaterRatings Changed(SkaterRatings r, double by, bool star, double shaky)
        {
            double X(double v) => Math.Min(99, v * by);
            var shooting = Math.Max(20, X(r.Shooting) - shaky);
            return new SkaterRatings
            {
                Skating = X(r.Skating), Shooting = star ? Math.Max(shooting, Math.Min(95, Math.Max(88, shooting + 12))) : shooting, Passing = X(r.Passing), Handling = Math.Max(20, X(r.Handling) - shaky), OffIQ = X(r.OffIQ),
                DefIQ = X(r.DefIQ), Checking = X(r.Checking), Faceoffs = X(r.Faceoffs), Discipline = X(r.Discipline), Endurance = X(r.Endurance),
            };
        }
    }
}
