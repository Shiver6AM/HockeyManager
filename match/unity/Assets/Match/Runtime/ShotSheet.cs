#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The poses of every shot, as a file anybody can change: the shot studio writes it, <see cref="Shots"/> plays it. Each shot is a
    /// list of moments, and one smooth curve goes through them.
    /// </summary>
    public sealed class ShotSheet
    {
        /// <summary>Numbers in a moment. In order: when; hips turn, out, up, ahead; chest turn, bend, lean; front skate out, up, ahead, turn;
        /// back skate out, up, ahead, turn, toe; top hand out, up, ahead; blade out, up, ahead, free; hands apart, bow; elbows top, low.</summary>
        public const int Width = 28;
        public const int Hips = 1, Chest = 5, Hand = 17, Blade = 20, Free = 23, Spread = 24, Bow = 25, TopElbow = 26, LowElbow = 27;
        private static readonly int[] Parts = { 1, 4, 3, 4, 5, 3, 4, 2, 2 };
        /// <summary>Two moments are at least this far apart: about a frame.</summary>
        public const float Least = 0.012f;

        /// <summary>One shot.</summary>
        public sealed class Shot
        {
            public readonly string Name;
            public readonly List<float[]> Moments = new List<float[]>();
            public Shot(string name) => Name = name;
            public float From => Moments[0][0];
            public float To => Moments[Moments.Count - 1][0];

            /// <summary>Everything about him this many seconds after the puck left.</summary>
            public void At(float t, float[] into)
            {
                var keys = Moments;
                t = Mathf.Clamp(t, From, To);
                var i = 0;
                while (i < keys.Count - 2 && keys[i + 1][0] <= t) i++;
                float[] a = keys[Mathf.Max(0, i - 1)], b = keys[i], c = keys[i + 1], d = keys[Mathf.Min(keys.Count - 1, i + 2)];
                var span = c[0] - b[0];
                var u = (t - b[0]) / span;
                float u2 = u * u, u3 = u2 * u;
                for (var k = 0; k < Width; k++) into[k] = (2 * u3 - 3 * u2 + 1) * b[k] + (u3 - 2 * u2 + u) * span * Slope(a, b, c, k) + (3 * u2 - 2 * u3) * c[k] + (u3 - u2) * span * Slope(b, c, d, k);
                into[0] = t;
            }

            // Through a high or low point the curve is level, so nothing swings past where a moment says it should be.
            private static float Slope(float[] p, float[] q, float[] r, int k)
            {
                if (p == q || q == r) return 0;
                float s0 = (q[k] - p[k]) / (q[0] - p[0]), s1 = (r[k] - q[k]) / (r[0] - q[0]);
                return s0 * s1 <= 0 ? 0 : 2 * s0 * s1 / (s0 + s1);
            }

            /// <summary>The moment at this time, or -1.</summary>
            public int Find(float t) => Moments.FindIndex(m => Mathf.Abs(m[0] - t) < Least);

            /// <summary>The moment at this time; if there isn't one, a new one with him just as he is then.</summary>
            public int Hold(float t)
            {
                t = Mathf.Clamp(t, From, To);
                var at = Find(t);
                if (at >= 0) return at;
                var m = new float[Width];
                At(t, m);
                m[Free] = m[Free] > 0.5f || t > 0 ? 1 : 0;
                at = Moments.FindIndex(x => x[0] > t);
                Moments.Insert(at, m);
                return at;
            }

            /// <summary>Whether a moment can go: not the first or last, and not the one where the puck leaves.</summary>
            public bool CanDrop(int k) => k > 0 && k < Moments.Count - 1 && Mathf.Abs(Moments[k][0]) > 1e-4f;
        }

        public readonly List<Shot> All = new List<Shot>();
        public Shot this[string name] => All.First(s => s.Name == name);

        public static ShotSheet Read(string text)
        {
            var sheet = new ShotSheet();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.StartsWith("shot ", StringComparison.Ordinal))
                {
                    sheet.All.Add(new Shot(line.Substring(5).Trim()));
                    continue;
                }
                var m = line.Replace("|", " ").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
                if (m.Length != Width || m.Any(x => float.IsNaN(x) || Mathf.Abs(x) > 400)) throw new FormatException("a moment has the wrong numbers: " + line);
                if (sheet.All.Count == 0) throw new FormatException("a moment before the first shot");
                var shot = sheet.All[sheet.All.Count - 1];
                if (shot.Moments.Count > 0 && m[0] <= shot.To) throw new FormatException("moments out of order: " + line);
                shot.Moments.Add(m);
            }
            foreach (var name in Shots.Names)
                if (sheet.All.Count(s => s.Name == name && s.Moments.Count >= 3) != 1) throw new FormatException("no " + name + " shot");
            return sheet;
        }

        public string Write()
        {
            var o = new StringBuilder("# Every shot, as moments timed in seconds from when the puck leaves the blade. The shot studio in the game writes this file; Shots reads it.\n# Places are metres: out to his forehand, up, ahead toward the net. Turns are degrees toward his forehand.\n");
            foreach (var s in All)
            {
                o.Append("\nshot ").Append(s.Name).Append("\n# time | hips: turn out up ahead | chest: turn bend lean | front skate: out up ahead turn | back skate: out up ahead turn toe | top hand: out up ahead | blade: out up ahead free | hands apart, bow | elbows: top low\n");
                foreach (var m in s.Moments)
                {
                    var i = 0;
                    o.Append(string.Join(" | ", Parts.Select(n => string.Join(" ", Enumerable.Range(0, n).Select(_ => Math.Round(m[i++], 3).ToString(CultureInfo.InvariantCulture)))))).Append('\n');
                }
            }
            return o.ToString();
        }

        public ShotSheet Copy() => Read(Write());

        // ------------------------------------------------------------------ the owner's own

        /// <summary>Where the shot studio keeps what it's changed.</summary>
        public static string Path => System.IO.Path.Combine(Application.persistentDataPath, "shots.txt");

        /// <summary>The poses made on this computer, if there are any that can be read.</summary>
        public static ShotSheet? Mine()
        {
            try { return File.Exists(Path) ? Read(File.ReadAllText(Path)) : null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or OverflowException)
            {
                Debug.LogWarning($"The shots in {Path} can't be read, so the game's own are used: {e.Message}");
                return null;
            }
        }

        public void Save() => File.WriteAllText(Path, Write());

        /// <summary>Back to the game's own; what was there is kept beside it.</summary>
        public static void Forget()
        {
            if (!File.Exists(Path)) return;
            File.Copy(Path, Path + ".old", true);
            File.Delete(Path);
        }
    }
}
