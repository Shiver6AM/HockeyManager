using System;
using System.IO;
using HockeyGM.Match.Maths;

namespace HockeyGM.Match.Sim
{
    /// <summary>Where a fight has got to.</summary>
    public enum FightStage : byte
    {
        None = 0,
        /// <summary>One man has come over to another, and the gloves are still on.</summary>
        Asking = 1,
        /// <summary>They've both said yes: gloves and sticks are down and they're circling.</summary>
        Squaring = 2,
        Fighting = 3,
        /// <summary>It's over, and the linesmen are in.</summary>
        Over = 4,
    }

    /// <summary>What it's about.</summary>
    public enum FightCause : byte
    {
        None = 0,
        BigHit = 1,
        /// <summary>...on one of their best men.</summary>
        Star = 2,
        FromBehind = 3,
        Goalie = 4,
        /// <summary>He's been hitting everybody all night.</summary>
        AllNight = 5,
        /// <summary>Nothing but one man asking.</summary>
        Asked = 6,
        /// <summary>Something from the last time these two met (<see cref="Contract.BadBlood"/>).</summary>
        LastTime = 7,
    }

    /// <summary>How it ended.</summary>
    public enum FightEnd : byte
    {
        None = 0,
        /// <summary>One of them went down.</summary>
        Down = 1,
        /// <summary>The linesmen had seen enough.</summary>
        Linesmen = 2,
        /// <summary>Neither had anything left.</summary>
        Spent = 3,
    }

    public enum FightAnswer : byte
    {
        None = 0,
        Yes = 1,
        No = 2,
    }

    /// <summary>One man's side of a fight.</summary>
    public struct Fighter
    {
        /// <summary>His index, or -1.</summary>
        public int Man;
        public FightAnswer Says;
        /// <summary>His button has been up since he was asked, so the next press is an answer.</summary>
        public bool Ready;
        /// <summary>How steady he is on his feet, and what he has left to throw with, 1 down to 0. No balance and he's down.</summary>
        public double Balance, Wind;
        /// <summary>How good a hold he has of the other's sweater, 0 to 1.</summary>
        public double Grip;
        /// <summary>His chin is down and he's tying the other man up, 0 to 1.</summary>
        public double Tuck;
        /// <summary>The punch he's throwing (<see cref="ActionKind.Overhand"/>, <see cref="ActionKind.Uppercut"/>), and how far into it he is: 0 to 1 back, 1 to 2 through, 2 to 3 bringing it home.</summary>
        public ActionKind Punch;
        public double At;
        /// <summary>It has landed, or missed.</summary>
        public bool Spent;
        /// <summary>Ticks left in which he's seeing stars, and the way his head went.</summary>
        public int Rocked;
        /// <summary>Ticks since he began to lean out of the way, or 0.</summary>
        public int Lean;
        /// <summary>Which way he's pulling, along the line between them (toward the other is positive) and across it.</summary>
        public double Push, Turn;
        public int Thrown, Landed;
        /// <summary>The last request seen: a punch starts on a change.</summary>
        public ActionKind Asked;
        /// <summary>He was going down, and caught himself (a career's skill). Once a fight.</summary>
        public bool Caught;

        public void Write(BinaryWriter w)
        {
            w.Write(Man);
            w.Write((byte)Says);
            w.Write(Ready);
            w.Write(Balance);
            w.Write(Wind);
            w.Write(Grip);
            w.Write(Tuck);
            w.Write((byte)Punch);
            w.Write(At);
            w.Write(Spent);
            w.Write(Rocked);
            w.Write(Lean);
            w.Write(Push);
            w.Write(Turn);
            w.Write(Thrown);
            w.Write(Landed);
            w.Write((byte)Asked);
            w.Write(Caught);
        }

        public static Fighter Read(BinaryReader r) => new Fighter
        {
            Man = r.ReadInt32(), Says = (FightAnswer)r.ReadByte(), Ready = r.ReadBoolean(), Balance = r.ReadDouble(), Wind = r.ReadDouble(), Grip = r.ReadDouble(),
            Tuck = r.ReadDouble(), Punch = (ActionKind)r.ReadByte(), At = r.ReadDouble(), Spent = r.ReadBoolean(), Rocked = r.ReadInt32(), Lean = r.ReadInt32(),
            Push = r.ReadDouble(), Turn = r.ReadDouble(), Thrown = r.ReadInt32(), Landed = r.ReadInt32(), Asked = (ActionKind)r.ReadByte(),
            Caught = r.ReadBoolean(),
        };
    }

