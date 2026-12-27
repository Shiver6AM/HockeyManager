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
        // Hands
        Turtle,
        GetItBack,
        ThePuckIsYours,
        AroundTheBlock,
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
        // Grit and Leader
        PaidInBlood,
        Lift,
        TheEar,
        AllForOne,
        // Pro
        ShortShifts,
        TheLastTenMinutes,
        NothingFancy,
        // Shutdown
        LongArm,
        EatTheShot,
        StickInTheLane,
        StayHome,
        // Vision
        LookOff,
        Puppeteer,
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

        public void Write(BinaryWriter w)
        {
            w.Write(Streak);
            w.Write(Fastest);
            foreach (var x in new[] { SinceFast, Start, Back, Lost, Drag, Lift, Shift, WindIn, Sits }) w.Write(x);
            foreach (var x in new[] { On, Quick, Spent, EarUsed, Burst, Fed, Passing, LookedOff }) w.Write(x);
        }

        public static SkillState Read(BinaryReader r) => new SkillState
        {
            Streak = r.ReadDouble(), Fastest = r.ReadDouble(),
            SinceFast = r.ReadInt32(), Start = r.ReadInt32(), Back = r.ReadInt32(), Lost = r.ReadInt32(), Drag = r.ReadInt32(), Lift = r.ReadInt32(), Shift = r.ReadInt32(),
            WindIn = r.ReadInt32(), Sits = r.ReadInt32(),
            On = r.ReadBoolean(), Quick = r.ReadBoolean(), Spent = r.ReadBoolean(), EarUsed = r.ReadBoolean(), Burst = r.ReadBoolean(), Fed = r.ReadBoolean(), Passing = r.ReadBoolean(), LookedOff = r.ReadBoolean(),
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
    }

    public sealed partial class PlayerState
    {
        /// <summary>His skills, or null.</summary>
        public SkillSet? Has { get; }
        /// <summary>What he has going (<see cref="Has"/>).</summary>
        public SkillState Feats;

        // Worked out afresh every tick for everybody on a side with skills (Match.Uplift): never kept.
        private SkaterRatings? _now;
        private readonly SkaterRatings?[] _moods = new SkaterRatings?[6];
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
        internal void Feel(int edge, bool star)
        {
            var mood = edge + (star ? 3 : 0);
            if (mood == 0 || Setup.Skater == null)
            {
                _now = null;
                return;
            }
            _now = _moods[mood] ??= Changed(Setup.Skater, edge == 2 ? 1.15 : edge == 1 ? 0.93 : 1, star);
        }

        private static SkaterRatings Changed(SkaterRatings r, double by, bool star)
        {
            double X(double v) => Math.Min(99, v * by);
            var shooting = X(r.Shooting);
            return new SkaterRatings
            {
                Skating = X(r.Skating), Shooting = star ? Math.Max(shooting, Math.Min(95, Math.Max(88, shooting + 12))) : shooting, Passing = X(r.Passing), Handling = X(r.Handling), OffIQ = X(r.OffIQ),
                DefIQ = X(r.DefIQ), Checking = X(r.Checking), Faceoffs = X(r.Faceoffs), Discipline = X(r.Discipline), Endurance = X(r.Endurance),
            };
        }
    }
}
