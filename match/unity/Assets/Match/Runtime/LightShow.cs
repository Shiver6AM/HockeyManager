#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game
{
    /// <summary>
    /// What hangs from the roof for a night like this: eight lamps that move, with their beams in the haze, the home team's crest
    /// thrown on the ice, everybody's phones, and smoke where the players come out.
    /// </summary>
    public sealed class LightShow
    {
        public const int Lamps = 8;
        private const float High = 20.6f;

        private sealed class Mover
        {
            public Light Light = null!;
            public Transform Head = null!, Beam = null!;
            public Material? Haze;
            public Vector3 At, Going;
        }

        private readonly GameObject _root;
        private readonly Mover[] _movers = new Mover[Lamps];
        private readonly Material? _crest, _phones;
        private readonly Transform _picture;
        private readonly ParticleSystem _smoke;
        private readonly Light _gate;
        private readonly Color _one, _two;
        private readonly List<Object> _made = new List<Object>();

        /// <summary>How bright the lamps are, and how many phones are up, 0 to 1.</summary>
        public float Bright { get; private set; }
        public float Phones { get; private set; }

        public LightShow(Transform parent, Color one, Color two, Texture? crest, Vector3[] heads, bool small)
        {
            _root = new GameObject("Light show");
            _root.transform.SetParent(parent, false);
            (_one, _two) = (Light(one), Light(two));
            var cone = Cone();
            _made.Add(cone);
            var high = small ? 17.5f : High;
            for (var i = 0; i < Lamps; i++)
            {
                var m = _movers[i] = new Mover();
                m.Head = new GameObject("Mover").transform;
                m.Head.SetParent(_root.transform, false);
                m.Head.localPosition = new Vector3((i % 4 - 1.5f) * 13, high, i < 4 ? -9.8f : 9.8f);
                m.Light = m.Head.gameObject.AddComponent<Light>();
                (m.Light.type, m.Light.range, m.Light.spotAngle, m.Light.innerSpotAngle, m.Light.shadows) = (LightType.Spot, 46, 13, 8, LightShadows.None);
                m.Beam = new GameObject("Beam").transform;
                m.Beam.SetParent(m.Head, false);
                m.Beam.gameObject.AddComponent<MeshFilter>().sharedMesh = cone;
                m.Haze = Mats.Of("Beam");
                if (m.Haze != null) _made.Add(m.Haze);
                Draw(m.Beam.gameObject, m.Haze);
            }

            _picture = new GameObject("Crest on the ice").transform;
            _picture.SetParent(_root.transform, false);
            var quad = new Mesh { name = "Crest on the ice" };
            quad.SetVertices(new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) });
            quad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            quad.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            quad.RecalculateBounds();
            _made.Add(quad);
            _picture.gameObject.AddComponent<MeshFilter>().sharedMesh = quad;
            _crest = Mats.Of("Beam");
            if (_crest != null)
            {
                _made.Add(_crest);
                _crest.SetFloat("_Picture", 1);
                if (crest != null) _crest.SetTexture("_BaseMap", crest);
            }
            Draw(_picture.gameObject, _crest);

            _phones = Mats.Of("Phones");
            if (_phones != null) _made.Add(_phones);
            var up = new GameObject("Phones");
            up.transform.SetParent(_root.transform, false);
            var lit = Held(heads);
            _made.Add(lit);
            up.AddComponent<MeshFilter>().sharedMesh = lit;
            Draw(up, _phones);

            _smoke = Smoke();
            _gate = new GameObject("Gate").AddComponent<Light>();
            _gate.transform.SetParent(_root.transform, false);
            (_gate.type, _gate.range, _gate.spotAngle, _gate.innerSpotAngle, _gate.shadows) = (LightType.Spot, 30, 74, 20, LightShadows.Soft);
            Set(0, 0);
        }

        public void Dispose()
        {
            foreach (var o in _made)
                if (Application.isPlaying) Object.Destroy(o);
                else Object.DestroyImmediate(o);
            if (Application.isPlaying) Object.Destroy(_root);
            else Object.DestroyImmediate(_root);
        }

        /// <summary>A lamp's light in a team's colour: never too dark to see by, and still that colour.</summary>
        public static Color Light(Color c)
        {
            Color.RGBToHSV(c, out var h, out var s, out var v);
            return v < 0.12f || s < 0.12f ? Color.white : Color.HSVToRGB(h, Mathf.Min(s, 0.86f), 1);
        }

        private static void Draw(GameObject o, Material? m)
        {
            var r = o.AddComponent<MeshRenderer>();
            (r.sharedMaterial, r.shadowCastingMode, r.receiveShadows) = (m, ShadowCastingMode.Off, false);
        }

        /// <summary>Open at both ends, a metre long: how far down it is goes up the picture.</summary>
        private static Mesh Cone()
        {
            const int round = 28, along = 5;
            var (at, n, uv, tris) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
            var wide = Mathf.Tan(6.2f * Mathf.Deg2Rad);
            for (var k = 0; k <= along; k++)
                for (var i = 0; i <= round; i++)
                {
                    var a = i * Mathf.PI * 2 / round;
                    var way = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                    var z = k / (float)along;
                    at.Add(way * (0.006f + z * wide) + Vector3.forward * z);
                    n.Add(way);
                    uv.Add(new Vector2(i / (float)round, z));
                }
            for (var k = 0; k < along; k++)
                for (var i = 0; i < round; i++)
                {
                    var a = k * (round + 1) + i;
                    tris.AddRange(new[] { a, a + 1, a + round + 1, a + 1, a + round + 2, a + round + 1 });
                }
            var m = new Mesh { name = "Beam" };
            m.SetVertices(at);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>One in four of them has a phone up, over his head.</summary>
        private static Mesh Held(Vector3[] heads)
        {
            var rng = new System.Random(77);
            var (at, uv, own, tris) = (new List<Vector3>(), new List<Vector2>(), new List<Vector2>(), new List<int>());
            foreach (var h in heads)
            {
                if (rng.NextDouble() > 0.27) continue;
                var (i, p) = (at.Count, h + new Vector3(0, 0.25f + 0.2f * (float)rng.NextDouble(), 0));
                var o = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble() * 0.95f);
                foreach (var c in new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up })
                {
                    at.Add(p);
                    uv.Add(c);
                    own.Add(o);
                }
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            var m = new Mesh { name = "Phones", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(at);
            m.SetUVs(0, uv);
            m.SetUVs(1, own);
            m.SetTriangles(tris, 0);
            m.bounds = new Bounds(new Vector3(0, 10, 0), new Vector3(160, 60, 140));
            return m;
        }

        private ParticleSystem Smoke()
        {
            var p = new GameObject("Smoke").AddComponent<ParticleSystem>();
            p.transform.SetParent(_root.transform, false);
            p.Stop();
            var main = p.main;
            (main.maxParticles, main.simulationSpace, main.gravityModifier) = (260, ParticleSystemSimulationSpace.World, -0.004f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 4.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.3f, 2.9f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            main.startColor = new Color(1, 1, 1, 0.16f);
            var e = p.emission;
            e.rateOverTime = 0;
            var shape = p.shape;
            (shape.shapeType, shape.scale) = (ParticleSystemShapeType.Box, new Vector3(3.4f, 0.5f, 1.2f));
            var size = p.sizeOverLifetime;
            (size.enabled, size.size) = (true, new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.55f, 1, 1.7f)));
            var colour = p.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.18f), new GradientAlphaKey(0, 1) });
            colour.color = fade;
            var r = p.GetComponent<ParticleSystemRenderer>();
            var puff = new Material(Mats.Lines()) { mainTexture = Shapes.SoftSpot };
            _made.Add(puff);
            r.sharedMaterial = puff;
            return p;
        }

        /// <summary>How much of it is on.</summary>
        public void Set(float bright, float phones)
        {
            (Bright, Phones) = (bright, phones);
            foreach (var m in _movers) m.Head.gameObject.SetActive(bright > 0.005f);
            _picture.gameObject.SetActive(bright > 0.005f);
            _phones?.SetFloat("_On", phones);
            if (bright <= 0.005f) Gate(Vector3.zero, Vector3.right, 0);
        }

        /// <summary>
        /// Where they point at this moment. <paramref name="on"/> is who they're on: four lamps go to him (two, when <paramref name="also"/> is who came before him), the others wander. <paramref name="crest"/>:
        /// how big the crest on the ice is, and how bright.
        /// </summary>
        public void Point(float t, float dt, (float Size, float Bright) crest, Vector3? on = null, Vector3? also = null)
        {
            var pulse = 0.5f + 0.5f * Mathf.Cos(t * Mathf.PI * 2 * 122 / 60 / 2);
            for (var i = 0; i < Lamps; i++)
            {
                var m = _movers[i];
                var turn = t * (0.55f + 0.07f * i) * (i % 2 == 0 ? 1 : -1) + i * 1.9f;
                var to = on is { } him && i % 4 is 1 or 2 ? (i > 3 ? also ?? him : him) : new Vector3(Mathf.Cos(turn) * 19 + (i % 4 - 1.5f) * 4, 0, Mathf.Sin(turn * 1.3f) * 10.5f);
                m.At = m.At == Vector3.zero || dt <= 0 ? to : Vector3.SmoothDamp(m.At, to, ref m.Going, 0.16f, 200, dt);
                var way = m.At - m.Head.position;
                m.Head.rotation = Quaternion.LookRotation(way, Mathf.Abs(way.normalized.y) > 0.98f ? Vector3.forward : Vector3.up);
                m.Beam.localScale = Vector3.one * (way.magnitude * 1.02f);
                var c = on != null && i % 4 is 1 or 2 ? Color.Lerp(Color.white, _one, 0.18f) : i % 3 == 0 ? _two : _one;
                m.Light.color = c;
                // (Four of them on one man are as bright as they need to be.)
                m.Light.intensity = (on != null && i % 4 is 1 or 2 ? (also == null ? 1500 : 2600) : 5200) * Bright * (0.75f + 0.25f * pulse);
                m.Haze?.SetColor("_BaseColor", c * (0.34f * Bright * (0.7f + 0.3f * pulse)));
            }
            _picture.localPosition = new Vector3(0, 0.03f, 0);
            _picture.localRotation = Quaternion.Euler(0, t * 9, 0);
            _picture.localScale = Vector3.one * Mathf.Max(0.01f, crest.Size * (1 + 0.03f * pulse));
            _crest?.SetColor("_BaseColor", Color.white * (crest.Bright * Bright * (0.85f + 0.15f * pulse)));
        }

        /// <summary>The lamp behind the men coming out, and the smoke they come through.</summary>
        public void Gate(Vector3 at, Vector3 way, float much)
        {
            _gate.enabled = much > 0;
            var e = _smoke.emission;
            e.rateOverTime = 46 * much;
            if (much <= 0)
            {
                if (_smoke.isPlaying) _smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            _gate.transform.localPosition = at - way * 2.2f + Vector3.up * 3.6f;
            _gate.transform.localRotation = Quaternion.LookRotation(way * 6 + Vector3.down * 2.6f);
            (_gate.color, _gate.intensity) = (Color.Lerp(Color.white, _one, 0.35f), 900 * much);
            _smoke.transform.localPosition = at + Vector3.up * 0.35f;
            _smoke.transform.localRotation = Quaternion.LookRotation(way);
            if (!_smoke.isPlaying) _smoke.Play();
        }
    }
}
