#nullable enable
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A man's whole body at one moment of a shot. Places are from the middle of where he stands: out to his forehand, up off
    /// the ice, and ahead toward the net; angles are in degrees, turned toward his forehand.
    /// </summary>
    public struct ShotPose
    {
        /// <summary>Hips: which way they face and where they are.</summary>
        public float HipTurn;
        public Vector3 Hips;
        /// <summary>Chest: which way it faces, how far he bends over the puck, and how far he leans at the net.</summary>
        public float ChestTurn, Bend, Lean;
        /// <summary>Skates: the front one steps at the net, the back one drives and then trails. Turn is the way the toe points, Toe how far it's tipped down.</summary>
        public Vector3 Front, Back;
        public float FrontTurn, BackTurn, BackToe;
        /// <summary>The top hand, and where the middle of the blade is when it isn't at the puck; Free is how much it isn't (0 to 1).</summary>
        public Vector3 Hand, Blade;
        public float Free;
        /// <summary>How far apart his hands are, and the bend of the shaft, in metres.</summary>
        public float Spread, Bow;

        public static ShotPose Mix(in ShotPose a, in ShotPose b, float t) => new ShotPose
        {
            HipTurn = Mathf.Lerp(a.HipTurn, b.HipTurn, t), Hips = Vector3.Lerp(a.Hips, b.Hips, t), ChestTurn = Mathf.Lerp(a.ChestTurn, b.ChestTurn, t),
            Bend = Mathf.Lerp(a.Bend, b.Bend, t), Lean = Mathf.Lerp(a.Lean, b.Lean, t), Front = Vector3.Lerp(a.Front, b.Front, t), Back = Vector3.Lerp(a.Back, b.Back, t),
            FrontTurn = Mathf.Lerp(a.FrontTurn, b.FrontTurn, t), BackTurn = Mathf.Lerp(a.BackTurn, b.BackTurn, t), BackToe = Mathf.Lerp(a.BackToe, b.BackToe, t),
            Hand = Vector3.Lerp(a.Hand, b.Hand, t), Blade = Vector3.Lerp(a.Blade, b.Blade, t), Free = Mathf.Lerp(a.Free, b.Free, t),
            Spread = Mathf.Lerp(a.Spread, b.Spread, t), Bow = Mathf.Lerp(a.Bow, b.Bow, t),
        };
    }

    /// <summary>
    /// How each shot goes, from slow-motion video (docs/hockey-motion-notes.md, "Shots, frame by frame"). Every shot is a list
    /// of moments timed in seconds from when the puck leaves the blade, with one smooth curve through them: nothing stops
    /// and starts again in the middle of a swing. The order is what makes it a shot: he steps, his hips open, his
    /// shoulders follow, his hands last.
    /// </summary>
    public static class Shots
    {
        /// <summary>Middle of the blade to the hand on the knob.</summary>
        private const float Length = 1.47f;
        private const float StandOff = 0.17f;
        /// <summary>When a stick held up for a one-timer is at the top.</summary>
        public const float Top = -0.24f;

        private static float[] At(float t, (float turn, float o, float up, float a) hips, (float turn, float bend, float lean) chest, (float o, float a, float turn) front,
            (float o, float up, float a, float turn, float toe) back, (float o, float up, float a) hand, (float o, float up, float a)? blade = null, float spread = 0.56f, float bow = 0)
        {
            var (bo, bu, ba) = blade ?? (0.78f, 0, 0.70f);
            return new[]
            {
                t, hips.turn, hips.o, hips.up, hips.a, chest.turn, chest.bend, chest.lean, front.o, 0, front.a, front.turn, back.o, back.up, back.a, back.turn, back.toe,
                hand.o, hand.up, hand.a, bo, bu, ba, blade == null ? 0 : 1, spread, bow,
            };
        }

        // Side on, low arm straight out behind him and the blade over his head, his top hand in close to his chest. Then a stride at
        // the net, the top hand out in front, both hands over the puck as it's hit, and a finish pointed at the net: top hand
        // home at his chest with the elbow out behind, the low arm out along the shaft.
        private static readonly float[][] Slap =
        {
            At(-0.500f, (40, -0.04f, 0.84f, -0.02f), (44, 24, 0), (-0.02f, 0.2f, 25), (0, 0, -0.2f, 62, 0), (0, 0.98f, 0.34f), (0.86f, 0.08f, 0.12f), 0.56f),
            At(-0.400f, (58, -0.05f, 0.86f, -0.06f), (68, 20, -2), (-0.02f, 0.18f, 35), (0, 0, -0.22f, 72, 0), (0.16f, 1, 0.24f), (1, 0.8f, -0.8f), 0.58f),
            At(-0.280f, (66, -0.05f, 0.88f, -0.08f), (82, 15, -3), (-0.02f, 0.2f, 42), (0, 0, -0.24f, 78, 0), (0.32f, 1.07f, 0.14f), (1.08f, 1.86f, -0.86f), 0.6f),
            At(-0.180f, (60, -0.05f, 0.86f, 0.02f), (80, 17, 4), (-0.02f, 0.42f, 38), (0, 0, -0.28f, 76, 6), (0.33f, 1.08f, 0.16f), (1.08f, 1.94f, -0.82f), 0.6f),
            At(-0.090f, (44, -0.04f, 0.82f, 0.12f), (64, 25, 9), (-0.02f, 0.5f, 32), (0, 0, -0.32f, 66, 20), (0.2f, 1.06f, 0.4f), (1.08f, 1, -0.74f), 0.6f),
            At(-0.035f, (28, -0.03f, 0.79f, 0.18f), (46, 36, 12), (-0.02f, 0.5f, 28), (0, 0.02f, -0.38f, 56, 34), (-0.068f, 1.06f, 0.7f), (0.95f, 0.12f, 0.05f), 0.6f, 0.05f),
            At(0.000f, (18, -0.02f, 0.78f, 0.22f), (30, 38, 13), (-0.02f, 0.5f, 26), (0, 0.03f, -0.44f, 48, 42), (-0.046f, 1.08f, 0.76f), null, 0.6f, 0.14f),
            At(0.035f, (6, 0, 0.79f, 0.26f), (10, 35, 13), (-0.02f, 0.5f, 24), (0, 0.05f, -0.5f, 40, 48), (-0.06f, 1.08f, 0.76f), (0.6f, 0.16f, 1.5f), 0.58f, 0.06f),
            At(0.110f, (-8, 0.02f, 0.81f, 0.31f), (-10, 25, 12), (-0.02f, 0.5f, 20), (-0.02f, 0.08f, -0.56f, 32, 52), (-0.14f, 1.05f, 0.68f), (0.24f, 0.85f, 1.98f), 0.56f),
            At(0.220f, (-16, 0.03f, 0.84f, 0.34f), (-21, 19, 10), (-0.02f, 0.5f, 18), (-0.03f, 0.11f, -0.58f, 26, 54), (-0.17f, 1.06f, 0.6f), (0.12f, 1.36f, 2), 0.55f),
            At(0.450f, (-16, 0.03f, 0.86f, 0.34f), (-21, 16, 8), (-0.02f, 0.5f, 16), (-0.02f, 0.06f, -0.5f, 24, 44), (-0.17f, 1.06f, 0.58f), (0.1f, 1.4f, 1.98f), 0.55f),
            At(0.750f, (-6, 0.01f, 0.87f, 0.26f), (-8, 16, 5), (-0.03f, 0.4f, 12), (0.02f, 0, -0.3f, 20, 16), (-0.12f, 1f, 0.5f), (0.3f, 0.55f, 1.8f), 0.55f),
        };

        // The puck stays on the blade from beside his back foot to out past the front one: bent over it with the low arm straight down, the
        // top hand pushed out and up as the weight comes through, then pulled home to his chest while the low arm points the stick at the net.
        private static readonly float[][] Wrist =
        {
            At(-0.240f, (36, -0.04f, 0.84f, 0), (44, 34, 0), (-0.04f, 0.24f, 24), (0, 0, -0.22f, 56, 0), (-0.098f, 0.98f, 0.4f), null, 0.56f),
            At(-0.120f, (54, -0.05f, 0.81f, -0.06f), (66, 45, 0), (-0.04f, 0.32f, 34), (0, 0, -0.26f, 70, 0), (-0.145f, 0.94f, 0.44f), null, 0.6f, 0.02f),
            At(-0.050f, (40, -0.03f, 0.79f, 0.08f), (52, 44, 6), (-0.04f, 0.4f, 30), (0, 0, -0.32f, 60, 16), (-0.107f, 1.02f, 0.66f), null, 0.6f, 0.09f),
            At(0.000f, (20, -0.01f, 0.79f, 0.2f), (28, 40, 10), (-0.04f, 0.42f, 26), (0, 0.02f, -0.42f, 48, 36), (-0.046f, 1.08f, 0.76f), null, 0.58f, 0.1f),
            At(0.040f, (6, 0.01f, 0.8f, 0.26f), (8, 34, 12), (-0.04f, 0.42f, 24), (-0.01f, 0.05f, -0.5f, 40, 46), (-0.06f, 1.08f, 0.76f), (0.52f, 0.14f, 1.52f), 0.57f, 0.02f),
            At(0.110f, (-8, 0.02f, 0.82f, 0.31f), (-9, 26, 12), (-0.04f, 0.42f, 20), (-0.03f, 0.13f, -0.6f, 32, 54), (-0.14f, 1.04f, 0.66f), (0.24f, 0.62f, 1.92f), 0.56f),
            At(0.210f, (-14, 0.03f, 0.84f, 0.33f), (-18, 19, 10), (-0.04f, 0.42f, 18), (-0.04f, 0.18f, -0.62f, 26, 54), (-0.17f, 1.04f, 0.58f), (0.13f, 1.02f, 2), 0.55f),
            At(0.360f, (-14, 0.03f, 0.86f, 0.32f), (-18, 17, 8), (-0.04f, 0.42f, 16), (-0.03f, 0.1f, -0.52f, 24, 44), (-0.17f, 1.04f, 0.57f), (0.13f, 1, 1.98f), 0.55f),
            At(0.620f, (-5, 0.01f, 0.87f, 0.22f), (-6, 17, 4), (-0.05f, 0.34f, 12), (0.02f, 0, -0.28f, 20, 12), (-0.12f, 0.99f, 0.48f), (0.35f, 0.34f, 1.74f), 0.55f),
        };

        // Hardly any wind-up: the puck an arm out from him, a hard lean on the shaft, a snap of the wrists and a short finish.
        private static readonly float[][] Snap =
        {
            At(-0.180f, (30, -0.04f, 0.83f, 0.02f), (42, 33, 0), (-0.04f, 0.26f, 22), (0, 0, -0.22f, 50, 0), (-0.104f, 0.98f, 0.42f), null, 0.56f),
            At(-0.090f, (44, -0.05f, 0.8f, 0), (60, 42, 2), (-0.04f, 0.34f, 28), (0, 0, -0.26f, 60, 4), (-0.123f, 0.98f, 0.5f), null, 0.6f, 0.02f),
            At(-0.035f, (32, -0.03f, 0.78f, 0.1f), (46, 42, 7), (-0.04f, 0.38f, 26), (0, 0, -0.32f, 54, 18), (-0.089f, 1.04f, 0.7f), null, 0.6f, 0.12f),
            At(0.000f, (16, -0.01f, 0.78f, 0.18f), (25, 39, 10), (-0.04f, 0.38f, 24), (0, 0.02f, -0.4f, 46, 34), (-0.04f, 1.07f, 0.66f), null, 0.58f, 0.08f),
            At(0.040f, (5, 0.01f, 0.79f, 0.23f), (6, 33, 11), (-0.04f, 0.38f, 22), (-0.01f, 0.05f, -0.46f, 40, 42), (-0.05f, 1.06f, 0.66f), (0.66f, 0.07f, 1.3f), 0.57f),
            At(0.100f, (-5, 0.02f, 0.81f, 0.27f), (-8, 25, 11), (-0.04f, 0.38f, 20), (-0.02f, 0.1f, -0.52f, 34, 46), (-0.11f, 1.03f, 0.62f), (0.34f, 0.34f, 1.8f), 0.56f),
            At(0.190f, (-10, 0.02f, 0.83f, 0.28f), (-15, 21, 9), (-0.04f, 0.38f, 18), (-0.03f, 0.12f, -0.52f, 28, 44), (-0.17f, 1.02f, 0.55f), (0.16f, 0.68f, 1.92f), 0.55f),
            At(0.320f, (-9, 0.02f, 0.85f, 0.26f), (-13, 19, 7), (-0.04f, 0.38f, 16), (-0.02f, 0.05f, -0.42f, 24, 30), (-0.17f, 1.02f, 0.54f), (0.18f, 0.62f, 1.9f), 0.55f),
            At(0.550f, (-2, 0.01f, 0.86f, 0.18f), (-4, 18, 3), (-0.05f, 0.3f, 12), (0.02f, 0, -0.26f, 20, 8), (-0.11f, 0.98f, 0.45f), (0.44f, 0.14f, 1.6f), 0.55f),
        };

        // The other side: his chest turns to the puck there, the top hand is drawn back past that hip and the low arm comes across him to the shaft.
        // Then it all comes round to the net, his stick-side skate in front, and the low arm carries the blade on through.
        private static readonly float[][] Backhand =
        {
            At(-0.24f, (-20, 0.02f, 0.84f, 0.00f), (-30, 34, 0), (0.10f, 0.14f, 4), (0.12f, 0, -0.14f, -20, 0), (-0.34f, 1.08f, 0.05f)),
            At(-0.12f, (-42, 0.03f, 0.81f, -0.05f), (-60, 40, 0), (0.10f, 0.16f, -10), (0.12f, 0, -0.18f, -36, 0), (-0.42f, 1.12f, -0.04f), null, 0.52f),
            At(-0.05f, (-28, 0.03f, 0.79f, 0.08f), (-46, 40, 6), (0.10f, 0.26f, -8), (0.12f, 0, -0.26f, -30, 14), (-0.4f, 1.13f, 0.02f), null, 0.52f, 0.05f),
            At(0.00f, (-10, 0.02f, 0.80f, 0.16f), (-20, 35, 9), (0.10f, 0.32f, -4), (0.12f, 0.02f, -0.34f, -22, 30), (-0.36f, 1.14f, 0.06f), null, 0.52f, 0.05f),
            At(0.05f, (4, 0.00f, 0.82f, 0.20f), (4, 28, 9), (0.10f, 0.32f, 0), (0.12f, 0.05f, -0.42f, -14, 40), (-0.28f, 1.06f, 0.24f), (-0.22f, 0.25f, 1.52f), 0.50f),
            At(0.14f, (16, -0.01f, 0.85f, 0.24f), (22, 24, 11), (0.10f, 0.32f, 4), (0.12f, 0.09f, -0.46f, -8, 44), (-0.16f, 1, 0.44f), (0.3f, 0.86f, 1.85f), 0.48f),
            At(0.28f, (16, -0.01f, 0.87f, 0.23f), (22, 21, 9), (0.10f, 0.32f, 6), (0.12f, 0.05f, -0.38f, -6, 32), (-0.16f, 1, 0.44f), (0.32f, 0.9f, 1.85f), 0.48f),
            At(0.52f, (5, 0.00f, 0.87f, 0.15f), (8, 18, 3), (0.10f, 0.24f, 8), (0.12f, 0.00f, -0.22f, 0, 8), (-0.18f, 1, 0.34f), (0.2f, 0.3f, 1.68f), 0.52f),
        };

        private static float[][]? Of(ActionKind kind) => kind switch
        {
            ActionKind.SlapShot => Slap, ActionKind.OneTimer => Slap, ActionKind.WristShot => Wrist, ActionKind.SnapShot => Snap, ActionKind.Backhand => Backhand, _ => null,
        };

        /// <summary>The angle between the shaft and the blade.</summary>
        public const float Lie = 48;

        /// <summary>Shots that take the stick up behind him, where the blade has to be kept level.</summary>
        public static bool Swung(ActionKind kind) => kind == ActionKind.SlapShot || kind == ActionKind.OneTimer;

        /// <summary>
        /// Which way the blade runs, heel to toe, with the shaft going this way (butt to heel) in a swing: level with the ice.
        /// He doesn't roll his wrists going back, so the toe stays out in front of him and the face, square to the net at the
        /// puck, looks down at the ice behind him. Through the puck the same swing takes the toe on round, face down again.
        /// </summary>
        /// <param name="hand">+1 shoots left, -1 right.</param>
        public static Vector3 Level(Vector3 shaft, int hand)
        {
            var along = new Vector3(shaft.x, 0, shaft.z);
            var flat = along.magnitude;
            if (flat < 1e-3f) return new Vector3(-hand, 0, 0);
            // Too upright for the blade to be level: the best he can do is run it the way the shaft leans, as on the ice.
            var off = Mathf.Acos(Mathf.Min(1, Mathf.Cos(Lie * Mathf.Deg2Rad) / flat)) * Mathf.Rad2Deg;
            return Quaternion.Euler(0, hand * off, 0) * (along / flat);
        }

        public static bool Has(ActionKind kind) => Of(kind) != null;

        /// <summary>When he starts to come out of it, back to skating.</summary>
        public static float Finish(ActionKind kind) => kind == ActionKind.SlapShot || kind == ActionKind.OneTimer ? 0.45f : kind == ActionKind.Backhand ? 0.27f : 0.30f;

        /// <summary>His body this many seconds after the puck left (before it, less than nothing).</summary>
        /// <param name="pace">0 standing, 1 at speed: then his skates run the way he's going, he turns less, and he finishes lower.</param>
        public static ShotPose Pose(ActionKind kind, float t, float pace)
        {
            var keys = Of(kind) ?? Wrist;
            t = Mathf.Clamp(t, keys[0][0], keys[keys.Length - 1][0]);
            var i = 0;
            while (i < keys.Length - 2 && keys[i + 1][0] <= t) i++;
            float[] a = keys[Mathf.Max(0, i - 1)], b = keys[i], c = keys[i + 1], d = keys[Mathf.Min(keys.Length - 1, i + 2)];
            var span = c[0] - b[0];
            var u = (t - b[0]) / span;
            float u2 = u * u, u3 = u2 * u;
            float V(int k)
            {
                // Through a high or low point the curve is level, so nothing swings past where a moment says it should be.
                float Slope(float[] p, float[] q, float[] r)
                {
                    if (p == q || q == r) return 0;
                    float s0 = (q[k] - p[k]) / (q[0] - p[0]), s1 = (r[k] - q[k]) / (r[0] - q[0]);
                    return s0 * s1 <= 0 ? 0 : 2 * s0 * s1 / (s0 + s1);
                }
                return (2 * u3 - 3 * u2 + 1) * b[k] + (u3 - 2 * u2 + u) * span * Slope(a, b, c) + (3 * u2 - 2 * u3) * c[k] + (u3 - u2) * span * Slope(b, c, d);
            }
            var set = 1 - pace;
            var o = new ShotPose
            {
                HipTurn = V(1) * Mathf.Lerp(0.6f, 1, set), Hips = new Vector3(V(2), V(3), V(4)), ChestTurn = V(5) * Mathf.Lerp(0.8f, 1, set), Bend = V(6), Lean = V(7),
                Front = new Vector3(V(8), V(9), V(10) * Mathf.Lerp(0.75f, 1, set)), FrontTurn = V(11), Back = new Vector3(V(12), V(13), V(14) * Mathf.Lerp(0.8f, 1, set)), BackTurn = V(15), BackToe = V(16),
                Hand = new Vector3(V(17), V(18), V(19)), Blade = new Vector3(V(20), V(21), V(22)), Free = Mathf.Clamp01(V(23)), Spread = V(24), Bow = Mathf.Max(0, V(25)),
            };
            // One skate wide of the other at speed, or he'd be on a tightrope.
            o.Front.x -= 0.11f * pace;
            o.Back.x += 0.11f * pace;
            if (t > 0 && kind != ActionKind.SlapShot && kind != ActionKind.OneTimer) o.Blade.y = Mathf.Lerp(o.Blade.y, 0.55f * o.Blade.y, pace);
            // He stands this far off the puck: at the moment it's hit it's about 0.95 m out from the line of his skates.
            var off = kind == ActionKind.Backhand ? -0.08f : -StandOff;
            o.Hips.x += off;
            o.Front.x += off;
            o.Back.x += off;
            o.Hand.x += off;
            o.Blade.x += off;
            // The blade is a stick's length from the hand.
            o.Blade = o.Hand + (o.Blade - o.Hand).normalized * Length;
            o.Blade.y = Mathf.Max(0, o.Blade.y);
            return o;
        }
    }
}
