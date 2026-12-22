using System;

namespace HockeyGM.Season
{
    /// <summary>
    /// exp, log, sin, cos and pow to the same last digit as the TypeScript engine: the twin of
    /// packages/sim-core/src/detmath.ts, Sun's fdlibm routines made of + - * / and bit moves only.
    /// <c>Math.Exp</c> and the rest round differently from one runtime to the next, and one digit is
    /// enough to change who scores. Change neither file without the other.
    /// </summary>
    public static class JsMath
    {
        private const double Ln2Hi = 6.9314718036912381649e-1, Ln2Lo = 1.90821492927058770002e-10, InvLn2 = 1.442695040888963387;
        private const double P1 = 1.66666666666666019037e-1, P2 = -2.77777777770155933842e-3, P3 = 6.61375632143793436117e-5, P4 = -1.6533902205465251539e-6, P5 = 4.13813679705723846039e-8;
        private const double Tiny = 9.33263618503218878990e-302;

        private static int High(double x) => (int)(BitConverter.DoubleToInt64Bits(x) >> 32);
        private static uint Low(double x) => (uint)BitConverter.DoubleToInt64Bits(x);
        private static double Words(int hi, uint lo) => BitConverter.Int64BitsToDouble(((long)hi << 32) | lo);
        private static double WithHigh(double x, int hi) => Words(hi, Low(x));
        private static double NoLow(double x) => Words(High(x), 0);

        public static double Exp(double x)
        {
            var top = High(x);
            var negative = top < 0;
            var hx = top & 0x7fffffff;
            if (hx >= 0x40862e42)
            {
                if (double.IsNaN(x)) return x;
                if (x > 7.09782712893383973096e2) return double.PositiveInfinity;
                if (x < -7.4513321910194110842e2) return 0;
            }
            double hi = 0, lo = 0;
            var k = 0;
            if (hx > 0x3fd62e42)
            {
                if (hx < 0x3ff0a2b2)
                {
                    if (x == 1) return Math.E;
                    hi = negative ? x + Ln2Hi : x - Ln2Hi;
                    lo = negative ? -Ln2Lo : Ln2Lo;
                    k = negative ? -1 : 1;
                }
                else
                {
                    k = (int)(InvLn2 * x + (negative ? -0.5 : 0.5));
                    hi = x - k * Ln2Hi;
                    lo = k * Ln2Lo;
                }
                x = hi - lo;
            }
            else if (hx < 0x3e300000) return 1 + x;
            var t = x * x;
            var c = x - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
            if (k == 0) return 1 - (x * c / (c - 2) - x);
            var y = 1 - (lo - x * c / (2 - c) - hi);
            if (k == 1024) return y * 2 * 8.98846567431158e307;
            if (k >= -1021) return y * Words(0x3ff00000 + (k << 20), 0);
            return y * Words(0x3ff00000 + ((k + 1000) << 20), 0) * Tiny;
        }

        public static double Log(double x)
        {
            var hx = High(x);
            var k = 0;
            if (hx < 0x00100000)
            {
                if (((hx & 0x7fffffff) | (int)Low(x)) == 0) return double.NegativeInfinity;
                if (hx < 0) return double.NaN;
                k -= 54;
                x *= 18014398509481984;
                hx = High(x);
            }
            if (hx >= 0x7ff00000) return x + x;
            k += (hx >> 20) - 1023;
            hx &= 0x000fffff;
            var up = (hx + 0x95f64) & 0x100000;
            x = WithHigh(x, hx | (up ^ 0x3ff00000));
            k += up >> 20;
            var f = x - 1;
            double r;
            if ((0x000fffff & (2 + hx)) < 3)
            {
                if (f == 0) return k == 0 ? 0 : k * Ln2Hi + k * Ln2Lo;
                r = f * f * (0.5 - 0.33333333333333333 * f);
                return k == 0 ? f - r : k * Ln2Hi - (r - k * Ln2Lo - f);
            }
            var s = f / (2 + f);
            var z = s * s;
            var w = z * z;
            var t1 = w * (3.999999999940941908e-1 + w * (2.222219843214978396e-1 + w * 1.531383769920937332e-1));
            var t2 = z * (6.66666666666673513e-1 + w * (2.857142874366239149e-1 + w * (1.818357216161805012e-1 + w * 1.479819860511658591e-1)));
            r = t2 + t1;
            if (((hx - 0x6147a) | (0x6b851 - hx)) > 0)
            {
                var hfsq = 0.5 * f * f;
                return k == 0 ? f - (hfsq - s * (hfsq + r)) : k * Ln2Hi - (hfsq - (s * (hfsq + r) + k * Ln2Lo) - f);
            }
            return k == 0 ? f - s * (f - r) : k * Ln2Hi - (s * (f - r) - k * Ln2Lo - f);
        }

        private const double Pio2_1 = 1.57079632673412561417, Pio2_1T = 6.07710050650619224932e-11;
        private const double Pio2_2 = 6.0771005063039659766e-11, Pio2_2T = 2.02226624879595063154e-21;
        private const double Pio2_3 = 2.0222662487111664558e-21, Pio2_3T = 8.47842766036889956997e-32;
        /// <summary>The top words of the first 32 quarter turns.</summary>
        private static readonly int[] Quarters = MakeQuarters();

