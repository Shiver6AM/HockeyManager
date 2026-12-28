using System;
using System.IO;
using HockeyGM.Match.Maths;

namespace HockeyGM.Match.Sim
{
    [Flags]
    public enum IntentButtons : ushort
    {
        None = 0,
        Shoot = 1 << 0,
        Pass = 1 << 1,
        /// <summary>He wants to come off: somebody goes on for him as soon as he's at the bench (only a man with skills, a pro career's, is asked).</summary>
        ComeOff = 1 << 2,
        /// <summary>Keeping the check on: a man he has against the boards with the puck is pinned there (<see cref="Match.CanPin"/>).</summary>
        Check = 1 << 3,
        PokeCheck = 1 << 4,
        Protect = 1 << 5,
        /// <summary>
        /// Somebody has him: a person, not the computer, which borrows <see cref="Direct"/> at the harder levels and is never given this.
        /// His ordinary pace is nearly his best (<see cref="Physics.Skating.DirectCruise"/>), and his hits go in when he throws them.
        /// </summary>
        Person = 1 << 6,
        CallForPuck = 1 << 7,
        /// <summary>Skate backward: the body faces away from the direction of travel.</summary>
        Backskate = 1 << 8,
        /// <summary>
        /// The skill stick (stage 8): with no action under way, <see cref="SkaterIntent.Aim"/> is where he
        /// wants the blade, in his own frame (x ahead, y toward his forehand side), in units of his reach.
        /// </summary>
        Stick = 1 << 9,
        /// <summary>
        /// A person is steering: he cuts hard toward the direction held and his body turns to it at once
        /// (<see cref="Physics.Skating"/>). His top speed is the same as anyone's. The AI uses it only at the harder levels.
        /// </summary>
        Direct = 1 << 10,
        /// <summary>
        /// Without the puck, the stick held out in one hand: longer, in the carrier's way, ready to poke or sweep.
        /// With no action under way <see cref="SkaterIntent.Aim"/> is where, as with <see cref="Stick"/>
        /// (<see cref="Physics.Grip"/>).
        /// </summary>
        Reach = 1 << 11,
        /// <summary>
        /// Taking a faceoff: go for the puck now. The way he's pushing (<see cref="SkaterIntent.Move"/>) is what he does with it
        /// (<see cref="DrawMove"/>).
        /// </summary>
        Draw = 1 << 12,
        /// <summary>
        /// Skating all out (stage 15.13): the only way to his top speed and his hardest strides. It costs him energy, so it's for a
        /// race, a breakaway or getting back. Otherwise he goes at <see cref="Physics.Skating.Cruise"/> of it.
        /// </summary>
        Hustle = 1 << 13,
        /// <summary>He means to hit the pass on its way to him first time, so his stick goes up now (stage 15.13). Only for the picture: it changes nothing in the match.</summary>
        Cocked = 1 << 14,
        /// <summary>
        /// With <see cref="Stick"/>, a toe drag (stage 15.17): wrists rolled over, the toe of the blade hooked round the far side of
        /// the puck, pulling it in. The blade comes in at <see cref="Physics.Stick.DragSpeed"/>, and it's no windup.
        /// </summary>
        Toe = 1 << 15,
    }

