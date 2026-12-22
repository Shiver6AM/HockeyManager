using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace HockeyGM.Season
{
    /// <summary>The bits of JavaScript the engine relies on where C#'s own version behaves differently.</summary>
    public static class Js
    {
        /// <summary><c>x &gt;&gt;&gt; 0</c>.</summary>
        public static uint ToUint32(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return 0;
            if (x >= 0 && x <= uint.MaxValue) return (uint)x;
            var m = Math.Truncate(x) % 4294967296.0;
            return (uint)(m < 0 ? m + 4294967296.0 : m);
        }

        /// <summary>Math.round: halves go up, also below zero.</summary>
        public static double Round(double x)
        {
            var f = Math.Floor(x);
            return x - f >= 0.5 ? f + 1 : f;
        }

        public static double Clamp(double x, double lo, double hi) => Math.Min(hi, Math.Max(lo, x));

        /// <summary>A number as it reads in a JavaScript string.</summary>
        public static string Text(double x) => JsNumber.ToString(x);

        /// <summary>Text in the order <c>&lt;</c> puts it in. Ids sort the same way with localeCompare: they're plain letters and digits in one case.</summary>
        public static int Compare(string a, string b) => string.CompareOrdinal(a, b);

        /// <summary>
        /// Array.sort: in place, and equal items stay in the order they were (<see cref="List{T}.Sort()"/> doesn't promise that).
        /// </summary>
        /// <param name="by">Below zero if the first goes first. NaN counts as equal, as in JavaScript.</param>
        public static List<T> Sort<T>(List<T> list, Func<T, T, double> by)
        {
            var n = list.Count;
            if (n < 2) return list;
            var from = list.ToArray();
            var to = new T[n];
            for (var start = 0; start < n; start += 8)
            {
                var end = Math.Min(n, start + 8);
                for (var i = start + 1; i < end; i++)
                {
                    var x = from[i];
                    var j = i;
                    for (; j > start && by(x, from[j - 1]) < 0; j--) from[j] = from[j - 1];
                    from[j] = x;
                }
            }
            for (var width = 8; width < n; width *= 2)
            {
                for (var start = 0; start < n; start += 2 * width)
                {
                    int mid = Math.Min(n, start + width), end = Math.Min(n, start + 2 * width), a = start, b = mid;
                    for (var k = start; k < end; k++)
                        to[k] = a < mid && (b >= end || !(by(from[b], from[a]) < 0)) ? from[a++] : from[b++];
                }
                (from, to) = (to, from);
            }
            for (var i = 0; i < n; i++) list[i] = from[i];
            return list;
        }

        /// <summary>toFixed: rounded from the number's exact value, halves away from zero.</summary>
        public static string Fixed(double x, int digits)
        {
            if (double.IsNaN(x)) return "NaN";
            if (Math.Abs(x) >= 1e21 || double.IsInfinity(x)) return JsNumber.ToString(x);
            JsNumber.Split(Math.Abs(x), out var m, out var e);
            // |x| * 10^digits = m * 2^e * 10^digits, as a fraction, plus a half, rounded down.
            var num = new BigInteger(m) * BigInteger.Pow(10, digits);
            var den = BigInteger.One;
            if (e >= 0) num <<= e;
            else den <<= -e;
            var n = (2 * num + den) / (2 * den);
            var text = n.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(digits + 1, '0');
            var sb = new StringBuilder();
            if (x < 0) sb.Append('-'); // (toFixed keeps the sign of a small negative number: "-0.0")
            sb.Append(text, 0, text.Length - digits);
            if (digits > 0) sb.Append('.').Append(text, text.Length - digits, digits);
            return sb.ToString();
        }
    }
}
