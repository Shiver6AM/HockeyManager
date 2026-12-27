#nullable enable
using System;
using UnityEngine;
using Unity.Collections;

namespace HockeyGM.Game
{
    /// <summary>
    /// What things feel like, as pictures of slopes and heights that repeat: knit, nylon, leather, folds in cloth, skate marks
    /// in ice, smudges on glass. They're worked out once when they're first wanted, so there are no picture files to keep.
    /// </summary>
    public static class Feel
    {
        private static Texture2D? _twill, _knit, _rib, _nylon, _leather, _folds, _cuts, _marks;

        /// <summary>Tackle twill, what numbers are cut from: fine cords running up at an angle.</summary>
        public static Texture2D Twill => _twill != null ? _twill : _twill = Slopes("Twill", 128, (x, y) =>
        {
            var cord = Mathf.Abs(Mathf.Sin((x * 6 + y * 6) * Mathf.PI));
            return Mathf.Pow(cord, 0.7f) * 1.2f - 0.7f + 0.22f * Mathf.Cos((x - y) * 12 * 2 * Mathf.PI) * cord;
        });

        /// <summary>A hockey sweater: loops in rows, with a small hole between every four.</summary>
        public static Texture2D Knit => _knit != null ? _knit : _knit = Slopes("Knit", 128, (x, y) =>
        {
            // Four holes across and down, every other row moved over.
            var row = Mathf.Floor(y * 4);
            var u = (x * 4 + (row % 2 == 0 ? 0 : 0.5f)) % 1 - 0.5f;
            var v = y * 4 % 1 - 0.5f;
            // A pinhole, not a dimple: small, taller than it's wide, with the cloth flat between them.
            var hole = Mathf.Exp(-Mathf.Pow(u * u * 26 + v * v * 13, 1.6f));
            var wales = 0.20f * Mathf.Abs(Mathf.Sin(x * 12 * Mathf.PI)) + 0.10f * Mathf.Cos(y * 12 * 2 * Mathf.PI + 2.4f * Mathf.Sin(x * 24 * Mathf.PI));
            return 0.25f + wales - 1.2f * hole;
        });

        /// <summary>A sock: ribs up and down.</summary>
        public static Texture2D Rib => _rib != null ? _rib : _rib = Slopes("Rib", 128, (x, y) =>
            Mathf.Pow(Mathf.Abs(Mathf.Sin(x * 4 * Mathf.PI)), 0.6f) * 1.4f - 0.8f + 0.16f * Mathf.Cos(y * 16 * 2 * Mathf.PI));

        /// <summary>Pants and pad covers: a tight basket weave.</summary>
        public static Texture2D Nylon => _nylon != null ? _nylon : _nylon = Slopes("Nylon", 128, (x, y) =>
        {
            int i = (int)(x * 8), j = (int)(y * 8);
            var over = (i + j) % 2 == 0;
            float u = x * 8 % 1 * Mathf.PI, v = y * 8 % 1 * Mathf.PI;
            return (over ? Mathf.Sin(u) * (0.6f + 0.4f * Mathf.Sin(v)) : Mathf.Sin(v) * (0.6f + 0.4f * Mathf.Sin(u))) * 1.4f - 0.8f;
        });

        /// <summary>Gloves, boots and pads: grain, with creases between the pebbles.</summary>
        public static Texture2D Leather => _leather != null ? _leather : _leather = Slopes("Leather", 256, (x, y) =>
        {
            var (near, next) = Cells(x + 0.01f * Noise(x, y, 6, 3), y + 0.01f * Noise(x, y, 6, 9), 22, 5);
            return Mathf.Clamp01((next - near) * 2.2f) * 1.3f - 0.8f + 0.25f * Noise(x, y, 40, 4);
        });

