using System;
using HockeyGM.Match.Maths;

namespace HockeyGM.Match.Rink
{
    /// <summary>
    /// A goal frame on its goal line: 6 ft between the posts, 4 ft high, 40 in deep at the base.
    /// The mouth faces centre ice. Posts and crossbar are cylinders of 2⅜ in diameter.
    /// </summary>
    public sealed class NetGeometry
    {
        public const double MouthWidth = 6 * RinkGeometry.Feet;
        public const double Height = 4 * RinkGeometry.Feet;
        public const double Depth = 40 * RinkGeometry.Inches;
        public const double PostRadius = 2.375 * RinkGeometry.Inches / 2;

        public static readonly NetGeometry PlusX = new NetGeometry(1);
        public static readonly NetGeometry MinusX = new NetGeometry(-1);

        /// <summary>+1 for the net at the +x end, -1 at the -x end.</summary>
        public int Sign { get; }

        /// <summary>Centre of the goal line between the posts, on the ice.</summary>
        public Vec2 GoalCentre => new Vec2(Sign * RinkGeometry.GoalLineX, 0);

        /// <summary>Unit vector from the goal mouth toward centre ice.</summary>
        public Vec2 Facing => new Vec2(-Sign, 0);

        /// <summary>Centres of the two posts (on the goal line, inner edges 6 ft apart).</summary>
        public Vec2 LeftPost => new Vec2(Sign * RinkGeometry.GoalLineX, MouthWidth / 2 + PostRadius);
        public Vec2 RightPost => new Vec2(Sign * RinkGeometry.GoalLineX, -(MouthWidth / 2 + PostRadius));

        private NetGeometry(int sign)
        {
            Sign = sign;
        }

        /// <summary>Is a point inside the goal (past the goal line, between the posts, under the crossbar, within the frame)?</summary>
        public bool Contains(Vec3 p)
        {
            var behind = (p.X - Sign * RinkGeometry.GoalLineX) * Sign;
            return behind > 0 && behind < Depth && Math.Abs(p.Y) < MouthWidth / 2 && p.Z >= 0 && p.Z < Height;
        }

        /// <summary>Is a point on the ice inside this end's crease?</summary>
        public bool InCrease(Vec2 p)
        {
            var outFront = (Sign * RinkGeometry.GoalLineX - p.X) * Sign;
            return outFront >= 0 && Math.Abs(p.Y) <= RinkGeometry.CreaseHalfWidth && Vec2.Distance(p, GoalCentre) <= RinkGeometry.CreaseRadius;
        }
    }
}
