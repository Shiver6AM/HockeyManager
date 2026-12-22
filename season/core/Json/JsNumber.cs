using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace HockeyGM.Season
{
    /// <summary>
    /// Numbers to and from text exactly as JavaScript does it: the shortest digits that read back as the same number,
    /// and the nearest number to any digits. C#'s own conversions do neither reliably on every runtime Unity uses.
    /// </summary>
    public static class JsNumber
    {
        private static readonly double[] Tens = { 1, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22 };

        /// <summary>|x| as m * 2^e.</summary>
        internal static void Split(double x, out long m, out int e)
        {
            var bits = BitConverter.DoubleToInt64Bits(x) & long.MaxValue;
            var exp = (int)(bits >> 52);
            m = bits & 0xfffffffffffffL;
            if (exp == 0) e = -1074;
            else
            {
                m |= 1L << 52;
                e = exp - 1075;
            }
        }

        public static string ToString(double x)
        {
            var sb = new StringBuilder(24);
            Append(sb, x);
            return sb.ToString();
        }

        public static void Append(StringBuilder sb, double x)
        {
            if (double.IsNaN(x)) { sb.Append("NaN"); return; }
            if (x < 0) { sb.Append('-'); x = -x; }
            if (double.IsInfinity(x)) { sb.Append("Infinity"); return; }
            if (x < 9007199254740992 && x == Math.Floor(x)) { AppendLong(sb, (long)x); return; }

            // Most decimals are short: the fewest places whose digits, divided back, give the same number.
            // (Up to 15 digits there's only one such text, and the division is exact to the last bit.)
            if (x >= 1e-6 && x < 1e15)
                for (var places = 1; places < Tens.Length; places++)
                {
                    var r = Math.Round(x * Tens[places]);
                    if (r > 1e15) break;
                    if (r / Tens[places] != x) continue;
                    Layout(sb, ((long)r).ToString(CultureInfo.InvariantCulture), -places);
                    return;
                }
            Shortest(x, out var digits, out var exponent);
            Layout(sb, digits, exponent);
        }

        internal static void AppendLong(StringBuilder sb, long v)
        {
            if (v < 10) { sb.Append((char)('0' + v)); return; }
            Span<char> buffer = stackalloc char[20];
            var i = buffer.Length;
            for (; v > 0; v /= 10) buffer[--i] = (char)('0' + v % 10);
            sb.Append(buffer.Slice(i));
        }

        /// <summary>digits * 10^exponent, in the layout JavaScript picks for its size.</summary>
        private static void Layout(StringBuilder sb, string digits, int exponent)
        {
            var k = digits.Length;
            var n = k + exponent;
            if (k <= n && n <= 21) sb.Append(digits).Append('0', n - k);
            else if (0 < n && n <= 21) sb.Append(digits, 0, n).Append('.').Append(digits, n, k - n);
            else if (-6 < n && n <= 0) sb.Append("0.").Append('0', -n).Append(digits);
            else
            {
                sb.Append(digits[0]);
                if (k > 1) sb.Append('.').Append(digits, 1, k - 1);
                sb.Append('e').Append(n - 1 < 0 ? '-' : '+').Append(Math.Abs(n - 1).ToString(CultureInfo.InvariantCulture));
            }
        }

        /// <summary>The shortest digits between x's neighbours' halfway points, nearest to x (Steele and White's method, in whole numbers).</summary>
        private static void Shortest(double x, out string digits, out int exponent)
        {
            Split(x, out var m, out var e);
            var even = (m & 1) == 0;
            // x = num / den; the halfway points are minus/den below it and plus/den above. (Below a power of two they're closer.)
            var close = m == 1L << 52 && e > -1074;
            BigInteger num = m, den = BigInteger.One, minus = BigInteger.One;
            num <<= close ? 2 : 1;
            den <<= close ? 2 : 1;
            if (e >= 0) { num <<= e; minus <<= e; }
            else den <<= -e;
            var plus = close ? minus << 1 : minus;

            // The power of ten it starts at.
            var k = (int)Math.Ceiling(Math.Log10(x) - 1e-10);
            if (k >= 0) den *= BigInteger.Pow(10, k);
            else
            {
                var up = BigInteger.Pow(10, -k);
                num *= up;
                minus *= up;
                plus *= up;
            }
            bool Over(BigInteger r) { var c = (r + plus).CompareTo(den); return even ? c >= 0 : c > 0; }
            while (Over(num)) { den *= 10; k++; }
            while (!Over(num * 10 + plus * 9)) { num *= 10; minus *= 10; plus *= 10; k--; } // (plus * 9: Over adds the tenth)

            var sb = new StringBuilder(17);
            while (true)
            {
                num *= 10;
                minus *= 10;
                plus *= 10;
                var d = (int)BigInteger.DivRem(num, den, out num);
                var under = even ? num <= minus : num < minus;
                var over = Over(num);
                if (!under && !over) { sb.Append((char)('0' + d)); continue; }
                if (under && over)
                {
                    var c = (num << 1).CompareTo(den);
                    if (c > 0 || c == 0 && (d & 1) == 1) d++;
                }
                else if (over) d++;
                sb.Append((char)('0' + d));
                break;
            }
            digits = sb.ToString();
            exponent = k - digits.Length;
        }

        /// <summary>A JSON number (already checked to be one).</summary>
        public static double Parse(ReadOnlySpan<char> text)
        {
            var i = 0;
            var negative = text[0] == '-';
            if (negative) i++;
            ulong w = 0;
            int count = 0, exponent = 0;
            var lost = false;
            var point = false;
            for (; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '.') { point = true; continue; }
                if (c < '0' || c > '9') break;
                if (w != 0 || c != '0')
                {
                    if (count < 19) { w = w * 10 + (ulong)(c - '0'); count++; }
                    else
                    {
                        lost |= c != '0';
                        exponent++;
                    }
                }
                if (point) exponent--;
            }
            if (i < text.Length) exponent += int.Parse(text.Slice(i + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            double x;
            if (w == 0) x = 0;
            else if (!lost && w <= 1UL << 53 && exponent >= -22 && exponent <= 22) x = exponent < 0 ? w / Tens[-exponent] : w * Tens[exponent];
            else x = Exact(text, w, lost, exponent);
            return negative ? -x : x;
        }

        private static double Exact(ReadOnlySpan<char> text, ulong w, bool lost, int exponent)
        {
            BigInteger num = w;
            if (lost)
            {
                // More than 19 digits: all of them count.
                num = 0;
                var dropped = 0;
                var seen = 0;
                foreach (var c in text)
                {
                    if (c == 'e' || c == 'E') break;
                    if (c < '0' || c > '9') continue;
                    if (num.IsZero && c == '0') continue;
                    num = num * 10 + (c - '0');
                    if (++seen > 19) dropped++;
                }
                exponent -= dropped;
            }
            if (exponent > 400) return double.PositiveInfinity;
            if (exponent < -1200) return 0;
            var den = BigInteger.One;
            if (exponent >= 0) num *= BigInteger.Pow(10, exponent);
            else den = BigInteger.Pow(10, -exponent);

            // num/den to 65 bits or a few more, with what's left over only mattering for ties.
            var shift = 66 - (Bits(num) - Bits(den));
            if (shift >= 0) num <<= shift;
            else den <<= -shift;
            var q = BigInteger.DivRem(num, den, out var rest);
            var bits = Bits(q);
            // The last place a double of this size has, as a power of two.
            var last = Math.Max(bits - 1 - shift - 52, -1074);
            var drop = last + shift;
            if (drop > bits + 1) return 0;
            var m = (long)(q >> drop);
            var below = q - ((BigInteger)m << drop);
            var c2 = below.CompareTo(BigInteger.One << (drop - 1));
            if (c2 > 0 || c2 == 0 && (!rest.IsZero || (m & 1) == 1)) m++;
            if (m == 1L << 53) { m >>= 1; last++; }
            if (last > 971) return double.PositiveInfinity;
            return BitConverter.Int64BitsToDouble(m < 1L << 52 ? m : ((long)(last + 1075) << 52) | (m & 0xfffffffffffffL));
        }

        private static int Bits(BigInteger x)
        {
            var bytes = x.ToByteArray();
            var n = bytes.Length;
            while (n > 1 && bytes[n - 1] == 0) n--;
            var top = bytes[n - 1];
            var bits = (n - 1) * 8;
            for (; top != 0; top >>= 1) bits++;
            return bits;
        }
    }
}
