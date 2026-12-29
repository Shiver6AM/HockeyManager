#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The flow of a stride. A leg isn't taken from pose to pose: the tables in <see cref="SkaterMotion"/> say roughly where it goes,
    /// and what he skates is the few slow waves that run through that, so nothing in it starts or stops short. The rest of him follows
    /// from the legs, each part a little after the one that moves it: his weight goes over the skate he's gliding on, his hips turn
    /// with the leg that's pushing, his shoulders turn against them, and his arms swing from his shoulders. No two men do it quite
    /// alike, and nor does he do it quite the same twice.
    /// </summary>
    public sealed partial class SkaterMotion
    {
        /// <summary>When the left leg is out as far as it goes, in strides of the clock; the right is half a stride later.</summary>
        private const float Pushed = 0.59f;
        /// <summary>When his weight is furthest over the left skate.</summary>
        private const float Riding = 0.27f;
        /// <summary>How long after his hips his shoulders turn, and his arms after those.</summary>
        private const float ShouldersLate = 0.05f, ArmsLate = 0.08f;

        /// <summary>One leg's way round, as waves: the slow ones whole, the quicker ones less.</summary>
        private sealed class Cycle
        {
            private const int Of = 96, Parts = 5;
            private static readonly float[] Kept = { 1, 1, 0.80f, 0.40f };
            private readonly float[,] _cos = new float[Kept.Length, Parts], _sin = new float[Kept.Length, Parts];
            private readonly float _off, _down, _high, _early;

            public Cycle(float[,] keys)
            {
                for (var n = 0; n < Of; n++)
                {
                    var l = SkaterMotion.At(keys, n / (float)Of);
                    for (var w = 0; w < Kept.Length; w++)
                    {
                        var turn = 2 * Mathf.PI * w * n / Of;
                        var share = Kept[w] * (w == 0 ? 1f : 2f) / Of;
                        for (var part = 0; part < Parts; part++)
                        {
                            var v = part switch { 0 => l.Side, 1 => l.Fore, 2 => l.Out, 3 => l.Toe, _ => l.Load };
                            _cos[w, part] += v * Mathf.Cos(turn) * share;
                            _sin[w, part] += v * Mathf.Sin(turn) * share;
                        }
                    }
                }
                // Off the ice is one rise and fall between where it leaves and where it sets down.
                var count = keys.GetLength(0);
                var top = 0;
                for (var k = 0; k < count; k++)
                    if (keys[k, 3] > keys[top, 3]) top = k;
                _high = keys[top, 3];
                if (_high <= 0) return;
                int first = top, last = top;
                while (first > 0 && keys[first, 3] > 0) first--;
                while (last < count && keys[last, 3] > 0) last++;
                _off = keys[first, 0];
                _down = last < count ? keys[last, 0] : 1;
                _early = Mathf.Log(0.5f) / Mathf.Log(Mathf.Clamp((keys[top, 0] - _off) / (_down - _off), 0.40f, 0.62f));
            }

            public Leg At(float p)
            {
                p -= Mathf.Floor(p);
                float side = _cos[0, 0], fore = _cos[0, 1], out_ = _cos[0, 2], toe = _cos[0, 3], load = _cos[0, 4];
                for (var w = 1; w < Kept.Length; w++)
                {
                    float c = Mathf.Cos(2 * Mathf.PI * w * p), s = Mathf.Sin(2 * Mathf.PI * w * p);
                    side += _cos[w, 0] * c + _sin[w, 0] * s;
                    fore += _cos[w, 1] * c + _sin[w, 1] * s;
                    out_ += _cos[w, 2] * c + _sin[w, 2] * s;
                    toe += _cos[w, 3] * c + _sin[w, 3] * s;
                    load += _cos[w, 4] * c + _sin[w, 4] * s;
                }
                var lift = 0f;
                if (_high > 0 && p > _off && p < _down)
                {
                    lift = Mathf.Sin(Mathf.PI * Mathf.Pow((p - _off) / (_down - _off), _early));
                    lift *= lift * _high;
                }
                return new Leg { Side = side, Fore = fore, Lift = lift, Out = out_, Toe = Mathf.Max(0, toe), Load = Mathf.Clamp01(load) };
            }
        }

        private static readonly Cycle Strides = new Cycle(Stride), Sprints = new Cycle(Sprint), Dashes = new Cycle(Dash),
            Outsides = new Cycle(CrossOutside), Insides = new Cycle(CrossInside), CCuts = new Cycle(CCut),
            BackOutsides = new Cycle(BackOutside), BackInsides = new Cycle(BackInside);

        /// <summary>How fast each weight is changing, so that it comes in and goes out gently.</summary>
        private readonly float[] _flow = new float[16];

        /// <summary>A weight on its way to somewhere: it gathers speed and loses it again, about <paramref name="lag"/> seconds behind.</summary>
        private float Flow(int k, float now, float to, float lag, float dt) => Mathf.SmoothDamp(now, to, ref _flow[k], lag, float.PositiveInfinity, dt);

        /// <summary>How hard he's striding just now, as his upper body has it, and how still he keeps that for the puck.</summary>
        private float _beat, _quiet = 1, _pushing;

        /// <summary>1 when the clock is at <paramref name="peak"/>, -1 half a stride away.</summary>
        private float Wave(float peak) => Mathf.Cos((_clock - peak) * 2 * Mathf.PI);

        /// <summary>An arm: furthest forward as the leg on its own side is furthest back, behind him as that leg comes through.</summary>
        private float Swing(float side) => Wave(Pushed + ArmsLate + (side < 0 ? 0 : 0.5f));

        // ---- never quite still ----

        /// <summary>Seconds he has been about, how much of him has nothing to do just now (0 to 1), and how far forward his trunk is on its own account.</summary>
        private float _life, _rest, _trunk;

        /// <summary>-1 to 1, slowly, about this many seconds to and fro: two waves that never come round together again, and no two men's alike.</summary>
        private float Drift(float every, float from) =>
            0.6f * Mathf.Sin(2 * Mathf.PI * _life / every + from + _from1) + 0.4f * Mathf.Sin(2 * Mathf.PI * _life / (0.618f * every) + 2.1f * from + _from2);

        /// <summary>His chest as he breathes, -1 to 1.</summary>
        private float Breath => Mathf.Sin(2 * Mathf.PI * _life / 3.1f + _from2);

        // ---- his own way of skating ----

        private bool _own;
        private float _long = 1, _broad = 1, _quickly = 1, _loosely = 1, _bent, _from1, _from2;

        /// <summary>His own stride, the same for him every night: longer or shorter, wider or narrower, busier or stiller, more bent over or less.</summary>
        public void Own(string who)
        {
            var seed = 2166136261u;
            foreach (var c in who) seed = (seed ^ c) * 16777619u;
            float Next(float least, float most)
            {
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                return Mathf.Lerp(least, most, (seed >> 8) / 16777216f);
            }
            for (var n = 0; n < 4; n++) Next(0, 1);
            _own = true;
            (_long, _broad, _quickly, _loosely, _bent) = (Next(0.90f, 1.06f), Next(0.90f, 1.10f), Next(0.95f, 1.06f), Next(0.70f, 1.25f), Next(-3, 3));
            (_from1, _from2) = (Next(0, 6), Next(0, 6));
        }

        /// <summary>-1 to 1: this stride against his others. It wanders over a few strides, so one's a little longer, the next a little less.</summary>
        private float Wander(float from) => !_own ? 0 : 0.6f * Mathf.Sin(1.45f * _clock + from) + 0.4f * Mathf.Sin(2.33f * _clock + 2 * from);
    }
}
