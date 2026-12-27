#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;
using Side = HockeyGM.Match.Sim.Side;

namespace HockeyGM.Game
{
    /// <summary>
    /// A scene played by the game's own players and not cut from a game: the walk out before a night that counts, and a lap with the Cup. Where
    /// everybody is comes from here, frame by frame, and how they move from the same place as in a match.
    /// </summary>
    public sealed class StageFilm
    {
        public readonly string Kind;
        public readonly float Seconds;
        public float Age { get; private set; }
        public bool Over => Age >= Seconds;
        /// <summary>How black the picture is, or how white: he walks out into the light.</summary>
        public float Black { get; private set; } = 1;
        public float White { get; private set; }
        /// <summary>How loud the building is, 0 to 1, and how low its lights are.</summary>
        public float Cheer { get; private set; }
        public float Buzz { get; private set; }
        public Vector3? Watched { get; private set; }
        public MatchFrame Frame => _b;

        private readonly CoreMatch _m;
        private readonly MatchView _view;
        private readonly int _him;
        private readonly int[] _men;
        private readonly MatchFrame _a = new MatchFrame(), _b = new MatchFrame();
        private readonly GameObject _set;
        private Transform? _cup;
        private readonly List<ParticleSystem> _paper = new List<ParticleSystem>();
        private int _cut = -1;
        private Vector3 _eye, _look;

        /// <summary>The corridor is a long way from the ice: nothing of the building is in it.</summary>
        private const float TunnelX = 400, TunnelLong = 17;

        public StageFilm(string kind, CoreMatch m, int him, MatchView view, Transform parent)
        {
            (Kind, _m, _him, _view) = (kind, m, him, view);
            Seconds = kind == "cup" ? 17 : 13.5f;
            var side = m.Players[him].Side;
            _men = m.Players.Where(p => p.Side == side && !p.IsGoalie && p.Index != him).Select(p => p.Index).Take(kind == "cup" ? 9 : 5).ToArray();
            _set = new GameObject("Set");
            _set.transform.SetParent(parent, false);
            _b.Capture(m);
            for (var i = 0; i < _b.Players.Length; i++) _b.Players[i].OnIce = false;
            _b.Phase = MatchPhase.Stoppage;
            _b.Carrier = -1;
            _b.Puck = new Vec3(0, 40, 0);
            _a.CopyFrom(_b);
            var kit = side == Side.Home ? view.Home : view.Away;
            if (kind == "cup") Trophy();
            else Corridor(kit.Cloth, kit.Second);
            if (kind != "cup") return;
            view.Figure(him).Model.Stick.gameObject.SetActive(false); // somebody else has it
            // (The way he enjoys it goes by who he is and the score: this one is with both arms up.)
            var all = 4 + (4 - him * 7 % 4) % 4;
            (_b.HomeScore, _b.AwayScore) = (all / 2 + 1, (all - 1) / 2);
            (_b.Period, _b.ClockLeft) = (3, 0);
        }

        public void Dispose()
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(_set);
            else UnityEngine.Object.DestroyImmediate(_set);
        }

        // ------------------------------------------------------------------ frame by frame

        public void Step(Camera camera, float dt, bool film = true)
        {
            Age += dt;
            _a.CopyFrom(_b);
            _b.Tick++;
            var (place, face, go) = Kind == "cup" ? Lap(0) : Walk(0);
            Put(_him, place, face, go);
            for (var k = 0; k < _men.Length; k++)
            {
                (place, face, go) = Kind == "cup" ? Lap(k + 1) : Walk(k + 1);
                Put(_men[k], place, face, go);
            }
            if (Kind == "cup") _b.Scorer = _him;
            // (It's the same moment twice: nothing here is between two ticks.)
            // They look where they're going, or at what he's holding up.
            var seen = Kind == "cup" ? _view.Player(_him).position + _view.Player(_him).forward * 0.7f + Vector3.up * 2.2f : new Vector3(TunnelX + 60, 1.7f, 0);
            _b.Puck = new Vec3(seen.x, seen.z, seen.y);
            _view.Apply(_b, _b, 1, -1, camera, -1, dt);
            if (Kind != "cup")
            {
                // On their feet, not skating: it's rubber they're on.
                for (var k = 0; k <= _men.Length; k++)
                {
                    var i = k == 0 ? _him : _men[k - 1];
                    var gone = _view.Player(i).position.x - TunnelX + k * 0.47f;
                    _view.Figure(i).Motion.Walk(Age + k, gone);
                }
            }
            if (_cup != null) Lift(dt);
            if (Kind == "cup") Cup(camera, dt, film);
            else Tunnel(camera, dt, film);
        }