        private static int[] MakeQuarters()
        {
            var q = new int[32];
            for (var i = 0; i < q.Length; i++) q[i] = High((i + 1) * Math.PI / 2);
            return q;
        }

        /// <summary>x less its nearest quarter turns, as y0 + y1, and how many (mod 4 is what matters).</summary>
        private static int Reduce(double x, out double y0, out double y1)
        {
            var hx = High(x);
            var ix = hx & 0x7fffffff;
            if (ix <= 0x3fe921fb)
            {
                y0 = x;
                y1 = 0;
                return 0;
            }
            if (ix < 0x4002d97c)
            {
                var sign = hx > 0 ? 1 : -1;
                var z = x - sign * Pio2_1;
                var tail = ix != 0x3ff921fb ? Pio2_1T : Pio2_2T;
                if (ix == 0x3ff921fb) z -= sign * Pio2_2;
                y0 = z - sign * tail;
                y1 = z - y0 - sign * tail;
                return sign;
            }
            if (ix > 0x413921fb) throw new ArgumentOutOfRangeException(nameof(x), $"sin/cos of {x}");
            var t = Math.Abs(x);
            var n = (int)(t * 6.36619772367581382433e-1 + 0.5);
            var r = t - n * Pio2_1;
            var w = n * Pio2_1T;
            y0 = r - w;
            if (n >= 32 || ix == Quarters[n - 1])
            {
                var j = ix >> 20;
                if (j - ((High(y0) >> 20) & 0x7ff) > 16)
                {
                    t = r;
                    w = n * Pio2_2;
                    r = t - w;
                    w = n * Pio2_2T - (t - r - w);
                    y0 = r - w;
                    if (j - ((High(y0) >> 20) & 0x7ff) > 49)
                    {
                        t = r;
                        w = n * Pio2_3;
                        r = t - w;
                        w = n * Pio2_3T - (t - r - w);
                        y0 = r - w;
                    }
                }
            }
            y1 = r - y0 - w;
            if (hx >= 0) return n;
            y0 = -y0;
            y1 = -y1;
            return -n;
        }

        private static double SinTail(double z) =>
            8.33333333332248946124e-3 + z * (-1.98412698298579493134e-4 + z * (2.75573137070700676789e-6 + z * (-2.50507602534068634195e-8 + z * 1.58969099521155010221e-10)));

        private static double KernelSin(double x, double y)
        {
            if ((High(x) & 0x7fffffff) < 0x3e400000) return x;
            var z = x * x;
            var v = z * x;
            var r = SinTail(z);
            return x - (z * (0.5 * y - v * r) - y - v * -1.66666666666666324348e-1);
        }

        /// <summary>(With no tail to carry, the original rounds in a slightly different order.)</summary>
        private static double SinAlone(double x)
        {
            if ((High(x) & 0x7fffffff) < 0x3e400000) return x;
            var z = x * x;
            var v = z * x;
            return x + v * (-1.66666666666666324348e-1 + z * SinTail(z));
        }

        private static double KernelCos(double x, double y)
        {
            var ix = High(x) & 0x7fffffff;
            if (ix < 0x3e400000) return 1;
            var z = x * x;
            var r = z * (4.16666666666666019037e-2 + z * (-1.38888888888741095749e-3 + z * (2.48015872894767294178e-5 + z * (-2.75573143513906633035e-7 + z * (2.0875723212981748279e-9 + z * -1.13596475577881948265e-11)))));
            if (ix < 0x3fd33333) return 1 - (0.5 * z - (z * r - x * y));
            var qx = ix > 0x3fe90000 ? 0.28125 : Words(ix - 0x00200000, 0);
            var iz = 0.5 * z - qx;
            return 1 - qx - (iz - (z * r - x * y));
        }

        public static double Sin(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return double.NaN;
            var n = Reduce(x, out var y0, out var y1) & 3;
            var r = (n & 1) != 0 ? KernelCos(y0, y1) : y1 == 0 && n == 0 ? SinAlone(y0) : KernelSin(y0, y1);
            return (n & 2) != 0 ? -r : r;
        }

        public static double Cos(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return double.NaN;
            var n = Reduce(x, out var y0, out var y1) & 3;
            var r = (n & 1) != 0 ? KernelSin(y0, y1) : KernelCos(y0, y1);
            return n == 1 || n == 2 ? -r : r;
        }

