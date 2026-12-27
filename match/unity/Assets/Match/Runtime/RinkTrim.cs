#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// What turns a rink into this team's building: the boards' advertisements (every sponsor invented), the men on the
    /// benches and in the penalty boxes, the goal lights, and a scoreboard above the stands at each end.
    /// </summary>
    [ExecuteAlways] // so that what it made is freed in the editor's tests too
    public sealed class RinkTrim : MonoBehaviour
    {
        private static readonly (string Words, string Font, string Ground, string Ink)[] Sponsors =
        {
            ("FIVE-HOLE DONUTS", "slab", "#f3c6d3", "#7a1f3d"),
            ("TOP SHELF SHELVING", "oswald", "#f4f6fa", "#1f2937"),
            ("OVERTIME COFFEE", "roman", "#3b2416", "#f3e6d0"),
            ("BREAKAWAY LOCKSMITHS", "speed", "#f2c230", "#111827"),
            ("ICING CAKES", "script", "#f4f6fa", "#b4235a"),
            ("HAT TRICK HATS", "varsity", "#14532d", "#f4f6fa"),
            ("ODD MAN RUSH DELIVERY", "speed", "#1d4ed8", "#f4f6fa"),
            ("DROP PASS PLUMBING", "oswald", "#e8eef6", "#0f4c81"),
        };

        private sealed class Lamp
        {
            public Light Light = null!;
            public Renderer Glass = null!;
            public float Left;
        }

        private readonly Lamp[] _lamps = new Lamp[2];
        private Material? _dark, _bright, _ours;
        private readonly Material?[] _logos = new Material?[2];
        /// <summary>A man in each team's colours. He is never seen, but the benches wear what he wears.</summary>
        private readonly PlayerModel?[] _dressed = new PlayerModel?[2];
        private readonly GameObject[][] _boxed = { Array.Empty<GameObject>(), Array.Empty<GameObject>() };
        private Texture2D? _panel, _score;
        private Task<Raster>? _painting;
        private string _shown = "", _asked = "";
        private float _clock;

        /// <summary>The home team's name and crest, as on its boards.</summary>
        public Texture? Named => _panel;

        /// <summary>What the scoreboards say, visitors first.</summary>
        public string Reads => _shown;

        public static RinkTrim Build(Transform parent)
        {
            var go = new GameObject("Rink trim");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<RinkTrim>();
            t.Panels();
            t.Benches();
            t._gear = BenchTrim.Build(go.transform);
            t.Lamps();
            t.Scoreboards();
            return t;
        }

        private BenchTrim? _gear;

        // ------------------------------------------------------------------ the boards

        /// <summary>Words as wide as they like for their height, but no wider than there's room for.</summary>
        internal static List<DrawItem> Words(Artist artist, string words, string font, double x, double y, double tall, double room, string colour)
        {
            if (words == "") return new List<DrawItem>();
            var (_, ratio) = artist.Words(words, font, 0);
            var h = Math.Min(tall, room / ratio);
            return artist.Layer(new DesignLayer { Shape = "text", Text = words, Font = font, X = x, Y = y, W = h * ratio, H = h, Fill = new DesignFill { A = colour } }, 0);
        }

        internal static List<DrawItem> Bar(Artist artist, double wide, double y, double tall, string colour) =>
            artist.Layer(new DesignLayer { Shape = "square", X = wide / 2, Y = y, W = wide + 4, H = tall, Fill = new DesignFill { A = colour } }, 0);

        /// <summary>A line of words on a coloured board, painted by the same artist as the jerseys.</summary>
        private static Raster Board(string words, string font, string ground, string ink, TeamDesign? team = null)
        {
            const int w = 640, h = 128;
            const double wide = 100.0 * w / h;
            var artist = new Artist(Designs.Parts, team?.Palette ?? new List<string> { ground, ink });
            var left = team == null ? 0 : 92.0;
            var d = new Drawing(wide, 100);
            d.Items.AddRange(Bar(artist, wide, 50, 104, ground));
            d.Items.AddRange(Bar(artist, wide, 97, 6, ink));
            d.Items.AddRange(Words(artist, words, font, left + (wide - left) / 2, 48, 46, wide - left - 36, ink));
            var r = new Raster(w, h);
            r.Draw(d, 0, 0, w, h);
            if (team != null) r.Draw(artist.Logo(team.Logo), h * 0.12, h * 0.05, h * 0.84, h * 0.84);
            return r;
        }

        private void Panels()
        {
            Material? Printed(Texture picture)
            {
                var m = Mats.Hard(new Color(0.92f, 0.92f, 0.92f), 0.72f);
                m?.SetTexture("_BaseMap", picture);
                return m;
            }
            _ours = Printed(Texture2D.whiteTexture);
            var sheets = new Material?[Sponsors.Length];
            for (var i = 0; i < sheets.Length; i++)
            {
                var (words, font, ground, ink) = Sponsors[i];
                sheets[i] = Printed(Designs.Picture(Board(words, font, ground, ink), words));
            }
            // Every third board is the home team's.
            int count = 0, next = 0;
            Material? Next() => count++ % 3 == 1 ? _ours : sheets[next++ % sheets.Length];
            const float step = 4.4f;
            foreach (var s in new[] { 1, -1 })
            {
                for (var k = -4; k <= 4; k++) Panel(new Vector3(k * step, 0, s * ((float)RinkGeometry.HalfWidth - 0.012f)), new Vector3(0, 0, s), Next());
                foreach (var z in new[] { -2.1f, 2.1f }) Panel(new Vector3(s * ((float)RinkGeometry.HalfLength - 0.012f), 0, z), new Vector3(s, 0, 0), Next());
            }
        }

        private void Panel(Vector3 at, Vector3 out_, Material? m) => Sign("Board", at, out_, 1.95f, 0.27f, 1.03f, m);

        /// <summary>A picture on a wall, read from the ice. <paramref name="out_"/> points away from it.</summary>
        private void Sign(string name, Vector3 at, Vector3 out_, float half, float y0, float y1, Material? m, Transform? on = null)
        {
            var right = Vector3.Cross(Vector3.up, out_);
            var mb = new MeshBuilder { Uv = (p, _) => new Vector2(Vector3.Dot(p - at, right) / (2 * half) + 0.5f, (p.y - y0) / (y1 - y0)) };
            Vector3 P(float s, float y) => at + right * (s * half) + Vector3.up * y;
            mb.Face(P(-1, y0), P(1, y0), P(1, y1), P(-1, y1), -out_);
            mb.Spawn(name, on != null ? on : transform, m);
        }

        // ------------------------------------------------------------------ the men waiting

        /// <summary>A man standing still or sitting, as a plain mesh: cheap enough for two full benches.</summary>
        private static Mesh Posed(PlayerModel m, bool sitting, float hunch, float turn, float hands)
        {
            m.MoveHips(new Vector3(0, sitting ? 0.58f : 1.0f, 0));
            m.Turn(Bone.Hips, Quaternion.Euler(sitting ? -6 : 0, 0, 0));
            m.Turn(Bone.Spine, Quaternion.Euler(sitting ? 8 + hunch * 0.5f : 0, turn * 0.2f, 0));
            m.Turn(Bone.Chest, Quaternion.Euler(sitting ? 12 + hunch : 3, turn * 0.4f, 0));
            m.Turn(Bone.Neck, Quaternion.Euler(sitting ? 10 + hunch * 0.6f : 0, turn * 0.7f, 0));
            m.Turn(Bone.Head, Quaternion.Euler(sitting ? 4 : 2, turn, 0));
            foreach (var s in new[] { -1f, 1f })
            {
                var left = s < 0;
                m.Reach(left ? Bone.ThighL : Bone.ThighR, left ? Bone.ShinL : Bone.ShinR, left ? Bone.FootL : Bone.FootR, new Vector3(s * (sitting ? 0.17f : 0.13f), 0.17f, sitting ? 0.44f : 0), new Vector3(s * 0.15f, 0.4f, 1));
                // On his knees; or, on his feet, clasped behind him.
                var hand = sitting ? new Vector3(s * (0.13f + hands * 0.05f), 0.70f + hands * 0.05f, 0.40f + 0.04f * s * hands) : new Vector3(s * 0.05f, 0.98f + 0.02f * s, -0.24f);
                m.Reach(left ? Bone.UpperArmL : Bone.UpperArmR, left ? Bone.ForearmL : Bone.ForearmR, left ? Bone.HandL : Bone.HandR, hand, sitting ? new Vector3(s, -0.3f, -0.4f) : new Vector3(s, 0, -0.6f));
            }
            return Baked(m, Far(m));
        }

        private static SkinnedMeshRenderer Far(PlayerModel m) => Array.Find(m.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name.EndsWith("Far") && r.name != "Far") ?? m.Skin!;

        private static Mesh Baked(PlayerModel m, SkinnedMeshRenderer skin)
        {
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            var at = m.Root.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            mesh.vertices = Array.ConvertAll(mesh.vertices, at.MultiplyPoint3x4);
            mesh.normals = Array.ConvertAll(mesh.normals, n => at.MultiplyVector(n).normalized);
            return mesh;
        }

        /// <summary>One man's head, hair and beard, held as he holds it now.</summary>
        private static List<(Mesh Part, Material Of)> HeadOf(PlayerModel m, Look look, People.Hat hat)
        {
            m.Face(look, hat);
            var parts = new List<(Mesh, Material)>();
            foreach (var r in m.Head.Distant) parts.Add((Baked(m, r), new Material(r.sharedMaterial)));
            return parts;
        }

        /// <summary>The heads of the men who share a look, drawn together.</summary>
        private void Heads(string name, List<(List<(Mesh Part, Material Of)> Head, Matrix4x4 At)> men, Transform on)
        {
            if (men.Count == 0) return;
            for (var k = 0; k < men[0].Head.Count; k++)
            {
                var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(men.ConvertAll(h => new CombineInstance { mesh = h.Head[k].Part, transform = h.At }).ToArray(), true, true);
                var go = new GameObject(name);
                go.transform.SetParent(on, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = men[0].Head[k].Of;
            }
        }

        /// <summary>Several men in one mesh, each piece of gear still its own part, so they're drawn a piece at a time.</summary>
        private GameObject Together(string name, List<(Mesh Man, Matrix4x4 At)> men, PlayerModel dressed, Transform on, Predicate<string>? wears = null)
        {
            var skin = Far(dressed);
            var worn = new List<int>();
            for (var k = 0; k < skin.sharedMaterials.Length; k++)
                if (wears == null || wears(skin.sharedMaterials[k].name)) worn.Add(k);
            var (v, n, uv, rest, restNormal) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<Vector3>(), new List<Vector3>());
            var tris = worn.ConvertAll(_ => new List<int>());
            foreach (var (man, at) in men)
            {
                var first = v.Count;
                foreach (var p in man.vertices) v.Add(at.MultiplyPoint3x4(p));
                foreach (var d in man.normals) n.Add(at.MultiplyVector(d).normalized);
                uv.AddRange(man.uv);
                var own = new List<Vector3>();
                man.GetUVs(2, own);
                rest.AddRange(own);
                man.GetUVs(3, own);
                restNormal.AddRange(own);
                for (var k = 0; k < worn.Count; k++)
                {
                    var t = man.GetTriangles(worn[k]);
                    for (var i = 0; i < t.Length; i += 3)
                    {
                        // A bareheaded man hasn't the helmet's straps and padding either.
                        if (wears != null && rest[first + t[i]].y > 1.645f) continue;
                        for (var c = 0; c < 3; c++) tris[k].Add(first + t[i + c]);
                    }
                }
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = worn.Count };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            if (rest.Count == v.Count) mesh.SetUVs(2, rest);
            if (restNormal.Count == v.Count) mesh.SetUVs(3, restNormal);
            for (var k = 0; k < worn.Count; k++) mesh.SetTriangles(tris[k], k);
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(on, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = worn.ConvertAll(k => skin.sharedMaterials[k]).ToArray();
            return go;
        }

        private void Benches()
        {
            var rng = new System.Random(5);
            float R() => (float)rng.NextDouble();
            const float floor = 0.34f;
            var z = (float)RinkGeometry.HalfWidth + 1.42f;
            var store = new GameObject("Dressing room").transform;
            store.SetParent(transform, false);
            for (var s = 0; s < 2; s++) _dressed[s] = new PlayerModel(false, store, faced: false) { Detail = People.Detail.Far };
            var coach = new PlayerModel(false, store, faced: false) { Detail = People.Detail.Far };
            foreach (var piece in new[] { "Jersey", "Pants", "Socks", "Cuffs", "Rolls" }) coach.Paint(piece, new Color(0.075f, 0.085f, 0.12f));
            coach.Paint("Gloves", new Color(0.80f, 0.60f, 0.48f));
            var poses = new List<Mesh>();
            // Four faces to a bench are enough from out here, each on whoever sits the way it was baked.
            var looks = Array.ConvertAll(new[] { "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth" }, w => Look.Of("On the bench: " + w, 27));
            var heads = new List<List<(Mesh, Material)>[]>();
            for (var k = 0; k < 5; k++)
            {
                poses.Add(Posed(_dressed[0]!, true, 14 * R(), 50 * (R() - 0.5f), 2 * R() - 1));
                heads.Add(Array.ConvertAll(looks, l => HeadOf(_dressed[0]!, l, People.Hat.Helmet)));
            }
            var standing = Posed(coach, false, 0, 12, 0);
            var bosses = Array.ConvertAll(new[] { "Head coach", "Assistant", "Trainer" }, w => HeadOf(coach, Look.Of(w, 52), People.Hat.None));
            for (var s = 0; s < 2; s++)
            {
                var (from, to) = s == 0 ? RinkGeometry.HomeBench : RinkGeometry.AwayBench;
                var men = new List<(Mesh, Matrix4x4)>();
                const int seats = 13;
                var faces = Array.ConvertAll(new int[4], _ => new List<(List<(Mesh, Material)>, Matrix4x4)>());
                for (var k = 0; k < seats; k++)
                {
                    men.Add((poses[(k * 3 + s) % poses.Count], Matrix4x4.TRS(new Vector3(Mathf.Lerp((float)from, (float)to, (k + 0.5f) / seats), floor, z), Quaternion.Euler(0, 180 + 16 * (R() - 0.5f), 0), Vector3.one * (0.97f + 0.06f * R()))));
                    faces[k % 4].Add((heads[(k * 3 + s) % poses.Count][k % 4 + 4 * s], men[k].Item2));
                }
                var bench = Together("Bench " + s, men, _dressed[s]!, transform);
                foreach (var f in faces) Heads("Faces", f, bench.transform);
                var coaches = new List<(Mesh, Matrix4x4)>();
                foreach (var t in new[] { 0.32f, 0.55f, 0.72f }) // on their feet behind
                {
                    coaches.Add((standing, Matrix4x4.TRS(new Vector3(Mathf.Lerp((float)from, (float)to, t), floor, z + 0.62f), Quaternion.Euler(0, 180 + 50 * (R() - 0.5f), 0), Vector3.one * (0.93f + 0.06f * R()))));
                    Heads("Face", new List<(List<(Mesh, Material)>, Matrix4x4)> { (bosses[coaches.Count - 1], coaches[^1].Item2) }, transform);
                }
                Together("Coaches " + s, coaches, coach, transform, w => w != "Helmet" && w != "Visor" && w != "Straps" && w != "Steel" && w != "Holders");

                (from, to) = s == 0 ? RinkGeometry.HomePenaltyBox : RinkGeometry.AwayPenaltyBox;
                _boxed[s] = new GameObject[2];
                for (var k = 0; k < 2; k++)
                {
                    var at = Matrix4x4.TRS(new Vector3(Mathf.Lerp((float)from, (float)to, 0.36f + 0.28f * k), floor, -z), Quaternion.Euler(0, 10 - 20 * k, 0), Vector3.one);
                    _boxed[s][k] = Together($"In the box {s} {k}", new List<(Mesh, Matrix4x4)> { (poses[k + 1], at) }, _dressed[s]!, transform);
                    Heads("Face", new List<(List<(Mesh, Material)>, Matrix4x4)> { (heads[k + 1][k + 4 * s], at) }, _boxed[s][k].transform);
                    _boxed[s][k].SetActive(false);
                }
            }
            poses.ForEach(Remove);
            Remove(standing);
            foreach (var pose in heads) foreach (var h in pose) h.ForEach(p => Remove(p.Item1));
            foreach (var h in bosses) h.ForEach(p => Remove(p.Item1));
            store.gameObject.SetActive(false);
        }

        /// <summary>How many of a side's men are shown in the penalty box.</summary>
        public int InTheBox(Side side) => Array.FindAll(_boxed[(int)side], g => g.activeSelf).Length;

        // ------------------------------------------------------------------ the goal lights

        private void Lamps()
        {
            _dark = Mats.Flat(new Color(0.30f, 0.03f, 0.04f));
            _bright = Mats.Flat(new Color(1f, 0.10f, 0.08f));
            for (var i = 0; i < 2; i++)
            {
                var s = i == 0 ? 1 : -1;
                // Low, on the ledge behind the glass: up on top of it, it floated over the ice from above and looked like a puck.
                var at = new Vector3(s * ((float)RinkGeometry.HalfLength + 0.4f), 1.3f, 0);
                var glass = Shapes.Primitive(PrimitiveType.Cylinder, "Goal light", transform, _dark);
                glass.transform.localPosition = at;
                glass.transform.localScale = new Vector3(0.24f, 0.12f, 0.24f);
                var light = new GameObject("Glow").AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.transform.localPosition = new Vector3(s * ((float)RinkGeometry.HalfLength - 2.1f), (float)RinkGeometry.EndGlassTop + 0.56f, 0);
                (light.type, light.color, light.range, light.intensity, light.enabled) = (LightType.Point, new Color(1f, 0.12f, 0.08f), 16, 0, false);
                _lamps[i] = new Lamp { Light = light, Glass = glass.GetComponent<Renderer>() };
            }
        }

        /// <summary>The goal light is going at this end (+1 or -1).</summary>
        public bool Lit(int end) => _lamps[end > 0 ? 0 : 1].Left > 0;

        // ------------------------------------------------------------------ the scoreboards

        private void Scoreboards()
        {
            var frame = Mats.Flat(new Color(0.03f, 0.034f, 0.045f));
            _score = new Texture2D(768, 192, TextureFormat.RGBA32, true) { name = "Scoreboard", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            Designs.Fill(_score, new byte[768 * 192 * 4]);
            var screen = Mats.Glow(Color.white, 1.25f, _score);
            for (var i = 0; i < 2; i++) _logos[i] = Mats.Picture(Texture2D.whiteTexture, 2, Color.white);
            void Face(Transform on, Vector3 at, Vector3 out_, float half, float y0, float y1, float crest)
            {
                Sign("Score", at, out_, half, y0, y1, screen, on);
                var right = Vector3.Cross(Vector3.up, out_);
                float mid = (y0 + y1) / 2;
                // The visitors on the left.
                Sign("Logo", at - out_ * 0.05f - right * (half * 0.76f), out_, crest, mid - crest, mid + crest, _logos[1], on);
                Sign("Logo", at - out_ * 0.05f + right * (half * 0.76f), out_, crest, mid - crest, mid + crest, _logos[0], on);
            }
            void Box(Transform on, Vector3 at, Vector3 size)
            {
                var box = Shapes.Primitive(PrimitiveType.Cube, "Scoreboard", on, frame);
                box.transform.localPosition = at;
                box.transform.localScale = size;
                box.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // One in front of the suites at each end (on the wall behind the seats, in a small building)...
            foreach (var s in new[] { 1, -1 })
            {
                var end = _ends[s > 0 ? 1 : 0] = new GameObject("End scoreboard").transform;
                end.SetParent(transform, false);
                var out_ = new Vector3(s, 0, 0);
                var at = new Vector3(s * ((float)RinkGeometry.HalfLength + 15.2f), 0, 0);
                Box(end, at + new Vector3(s * 0.3f, 10.5f, 0), new Vector3(0.5f, 3.9f, 14f));
                Face(end, at, out_, 6.6f, 8.85f, 12.15f, 1.2f);
            }
            // ...and the big one over centre ice, with a ring of its own above and below.
            var hung = new GameObject("Centre scoreboard").transform;
            hung.SetParent(transform, false);
            _hung = hung.gameObject;
            const float low = 14.2f, high = 17.4f;
            Box(hung, new Vector3(0, (low + high) / 2, 0), new Vector3(8.8f, high - low + 0.7f, 6.2f));
            Box(hung, new Vector3(0, low - 0.65f, 0), new Vector3(6.6f, 0.75f, 4.6f));
            Box(hung, new Vector3(0, high + 0.85f, 0), new Vector3(7.2f, 0.9f, 5.0f));
            foreach (var s in new[] { 1, -1 })
            {
                Face(hung, new Vector3(0, 0, -s * 3.12f), new Vector3(0, 0, s), 4.25f, low, high, 0.85f);
                Face(hung, new Vector3(-s * 4.42f, 0, 0), new Vector3(s, 0, 0), 2.95f, low + 0.5f, high - 0.5f, 0.6f);
            }
            foreach (var x in new[] { -3f, 3f })
                foreach (var z in new[] { -2f, 2f }) Box(hung, new Vector3(x, 20.6f, z), new Vector3(0.05f, 5.4f, 0.05f));
            Layers.Put(hung.gameObject, Layers.Rafters);
        }

        /// <summary>Lays it out here; the painting can be done on any thread.</summary>
        private static Func<Raster> Score(string away, string home, string period, string clock)
        {
            var artist = new Artist(Designs.Parts, new[] { "#0a0f1a", "#f4f6fa" });
            var d = new Drawing(400, 100);
            d.Items.AddRange(Bar(artist, 400, 50, 104, "#0a0f1a"));
            d.Items.AddRange(Words(artist, away, "oswald", 122, 50, 62, 52, "#ffd34d"));
            d.Items.AddRange(Words(artist, home, "oswald", 278, 50, 62, 52, "#ffd34d"));
            d.Items.AddRange(Words(artist, clock, "oswald", 200, 62, 32, 92, "#ff5a4d"));
            d.Items.AddRange(Words(artist, period.ToUpperInvariant(), "oswald", 200, clock == "" ? 50 : 24, clock == "" ? 32 : 17, 92, "#c9d4e4"));
            return () =>
            {
                var r = new Raster(768, 192);
                r.Draw(d, 0, 0, 768, 192);
                return r;
            };
        }

        // ------------------------------------------------------------------ in use

        /// <summary>A new game: the home team's boards, and both teams' men on the benches.</summary>
        public void Dress(CoreMatch m, TeamKit home, TeamKit away)
        {
            var kits = new[] { home, away };
            for (var s = 0; s < 2; s++)
            {
                if (_dressed[s] is PlayerModel man) kits[s].Dress(man, "", "");
                _logos[s]?.SetTexture("_BaseMap", Designs.Logo(kits[s].Design));
                _gear?.Dress(s, kits[s].Cloth);
                foreach (var g in _boxed[s]) g.SetActive(false);
                _lamps[s].Left = 0;
            }
            _shown = _asked = "";
            if (_ours == null) return;
            var old = _panel;
            var ground = home.Design.Palette[0];
            var ink = Tone.Luminance(Tone.Parse(ground)) > 0.4 ? "#10151f" : "#f4f6fa";
            _panel = Designs.Picture(Board(m.Setup.Home.Name.ToUpperInvariant(), "oswald", ground, ink, home.Design), "Home board");
            _ours.SetTexture("_BaseMap", _panel);
            if (old != null) Remove(old);
        }

        private static void Remove(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        private readonly Transform[] _ends = new Transform[2];
        private GameObject _hung = null!;

        /// <summary>A small building has no scoreboard over centre ice, and the ones at the ends hang nearer.</summary>
        public bool Small
        {
            set
            {
                _hung.SetActive(!value);
                for (var i = 0; i < 2; i++)
                {
                    _ends[i].localPosition = value ? new Vector3((i == 1 ? 1 : -1) * -3.15f, 0.2f, 0) : Vector3.zero;
                    _ends[i].localScale = value ? new Vector3(1, 1, 0.8f) : Vector3.one;
                }
            }
        }

        /// <summary>Whether there's anybody on the benches.</summary>
        public bool Open
        {
            set
            {
                foreach (Transform t in transform)
                    if (t.name.StartsWith("Bench ", StringComparison.Ordinal) || t.name.StartsWith("Coaches ", StringComparison.Ordinal) || t.name == "Face") t.gameObject.SetActive(value);
            }
        }

        /// <summary>Follow the game, or the replay of a goal: the light goes on when the puck is in.</summary>
        public void Show(MatchFrame f, CoreMatch m, float dt)
        {
            _clock += dt;
            var scored = f.PuckInNet && f.Phase != MatchPhase.Play && f.Phase != MatchPhase.Faceoff;
            for (var i = 0; i < 2; i++)
            {
                var l = _lamps[i];
                l.Left = scored && f.Puck.X > 0 == (i == 0) ? 0.6f : Mathf.Max(0, l.Left - dt);
                var beat = 0.5f + 0.5f * Mathf.Sin(_clock * 15);
                l.Light.enabled = l.Left > 0;
                l.Light.intensity = 0.8f + 5.5f * beat; // (brighter than this, red turns white on the ice)
                l.Glass.sharedMaterial = l.Left > 0 && beat > 0.25f ? _bright : _dark;
                var inBox = (i == 0 ? m.Home : m.Away).Box.Count;
                for (var k = 0; k < 2; k++)
                    if (_boxed[i][k].activeSelf != k < inBox) _boxed[i][k].SetActive(k < inBox);
            }

            // Painted on another thread, once a second at most.
            if (_painting is { IsCompleted: true })
            {
                if (!_painting.IsFaulted && _score != null) Designs.Fill(_score, Designs.Flip(_painting.Result));
                _painting = null;
                _shown = _asked;
            }
            if (_painting != null) return;
            var (away, home) = (f.AwayScore.ToString(), f.HomeScore.ToString());
            var period = f.Phase == MatchPhase.Final ? "Final" : Hud.Period(f.Period, m.InShootout);
            var clock = f.Phase == MatchPhase.Final || m.InShootout ? "" : Hud.Clock(f.ClockLeft);
            var now = $"{away} {home} {period} {clock}".Trim();
            if (now == _shown) return;
            _asked = now;
            _painting = Work.Run(Score(away, home, period, clock));
        }

        private void OnDestroy()
        {
            if (_panel != null) Remove(_panel);
            if (_score != null) Remove(_score);
        }
    }
}