        private void Put(int i, Vector3 at, Vector3 face, Vector3 go)
        {
            ref var p = ref _b.Players[i];
            p.OnIce = true;
            p.Position = Coords.ToCore(at);
            p.Velocity = Coords.ToCore(go);
            p.Facing = Math.Atan2(face.z, face.x);
            p.Move = go.magnitude > 0.5f ? Coords.ToCore(face.normalized) : Vec2.Zero;
            var hand = (float)_m.Players[i].Hand;
            p.Blade = Coords.ToCore(at + face.normalized * 0.95f + Vector3.Cross(Vector3.up, face.normalized) * (0.45f * hand));
        }

        private void Shoot(Camera camera, int cut, Vector3 eye, Vector3 look, float fov, float quick, float dt)
        {
            var fresh = cut != _cut;
            _cut = cut;
            _eye = fresh ? eye : Vector3.Lerp(_eye, eye, 1 - Mathf.Exp(-quick * dt));
            _look = fresh ? look : Vector3.Lerp(_look, look, 1 - Mathf.Exp(-quick * dt));
            camera.transform.SetPositionAndRotation(_eye, Quaternion.LookRotation(_look - _eye, Vector3.up));
            camera.fieldOfView = fov;
        }

        // ------------------------------------------------------------------ the walk out

        /// <summary>In a line, and he's the end of it: rookies go out last.</summary>
        private (Vector3, Vector3, Vector3) Walk(int k)
        {
            var ahead = k == 0 ? 0 : 0.75f + k * 1.4f;
            const float pace = 0.95f;
            var x = 0.4f + Age * pace + ahead + 0.05f * Mathf.Sin(Age * 1.1f + k * 2);
            var side = 0.12f * Mathf.Sin(k * 2.4f) + 0.03f * Mathf.Sin(Age * 2.9f + k);
            return (new Vector3(TunnelX + x, 0, side), new Vector3(1, 0, 0.05f * Mathf.Sin(Age * 1.1f + k * 1.9f)), Vector3.right * pace);
        }

        private void Tunnel(Camera camera, float dt, bool film)
        {
            var him = _view.Player(_him).position;
            // It gets louder the nearer they are to it.
            var near = Mathf.Clamp01(Age / Seconds);
            (Buzz, Cheer) = (Mathf.Lerp(0.15f, 1, near * near), Mathf.InverseLerp(0.72f, 1, near) * 0.9f);
            Black = Mathf.Clamp01(1 - Age / 1.2f);
            White = Ease((Age - (Seconds - 1.6f)) / 1.5f);
            Watched = him;
            if (!film) return;
            // (On somebody's shoulder it goes up and down a little.)
            var bob = Vector3.up * (0.012f * Mathf.Sin(Age * 6.1f)) + Vector3.forward * (0.010f * Mathf.Sin(Age * 3.05f));
            if (Age < 5) Shoot(camera, 0, him + new Vector3(-1.55f, 1.80f, 0.60f) + bob, him + new Vector3(3.2f, 1.42f, -0.16f), 42, 9, dt);
            else if (Age < 8.6f) Shoot(camera, 1, him + new Vector3(1.36f, 1.58f, -0.52f) + bob, him + new Vector3(0, 1.68f, 0), 33, 30, dt);
            else
            {
                // They go, and the camera stays.
                var stop = TunnelX + 0.4f + 8.6f * 0.95f - 2.1f;
                Shoot(camera, 2, new Vector3(stop + (Age - 8.6f) * 0.25f, 0.62f, -0.55f), new Vector3(TunnelX + TunnelLong, 1.25f, 0), 38, 60, dt);
            }
        }

        private static float Ease(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(t));

