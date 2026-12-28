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
    /// changes colours. Or the small one a farm team plays in: nine rows round the ice, a bare wall behind them, and room to spare.
    /// The people move in the crowd shader, so they cost nothing here.
    /// </summary>
    [ExecuteAlways] // so that what it made is freed in the editor's tests too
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

        private static readonly Deck Upper = new Deck(11, 17.3f, 11.1f, 0.85f, 0.60f), Big = new Deck(15, 3.4f, 0.7f, 0.85f, 0.45f), Little = new Deck(9, 3.4f, 0.7f, 0.85f, 0.45f);
        private Deck Lower => Small ? Little : Big;
        /// <summary>How far back the outside wall is.</summary>
        private float Wall => Small ? Little.Back + 1.7f : Upper.Back;
        private const float SeatWidth = 0.56f, Aisle = 0.62f, Roof = 25;
        /// <summary>Light in the stands, of what falls on the ice.</summary>
        private const float Dim = 0.42f;
        private float Dusk => Small ? 0.33f : Dim;

        private static readonly int Colours = Shader.PropertyToID("_CrowdColours"), Mood = Shader.PropertyToID("_CrowdMood"), Slide = Shader.PropertyToID("_BaseMap_ST"), Watched = Shader.PropertyToID("_CrowdWatch");

        // Coats and shirts for everyone not in a team's.
        private static readonly Color[] Neutral =
        {
            new Color(0.75f, 0.75f, 0.78f), new Color(0.10f, 0.11f, 0.14f), new Color(0.30f, 0.34f, 0.42f), new Color(0.48f, 0.38f, 0.30f),
        };
        private Material? _ribbon, _banner, _crest;
        private Material? _lampsLit;
        private float _time, _up;
        private static readonly Color LampColour = new Color(1f, 0.98f, 0.94f);
        private const float LampPower = 5;

        /// <summary>A farm team's building.</summary>
        public bool Small { get; private set; }

        /// <summary>How many people came.</summary>
        public int People { get; private set; }

        /// <summary>What everybody's watching.</summary>
        public static void Watch(Vector3 puck) => Shader.SetGlobalVector(Watched, puck);

        /// <summary>Whether anybody has come.</summary>
        public bool Open
        {
            set
            {
                var fans = GetComponentInChildren<Fans>(true);
                if (fans != null) fans.gameObject.SetActive(value);
            }
        }

        /// <summary>Everybody's head, or nobody's.</summary>
        public Vector3[] Heads() => GetComponentInChildren<Fans>(true) is { } f ? f.Heads : Array.Empty<Vector3>();

        /// <summary>How much of the building's light is on, 0 to 1: the stands, and the lamps themselves.</summary>
        public float House
        {
            get => _house;
            set
            {
                if (Mathf.Approximately(_house, value)) return;
                _house = value;
                var on = LampPower * Mathf.InverseLerp(0.10f, 1, value);
                _lampsLit?.SetColor("_BaseColor", new Color(LampColour.r * on + 0.02f, LampColour.g * on + 0.02f, LampColour.b * on + 0.02f, 1));
                Shader.SetGlobalVector(Mood, new Vector4(_up, _time, 0, _house));
            }
        }

        private float _house = 1;

        /// <summary>The home crowd on its feet: 0 sits, 1 jumps.</summary>
        public void Cheer(float cheer, float dt)
        {
            _time += dt;
            _up = Mathf.Lerp(_up, Mathf.InverseLerp(0.25f, 0.8f, cheer), 1 - Mathf.Exp(-6 * dt));
            Shader.SetGlobalVector(Mood, new Vector4(_up, _time, 0, _house));
            _ribbon?.SetVector(Slide, new Vector4(1, 1, -_time * 0.12f, 0)); // round and round
        }

        public static ArenaView Build(Transform parent, bool small = false)
        {
            var go = new GameObject("Arena");
            go.transform.SetParent(parent, false);
            var a = go.AddComponent<ArenaView>();
            a.Small = small;
            a.Bowl();
            if (small) a.Walls();
            else a.Suites();
            a.Rafters();
            Paint(Neutral[0], Neutral[1], Neutral[2]);
            a.Cheer(0, 0);
            return a;
        }

        /// <summary>Dress the building: the crowd mostly in the home team's colours, some in the visitors', and the home team's words and crest about it.</summary>
        public void Dress(Color home, Color homeTrim, Color away, TeamDesign? design = null, Texture? words = null, TeamDesign? visitors = null)
        {
            Paint(home, homeTrim, away);
            if (words != null)
            {
                words.wrapModeU = TextureWrapMode.Repeat; // it goes round the building
                _ribbon?.SetTexture("_BaseMap", words);
            }
            _banner?.SetColor("_BaseColor", home * 0.8f);
            if (design != null) _crest?.SetTexture("_BaseMap", Designs.Logo(design));
            GetComponentInChildren<Fans>()?.Dress(design != null ? Designs.Logo(design) : null, visitors != null ? Designs.Logo(visitors) : null);
        }

        private static void Paint(Color home, Color trim, Color away)
        {
            var c = new Vector4[8];
            var shirts = new[] { home, home, trim, away, Neutral[0], Neutral[1], Neutral[2], Neutral[3] };
            // (Cloth in poor light: never as strong as the jerseys on the ice.)
            for (var i = 0; i < c.Length; i++) c[i] = Color.Lerp(shirts[i], Color.gray, 0.22f).linear * 0.9f;
            Shader.SetGlobalVectorArray(Colours, c);
        }

        // ------------------------------------------------------------------ shapes

        /// <summary>A mesh for the crowd shader: every corner with its normal and its colour.</summary>
        private sealed class Heap
        {
            private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            private readonly List<Color> _c = new List<Color>();
            private readonly List<int> _t = new List<int>();

            public int Put(Vector3 at, Vector3 normal, Color c)
            {
                _v.Add(at);
                _n.Add(normal);
                _c.Add(c);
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
                Quad(Put(a, normal, colour), Put(b, normal, colour), Put(c, normal, colour), Put(d, normal, colour));
            }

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
                mesh.SetTriangles(_t, 0);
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

        /// <summary>Flat faces with a lit room behind each: see Rooms.shader.</summary>
        private sealed class Rooms
        {
            private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            private readonly List<Vector2> _uv = new List<Vector2>();

            /// <summary>From one bottom corner to the other, and up by <paramref name="tall"/>.</summary>
            public void Put(Vector3 a, Vector3 b, float tall, Vector3 faces)
            {
                _v.AddRange(new[] { a, b, b + Y * tall, a + Y * tall });
                _uv.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
                for (var i = 0; i < 4; i++) _n.Add(faces.normalized);
            }

            public void Spawn(string name, Transform parent, float light, float deep, bool window)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetUVs(0, _uv);
                var t = new int[_v.Count / 4 * 6];
                for (var i = 0; i < _v.Count / 4; i++)
                    for (var k = 0; k < 6; k++) t[i * 6 + k] = i * 4 + new[] { 0, 1, 2, 0, 2, 3 }[k];
                mesh.SetTriangles(t, 0);
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                var m = Mats.Of("Rooms");
                if (m == null) return;
                m.SetFloat("_Light", light);
                m.SetFloat("_Deep", deep);
                m.SetFloat("_Bar", window ? 1 : 0);
                r.sharedMaterial = m;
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

            /// <summary>The way out, for a straight one.</summary>
            public Vector3 Out => Place(0.5f, 0).Out;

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
            m?.SetFloat("_Dim", Dusk);
            var rng = new System.Random(20260703);
            var part = 0;
            var fans = new GameObject("Fans").AddComponent<Fans>();
            fans.transform.SetParent(transform, false);
            var way = new MeshBuilder(); // lights on the stairs
            var halls = new Rooms();
            foreach (var s in Sides())
            {
                part++;
                var build = new Heap();
                // The walkway round the boards, and the wall in front of the first row.
                Band(build, s, 0.05f, -0.02f, Lower.Out, -0.02f, Riser);
                Ringside(build, fans, s, rng);
                Band(build, s, Lower.Out, -0.02f, Lower.Out, Lower.Up, Dark, true);
                foreach (var d in Small ? new[] { Lower } : new[] { Lower, Upper })
                {
                    var up = d.Up == Upper.Up;
                    if (up) Band(build, s, d.Out - 0.12f, d.Up - 0.3f, d.Out - 0.12f, d.Up + 0.75f, Dark, true); // the rail in front
                    for (var row = 0; row < d.Rows; row++)
                    {
                        float r = d.Out + row * d.Deep, y = d.Up + row * d.Rise;
                        Band(build, s, r, y, r + d.Deep, y, Concrete);
                        Band(build, s, r + d.Deep, y, r + d.Deep, y + d.Rise, Riser, true);
                        for (var k = 0; k < s.Sections; k++) Section(build, fans, way, halls, s, d, row, k, rng, up);
                    }
                }
                build.Spawn("Stands " + part, transform, m);
            }
            fans.Ready(Dusk * 2.0f);
            People = fans.Count;
            halls.Spawn("Ways out", transform, 0.75f, 7, false);
            way.Spawn("Stair lights", transform, Mats.Glow(new Color(1f, 0.82f, 0.55f), 0.55f));
        }

        /// <summary>
        /// Two rows right up against the glass, wherever there's no bench or penalty box. The walkway round the boards would
        /// otherwise be a black moat.
        /// </summary>
        private void Ringside(Heap build, Fans fans, Side s, System.Random rng)
        {
            var open = new List<(float A, float B)> { (0, 1) };
            if (s.Sections == 4)
            {
                // Benches on one side, penalty boxes on the other, in metres along it.
                var half = (float)(s.Out.z > 0 ? RinkGeometry.AwayBench.To : RinkGeometry.AwayPenaltyBox.To) + 0.5f;
                var length = s.Length(0);
                open = new List<(float, float)> { (0, 0.5f - half / length), (0.5f + half / length, 1) };
            }
            const float deep = 0.85f, first = 1.70f, rise = 0.33f;
            foreach (var (a, b) in open)
            {
                var parts = s.Corner ? 12 : 1;
                for (var i = 0; i < parts; i++)
                {
                    float u = Mathf.Lerp(a, b, i / (float)parts), v = Mathf.Lerp(a, b, (i + 1f) / parts);
                    for (var row = 0; row < 2; row++)
                    {
                        float r0 = first + row * deep, y = 0.04f + row * rise;
                        var (p0, o0) = s.Place(u, r0);
                        var (p1, o1) = s.Place(v, r0);
                        build.Flat(p0 + Y * y, p1 + Y * y, p1 + o1 * deep + Y * y, p0 + o0 * deep + Y * y, Y, Concrete);
                        build.Flat(p0 + Y * (y - rise), p1 + Y * (y - rise), p1 + Y * y, p0 + Y * y, -(o0 + o1).normalized, Riser);
                    }
                }
                for (var row = 0; row < 2; row++)
                {
                    float r = first + row * deep + 0.50f, y = 0.04f + row * rise, length = s.Length(r);
                    var n = Mathf.FloorToInt(length * (b - a) / SeatWidth);
                    for (var i = 0; i < n; i++)
                    {
                        // A gap to get in by, every so often.
                        if (i % 18 == 0) continue;
                        var (at, dir) = s.Place(Mathf.Lerp(a, b, (i + 0.5f) / n), r);
                        at += Y * y;
                        var side = new Vector3(dir.z, 0, -dir.x);
                        var taken = rng.NextDouble() < (Small ? 0.8 : 0.95);
                        Chair(build, at, dir, side, taken);
                        if (taken) fans.Seat(at + side * (float)(rng.NextDouble() * 0.06 - 0.03), -dir, rng);
                    }
                }
            }
            if (s.Sections != 4 || s.Out.z > 0) return;
            // A man on the door in each penalty box.
            foreach (var (from, to) in new[] { RinkGeometry.HomePenaltyBox, RinkGeometry.AwayPenaltyBox })
            {
                var (inner, outer) = Math.Abs(from) < Math.Abs(to) ? (from, to) : (to, from);
                fans.Official(new Vector3((float)(inner + Math.Sign(outer - inner) * 0.42), 0.34f, -(float)(RinkGeometry.HalfWidth + 1.45)), Vector3.forward, rng);
            }
            // The scorers, at a table between the penalty boxes.
            var (middle, back) = s.Place(0.5f, 0.75f);
            var wide = new Vector3(back.z, 0, -back.x);
            build.Block(middle + Y * 0.36f, wide * 1.45f, back * 0.26f, 0.44f, Step * 0.35f);
            build.Block(middle + Y * 0.80f, wide * 1.55f, back * 0.34f, 0.035f, Step * 0.9f);
            build.Block(middle + back * 0.95f + Y * 0.02f, wide * 1.7f, back * 0.75f, 0.32f, Riser);
            for (var i = 0; i < 4; i++)
            {
                build.Block(middle + wide * (i * 0.72f - 1.08f) + Y * 0.835f - back * 0.05f, wide * 0.16f, back * 0.015f, 0.20f, Dark); // screens
                fans.Official(middle + back * 0.62f + wide * (i * 0.72f - 1.08f) + Y * 0.34f, -back, rng);
            }
        }

        private void Section(Heap build, Fans fans, MeshBuilder lights, Rooms halls, Side s, Deck d, int row, int k, System.Random rng, bool up)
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
            var tunnel = !up && !Small && s.Sections >= 2 && row >= 8 && row <= 11;
            float a = from + Aisle, b = to - Aisle;
            if (tunnel)
            {
                // The way out to the concourse, at the stairs: a doorway in the seats with light coming from it.
                a += 0.75f;
                if (row == 8) Doorway(build, halls, s, d, from / length, r);
            }
            var n = Mathf.FloorToInt((b - a) / SeatWidth);
            for (var i = 0; i < n; i++)
            {
                var along = (a + (b - a) * (i + 0.5f) / n) / length;
                var (at, dir) = s.Place(along, r + 0.50f);
                at += Y * y;
                var side = new Vector3(dir.z, 0, -dir.x);
                var taken = rng.NextDouble() < (Small ? 0.92 - row * 0.04 : up ? 0.86 : 0.93);
                Chair(build, at, dir, side, taken);
                if (taken) fans.Seat(at + dir * (float)(rng.NextDouble() * 0.05 - 0.03) + side * (float)(rng.NextDouble() * 0.06 - 0.03), -dir, rng);
            }
        }

        /// <summary>A moulded seat with a rounded back; folded up when nobody's in it.</summary>
        private static void Chair(Heap h, Vector3 at, Vector3 away, Vector3 side, bool taken)
        {
            Vector3 P(float x, float back, float y) => at + side * x + away * back + Y * y;
            int Put(float x, float back, float y, Vector3 n, float light) => h.Put(P(x, back, y), n.normalized, new Color(Seat.r * light, Seat.g * light, Seat.b * light, 0));
            // The back: hollowed, its top corners rounded off, with a lip along the edge.
            var x = new[] { -0.235f, -0.13f, 0.13f, 0.235f };
            var deep = new[] { 0.205f, 0.25f, 0.25f, 0.205f };
            var top = new[] { 0.80f, 0.875f, 0.875f, 0.80f };
            for (var i = 0; i < 3; i++)
            {
                var n = Vector3.Cross(P(x[i + 1], deep[i + 1], 0.5f) - P(x[i], deep[i], 0.5f), Y);
                if (Vector3.Dot(n, away) > 0) n = -n;
                h.Quad(Put(x[i], deep[i] - 0.03f, 0.42f, n, 0.45f), Put(x[i + 1], deep[i + 1] - 0.03f, 0.42f, n, 0.45f), Put(x[i + 1], deep[i + 1] + 0.03f, top[i + 1], n + Y * 0.3f, 1.1f), Put(x[i], deep[i] + 0.03f, top[i], n + Y * 0.3f, 1.1f));
                h.Quad(Put(x[i], deep[i] + 0.03f, top[i], Y, 1.9f), Put(x[i + 1], deep[i + 1] + 0.03f, top[i + 1], Y, 1.9f), Put(x[i + 1], deep[i + 1] + 0.065f, top[i + 1] - 0.012f, Y + away, 1.3f), Put(x[i], deep[i] + 0.065f, top[i] - 0.012f, Y + away, 1.3f));
                h.Quad(Put(x[i], deep[i] + 0.065f, top[i] - 0.012f, away, 0.9f), Put(x[i + 1], deep[i + 1] + 0.065f, top[i + 1] - 0.012f, away, 0.9f), Put(x[i + 1], deep[i + 1], 0.40f, away, 0.5f), Put(x[i], deep[i], 0.40f, away, 0.5f));
            }
            if (taken) return;
            // The seat, tipped up.
            for (var i = 0; i < 3; i++)
            {
                var w = 0.88f;
                float lift = i == 1 ? 0.70f : 0.66f;
                h.Quad(Put(x[i] * w, 0.12f, 0.43f, -away - Y * 0.4f, 0.7f), Put(x[i + 1] * w, 0.12f, 0.43f, -away - Y * 0.4f, 0.7f), Put(x[i + 1] * w, 0.13f, i == 2 ? 0.66f : 0.72f, -away + Y * 0.2f, 1.3f), Put(x[i] * w, 0.13f, i == 0 ? 0.66f : 0.72f, -away + Y * 0.2f, 1.3f));
                h.Quad(Put(x[i] * w, 0.13f, i == 0 ? 0.66f : 0.72f, Y, 2.0f), Put(x[i + 1] * w, 0.13f, i == 2 ? 0.66f : 0.72f, Y, 2.0f), Put(x[i + 1] * w, 0.18f, lift, Y, 1.6f), Put(x[i] * w, 0.18f, lift, Y, 1.6f));
            }
        }

        private static void Doorway(Heap build, Rooms halls, Side s, Deck d, float along, float r)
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
            halls.Put(P(-0.93f, 0.6f, low), P(0.93f, 0.6f, low), high - 1.0f - low, -dir);
        }

        // ------------------------------------------------------------------ between the decks

        private void Suites()
        {
            var wall = new Heap();
            float r = Lower.Back, y = Lower.Top, top = Upper.Up - 0.3f;
            var rng = new System.Random(8);
            var windows = new Rooms();
            var frames = new Heap();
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
                    float low = y + 0.9f, tall = top - high - 0.25f - low;
                    if (rng.NextDouble() < 0.12) continue; // nobody's taken this one
                    windows.Put(a + Y * low, b + Y * low, tall, -(oa + ob));
                    // Its frame, and a post up the middle.
                    var (way, o) = ((b - a).normalized, -(oa + ob).normalized);
                    foreach (var at in new[] { a, (a + b) / 2, b }) frames.Block(at + o * 0.03f + Y * low, way * 0.035f, -o * 0.03f, tall, Step * 0.5f);
                    frames.Block((a + b) / 2 + o * 0.05f + Y * (low - 0.06f), (b - a) / 2, -o * 0.05f, 0.07f, Step * 0.8f);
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
            windows.Spawn("Suite windows", transform, 0.42f, 4.2f, true);
            frames.Spawn("Suite frames", transform, Bare());
            _ribbon = Mats.Glow(Color.white, 1.15f, Texture2D.whiteTexture);
            var lit = new GameObject("Ribbon");
            lit.transform.SetParent(transform, false);
            lit.AddComponent<MeshFilter>().sharedMesh = strip;
            lit.AddComponent<MeshRenderer>().sharedMaterial = _ribbon;
        }

        /// <summary>
        /// A small building's: a walkway behind the last row, then a block wall with posts up it to the roof, a stripe of the team's colour
        /// painted round it, and doors out to where the coffee is.
        /// </summary>
        private void Walls()
        {
            var wall = new Heap();
            var stripe = new MeshBuilder();
            var doors = new Rooms();
            _banner = Mats.Glow(Neutral[1], 0.30f);
            float r = Lower.Back, y = Lower.Top;
            Color block = L(0.42f, 0.41f, 0.38f), tin = L(0.27f, 0.26f, 0.25f);
            foreach (var s in Sides())
            {
                Band(wall, s, r, y, Wall, y, Riser);
                Band(wall, s, Wall, y, Wall, y + 4.6f, block, true);
                Band(wall, s, Wall, y + 4.6f, Wall, Roof, tin, true);
                var n = s.Corner ? 16 : 1;
                for (var i = 0; i < n; i++)
                {
                    var (a, oa) = s.Place(i / (float)n, Wall - 0.03f);
                    var (b, _) = s.Place((i + 1) / (float)n, Wall - 0.03f);
                    stripe.Face(a + Y * (y + 3.1f), b + Y * (y + 3.1f), b + Y * (y + 4.0f), a + Y * (y + 4.0f), -oa);
                }
                var posts = Mathf.Max(2, Mathf.RoundToInt(s.Length(Wall) / 5.5f));
                for (var i = 0; i < posts; i++)
                {
                    var (at, o) = s.Place((i + 0.5f) / posts, Wall - 0.16f);
                    var side = new Vector3(o.z, 0, -o.x);
                    wall.Block(at + Y * y, side * 0.15f, o * 0.16f, Roof - y, tin * 1.5f);
                    // A door every other bay.
                    if (i % 2 != 0 || i == posts - 1) continue;
                    var (c, d) = s.Place((i + 1f) / posts, Wall - 0.04f);
                    var along = new Vector3(d.z, 0, -d.x);
                    doors.Put(c - along * 0.95f + Y * y, c + along * 0.95f + Y * y, 2.2f, -d);
                }
            }
            wall.Spawn("Walls", transform, Bare());
            stripe.Spawn("Stripe", transform, _banner);
            doors.Spawn("Ways out", transform, 0.7f, 6, false);
        }

        /// <summary>The building's own colour, as dim as the stands.</summary>
        private Material? Bare()
        {
            var m = Mats.Of("Crowd");
            m?.SetFloat("_Dim", Dusk);
            return m;
        }

        // ------------------------------------------------------------------ overhead

        private void Rafters()
        {
            var root = new GameObject("Rafters").transform;
            root.SetParent(transform, false);
            float l = (float)RinkGeometry.HalfLength + Wall, w = (float)RinkGeometry.HalfWidth + Wall;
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
            for (var x = -36; x <= 36; x += Small ? 9 : 12) Truss(new Vector3(x, 0, -w), new Vector3(x, 0, w));
            steel.Spawn("Trusses", root, Mats.Flat(new Color(0.045f, 0.05f, 0.06f)));

            // The lamps, in pairs under the long trusses.
            var lamps = new MeshBuilder();
            var cans = new MeshBuilder();
            foreach (var z in new[] { -14.5f, -5.2f, 5.2f, 14.5f })
                for (var x = -30f; x <= 30.1f; x += Small ? 7.5f : 5f)
                    foreach (var o in new[] { -0.55f, 0.55f })
                    {
                        var at = new Vector3(x + o, hang - 0.35f, z);
                        Vector3 a = new Vector3(0.42f, 0, 0), b = new Vector3(0, 0, 0.30f);
                        lamps.Face(at - a - b, at + a - b, at + a + b, at - a + b, Vector3.down);
                        foreach (var (s, t) in new[] { (a, b), (-a, b), (b, a), (-b, a) }) cans.Face(at + s - t, at + s + t, at + s + t + Y * 0.3f, at + s - t + Y * 0.3f, s);
                    }
            lamps.Spawn("Lamps", root, _lampsLit = Mats.Glow(LampColour, LampPower));
            cans.Spawn("Lamp housings", root, Mats.Flat(new Color(0.03f, 0.03f, 0.035f)));

            // Banners over the ends: the home team's colour with its crest.
            _banner ??= Mats.Glow(Neutral[1], 0.35f);
            _crest = Mats.Picture(Texture2D.whiteTexture, 2, new Color(0.42f, 0.42f, 0.42f, 1));
            var cloth = new MeshBuilder();
            const float bw = 1.05f, by = 16.6f, bt = 3.4f;
            foreach (var s in Small ? new[] { 1 } : new[] { -1, 1 })
                for (var k = Small ? -1 : -3; k <= (Small ? 0 : 3); k++)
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
