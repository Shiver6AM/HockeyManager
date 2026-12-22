using System;

namespace HockeyGM.Match.Sound
{
    /// <summary>
    /// A strip of sound being built, one layer over another: decaying sines, bursts of filtered noise, reeds. The same
    /// building blocks as the owner's Hockey GM Sound Board, whose takes most of the rink sounds are. Everything is made
    /// from a fixed seed, so a sound is always the same.
    /// </summary>
    public sealed class Synth
    {
        public const int Rate = 44100;

        public readonly float[] Data;
        private uint _seed;

        public Synth(double seconds, uint seed = 22222)
        {
            Data = new float[Math.Max(1, (int)(seconds * Rate))];
            _seed = seed;
        }

        public double Seconds => Data.Length / (double)Rate;

        /// <summary>The next random number, -1 to 1.</summary>
        public double Noise()
        {
            _seed = (uint)(_seed * 16807UL % 2147483647UL);
            return _seed / 2147483647.0 * 2 - 1;
        }

        public double Between(double a, double b) => a + (b - a) * (Noise() + 1) / 2;

        private static int At(double t) => (int)(t * Rate);

        public void Add(int i, double v)
        {
            if (i >= 0 && i < Data.Length) Data[i] += (float)v;
        }

        /// <summary>A decaying sine: the building block of every knock, thump and ring.</summary>
        public void Ping(double t, double f, double level, double decay, double to = 0)
        {
            var phase = 0.0;
            var n = At(decay);
            var start = At(t);
            for (var i = 0; i < n; i++)
            {
                var s = i / (double)Rate;
                var glide = to > 0 ? Math.Min(1, s / (decay * 0.7)) : 0;
                phase += (to > 0 ? f * Math.Pow(to / f, glide) : f) / Rate;
                Add(start + i, Math.Sin(2 * Math.PI * phase) * Fall(level, 0.0015, decay, s));
            }
        }

        /// <summary>Up to the level in a moment, then away to nothing.</summary>
        private static double Fall(double level, double attack, double decay, double s) =>
            s < attack ? level * s / attack : level * Math.Pow(0.0001 / Math.Max(0.0002, level), Math.Min(1, (s - attack) / decay));

        /// <summary>A burst of filtered noise.</summary>
        public void Burst(double t, Filter filter, double level, double decay, double attack = 0.001, Filter? then = null)
        {
            var start = At(t);
            var n = At(attack + decay);
            for (var i = 0; i < n; i++)
            {
                var v = filter.Next(Noise());
                if (then != null) v = then.Next(v);
                Add(start + i, v * Fall(level, attack, decay, i / (double)Rate));
            }
        }

        /// <summary>Lay another strip over this one.</summary>
        public void Mix(Synth o, double t, double level = 1)
        {
            var start = At(t);
            for (var i = 0; i < o.Data.Length; i++) Add(start + i, o.Data[i] * level);
        }

        public Synth Through(Filter f)
        {
            for (var i = 0; i < Data.Length; i++) Data[i] = (float)f.Next(Data[i]);
            return this;
        }

        /// <summary>Pushed hard, the way a horn or a loud speaker is.</summary>
        public Synth Drive(double amount)
        {
            var top = Math.Tanh(amount);
            for (var i = 0; i < Data.Length; i++) Data[i] = (float)(Math.Tanh(Data[i] * amount) / top);
            return this;
        }

        /// <summary>The ring of a big hard room: a short gap, then echoes that close up and darken.</summary>
        public Synth Echo(double wet, double seconds = 1.6)
        {
            if (wet <= 0) return this;
            var pre = At(0.018);
            var combs = new[] { 1557, 1617, 1491, 1422, 1277, 1356 };
            var back = new double[Data.Length];
            foreach (var d in combs)
            {
                // Each comb dies away 60 dB in the time asked for, its highs sooner.
                var keep = Math.Pow(10, -3.0 * d / (seconds * Rate));
                var line = new double[d];
                double dark = 0;
                for (int i = 0, k = 0; i < Data.Length; i++, k = (k + 1) % d)
                {
                    var o = line[k];
                    dark += (o - dark) * 0.62;
                    line[k] = (i >= pre ? Data[i - pre] : 0) + dark * keep;
                    back[i] += o / combs.Length;
                }
            }
            foreach (var d in new[] { 225, 556 })
            {
                var line = new double[d];
                for (int i = 0, k = 0; i < back.Length; i++, k = (k + 1) % d)
                {
                    var o = line[k];
                    var v = back[i] + o * 0.5;
                    line[k] = v;
                    back[i] = o - v * 0.5;
                }
            }
            for (var i = 0; i < Data.Length; i++) Data[i] += (float)(back[i] * wet);
            return this;
        }

        /// <summary>Loudest point at this level; ends brought to nothing so it never clicks.</summary>
        public Synth Finish(double peak)
        {
            var most = 1e-9;
            foreach (var v in Data) most = Math.Max(most, Math.Abs(v));
            var g = peak / most;
            var fade = Math.Min(Data.Length / 4, 400);
            for (var i = 0; i < Data.Length; i++)
            {
                var edge = Math.Min(1, (Data.Length - 1 - i) / (double)fade);
                Data[i] = (float)(Data[i] * g * edge);
            }
            return this;
        }

        /// <summary>The last stretch folded into the first, so it plays round and round without a seam.</summary>
        public Synth Loop(double over)
        {
            var n = At(over);
            var o = new Synth((Data.Length - n) / (double)Rate);
            for (var i = 0; i < o.Data.Length; i++)
            {
                var t = i < n ? i / (double)n : 1;
                o.Data[i] = (float)(Data[i] * Math.Sqrt(t) + (i < n ? Data[o.Data.Length + i] * Math.Sqrt(1 - t) : 0));
            }
            return o;
        }
    }

    /// <summary>A two-pole filter.</summary>
    public sealed class Filter
    {
        private readonly double _b0, _b1, _b2, _a1, _a2;
        private double _x1, _x2, _y1, _y2;

        private Filter(double b0, double b1, double b2, double a0, double a1, double a2) =>
            (_b0, _b1, _b2, _a1, _a2) = (b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);

        private static (double Cos, double Alpha) Turn(double f, double q)
        {
            var w = 2 * Math.PI * Math.Min(f, Synth.Rate * 0.45) / Synth.Rate;
            return (Math.Cos(w), Math.Sin(w) / (2 * q));
        }

        public static Filter Low(double f, double q = 0.7)
        {
            var (c, a) = Turn(f, q);
            return new Filter((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a);
        }

        public static Filter High(double f, double q = 0.7)
        {
            var (c, a) = Turn(f, q);
            return new Filter((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + a, -2 * c, 1 - a);
        }

        public static Filter Band(double f, double q = 0.8)
        {
            var (c, a) = Turn(f, q);
            return new Filter(a, 0, -a, 1 + a, -2 * c, 1 - a);
        }

        public double Next(double x)
        {
            var y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            (_x2, _x1, _y2, _y1) = (_x1, x, _y1, y);
            return y;
        }
    }
}
