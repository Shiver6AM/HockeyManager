using System;

namespace HockeyGM.Match.Maths
{
    /// <summary>
    /// Sine, cosine, arctangent, exponential and logarithm built from + - * / and square root only.
    /// Those are exact to the bit on every runtime; <c>Math.Sin</c> and the rest are not (Unity's Mono
    /// and .NET differ in the last digit, enough for a game recorded in one to drift in the other).
    /// The core uses these everywhere. The polynomials are the standard fdlibm ones.
    /// </summary>
    public static class DetMath
    {
        private const double TwoOverPi = 0.63661977236758134308;
        private const double PiOver2Hi = 1.57079632673412561417;
        private const double PiOver2Lo = 6.07710050650619224932e-11;
        private const double Ln2Hi = 6.93147180369123816490e-01;
        private const double Ln2Lo = 1.90821492927058770002e-10;

        public static double Sin(double x)
        {
            var n = Reduce(x, out var r);
            switch (n)
            {
                case 0: return KernelSin(r);
                case 1: return KernelCos(r);
                case 2: return -KernelSin(r);
                default: return -KernelCos(r);
            }
        }

        public static double Cos(double x)
        {
            var n = Reduce(x, out var r);
            switch (n)
            {
                case 0: return KernelCos(r);
                case 1: return -KernelSin(r);
                case 2: return -KernelCos(r);
                default: return KernelSin(r);
            }
        }

        /// <summary>The quarter turn x is nearest (0..3) and what's left over, within an eighth of a turn.</summary>
        private static int Reduce(double x, out double r)
        {
            var k = Math.Floor(x * TwoOverPi + 0.5);
            r = x - k * PiOver2Hi - k * PiOver2Lo;
            return (int)((long)k & 3);
        }

        private static double KernelSin(double x)
        {
            var z = x * x;
            var r = 8.33333333332248946124e-03 + z * (-1.98412698298579493134e-04 + z * (2.75573137070700676789e-06 + z * (-2.50507602534068634195e-08 + z * 1.58969099521155010221e-10)));
            return x + z * x * (-1.66666666666666324348e-01 + z * r);
        }

        private static double KernelCos(double x)
        {
            var z = x * x;
            var r = z * (4.16666666666666019037e-02 + z * (-1.38888888888741095749e-03 + z * (2.48015872894767294178e-05 + z * (-2.75573143513906633035e-07 + z * (2.08757232129817482790e-09 + z * -1.13596475577881948265e-11)))));
            return 1 - (0.5 * z - z * r);
        }

        public static double Atan(double x)
        {
            if (x < 0) return -Atan(-x);
            double high, low, t;
            if (x < 0.4375) { high = 0; low = 0; t = x; }
            else if (x < 0.6875) { high = 4.63647609000806093515e-01; low = 2.26987774529616870924e-17; t = (2 * x - 1) / (2 + x); }
            else if (x < 1.1875) { high = 7.85398163397448278999e-01; low = 3.06161699786838301793e-17; t = (x - 1) / (x + 1); }
            else if (x < 2.4375) { high = 9.82793723247329054082e-01; low = 1.39033110312309984516e-17; t = (x - 1.5) / (1 + 1.5 * x); }
            else { high = 1.57079632679489655800e+00; low = 6.12323399573676603587e-17; t = -1 / x; }
            var z = t * t;
            var w = z * z;
            var s1 = z * (3.33333333333329318027e-01 + w * (1.42857142725034663711e-01 + w * (9.09088713343650656196e-02 + w * (6.66107313738753120669e-02 + w * (4.97687799461593236017e-02 + w * 1.62858201153657823623e-02)))));
            var s2 = w * (-1.99999999998764832476e-01 + w * (-1.11111104054623557880e-01 + w * (-7.69187620504482999495e-02 + w * (-5.83357013379057348645e-02 + w * -3.65315727442169155270e-02))));
            return high - (t * (s1 + s2) - low - t);
        }

        /// <summary>The angle of (x, y), -pi to pi; 0 for the origin.</summary>
        public static double Atan2(double y, double x)
        {
            if (x == 0) return y > 0 ? Math.PI / 2 : y < 0 ? -Math.PI / 2 : 0;
            var a = Atan(Math.Abs(y / x));
            if (x < 0) a = Math.PI - a;
            return y < 0 ? -a : a;
        }

        public static double Asin(double x) => Atan2(x, Math.Sqrt(Math.Max(0, (1 - x) * (1 + x))));

        public static double Exp(double x)
        {
            if (x < -700) return 0;
            if (x > 700) x = 700;
            var k = Math.Floor(x / 0.69314718055994530942 + 0.5);
            var hi = x - k * Ln2Hi;
            var lo = k * Ln2Lo;
            var r = hi - lo;
            var t = r * r;
            var c = r - t * (1.66666666666666019037e-01 + t * (-2.77777777770155933842e-03 + t * (6.61375632143793436117e-05 + t * (-1.65339022054652515390e-06 + t * 4.13813679705723846039e-08))));
            var y = 1 - (lo - r * c / (2 - c) - hi);
            return y * BitConverter.Int64BitsToDouble(((long)k + 1023) << 52);
        }

        /// <summary>Natural logarithm of a positive, normal number.</summary>
        public static double Log(double x)
        {
            var bits = BitConverter.DoubleToInt64Bits(x);
            var k = (int)((bits >> 52) & 0x7ff) - 1023;
            var m = BitConverter.Int64BitsToDouble((bits & 0xfffffffffffffL) | 0x3ff0000000000000L); // 1..2
            if (m > 1.41421356237309504880) { m /= 2; k++; }
            var f = m - 1;
            var s = f / (2 + f);
            var z = s * s;
            var w = z * z;
            var r = w * (3.999999999940941908e-01 + w * (2.222219843214978396e-01 + w * 1.531383769920937332e-01))
                + z * (6.666666666666735130e-01 + w * (2.857142874366239149e-01 + w * (1.818357216161805012e-01 + w * 1.479819860511658591e-01)));
            var h = 0.5 * f * f;
            return k * Ln2Hi - (h - (s * (h + r) + k * Ln2Lo) - f);
        }

        /// <summary>A positive number to any power.</summary>
        public static double Pow(double x, double y) => x <= 0 ? 0 : Exp(y * Log(x));

        /// <summary>One number for how all of these round, to compare runtimes.</summary>
        public static ulong Fingerprint()
        {
            var h = 14695981039346656037UL;
            for (var i = 1; i < 20000; i++)
            {
                var x = i * 0.00371;
                foreach (var v in new[] { Sin(x), Cos(x), Atan2(x, 1.7), Exp(x), Pow(x, 1.3) })
                    h = unchecked((h ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 1099511628211UL);
            }
            return h;
        }
    }
}
