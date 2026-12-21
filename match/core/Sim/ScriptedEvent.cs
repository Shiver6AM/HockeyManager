using System.IO;

namespace HockeyGM.Match.Sim
{
    public enum ScriptedEventKind : byte
    {
        /// <summary>A shot on goal, saved.</summary>
        Shot = 1,
        /// <summary>A shot attempt that missed the net.</summary>
        Miss = 2,
        Goal = 3,
    }

    /// <summary>
    /// Stand-in for gameplay until puck physics and decisions exist (build plan stages 3 and 6):
    /// a scripted source says "this skater shot / scored", and the core does the bookkeeping as
    /// it will for real plays. Scripted events are inputs, so recordings replay them exactly.
    /// </summary>
    public readonly struct ScriptedEvent
    {
        public readonly ScriptedEventKind Kind;
        public readonly Side Side;
        /// <summary>Player indices (see <see cref="Match.Players"/>); -1 for no assist.</summary>
        public readonly short Shooter;
        public readonly short Assist1;
        public readonly short Assist2;

        public const int ByteSize = 8;

        public ScriptedEvent(ScriptedEventKind kind, Side side, short shooter, short assist1 = -1, short assist2 = -1)
        {
            Kind = kind;
            Side = side;
            Shooter = shooter;
            Assist1 = assist1;
            Assist2 = assist2;
        }

        public void Write(BinaryWriter w)
        {
            w.Write((byte)Kind);
            w.Write((byte)Side);
            w.Write(Shooter);
            w.Write(Assist1);
            w.Write(Assist2);
        }

        public static ScriptedEvent Read(BinaryReader r) =>
            new ScriptedEvent((ScriptedEventKind)r.ReadByte(), (Side)r.ReadByte(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
    }
}
