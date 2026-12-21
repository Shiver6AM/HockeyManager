using System;
using System.IO;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;

namespace HockeyGM.Match.Sim
{
    /// <summary>One dressed player: fixed facts from the setup, plus everything that changes during the game.</summary>
    public sealed class PlayerState
    {
        // ---- Fixed for the game ----
        public int Index { get; }
        public Side Side { get; }
        public PlayerSetup Setup { get; }
        public bool IsGoalie { get; }
        /// <summary>Body radius on the ice (metres).</summary>
        public double Radius { get; }
        /// <summary>Placeholder skating limits until the stage 3 skating model.</summary>
        public double MaxSpeed { get; }
        public double Acceleration { get; }

        // ---- Changes every tick ----
        public Vec2 Position;
        public Vec2 Velocity;
        /// <summary>Direction the body faces, radians.</summary>
        public double Facing;
        public bool OnIce;
        /// <summary>0..100; fatigue lowers speed.</summary>
        public double Energy;
        public SkaterIntent Intent;

        // ---- Game stats ----
        public int Goals, Assists, PlusMinus, ShotsOnGoal, Attempts, FaceoffsWon, FaceoffsLost;
        public int IceTicks;
        public int ShotsAgainst, GoalsAgainst;

        public PlayerState(int index, Side side, PlayerSetup setup, bool backToBack)
        {
            Index = index;
            Side = side;
            Setup = setup;
            IsGoalie = setup.Pos == "G";
            // Shoulder width plus pads, a little more for bigger bodies.
            Radius = 0.35 + Math.Max(0, setup.WeightLb - 180) * 0.0008;
            var skating = setup.Skater?.Skating ?? 60;
            MaxSpeed = 7.0 + skating / 100.0 * 3.0;
            Acceleration = 3.5 + skating / 100.0 * 2.5;
            Energy = backToBack ? 90 : 100;
        }

        public string Id => Setup.Id;

        /// <summary>Everything that changes, for snapshots. Fixed facts aren't written.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(Position.X);
            w.Write(Position.Y);
            w.Write(Velocity.X);
            w.Write(Velocity.Y);
            w.Write(Facing);
            w.Write(OnIce);
            w.Write(Energy);
            Intent.Write(w);
            w.Write(Goals);
            w.Write(Assists);
            w.Write(PlusMinus);
            w.Write(ShotsOnGoal);
            w.Write(Attempts);
            w.Write(FaceoffsWon);
            w.Write(FaceoffsLost);
            w.Write(IceTicks);
            w.Write(ShotsAgainst);
            w.Write(GoalsAgainst);
        }

        public void Read(BinaryReader r)
        {
            Position = new Vec2(r.ReadDouble(), r.ReadDouble());
            Velocity = new Vec2(r.ReadDouble(), r.ReadDouble());
            Facing = r.ReadDouble();
            OnIce = r.ReadBoolean();
            Energy = r.ReadDouble();
            Intent = SkaterIntent.Read(r);
            Goals = r.ReadInt32();
            Assists = r.ReadInt32();
            PlusMinus = r.ReadInt32();
            ShotsOnGoal = r.ReadInt32();
            Attempts = r.ReadInt32();
            FaceoffsWon = r.ReadInt32();
            FaceoffsLost = r.ReadInt32();
            IceTicks = r.ReadInt32();
            ShotsAgainst = r.ReadInt32();
            GoalsAgainst = r.ReadInt32();
        }
    }

    /// <summary>The puck: full 3D position and velocity, and who has it.</summary>
    public sealed class PuckState
    {
        public const double Radius = 1.5 * Rink.RinkGeometry.Inches;
        public const double Thickness = 1 * Rink.RinkGeometry.Inches;

        public Vec3 Position;
        public Vec3 Velocity;
        /// <summary>Index of the player carrying it, or -1 when it's loose.</summary>
        public int Carrier = -1;

        public void Write(BinaryWriter w)
        {
            w.Write(Position.X);
            w.Write(Position.Y);
            w.Write(Position.Z);
            w.Write(Velocity.X);
            w.Write(Velocity.Y);
            w.Write(Velocity.Z);
            w.Write(Carrier);
        }

        public void Read(BinaryReader r)
        {
            Position = new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
            Velocity = new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
            Carrier = r.ReadInt32();
        }
    }
}