        /// <summary>
        /// Cloth hanging loose: long soft creases, mostly up and down and pulled to one side here and there, sharp at the top and wide between.
        /// </summary>
        public static Texture2D Folds => _folds != null ? _folds : _folds = Slopes("Folds", 256, (x, y) =>
        {
            float bx = x + 0.10f * Noise(x, y, 2, 21) + 0.03f * Noise(x, y, 5, 22), by = y + 0.10f * Noise(x, y, 2, 23);
            var h = 0f;
            h += 0.62f * Crease(Noise2(bx, by, 5, 2, 31));
            h += 0.34f * Crease(Noise2(bx, by, 9, 4, 32));
            h += 0.16f * Noise2(bx, by, 13, 9, 33);
            return h - 0.35f;
        });

        private static float Crease(float n) => 1 - Mathf.Sqrt(n * n * 5 + 0.02f);

        /// <summary>A period's worth of skating: thin curved cuts, thick where someone stopped.</summary>
        public static Texture2D Cuts
        {
            get
            {
                if (_cuts != null) return _cuts;
                const int n = 2048;
                var deep = new float[n * n];
                var rng = new System.Random(11);
                void Cut(double x, double y, double a, double bend, int len, float depth, int wide)
                {
                    for (var i = 0; i < len; i++)
                    {
                        var d = depth * Mathf.Sin(Mathf.PI * i / len);
                        for (var w = 0; w < wide; w++)
                        {
                            var j = (((int)(y + w * Math.Cos(a)) & (n - 1)) * n) + ((int)(x - w * Math.Sin(a)) & (n - 1));
                            deep[j] = Mathf.Max(deep[j], d);
                        }
                        (x, y, a) = (x + Math.Cos(a), y + Math.Sin(a), a + bend);
                    }
                }
                double R() => rng.NextDouble();
                for (var k = 0; k < 5200; k++) Cut(R() * n, R() * n, R() * 2 * Math.PI, (R() - 0.5) * 0.012, 60 + rng.Next(520), 0.12f + 0.45f * (float)(R() * R()), 1);
                // Stops: a dozen short scrapes side by side.
                for (var k = 0; k < 90; k++)
                {
                    double x = R() * n, y = R() * n, a = R() * 2 * Math.PI;
                    for (var i = 0; i < 14; i++) Cut(x + (R() - 0.5) * 60, y + (R() - 0.5) * 60, a + (R() - 0.5) * 0.12, 0, 24 + rng.Next(50), 0.25f + 0.4f * (float)R(), 2);
                }
                var px = new Color32[n * n];
                byte B(float v) => (byte)Mathf.Clamp(127.5f + 127.5f * v, 0, 255);
                for (var y = 0; y < n; y++)
                    for (var x = 0; x < n; x++)
                    {
                        float at = deep[y * n + x], r = deep[y * n + ((x + 1) & (n - 1))], u = deep[((y + 1) & (n - 1)) * n + x];
                        px[y * n + x] = new Color32(B(at - r), B(at - u), B(at), 255);
                    }
                _cuts = Made(new Texture2D(n, n, TextureFormat.RGBA32, true, true), "Cuts");
                _cuts.SetPixels32(px);
                _cuts.Apply(true, true);
                return _cuts;
            }
        }

        /// <summary>The glass after warm-up: scuffs from pucks, and smears.</summary>
        public static Texture2D Marks
        {
            get
            {
                if (_marks != null) return _marks;
                const int n = 512;
                var v = new float[n * n];
                for (var y = 0; y < n; y++)
                    for (var x = 0; x < n; x++)
                    {
                        float u = x / (float)n, w = y / (float)n;
                        v[y * n + x] = 0.30f * Mathf.Clamp01(Noise(u, w, 4, 51) + 0.3f * Noise(u, w, 14, 52)) * Mathf.Clamp01(0.5f + Noise2(u, w, 40, 6, 53));
                    }
                var rng = new System.Random(3);
                for (var k = 0; k < 26; k++)
                {
                    double x = rng.NextDouble() * n, y = rng.NextDouble() * n, a = rng.NextDouble() * Math.PI;
                    var len = 6 + rng.Next(26);
                    for (var i = 0; i < len; i++, x += Math.Cos(a), y += Math.Sin(a))
                        for (var d = 0; d < 9; d++) v[(((int)y + d / 3) & (n - 1)) * n + (((int)x + d % 3) & (n - 1))] = 0.55f;
                }
                _marks = Made(new Texture2D(n, n, TextureFormat.R8, true, true), "Marks");
                var px = new byte[n * n];
                for (var i = 0; i < px.Length; i++) px[i] = (byte)(255 * Mathf.Clamp01(v[i]));
                _marks.SetPixelData(px, 0);
                _marks.Apply(true, true);
                return _marks;
            }
        }

