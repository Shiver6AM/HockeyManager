#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Match.Rink;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game
{
    /// <summary>
    /// The building around the rink: two decks of seats with a level of suites and a ribbon of lights between them, the crowd
    /// (more than half in the home team's colours), and the roof with its lamps and banners. Built once; a new game only
    /// changes colours. The people move in the crowd shader, so they cost nothing here.
    /// </summary>
    public sealed class ArenaView : MonoBehaviour
    {
        /// <summary>A deck of seats: where it starts (metres out from the boards, and up), and its steps.</summary>
        private readonly struct Deck
        {
            public readonly int Rows;
            public readonly float Out, Up, Deep, Rise;
            public Deck(int rows, float out_, float up, float deep, float rise) => (Rows, Out, Up, Deep, Rise) = (rows, out_, up, deep, rise);
            public float Back => Out + Rows * Deep;
            public float Top => Up + Rows * Rise;
        }

        private static readonly Deck Lower = new Deck(15, 3.4f, 0.7f, 0.85f, 0.45f), Upper = new Deck(11, 17.3f, 11.1f, 0.85f, 0.60f);
        private const float SeatWidth = 0.56f, Aisle = 0.62f, Roof = 25;
        /// <summary>Light in the stands, of what falls on the ice.</summary>
        private const float Dim = 0.42f;

        private static readonly int Colours = Shader.PropertyToID("_CrowdColours"), Mood = Shader.PropertyToID("_CrowdMood"), Slide = Shader.PropertyToID("_BaseMap_ST");

        // Coats and shirts for everyone not in a team's.
        private static readonly Color[] Neutral =
        {
            new Color(0.75f, 0.75f, 0.78f), new Color(0.10f, 0.11f, 0.14f), new Color(0.30f, 0.34f, 0.42f), new Color(0.48f, 0.38f, 0.30f),
        };
        private static readonly Color[] Skins =
        {
            new Color(0.88f, 0.69f, 0.58f), new Color(0.80f, 0.59f, 0.46f), new Color(0.62f, 0.43f, 0.32f), new Color(0.40f, 0.27f, 0.20f),
        };
        private static readonly Color[] Hairs =
        {
            new Color(0.10f, 0.08f, 0.07f), new Color(0.24f, 0.16f, 0.10f), new Color(0.48f, 0.34f, 0.18f), new Color(0.55f, 0.54f, 0.53f), new Color(0.13f, 0.13f, 0.15f),
        };

        private Material? _ribbon, _banner, _crest;
        private float _time, _up;

        /// <summary>How many people came.</summary>
        public int People { get; private set; }

        /// <summary>The home crowd on its feet: 0 sits, 1 jumps.</summary>
        public void Cheer(float cheer, float dt)
        {
            _time += dt;
            _up = Mathf.Lerp(_up, Mathf.InverseLerp(0.25f, 0.8f, cheer), 1 - Mathf.Exp(-6 * dt));
            Shader.SetGlobalVector(Mood, new Vector4(_up, _time, 0, 1));
            _ribbon?.SetVector(Slide, new Vector4(1, 1, -_time * 0.12f, 0)); // round and round
        }

        public static ArenaView Build(Transform parent)
        {
            var go = new GameObject("Arena");
            go.transform.SetParent(parent, false);
            var a = go.AddComponent<ArenaView>();
            a.Bowl();
            a.Suites();
            a.Rafters();
            Paint(Neutral[0], Neutral[1], Neutral[2]);
            a.Cheer(0, 0);
            return a;
        }

        /// <summary>Dress the building: the crowd mostly in the home team's colours, some in the visitors', and the home team's words and crest about it.</summary>
        public void Dress(Color home, Color homeTrim, Color away, TeamDesign? design = null, Texture? words = null)
        {
            Paint(home, homeTrim, away);
            if (words != null)
            {
                words.wrapModeU = TextureWrapMode.Repeat; // it goes round the building
                _ribbon?.SetTexture("_BaseMap", words);
            }
            _banner?.SetColor("_BaseColor", home * 0.8f);
            if (design != null) _crest?.SetTexture("_BaseMap", Designs.Logo(design));
        }

        private static void Paint(Color home, Color trim, Color away)
        {
            var c = new Vector4[8];
            var shirts = new[] { home, home, trim, away, Neutral[0], Neutral[1], Neutral[2], Neutral[3] };
            // (Cloth in poor light: never as strong as the jerseys on the ice.)
            for (var i = 0; i < c.Length; i++) c[i] = Color.Lerp(shirts[i], Color.gray, 0.22f).linear * 0.9f;
            Shader.SetGlobalVectorArray(Colours, c);
        }

        // ------------------------------------------------------------------ shapes with the crowd's extra numbers

        /// <summary>A mesh for the crowd shader: every corner with its normal, its colour, and whose it is.</summary>
        private sealed class Heap
        {
            private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            private readonly List<Color> _c = new List<Color>();
            private readonly List<Vector4> _who = new List<Vector4>();
            private readonly List<int> _t = new List<int>();

            public int Put(Vector3 at, Vector3 normal, Color c, Vector4 who)
            {
                _v.Add(at);
                _n.Add(normal);
                _c.Add(c);
                _who.Add(who);
                return _v.Count - 1;
            }

            /// <summary>Three corners, wound to be seen from the side their normals point to.</summary>
            public void Tri(int a, int b, int c)
            {
                if (Vector3.Dot(Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]), _n[a] + _n[b] + _n[c]) < 0) (b, c) = (c, b);
                _t.Add(a);
                _t.Add(b);
                _t.Add(c);
            }

            public void Quad(int a, int b, int c, int d)
            {
                Tri(a, b, c);
                Tri(a, c, d);
            }

            /// <summary>A flat piece of the building.</summary>
            public void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color colour)
            {
                colour.a = 0;
                Quad(Put(a, normal, colour, Fixed), Put(b, normal, colour, Fixed), Put(c, normal, colour, Fixed), Put(d, normal, colour, Fixed));
            }

            public static readonly Vector4 Fixed = new Vector4(9, 0, 0, 0);

            /// <summary>A block standing on <paramref name="at"/>, seen from above and all round.</summary>
            public void Block(Vector3 at, Vector3 side, Vector3 back, float tall, Color colour)
            {
                var up = Vector3.up * tall;
                Flat(at - side - back + up, at + side - back + up, at + side + back + up, at - side + back + up, Vector3.up, colour);
                Flat(at - side - back, at + side - back, at + side - back + up, at - side - back + up, -back.normalized, colour);
                Flat(at - side + back, at + side + back, at + side + back + up, at - side + back + up, back.normalized, colour);
                Flat(at - side - back, at - side + back, at - side + back + up, at - side - back + up, -side.normalized, colour);
                Flat(at + side - back, at + side + back, at + side + back + up, at + side - back + up, side.normalized, colour);
            }

            public void Spawn(string name, Transform parent, Material? m)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetColors(_c);
                mesh.SetUVs(0, _who);
                mesh.SetTriangles(_t, 0);
                var b = mesh.bounds;
                b.Expand(2.5f); // room to jump
                mesh.bounds = b;
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                if (m != null) r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                mesh.UploadMeshData(true);
            }
        }

        // ------------------------------------------------------------------ the bowl

        /// <summary>One straight or one corner of the bowl, cut into sections by the stairs.</summary>
        private readonly struct Side
        {
            public readonly Vector3 From, To; // on the boards, for a straight one
            public readonly Vector3 Centre;
            public readonly float Start;      // degrees, for a corner
            public readonly bool Corner;
            public readonly int Sections;

            public Side(Vector3 from, Vector3 to, int sections) => (From, To, Centre, Start, Corner, Sections) = (from, to, Vector3.zero, 0, false, sections);
            public Side(Vector3 centre, float start, int sections) => (From, To, Centre, Start, Corner, Sections) = (Vector3.zero, Vector3.zero, centre, start, true, sections);

            /// <summary>The place this far along it (0 to 1) and this far out from the boards, and the way out.</summary>
            public (Vector3 At, Vector3 Out) Place(float along, float out_)
            {
                if (!Corner)
                {
                    var way = (To - From).normalized;
                    var o = new Vector3(way.z, 0, -way.x);
                    return (Vector3.Lerp(From, To, along) + o * out_, o);
                }
                var a = (Start + 90 * along) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                return (Centre + dir * ((float)RinkGeometry.CornerRadius + out_), dir);
            }

            public float Length(float out_) => Corner ? ((float)RinkGeometry.CornerRadius + out_) * Mathf.PI / 2 : Vector3.Distance(From, To);
        }

        private static List<Side> Sides()
        {
            const float r = (float)RinkGeometry.CornerRadius, l = (float)RinkGeometry.HalfLength, w = (float)RinkGeometry.HalfWidth;
            const float cx = l - r, cz = w - r;
            return new List<Side>
            {
                new Side(new Vector3(l, 0, -cz), new Vector3(l, 0, cz), 1),
                new Side(new Vector3(cx, 0, cz), 0, 2),
                new Side(new Vector3(cx, 0, w), new Vector3(-cx, 0, w), 4),
                new Side(new Vector3(-cx, 0, cz), 90, 2),
                new Side(new Vector3(-l, 0, cz), new Vector3(-l, 0, -cz), 1),
                new Side(new Vector3(-cx, 0, -cz), 180, 2),
                new Side(new Vector3(-cx, 0, -w), new Vector3(cx, 0, -w), 4),
                new Side(new Vector3(cx, 0, -cz), 270, 2),
            };
        }

        private static Color L(float r, float g, float b) => new Color(r, g, b).linear;

        private static readonly Color Concrete = L(0.30f, 0.31f, 0.34f), Riser = L(0.20f, 0.21f, 0.24f), Step = L(0.46f, 0.47f, 0.50f), Seat = L(0.10f, 0.12f, 0.17f), Dark = L(0.05f, 0.055f, 0.07f);

        private static readonly Vector3 Y = Vector3.up;

        /// <summary>A strip along a side, from one distance and height to another.</summary>
        private static void Band(Heap h, Side s, float r0, float y0, float r1, float y1, Color c, bool facesIn = false)
        {
            var n = s.Corner ? 16 : 1;
            for (var i = 0; i < n; i++)
            {
                var (a, oa) = s.Place(i / (float)n, 0);
                var (b, ob) = s.Place((i + 1) / (float)n, 0);
                var normal = facesIn ? -(oa + ob).normalized : Y;
                h.Flat(a + oa * r0 + Y * y0, b + ob * r0 + Y * y0, b + ob * r1 + Y * y1, a + oa * r1 + Y * y1, normal, c);
            }
        }

        private void Bowl()
        {
            var m = Mats.Of("Crowd");
            m?.SetFloat("_Dim", Dim);
            var rng = new System.Random(20260703);
            var part = 0;
            var way = new MeshBuilder(); // lights on the stairs
            foreach (var s in Sides())
            {
                part++;
                var build = new Heap();
                // The walkway round the boards, and the wall in front of the first row.
                Band(build, s, 0.05f, -0.02f, Lower.Out, -0.02f, Riser);
                Band(build, s, Lower.Out, -0.02f, Lower.Out, Lower.Up, Dark, true);
                foreach (var d in new[] { Lower, Upper })
                {
                    var people = new Heap();
                    var up = d.Up == Upper.Up;
                    if (up) Band(build, s, d.Out - 0.12f, d.Up - 0.3f, d.Out - 0.12f, d.Up + 0.75f, Dark, true); // the rail in front
                    for (var row = 0; row < d.Rows; row++)
                    {
                        float r = d.Out + row * d.Deep, y = d.Up + row * d.Rise;
                        Band(build, s, r, y, r + d.Deep, y, Concrete);
                        Band(build, s, r + d.Deep, y, r + d.Deep, y + d.Rise, Riser, true);
                        for (var k = 0; k < s.Sections; k++) Section(build, people, way, s, d, row, k, rng, up);
                    }
                    people.Spawn($"Crowd {part} {(up ? "up" : "down")}", transform, m);
                }
                build.Spawn("Stands " + part, transform, m);
            }
            way.Spawn("Stair lights", transform, Mats.Glow(new Color(1f, 0.82f, 0.55f), 0.55f));
        }

        private void Section(Heap build, Heap people, MeshBuilder lights, Side s, Deck d, int row, int k, System.Random rng, bool up)
        {
            float r = d.Out + row * d.Deep, y = d.Up + row * d.Rise;
            var length = s.Length(r + 0.45f);
            float from = length * k / s.Sections, to = length * (k + 1) / s.Sections;
            // A half step on the stairs at the near end of the section, and a light on every other one.
            var (stair, out0) = s.Place(from / length, r + d.Deep - 0.21f);
            var side0 = new Vector3(out0.z, 0, -out0.x);
            build.Block(stair + Y * y, side0 * (Aisle - 0.06f), out0 * 0.21f, d.Rise / 2, Step);
            if (row % 2 == 0)
            {
                var at = stair + side0 * (Aisle - 0.02f) - out0 * 0.215f + Y * (y + d.Rise * 0.3f);
                lights.Face(at - side0 * 0.10f, at + side0 * 0.0f, at + side0 * 0.0f + Y * 0.05f, at - side0 * 0.10f + Y * 0.05f, -out0);
            }
            var tunnel = !up && s.Sections >= 2 && row >= 8 && row <= 11;
            float a = from + Aisle, b = to - Aisle;
            if (tunnel)
            {
                // The way out to the concourse, at the stairs: a doorway in the seats with light coming from it.
                a += 0.75f;
                if (row == 8) Doorway(build, lights, s, d, from / length, r);
            }
            var n = Mathf.FloorToInt((b - a) / SeatWidth);
            for (var i = 0; i < n; i++)
            {
                var along = (a + (b - a) * (i + 0.5f) / n) / length;
                var (at, dir) = s.Place(along, r + 0.50f);
                at += Y * y;
                var side = new Vector3(dir.z, 0, -dir.x);
                var taken = rng.NextDouble() < (up ? 0.86 : 0.93);
                // A seat back shows between people; an empty seat is folded up.
                build.Flat(at + dir * 0.20f - side * 0.23f + Y * 0.40f, at + dir * 0.20f + side * 0.23f + Y * 0.40f, at + dir * 0.27f + side * 0.22f + Y * 0.86f, at + dir * 0.27f - side * 0.22f + Y * 0.86f, -dir, Seat);
                if (!taken)
                {
                    build.Flat(at + dir * 0.10f - side * 0.22f + Y * 0.42f, at + dir * 0.10f + side * 0.22f + Y * 0.42f, at + dir * 0.16f + side * 0.22f + Y * 0.80f, at + dir * 0.16f - side * 0.22f + Y * 0.80f, -dir, Seat * 1.5f);
                    continue;
                }
                var pick = rng.NextDouble();
                var shirt = pick < 0.26 ? 0 : pick < 0.47 ? 1 : pick < 0.58 ? 2 : pick < 0.64 ? 3 : 4 + rng.Next(Neutral.Length);
                Person(people, at + dir * (float)(rng.NextDouble() * 0.06 - 0.03) + side * (float)(rng.NextDouble() * 0.08 - 0.04), dir, side, shirt, rng, !up);
                People++;
            }
        }

        private static void Doorway(Heap build, MeshBuilder lights, Side s, Deck d, float along, float r)
        {
            var (at, dir) = s.Place(along, r);
            var side = new Vector3(dir.z, 0, -dir.x);
            float low = d.Up + 8 * d.Rise, high = d.Up + 12 * d.Rise + 0.5f, half = 1.15f, deep = 4 * d.Deep;
            Vector3 P(float x, float o, float y) => at + side * (x * half) + dir * o + Y * y;
            // Side walls and a lid, dark inside, with the concourse's light at the far end.
            foreach (var x in new[] { -1f, 1f })
            {
                build.Flat(P(x, 0, low), P(x, deep, low), P(x, deep, high), P(x, 0, high - 0.6f), side * x, Riser);
                build.Flat(P(x * 0.96f, 0, low), P(x * 0.96f, deep, low), P(x * 0.96f, deep, high), P(x * 0.96f, 0, high - 0.6f), -side * x, Dark);
            }
            build.Flat(P(-1, 0, high - 0.6f), P(1, 0, high - 0.6f), P(1, deep, high), P(-1, deep, high), Y, Riser);
            build.Flat(P(-1, -0.02f, high - 1.0f), P(1, -0.02f, high - 1.0f), P(1, -0.02f, high - 0.6f), P(-1, -0.02f, high - 0.6f), -dir, Step);
            lights.Face(P(-0.93f, 0.6f, low), P(0.93f, 0.6f, low), P(0.93f, 0.6f, high - 1.0f), P(-0.93f, 0.6f, high - 1.0f), -dir);
        }

        // ------------------------------------------------------------------ the people

        private static void Person(Heap h, Vector3 at, Vector3 away, Vector3 side, int shirt, System.Random rng, bool near)
        {
            float R() => (float)rng.NextDouble();
            var size = 0.92f + 0.16f * R();
            var own = R();
            var fan = shirt == 3 ? 1f : 0f; // the visitors' fans stay in their seats
            var skin = Skins[Mathf.Min(rng.Next(6), 3)].linear;
            var hair = Hairs[rng.Next(Hairs.Length)].linear;
            var legs = L(0.10f + 0.08f * R(), 0.11f + 0.08f * R(), 0.15f + 0.12f * R());
            var body = new Vector4(shirt, own, 0, fan);
            var bare = new Vector4(9, own, 0, fan);
            var white = Color.white;
            // In a hat, some of them, in the team's colour.
            var hat = R() < 0.22f;
            var lean = (R() - 0.5f) * 0.12f - 0.05f;
            const int round = 6;

            int[] Ring(float y, float w, float deep, float fwd, Color c, Vector4 who, float tilt = 0.2f)
            {
                var ids = new int[round];
                for (var i = 0; i < round; i++)
                {
                    var a = (i + 0.5f) * 2 * Mathf.PI / round;
                    var n = side * Mathf.Cos(a) + away * Mathf.Sin(a);
                    c.a = Mathf.Lerp(0.55f, 1, Mathf.InverseLerp(0.40f, 0.95f, y)); // darker down between the seats
                    ids[i] = h.Put(at + side * (Mathf.Cos(a) * w * size) + away * (Mathf.Sin(a) * deep * size + fwd) + Y * (y * size), (n + Y * tilt).normalized, c, who);
                }
                return ids;
            }
            void Join(int[] a, int[] b)
            {
                for (var i = 0; i < round; i++) h.Quad(a[i], a[(i + 1) % round], b[(i + 1) % round], b[i]);
            }

            var hips = Ring(0.42f, 0.20f, 0.14f, 0.05f, white, body, 0);
            var chest = Ring(0.84f, 0.225f, 0.140f, lean * 0.8f, white, body, 0.1f);
            var yoke = Ring(0.965f, 0.185f, 0.105f, lean, white, body, 0.8f);
            var neck = Ring(1.04f, 0.065f, 0.06f, lean, white, body, 1.2f);
            Join(hips, chest);
            Join(chest, yoke);
            Join(yoke, neck);
            // Head: a face in front, hair behind and on top, or a cap.
            var fwd = lean - 0.02f;
            var topper = hat ? new Vector4(2, own, 0, fan) : bare;
            var chin = Ring(1.05f, 0.05f, 0.05f, fwd - 0.01f, skin, bare, -0.4f);
            var brow = Ring(1.20f, 0.088f, 0.10f, fwd, skin, bare, 0.2f);
            Join(chin, brow);
            var cap = Ring(1.20f, 0.092f, 0.106f, fwd + 0.008f, hat ? white : hair, topper, 0.3f);
            var dome = Ring(1.275f, 0.066f, 0.076f, fwd + 0.012f, hat ? white : hair, topper, 1f);
            Join(cap, dome);
            var crown = h.Put(at + away * (fwd + 0.012f) + Y * (1.302f * size), Y, hat ? white : hair, topper);
            for (var i = 0; i < round; i++) h.Tri(dome[i], dome[(i + 1) % round], crown);
            // The back of it, down to the collar.
            for (var i = 0; i < 2; i++)
            {
                int a = cap[i], b = cap[i + 1];
                var n = away;
                var p = at + side * ((0.05f - 0.10f * i) * size) + away * (fwd + 0.095f * size) + Y * (1.09f * size);
                var q = at + side * ((-0.05f) * size) + away * (fwd + 0.095f * size) + Y * (1.09f * size);
                h.Quad(a, b, h.Put(i == 0 ? p - side * 0.05f * size : q, n, hair, bare), h.Put(p, n, hair, bare));
            }
            // Arms from the shoulder to the lap; the hands go up when the rest of him does.
            foreach (var s in new[] { -1f, 1f })
            {
                Vector3 shoulder = at + side * (s * 0.185f * size) + away * lean + Y * (0.925f * size), elbow = at + side * (s * 0.245f * size) - away * 0.02f + Y * (0.66f * size),
                    hand = at + side * (s * (0.06f + 0.09f * R()) * size) - away * 0.27f + Y * ((0.62f + 0.06f * R()) * size);
                int[] Cuff(Vector3 c, float r, float lift, Color col, Vector4 who)
                {
                    var ids = new int[3];
                    for (var i = 0; i < 3; i++)
                    {
                        var a = i * 2 * Mathf.PI / 3 + 0.5f;
                        var n = (side * (s * Mathf.Cos(a)) + (Y - away).normalized * Mathf.Sin(a)).normalized;
                        ids[i] = h.Put(c + n * r, n, col, new Vector4(who.x, who.y, lift, who.w));
                    }
                    return ids;
                }
                void Sleeve(int[] a, int[] b)
                {
                    for (var i = 0; i < 3; i++) h.Quad(a[i], a[(i + 1) % 3], b[(i + 1) % 3], b[i]);
                }
                var one = Cuff(shoulder, 0.062f, 0, white, body);
                var two = Cuff(elbow, 0.052f, 0.45f, new Color(1, 1, 1, 0.8f), body);
                Sleeve(one, two);
                Sleeve(two, Cuff(hand, 0.04f, 1, skin, bare));
            }
            if (!near) return;
            legs.a = 1;
            var lap = new Vector4(9, own, 0, fan);
            foreach (var s in new[] { -1f, 1f })
            {
                Vector3 a = at + side * (s * 0.10f) + Y * 0.50f, k = a - away * 0.42f, w = side * 0.075f;
                h.Quad(h.Put(a - w, Y, legs, lap), h.Put(a + w, Y, legs, lap), h.Put(k + w, Y, legs, lap), h.Put(k - w, Y, legs, lap));
                h.Quad(h.Put(k - w, -away, legs, Heap.Fixed), h.Put(k + w, -away, legs, Heap.Fixed), h.Put(k + w - Y * 0.48f, -away, legs, Heap.Fixed), h.Put(k - w - Y * 0.48f, -away, legs, Heap.Fixed));
            }
        }

        // ------------------------------------------------------------------ between the decks

        private void Suites()
        {
            var wall = new Heap();
            float r = Lower.Back, y = Lower.Top, top = Upper.Up - 0.3f;
            var rng = new System.Random(8);
            var windows = new[] { new MeshBuilder(), new MeshBuilder(), new MeshBuilder() };
            var spots = new List<(Vector3 A, Vector3 B, float U0, float U1)>();
            const float high = 1.1f; // the ribbon hangs from the upper deck
            const float wide = 5 * high * 0.86f;  // what the picture on it covers
            var along = 0f;
            foreach (var s in Sides())
            {
                Band(wall, s, r, y, r + 1.4f, y, Riser);
                Band(wall, s, r + 1.4f, y, r + 1.4f, top, Dark, true);
                Band(wall, s, Upper.Out - 0.14f, top - high, Upper.Out - 0.14f, top, Dark, true);
                Band(wall, s, Upper.Back, Upper.Top, Upper.Back, Roof, Dark, true);
                // Suite windows: some full, some with only a lamp on.
                var length = s.Length(r + 1.4f);
                var n = Mathf.Max(2, Mathf.RoundToInt(length / 3.1f));
                for (var i = 0; i < n; i++)
                {
                    var (a, oa) = s.Place((i + 0.06f) / n, r + 1.37f);
                    var (b, ob) = s.Place((i + 0.94f) / n, r + 1.37f);
                    windows[rng.Next(3)].Face(a + Y * (y + 0.9f), b + Y * (y + 0.9f), b + Y * (top - high - 0.25f), a + Y * (top - high - 0.25f), -(oa + ob));
                }
                var parts = s.Corner ? 16 : 1; // as the wall behind it
                for (var i = 0; i < parts; i++)
                {
                    var (a, _) = s.Place(i / (float)parts, Upper.Out - 0.16f);
                    var (b, _) = s.Place((i + 1) / (float)parts, Upper.Out - 0.16f);
                    var next = along + Vector3.Distance(a, b);
                    spots.Add((a, b, along, next));
                    along = next;
                }
            }
            // The pictures go round a whole number of times.
            var round = Mathf.Max(1, Mathf.Round(along / wide));
            float y0 = top - high * 0.95f, y1 = top - high * 0.09f;
            var strip = new Mesh { name = "Ribbon" };
            var (v, uv, tri) = (new List<Vector3>(), new List<Vector2>(), new List<int>());
            foreach (var (a, b, u0, u1) in spots)
            {
                var i = v.Count;
                v.AddRange(new[] { a + Y * y0, b + Y * y0, b + Y * y1, a + Y * y1 });
                uv.AddRange(new[] { new Vector2(-u0 / along * round, 0), new Vector2(-u1 / along * round, 0), new Vector2(-u1 / along * round, 1), new Vector2(-u0 / along * round, 1) });
                tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            strip.SetVertices(v);
            strip.SetUVs(0, uv);
            strip.SetTriangles(tri, 0);
            strip.RecalculateBounds();
            wall.Spawn("Suites", transform, Bare());
            var warm = new Color(1f, 0.80f, 0.52f);
            for (var i = 0; i < 3; i++) windows[i].Spawn("Suite windows " + i, transform, Mats.Glow(warm, new[] { 0.10f, 0.22f, 0.40f }[i]));
            _ribbon = Mats.Glow(Color.white, 1.15f, Texture2D.whiteTexture);
            var lit = new GameObject("Ribbon");
            lit.transform.SetParent(transform, false);
            lit.AddComponent<MeshFilter>().sharedMesh = strip;
            lit.AddComponent<MeshRenderer>().sharedMaterial = _ribbon;
        }

        /// <summary>The building's own colour, as dim as the stands.</summary>
        private static Material? Bare()
        {
            var m = Mats.Of("Crowd");
            m?.SetFloat("_Dim", Dim);
            return m;
        }

        // ------------------------------------------------------------------ overhead

        private void Rafters()
        {
            var root = new GameObject("Rafters").transform;
            root.SetParent(transform, false);
            float l = (float)RinkGeometry.HalfLength + Upper.Back, w = (float)RinkGeometry.HalfWidth + Upper.Back;
            var roof = new MeshBuilder();
            roof.Face(new Vector3(-l, Roof, -w), new Vector3(l, Roof, -w), new Vector3(l, Roof, w), new Vector3(-l, Roof, w), Vector3.down);
            roof.Spawn("Roof", root, Mats.Flat(new Color(0.012f, 0.014f, 0.019f)));

            // Trusses along and across: a pipe top and bottom, and zigzags between.
            var steel = new MeshBuilder();
            void Beam(Vector3 a, Vector3 b, float t)
            {
                var way = (b - a).normalized;
                var s = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Y).normalized * t;
                var u = Vector3.Cross(s, way).normalized * t;
                steel.Face(a - s - u, a + s - u, b + s - u, b - s - u, -u);
                steel.Face(a - s - u, a - s + u, b - s + u, b - s - u, -s);
                steel.Face(a + s - u, a + s + u, b + s + u, b + s - u, s);
            }
            const float hang = 21.4f, tall = 1.5f;
            void Truss(Vector3 a, Vector3 b)
            {
                var n = Mathf.RoundToInt(Vector3.Distance(a, b) / 2.2f);
                foreach (var y in new[] { hang, hang + tall }) Beam(a + Y * y, b + Y * y, 0.07f);
                for (var i = 0; i < n; i++)
                {
                    Vector3 p = Vector3.Lerp(a, b, i / (float)n), q = Vector3.Lerp(a, b, (i + 1) / (float)n);
                    Beam(p + Y * (i % 2 == 0 ? hang : hang + tall), q + Y * (i % 2 == 0 ? hang + tall : hang), 0.035f);
                }
            }
            foreach (var z in new[] { -14.5f, -5.2f, 5.2f, 14.5f }) Truss(new Vector3(-l, 0, z), new Vector3(l, 0, z));
            for (var x = -36; x <= 36; x += 12) Truss(new Vector3(x, 0, -w), new Vector3(x, 0, w));
            steel.Spawn("Trusses", root, Mats.Flat(new Color(0.045f, 0.05f, 0.06f)));

            // The lamps, in pairs under the long trusses.
            var lamps = new MeshBuilder();
            var cans = new MeshBuilder();
            foreach (var z in new[] { -14.5f, -5.2f, 5.2f, 14.5f })
                for (var x = -30f; x <= 30.1f; x += 5f)
                    foreach (var o in new[] { -0.55f, 0.55f })
                    {
                        var at = new Vector3(x + o, hang - 0.35f, z);
                        Vector3 a = new Vector3(0.42f, 0, 0), b = new Vector3(0, 0, 0.30f);
                        lamps.Face(at - a - b, at + a - b, at + a + b, at - a + b, Vector3.down);
                        foreach (var (s, t) in new[] { (a, b), (-a, b), (b, a), (-b, a) }) cans.Face(at + s - t, at + s + t, at + s + t + Y * 0.3f, at + s - t + Y * 0.3f, s);
                    }
            lamps.Spawn("Lamps", root, Mats.Glow(new Color(1f, 0.98f, 0.94f), 5f));
            cans.Spawn("Lamp housings", root, Mats.Flat(new Color(0.03f, 0.03f, 0.035f)));

            // Banners over the ends: the home team's colour with its crest.
            _banner = Mats.Glow(Neutral[1], 0.35f);
            _crest = Mats.Picture(Texture2D.whiteTexture, 2, new Color(0.42f, 0.42f, 0.42f, 1));
            var cloth = new MeshBuilder();
            const float bw = 1.05f, by = 16.6f, bt = 3.4f;
            foreach (var s in new[] { -1, 1 })
                for (var k = -3; k <= 3; k++)
                {
                    var at = new Vector3(s * 24f, by, k * 3.1f);
                    var side = new Vector3(0, 0, bw);
                    foreach (var f in new[] { -1, 1 })
                    {
                        cloth.Face(at - side, at + side, at + side + Y * bt, at - side + Y * bt, Vector3.right * f);
                        var c = at + Y * (bt * 0.55f) + Vector3.right * (0.02f * f);
                        var right = Vector3.Cross(Y, Vector3.left * f);
                        var mb = new MeshBuilder { Uv = (p, _) => new Vector2(Vector3.Dot(p - c, right) / 1.7f + 0.5f, (p.y - c.y) / 1.7f + 0.5f) };
                        mb.Face(c - side * 0.81f - Y * 0.85f, c + side * 0.81f - Y * 0.85f, c + side * 0.81f + Y * 0.85f, c - side * 0.81f + Y * 0.85f, Vector3.right * f);
                        mb.Spawn("Crest", root, _crest);
                    }
                }
            cloth.Spawn("Banners", root, _banner);
            Layers.Put(root.gameObject, Layers.Rafters);
        }

        private void OnDestroy()
        {
            foreach (var f in GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null) continue;
                if (Application.isPlaying) Destroy(f.sharedMesh);
                else DestroyImmediate(f.sharedMesh);
            }
        }
    }
}