        /// <summary>Block walls in the club's colour to the shoulder, rubber on the floor, pipes, too few lamps, and at the end of it the ice.</summary>
        private void Corridor(Color cloth, Color second)
        {
            const float wide = 1.35f, high = 2.75f;
            var block = Mats.Hard(new Color(0.50f, 0.51f, 0.52f), 0.18f);
            var wall = Blocks(Mats.Hard(new Color(0.56f, 0.57f, 0.58f), 0.18f), high - 1.5f);
            Color.RGBToHSV(cloth, out var h, out var s, out var v);
            var paint = Blocks(Mats.Hard(Color.HSVToRGB(h, s, Mathf.Clamp(v, 0.18f, 0.55f)), 0.35f), 1.42f);
            var line = Mats.Hard(second, 0.35f);
            var dark = Mats.Hard(new Color(0.045f, 0.047f, 0.05f), 0.28f);
            var pipe = Mats.Hard(new Color(0.32f, 0.33f, 0.35f), 0.5f, 0.6f);
            GameObject Box(string name, Material? m, float x0, float x1, float y0, float y1, float z0, float z1)
            {
                var o = Shapes.Primitive(PrimitiveType.Cube, name, _set.transform, m);
                o.transform.localPosition = new Vector3(TunnelX + (x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
                o.transform.localScale = new Vector3(x1 - x0, y1 - y0, z1 - z0);
                return o;
            }
            Box("Floor", dark, -4, TunnelLong, -0.1f, 0, -wide - 0.3f, wide + 0.3f);
            Box("Roof", block, -4, TunnelLong, high, high + 0.1f, -wide - 0.3f, wide + 0.3f);
            Box("Back", block, -4.2f, -4, 0, high, -wide, wide);
            foreach (var side in new[] { -1, 1 })
            {
                float In(float d) => side * (wide - d);
                void Strip(string name, Material? m, float y0, float y1, float d) => Box(name, m, -4, TunnelLong, y0, y1, Mathf.Min(In(d), side * (wide + 0.3f)), Mathf.Max(In(d), side * (wide + 0.3f)));
                Strip("Paint", paint, 0, 1.42f, 0);
                Strip("Line", line, 1.42f, 1.50f, 0.002f);
                Strip("Wall", wall, 1.50f, high, 0);
                Strip("Kick", dark, 0, 0.14f, 0.015f);
                for (var x = -4f; x < TunnelLong; x += 2.4f) Box("Rib", block, x, x + 0.16f, 0, high, Mathf.Min(In(0.09f), side * wide), Mathf.Max(In(0.09f), side * wide));
                var p = Shapes.Primitive(PrimitiveType.Cylinder, "Pipe", _set.transform, pipe);
                p.transform.localPosition = new Vector3(TunnelX + TunnelLong / 2 - 2, high - 0.22f, In(0.2f));
                p.transform.localRotation = Quaternion.Euler(0, 0, 90);
                p.transform.localScale = new Vector3(0.12f, TunnelLong / 2 + 2, 0.12f);
            }
            var lamp = Mats.Glow(new Color(1, 0.93f, 0.80f), 2.6f);
            for (var x = -2.2f; x < TunnelLong - 1; x += 4.2f)
            {
                Box("Lamp", lamp, x, x + 1.1f, high - 0.05f, high - 0.01f, -0.09f, 0.09f);
                Lamp(new Vector3(x + 0.55f, high - 0.12f, 0), new Color(1, 0.93f, 0.82f), 9, 5.5f, false);
            }
            // The way out: only light. (The rink itself is on the other side of a cut.)
            Box("Out", Mats.Glow(new Color(0.90f, 0.96f, 1f), 4.2f), TunnelLong + 0.4f, TunnelLong + 0.5f, 0, high, -wide - 0.3f, wide + 0.3f);
            var glare = new GameObject("Glare").AddComponent<Light>();
            glare.transform.SetParent(_set.transform, false);
            glare.transform.localPosition = new Vector3(TunnelX + TunnelLong + 1.5f, 2.3f, 0);
            glare.transform.localRotation = Quaternion.LookRotation(new Vector3(-1, -0.1f, 0));
            (glare.type, glare.color, glare.intensity, glare.range, glare.spotAngle, glare.innerSpotAngle, glare.shadows) = (LightType.Spot, new Color(0.85f, 0.94f, 1f), 230, 26, 62, 30, LightShadows.Soft);
        }

        private static Texture2D? _blocks;

        /// <summary>Laid in courses of 40 by 20 centimetres, each a little lighter or darker than the next.</summary>
        private static Material? Blocks(Material? m, float tall)
        {
            if (m == null) return m;
            if (_blocks == null)
            {
                const int w = 512, h = 256, many = 4, courses = 4; // a piece of wall 1.6 by 0.8 metres
                _blocks = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Blocks", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.HideAndDontSave };
                var rng = new System.Random(5);
                var shade = new float[many * courses];
                for (var i = 0; i < shade.Length; i++) shade[i] = 0.90f + 0.10f * (float)rng.NextDouble();
                var px = new Color[w * h];
                for (var y = 0; y < h; y++)
                    for (var x = 0; x < w; x++)
                    {
                        var row = y * courses / h;
                        var along = (x + (row & 1) * w / many / 2) % w;
                        var (dx, dy) = (along % (w / many), y % (h / courses));
                        var edge = Mathf.Min(Mathf.Min(dx, w / many - 1 - dx), Mathf.Min(dy, h / courses - 1 - dy));
                        var c = shade[row * many + along * many / w] * Mathf.Lerp(0.52f, 1, Mathf.Clamp01(edge / 2.2f)) * (0.96f + 0.04f * (float)rng.NextDouble());
                        px[y * w + x] = new Color(c, c, c);
                    }
                _blocks.SetPixels(px);
                _blocks.Apply(true, true);
            }
            m.SetTexture("_BaseMap", _blocks);
            m.SetTextureScale("_BaseMap", new Vector2((TunnelLong + 4) / 1.6f, tall / 0.8f));
            return m;
        }

        private void Lamp(Vector3 at, Color c, float power, float range, bool shadows)
        {
            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(_set.transform, false);
            l.transform.localPosition = new Vector3(TunnelX, 0, 0) + at;
            (l.type, l.color, l.intensity, l.range, l.shadows) = (LightType.Point, c, power, range, shadows ? LightShadows.Soft : LightShadows.None);
        }

        // ------------------------------------------------------------------ the Cup

        /// <summary>Once round the middle, everybody after him.</summary>
        private (Vector3, Vector3, Vector3) Lap(int k)
        {
            const float round = 7.2f, pace = 2.3f;
            var behind = k == 0 ? 0 : 1.7f + (k - 1) / 2 * 1.5f + (k % 2) * 0.5f;
            var out_ = k == 0 ? 0 : (k % 2 == 0 ? 1.05f : -0.95f) + 0.25f * Mathf.Sin(k * 1.7f + Age * 0.8f);
            var turn = -2.2f + (Age * pace - behind) / round;
            var way = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            var ahead = new Vector3(-way.z, 0, way.x);
            return (way * (round + out_), ahead, ahead * pace);
        }

        private void Cup(Camera camera, float dt, bool film)
        {
            var man = _view.Player(_him);
            var (him, ahead, right) = (man.position, man.forward, man.right);
            (Buzz, Cheer) = (1, 1);
            Black = Mathf.Clamp01(Mathf.Max(1 - Age / 0.9f, (Age - (Seconds - 1.6f)) / 1.5f));
            Watched = him;
            foreach (var p in _paper) p.transform.position = new Vector3(him.x * 0.4f, 13, him.z * 0.4f);
            if (!film) return;
            if (Age < 6.4f) Shoot(camera, 0, him + ahead * 4.4f - right * 1.1f + Vector3.up * 0.95f, him + Vector3.up * 1.62f, 33, 9, dt);
            // From under it, up into the lights.
            else if (Age < 11) Shoot(camera, 1, him + ahead * 2.35f + right * (1.15f - (Age - 6.4f) * 0.12f) + Vector3.up * 0.5f, him + Vector3.up * 1.88f, 43, 12, dt);
            else
            {
                Watched = null;
                var turn = 0.5f + Age * 0.055f;
                Shoot(camera, 2, new Vector3(Mathf.Cos(turn) * 19, 7.5f + (Age - 11) * 0.5f, -Mathf.Abs(Mathf.Sin(turn)) * 11), new Vector3(him.x * 0.55f, 1, him.z * 0.55f), 36, 60, dt);
            }
        }

        /// <summary>Over his head in both hands, on its side as they carry it: one hand at the bowl and one at the foot.</summary>
        private void Lift(float dt)
        {
            var f = _view.Figure(_him);
            var up = Ease(Age / 1.2f);
            var beat = Mathf.Sin(Age * 3.4f) * 0.035f;
            var (left, right) = f.Motion.Raise(1.0f, 0.34f, 0.12f + beat, up);
            _cup!.position = (left + right) / 2 + Vector3.up * 0.03f;
            var along = (right - left).normalized;
            _cup.rotation = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), along) * Quaternion.Euler(0, 40 + Mathf.Sin(Age * 1.3f) * 8, 0);
        }