        /// <summary>x to the power y, for x of 0 or more. JavaScript's <c>x ** 2</c> is x * x.</summary>
        public static double Pow(double x, double y)
        {
            if (y == 0) return 1;
            if (double.IsNaN(x) || double.IsNaN(y)) return double.NaN;
            if (x < 0) throw new ArgumentOutOfRangeException(nameof(x), $"pow({x}, {y})");
            var hy = High(y);
            var iy = hy & 0x7fffffff;
            if (double.IsInfinity(y)) return x == 1 ? double.NaN : x > 1 == y > 0 ? double.PositiveInfinity : 0;
            if (y == 1) return x;
            if (y == -1) return 1 / x;
            if (y == 2) return x * x;
            if (y == 0.5) return Math.Sqrt(x);
            if (x == 0 || double.IsInfinity(x)) return x == 0 == y > 0 ? 0 : double.PositiveInfinity;
            if (x == 1) return 1;

            var ax = x;
            var ix = High(x);
            double t1, t2;
            if (iy > 0x41e00000)
            {
                if (iy > 0x43f00000) return x < 1 == hy < 0 ? double.PositiveInfinity : 0;
                if (ix < 0x3fefffff) return hy < 0 ? double.PositiveInfinity : 0;
                if (ix > 0x3ff00000) return hy > 0 ? double.PositiveInfinity : 0;
                var t = ax - 1;
                var w = t * t * (0.5 - t * (0.3333333333333333333333 - t * 0.25));
                var u = 1.44269502162933349609 * t;
                var v = t * 1.92596299112661746887e-8 - w * InvLn2;
                t1 = NoLow(u + v);
                t2 = v - (t1 - u);
            }
            else
            {
                var n = 0;
                if (ix < 0x00100000)
                {
                    ax *= 9007199254740992;
                    n -= 53;
                    ix = High(ax);
                }
                n += (ix >> 20) - 0x3ff;
                var j = ix & 0x000fffff;
                ix = j | 0x3ff00000;
                var k = 0;
                if (j > 0x3988e)
                {
                    if (j < 0xbb67a) k = 1;
                    else
                    {
                        n += 1;
                        ix -= 0x00100000;
                    }
                }
                ax = WithHigh(ax, ix);
                var bp = k != 0 ? 1.5 : 1;
                var u = ax - bp;
                var v = 1 / (ax + bp);
                var ss = u * v;
                var sh = NoLow(ss);
                var th = Words(((ix >> 1) | 0x20000000) + 0x00080000 + (k << 18), 0);
                var tl = ax - (th - bp);
                var sl = v * (u - sh * th - sh * tl);
                var s2 = ss * ss;
                var r = s2 * s2 * (5.99999999999994648725e-1 + s2 * (4.28571428578550184252e-1 + s2 * (3.33333329818377432918e-1 + s2 * (2.72728123808534006489e-1 + s2 * (2.30660745775561754067e-1 + s2 * 2.06975017800338417784e-1)))));
                r += sl * (sh + ss);
                s2 = sh * sh;
                th = NoLow(3 + s2 + r);
                tl = r - (th - 3 - s2);
                u = sh * th;
                v = sl * th + tl * ss;
                var phi = NoLow(u + v);
                var plo = v - (phi - u);
                var zh = 9.61796700954437255859e-1 * phi;
                var zl = -7.02846165095275826516e-9 * phi + plo * 9.61796693925975554329e-1 + (k != 0 ? 1.35003920212974897128e-8 : 0);
                var dp = k != 0 ? 5.84962487220764160156e-1 : 0;
                t1 = NoLow(zh + zl + dp + n);
                t2 = zl - (t1 - n - dp - zh);
            }

            var yh = NoLow(y);
            var pl = (y - yh) * t1 + y * t2;
            var ph = yh * t1;
            var zz = pl + ph;
            var jz = High(zz);
            var lz = Low(zz);
            if (jz >= 0x40900000)
            {
                if (jz != 0x40900000 || lz != 0 || pl + 8.0085662595372944372e-17 > zz - ph) return double.PositiveInfinity;
            }
            else if ((jz & 0x7fffffff) >= 0x4090cc00)
            {
                if (jz != unchecked((int)0xc090cc00) || lz != 0 || pl <= zz - ph) return 0;
            }
            var i = jz & 0x7fffffff;
            var kk = (i >> 20) - 0x3ff;
            var nn = 0;
            if (i > 0x3fe00000)
            {
                nn = jz + (0x00100000 >> (kk + 1));
                kk = ((nn & 0x7fffffff) >> 20) - 0x3ff;
                var t = Words(nn & ~(0x000fffff >> kk), 0);
                nn = ((nn & 0x000fffff) | 0x00100000) >> (20 - kk);
                if (jz < 0) nn = -nn;
                ph -= t;
            }
            {
                var t = NoLow(pl + ph);
                var u = t * 6.93147182464599609375e-1;
                var v = (pl - (t - ph)) * 6.93147180559945286227e-1 + t * -1.90465429995776804525e-9;
                var z = u + v;
                var w = v - (z - u);
                t = z * z;
                t1 = z - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
                var r = z * t1 / (t1 - 2) - (w + z * w);
                z = 1 - (r - z);
                var j = High(z) + (nn << 20);
                if (j >> 20 <= 0) return nn > -1022 ? z * Words((0x3ff + nn) << 20, 0) : z * Words((0x3ff + nn + 1000) << 20, 0) * Tiny;
                return WithHigh(z, j);
            }
        }
    }
}
