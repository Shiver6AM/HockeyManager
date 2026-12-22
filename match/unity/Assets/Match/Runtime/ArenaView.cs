#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game
{
    /// <summary>
    /// What's around the rink: the bowl of seats, the crowd in it (more than half in the home team's colours), and the
    /// light, bright on the ice and dim in the stands. Built once; a new game only repaints the crowd.
    /// </summary>
    public sealed class ArenaView : MonoBehaviour
    {
        private const int Rows = 15;
        private const float FirstRow = 3.4f, RowDepth = 0.85f, RowRise = 0.45f, FirstHeight = 0.7f;
        private const float SeatWidth = 0.56f;
        /// <summary>The stands are in the dark: this much of a colour is left.</summary>
        private const float Dim = 0.30f;

        // Coats and shirts: the first half take team colours when a game starts.
        private static readonly Color[] Neutral =
        {
            new Color(0.75f, 0.75f, 0.78f), new Color(0.12f, 0.13f, 0.16f), new Color(0.35f, 0.38f, 0.45f), new Color(0.55f, 0.45f, 0.36f),
        };

        /// <summary>The crowd is in this many lots, mixed through the seats, that jump at their own moments.</summary>
        private const int Lots = 6;

        private readonly List<Material?> _shirts = new List<Material?>();
        private readonly List<(Transform Who, int Lot)> _fans = new List<(Transform, int)>();
        private float _time, _up;

        /// <summary>The home crowd on its feet: 0 sits, 1 jumps.</summary>
        public void Cheer(float cheer, float dt)
        {
            _time += dt;
            var was = _up;
            _up = Mathf.Lerp(_up, Mathf.InverseLerp(0.25f, 0.8f, cheer), 1 - Mathf.Exp(-6 * dt));
            if (was < 0.002f && _up < 0.002f) return;
            foreach (var (who, lot) in _fans)
            {
                var hop = Mathf.Abs(Mathf.Sin(_time * (6.4f + 0.45f * lot) + lot * 1.7f));
                who.localPosition = new Vector3(0, _up < 0.002f ? 0 : _up * (0.10f + 0.24f * hop), 0);
            }
        }

        public static ArenaView Build(Transform parent)
        {
            var go = new GameObject("Arena");
            go.transform.SetParent(parent, false);
            var a = go.AddComponent<ArenaView>();
            a.Light();
            a.Stands();
            return a;
        }

        /// <summary>Dress the crowd: mostly the home team's colours, some of the visitors'.</summary>
        public void Dress(Color home, Color homeTrim, Color away)
        {
            var c = new[] { home, home, homeTrim, away };
            for (var i = 0; i < _shirts.Count && i < c.Length; i++) Tint(_shirts[i], c[i]);
        }

        private static void Tint(Material? m, Color c)
        {
            if (m == null) return;
            c = Color.Lerp(c, Color.gray, 0.15f) * Dim;
            c.a = 1;
            m.SetColor("_BaseColor", c);
        }

        /// <summary>A material of its own that takes light and gives back no shine.</summary>
        private static Material? Dull(Color c)
        {
            var template = Mats.Solid(Color.white);
            if (template == null) return null;
            var m = new Material(template);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0);
            m.SetFloat("_SpecularHighlights", 0);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            return m;
        }

        private void Light()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.52f, 0.55f, 0.60f);
            RenderSettings.ambientEquatorColor = new Color(0.40f, 0.43f, 0.48f);
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.45f, 0.50f); // light coming back up off the ice
            RenderSettings.reflectionIntensity = 0;
        }

        /// <summary>A point on the ring <paramref name="out_"/> metres outside the boards, <paramref name="k"/> of the way round.</summary>
        private static List<(Vector3 At, Vector3 Out)> Ring(float out_, int perCorner)
        {
            var pts = new List<(Vector3, Vector3)>();
            var cx = (float)(RinkGeometry.HalfLength - RinkGeometry.CornerRadius);
            var cz = (float)(RinkGeometry.HalfWidth - RinkGeometry.CornerRadius);
            var r = (float)RinkGeometry.CornerRadius + out_;
            foreach (var (x, z, start) in new[] { (cx, cz, 0f), (-cx, cz, 90f), (-cx, -cz, 180f), (cx, -cz, 270f) })
                for (var i = 0; i <= perCorner; i++)
                {
                    var a = (start + 90f * i / perCorner) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    pts.Add((new Vector3(x, 0, z) + dir * r, dir));
                }
            return pts;
        }

        private void Stands()
        {
            // The walkway round the boards, then a step for each row, then a wall.
            var concrete = new MeshBuilder();
            const int corner = 14;
            void Band(float r0, float h0, float r1, float h1)
            {
                var a = Ring(r0, corner);
                var b = Ring(r1, corner);
                for (var i = 0; i < a.Count; i++)
                {
                    var j = (i + 1) % a.Count;
                    concrete.Quad(a[i].At + Vector3.up * h0, a[j].At + Vector3.up * h0, b[j].At + Vector3.up * h1, b[i].At + Vector3.up * h1);
                }
            }
            Band(0.05f, -0.02f, FirstRow, -0.02f);
            var top = FirstHeight;
            Band(FirstRow, -0.02f, FirstRow, FirstHeight);
            for (var row = 0; row < Rows; row++)
            {
                var r = FirstRow + row * RowDepth;
                top = FirstHeight + row * RowRise;
                Band(r, top, r + RowDepth, top);
                Band(r + RowDepth, top, r + RowDepth, top + RowRise);
            }
            Band(FirstRow + Rows * RowDepth, top + RowRise, FirstRow + Rows * RowDepth + 5, top + RowRise);
            Band(FirstRow + Rows * RowDepth + 5, top + RowRise, FirstRow + Rows * RowDepth + 5, top + 5);
            concrete.Spawn("Stands", transform, Dull(new Color(0.055f, 0.065f, 0.09f)));

            // People, sorted by what they wear. Seats left empty here and there, and stairs every so often.
            var rng = new System.Random(20260703);
            var colours = 4 + Neutral.Length;
            var shirts = new MeshBuilder[Lots, colours];
            var skin = new MeshBuilder[Lots];
            for (var l = 0; l < Lots; l++)
            {
                skin[l] = new MeshBuilder();
                for (var i = 0; i < colours; i++) shirts[l, i] = new MeshBuilder();
            }
            // The visitors' fans stay in their seats, faces and all.
            var glum = new MeshBuilder();
            const int visitor = 3;
            for (var row = 0; row < Rows; row++)
            {
                var ring = Ring(FirstRow + row * RowDepth + 0.45f, corner);
                var h = FirstHeight + row * RowRise;
                float along = 0, next = 0;
                for (var i = 0; i < ring.Count; i++)
                {
                    var (a, outA) = ring[i];
                    var (b, outB) = ring[(i + 1) % ring.Count];
                    var len = Vector3.Distance(a, b);
                    for (; next < along + len; next += SeatWidth)
                    {
                        if (next % 13f < 1.3f || rng.NextDouble() < 0.10) continue; // stairs, and empty seats
                        var t = (next - along) / len;
                        var dir = Vector3.Lerp(outA, outB, t).normalized;
                        var at = Vector3.Lerp(a, b, t) + dir * (float)(rng.NextDouble() * 0.1) + Vector3.up * h;
                        var stand = (float)rng.NextDouble() * 0.12f;
                        var pick = rng.NextDouble();
                        var k = pick < 0.24 ? 0 : pick < 0.44 ? 1 : pick < 0.56 ? 2 : pick < 0.62 ? 3 : 4 + rng.Next(Neutral.Length);
                        var lot = rng.Next(Lots);
                        Person(shirts[lot, k], at, dir, 0.23f, 0.15f, 0.30f, 0.92f + stand);
                        Person(k == visitor ? glum : skin[lot], at, dir, 0.09f, 0.10f, 0.94f + stand, 1.17f + stand);
                    }
                    along += len;
                }
            }
            for (var i = 0; i < colours; i++)
            {
                var m = Dull(Color.white);
                Tint(m, i < 4 ? Neutral[i % Neutral.Length] : Neutral[i - 4]);
                _shirts.Add(m);
                for (var l = 0; l < Lots; l++)
                {
                    var fans = shirts[l, i].Spawn($"Crowd {i} {l}", transform, m);
                    if (i != visitor) _fans.Add((fans.transform, l));
                }
            }
            var faces = Dull(new Color(0.62f * Dim, 0.47f * Dim, 0.38f * Dim));
            for (var l = 0; l < Lots; l++) _fans.Add((skin[l].Spawn("Faces " + l, transform, faces).transform, l));
            glum.Spawn("Visitors' faces", transform, faces);
        }

        /// <summary>A box from <paramref name="y0"/> to <paramref name="y1"/>, without the sides nobody sees.</summary>
        private static void Person(MeshBuilder mb, Vector3 at, Vector3 away, float half, float deep, float y0, float y1)
        {
            var side = new Vector3(-away.z, 0, away.x) * half;
            var back = away * deep;
            Vector3 P(float s, float d, float y) => at + side * s + back * d + Vector3.up * y;
            mb.Face(P(-1, -1, y0), P(1, -1, y0), P(0.8f, -1, y1), P(-0.8f, -1, y1), -away);
            mb.Face(P(-0.8f, -1, y1), P(0.8f, -1, y1), P(0.8f, 1, y1), P(-0.8f, 1, y1), Vector3.up);
        }
    }
}
