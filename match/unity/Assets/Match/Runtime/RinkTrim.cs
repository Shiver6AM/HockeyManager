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
        private readonly Material?[] _cloth = new Material?[2], _helmets = new Material?[2], _logos = new Material?[2];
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
            for (var s = 0; s < 2; s++) (t._cloth[s], t._helmets[s]) = (Own(Color.gray), Own(Color.white));
            t.Benches();
            t.Lamps();
            t.Scoreboards();
            return t;
        }

        /// <summary>A colour that can change without changing anything else's.</summary>
        private static Material? Own(Color c)
        {
            var basis = Mats.Solid(Color.white);
            if (basis == null) return null;
            var m = new Material(basis);
            m.SetColor("_BaseColor", c);
            return m;
        }

        // ------------------------------------------------------------------ the boards

        /// <summary>Words as wide as they like for their height, but no wider than there's room for.</summary>
        private static List<DrawItem> Words(Artist artist, string words, string font, double x, double y, double tall, double room, string colour)
        {
            if (words == "") return new List<DrawItem>();
            var (_, ratio) = artist.Words(words, font, 0);
            var h = Math.Min(tall, room / ratio);
            return artist.Layer(new DesignLayer { Shape = "text", Text = words, Font = font, X = x, Y = y, W = h * ratio, H = h, Fill = new DesignFill { A = colour } }, 0);
        }

        private static List<DrawItem> Bar(Artist artist, double wide, double y, double tall, string colour) =>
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

        /// <summary>A box, standing on <paramref name="at"/>, that may be wider or narrower at the top.</summary>
        private static void Block(MeshBuilder mb, Vector3 at, Vector2 low, Vector2 high, float height)
        {
            var corners = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
            Vector3 P(Vector2 size, Vector2 c, float y) => at + new Vector3(size.x * c.x, y, size.y * c.y);
            for (var k = 0; k < 4; k++)
            {
                var (a, b) = (corners[k], corners[(k + 1) % 4]);
                mb.Face(P(low, a, 0), P(low, b, 0), P(high, b, height), P(high, a, height), new Vector3(a.x + b.x, 0, a.y + b.y));
            }
            mb.Face(P(high, corners[0], height), P(high, corners[1], height), P(high, corners[2], height), P(high, corners[3], height), Vector3.up);
        }

        private static void Ball(MeshBuilder mb, Vector3 at, float r)
        {
            const int around = 10, up = 5;
            Vector3 P(int i, int j)
            {
                var (a, b) = (i * 2 * Mathf.PI / around, Mathf.PI * (j / (float)up - 0.5f));
                return new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b));
            }
            for (var i = 0; i < around; i++)
                for (var j = 0; j < up; j++)
                {
                    var (p, q, s, t) = (P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1));
                    var out_ = p + q + s + t;
                    // At the poles two corners meet, so each half is turned the right way by itself.
                    if (j > 0) mb.Face(at + p * r, at + q * r, at + s * r, at + s * r, out_);
                    if (j < up - 1) mb.Face(at + p * r, at + s * r, at + t * r, at + t * r, out_);
                }
        }

        /// <summary>A man on a bench: what his team wears, his helmet, and the rest.</summary>
        private static void Seated(MeshBuilder cloth, MeshBuilder helmet, MeshBuilder legs, Vector3 at, float toIce, float hunch)
        {
            Block(cloth, at + new Vector3(0, 0.45f, toIce * hunch * 0.5f), new Vector2(0.22f, 0.15f), new Vector2(0.27f, 0.16f), 0.52f);
            foreach (var s in new[] { -1, 1 }) Block(cloth, at + new Vector3(s * 0.29f, 0.60f, toIce * (0.10f + hunch)), new Vector2(0.06f, 0.17f), new Vector2(0.09f, 0.11f), 0.34f);
            Ball(helmet, at + new Vector3(0, 1.13f, toIce * (0.03f + hunch)), 0.145f);
            Block(legs, at + new Vector3(0, 0.25f, toIce * 0.24f), new Vector2(0.21f, 0.26f), new Vector2(0.21f, 0.26f), 0.2f);
        }

        private void Benches()
        {
            var rng = new System.Random(5);
            var dark = Mats.Solid(new Color(0.07f, 0.08f, 0.11f));
            var skin = Mats.Solid(new Color(0.72f, 0.55f, 0.45f));
            const float floor = 0.35f;
            var z = (float)RinkGeometry.HalfWidth + 1.15f;
            for (var s = 0; s < 2; s++)
            {
                var (from, to) = s == 0 ? RinkGeometry.HomeBench : RinkGeometry.AwayBench;
                MeshBuilder cloth = new MeshBuilder(), helmet = new MeshBuilder(), legs = new MeshBuilder(), faces = new MeshBuilder();
                for (var k = 0; k < 12; k++)
                    Seated(cloth, helmet, legs, new Vector3(Mathf.Lerp((float)from, (float)to, (k + 0.5f) / 12), floor, z + (float)rng.NextDouble() * 0.08f), -1, (float)rng.NextDouble() * 0.12f);
                foreach (var t in new[] { 0.35f, 0.62f }) // the coaches, on their feet behind
                {
                    var at = new Vector3(Mathf.Lerp((float)from, (float)to, t), floor, z + 0.95f);
                    Block(legs, at, new Vector2(0.2f, 0.13f), new Vector2(0.25f, 0.14f), 1.5f);
                    Ball(faces, at + Vector3.up * 1.68f, 0.13f);
                }
                cloth.Spawn("Bench " + s, transform, _cloth[s]);
                helmet.Spawn("Bench helmets " + s, transform, _helmets[s]);
                legs.Spawn("Bench legs " + s, transform, dark);
                faces.Spawn("Coaches " + s, transform, skin);

                (from, to) = s == 0 ? RinkGeometry.HomePenaltyBox : RinkGeometry.AwayPenaltyBox;
                _boxed[s] = new GameObject[2];
                for (var k = 0; k < 2; k++)
                {
                    var root = new GameObject($"In the box {s} {k}");
                    root.transform.SetParent(transform, false);
                    (cloth, helmet, legs) = (new MeshBuilder(), new MeshBuilder(), new MeshBuilder());
                    Seated(cloth, helmet, legs, new Vector3(Mathf.Lerp((float)from, (float)to, 0.36f + 0.28f * k), floor, -z), 1, 0.12f);
                    cloth.Spawn("Man", root.transform, _cloth[s]);
                    helmet.Spawn("Helmet", root.transform, _helmets[s]);
                    legs.Spawn("Legs", root.transform, dark);
                    root.SetActive(false);
                    _boxed[s][k] = root;
                }
            }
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
            var frame = Mats.Solid(new Color(0.05f, 0.06f, 0.08f));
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
            // One in front of the suites at each end...
            foreach (var s in new[] { 1, -1 })
            {
                var out_ = new Vector3(s, 0, 0);
                var at = new Vector3(s * ((float)RinkGeometry.HalfLength + 15.2f), 0, 0);
                Box(transform, at + new Vector3(s * 0.3f, 10.5f, 0), new Vector3(0.5f, 3.9f, 14f));
                Face(transform, at, out_, 6.6f, 8.85f, 12.15f, 1.2f);
            }
            // ...and the big one over centre ice, with a ring of its own above and below.
            var hung = new GameObject("Centre scoreboard").transform;
            hung.SetParent(transform, false);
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
                _cloth[s]?.SetColor("_BaseColor", kits[s].Cloth);
                _helmets[s]?.SetColor("_BaseColor", kits[s].Second);
                _logos[s]?.SetTexture("_BaseMap", Designs.Logo(kits[s].Design));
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
