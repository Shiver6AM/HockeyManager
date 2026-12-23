#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using HockeyGM.Match.Design;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The head every face starts from, the ways a face can differ from it, and the hair that grows on it (People.bytes, which
    /// match/art/build_people.py makes), and working out one man's face from them. That's done once, when he's given his face: what's
    /// drawn after that is a plain mesh, as quick as if everybody had the same one.
    /// </summary>
    internal static class Skull
    {
        /// <summary>Hair as it was grown: the middle line of each strand, the bit of skin each point of it goes with, and how it's to be drawn.</summary>
        internal sealed class Strands
        {
            public int Count, Points;
            public Vector3[] At = null!, Side = null!, Lit = null!;
            public byte[] Column = null!, Own = null!, Long = null!, Bare = null!, Half = null!, Shade = null!, Weights = null!;
            public ushort[] Skin = null!;
        }

        internal sealed class All
        {
            public Vector3[] At = null!, Eyes = null!;
            /// <summary>1 where his helmet hides him whichever way you look, 2 where his mask does.</summary>
            public byte[] Hidden = null!;
            public Color32[] Colour = null!;
            public ushort[] Point = null!;
            public Vector2[] Uv = null!, EyeUv = null!;
            /// <summary>All of it, and three with fewer triangles.</summary>
            public ushort[][] Tris = null!;
            public ushort[] EyeTris = null!;
            public Dictionary<string, int> Shapes = new Dictionary<string, int>();
            public short[] Men = null!, MenEyes = null!, Moves = null!, MovesEyes = null!;
            public (float First, float Step, int Count) Turns, Heights;
            public float[][] Wall = null!, Edge = null!;
            public Dictionary<string, Strands> Hair = new Dictionary<string, Strands>();
        }

        private static All? _all;
        private static Task<All>? _reading;

        /// <summary>
        /// Start unpacking them behind the scenes: nobody should see the game stop for it. Whoever needs one before it's done waits for
        /// what's left.
        /// </summary>
        public static void Warm()
        {
            if (_all != null || _reading != null) return;
            var file = Resources.Load<TextAsset>("People/People");
            if (file == null) throw new InvalidOperationException("No Resources/People/People.bytes: run match/art/build_people.py");
            var bytes = file.bytes;
            Resources.UnloadAsset(file);
#if UNITY_WEBGL && !UNITY_EDITOR
            _all = Read(bytes); // a browser build has no other thread to give it to
#else
            _reading = Task.Run(() => Read(bytes));
#endif
        }

        public static All Data
        {
            get
            {
                if (_all != null) return _all;
                Warm();
                if (_reading != null) (_all, _reading) = (_reading.GetAwaiter().GetResult(), null);
                return _all!;
            }
        }

        // ------------------------------------------------------------------ reading

        private static All Read(byte[] packed)
        {
            using var zip = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
            using var whole = new MemoryStream();
            zip.CopyTo(whole);
            var (b, o) = (whole.GetBuffer(), 0);
            T[] Many<T>(int n) where T : struct
            {
                var a = MemoryMarshal.Cast<byte, T>(new ReadOnlySpan<byte>(b, o, n * Marshal.SizeOf<T>())).ToArray();
                o += n * Marshal.SizeOf<T>();
                return a;
            }
            int Int() => Many<int>(1)[0];
            string Word()
            {
                var n = Int();
                o += n;
                return Encoding.UTF8.GetString(b, o - n, n);
            }
            Vector3[] Places(int n)
            {
                var (low, size, q) = (Many<Vector3>(1)[0], Many<Vector3>(1)[0] / 65535f, Many<ushort>(n * 3));
                var a = new Vector3[n];
                for (var i = 0; i < n; i++) a[i] = new Vector3(low.x + q[i * 3] * size.x, low.y + q[i * 3 + 1] * size.y, low.z + q[i * 3 + 2] * size.z);
                return a;
            }
            Vector3[] Ways(int n)
            {
                var (q, a) = (Many<sbyte>(n * 3), new Vector3[n]);
                for (var i = 0; i < n; i++) a[i] = new Vector3(q[i * 3], q[i * 3 + 1], q[i * 3 + 2]) / 127f;
                return a;
            }
            Vector2[] Spots(int n) => Array.ConvertAll(Many<Color32>(n), c => new Vector2((c.r | c.g << 8) / 65535f, (c.b | c.a << 8) / 65535f));

            if (Int() != 0x3250454C) throw new InvalidDataException("People.bytes isn't the kind this game reads: run match/art/build_people.py");
            var d = new All();
            var points = Int();
            (d.At, d.Hidden, d.Colour) = (Places(points), Many<byte>(points), Many<Color32>(points));
            var corners = Int();
            (d.Point, d.Uv) = (Many<ushort>(corners), Spots(corners));
            d.Tris = new ushort[4][];
            for (var k = 0; k < 4; k++) d.Tris[k] = Many<ushort>(Int() * 3);
            var (eyes, eyeTris) = (Int(), Int());
            (d.Eyes, d.EyeUv, d.EyeTris) = (Places(eyes), Spots(eyes), Many<ushort>(eyeTris * 3));
            var (men, shapes) = (Int(), Int());
            if (men != Look.Faces) throw new InvalidDataException($"{men} faces, and Look.cs has {Look.Faces}");
            for (var i = 0; i < shapes; i++) d.Shapes[Word()] = i;
            (d.Men, d.MenEyes, d.Moves, d.MovesEyes) = (Many<short>(men * points * 3), Many<short>(men * eyes * 3), Many<short>(shapes * points * 3), Many<short>(shapes * eyes * 3));
            var (turns, heights) = (Int(), Int());
            var f = Many<float>(4);
            (d.Turns, d.Heights) = ((f[0], f[1], turns), (f[2], f[3], heights));
            (d.Wall, d.Edge) = (new float[2][], new float[2][]);
            for (var k = 0; k < 2; k++) (d.Wall[k], d.Edge[k]) = (Many<float>(turns * heights), Many<float>(turns));
            for (var left = Int(); left > 0; left--)
            {
                var name = Word();
                var (n, m) = (Int(), Int());
                var all = n * m;
                d.Hair[name] = new Strands
                {
                    Count = n, Points = m, At = Places(all), Column = Many<byte>(n), Own = Many<byte>(n), Long = Many<byte>(n), Bare = Many<byte>(n),
                    Side = Ways(all), Lit = Ways(all), Half = Many<byte>(all), Shade = Many<byte>(all), Skin = Many<ushort>(all), Weights = Many<byte>(all * 2),
                };
            }
            return d;
        }

        // ------------------------------------------------------------------ one man's face

        private const float Unit = 0.001f / 500; // the shapes are kept in five-hundredths of a millimetre
        private const float Up = 1.770f, Out = 0.015f; // the middle of his head on the resting man, as build_people.py has it

        /// <summary>One man's face: where each point of the head has gone for him, and where it goes from there as his face moves.</summary>
        internal sealed class Face
        {
            public string Key = "";
            public People.Hat Hat;
            public Vector3[] At = null!, Normal = null!, Moved = null!, Eyes = null!, EyesNormal = null!;
            /// <summary>Blinking, smiling and scowling.</summary>
            public Vector3[][] Acts = null!;
        }

        public static readonly string[] Acts = { "Blink", "Smile", "Scowl" };

        public static string Key(Look l, People.Hat hat)
        {
            var s = new StringBuilder().Append((int)hat).Append(' ').Append(l.From).Append(' ').Append(l.Toward).Append(' ').Append((int)(l.Blend * 100));
            foreach (var f in l.Face) s.Append(' ').Append((int)Math.Round(f * 100));
            return s.ToString();
        }

        private static void Add(Vector3[] to, short[] moves, int which, float by)
        {
            if (Mathf.Abs(by) < 0.004f) return;
            by *= Unit;
            var (n, x) = (to.Length, which * to.Length * 3);
            var (y, z) = (x + n, x + 2 * n);
            for (var i = 0; i < n; i++)
            {
                to[i].x += moves[x + i] * by;
                to[i].y += moves[y + i] * by;
                to[i].z += moves[z + i] * by;
            }
        }

        /// <summary>His face, worked out. (Safe on any thread.)</summary>
        public static Face Make(Look l, People.Hat hat)
        {
            var d = Data;
            var face = new Face { Key = Key(l, hat), Hat = hat, Moved = new Vector3[d.At.Length], At = (Vector3[])d.At.Clone(), Eyes = (Vector3[])d.Eyes.Clone() };
            void Both(int man, float by)
            {
                Add(face.Moved, d.Men, man, by);
                Add(face.Eyes, d.MenEyes, man, by);
            }
            Both(l.From, 1 - (float)l.Blend);
            Both(l.Toward, (float)l.Blend);
            var shaped = l.Drawn();
            for (var i = 0; i < Look.Shapes.Length; i++)
            {
                if (!d.Shapes.TryGetValue(Look.Shapes[i], out var k)) continue;
                Add(face.Moved, d.Moves, k, (float)shaped[i]);
                Add(face.Eyes, d.MovesEyes, k, (float)shaped[i]);
            }
            for (var i = 0; i < face.At.Length; i++)
            {
                face.At[i] += face.Moved[i];
                if (hat == People.Hat.None) continue;
                // Whatever the size of his head, it's inside what he's wearing.
                var held = Inside(d, face.At[i], hat, 3);
                face.Moved[i] += held - face.At[i];
                face.At[i] = held;
            }
            face.Normal = Normals(d, face.At);
            face.EyesNormal = new Vector3[face.Eyes.Length];
            for (var side = 0; side < 2; side++)
            {
                var (a, n) = (side * face.Eyes.Length / 2, face.Eyes.Length / 2);
                var middle = Vector3.zero;
                for (var i = a; i < a + n; i++) middle += face.Eyes[i];
                middle /= n;
                for (var i = a; i < a + n; i++) face.EyesNormal[i] = (face.Eyes[i] - middle).normalized;
            }
            face.Acts = Array.ConvertAll(Acts, name =>
            {
                var move = new Vector3[d.At.Length];
                if (d.Shapes.TryGetValue(name, out var k)) Add(move, d.Moves, k, 1);
                return move;
            });
            return face;
        }

        /// <summary>A spot kept inside his helmet or mask, this far (mm) from it.</summary>
        internal static Vector3 Inside(All d, Vector3 p, People.Hat hat, float clear)
        {
            var (wall, edge) = (d.Wall[hat == People.Hat.Mask ? 1 : 0], d.Edge[hat == People.Hat.Mask ? 1 : 0]);
            var (x, y, z) = (p.x * 1000, (p.z - Out) * 1000, (p.y - Up) * 1000);
            var t = Mathf.Clamp((Mathf.Atan2(x, y) * Mathf.Rad2Deg - d.Turns.First) / d.Turns.Step, 0, d.Turns.Count - 1.001f);
            var i = (int)t;
            t -= i;
            if (z < Mathf.Lerp(edge[i], edge[i + 1], t)) return p;
            var h = Mathf.Clamp((z - d.Heights.First) / d.Heights.Step, 0, d.Heights.Count - 1.001f);
            var j = (int)h;
            h -= j;
            var n = d.Heights.Count;
            var most = Mathf.Lerp(Mathf.Lerp(wall[i * n + j], wall[i * n + j + 1], h), Mathf.Lerp(wall[(i + 1) * n + j], wall[(i + 1) * n + j + 1], h), t) - clear;
            var r = Mathf.Sqrt(x * x + y * y);
            // It gives a little before it stops.
            const float Give = 4;
            if (r <= most - Give || r < 20) return p;
            var to = Mathf.Max(20, most - Give + Give * (1 - Mathf.Exp(-(r - most + Give) / Give)));
            return new Vector3(p.x * to / r, p.y, Out + (p.z - Out) * to / r);
        }

        internal static Vector3[] Normals(All d, Vector3[] at)
        {
            var (n, t, of) = (new Vector3[at.Length], d.Tris[0], d.Point);
            for (var i = 0; i < t.Length; i += 3)
            {
                var (a, b, c) = (of[t[i]], of[t[i + 1]], of[t[i + 2]]);
                var way = Vector3.Cross(at[b] - at[a], at[c] - at[a]);
                n[a] += way;
                n[b] += way;
                n[c] += way;
            }
            for (var i = 0; i < n.Length; i++)
            {
                var m = n[i].magnitude;
                n[i] = m > 1e-12f ? n[i] / m : Vector3.up;
            }
            return n;
        }

        // ------------------------------------------------------------------ meshes: everything but handing them to the engine

        /// <summary>A mesh worked out, ready to hand over. (That has to be done on the main thread; this needn't.)</summary>
        internal sealed class Sheet
        {
            public Vector3[] At = null!, Normal = null!;
            public Vector4[] Tangent = null!;
            public Vector2[] Uv = null!;
            public Color32[] Colour = null!;
            public int[] Tris = null!;
            public List<(string Name, Vector3[] Move, Vector3[]? Turn)> Acts = new List<(string, Vector3[], Vector3[]?)>();
        }

        /// <param name="lod">0 is all of it; 1 to 3 fewer triangles each time.</param>
        public static Sheet HeadOf(Face f, int lod)
        {
            var d = Data;
            var hid = f.Hat == People.Hat.None ? 0 : f.Hat == People.Hat.Mask ? 2 : 1;
            var (all, use) = (d.Tris[lod], new int[d.Point.Length]);
            Array.Fill(use, -1);
            var (tris, corners) = (new List<int>(all.Length), new List<int>());
            for (var i = 0; i < all.Length; i += 3)
            {
                if (hid != 0 && (d.Hidden[d.Point[all[i]]] & d.Hidden[d.Point[all[i + 1]]] & d.Hidden[d.Point[all[i + 2]]] & hid) != 0) continue; // nobody can see it
                for (var k = 0; k < 3; k++)
                {
                    var c = all[i + k];
                    if (use[c] < 0)
                    {
                        use[c] = corners.Count;
                        corners.Add(c);
                    }
                    tris.Add(use[c]);
                }
            }
            var n = corners.Count;
            var s = new Sheet { At = new Vector3[n], Normal = new Vector3[n], Uv = new Vector2[n], Colour = new Color32[n], Tangent = new Vector4[n], Tris = tris.ToArray() };
            for (var i = 0; i < n; i++)
            {
                var c = corners[i];
                var p = d.Point[c];
                (s.At[i], s.Normal[i], s.Uv[i], s.Colour[i]) = (f.At[p], f.Normal[p], d.Uv[c], d.Colour[p]);
            }
            // Which way across the picture runs on his skin, for its fine lines.
            var (across, up) = (new Vector3[n], new Vector3[n]);
            for (var i = 0; i < s.Tris.Length; i += 3)
            {
                var (a, b, c) = (s.Tris[i], s.Tris[i + 1], s.Tris[i + 2]);
                var (e1, e2, u1, u2) = (s.At[b] - s.At[a], s.At[c] - s.At[a], s.Uv[b] - s.Uv[a], s.Uv[c] - s.Uv[a]);
                var det = u1.x * u2.y - u2.x * u1.y;
                if (Mathf.Abs(det) < 1e-12f) continue;
                var (x, y) = ((e1 * u2.y - e2 * u1.y) / det, (e2 * u1.x - e1 * u2.x) / det);
                foreach (var k in new[] { a, b, c }) (across[k], up[k]) = (across[k] + x, up[k] + y);
            }
            for (var i = 0; i < n; i++)
            {
                var t = (across[i] - s.Normal[i] * Vector3.Dot(s.Normal[i], across[i])).normalized;
                s.Tangent[i] = new Vector4(t.x, t.y, t.z, Vector3.Dot(Vector3.Cross(s.Normal[i], t), up[i]) < 0 ? -1 : 1);
            }
            if (lod > 1) return s;
            for (var k = 0; k < Acts.Length; k++)
            {
                var to = new Vector3[f.At.Length];
                for (var i = 0; i < to.Length; i++) to[i] = f.At[i] + f.Acts[k][i];
                var then = Normals(d, to);
                var (move, turn) = (new Vector3[n], new Vector3[n]);
                for (var i = 0; i < n; i++)
                {
                    var p = d.Point[corners[i]];
                    (move[i], turn[i]) = (f.Acts[k][p], then[p] - f.Normal[p]);
                }
                s.Acts.Add((Acts[k], move, turn));
            }
            return s;
        }

        public static Sheet EyesOf(Face f)
        {
            var d = Data;
            var n = f.Eyes.Length;
            var s = new Sheet { At = f.Eyes, Normal = f.EyesNormal, Uv = d.EyeUv, Colour = new Color32[n], Tangent = new Vector4[n], Tris = Array.ConvertAll(d.EyeTris, t => (int)t) };
            Array.Fill(s.Tangent, new Vector4(1, 0, 0, 1));
            return s;
        }

        /// <summary>A haircut, beard, brows or lashes on this face.</summary>
        /// <param name="keep">One in this many of the strands, each as much wider as makes up for most of it.</param>
        /// <param name="gone">How much has gone (0 to 1): of his hair, from the front back; of his brows, from their edges in.</param>
        /// <param name="acts">Which of what his face does moves these.</param>
        public static Sheet HairOf(Face f, string name, int keep, float gone, params string[] acts)
        {
            var d = Data;
            var h = d.Hair[name];
            var rows = keep > 1 && h.Points > 5 ? 2 : 1; // from far off, every other point of it will do
            var m = (h.Points - 1 + rows - 1) / rows + 1;
            var (wider, use) = (Mathf.Pow(keep, 0.63f), new List<int>(h.Count / keep + 1));
            for (var i = 0; i < h.Count; i += keep) if (gone <= 0 || h.Bare[i] >= (gone + 0.14f * h.Own[i] / 255) * 255) use.Add(i); // (not to a line)
            var (n, moves) = (use.Count * m * 2, Array.ConvertAll(acts, a => f.Acts[Array.IndexOf(Acts, a)]));
            var s = new Sheet { At = new Vector3[n], Normal = new Vector3[n], Uv = new Vector2[n], Colour = new Color32[n], Tangent = new Vector4[n], Tris = new int[use.Count * (m - 1) * 6] };
            foreach (var a in acts) s.Acts.Add((a, new Vector3[n], null));
            var (tris, points, held) = (d.Tris[0], d.Point, f.Hat != People.Hat.None);
            var line = new Vector3[m];
            var (v, q) = (0, 0);
            foreach (var i in use)
            {
                var flip = h.Column[i] >= 8;
                var column = h.Column[i] % 8;
                var (left, right) = ((column + (flip ? 0.97f : 0.03f)) / 8, (column + (flip ? 0.03f : 0.97f)) / 8);
                var first = v;
                for (var j = 0; j < m; j++)
                {
                    var r = i * h.Points + Mathf.Min(j * rows, h.Points - 1);
                    var t = h.Skin[r] * 3;
                    var (a, b, c) = (points[tris[t]], points[tris[t + 1]], points[tris[t + 2]]);
                    // (The triangles are kept last corner first, so that they face out here; the hair was tied to them before that.)
                    var (wb, wa) = (h.Weights[r * 2] / 255f, h.Weights[r * 2 + 1] / 255f);
                    var wc = 1 - wa - wb;
                    line[j] = h.At[r] + f.Moved[a] * wa + f.Moved[b] * wb + f.Moved[c] * wc;
                    if (held) line[j] = Inside(d, line[j], f.Hat, 4);
                    var (side, half) = (h.Side[r], h.Half[r] * (0.0125f / 255) * wider);
                    (s.At[v], s.At[v + 1]) = (line[j] - side * half, line[j] + side * half);
                    (s.Normal[v], s.Normal[v + 1]) = ((h.Lit[r] - side * 0.45f).normalized, (h.Lit[r] + side * 0.45f).normalized);
                    var along = Mathf.Min(j * rows, h.Points - 1) / (h.Points - 1f);
                    (s.Uv[v], s.Uv[v + 1]) = (new Vector2(left, along), new Vector2(right, along));
                    s.Colour[v] = s.Colour[v + 1] = new Color32(h.Own[i], (byte)(along * 255), h.Shade[r], h.Long[i]);
                    for (var k = 0; k < moves.Length; k++) s.Acts[k].Move[v] = s.Acts[k].Move[v + 1] = moves[k][a] * wa + moves[k][b] * wb + moves[k][c] * wc;
                    v += 2;
                }
                for (var j = 0; j < m; j++)
                {
                    var way = (line[Mathf.Min(j + 1, m - 1)] - line[Mathf.Max(j - 1, 0)]).normalized;
                    s.Tangent[first + j * 2] = s.Tangent[first + j * 2 + 1] = new Vector4(way.x, way.y, way.z, 1);
                    if (j == m - 1) break;
                    var at = first + j * 2;
                    (s.Tris[q], s.Tris[q + 1], s.Tris[q + 2], s.Tris[q + 3], s.Tris[q + 4], s.Tris[q + 5]) = (at, at + 3, at + 1, at, at + 2, at + 3);
                    q += 6;
                }
            }
            return s;
        }
    }
}
