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
        Deke = 1 << 2,
        Check = 1 << 3,
        PokeCheck = 1 << 4,
        Protect = 1 << 5,
        SwitchPlayer = 1 << 6,
        CallForPuck = 1 << 7,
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
        /// <summary>Where the stick is aimed (passes, shots), rink coordinates, each -127..127.</summary>
        public readonly sbyte AimX;
        public readonly sbyte AimY;
        public readonly IntentButtons Buttons;

        public const int ByteSize = 6;

        public SkaterIntent(sbyte moveX, sbyte moveY, sbyte aimX, sbyte aimY, IntentButtons buttons)
        {
            MoveX = moveX;
            MoveY = moveY;
            AimX = aimX;
            AimY = aimY;
            Buttons = buttons;
        }

        public static readonly SkaterIntent Idle = default;

        /// <summary>An intent to skate along <paramref name="direction"/> at <paramref name="effort"/> (0..1).</summary>
        public static SkaterIntent Skate(Vec2 direction, double effort, IntentButtons buttons = IntentButtons.None)
        {
            var v = direction.Normalized() * Math.Max(0, Math.Min(1, effort));
            return new SkaterIntent(Quantize(v.X), Quantize(v.Y), 0, 0, buttons);
        }

        public static sbyte Quantize(double v) => (sbyte)Math.Round(Math.Max(-1, Math.Min(1, v)) * 127);

        /// <summary>Skating direction times effort, length at most 1.</summary>
        public Vec2 Move => new Vec2(MoveX / 127.0, MoveY / 127.0).ClampLength(1);

        public Vec2 Aim => new Vec2(AimX / 127.0, AimY / 127.0).ClampLength(1);

        public void Write(BinaryWriter w)
        {
            w.Write(MoveX);
            w.Write(MoveY);
            w.Write(AimX);
            w.Write(AimY);
            w.Write((ushort)Buttons);
        }

        public static SkaterIntent Read(BinaryReader r) =>
            new SkaterIntent(r.ReadSByte(), r.ReadSByte(), r.ReadSByte(), r.ReadSByte(), (IntentButtons)r.ReadUInt16());

        public bool Equals(SkaterIntent o) => MoveX == o.MoveX && MoveY == o.MoveY && AimX == o.AimX && AimY == o.AimY && Buttons == o.Buttons;
        public override bool Equals(object? obj) => obj is SkaterIntent i && Equals(i);
        public override int GetHashCode() => (MoveX << 24) ^ (MoveY << 16) ^ (AimX << 8) ^ AimY ^ ((int)Buttons << 4);
    }
}
