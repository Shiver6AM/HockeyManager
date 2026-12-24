using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Physics
{
    /// <summary>
    /// Where a man's stick, legs and arms are, near enough for them to meet somebody else's (stage 15.25). A stick is a line from
    /// his hands, at his belt, down to the blade; a leg is a post from the ice to the knee; an arm is an elbow held out from his
    /// side. The viewer poses him from the same things.
    /// </summary>
    public static class Limbs
    {
        /// <summary>How high his top hand is, how high the middle of a blade, and how high a shin and a body go, metres.</summary>
        public const double HandHigh = 0.95, BladeHigh = 0.03, KneeHigh = 0.55, ShoulderHigh = 1.45;
        /// <summary>How wide a leg in a sock and shin pad is, and a body at the hips, as radii.</summary>
        public const double Leg = 0.11, Trunk = 0.21;
        /// <summary>Half the width of his stance.</summary>
        public const double Stance = 0.17;
        /// <summary>How far past his body his elbows reach: arms meet before bodies do.</summary>
        public const double Elbows = 0.13;
        /// <summary>Two blades touch this near each other, middle to middle; two shafts at this difference in height where they cross.</summary>
        public const double Blades = 0.16, Shafts = 0.045;

        /// <summary>Over the ice, where the hand at the top of his stick is: in front of the hip on the other side from the blade, or out after it in one hand.</summary>
        public static Vec2 Hand(PlayerState p, Vec2 position, Vec2 blade)
        {
            var f = Vec2.FromAngle(p.Facing);
            var two = f * 0.30 + new Vec2(-f.Y, f.X) * (-0.12 * p.Hand);
            if (p.HandOff == 0) return position + two;
            var free = p.HandOff / (double)Grip.HandTicks;
            return position + two * (1 - free) + (blade - position).ClampLength(0.45) * free;
        }

        /// <summary>One of his skates: 0 the left, 1 the right.</summary>
        public static Vec2 Skate(PlayerState p, int k)
        {
            var f = Vec2.FromAngle(p.Facing);
            return p.Position + new Vec2(-f.Y, f.X) * (k == 0 ? Stance : -Stance);
        }

        /// <summary>How well he holds his stick against a knock, about 0.3 to 1.3: strength, and whether both hands are on it.</summary>
        public static double Firm(PlayerState p) => (0.55 + 0.75 * BodyContact.Strength(p)) * (1 - 0.45 * p.HandOff / Grip.HandTicks);

        /// <summary>A stick at one moment.</summary>
        public readonly struct Shaft
        {
            public readonly Vec2 Hand, Blade;
            public Shaft(Vec2 hand, Vec2 blade) => (Hand, Blade) = (hand, blade);
            public Vec2 At(double t) => Hand + (Blade - Hand) * t;
            public static double High(double t) => HandHigh + (BladeHigh - HandHigh) * t;
        }

        /// <summary>
        /// Where two sticks cross, seen from above: how far down each, and how much higher the first is there. False if they don't.
        /// </summary>
        public static bool Cross(in Shaft a, in Shaft b, out double ta, out double tb, out double over)
        {
            (ta, tb, over) = (0, 0, 0);
            var (r, s, q) = (a.Blade - a.Hand, b.Blade - b.Hand, b.Hand - a.Hand);
            var det = r.X * s.Y - r.Y * s.X;
            if (Math.Abs(det) < 1e-6) return false;
            ta = (q.X * s.Y - q.Y * s.X) / det;
            tb = (q.X * r.Y - q.Y * r.X) / det;
            if (ta < 0 || ta > 1 || tb < 0 || tb > 1) return false;
            over = Shaft.High(ta) - Shaft.High(tb);
            return true;
        }

        /// <summary>
        /// The way along the ice two crossed sticks press on each other: square to both of them. Zero if one lies along the other.
        /// </summary>
        public static Vec2 Press(in Shaft a, in Shaft b)
        {
            var (r, s) = (a.Blade - a.Hand, b.Blade - b.Hand);
            const double Drop = BladeHigh - HandHigh;
            var n = new Vec2(r.Y * Drop - Drop * s.Y, Drop * s.X - r.X * Drop);
            return n.Length < 1e-6 ? Vec2.Zero : n.Normalized();
        }

        /// <summary>Is a stick against a post of this radius standing at <paramref name="post"/>, between these heights? How far down it, which way out, and how deep.</summary>
        public static bool Against(in Shaft s, Vec2 post, double radius, double low, double high, out double t, out Vec2 way, out double deep)
        {
            var d = s.Blade - s.Hand;
            var len2 = d.LengthSquared;
            t = len2 < 1e-9 ? 1 : Vec2.Dot(post - s.Hand, d) / len2;
            // Only the part of it at that height can touch.
            var (first, last) = ((HandHigh - high) / (HandHigh - BladeHigh), (HandHigh - low) / (HandHigh - BladeHigh));
            t = Math.Max(Math.Max(0, first), Math.Min(Math.Min(1, last), t));
            var off = s.At(t) - post;
            var far = off.Length;
            deep = radius - far;
            way = far > 1e-6 ? off / far : new Vec2(-d.Y, d.X).Normalized();
            return deep > 0;
        }

        /// <summary>The middle of the blade is where a stick is measured to; its toe is this much further.</summary>
        private const double PastBlade = 1.1;

        /// <summary>Has a stick gone through a post since a tick ago? How far down it, the way back, and how far back it has to go.</summary>
        public static bool Through(in Shaft was, Vec2 postWas, in Shaft now, Vec2 post, double radius, double low, double high, out double t, out Vec2 way, out double deep)
        {
            (way, deep) = (Vec2.Zero, 0);
            var (a, ta) = Beside(was, postWas);
            var (b, tb) = Beside(now, post);
            t = 0.5 * (ta + tb);
            if (a * b >= 0 || t < 0 || t > PastBlade) return false;
            t = Math.Min(1, t);
            var height = Shaft.High(t);
            if (height < low || height > high) return false;
            var d = (now.Blade - now.Hand).Normalized();
            way = new Vec2(-d.Y, d.X) * (a > 0 ? -1 : 1);
            deep = radius + Math.Abs(b);
            return true;
        }

        /// <summary>How far to the left of a stick a place is, and how far down it.</summary>
        private static (double, double) Beside(in Shaft s, Vec2 at)
        {
            var d = s.Blade - s.Hand;
            var len = Math.Max(1e-6, d.Length);
            var to = at - s.Hand;
            return ((d.X * to.Y - d.Y * to.X) / len, Vec2.Dot(to, d) / (len * len));
        }
    }
}
