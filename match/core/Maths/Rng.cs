using System;

namespace HockeyGM.Match.Maths
{
    /// <summary>
    /// Seeded random numbers: the same Mulberry32 generator and seed derivation as sim-core's
    /// rng.ts, so a seed means the same thing on both sides. Each system gets its own stream
    /// (<see cref="DeriveSeed"/>), so adding a random draw in one doesn't shift the others.
    /// </summary>
    public sealed partial class Rng
    {
        public uint State { get; private set; }

        public Rng(uint seed)
        {
            State = seed != 0 ? seed : 0x9e3779b9u;
        }

        /// <summary>Rebuild a generator exactly where another one was (snapshots).</summary>
        public static Rng FromState(uint state)
        {
            var r = new Rng(1);
            r.State = state;
            return r;
        }

        /// <summary>Uniform in [0, 1).</summary>
        public double Next()
        {
            unchecked
            {
                State += 0x6d2b79f5u;
                uint t = State;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        public bool Chance(double p) => Next() < p;

        /// <summary>Integer in [min, max] inclusive.</summary>
        public int Int(int min, int max) => min + (int)Math.Floor(Next() * (max - min + 1));

        public double Range(double min, double max) => min + Next() * (max - min);

        /// <summary>Pick an index with probability proportional to its weight.</summary>
        public int Weighted(double[] weights)
        {
            double total = 0;
            foreach (var w in weights) total += Math.Max(0, w);
            var r = Next() * total;
            for (var i = 0; i < weights.Length; i++)
            {
                r -= Math.Max(0, weights[i]);
                if (r < 0) return i;
            }
            return weights.Length - 1;
        }

        /// <summary>32-bit FNV-1a over the string's UTF-16 code units (as JavaScript's charCodeAt).</summary>
        public static uint HashString(string s)
        {
            unchecked
            {
                uint h = 0x811c9dc5u;
                foreach (var c in s)
                {
                    h ^= c;
                    h *= 0x01000193u;
                }
                return h;
            }
        }

        /// <summary>A child seed from a parent seed and a label: sim-core's deriveSeed.</summary>
        public static uint DeriveSeed(uint parent, string label) => HashString(parent.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + label);
    }
}
