using System;
using HockeyGM.Match.Maths;

namespace HockeyGM.Match.Rink
{
    /// <summary>
    /// An NHL rink in metres. Origin at centre ice; x runs the length (the home team attacks +x in
    /// periods 1, 3 and 5), y runs across (the benches are at +y), z is up from the ice. In Unity,
    /// core (x, y, z) is drawn at (x, z, y).
    /// </summary>
    public static class RinkGeometry
    {
        public const double Feet = 0.3048;
        public const double Inches = 0.0254;

        public const double Length = 200 * Feet;
        public const double Width = 85 * Feet;
        public const double HalfLength = Length / 2;
        public const double HalfWidth = Width / 2;
        public const double CornerRadius = 28 * Feet;

        /// <summary>Goal lines are 11 ft from the end boards.</summary>
        public const double GoalLineX = 89 * Feet;
        /// <summary>Centre of each blue line (75 ft from the end boards; 1 ft wide).</summary>
        public const double BlueLineX = 25 * Feet;
        public const double LineWidth = 1 * Feet;
        public const double GoalLineWidth = 2 * Inches;

        public const double BoardHeight = 42 * Inches;
        /// <summary>Top of the glass along the sides and at the ends.</summary>
        public const double SideGlassTop = BoardHeight + 5 * Feet;
        public const double EndGlassTop = BoardHeight + 8 * Feet;

        public const double FaceoffCircleRadius = 15 * Feet;
        public const double FaceoffDotRadius = 1 * Feet;
        public static readonly Vec2 CentreDot = Vec2.Zero;

        /// <summary>The nine faceoff spots: centre, four in the neutral zone, four in the end zones.</summary>
        public static readonly Vec2[] FaceoffDots =
        {
            Vec2.Zero,
            new Vec2(-20 * Feet, -22 * Feet), new Vec2(-20 * Feet, 22 * Feet),
            new Vec2(20 * Feet, -22 * Feet), new Vec2(20 * Feet, 22 * Feet),
            new Vec2(-69 * Feet, -22 * Feet), new Vec2(-69 * Feet, 22 * Feet),
            new Vec2(69 * Feet, -22 * Feet), new Vec2(69 * Feet, 22 * Feet),
        };

        /// <summary>The crease: 8 ft wide, closed by an arc of radius 6 ft from the centre of the goal line.</summary>
        public const double CreaseRadius = 6 * Feet;
        public const double CreaseHalfWidth = 4 * Feet;

        /// <summary>Benches along the +y boards, penalty boxes along the -y boards (x ranges, metres).</summary>
        public static readonly (double From, double To) HomeBench = (-42 * Feet, -12 * Feet);
        public static readonly (double From, double To) AwayBench = (12 * Feet, 42 * Feet);
        public static readonly (double From, double To) HomePenaltyBox = (-20 * Feet, -6 * Feet);
        public static readonly (double From, double To) AwayPenaltyBox = (6 * Feet, 20 * Feet);

        /// <summary>
        /// Signed distance from a point to the boards: negative inside the rink, 0 on the boards,
        /// positive outside. The rink is a rectangle with rounded corners.
        /// </summary>
        public static double BoardDistance(Vec2 p)
        {
            var qx = Math.Abs(p.X) - (HalfLength - CornerRadius);
            var qy = Math.Abs(p.Y) - (HalfWidth - CornerRadius);
            var outside = new Vec2(Math.Max(qx, 0), Math.Max(qy, 0)).Length;
            return outside + Math.Min(Math.Max(qx, qy), 0) - CornerRadius;
        }

        /// <summary>The unit vector pointing from the nearest boards into the rink.</summary>
        public static Vec2 InwardNormal(Vec2 p)
        {
            var sx = p.X < 0 ? -1.0 : 1.0;
            var sy = p.Y < 0 ? -1.0 : 1.0;
            var qx = Math.Abs(p.X) - (HalfLength - CornerRadius);
            var qy = Math.Abs(p.Y) - (HalfWidth - CornerRadius);
            if (qx > 0 && qy > 0) return new Vec2(-qx * sx, -qy * sy).Normalized();
            return qx > qy ? new Vec2(-sx, 0) : new Vec2(0, -sy);
        }

        /// <summary>Is a circle of this radius wholly on the ice?</summary>
        public static bool Contains(Vec2 p, double radius = 0) => BoardDistance(p) <= -radius;

        /// <summary>Move a circle back onto the ice if it pokes through the boards.</summary>
        public static Vec2 ClampInside(Vec2 p, double radius)
        {
            var d = BoardDistance(p);
            return d > -radius ? p + InwardNormal(p) * (d + radius) : p;
        }

        /// <summary>Which zone a point is in, for the team attacking toward +x (or -x if <paramref name="attackSign"/> is -1).</summary>
        public static Zone ZoneOf(double x, int attackSign)
        {
            var ax = x * attackSign;
            if (ax > BlueLineX + LineWidth / 2) return Zone.Offensive;
            if (ax < -BlueLineX - LineWidth / 2) return Zone.Defensive;
            return Zone.Neutral;
        }

        /// <summary>The net at the +x end (sign 1) or the -x end (sign -1).</summary>
        public static NetGeometry Net(int sign) => sign > 0 ? NetGeometry.PlusX : NetGeometry.MinusX;
    }

    public enum Zone : byte
    {
        Defensive,
        Neutral,
        Offensive,
    }
}
