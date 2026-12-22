using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Checks this build's arithmetic against answers from the TypeScript engine (season/fixtures/reference.txt, written by
    /// tools/season-fixtures.ts). It's in the engine, not its tests, so that a finished Windows build can check itself too:
    /// Unity compiles the same C# in three different ways.
    /// </summary>
    public static class Reference
    {
        /// <summary>Every line that came out differently, and how many lines there were.</summary>
        public static List<string> Check(string text, out int checks)
        {
            var wrong = new List<string>();
            checks = 0;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                checks++;
                var f = line.Split('\t');
                string got;
                try
                {
                    got = Answer(f);
                }
                catch (Exception e)
                {
                    got = e.GetType().Name + ": " + e.Message;
                }
                if (got != f[^1]) wrong.Add($"{line} -> {got}");
            }
            return wrong;
        }

        private static double Num(string hex) => BitConverter.Int64BitsToDouble(long.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        private static string Hex(double x) => (double.IsNaN(x) ? 0x7ff8000000000000L : BitConverter.DoubleToInt64Bits(x)).ToString("x16", CultureInfo.InvariantCulture);
        private static string Whole(double x) => JsNumber.ToString(x);

        private static string Answer(string[] f)
        {
            switch (f[0])
            {
                case "exp": return Hex(JsMath.Exp(Num(f[1])));
                case "log": return Hex(JsMath.Log(Num(f[1])));
                case "sin": return Hex(JsMath.Sin(Num(f[1])));
                case "cos": return Hex(JsMath.Cos(Num(f[1])));
                case "pow": return Hex(JsMath.Pow(Num(f[1]), Num(f[2])));
                case "round": return Hex(Js.Round(Num(f[1])) + 0.0); // (+ 0.0: no minus zero)
                case "uint32": return Whole(Js.ToUint32(Num(f[1])));
                case "text": return JsNumber.ToString(Num(f[1]));
                case "parse": return Hex(new JsReader(f[1]).Number());
                case "fixed": return Js.Fixed(Num(f[1]), int.Parse(f[2], CultureInfo.InvariantCulture));
                case "hash": return Whole(Rng.HashString(new JsReader(f[1]).String()));
                case "string":
                    var w = new JsWriter();
                    w.Value(new JsReader(f[1]).String());
                    return w.ToString();
                case "sort":
                    // "3a 1b 3c": by the number, equal ones as they were.
                    return string.Join(" ", Js.Sort(f[1].Split(' ').ToList(), (a, b) => a[0] - b[0]));
                case "map": return Map(f[1]);
                case "rng": return Draws(new Rng(Num(f[1])));
                default: throw new ArgumentException($"No such check: {f[0]}");
            }
        }

        private static string Map(string steps)
        {
            var map = new JsMap<int>();
            foreach (var step in steps.Split(' '))
                if (step[0] == '-') map.Remove(step.Substring(1));
                else map[step.Substring(1)] = 1;
            return string.Join(" ", map.Keys());
        }

        /// <summary>A few of every kind of draw, in the order the TypeScript side makes them.</summary>
        private static string Draws(Rng rng)
        {
            var d = new List<double>();
            for (var i = 0; i < 4; i++) d.Add(rng.Next());
            d.Add(rng.Int(1, 6));
            d.Add(rng.Int(-10, 1000));
            d.Add(rng.Chance(0.3) ? 1 : 0);
            d.Add(rng.Pick(new[] { 10, 20, 30, 40, 50, 60, 70 }));
            d.Add(rng.Normal());
            d.Add(rng.Normal(50, 12));
            d.Add(rng.Weighted(new double[] { 1, 0, 3, -2, 5.5 }));
            d.Add(rng.Exponential(2.5));
            d.AddRange(rng.Shuffle(Enumerable.Range(0, 12).Select(x => (double)x).ToList()));
            d.Add(rng.Child("line").Next());
            d.Add(Rng.DeriveSeed(rng.Next() * 4294967296, "game:7"));
            return string.Join(" ", d.Select(Hex));
        }
    }
}
