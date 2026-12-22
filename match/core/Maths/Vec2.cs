using System;

namespace HockeyGM.Match.Maths
{
    /// <summary>A point or direction on the ice plane, in metres (x along the rink, y across).</summary>
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public readonly double X;
        public readonly double Y;

        public Vec2(double x, double y)
        {
            X = x;
            Y = y;
        }

        public static readonly Vec2 Zero = new Vec2(0, 0);

        public double Length => Math.Sqrt(X * X + Y * Y);
        public double LengthSquared => X * X + Y * Y;

        public Vec2 Normalized()
        {
            var l = Length;
            return l > 1e-12 ? new Vec2(X / l, Y / l) : Zero;
        }

        /// <summary>This vector, shortened to at most <paramref name="max"/>.</summary>
        public Vec2 ClampLength(double max)
        {
            var l = Length;
            return l > max && l > 0 ? this * (max / l) : this;
        }

        public static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
        public static double Distance(Vec2 a, Vec2 b) => (a - b).Length;
        public static Vec2 FromAngle(double radians) => new Vec2(DetMath.Cos(radians), DetMath.Sin(radians));
        public double Angle => DetMath.Atan2(Y, X);

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);
        public static Vec2 operator *(Vec2 a, double k) => new Vec2(a.X * k, a.Y * k);
        public static Vec2 operator *(double k, Vec2 a) => new Vec2(a.X * k, a.Y * k);
        public static Vec2 operator /(Vec2 a, double k) => new Vec2(a.X / k, a.Y / k);

        public bool Equals(Vec2 other) => X.Equals(other.X) && Y.Equals(other.Y);
        public override bool Equals(object? obj) => obj is Vec2 v && Equals(v);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();
        public override string ToString() => $"({X:0.###}, {Y:0.###})";
    }
}
