#nullable enable
using System;
using HockeyGM.Match.Rink;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// What stands about in the benches and the penalty boxes: the doors in the boards, water bottles, towels, tape and pucks on
    /// the ledge, a rack of sticks, padded seats, and the glass between a box and the people beside it.
    /// </summary>
    internal sealed class BenchTrim
    {
        private const float Floor = 0.34f, Top = (float)RinkGeometry.BoardHeight, Wall = (float)RinkGeometry.HalfWidth;
        private static readonly Vector3 Up = Vector3.up;

        private readonly MeshBuilder _vinyl = new MeshBuilder(), _steel = new MeshBuilder(), _white = new MeshBuilder(), _black = new MeshBuilder(), _seam = new MeshBuilder(), _cloth = new MeshBuilder(), _tape = new MeshBuilder(), _shafts = new MeshBuilder(), _pane = new MeshBuilder();
        private readonly MeshBuilder[] _team = { new MeshBuilder(), new MeshBuilder() };
        private readonly Material?[] _colours = new Material?[2];
        private readonly System.Random _rng = new System.Random(11);

        private float R(float a, float b) => a + (b - a) * (float)_rng.NextDouble();

        /// <summary>A place by how far along the ice it is, how far out from the face of the boards, and how high.</summary>
        private static Vector3 P(int side, float x, float outward, float up) => new Vector3(x, up, side * (Wall + outward));

        public static BenchTrim Build(Transform parent)
        {
            var t = new BenchTrim();
            for (var s = 0; s < 2; s++)
            {
                var (from, to) = s == 0 ? RinkGeometry.HomeBench : RinkGeometry.AwayBench;
                t.Bench(s, (float)from, (float)to);
                (from, to) = s == 0 ? RinkGeometry.HomePenaltyBox : RinkGeometry.AwayPenaltyBox;
                t.Box(s, (float)from, (float)to);
            }
            var on = new GameObject("Bench gear").transform;
            on.SetParent(parent, false);
            t._vinyl.Spawn("Seats", on, Mats.Hard(new Color(0.045f, 0.05f, 0.06f), 0.45f));
            t._steel.Spawn("Fittings", on, Mats.Hard(new Color(0.66f, 0.68f, 0.72f), 0.65f, 0.85f));
            t._white.Spawn("Bottles", on, Mats.Hard(new Color(0.86f, 0.87f, 0.88f), 0.5f));
            t._black.Spawn("Rubber", on, Mats.Hard(new Color(0.03f, 0.03f, 0.035f), 0.2f));
            t._seam.Spawn("Door seams", on, Mats.Hard(new Color(0.10f, 0.11f, 0.13f), 0.1f));
            t._cloth.Spawn("Towels", on, Mats.Hard(new Color(0.88f, 0.88f, 0.86f), 0.03f));
            t._tape.Spawn("Tape", on, Mats.Hard(new Color(0.80f, 0.80f, 0.78f), 0.1f));
            t._shafts.Spawn("Sticks", on, Mats.Hard(new Color(0.06f, 0.065f, 0.075f), 0.6f, 0, 0.6f));
            t._pane.Spawn("Box glass", on, Mats.Of("Glass") ?? Mats.Clear(new Color(0.8f, 0.9f, 1f, 0.05f)));
            for (var s = 0; s < 2; s++) t._team[s].Spawn("Team " + s, on, t._colours[s] = Mats.Hard(new Color(0.4f, 0.42f, 0.46f), 0.45f));
            return t;
        }

        /// <summary>The bottles, tape and pads in a team's own colour.</summary>
        public void Dress(int side, Color colour) => _colours[side]?.SetColor("_BaseColor", colour);

        // ------------------------------------------------------------------ shapes

        private static void Block(MeshBuilder m, Vector3 at, Vector3 a, Vector3 b, Vector3 c)
        {
            foreach (var s in new[] { -1f, 1f })
            {
                m.Face(at + s * a - b - c, at + s * a + b - c, at + s * a + b + c, at + s * a - b + c, s * a);
                m.Face(at + s * b - a - c, at + s * b + a - c, at + s * b + a + c, at + s * b - a + c, s * b);
                m.Face(at + s * c - a - b, at + s * c + a - b, at + s * c + a + b, at + s * c - a + b, s * c);
            }
        }

        private static void Block(MeshBuilder m, Vector3 at, float wide, float tall, float deep) => Block(m, at, Vector3.right * (wide / 2), Up * (tall / 2), Vector3.forward * (deep / 2));

        /// <summary>Turned on a lathe: a list of heights and how wide it is there.</summary>
        private static void Round(MeshBuilder m, Vector3 at, Vector3 up, int n, params (float Up, float Wide)[] by)
        {
            var a = Vector3.Cross(up, Mathf.Abs(up.y) > 0.9f ? Vector3.right : Up).normalized;
            var b = Vector3.Cross(up, a);
            Vector3 Q(int i, (float Up, float Wide) r) => at + up * r.Up + (a * Mathf.Cos(i * 2 * Mathf.PI / n) + b * Mathf.Sin(i * 2 * Mathf.PI / n)) * r.Wide;
            for (var k = 0; k + 1 < by.Length; k++)
                for (var i = 0; i < n; i++)
                {
                    var mid = (Q(i, (0, 1)) + Q(i + 1, (0, 1))) / 2 - at;
                    var slope = Vector3.Cross(Q(i + 1, by[k]) - Q(i, by[k]) + (Q(i + 1, by[k + 1]) - Q(i, by[k + 1])), Q(i, by[k + 1]) - Q(i, by[k]));
                    if (Vector3.Dot(slope, mid) < 0 && Mathf.Abs(Vector3.Dot(slope.normalized, up)) < 0.98f) slope = -slope;
                    if (Mathf.Abs(Vector3.Dot(slope.normalized, up)) >= 0.98f) slope = by[k + 1].Up >= by[k].Up && k > 0 ? up : -up;
                    m.Face(Q(i, by[k]), Q(i + 1, by[k]), Q(i + 1, by[k + 1]), Q(i, by[k + 1]), slope);
                }
        }

        // ------------------------------------------------------------------ the things

        private void Bottle(int team, Vector3 at)
        {
            Round(_white, at, Up, 10, (0, 0), (0.0001f, 0.033f), (0.012f, 0.036f), (0.075f, 0.036f), (0.088f, 0.032f), (0.10f, 0.036f), (0.155f, 0.035f), (0.172f, 0.028f));
            Round(_team[team], at, Up, 10, (0.168f, 0), (0.169f, 0.031f), (0.188f, 0.031f), (0.196f, 0.018f), (0.20f, 0.009f), (0.226f, 0.006f), (0.227f, 0));
        }

        /// <summary>Six in a wire carrier.</summary>
        private void Carrier(int team, int side, float x, float outward, float up)
        {
            for (var i = 0; i < 6; i++)
                if (R(0, 1) < 0.86f) Bottle(team, P(side, x + (i % 3 - 1) * 0.085f, outward + (i / 3 - 0.5f) * 0.085f, up + 0.006f));
            foreach (var h in new[] { 0.01f, 0.085f })
            {
                foreach (var s in new[] { -1f, 1f })
                {
                    Block(_steel, P(side, x, outward + s * 0.088f, up + h), 0.262f, 0.005f, 0.005f);
                    Block(_steel, P(side, x + s * 0.131f, outward, up + h), 0.005f, 0.005f, 0.176f);
                }
                Block(_steel, P(side, x, outward, up + h), 0.262f, 0.005f, 0.005f);
            }
            foreach (var s in new[] { -1f, 1f }) Block(_steel, P(side, x + s * 0.131f, outward, up + 0.13f), 0.005f, 0.26f, 0.005f);
            Block(_steel, P(side, x, outward, up + 0.26f), 0.267f, 0.007f, 0.007f);
        }

        /// <summary>Thrown over a rail, with folds in it.</summary>
        private void Towel(MeshBuilder m, int side, float x, float outward, float up, float wide, float front, float back)
        {
            const int n = 9;
            var (phase, spread) = (R(0, 6), R(0.7f, 1.1f));
            Vector3 Q(int i, int row)
            {
                var u = i / (float)n - 0.5f;
                var fold = Mathf.Sin(u * 19 * spread + phase) * 0.011f + Mathf.Sin(u * 8 + phase * 2) * 0.008f;
                var hem = Mathf.Sin(u * 6 + phase) * 0.018f;
                return row switch
                {
                    0 => P(side, x + u * wide, outward - 0.075f - fold, up - front + hem),
                    1 => P(side, x + u * wide * 0.97f, outward - 0.070f - fold * 0.5f, up - 0.03f),
                    2 => P(side, x + u * wide * 0.96f, outward - 0.03f, up + 0.012f + fold * 0.2f),
                    3 => P(side, x + u * wide * 0.96f, outward + 0.05f, up + 0.012f + fold * 0.2f),
                    _ => P(side, x + u * wide, outward + 0.075f + fold, up - back - hem),
                };
            }
            for (var i = 0; i < n; i++)
                for (var row = 0; row < 4; row++) m.Quad(Q(i, row), Q(i + 1, row), Q(i + 1, row + 1), Q(i, row + 1));
        }

        /// <summary>A door in the boards: where it parts from them, its hinges and its latch.</summary>
        private void Door(int side, float x, float wide, float hinge)
        {
            // Over the painted panels, which stand 12 mm out.
            foreach (var s in new[] { -1f, 1f })
            {
                Block(_seam, P(side, x + s * wide / 2, -0.013f, Top / 2 + 0.01f), 0.011f, Top - 0.04f, 0.004f);
                Block(_seam, P(side, x + s * wide / 2, 0.08f, Top + 0.001f), 0.011f, 0.003f, 0.165f);
            }
            Block(_seam, P(side, x, -0.013f, 0.045f), wide, 0.010f, 0.004f);
            foreach (var h in new[] { 0.30f, 0.88f })
            {
                Block(_steel, P(side, x + hinge * wide / 2, -0.016f, h), 0.17f, 0.045f, 0.006f);
                Round(_steel, P(side, x + hinge * wide / 2, -0.020f, h - 0.035f), Up, 8, (0, 0), (0.0001f, 0.010f), (0.07f, 0.010f), (0.0701f, 0));
            }
            // The latch is on their side of it.
            var latch = x - hinge * (wide / 2 - 0.04f);
            Block(_steel, P(side, latch, 0.19f, Top - 0.10f), 0.26f, 0.035f, 0.02f);
            Block(_steel, P(side, latch + hinge * 0.08f, 0.215f, Top - 0.04f), 0.025f, 0.14f, 0.025f);
        }

        /// <summary>A ledge on the inside of the boards to stand things on.</summary>
        private void Ledge(int side, float x, float wide)
        {
            Block(_black, P(side, x, 0.26f, Top - 0.115f), wide, 0.025f, 0.21f);
            for (var a = -0.5f; a <= 0.51f; a += 0.5f) Block(_steel, P(side, x + a * (wide - 0.1f), 0.24f, Top - 0.17f), 0.02f, 0.09f, 0.15f);
        }

        private void Roll(int side, float x, float outward, float up) =>
            Round(R(0, 1) < 0.6f ? _tape : _black, P(side, x, outward, up), Up, 14, (0, 0.022f), (0.0001f, 0.036f), (0.025f, 0.036f), (0.0251f, 0.022f), (0.002f, 0.021f));

        /// <summary>A seat as long as the bench, in pads.</summary>
        private void Pads(int team, int side, float from, float to, bool backs)
        {
            var n = Mathf.Max(1, Mathf.RoundToInt((to - from) / 1.4f));
            for (var i = 0; i < n; i++)
            {
                var (x, wide) = (Mathf.Lerp(from, to, (i + 0.5f) / n), (to - from) / n - 0.012f);
                Block(_vinyl, P(side, x, 1.42f, 0.812f), wide, 0.045f, 0.36f);
                Block(_vinyl, P(side, x, 1.42f, 0.838f), wide - 0.03f, 0.012f, 0.33f); // its edges are rounded over
                if (!backs) continue;
                Block(_team[team], P(side, x, 2.245f, 1.12f), wide, 0.50f, 0.05f);
                Block(_team[team], P(side, x, 2.215f, 1.12f), wide - 0.04f, 0.46f, 0.014f);
            }
            for (var x = from + 0.2f; x < to; x += 1.1f)
            {
                Block(_steel, P(side, x, 1.42f, 0.55f), 0.05f, 0.42f, 0.05f);
                Block(_steel, P(side, x, 1.42f, 0.36f), 0.05f, 0.03f, 0.34f);
            }
        }

        /// <summary>Sticks stood in a rack against the wall, blades up.</summary>
        private void Rack(int side, float x, int count)
        {
            var wide = count * 0.085f + 0.06f;
            foreach (var h in new[] { 0.78f, 1.42f }) Block(_steel, P(side, x, 2.20f, h), wide, 0.025f, 0.05f);
            for (var i = 0; i < count; i++)
            {
                if (R(0, 1) < 0.12f) continue;
                var at = x - wide / 2 + 0.07f + i * 0.085f + R(-0.008f, 0.008f);
                var lean = R(-0.02f, 0.02f);
                Vector3 foot = P(side, at, 2.12f, Floor + 0.01f), top = P(side, at + lean, 2.20f, Floor + R(1.46f, 1.54f));
                var up = (top - foot).normalized;
                Block(_shafts, (foot + top) / 2, Vector3.right * 0.0095f, up * ((top - foot).magnitude / 2), Vector3.forward * 0.015f);
                Block(i % 3 == 0 ? _black : _tape, foot + up * 0.07f, Vector3.right * 0.011f, up * 0.07f, Vector3.forward * 0.0165f);
                // The blade, taped, toward the ice.
                var way = (Vector3.back * side + Up * 0.62f + Vector3.right * R(-0.25f, 0.25f)).normalized;
                var flat = Vector3.Cross(way, Vector3.right).normalized;
                Block(R(0, 1) < 0.6f ? _tape : _black, top + way * 0.13f, Vector3.right * 0.005f, way * 0.14f, flat * 0.034f);
            }
        }

        private void Bench(int team, float from, float to)
        {
            const int side = 1;
            var (mid, wide) = ((from + to) / 2, to - from);
            Ledge(side, mid, wide - 2.4f);
            for (var i = 0; i < 4; i++) Carrier(team, side, Mathf.Lerp(from + 1.5f, to - 1.5f, i / 3f) + R(-0.2f, 0.2f), 0.26f, Top - 0.10f);
            for (var i = 0; i < 4; i++) Roll(side, Mathf.Lerp(from + 2.2f, to - 2.0f, i / 3f) + R(-0.25f, 0.25f), 0.24f + R(0, 0.05f), Top - 0.10f);
            Pads(team, side, from + 0.12f, to - 0.12f, false);
            foreach (var x in new[] { 0.22f, 0.47f, 0.78f }) Towel(_cloth, side, Mathf.Lerp(from, to, x) + R(-0.3f, 0.3f), 2.30f, 1.56f, R(0.36f, 0.46f), R(0.28f, 0.42f), 0.25f);
            foreach (var x in new[] { 0.36f, 0.64f }) Towel(_cloth, side, Mathf.Lerp(from, to, x) + R(-0.3f, 0.3f), 0.08f, Top, R(0.30f, 0.40f), 0.10f, 0.32f);
            // At the end away from the other team.
            Rack(side, mid < 0 ? from + 0.75f : to - 0.75f, 12);
            Door(side, from + 0.75f, 0.80f, -1);
            Door(side, to - 0.75f, 0.80f, 1);
            // A bucket of pucks behind the coaches.
            Pail(P(side, mid + 0.4f, 2.0f, Floor), _team[team]);
        }

        private void Pail(Vector3 at, MeshBuilder m)
        {
            Round(m, at, Up, 16, (0, 0), (0.0001f, 0.13f), (0.34f, 0.155f), (0.342f, 0.165f), (0.37f, 0.165f), (0.3701f, 0.15f), (0.20f, 0.14f));
            for (var i = 0; i < 16; i++) Round(_black, at + new Vector3(R(-0.09f, 0.09f), 0.24f + i * 0.006f, R(-0.09f, 0.09f)), (Up + new Vector3(R(-0.7f, 0.7f), 0, R(-0.7f, 0.7f))).normalized, 12, (0, 0), (0.0001f, 0.038f), (0.025f, 0.038f), (0.0251f, 0));
        }

        private void Box(int team, float from, float to)
        {
            const int side = -1;
            var (mid, wide) = ((from + to) / 2, to - from);
            Pads(team, side, from + 0.2f, to - 0.2f, true);
            Ledge(side, mid, 1.3f);
            Bottle(team, P(side, mid - 0.32f, 0.25f, Top - 0.10f));
            Bottle(team, P(side, mid - 0.21f, 0.28f, Top - 0.10f));
            Bottle(team, P(side, mid + 0.44f, 0.24f, Top - 0.10f));
            Roll(side, mid + 0.1f, 0.25f, Top - 0.10f);
            Towel(_cloth, side, mid + wide * 0.32f, 2.30f, 1.56f, 0.42f, 0.36f, 0.25f);
            Towel(_cloth, side, mid - 0.95f, 0.08f, Top, 0.34f, 0.09f, 0.30f);
            // The door is at the end by the scorers, where the attendant sits.
            var inner = Mathf.Abs(from) < Mathf.Abs(to) ? from : to;
            var way = Mathf.Sign(mid - inner);
            Door(side, inner + way * 0.75f, 0.78f, way);
            Pail(P(side, inner + way * 0.32f, 2.0f, Floor), _white);
            // Glass between him and the people either side.
            foreach (var x in new[] { from, to })
            {
                const float low = 1.5f, high = 2.56f;
                _pane.Quad(P(side, x, 0.16f, low), P(side, x, 2.30f, low), P(side, x, 2.30f, high), P(side, x, 0.16f, high));
                foreach (var o in new[] { 0.16f, 1.23f, 2.30f }) Block(_steel, P(side, x, o, (low + high) / 2), 0.03f, high - low, 0.035f);
                // (Not steel along the top: from straight above it's a mirror for the lights in the roof.)
                Block(_black, P(side, x, 1.23f, high), 0.022f, 0.018f, 2.16f);
                Block(_black, P(side, x, 1.23f, low + 0.01f), 0.075f, 0.03f, 2.14f);
            }
        }
    }
}