    /// <summary>
    /// What one skater is trying to do this tick. A person's controller and the AI both produce
    /// these, so the AI can never do anything a person can't. Stick axes are quantized to sbyte
    /// before they reach the sim, so a recorded game replays exactly.
    /// </summary>
    public readonly struct SkaterIntent : IEquatable<SkaterIntent>
    {
        /// <summary>Skating direction and effort in rink coordinates, each -127..127.</summary>
        public readonly sbyte MoveX;
        public readonly sbyte MoveY;
        /// <summary>
        /// Where the stick is aimed (passes, shots), rink coordinates, each -127..127. With
        /// <see cref="IntentButtons.Stick"/> and no action, the blade's spot in the skater's own frame.
        /// </summary>
        public readonly sbyte AimX;
        public readonly sbyte AimY;
        /// <summary>
        /// Height for shots and passes, 0..127: a shot's launch angle, a saucer pass's lift. The
        /// aim's length is a pass's power (shots always go at full speed).
        /// </summary>
        public readonly sbyte Loft;
        /// <summary>
        /// The action asked for. An action starts when this changes to it (a button press), so a
        /// source that wants the same action twice sends <see cref="ActionKind.None"/> in between.
        /// </summary>
        public readonly ActionKind Action;
        public readonly IntentButtons Buttons;

        public const int ByteSize = 8;

        public SkaterIntent(sbyte moveX, sbyte moveY, sbyte aimX, sbyte aimY, IntentButtons buttons, sbyte loft = 0, ActionKind action = ActionKind.None)
        {
            MoveX = moveX;
            MoveY = moveY;
            AimX = aimX;
            AimY = aimY;
            Buttons = buttons;
            Loft = loft < 0 ? (sbyte)0 : loft;
            Action = action;
        }

        public static readonly SkaterIntent Idle = default;

        /// <summary>An intent to skate along <paramref name="direction"/> at <paramref name="effort"/> (0..1).</summary>
        public static SkaterIntent Skate(Vec2 direction, double effort, IntentButtons buttons = IntentButtons.None)
        {
            var v = direction.Normalized() * Math.Max(0, Math.Min(1, effort));
            return new SkaterIntent(Quantize(v.X), Quantize(v.Y), 0, 0, buttons);
        }

        /// <summary>The same, skating another way.</summary>
        public SkaterIntent WithMove(Vec2 move) => new SkaterIntent(Quantize(move.X), Quantize(move.Y), AimX, AimY, Buttons, Loft, Action);

        public static sbyte Quantize(double v) => (sbyte)Math.Round(Math.Max(-1, Math.Min(1, v)) * 127);

        /// <summary>Skating direction times effort, length at most 1.</summary>
        public Vec2 Move => new Vec2(MoveX / 127.0, MoveY / 127.0).ClampLength(1);

        public Vec2 Aim => new Vec2(AimX / 127.0, AimY / 127.0).ClampLength(1);

        /// <summary>Loft as 0..1.</summary>
        public double LoftFraction => Loft / 127.0;

        /// <summary>The same with one more button down.</summary>
        public SkaterIntent With(IntentButtons more) => new SkaterIntent(MoveX, MoveY, AimX, AimY, Buttons | more, Loft, Action);

        /// <summary>This intent, calling something as well: which of them, or where on the rink.</summary>
        public SkaterIntent Calling(Call call, int which = 0, int of = 0) => new SkaterIntent(MoveX, MoveY, (sbyte)which, (sbyte)of, Buttons, (sbyte)call, ActionKind.Call);
        public SkaterIntent Calling(Call call, Vec2 at) => Calling(call, Quantize(at.X / Rink.RinkGeometry.HalfLength), Quantize(at.Y / Rink.RinkGeometry.HalfWidth));

        /// <summary>This intent with an action, aim and loft added (the move and buttons kept).</summary>
        public SkaterIntent WithAction(ActionKind action, Vec2 aim, double loft = 0) =>
            new SkaterIntent(MoveX, MoveY, Quantize(aim.ClampLength(1).X), Quantize(aim.ClampLength(1).Y), Buttons, Quantize(loft), action);

        public bool Has(IntentButtons b) => (Buttons & b) != 0;

        public void Write(BinaryWriter w)
        {
            w.Write(MoveX);
            w.Write(MoveY);
            w.Write(AimX);
            w.Write(AimY);
            w.Write(Loft);
            w.Write((byte)Action);
            w.Write((ushort)Buttons);
        }

        public static SkaterIntent Read(BinaryReader r)
        {
            var mx = r.ReadSByte();
            var my = r.ReadSByte();
            var ax = r.ReadSByte();
            var ay = r.ReadSByte();
            var loft = r.ReadSByte();
            var action = (ActionKind)r.ReadByte();
            return new SkaterIntent(mx, my, ax, ay, (IntentButtons)r.ReadUInt16(), loft, action);
        }

        public bool Equals(SkaterIntent o) => MoveX == o.MoveX && MoveY == o.MoveY && AimX == o.AimX && AimY == o.AimY && Loft == o.Loft && Action == o.Action && Buttons == o.Buttons;
        public override bool Equals(object? obj) => obj is SkaterIntent i && Equals(i);
        public override int GetHashCode() => (MoveX << 24) ^ (MoveY << 16) ^ (AimX << 8) ^ AimY ^ ((int)Buttons << 4) ^ (Loft << 12) ^ ((int)Action << 20);
    }
}
