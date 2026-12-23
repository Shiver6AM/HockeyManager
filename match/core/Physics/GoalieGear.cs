using System;
using System.IO;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Physics
{
    /// <summary>How a goalie is set (docs/hockey-motion-notes.md, "The goalie").</summary>
    public enum GoalieStance : byte
    {
        Stand,
        /// <summary>Both knees down, the pads flat along the ice.</summary>
        Butterfly,
        /// <summary>Reverse vertical-horizontal: the pad by the post flat along the ice with the skate on the post, the other leg up on its edge to push from.</summary>
        Rvh,
        /// <summary>Vertical-horizontal: the leg by the post upright against it, the other pad along the ice. For a shooter at a dead angle with time.</summary>
        Vh,
    }

    /// <summary>What his edges are doing.</summary>
    public enum GoalieMove : byte
    {
        Set,
        /// <summary>Short side steps, square to the puck all the way.</summary>
        Shuffle,
        /// <summary>A T-push: one skate turned the way he's going, the other driving.</summary>
        Push,
        /// <summary>Along the ice on his pads, pushed off the back leg's inside edge.</summary>
        Slide,
        /// <summary>Getting back up: one leg, then the other.</summary>
        Recover,
    }

    /// <summary>How he has the puck.</summary>
    public enum HoldKind : byte
    {
        None,
        /// <summary>On his stick, to play.</summary>
        Stick,
        Glove,
        /// <summary>Swallowed: chest and arms closed round it.</summary>
        Body,
        /// <summary>Under his glove on the ice.</summary>
        Cover,
    }

    /// <summary>A piece of his gear, for how the puck comes off it.</summary>
    public enum GearPart : byte
    {
        None,
        Pad,
        Blocker,
        Glove,
        Body,
        Mask,
        Arm,
        Stick,
    }

    /// <summary>
    /// One flat piece of gear standing on edge: its middle, which way its face looks, and half its size. The face is a
    /// little round (<see cref="Crown"/>), so where the puck lands on it changes where it goes.
    /// </summary>
    public readonly struct GearPlate
    {
        public readonly int Player;
        public readonly GearPart Part;
        public readonly Vec3 Centre;
        public readonly Vec2 Front;
        public readonly double Across, Through, Up;
        public readonly Vec2 Velocity;
        /// <summary>Share of the speed into it that comes back out, and of the speed along it that's kept.</summary>
        public readonly double Restitution, Slide;
        /// <summary>How far the face has turned by its edge (radians).</summary>
        public readonly double Crown;

        public GearPlate(int player, GearPart part, Vec3 centre, Vec2 front, double across, double through, double up, Vec2 velocity, double restitution, double slide, double crown)
        {
            Player = player;
            Part = part;
            Centre = centre;
            Front = front;
            Across = across;
            Through = through;
            Up = up;
            Velocity = velocity;
            Restitution = restitution;
            Slide = slide;
            Crown = crown;
        }
    }

    /// <summary>
    /// A goalie's body between one tick and the next. Places are in his own space: x the way he faces, y to his left
    /// (his glove side), z up.
    /// </summary>
    public struct GoalieBody
    {
        public GoalieStance Stance;
        /// <summary>At a post: +1 with the post on his left, -1 on his right.</summary>
        public int Side;
        /// <summary>How far into the stance he is, 0 (standing) to 1.</summary>
        public double Down;
        public int StanceTicks;
        public GoalieMove Move;
        /// <summary>Ticks until he's back on his feet, and until he can push again.</summary>
        public int Recover, PushWait;
        public Vec3 Glove, Blocker;
        /// <summary>How far past its place a pad is kicked, toward his left (+) or right (-).</summary>
        public double Kick;
        /// <summary>Ticks into reaching for a loose puck to cover it.</summary>
        public int Cover;
        public HoldKind Hold;
        /// <summary>
        /// Ticks until he has gathered himself after reaching or throwing himself at one: the leg is still out there, and he
        /// can't push or get up. This is where second chances come from.
        /// </summary>
        public int Sprawl;
        /// <summary>Throwing his body across at a shot this tick: how fast, to his left (+) or right (-).</summary>
        public double Lunge;
        /// <summary>A push he has started: where to, and the ticks he's committed to it. The puck can go the other way meanwhile.</summary>
        public Vec2 PushTo;
        public int Committed;
        /// <summary>He has made up his mind about the shot this man is winding up for: -1 not yet, 0 he waits for it, 1 he's going down.</summary>
        public int Guess;

        public void Reset()
        {
            this = default;
            Guess = -1;
            (Glove, Blocker) = GoalieGear.Hands(GoalieStance.Stand, 0);
        }

        public void Write(BinaryWriter w)
        {
            w.Write((byte)Stance);
            w.Write((sbyte)Side);
            w.Write(Down);
            w.Write(StanceTicks);
            w.Write((byte)Move);
            w.Write(Recover);
            w.Write(PushWait);
            foreach (var v in new[] { Glove, Blocker })
            {
                w.Write(v.X);
                w.Write(v.Y);
                w.Write(v.Z);
            }
            w.Write(Kick);
            w.Write(Cover);
            w.Write((byte)Hold);
            w.Write(Sprawl);
            w.Write(Lunge);
            w.Write(PushTo.X);
            w.Write(PushTo.Y);
            w.Write(Committed);
            w.Write(Guess);
        }

        public static GoalieBody Read(BinaryReader r) => new GoalieBody
        {
            Stance = (GoalieStance)r.ReadByte(),
            Side = r.ReadSByte(),
            Down = r.ReadDouble(),
            StanceTicks = r.ReadInt32(),
            Move = (GoalieMove)r.ReadByte(),
            Recover = r.ReadInt32(),
            PushWait = r.ReadInt32(),
            Glove = new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble()),
            Blocker = new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble()),
            Kick = r.ReadDouble(),
            Cover = r.ReadInt32(),
            Hold = (HoldKind)r.ReadByte(),
            Sprawl = r.ReadInt32(),
            Lunge = r.ReadDouble(),
            PushTo = new Vec2(r.ReadDouble(), r.ReadDouble()),
            Committed = r.ReadInt32(),
            Guess = r.ReadInt32(),
        };
    }

    /// <summary>
    /// Where each piece of a goalie's gear is, as the puck meets it. Pads and the blocker are stiff foam and send it back
    /// lively; the chest and arms are soft and drop it at his feet; the glove's pocket kills it. Unity draws him from the
    /// same numbers, so what the puck hits is what you see.
    /// </summary>
    public static class GoalieGear
    {
        /// <summary>A pad's half length and half width (it lies on its inner edge in the butterfly: 28 cm off the ice).</summary>
        public const double PadLong = 0.42, PadWide = 0.14, PadThick = 0.05;
        /// <summary>How far from the middle a pad's own middle is, on the ice.</summary>
        public const double PadOut = 0.48;
        /// <summary>At a post he's turned this far toward the corner (radians); the pad on the ice stays along the goal line.</summary>
        public const double RvhTurn = 0.42, VhTurn = 0.75;
        /// <summary>His middle at a post: in from the post and out from the goal line.</summary>
        public const double PostIn = 0.42, PostOut = 0.24;
        public const int MaxPlates = 10;

        /// <summary>Where his hands rest in a stance.</summary>
        public static (Vec3 Glove, Vec3 Blocker) Hands(GoalieStance stance, int side)
        {
            switch (stance)
            {
                case GoalieStance.Butterfly: return (new Vec3(0.34, 0.53, 0.46), new Vec3(0.34, -0.48, 0.46));
                case GoalieStance.Rvh:
                    return side > 0 ? (new Vec3(0.16, 0.40, 0.78), new Vec3(0.40, -0.22, 0.38)) : (new Vec3(0.40, 0.24, 0.46), new Vec3(0.16, -0.40, 0.74));
                case GoalieStance.Vh:
                    return side > 0 ? (new Vec3(0.26, 0.38, 0.84), new Vec3(0.36, -0.30, 0.46)) : (new Vec3(0.36, 0.32, 0.54), new Vec3(0.26, -0.38, 0.78));
                default: return (new Vec3(0.36, 0.46, 0.80), new Vec3(0.36, -0.42, 0.64));
            }
        }

        /// <summary>From his own space to the rink.</summary>
        public static Vec3 Out(PlayerState g, Vec3 at)
        {
            var f = Vec2.FromAngle(g.Facing);
            return new Vec3(g.Position + f * at.X + new Vec2(-f.Y, f.X) * at.Y, at.Z);
        }

        /// <summary>From the rink to his own space.</summary>
        public static Vec3 In(PlayerState g, Vec3 at)
        {
            var f = Vec2.FromAngle(g.Facing);
            var d = at.XY - g.Position;
            return new Vec3(Vec2.Dot(d, f), Vec2.Dot(d, new Vec2(-f.Y, f.X)), at.Z);
        }

        /// <summary>How far his pads turn out toward the corners when he's down: the better his rebound control, the more.</summary>
        public static double Flare(PlayerState g) => 0.06 + 0.30 * ActionSpec.Scale(g.Setup.Goalie?.Rebounds ?? 60);

        /// <summary>His gear as it stands now; returns how many plates.</summary>
        public static int Plates(PlayerState g, GearPlate[] into, int from)
        {
            var k = g.Keeper;
            var n = from;
            var f = Vec2.FromAngle(g.Facing);
            var t = k.Down;
            double Mix(double a, double b) => a + (b - a) * t;
            void Add(GearPart part, Vec3 at, double turn, double across, double through, double up, double bounce, double slide, double crown) =>
                into[n++] = new GearPlate(g.Index, part, Out(g, at), turn == 0 ? f : Vec2.FromAngle(g.Facing + turn), across, through, up, g.Velocity, bounce, slide, crown);

            // Good hands and legs give with the puck a little.
            var soft = 1 - 0.25 * ActionSpec.Scale(g.Setup.Goalie?.Rebounds ?? 60);
            for (var s = 1; s >= -1; s -= 2)
            {
                // Standing: upright, a little apart. Then where the stance puts it.
                var at = new Vec3(0.17, s * 0.20, 0.42);
                double turn = s * 0.10, across = PadWide, up = PadLong;
                var post = s == k.Side;
                if (k.Stance == GoalieStance.Butterfly || (k.Stance == GoalieStance.Rvh && post) || (k.Stance == GoalieStance.Vh && !post))
                {
                    var kick = s * k.Kick > 0 ? Math.Abs(k.Kick) : 0;
                    var flat = k.Stance == GoalieStance.Butterfly ? new Vec3(0.12, s * (PadOut + kick), PadWide)
                        : k.Stance == GoalieStance.Rvh ? new Vec3(0.12, s * 0.03, PadWide) : new Vec3(0.12, s * 0.20, PadWide);
                    var way = k.Stance == GoalieStance.Butterfly ? s * Flare(g) : k.Stance == GoalieStance.Rvh ? -k.Side * RvhTurn : -k.Side * VhTurn;
                    at = new Vec3(Mix(at.X, flat.X), Mix(at.Y, flat.Y), Mix(at.Z, flat.Z));
                    (turn, across, up) = (Mix(turn, way), Mix(across, PadLong), Mix(up, PadWide));
                }
                else if (k.Stance == GoalieStance.Rvh) (at, turn, up) = (new Vec3(Mix(at.X, 0.20), Mix(at.Y, s * 0.44), Mix(at.Z, 0.34)), Mix(turn, s * 0.3), Mix(up, 0.34));
                else if (k.Stance == GoalieStance.Vh) at = new Vec3(at.X, Mix(at.Y, s * 0.28), at.Z);
                Add(GearPart.Pad, at, turn, across, PadThick, up, 0.46 * soft, 0.85, 0.10);
            }

            var lean = (k.Stance == GoalieStance.Rvh || k.Stance == GoalieStance.Vh ? k.Side * 0.12 : 0) * t;
            var low = k.Stance == GoalieStance.Vh ? 0.6 : 1;
            Add(GearPart.Body, new Vec3(0.12, lean, Mix(0.92, 0.92 - 0.24 * low)), 0, 0.29, 0.15, 0.42, 0.10, 0.35, 0.35);
            Add(GearPart.Mask, new Vec3(0.18, lean, Mix(1.50, 1.50 - 0.24 * low)), 0, 0.12, 0.13, 0.15, 0.40, 0.8, 0.7);
            Add(GearPart.Glove, k.Glove, 0, 0.15, 0.06, 0.15, 0.14, 0.3, 0.3);
            Add(GearPart.Blocker, k.Blocker, -0.12, 0.10, 0.04, 0.19, 0.52 * soft, 0.85, 0.12);
            foreach (var hand in new[] { k.Glove, k.Blocker })
            {
                var s = hand.Y >= lean ? 1 : -1;
                Add(GearPart.Arm, new Vec3(hand.X * 0.6, (hand.Y + lean + s * 0.24) / 2, (hand.Z + Mix(1.25, 1.25 - 0.24 * low)) / 2), 0, Math.Max(0.06, Math.Abs(hand.Y - lean) / 2 - 0.12), 0.07, 0.09, 0.18, 0.5, 0.2);
            }
            // Down, his knees and thighs close the gap between the pads, and a puck there dies under him.
            if (k.Down > 0.5 && k.Stance == GoalieStance.Butterfly) Add(GearPart.Pad, new Vec3(0.15, 0, 0.15), 0, 0.17, PadThick, 0.15, 0.11, 0.35, 0.2);
            // The stick's blade, flat on the ice between his feet.
            var blade = In(g, new Vec3(g.Blade, 0));
            Add(GearPart.Stick, new Vec3(Math.Max(0.3, Math.Min(0.6, blade.X)), Math.Max(-0.3, Math.Min(0.3, blade.Y)), 0.045), 0, 0.17, 0.02, 0.05, 0.22, 0.7, 0.1);
            return n;
        }

        /// <summary>How far a place (across his front, up) is from anything he covers just by being set: 0 is right at him.</summary>
        public static double Gap(PlayerState g, double y, double z)
        {
            var k = g.Keeper;
            var post = k.Stance == GoalieStance.Rvh || k.Stance == GoalieStance.Vh;
            var drop = k.Stance == GoalieStance.Stand ? 0 : k.Down * 0.24;
            var a = Math.Abs(y);
            double Off(double dy, double dz) => Math.Sqrt(Math.Max(0, dy) * Math.Max(0, dy) + Math.Max(0, dz) * Math.Max(0, dz));
            var gap = Off(a - 0.27, Math.Max(z - (1.30 - drop), 0.25 - z));
            // The pads close along the ice once he drops, all but the five-hole; at a post he's shut on that side only.
            var wide = post && y * k.Side < 0 ? 0.40 : post ? 0.55 : 0.80;
            var hole = a < 0.07 && z < 0.22 ? 0.10 : 0;
            gap = Math.Min(gap, Math.Max(hole, Off(a - wide, z - 0.28)));
            foreach (var h in new[] { k.Glove, k.Blocker }) gap = Math.Min(gap, Math.Max(0, Math.Sqrt((y - h.Y) * (y - h.Y) + (z - h.Z) * (z - h.Z)) - 0.17));
            return gap;
        }
    }
}
