using System;
using System.Collections.Generic;

namespace HockeyGM.Match.Design
{
    /// <summary>Something to paint with that isn't a plain colour or a gradient of two: a picture, or an SVG file's gradient.</summary>
    public abstract class Brush
    {
        /// <summary>The colour at a point of the brush's own space (0 to 1 each, not multiplied by A).</summary>
        /// <param name="step">How far apart the points asked for are, in that space.</param>
        public abstract (double R, double G, double B, double A) At(double x, double y, double step);
    }

    /// <summary>
    /// A picture somebody brought in (PNG, or SVG painted once), used by a layer as "image.ID". Its space is the layers' 100 x 100
    /// box. The files are kept beside the designs, not in them: a design stays small, and one without its picture is still sound.
    /// </summary>
    public sealed class Picture : Brush
    {
        /// <summary>Pictures are kept this many pixels long at most. The whole mask is painted 2048 across.</summary>
        public const int Largest = 1024;
        public const string Prefix = "image.";

        public readonly int W, H;
        /// <summary>Half the size each time, colours multiplied by how solid they are, so shrinking never brings out what's under see-through parts.</summary>
        private readonly List<(byte[] Pixels, int W, int H)> _levels = new List<(byte[], int, int)>();

        public Picture(Raster r)
        {
            (W, H) = (r.W, r.H);
            var p = new byte[r.Pixels.Length];
            for (var i = 0; i < p.Length; i += 4)
            {
                var a = r.Pixels[i + 3];
                for (var k = 0; k < 3; k++) p[i + k] = (byte)((r.Pixels[i + k] * a + 127) / 255);
                p[i + 3] = a;
            }
            _levels.Add((p, W, H));
            while (Math.Max(_levels[^1].W, _levels[^1].H) > 1) _levels.Add(Half(_levels[^1]));
        }

        /// <summary>Whether a layer's shape names a picture (which may not be on this computer).</summary>
        public static bool Names(string shape)
        {
            if (shape.Length != Prefix.Length + 16 || !shape.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            for (var i = Prefix.Length; i < shape.Length; i++)
                if (!((shape[i] >= '0' && shape[i] <= '9') || (shape[i] >= 'a' && shape[i] <= 'f'))) return false;
            return true;
        }

        private static (byte[], int, int) Half((byte[] Pixels, int W, int H) o)
        {
            int w = Math.Max(1, o.W / 2), h = Math.Max(1, o.H / 2);
            var p = new byte[w * h * 4];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    int x0 = Math.Min(o.W - 1, 2 * x), x1 = Math.Min(o.W - 1, 2 * x + 1), y0 = Math.Min(o.H - 1, 2 * y), y1 = Math.Min(o.H - 1, 2 * y + 1);
                    for (var k = 0; k < 4; k++)
                        p[(y * w + x) * 4 + k] = (byte)((o.Pixels[(y0 * o.W + x0) * 4 + k] + o.Pixels[(y0 * o.W + x1) * 4 + k] + o.Pixels[(y1 * o.W + x0) * 4 + k] + o.Pixels[(y1 * o.W + x1) * 4 + k] + 2) / 4);
                }
            return (p, w, h);
        }

        public override (double R, double G, double B, double A) At(double x, double y, double step)
        {
            // The smallest copy that still has a pixel for every one asked for.
            var skip = step * Math.Max(W, H) / 100;
            var level = 0;
            while (skip >= 2 && level < _levels.Count - 1) (skip, level) = (skip / 2, level + 1);
            var (p, w, h) = _levels[level];
            double u = Math.Max(0, Math.Min(w - 1, x / 100 * w - 0.5)), v = Math.Max(0, Math.Min(h - 1, y / 100 * h - 0.5));
            int x0 = (int)u, y0 = (int)v, x1 = Math.Min(w - 1, x0 + 1), y1 = Math.Min(h - 1, y0 + 1);
            double fx = u - x0, fy = v - y0;
            int a = (y0 * w + x0) * 4, b = (y0 * w + x1) * 4, c = (y1 * w + x0) * 4, d = (y1 * w + x1) * 4;
            double Mix(int k) => (p[a + k] * (1 - fx) + p[b + k] * fx) * (1 - fy) + (p[c + k] * (1 - fx) + p[d + k] * fx) * fy;
            var alpha = Mix(3);
            return alpha <= 0 ? (0, 0, 0, 0) : (Math.Min(1, Mix(0) / alpha), Math.Min(1, Mix(1) / alpha), Math.Min(1, Mix(2) / alpha), alpha / 255);
        }

        /// <summary>Ready to keep: the see-through margins cut off, and no more than <see cref="Largest"/> pixels long.</summary>
        public static Raster Tidy(Raster r)
        {
            int x0 = r.W, y0 = r.H, x1 = -1, y1 = -1;
            for (var y = 0; y < r.H; y++)
                for (var x = 0; x < r.W; x++)
                {
                    if (r.Pixels[(y * r.W + x) * 4 + 3] < 4) continue;
                    (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
                }
            if (x1 < 0) throw new FormatException("there's nothing to see in it");
            int w = x1 - x0 + 1, h = y1 - y0 + 1;
            var k = Math.Min(1, (double)Largest / Math.Max(w, h));
            int tw = Math.Max(1, (int)Math.Round(w * k)), th = Math.Max(1, (int)Math.Round(h * k));
            if ((tw, th) == (r.W, r.H)) return r;
            var o = new Raster(tw, th);
            // Every new pixel is the average of the old ones under it.
            for (var y = 0; y < th; y++)
                for (var x = 0; x < tw; x++)
                {
                    double ax = x0 + (double)x * w / tw, bx = x0 + (double)(x + 1) * w / tw, ay = y0 + (double)y * h / th, by = y0 + (double)(y + 1) * h / th;
                    double red = 0, green = 0, blue = 0, alpha = 0, all = 0;
                    for (var py = (int)ay; py < Math.Min(y1 + 1, Math.Ceiling(by - 1e-9)); py++)
                        for (var px = (int)ax; px < Math.Min(x1 + 1, Math.Ceiling(bx - 1e-9)); px++)
                        {
                            var part = (Math.Min(bx, px + 1) - Math.Max(ax, px)) * (Math.Min(by, py + 1) - Math.Max(ay, py));
                            var i = (py * r.W + px) * 4;
                            var a = part * r.Pixels[i + 3];
                            red += r.Pixels[i] * a;
                            green += r.Pixels[i + 1] * a;
                            blue += r.Pixels[i + 2] * a;
                            alpha += a;
                            all += part;
                        }
                    if (alpha <= 0) continue;
                    var to = (y * tw + x) * 4;
                    o.Pixels[to] = (byte)(red / alpha + 0.5);
                    o.Pixels[to + 1] = (byte)(green / alpha + 0.5);
                    o.Pixels[to + 2] = (byte)(blue / alpha + 0.5);
                    o.Pixels[to + 3] = (byte)(alpha / all + 0.5);
                }
            return o;
        }
    }
}
