using System;
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>
    /// Seeded random numbers: the twin of packages/sim-core/src/rng.ts, draw for draw. Every random decision goes
    /// through one of these, seeded from the league's seed and what it's for ("game:123"), so the same league always
    /// plays out the same way, in either language.
    /// </summary>
    public sealed class Rng
    {
        private uint _state;

        public Rng(double seed)
        {
            var s = Js.ToUint32(seed);
            _state = s != 0 ? s : 0x9e3779b9;
        }

        /// <summary>32-bit FNV-1a hash of a string (of its UTF-16 units, as JavaScript sees them).</summary>
        public static uint HashString(string s)
        {
            var h = 0x811c9dc5u;
            foreach (var c in s) h = unchecked((h ^ c) * 0x01000193u);
            return h;
        }

        /// <summary>A parent seed and a label make a child seed.</summary>
        public static double DeriveSeed(double parent, string label) => HashString(Js.ToUint32(parent).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + label);

        /// <summary>Uniform in [0, 1). Mulberry32.</summary>
        public double Next()
        {
            unchecked
            {
                var t = _state += 0x6d2b79f5u;
                t = (t ^ (t >> 15)) * (t | 1);
                t ^= t + (t ^ (t >> 7)) * (t | 61);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        /// <summary>A whole number from min to max, both included.</summary>
        public double Int(double min, double max) => min + Math.Floor(Next() * (max - min + 1));

        public bool Chance(double p) => Next() < p;

        public T Pick<T>(IReadOnlyList<T> list) => list[(int)Math.Floor(Next() * list.Count)];

        /// <summary>From a bell curve (Box-Muller).</summary>
        public double Normal(double mean = 0, double sd = 1)
        {
            double u = 0;
            while (u == 0) u = Next();
            var v = Next();
            return mean + sd * Math.Sqrt(-2 * JsMath.Log(u)) * JsMath.Cos(2 * Math.PI * v);
        }

        /// <summary>An index, as likely as its weight.</summary>
        public int Weighted(IReadOnlyList<double> weights)
        {
            double total = 0;
            for (var i = 0; i < weights.Count; i++) total += Math.Max(0, weights[i]);
            var r = Next() * total;
            for (var i = 0; i < weights.Count; i++)
            {
                r -= Math.Max(0, weights[i]);
                if (r < 0) return i;
            }
            return weights.Count - 1;
        }

        /// <summary>How long until something that happens at this rate.</summary>
        public double Exponential(double rate) => -JsMath.Log(1 - Next()) / rate;

        /// <summary>In place.</summary>
        public List<T> Shuffle<T>(List<T> list)
        {
            for (var i = list.Count - 1; i > 0; i--)
            {
                var j = (int)Math.Floor(Next() * (i + 1));
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }

        /// <summary>A separate generator with a stream of its own.</summary>
        public Rng Child(string label) => new Rng(DeriveSeed(_state, label));
    }
}