    /// <summary>The fight there is, or the last there was, and what might start the next one (<see cref="Match"/>, Match.Fight.cs).</summary>
    public sealed partial class FightState
    {
        public FightStage Stage { get; internal set; }
        public FightCause Cause { get; internal set; }
        /// <summary>Who it's over, if it's over somebody, or -1.</summary>
        public int Over { get; internal set; } = -1;
        /// <summary>Ticks in this stage.</summary>
        public int Ticks { get; internal set; }
        /// <summary>The man who asked, and the man he asked.</summary>
        public Fighter A = new Fighter { Man = -1 }, B = new Fighter { Man = -1 };
        /// <summary>He was told no and went anyway: that's an instigator.</summary>
        public bool Jumped { get; internal set; }
        /// <summary>It was asked for with the puck about to drop.</summary>
        public bool AtTheDraw { get; internal set; }
        /// <summary>Who won it (-1 nobody), and how it ended.</summary>
        public int Winner { get; internal set; } = -1;
        public FightEnd End { get; internal set; }

        /// <summary>A hit that wants answering: who did it, to whom, what it was, and the tick.</summary>
        public int GrudgeBy { get; internal set; } = -1;
        public int GrudgeOver { get; internal set; } = -1;
        public FightCause Grudge { get; internal set; }
        public int GrudgeTick { get; internal set; }
        /// <summary>The man who answers it whatever anybody says (a career's skill), or -1.</summary>
        public int Answers { get; internal set; } = -1;

        /// <summary>The man somebody last asked, for a word about it, and whether he said no.</summary>
        public int Refused { get; internal set; } = -1;
        public int RefusedBy { get; internal set; } = -1;
        public int RefusedTick { get; internal set; } = -100000;
        /// <summary>Which of the setup's old scores (by bit) have been brought up tonight.</summary>
        public int Raised { get; internal set; }

        /// <summary>There's one going on, or being asked about: nothing else happens until it's settled.</summary>
        public bool On => Stage != FightStage.None;
        /// <summary>Gloves are off.</summary>
        public bool Dropped => Stage >= FightStage.Squaring;

        public bool Has(int player) => On && player >= 0 && (A.Man == player || B.Man == player);
        public int Other(int player) => A.Man == player ? B.Man : A.Man;
        public Fighter Of(int player) => A.Man == player ? A : B;

        internal void Begin(int a, int b, FightCause cause, int over, bool draw)
        {
            Over = over;
            (Stage, Cause, Ticks, Jumped, AtTheDraw, Winner, End) = (FightStage.Asking, cause, 0, false, draw, -1, FightEnd.None);
            A = new Fighter { Man = a, Balance = 1, Wind = 1 };
            B = new Fighter { Man = b, Balance = 1, Wind = 1 };
        }

        internal void Go(FightStage stage) => (Stage, Ticks) = (stage, 0);

        internal void Forget() => (GrudgeBy, GrudgeOver, Grudge, Answers) = (-1, -1, FightCause.None, -1);

        internal void Write(BinaryWriter w)
        {
            w.Write((byte)Stage);
            w.Write((byte)Cause);
            w.Write(Over);
            w.Write(Ticks);
            A.Write(w);
            B.Write(w);
            w.Write(Jumped);
            w.Write(AtTheDraw);
            w.Write(Winner);
            w.Write((byte)End);
            w.Write(GrudgeBy);
            w.Write(GrudgeOver);
            w.Write((byte)Grudge);
            w.Write(GrudgeTick);
            w.Write(Answers);
            w.Write(Refused);
            w.Write(RefusedBy);
            w.Write(RefusedTick);
            w.Write(Raised);
        }

        internal void Read(BinaryReader r)
        {
            Stage = (FightStage)r.ReadByte();
            Cause = (FightCause)r.ReadByte();
            Over = r.ReadInt32();
            Ticks = r.ReadInt32();
            A = Fighter.Read(r);
            B = Fighter.Read(r);
            Jumped = r.ReadBoolean();
            AtTheDraw = r.ReadBoolean();
            Winner = r.ReadInt32();
            End = (FightEnd)r.ReadByte();
            GrudgeBy = r.ReadInt32();
            GrudgeOver = r.ReadInt32();
            Grudge = (FightCause)r.ReadByte();
            GrudgeTick = r.ReadInt32();
            Answers = r.ReadInt32();
            Refused = r.ReadInt32();
            RefusedBy = r.ReadInt32();
            RefusedTick = r.ReadInt32();
            Raised = r.ReadInt32();
        }
    }
}