        private static Texture2D Made(Texture2D t, string name)
        {
            (t.name, t.wrapMode, t.filterMode, t.anisoLevel, t.hideFlags) = (name, TextureWrapMode.Repeat, FilterMode.Trilinear, 8, HideFlags.HideAndDontSave);
            return t;
        }

        /// <summary>A height, about -1 to 1, over a square that repeats, as its slopes (heights per square) and itself.</summary>
        private static Texture2D Slopes(string name, int n, Func<float, float, float> height)
        {
            var h = new float[n * n];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++) h[y * n + x] = height((x + 0.5f) / n, (y + 0.5f) / n);
            var t = Made(new Texture2D(n, n, TextureFormat.RGBAHalf, true, true), name);
            var px = new NativeArray<ushort>(n * n * 4, Allocator.Temp);
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    float At(int i, int j) => h[(j + n) % n * n + (i + n) % n];
                    var k = 4 * (y * n + x);
                    px[k] = Mathf.FloatToHalf((At(x + 1, y) - At(x - 1, y)) * n / 2);
                    px[k + 1] = Mathf.FloatToHalf((At(x, y + 1) - At(x, y - 1)) * n / 2);
                    px[k + 2] = Mathf.FloatToHalf(At(x, y));
                }
            t.SetPixelData(px, 0);
            t.Apply(true, true);
            px.Dispose();
            return t;
        }

        // ---- noise that repeats over a square

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                var h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
            }
        }

        /// <summary>Smooth noise, -1 to 1, with this many bumps across the square.</summary>
        private static float Noise(float x, float y, int cells, int seed) => Noise2(x, y, cells, cells, seed);

        private static float Noise2(float x, float y, int across, int up, int seed)
        {
            x *= across;
            y *= up;
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
            float u = x - i, v = y - j;
            float G(int a, int b, float dx, float dy)
            {
                var turn = Hash(((a % across) + across) % across, ((b % up) + up) % up, seed) * 2 * Mathf.PI;
                return Mathf.Cos(turn) * dx + Mathf.Sin(turn) * dy;
            }
            float su = u * u * u * (u * (u * 6 - 15) + 10), sv = v * v * v * (v * (v * 6 - 15) + 10);
            return 1.5f * Mathf.Lerp(Mathf.Lerp(G(i, j, u, v), G(i + 1, j, u - 1, v), su), Mathf.Lerp(G(i, j + 1, u, v - 1), G(i + 1, j + 1, u - 1, v - 1), su), sv);
        }

        /// <summary>How far the nearest and the next of scattered points are, in cells.</summary>
        private static (float Near, float Next) Cells(float x, float y, int cells, int seed)
        {
            x *= cells;
            y *= cells;
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
            float near = 9, next = 9;
            for (var b = -1; b <= 1; b++)
                for (var a = -1; a <= 1; a++)
                {
                    int p = ((i + a) % cells + cells) % cells, q = ((j + b) % cells + cells) % cells;
                    float dx = i + a + Hash(p, q, seed) - x, dy = j + b + Hash(p, q, seed + 1) - y;
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d < near) (near, next) = (d, near);
                    else if (d < next) next = d;
                }
            return (near, next);
        }
    }
}