        /// <summary>A bowl on a tall barrel of rings. (It's nobody's trophy but this league's.)</summary>
        private void Trophy()
        {
            var silver = Mats.Hard(new Color(0.80f, 0.81f, 0.83f), 0.90f, 1);
            _cup = new GameObject("The Cup").transform;
            _cup.SetParent(_set.transform, false);
            // (Radius and height, foot to rim, about its middle: turned on a lathe.)
            var rings = new List<(float R, float Y)> { (0.001f, -0.43f), (0.205f, -0.43f), (0.215f, -0.42f) };
            for (var k = 0; k < 5; k++)
            {
                var (y, r) = (-0.41f + k * 0.085f, 0.205f - k * 0.006f);
                rings.AddRange(new[] { (r, y), (r, y + 0.07f), (r - 0.012f, y + 0.076f), (r - 0.012f, y + 0.083f) });
            }
            rings.AddRange(new[] { (0.170f, 0.02f), (0.125f, 0.05f), (0.118f, 0.12f), (0.085f, 0.145f), (0.055f, 0.17f), (0.050f, 0.205f), (0.075f, 0.225f), (0.130f, 0.26f), (0.165f, 0.32f), (0.182f, 0.39f), (0.194f, 0.43f), (0.186f, 0.43f), (0.170f, 0.38f), (0.140f, 0.31f), (0.06f, 0.26f), (0.001f, 0.255f) });
            var o = new GameObject("Silver");
            o.transform.SetParent(_cup, false);
            o.AddComponent<MeshFilter>().sharedMesh = Turned(rings, 56);
            o.AddComponent<MeshRenderer>().sharedMaterial = silver;

            foreach (var colour in new[] { _view.Home.Cloth, Color.Lerp(_view.Home.Second, Color.white, 0.35f) })
            {
                var paper = new GameObject("Paper").AddComponent<ParticleSystem>();
                paper.transform.SetParent(_set.transform, false);
                paper.Stop();
                var main = paper.main;
                (main.maxParticles, main.startLifetime, main.startSpeed, main.gravityModifier, main.simulationSpace) = (1600, 11, 0.4f, 0.035f, ParticleSystemSimulationSpace.World);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
                (main.prewarm, main.loop) = (true, true);
                main.duration = 11;
                var e = paper.emission;
                e.rateOverTime = 120;
                var shape = paper.shape;
                (shape.shapeType, shape.scale) = (ParticleSystemShapeType.Box, new Vector3(26, 0.5f, 18));
                var spin = paper.rotationOverLifetime;
                (spin.enabled, spin.z) = (true, new ParticleSystem.MinMaxCurve(-3, 3));
                var noise = paper.noise;
                (noise.enabled, noise.strength, noise.frequency) = (true, 0.5f, 0.35f);
                paper.GetComponent<ParticleSystemRenderer>().sharedMaterial = Mats.Flat(colour);
                paper.Play();
                _paper.Add(paper);
            }
        }

        private static Mesh Turned(List<(float R, float Y)> rings, int round)
        {
            var (at, tris) = (new List<Vector3>(), new List<int>());
            // Each band has its own two edges, so rings stay sharp.
            for (var k = 0; k + 1 < rings.Count; k++)
            {
                var from = at.Count;
                for (var i = 0; i <= round; i++)
                {
                    var a = i * Mathf.PI * 2 / round;
                    var way = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    at.Add(way * rings[k].R + Vector3.up * rings[k].Y);
                    at.Add(way * rings[k + 1].R + Vector3.up * rings[k + 1].Y);
                }
                for (var i = 0; i < round; i++)
                {
                    var a = from + i * 2;
                    tris.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 });
                }
            }
            var mesh = new Mesh { name = "Turned" };
            mesh.SetVertices(at);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            // (Where a band closes on itself its two ends are one.)
            var n = mesh.normals;
            for (var k = 0; k + 1 < rings.Count; k++)
            {
                var from = k * (round + 1) * 2;
                for (var j = 0; j < 2; j++) n[from + j] = n[from + round * 2 + j] = (n[from + j] + n[from + round * 2 + j]).normalized;
            }
            mesh.normals = n;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
