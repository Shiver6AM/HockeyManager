#nullable enable
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>What a man is doing this frame, in his own space (x right, y up, z the way he faces; metres for a man of 1.85 m).</summary>
    /// <summary>How a man enjoys a goal.</summary>
    public enum Cheer { ArmsUp, Pump, Knee, StickUp }

    public struct MotionInput
    {
        public Vector3 Velocity;
        /// <summary>How fast he's turning round, degrees a second to his right.</summary>
        public float Spin;
        /// <summary>His change of velocity, m/s².</summary>
        public Vector3 Push;
        /// <summary>He's trying to skate somewhere, not gliding.</summary>
        public bool Driving;
        /// <summary>Skating all out; has the puck; and has his stick held out toward it.</summary>
        public bool Hustle, Carrying, Reaching;
        /// <summary>Stick up, waiting to hit a pass first time.</summary>
        public bool Cocked;
        /// <summary>Pulling the puck in with the toe of the blade.</summary>
        public bool Toe;
        public bool Down;
        /// <summary>Seconds until the match has him up again.</summary>
        public float DownLeft;
        /// <summary>The last knock he took, and the push of it in m/s.</summary>
        public Knock Knock;
        public Vector3 KnockPush;
        /// <summary>The way he's braced, for a man coming at him.</summary>
        public Vector3 Toward;
        /// <summary>He's getting his feet back under him.</summary>
        public bool Stumbling;
        /// <summary>His stick has been knocked up off the ice: 1 as it goes, 0 when he has it back.</summary>
        public float Lifted;
        /// <summary>Held on the boards, or leaning on the man who is.</summary>
        public bool Pinned, Pinning;
        /// <summary>Out from the nearest boards, and how far off they are.</summary>
        public Vector3 Wall;
        public float WallOff;
        /// <summary>Where the core has his blade, on the ice.</summary>
        public Vector3 Blade;
        public ActionKind Action;
        /// <summary>How far through it he is: 0 to 1 the windup, to 2 the release, to 3 the recovery.</summary>
        public float Progress;
        /// <summary>A one-timer has met the puck.</summary>
        public bool Struck;
        /// <summary>0 to 1: how far he has drawn the puck back for a shot.</summary>
        public float Drawback;
        /// <summary>He's winding up a slap shot by hand, and how far up the stick is, 0 to 1.</summary>
        public bool Winding;
        public float Wound;
        /// <summary>Goalies: the stance, hands and edges the match has him in, and the puck he's watching.</summary>
        public GoalieBody Keeper;
        public Vector3 Watch;
        /// <summary>0 to 1: how far his second hand is off the stick.</summary>
        public float HandOff;
        /// <summary>With a hand free: a man he's holding off with it (in his own space), if there is one.</summary>
        public Vector3? Fend;
        /// <summary>A puck in the air he's putting that hand up to (in his own space).</summary>
        public Vector3? Catch;
        /// <summary>Other men close by, in his own space: what his arms and feet keep out of.</summary>
        public Post[]? Men;
        public int MenCount;
        /// <summary>He's down over the dot for a faceoff.</summary>
        public bool Taking;
        /// <summary>A linesman: no stick, and the puck he's holding out over the dot, if he is.</summary>
        public bool Official;
        public Vector3? Offer;
        /// <summary>0 to 1: his team has just scored, and how far up his arms go.</summary>
        public float Joy;
        public Cheer Cheer;
        /// <summary>A team-mate to throw an arm round, in his own space, if there is one near enough.</summary>
        public Vector3? Pal;
        /// <summary>0 to 1: the other team has just scored.</summary>
        public float Gloom;
        /// <summary>Goalies: a shot on its way, where it will get to him (to his right, and up) and in how many seconds.</summary>
        public Vector3? Coming;
        /// <summary>For the animation studio: the save he's to make, and how long after the puck gets to him this is.</summary>
        public Move? Save;
        /// <summary>His gloves are off.</summary>
        public Fists Fists;
        public float SaveAt;
        public float Dt;
    }

    /// <summary>
    /// How players move (docs/hockey-motion-notes.md). Two layers run all the time: the legs skate, and the
    /// trunk, arms and stick play the action on top. The skating motions share one stride clock and are mixed
    /// by weights that come from the physics (how hard and which way the ice is pushing him), so there are no
    /// states to jump between: a foot that's down in one motion is down in the other. Last, the hands go to the
    /// stick and the stick to the core's blade.
    /// </summary>
    public sealed partial class SkaterMotion
    {
        // One leg through one cycle: when (0..1), out from the body, ahead of it, off the ice, toe out (degrees),
        // toe down (degrees), and the share of his weight it takes. The other leg is half a cycle behind.
        private static readonly float[,] Stride =
        {
            { 0.00f, 0.08f, 0.16f, 0.000f, 2, 0, 1.0f }, // sets down under him
            { 0.22f, 0.10f, 0.06f, 0.000f, 5, 0, 1.0f }, // glides on it, knee deep
            { 0.42f, 0.19f, -0.08f, 0.000f, 20, 0, 0.8f }, // turns it out and starts to push
            { 0.60f, 0.42f, -0.30f, 0.000f, 32, 10, 0.4f }, // full reach, off the inside edge to the toe
            { 0.74f, 0.36f, -0.38f, 0.105f, 24, 28, 0.0f }, // off the ice behind
            { 0.88f, 0.15f, -0.10f, 0.085f, 8, 10, 0.0f }, // and back under
        };

        // All out: he reaches right back and off his toe, the skate comes well off the ice behind him, and the knee drives through.
        private static readonly float[,] Sprint =
        {
            { 0.00f, 0.05f, 0.24f, 0.000f, 2, 0, 1.0f },
            { 0.18f, 0.08f, 0.10f, 0.000f, 8, 0, 1.0f },
            { 0.36f, 0.18f, -0.14f, 0.000f, 26, 4, 0.8f },
            { 0.54f, 0.46f, -0.50f, 0.000f, 38, 22, 0.4f },
            { 0.67f, 0.42f, -0.57f, 0.130f, 32, 40, 0.0f },
            { 0.80f, 0.17f, -0.26f, 0.170f, 12, 30, 0.0f },
            { 0.92f, 0.06f, 0.14f, 0.080f, 3, 4, 0.0f },
        };

        // Off the mark: running, the skates toed out so they bite, short quick steps that land under him.
        private static readonly float[,] Dash =
        {
            { 0.00f, 0.10f, 0.20f, 0.000f, 26, 0, 1.0f },
            { 0.15f, 0.13f, 0.04f, 0.000f, 38, 0, 1.0f },
            { 0.35f, 0.21f, -0.22f, 0.000f, 44, 12, 0.8f },
            { 0.50f, 0.29f, -0.42f, 0.000f, 46, 30, 0.3f },
            { 0.62f, 0.26f, -0.44f, 0.130f, 40, 44, 0.0f },
            { 0.80f, 0.14f, -0.05f, 0.160f, 30, 20, 0.0f },
            { 0.92f, 0.10f, 0.20f, 0.070f, 26, 2, 0.0f },
        };

        // Crossing over, the outside leg: pushes, then swings over the front of the other.
        private static readonly float[,] CrossOutside =
        {
            { 0.00f, 0.20f, 0.08f, 0.000f, 0, 0, 0.8f },
            { 0.25f, 0.36f, -0.08f, 0.000f, 8, 0, 0.9f },
            { 0.42f, 0.30f, 0.02f, 0.090f, 4, 8, 0.0f },
            { 0.56f, -0.02f, 0.24f, 0.110f, -4, 0, 0.0f },
            { 0.68f, -0.20f, 0.22f, 0.000f, -6, 0, 0.6f },
            { 0.86f, -0.02f, 0.14f, 0.000f, -3, 0, 1.0f },
        };

        // The inside leg: pushes under and across behind him, then steps back out to the inside.
        private static readonly float[,] CrossInside =
        {
            { 0.00f, 0.22f, 0.12f, 0.000f, 0, 0, 0.9f },
            { 0.25f, 0.12f, 0.06f, 0.000f, 0, 0, 1.0f },
            { 0.48f, -0.08f, -0.08f, 0.000f, 4, 0, 1.0f },
            { 0.68f, -0.30f, -0.22f, 0.000f, 8, 10, 0.4f },
            { 0.80f, -0.14f, -0.16f, 0.080f, 6, 14, 0.0f },
            { 0.92f, 0.12f, 0.06f, 0.050f, 2, 0, 0.0f },
        };

        // Going backward: C-cuts, both skates always on the ice.
        private static readonly float[,] CCut =
        {
            { 0.00f, 0.14f, 0.00f, 0.000f, -8, 0, 0.8f },
            { 0.16f, 0.27f, 0.17f, 0.000f, -30, 0, 0.6f },
            { 0.34f, 0.50f, 0.14f, 0.000f, 2, 0, 0.5f },
            { 0.50f, 0.33f, -0.08f, 0.000f, 22, 0, 0.6f },
            { 0.66f, 0.13f, -0.04f, 0.000f, 2, 0, 1.0f },
            { 0.84f, 0.12f, 0.00f, 0.000f, 0, 0, 1.0f },
        };

        // Crossing over backward, the outside leg: cuts out and round, then comes across in front of the other, hardly off the ice.
        private static readonly float[,] BackOutside =
        {
            { 0.00f, 0.18f, 0.04f, 0.000f, -6, 0, 0.8f },
            { 0.22f, 0.36f, 0.09f, 0.000f, 0, 0, 0.8f },
            { 0.42f, 0.24f, 0.20f, 0.025f, 4, 0, 0.2f },
            { 0.56f, -0.05f, 0.24f, 0.035f, -2, 0, 0.0f },
            { 0.70f, -0.20f, 0.18f, 0.000f, -4, 0, 0.6f },
            { 0.86f, -0.02f, 0.10f, 0.000f, -2, 0, 1.0f },
        };

        // The inside leg: drawn under him onto its outside edge, pushed right out past the other, then set down again to the inside.
        private static readonly float[,] BackInside =
        {
            { 0.00f, 0.22f, 0.00f, 0.000f, 0, 0, 0.9f },
            { 0.25f, 0.10f, -0.04f, 0.000f, 0, 0, 1.0f },
            { 0.48f, -0.10f, -0.10f, 0.000f, 3, 0, 1.0f },
            { 0.68f, -0.30f, -0.15f, 0.000f, 6, 8, 0.4f },
            { 0.80f, -0.16f, -0.19f, 0.055f, 4, 8, 0.0f },
            { 0.92f, 0.12f, -0.09f, 0.035f, 1, 0, 0.0f },
        };

        private struct Leg
        {
            public float Side, Fore, Lift, Out, Toe, Load;

            public static Leg Mix(in Leg a, in Leg b, float t) => new Leg
            {
                Side = Mathf.Lerp(a.Side, b.Side, t), Fore = Mathf.Lerp(a.Fore, b.Fore, t), Lift = Mathf.Lerp(a.Lift, b.Lift, t),
                Out = Mathf.Lerp(a.Out, b.Out, t), Toe = Mathf.Lerp(a.Toe, b.Toe, t), Load = Mathf.Lerp(a.Load, b.Load, t),
            };
        }

        /// <summary>What an action does to the trunk and stick at one moment. Out is toward his forehand; yaw winds toward it.</summary>
        private struct Upper
        {
            public Vector3 Blade; // out, up, ahead
            public float Yaw, Pitch, Dip, Lunge, Slide, Kneel, Hips; // (his hips turn the way his shoulders do)
            public static Upper Mix(in Upper a, in Upper b, float t) => new Upper
            {
                Blade = Vector3.Lerp(a.Blade, b.Blade, t), Yaw = Mathf.Lerp(a.Yaw, b.Yaw, t), Pitch = Mathf.Lerp(a.Pitch, b.Pitch, t),
                Dip = Mathf.Lerp(a.Dip, b.Dip, t), Lunge = Mathf.Lerp(a.Lunge, b.Lunge, t), Slide = Mathf.Lerp(a.Slide, b.Slide, t), Kneel = Mathf.Lerp(a.Kneel, b.Kneel, t), Hips = Mathf.Lerp(a.Hips, b.Hips, t),
            };
            /// <summary>So much of each of them, added up.</summary>
            public static Upper Sum(in Upper a, float x, in Upper b, float y, in Upper c, float z) => new Upper
            {
                Blade = a.Blade * x + b.Blade * y + c.Blade * z, Yaw = a.Yaw * x + b.Yaw * y + c.Yaw * z, Pitch = a.Pitch * x + b.Pitch * y + c.Pitch * z,
                Dip = a.Dip * x + b.Dip * y + c.Dip * z, Lunge = a.Lunge * x + b.Lunge * y + c.Lunge * z, Slide = a.Slide * x + b.Slide * y + c.Slide * z,
                Kneel = a.Kneel * x + b.Kneel * y + c.Kneel * z, Hips = a.Hips * x + b.Hips * y + c.Hips * z,
            };
        }

        /// <summary>With his hips turned this far round too.</summary>
        private static Upper With(Upper u, float hips)
        {
            u.Hips = hips;
            return u;
        }

        /// <summary>Down on the back knee.</summary>
        private static Upper Down(Upper u, float kneel)
        {
            u.Kneel = kneel;
            return u;
        }

        private static Upper U(float yaw, float pitch, float dip, float lunge, float slide, float outward = 0, float up = 0, float ahead = 0) =>
            new Upper { Yaw = yaw, Pitch = pitch, Dip = dip, Lunge = lunge, Slide = slide, Blade = new Vector3(outward, up, ahead) };

        private const float SkateHeight = 0.17f; // ankle above the ice
        private const float KneeOnPad = 0.56f, KneeDown = 0.125f; // how far up a goalie's pad his knee is, and how high it is once he's down on it
        private const float DigFrom = 7f;
        /// <summary>As far over as he gets on his edges, degrees.</summary>
        private const float MostLean = 44;
        /// <summary>Which way he's leaning and how many degrees, and how fast that's changing.</summary>
        private Vector3 _tilt, _tilting;
        public const float StickLength = 1.44f, GoalieStickLength = 1.18f;
        /// <summary>From the end of the shaft to the middle of the hand on it: the knob is in his palm.</summary>
        private const float Knob = 0.05f;

        private readonly PlayerModel _m;
        private readonly int _hand;
        private readonly bool _goalie;

        /// <summary>How much of his stride is the first few steps from a standstill.</summary>
        private float _dash;
        /// <summary>Which way each skate points from the way he's going (degrees, out to the right), and how far its edge has held it from where his stride would have it.</summary>
        private readonly float[] _edge = new float[2];
        private readonly Vector3[] _bite = new Vector3[2];
        private readonly Vector3?[] _stepped = new Vector3?[2];
        /// <summary>How far he's down over his stick to play it (1), not skating along with it (toward 0).</summary>
        private float _set;
        /// <summary>Upright, with nothing to do, he has the stick in his top hand alone.</summary>
        private bool _alone;
        /// <summary>Stick in the air: where that hand is from its shoulder, the way the stick lies over his head, and how far it has turned over in his hand.</summary>
        private static readonly Vector3 LiftAt = new Vector3(0.24f, 0.50f, 0.10f), LiftWay = new Vector3(-0.42f, 1, -0.45f);
        private const float LiftRoll = -180;
        /// <summary>A goalie: how far his body goes with the save he's making (to his right, and up), and how it's still moving.</summary>
        private Vector2 _throw, _throwing;
        private readonly GoalieEdges _edges = new GoalieEdges();
        /// <summary>The push that starts a slide: how much of it is left, how fast he was going, and which leg gives it.</summary>
        private float _slid, _slidWas, _slidFrom;
        private float _jolt;
        private HoldKind _holding;
        private int _sprawled;
        /// <summary>How hard he's digging in to get up to speed.</summary>
        private float _digging;
        /// <summary>How high his hips are.</summary>
        private float _height;

        private float _clock, _stride, _cross, _back, _stop, _drive, _fall, _butterfly;
        private float _along, _hips, _lean, _chest, _work, _sprint, _pump, _play, _hop, _side, _headYaw, _idle, _handle, _pace, _wait;
        /// <summary>How much of him the shot has (0 to 1), where in it he is (seconds from when the puck leaves), and what's left of the pose he came into it from.</summary>
        private float _shot, _shotSpeed, _shotAt, _shotFrom;
        private ActionKind _shotKind;
        private ShotPose _pose, _cameFrom;
        private Vector3 _push, _leanTo = Vector3.forward, _held3, _board;
        // Goalies: how far into each stance, which side the post is, and what his hands and eyes are doing.
        private float _rvh, _vh, _hunch, _cover, _post = 1;
        private Quaternion _look = Quaternion.identity;
        private Upper _upper;
        private bool _started;
        private float _swing, _sideways;
        /// <summary>Where the top hand holds the stick, and how far below it the other one is: they slide, never jump.</summary>
        private Vector3 _grip;
        private float _apart = -1;
        /// <summary>How long his low arm has been short of the stick (1: long enough, he lets go), and how long since it was easy to hold again.</summary>
        private float _awkward, _easyAgain;
        /// <summary>The low hand when it's off the stick: how far off it is, where it is, and how far that arm is out against a man.</summary>
        private float _free, _fend;
        private Vector3 _loose;
        /// <summary>Where his low hand was last frame.</summary>
        private Vector3? _looseAt;

        /// <param name="hand">+1 shoots left (left hand low), -1 right.</param>
        public SkaterMotion(PlayerModel model, int hand)
        {
            _m = model;
            _hand = hand;
            _goalie = model.Goalie;
            _arms = new[] { new Arm(model, 0), new Arm(model, 1) };
            _posing = new Posing(model);
        }

        /// <summary>His arms on the stick, left and right.</summary>
        private readonly Arm[] _arms;
        public Arm TopArm => _arms[_hand > 0 ? 1 : 0];
        public Arm LowArm => _arms[_hand > 0 ? 0 : 1];
        /// <summary>Whether his low hand is on the stick.</summary>
        public bool BothHands => _free <= 0;

        public float LeanAngle { get; private set; }
        /// <summary>Which way his skates point from the way he faces, degrees.</summary>
        public float Along => _along;
        /// <summary>How low he is for what he's doing: 0 coasting or standing about, 1 driving as hard as he can.</summary>
        public float Work => _work;
        public float StrideWeight => _stride;
        public float CrossWeight => _cross;
        public float BackWeight => _back;
        public float StopWeight => _stop;
        public float Butterfly => _butterfly;
        /// <summary>Where his blade ended up, and how far each hand is from the shaft, in his own space.</summary>
        public Vector3 BladeAt { get; private set; }
        public float HandGap { get; private set; }
        /// <summary>How much of him a shot has just now (0 to 1): the rest is still skating.</summary>
        public float ShotWeight => _shot;
        /// <summary>How much his stick is doing something of its own just now, not lying where the core has it (0 to 1): carried in one hand, up for a one-timer, following a shot through.</summary>
        public float OwnStick => Mathf.Clamp01(Mathf.Max(Mathf.Max(_idle, _pump), 3 * _pose.Free * _shot));

        /// <summary>He was moved (a faceoff, off the bench): start fresh instead of blending from where he was.</summary>
        public void Reset()
        {
            _started = false;
            _doll.Drop();
            (_limp, _sway, _swaying, _shoved, _knocked) = (0, Vector3.zero, Vector3.zero, Vector3.zero, int.MaxValue);
            _laid = false;
            (_twist, _twisting, _wrung) = (0, 0, 0);
            (_tilt, _tilting, _leanTo) = (Vector3.zero, Vector3.zero, Vector3.forward);
            (_feet[0], _feet[1], _held) = (null, null, null);
            (_stepped[0], _stepped[1], _bite[0], _bite[1], _edge[0], _edge[1], _dash, _height) = (null, null, Vector3.zero, Vector3.zero, -5, 5, 0, 0);
            (_sprint, _pump, _play, _hop, _side, _headYaw, _idle) = (0, 0, 0, 0, 0, 0, 0);
            (_since, _lift, _gloom) = (0, 0, 0);
            (_throw, _throwing, _jolt, _holding, _sprawled) = (Vector2.zero, Vector2.zero, 0, HoldKind.None, 0);
            (_stride, _cross, _back, _stop, _drive, _fall, _butterfly, _lean, _along, _hips, _chest, _work) = (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            _push = Vector3.zero;
            _upper = default;
            (_down, _open, _cup, _shot, _shotSpeed, _shotAt, _shotFrom, _shotKind) = (0, 0, 0, 0, 0, 0, 0, ActionKind.None);
            (_toe, _roll, _tucked) = (0, 0, 0);
            _apart = -1;
            (_sat, _sunk, _awkward, _brought, _looseAt) = (0, 0, 0, 0, null);
            (_heel[0], _heel[1], _heeling[0], _heeling[1], _footing[0], _footing[1]) = (0, 0, 0, 0, Vector3.zero, Vector3.zero);
            _lowAt = null;
            foreach (var a in _arms) a.Forget();
            _swing = 0;
            System.Array.Clear(_flow, 0, _flow.Length);
            (_beat, _quiet, _pushing, _rest, _trunk) = (0, 1, 0, 0, 0);
            (_free, _fend) = (0, 0);
            (_slid, _slidWas, _rvh, _vh, _hunch, _cover) = (0, 0, 0, 0, 0, 0);
            _edges.Reset();
            Forget();
            (_held3, _board) = (new Vector3(-0.46f, 0.80f, 0.36f), new Vector3(0.42f, 0.64f, 0.36f));
        }

        private static float Ease(float now, float to, float rate, float dt) => Mathf.Lerp(now, to, 1 - Mathf.Exp(-rate * dt));
        private static float Smooth(float from, float to, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, x));

        private static Leg At(float[,] keys, float p)
        {
            p -= Mathf.Floor(p);
            var n = keys.GetLength(0);
            var i = n - 1;
            while (i > 0 && keys[i, 0] > p) i--;
            int a = (i + n - 1) % n, b = i, c = (i + 1) % n, d = (i + 2) % n;
            float T(int k, int around) => keys[k, 0] + around;
            float tb = T(b, 0), tc = T(c, c <= b ? 1 : 0), ta = T(a, a >= b ? -1 : 0), td = T(d, tc >= 1 || d <= c ? 1 : 0);
            var u = (p - tb) / (tc - tb);
            float u2 = u * u, u3 = u2 * u;
            float K(int col)
            {
                float vb = keys[b, col], vc = keys[c, col];
                var mb = (vc - keys[a, col]) / (tc - ta) * (tc - tb);
                var mc = (keys[d, col] - vb) / (td - tb) * (tc - tb);
                return (2 * u3 - 3 * u2 + 1) * vb + (u3 - 2 * u2 + u) * mb + (-2 * u3 + 3 * u2) * vc + (u3 - u2) * mc;
            }
            return new Leg { Side = K(1), Fore = K(2), Lift = Mathf.Max(0, K(3)), Out = K(4), Toe = K(5), Load = Mathf.Clamp01(K(6)) };
        }

        /// <summary>Seconds since the goal he's enjoying (or not), how high his stick is, and how much of a goal against him there is in how he stands.</summary>
        private float _since, _lift, _gloom;

        /// <summary>A goal: what his arms do about it. The free one is put where it's wanted as if it were reaching for a puck.</summary>
        private void Enjoy(ref MotionInput i, float dt)
        {
            _since = i.Joy > 0 || i.Gloom > 0 ? _since + dt : 0;
            _gloom = Ease(_gloom, i.Gloom * Smooth(0.2f, 1.1f, _since), 4, dt);
            var up = 0f;
            if (i.Joy > 0 && !_goalie)
            {
                var side = _hand > 0 ? -1f : 1f; // the hand that comes off the stick
                var shoulder = _m.At(_hand > 0 ? Bone.UpperArmL : Bone.UpperArmR);
                var tired = Smooth(3.6f, 5, _since);
                var bob = Mathf.Sin(_since * 2 * Mathf.PI * 1.7f);
                var high = shoulder + new Vector3(side * 0.24f, 0.50f - 0.7f * tired + 0.03f * bob, 0.12f);
                // Three pumps of the fist, from beside his hip up in front of his chest, each a little less.
                var pumping = Smooth(0.15f, 0.35f, _since) * Smooth(2.4f, 1.9f, _since);
                var pump = shoulder + new Vector3(side * (0.14f - 0.06f * bob), -0.20f + 0.24f * bob, 0.24f + 0.10f * bob);
                var first = i.Cheer == Cheer.Pump || i.Cheer == Cheer.Knee;
                var at = first ? Vector3.Lerp(high, pump, pumping) : i.Cheer == Cheer.StickUp ? shoulder + new Vector3(side * 0.30f, -0.05f + 0.08f * bob, 0.30f) : high;
                up = (first ? 1 - pumping : 1) * Smooth(0.05f, 0.35f, _since) * (1 - 0.8f * tired);
                if (i.Pal is Vector3 pal)
                {
                    // Up against him: an arm round his shoulders, the stick held out of the way.
                    var near = Smooth(1.9f, 1.2f, new Vector2(pal.x, pal.z).magnitude) * Smooth(0.5f, 0.9f, _since);
                    var across = new Vector3(-pal.z, 0, pal.x).normalized * 0.12f;
                    at = Vector3.Lerp(at, new Vector3(pal.x, 1.34f, pal.z) + (across.x * side > 0 ? across : -across), near);
                    up = Mathf.Lerp(up, 0.75f, near);
                }
                i.Catch = at;
                i.HandOff = 1;
            }
            if (!_goalie || i.Joy <= 0) _lift = Ease(_lift, up, up > _lift ? 9 : 4, dt);
            if (_lift < 0.002f) _lift = 0;
        }

        public void Step(in MotionInput given)
        {
            var i = given;
            var dt = _started ? Mathf.Max(1e-5f, i.Dt) : 1f; // paused is a very short step, not none
            Enjoy(ref i, _started ? dt : 0);
            Squared(ref i, dt);
            _m.Next(_started ? dt : 0);
            _started = true;
            _dt = dt;
            var speed = new Vector2(i.Velocity.x, i.Velocity.z).magnitude;
            var way = speed > 0.05f ? i.Velocity / speed : Vector3.forward;
            _push = Vector3.Lerp(_push, Vector3.ClampMagnitude(i.Push, 25), 1 - Mathf.Exp(-14 * dt));
            var hard = _push.magnitude;

            // ---- weights, from the physics ----
            var off = speed > 0.8f ? Vector3.SignedAngle(Vector3.forward, way, Vector3.up) : 0;
            var backward = speed > 0.8f && Mathf.Abs(off) > 115;
            var braking = speed > 0.5f && Vector3.Dot(_push, way) < -DigFrom && !_goalie;
            _back = Flow(0, _back, backward ? 1 : 0, 0.11f, dt);
            _stop = Ease(_stop, braking && !i.Down ? 1 : 0, 14, dt);
            Knocked(i, dt);
            // Getting up, he's on his knees by the time the ragdoll lets go of him.
            _fall = Ease(_fall, i.Down && !(_doll.Live && i.DownLeft < 0.30f) ? 1 : 0, i.Down ? 9 : 6f, dt);
            var skating = i.Driving && !braking && !i.Down;
            _stride = Flow(1, _stride, skating && !_goalie ? 1 : 0, 0.13f, dt);
            var ahead = Quaternion.Euler(0, _along, 0) * Vector3.forward;
            var sideways = Vector3.Dot(_push, new Vector3(ahead.z, 0, -ahead.x));
            var turning = Smooth(2.5f, 7f, Mathf.Abs(sideways)) * Smooth(1.5f, 3.5f, speed);
            _cross = Flow(2, _cross, skating && !_goalie ? turning * Mathf.Sign(sideways) : 0, 0.13f, dt);
            // (Backward it's the way he's going that counts, not the way he's facing, and he gets there with less.)
            _drive = Flow(3, _drive, Mathf.Clamp01(backward ? Vector3.Dot(_push, way) / 4f : Vector3.Dot(_push, ahead) / 5f), 0.12f, dt);
            // Players stand up whenever they can: knees soft, back nearly straight. They only get down to it to skate hard,
            // turn, stop, or play the puck or a man.
            _sprint = Flow(4, _sprint, i.Hustle && skating && !backward && !_goalie ? 1 : 0, 0.20f, dt);
            // Both hands on the stick, he's ready to play it: knees bent and over it, more so with the puck.
            _play = Ease(_play, _goalie || i.Down || i.Official || i.Fists.On || i.Joy > 0 ? 0 : (1 - i.HandOff) * (i.Carrying ? 1 : Mathf.Lerp(0.7f, 0.3f, Smooth(5, 11, i.Watch.magnitude))), 7, dt);
            _handle = Ease(_handle, i.Carrying && i.Action == ActionKind.None && !i.Down ? 1 - Smooth(1, 5, speed) : 0, 6, dt);
            _pace = Flow(5, _pace, Smooth(2.5f, 6, speed), 0.12f, dt);
            Shoot(i, dt);
            // Most skating is done fairly upright. It's digging in to get up to speed that takes him right down.
            _digging = Smooth(0.45f, 0.95f, _drive);
            var work = Mathf.Max(_digging * _stride * Mathf.Lerp(0.45f, 1, Mathf.Max(_sprint, 0.6f * _back)) * Mathf.Lerp(1, 0.6f, Smooth(4, 8, speed)), 0.30f * _sprint);
            var near = new Vector2(i.Watch.x - i.Blade.x, i.Watch.z - i.Blade.z).magnitude;
            _wait = Ease(_wait, i.Carrying || i.Reaching || i.Taking || i.Action != ActionKind.None ? 0 : Smooth(2.2f, 5, near) * Mathf.Min(1, 3 * _play), 9, dt);
            // Set over his stick is how he waits or plays it when he's hardly moving; under way, with nobody to play, he's up.
            var busy = i.Reaching || i.Taking || i.Cocked || i.Action != ActionKind.None || i.Drawback > 0 || _shot > 0.05f;
            _set = Ease(_set, busy ? 1 : i.Carrying ? 1 - 0.40f * Smooth(3, 6, speed) * (1 - Smooth(0, 0.4f, _hand * i.Blade.x)) : Mathf.Lerp(0.10f, 0.95f, Smooth(9, 4.5f, near) * (i.Gloom > 0 ? 0 : 1)) * (1 - 0.12f * Smooth(2, 6, speed)), busy ? 18 : 5, dt);
            // Up straight, the low arm doesn't reach the stick: with the puck a way off he carries it in one hand, and as it comes nearer he bends down to
            // it and takes hold with both.
            if (i.Fists.On) (_wait, _set) = (0, 0);
            _alone = !busy && !i.Fists.On && !i.Carrying && i.Joy <= 0 && !_goalie && !i.Official && !i.Down && (_alone ? _set < 0.72f : _set < 0.55f);
            if (_alone) i.HandOff = 1;
            work = Mathf.Max(work, (0.80f + 0.35f * _wait) * _play * _set);
            // A bend taken easily he rides standing up; it's a hard one that he gets down for.
            var carving = Smooth(4.5f, 9.5f, Mathf.Abs(sideways)) * Smooth(1.5f, 3.5f, speed);
            work = Mathf.Max(work, Mathf.Max(0.8f * _stop * Smooth(1, 5, speed), 0.7f * carving * (1 - _fall)));
            work = Mathf.Max(work, Mathf.Max(0.35f * _back * Smooth(1.5f, 4, speed), 0.12f * _stride));
            work = Mathf.Max(work, i.Action != ActionKind.None ? 0.6f : 0.55f * i.Drawback);
            work = Mathf.Max(work, i.Taking ? 1 : i.Offer != null ? 0.7f : 0);
            // Standing tall, the stick only comes so far: he gets down to a blade that's well out from him, or in at his feet.
            var out_ = new Vector2(i.Blade.x, i.Blade.z).magnitude;
            work = Mathf.Max(work, 0.75f * (1 - 0.8f * _wait) * Mathf.Max(Smooth(1.35f, 1.8f, out_), Smooth(0.75f, 0.45f, out_)));
            _work = Flow(6, _work, work, work > _work ? 0.11f : 0.20f, dt);
            _dash = Flow(7, _dash, skating && !backward && !_goalie ? Smooth(4.5f, 1.5f, speed) * Smooth(0.25f, 0.6f, _drive) : 0, 0.11f, dt);
            _clock += dt * (0.62f + 0.025f * speed + 0.35f * _drive + 0.45f * _sprint + 0.25f * Mathf.Abs(_cross) + 0.55f * _dash) * _quickly * (1 - 0.05f * Wander(_from1));
            // At an ordinary pace he takes a few strides and rides them; only getting going or going all out does he keep at it.
            _pushing = Mathf.Max(Smooth(-1, -0.15f, Mathf.Sin(_clock * 2 * Mathf.PI / 3)), Mathf.Max(_sprint, Mathf.Max(_back, Mathf.Max(Mathf.Abs(_cross), Smooth(0.25f, 0.6f, _drive)))));
            _beat = Flow(8, _beat, _stride * _pushing * (1 - _back) * (1 - 0.6f * Mathf.Abs(_cross)), 0.10f, dt);
            // With the puck his legs do the skating and the rest of him keeps still for it; pushing it ahead of him in one hand he can swing a little.
            _quiet = Flow(9, _quiet, busy ? 0.15f : i.Carrying ? Mathf.Lerp(Mathf.Lerp(0.35f, 0.60f, Smooth(5, 8, speed)), 0.90f, i.HandOff) : 1, busy ? 0.06f : 0.20f, dt);

            // Coasting or standing about he's never quite still: his weight goes over from skate to skate, he breathes, he looks round.
            _life += dt;
            _rest = Flow(13, _rest, _goalie || i.Down || i.Fists.On || i.Joy > 0 ? 0 : (1 - _stride * _pushing) * (i.Taking ? 0.25f : busy ? 0 : i.Carrying ? 0.25f : 1), 0.22f, dt);

            // ---- which way the skates run ----
            var along = 0f;
            if (speed > 0.8f && !_goalie)
            {
                along = off + (braking ? (off > 0 ? -90 : 90) : 0);
                // A blade runs both ways: take the one nearer where his feet are, within what hips allow.
                var best = float.MaxValue;
                var pick = 0f;
                for (var k = -2; k <= 2; k++)
                {
                    var c = along + 180 * k;
                    var cost = Mathf.Abs(c - _along) + (Mathf.Abs(c) > 100 ? 400 : 0) + Mathf.Abs(c) * 0.3f;
                    if (cost < best) (best, pick) = (cost, c);
                }
                along = pick;
            }
            // Barely moving, which way he drifts means little: his feet stay under him.
            along *= braking ? 1 : Smooth(0.6f, 2.4f, speed);
            // Feet have weight: they swing round, they don't snap.
            _along = Mathf.SmoothDamp(_along, along, ref _swing, 0.06f, 620, dt);
            _hips = Flow(10, _hips, Mathf.Clamp(_along * 0.55f, -50, 50), 0.08f, dt);

            // ---- lean: the harder the ice pushes him, the further he leans that way ----
            // Watched on video: McDavid's legs are 45 to 55 degrees over in a tight turn, and a man stopping hard sits back about 40.
            // Pushing himself along, it's his legs reaching back that show it, not the whole of him tipping over; and hardly moving, he needn't tip at all.
            var onward = hard > 0.3f ? Mathf.Clamp01(Vector3.Dot(_push / hard, way)) : 0;
            var over = _goalie ? 0 : Mathf.Min(MostLean, Mathf.Atan(hard / 9.8f) * Mathf.Rad2Deg * 0.92f) * (1 - _fall)
                * Mathf.Lerp(1, Mathf.Lerp(0.40f, 0.75f, _dash), onward * onward) * Mathf.Lerp(0.25f, 1, Smooth(0.5f, 2.5f, speed)) * Mathf.Lerp(1, 0.78f, _stop);
            // He swings over from one edge to the other through standing up; a body doesn't flip.
            _tilt = Vector3.SmoothDamp(_tilt, hard > 0.3f ? new Vector3(_push.x, 0, _push.z).normalized * over : Vector3.zero, ref _tilting, 0.10f, 300, dt);
            LeanAngle = _lean = _tilt.magnitude;
            if (_lean > 0.5f) _leanTo = _tilt / _lean;
            var lean = Quaternion.AngleAxis(_lean, Vector3.Cross(Vector3.up, _leanTo));
            // Off balance: his trunk goes with the knock.
            var tip = _sway.magnitude * (1 - _fall);
            if (tip > 0.002f) lean = Quaternion.AngleAxis(Mathf.Min(36, tip * 230), Vector3.Cross(Vector3.up, _sway / _sway.magnitude)) * lean;

            _upper = Upper.Mix(_upper, Playing(i), i.Action == ActionKind.None ? 1 - Mathf.Exp((i.Joy > 0 ? -7 : i.Lifted > 0 ? -20 : -14) * dt) : 1 - Mathf.Exp(-45 * dt));
            if (_goalie) GoalieBody(i, dt, speed);
            else
            {
                Body(i, lean, speed, dt);
                Rework(i, speed, dt);
                Flop(i, dt);
            }
        }

        // ------------------------------------------------------------------ skaters

        private readonly Vector3?[] _feet = new Vector3?[2];
        private readonly Vector3[] _footing = new Vector3[2];
        private const float FootSpeed = 7.5f;

        private void Body(in MotionInput i, Quaternion lean, float speed, float dt)
        {
            // Legs: glide, mixed with the stride, the crossover and the C-cut on one clock, then the stop.
            var legs = new Leg[2];
            var pushing = _pushing;
            float reach_ = _long * (1 + 0.07f * Wander(_from2)), broad = _broad * (1 + 0.05f * Wander(_from1));
            for (var k = 0; k < 2; k++)
            {
                var p = _clock + (k == 0 ? 0 : 0.5f);
                var glide = new Leg { Side = 0.17f + 0.02f * _stop + (0.09f + 0.11f * _handle) * _play, Fore = ((k == 0) == _hand > 0 ? 0.07f : -0.06f) + (k == 0 ? 0.05f : -0.05f) * Drift(7.9f, 1) * _rest * Smooth(0.8f, 3, speed), Out = 5, Load = 1 };
                var stride = Strides.At(p);
                var power = Mathf.Lerp(0.70f, 1.0f, _drive); // longer getting going, easy at speed
                stride.Side = Mathf.Lerp(0.09f, stride.Side, power);
                stride.Fore *= power;
                stride = Leg.Mix(stride, Sprints.At(p), _sprint);
                // Playing the puck he keeps his feet nearer under him.
                var tidy = 1 - 0.14f * (1 - _quiet);
                stride.Side = 0.09f + (stride.Side - 0.09f) * broad * tidy;
                stride.Fore *= reach_ * tidy;
                if (_dash > 0.01f)
                {
                    // He only leaves a foot behind him as fast as he moves off it.
                    var step = Dashes.At(p);
                    step.Fore *= Mathf.Lerp(0.55f, 1, Smooth(0.3f, 2.5f, speed));
                    stride = Leg.Mix(stride, step, _dash);
                }
                var outside = (k == 0) == _cross > 0; // turning right, the left leg is outside
                // Both crossover legs run on the clock so the feet change over at the same moments as in the stride.
                var cross = (outside ? Outsides : Insides).At(_clock + (_cross > 0 ? 0 : 0.5f));
                // Getting going backward he cuts wide; at speed, only enough to keep it.
                var back = CCuts.At(p);
                back.Side = 0.12f + (back.Side - 0.12f) * Mathf.Lerp(0.90f, 1.12f, _drive) * broad;
                var leg = Leg.Mix(glide, stride, _stride * pushing);
                leg = Leg.Mix(leg, cross, Mathf.Abs(_cross) * _stride);
                back = Leg.Mix(back, (outside ? BackOutsides : BackInsides).At(_clock + (_cross > 0 ? 0 : 0.5f)), Mathf.Abs(_cross));
                leg = Leg.Mix(leg, Leg.Mix(new Leg { Side = 0.21f, Fore = k == 0 ? 0.05f : -0.03f, Out = 2, Load = 1 }, back, _stride), _back);
                leg = Leg.Mix(leg, new Leg { Side = 0.23f, Fore = k == 0 ? 0.07f : -0.07f, Out = 0, Load = 1 }, _stop);
                // A slap shot or a hit plants the front foot: the action borrows the legs for a moment.
                // In stride he doesn't stop for it: his legs keep skating under the shot.
                var plant = Mathf.Clamp01(_upper.Lunge * 5) * (1 - 0.65f * _pace);
                var drive = Mathf.Max(0, _upper.Lunge - 0.08f); // up and through off the back leg
                var front = (k == 0) == _hand < 0; // a right shot steps onto his left foot
                leg = Leg.Mix(leg, new Leg { Side = front ? 0.18f : 0.20f, Fore = front ? 0.24f : -0.16f - 1.5f * drive, Out = front ? 6 : 34, Toe = front ? 0 : 130 * drive, Load = front ? 1 : 0.6f }, plant * 0.85f);
                leg = Leg.Mix(leg, front ? new Leg { Side = 0.15f, Fore = 0.32f, Out = 6, Load = 1 } : new Leg { Side = 0.13f, Fore = -0.50f, Out = 8, Toe = 62, Load = 1 }, _upper.Kneel);
                legs[k] = leg;
            }

            // Striding, his pushing leg needs the room: he can't stand as tall as when he coasts.
            // Moving at all his knees are soft and he sits back a little; only standing about is he straight.
            var riding = Smooth(0.8f, 3, speed);
            var stand = StandTall() + 0.03f * (1 - _play) * (1 - _stop) - 0.015f * riding - 0.02f * _stride;
            var bent = Mathf.Max(_work, 0.55f * Mathf.InverseLerp(16, MostLean, _lean));
            var tall = Mathf.Lerp(stand, Mathf.Lerp(0.80f, 0.83f, _dash), bent) - 0.05f * Smooth(0.7f, 1, _play) * (1 - _tucked) * (1 - Smooth(0, 0.5f, _shot)) - 0.02f * _digging * _stride - 0.02f * _stop - 0.01f * Mathf.Abs(_cross) - 0.06f * _back * riding - _upper.Dip;
            var shift = lean * new Vector3(0, tall, 0);
            // Leaning brings his hips down: his legs are only so long. (Swayed by a knock, he keeps his height.)
            tall *= Mathf.Lerp(1, Mathf.Cos(_lean * Mathf.Deg2Rad), 0.4f);
            shift.y = 0;
            var frame = Quaternion.Euler(0, Mathf.Lerp(_along, _hips, Mathf.Max(_stop, Mathf.InverseLerp(20, 60, Mathf.Abs(_along)))), 0);
            var feet = new Vector3[2];
            float load = 0, over = 0;
            for (var k = 0; k < 2; k++)
            {
                var side = k == 0 ? -1 : 1;
                feet[k] = frame * new Vector3(side * legs[k].Side, 0, legs[k].Fore) - shift * 0.45f;
                // Knocked, he steps out the way he's going, with the foot on that side.
                if (_sway.sqrMagnitude > 1e-5f) feet[k] += _sway * (Vector3.Dot(feet[k], _sway) > 0 ? 1.9f : 0.5f);
                feet[k] = Clear(feet[k], i);
                // However suddenly the move changes, a foot has to get there: no quicker than it comes through in a sprint.
                if (_feet[k] is Vector3 was) feet[k] = dt > 0.1f ? feet[k] : Vector3.SmoothDamp(was, feet[k], ref _footing[k], 0.012f, FootSpeed, dt);
                _feet[k] = feet[k];
                Grip(k, side, legs[k], ref feet[k], i, dt);
                load += legs[k].Load;
                over += legs[k].Load * side * legs[k].Side;
            }

            // Hips ride over whichever skate has the weight.
            // Striding, it's one long sway from skate to skate, wider the longer the push.
            var ridden = Mathf.Lerp(over / Mathf.Max(0.3f, load) * 0.42f, -Mathf.Lerp(0.075f, 0.12f, Mathf.Max(_sprint, _dash)) * _broad * Wave(Riding + 0.03f), _beat);
            var hips = new Vector3(0, Mathf.Lerp(tall, 0.24f, _fall), 0) + shift * 0.55f + frame * new Vector3(ridden, 0, Mathf.Lerp(-0.02f - 0.035f * riding, -0.15f, _work));
            hips += Vector3.forward * (_upper.Lunge * (1 - 0.5f * _pace));
            // Handling it on the spot, his weight goes over with the puck, from one foot to the other.
            hips.x += 0.22f * Mathf.Clamp(i.Blade.x + _hand * 0.40f, -0.6f, 0.6f) * _handle;
            var beat = _beat * Mathf.Lerp(0.8f, 1.15f, Mathf.Max(_sprint, _dash));
            // Gliding, his weight still goes from one skate to the other.
            var over_ = Drift(4.7f, 0) * _rest;
            hips += new Vector3(0.034f * over_, 0, 0.012f * Drift(6.1f, 4) * _rest);
            // The leg he pushes with straightens right out, and he goes down with it as it gets away from him; as his feet come under him again he's up.
            if (_fall < 0.05f)
            {
                // Only so far, though: a skate that would have him squatting to reach it goes down nearer to him instead.
                var least = hips.y - Mathf.Lerp(0.07f, 0.13f, Mathf.Max(_digging * _stride, _stop));
                for (var k = 0; k < 2; k++) feet[k] = Nearer(k, new Vector3(hips.x, least, hips.z), feet[k], legs[k]);
                var most = Mathf.Clamp(Reaches(hips, feet, legs), least, hips.y);
                // He drops into a stop or a turn at once, but stays down there going from one thing to the next: he only comes up as fast as legs lift him.
                if (_height <= 0) (_height, _flow[11]) = (most, 0);
                hips.y = _height = Mathf.Min(hips.y, Flow(11, _height, most, most < _height ? 0.045f : Mathf.Lerp(0.09f, 0.05f, _shot), dt));
            }
            else _height = hips.y;

            // Trunk: nearly straight coasting, bent well forward when he drives; it turns against the hips and stays more upright than the lean.
            var reach = new Vector2(i.Blade.x, i.Blade.z).magnitude;
            var stretch = Mathf.Clamp(reach - 1.1f, 0, 0.8f);
            var toBlade = Mathf.Atan2(i.Blade.x, Mathf.Max(0.2f, i.Blade.z)) * Mathf.Rad2Deg;
            _chest = Flow(12, _chest, _hips * 0.3f + Mathf.Clamp(toBlade, -80, 80) * (0.10f + 0.22f * _handle + 0.40f * stretch) + _hand * 0.45f * _play * Mathf.Clamp(_hand * toBlade, 0, 60), 0.085f, dt);
            // Every push takes his trunk down, in line with the leg that gives it, and he comes up again as his feet pass: twice a stride, and more the harder he goes.
            var dive = Mathf.Lerp(3.5f, 10, Mathf.Max(_sprint, 0.8f * _dash)) * _beat * Mathf.Lerp(0.6f, 1, _quiet) * Mathf.Cos((_clock - Pushed - 0.01f) * 4 * Mathf.PI);
            // How far over he is comes a little after his legs change what they're doing.
            _trunk = Flow(14, _trunk, Mathf.Lerp(7 + (4 + 2 * _play) * riding, 38 + 2 * _play, _work) + 2 * _stride + 9 * _sprint * (1 - _dash) - 5 * _dash - 9 * _back * _work + 9 * _stop, 0.06f, dt);
            var pitch = _bent + dive + _trunk + (1.1f * Breath + 1.6f * Drift(6.7f, 2)) * _rest + _upper.Pitch + 9 * _gloom + 24 * stretch * (1 - _wait) + (7 * _work + 2 * _handle) * _play * _set + 26 * _wait * _set;
            var fall = Quaternion.Euler(62 * _fall, 0, 0);
            // Pushed backward, his feet go out in front of him but his chest stays over them.
            var upright = Quaternion.Slerp(Quaternion.identity, lean, 0.62f - 0.26f * Smooth(18, 40, _lean) * (1 - _fall) - 0.34f * Mathf.Clamp01(-_leanTo.z) * (1 - _fall));
            // Backward his hips go with each cut and his shoulders the other way; crossing over, his chest is turned into the bend and works against his legs.
            var cuts = _back * _stride * Wave(0.34f);
            var crosses = Mathf.Abs(_cross) * _stride * Wave(_cross > 0 ? 0.35f : 0.85f);
            var hipTurn = lean * Quaternion.Euler(0, _hips - _hand * _upper.Hips - 6 * beat * Wave(Pushed) + 5 * cuts, 0) * fall * Quaternion.Euler(pitch * 0.55f, 0, -3 * beat * Wave(Riding) + 3.5f * over_);
            // His shoulders go against his hips: the one over the leg that's pushing comes forward. Less with both hands on the stick.
            var tips = Mathf.Lerp(3.5f, 6.5f, Mathf.Max(_sprint * (1 - _dash), 0.3f * _dash)) * Mathf.Lerp(0.5f, 1, _quiet) * _beat;
            var turned = Mathf.Lerp(5, 12, Mathf.SmoothStep(0, 1, _free)) * beat * _quiet * _loosely * (1 + 0.12f * Wander(_from1));
            // With both hands on it, the shoulder over the low hand comes round and down to the shaft.
            var chestTurn = upright * Quaternion.Euler(0, _chest + _hand * (34 * _play * (1 - 0.7f * stretch) - _upper.Yaw) + turned * Wave(Pushed + ShouldersLate)
                + (4 * Drift(5.3f, 1) + 0.22f * _headYaw * (1 - _play * _set)) * _rest - 5 * cuts * _quiet + (9 * _cross * _stride + 5 * crosses) * Mathf.Lerp(0.5f, 1, _quiet), 0) * fall
                * Quaternion.Euler(pitch, 0, tips * Wave(Riding + 0.5f * ShouldersLate) - 2.5f * over_ + 3 * cuts * _quiet + 3 * crosses * _quiet + _hand * 18 * _play * Mathf.Lerp(0.5f, 1, _set));
            if (_shot > 0)
            {
                hips = Vector3.Lerp(hips, new Vector3(-_hand * _pose.Hips.x, _pose.Hips.y, _pose.Hips.z) + shift * 0.35f, _shot);
                var toNet = Quaternion.Slerp(Quaternion.identity, lean, 0.4f) * Quaternion.Euler(_pose.Lean, 0, 0);
                hipTurn = Quaternion.Slerp(hipTurn, Quaternion.Slerp(Quaternion.identity, toNet, 0.6f) * Quaternion.Euler(0, -_hand * _pose.HipTurn, 0) * Quaternion.Euler(_pose.Bend * 0.5f, 0, 0), _shot);
                chestTurn = Quaternion.Slerp(chestTurn, toNet * Quaternion.Euler(0, -_hand * _pose.ChestTurn, 0) * Quaternion.Euler(_pose.Bend, 0, _hand * 16 * (1 - _pose.Free)), _shot);
            }
            chestTurn = Quaternion.Euler(0, _twist + _brought, 0) * chestTurn;
            // Shoulders only turn so far on hips: past that his hips come round with them.
            var wound = Joints.Read(Bone.Chest, Quaternion.Inverse(hipTurn) * chestTurn, Vector3.up).x;
            const float easy = Joints.TrunkTurn * 0.8f;
            if (Mathf.Abs(wound) > easy) hipTurn = Quaternion.AngleAxis((wound - Mathf.Sign(wound) * easy) * 0.9f, hipTurn * Vector3.up) * hipTurn;
            var at = new Vector3[2];
            var foot = new Quaternion[2];
            var knee = new Vector3[2];
            for (var k = 0; k < 2; k++)
            {
                var side = k == 0 ? -1 : 1;
                // On his edges: the blades tip with the lean.
                var yaw = Quaternion.Euler(0, _along + _edge[k], 0);
                var tilt = Quaternion.Slerp(Quaternion.identity, lean, 0.8f) * Quaternion.AngleAxis(legs[k].Load < 0.9f ? side * 10 * (1 - legs[k].Load) * _stride : 0, yaw * Vector3.forward);
                foot[k] = tilt * yaw * Quaternion.Euler(legs[k].Toe, 0, 0);
                at[k] = feet[k] + Vector3.up * legs[k].Lift;
                if (_fall > 0.01f)
                {
                    var trail = hips + fall * new Vector3(side * 0.17f, -0.62f, -0.10f);
                    trail.y = Mathf.Max(0.02f, trail.y - SkateHeight);
                    at[k] = Vector3.Lerp(at[k], trail, _fall);
                    foot[k] = Quaternion.Slerp(foot[k], Quaternion.Euler(75, side * 20, 0), _fall);
                }
                knee[k] = yaw * Vector3.forward + Vector3.up * 0.15f + Vector3.right * (side * 0.12f);
                if (_shot > 0)
                {
                    // Standing, his skates are set across the shot; moving, they run the way he's going.
                    var front = side == (_shotKind == ActionKind.Backhand ? -_hand : _hand); // the one nearer the net
                    var (spot, turn, toe) = front ? (_pose.Front, _pose.FrontTurn, 0) : (_pose.Back, _pose.BackTurn, _pose.BackToe);
                    var set = Quaternion.Euler(0, Mathf.LerpAngle(-_hand * turn, _along + side * 6, _pace), 0);
                    at[k] = Vector3.Lerp(at[k], new Vector3(-_hand * spot.x, spot.y, spot.z) - shift * 0.35f, _shot);
                    foot[k] = Quaternion.Slerp(foot[k], set * Quaternion.Euler(toe, 0, 0), _shot);
                    knee[k] = Vector3.Slerp(knee[k], set * Vector3.forward + Vector3.up * 0.15f, _shot);
                }
            }
            hips = SitBack(hips, hipTurn, at, foot, knee, dt);
            _m.MoveHips(hips);
            _m.Turn(Bone.Hips, hipTurn);
            _m.Turn(Bone.Spine, Quaternion.Slerp(hipTurn, chestTurn, 0.5f));
            _m.Turn(Bone.Chest, chestTurn);
            // His eyes are on the puck, wherever it is; with it on his own stick, his head's up and only now and then goes down to it.
            var puck = i.Watch;
            var yaw_ = i.Carrying || puck.sqrMagnitude < 0.3f ? toBlade * 0.25f : Mathf.Atan2(puck.x, puck.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(yaw_) > 140) yaw_ = _headYaw > 0 ? 140 : -140; // right behind him: he keeps looking over the same shoulder
            yaw_ *= 1 - _shot; // shooting, he looks where it's going, over his front shoulder
            // (With nothing near him he looks about.)
            _headYaw = Ease(_headYaw, Mathf.Clamp(yaw_ * 0.8f + 9 * Drift(3.9f, 3) * _rest * Smooth(3, 7, puck.magnitude), -68, 68) * (1 - _fall), 7, dt);
            var look = Quaternion.Slerp(Quaternion.identity, lean, 0.3f) * Quaternion.Euler(0, _headYaw, 0) * Quaternion.Euler(Mathf.Lerp(5, 11, _work) + 25 * _fall + 30 * _gloom - 14 * _lift, 0, 0);
            if (_swaying.sqrMagnitude > 1e-4f) look = Quaternion.FromToRotation(Vector3.up, Vector3.up - Vector3.ClampMagnitude(_swaying, 2) * 0.16f) * look;
            _m.Turn(Bone.Neck, Quaternion.Slerp(chestTurn, look, 0.45f));
            _m.Turn(Bone.Head, look);

            for (var k = 0; k < 2; k++) Plant(k, at[k], foot[k], knee[k]);

            _m.Turn(Bone.ShoulderL, chestTurn);
            _m.Turn(Bone.ShoulderR, chestTurn);
            if (i.Official) Bare(i, chestTurn);
            else if (i.Fists.On) FistsUp(i, chestTurn);
            else Hands(i);
        }

        /// <summary>
        /// A blade runs along the ice the way it points and hardly at all across it. So a skate he has weight on points the way that
        /// foot is really going (the way he is, and out as he pushes: a lot when he's slow, a little at speed), and what's left over
        /// its edge holds. Only stopping do they go sideways.
        /// </summary>
        private void Grip(int k, int side, in Leg leg, ref Vector3 foot, in MotionInput i, float dt)
        {
            const float MostIn = 28, MostOut = 48, Slack = 0.12f;
            var want = side * leg.Out;
            var on = Mathf.Clamp01(leg.Load / 0.25f) * Mathf.Clamp01(1 - leg.Lift / 0.01f) * (1 - _stop) * (1 - _fall) * (1 - _shot) * (1 - Mathf.Clamp01(_upper.Lunge * 5));
            if (_stepped[k] is Vector3 was && dt < 0.1f)
            {
                var spin = i.Spin * Mathf.Deg2Rad;
                var go = new Vector3(i.Velocity.x, 0, i.Velocity.z) + spin * new Vector3(foot.z, 0, -foot.x) + Vector3.ClampMagnitude(foot - was, FootSpeed * dt) / dt;
                go.y = 0;
                go = Quaternion.Euler(0, -_along, 0) * go;
                // Backward, it runs on the same line. Going forward, a foot that's pushed back as fast as he moves off it is hardly running
                // anywhere: which way that little is means nothing, and it stays turned out as he has it.
                if (_back > 0.5f) go *= go.z < 0 ? -1 : 1;
                else go.z = Mathf.Max(go.z, 0.6f);
                var way = Mathf.Atan2(go.x, go.z) * Mathf.Rad2Deg;
                go = Quaternion.Euler(0, _along, 0) * go;
                // Only stepping across himself does a skate turn in far.
                way = side * Mathf.Clamp(side * way, -Mathf.Lerp(8, MostIn, Mathf.Max(_back, Mathf.Abs(_cross))), MostOut);
                // Off the ice it swings round easily, no further out than it has to by the time it's down again.
                var sure = on * Smooth(0.5f, 1.4f, go.magnitude) * (1 - _dash);
                _edge[k] = Mathf.MoveTowards(_edge[k], Mathf.Lerp(want * Mathf.Lerp(1, 0.55f, Smooth(2, 6, i.Velocity.magnitude)), way, sure), Mathf.Lerp(190, 520, on) * dt);
                var across = Quaternion.Euler(0, _along + _edge[k], 0) * Vector3.right;
                _bite[k] = Vector3.ClampMagnitude(_bite[k] - across * (Vector3.Dot(go, across) * dt * on * 0.85f), Slack) * Mathf.Exp(-Mathf.Lerp(12, 3, on) * dt);
            }
            else (_edge[k], _bite[k]) = (want, Vector3.zero);
            _stepped[k] = foot;
            foot += _bite[k];
        }

        /// <summary>A foot brought in as near as that leg needs it, with his hips there.</summary>
        private Vector3 Nearer(int k, Vector3 hips, Vector3 foot, in Leg leg)
        {
            var (thigh, long_, ankle) = Stretch(k, foot, leg);
            var up = hips.y + thigh.y - ankle.y;
            var far = Mathf.Sqrt(Mathf.Max(0.01f, long_ * long_ - up * up));
            var off = new Vector3(ankle.x - hips.x - thigh.x, 0, ankle.z - hips.z);
            // The nearer a leg is to straight, the less further it goes: it eases out to there, it doesn't come up against a wall.
            // (All out he pushes it through: that leg finishes nearly straight.)
            var easy = Mathf.Lerp(0.80f, 0.89f, _beat);
            var at = off.magnitude / far;
            if (at <= easy) return foot;
            return foot - off * (1 - (easy + (1 - easy) * (float)System.Math.Tanh((at - easy) / (1 - easy))) / at);
        }

        /// <summary>Where that leg starts from his hips, how long it is all but straight, and where its ankle is with the foot there.</summary>
        private (Vector3 thigh, float long_, Vector3 ankle) Stretch(int k, Vector3 foot, in Leg leg)
        {
            var (thigh, shin, skate) = k == 0 ? (Bone.ThighL, Bone.ShinL, Bone.FootL) : (Bone.ThighR, Bone.ShinR, Bone.FootR);
            var toe = leg.Toe * Mathf.Deg2Rad;
            // Up on his toe, his ankle is higher and further forward.
            return (_m.Rest(thigh) - _m.Rest(Bone.Hips), 0.985f * ((_m.Rest(thigh) - _m.Rest(shin)).magnitude + (_m.Rest(shin) - _m.Rest(skate)).magnitude),
                foot + new Vector3(0, leg.Lift + SkateHeight * Mathf.Cos(toe) + 0.12f * Mathf.Sin(toe), 0.10f * Mathf.Sin(toe)));
        }

        /// <summary>As high as his hips can be with both feet where they are, neither leg quite straight. (A foot off the ice doesn't hold him down.)</summary>
        private float Reaches(Vector3 hips, Vector3[] feet, Leg[] legs)
        {
            var most = 2f;
            for (var k = 0; k < 2; k++)
            {
                var on = Mathf.Clamp01(legs[k].Load / 0.25f) * Mathf.Clamp01(1 - legs[k].Lift / 0.04f);
                if (on <= 0) continue;
                var (joint, long_, ankle) = Stretch(k, feet[k], legs[k]);
                var off = new Vector2(hips.x + joint.x - ankle.x, hips.z - ankle.z).sqrMagnitude;
                var high = ankle.y + Mathf.Sqrt(Mathf.Max(0.04f, long_ * long_ - off)) - joint.y;
                most = Mathf.Min(most, Mathf.Lerp(hips.y, high, on));
            }
            return most;
        }

        /// <summary>How far his shoulders have turned to bring his low arm across to the stick, degrees.</summary>
        private float _brought;
        /// <summary>How far his weight is back off his toes, metres.</summary>
        private float _sat;
        /// <summary>How far he has come down to a leg that's stretched right out, metres.</summary>
        private float _sunk;

        /// <summary>
        /// A skate only lets his shin so far forward. Getting low, he sits back over his heels, as on a chair, until the skates he's
        /// standing on are flat with their ankles easy.
        /// </summary>
        private Vector3 SitBack(Vector3 hips, Quaternion hipTurn, Vector3[] at, Quaternion[] foot, Vector3[] knee, float dt)
        {
            const float comfortable = Joints.ToeUp - 5;
            var way = Vector3.zero;
            for (var k = 0; k < 2; k++) way += Vector3.ProjectOnPlane(foot[k] * Vector3.forward, Vector3.up);
            if (way.sqrMagnitude < 0.05f || _fall > 0.5f) way = Vector3.forward;
            way.Normalize();
            var back = 0f;
            for (var step = 0; step < 6; step++)
            {
                var past = 0f;
                for (var k = 0; k < 2; k++)
                {
                    // One that's off the ice or up on its toe has no weight on it.
                    var standing = Mathf.Clamp01(1 - (at[k].y - 0.01f) / 0.03f) * Mathf.InverseLerp(0.12f, 0.02f, -(foot[k] * Vector3.forward).y);
                    if (standing <= 0) continue;
                    var (thigh, shin) = k == 0 ? (Bone.ThighL, Bone.ShinL) : (Bone.ThighR, Bone.ShinR);
                    var ankle = at[k] + foot[k] * (Vector3.up * SkateHeight);
                    var hip = hips - way * back + hipTurn * (_m.Rest(thigh) - _m.Rest(Bone.Hips));
                    float l1 = (_m.Rest(shin) - _m.Rest(thigh)).magnitude, l2 = (_m.Rest(k == 0 ? Bone.FootL : Bone.FootR) - _m.Rest(shin)).magnitude;
                    var d = hip - ankle;
                    var len = Mathf.Clamp(d.magnitude, 0.2f, (l1 + l2) * 0.998f);
                    var up = d.normalized;
                    var along = (l2 * l2 - l1 * l1 + len * len) / (2 * len);
                    var out_ = Vector3.ProjectOnPlane(knee[k], up).normalized * Mathf.Sqrt(Mathf.Max(0, l2 * l2 - along * along));
                    var leg = Quaternion.Inverse(foot[k]) * (up * along + out_);
                    past = Mathf.Max(past, standing * (Mathf.Atan2(leg.z, leg.y) * Mathf.Rad2Deg - comfortable));
                }
                if (past <= 0.3f) break;
                back = Mathf.Min(MostSat, back + past * 0.006f);
            }
            _sat = Ease(_sat, back, 16, dt);
            hips -= way * _sat;
            // And a leg that's stretched right out brings him down to it.
            var low = 0f;
            for (var k = 0; k < 2 && _fall < 0.5f; k++)
            {
                var (thigh, shin, skate) = k == 0 ? (Bone.ThighL, Bone.ShinL, Bone.FootL) : (Bone.ThighR, Bone.ShinR, Bone.FootR);
                var d = hips + hipTurn * (_m.Rest(thigh) - _m.Rest(Bone.Hips)) - at[k] - foot[k] * (Vector3.up * SkateHeight);
                var leg = ((_m.Rest(shin) - _m.Rest(thigh)).magnitude + (_m.Rest(skate) - _m.Rest(shin)).magnitude) * 0.99f;
                var flat = d.x * d.x + d.z * d.z;
                low = Mathf.Max(low, d.y - Mathf.Sqrt(Mathf.Max(0.01f, leg * leg - flat)));
            }
            _sunk = Ease(_sunk, Mathf.Min(low, 0.14f), 20, dt);
            return hips + Vector3.down * _sunk;
        }

        private const float MostSat = 0.20f;

        private readonly Vector3[] _bare = new Vector3[2];

        /// <summary>A linesman's arms: easy at his sides, swinging as he skates, the right one out over the dot with the puck.</summary>
        private void Bare(in MotionInput i, Quaternion chest)
        {
            for (var k = 0; k < 2; k++)
            {
                var side = k == 0 ? -1 : 1;
                var (arm, fore, hand) = k == 0 ? (Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
                var shoulder = _m.At(arm);
                var swing = Swing(side) * _beat;
                var at = shoulder + Quaternion.Slerp(Quaternion.identity, chest, 0.5f) * new Vector3(side * 0.15f, -0.47f, 0.10f + 0.20f * swing);
                if (k == 1 && i.Offer is Vector3 puck) at = shoulder + Vector3.ClampMagnitude(puck - shoulder, 0.56f);
                _bare[k] = _bare[k] == Vector3.zero ? at : Vector3.Lerp(_bare[k], at, 1 - Mathf.Exp(-12 * i.Dt));
                _m.Reach(arm, fore, hand, _bare[k], new Vector3(side * 0.6f, -0.3f, -1));
                _m.Turn(hand, Quaternion.Inverse(_m.Root.rotation) * _m.Facing(fore));
            }
        }

        /// <summary>
        /// Both hands up with something held between them, over whatever his arms were doing: <paramref name="up"/> metres over his shoulders,
        /// <paramref name="wide"/> either side of him and <paramref name="ahead"/> in front, as far as <paramref name="share"/> of the way there.
        /// Returns where his palms are, in the world.
        /// </summary>
        public (Vector3 Left, Vector3 Right) Raise(float up, float wide, float ahead, float share)
        {
            var palms = new Vector3[2];
            var middle = (_m.At(Bone.UpperArmL) + _m.At(Bone.UpperArmR)) / 2;
            for (var k = 0; k < 2; k++)
            {
                var side = k == 0 ? -1 : 1;
                var (arm, fore, hand) = k == 0 ? (Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
                // (Up past his face and not through it: from in front of his chest.)
                var from = middle + new Vector3(side * wide * 0.9f, -0.12f, 0.42f);
                var to = middle + new Vector3(side * wide, up, ahead);
                var at = Vector3.Lerp(from, to, share) + Vector3.forward * (0.10f * Mathf.Sin(share * Mathf.PI));
                _m.Reach(arm, fore, hand, at, new Vector3(side * 1.0f, -0.35f, 0.15f), kept: true);
                _m.Turn(hand, Quaternion.Inverse(_m.Root.rotation) * _m.Facing(fore));
                palms[k] = _m.Where(hand);
            }
            return (palms[0], palms[1]);
        }

        /// <summary>Hips when he stands easy on his skates, knees just off straight.</summary>
        private float StandTall() => _m.Rest(Bone.Hips).y + SkateHeight - _m.Rest(Bone.FootL).y - 0.045f;

        /// <summary>A skater standing easy for his picture: upright, both arms hanging, the stick in one hand with its blade on the ice in front of him.</summary>
        public void Stand(float time) => Stand(time, 0, 0);

        /// <summary>
        /// The same man walking on his skates, off the ice: <paramref name="gone"/> metres so far, <paramref name="share"/> of a full step.
        /// One foot stays where it is on the floor while the other comes through over it, and his hips go up and down with them.
        /// </summary>
        public void Walk(float time, float gone, float share = 1) => Stand(time, gone, share);

        /// <summary>
        /// Sitting on a bench in all his gear, forearms on his thighs and his hands together between his knees. <paramref name="trunk"/> and
        /// <paramref name="head"/> are how far round he's turned (degrees, the head past the trunk), <paramref name="down"/> how far his head hangs,
        /// <paramref name="hunch"/> how far he's bent over (0 upright, 1 elbows on his knees), and <paramref name="says"/> how much his right hand
        /// is saying it as well.
        /// </summary>
        public void Sit(float time, float trunk, float head, float down, float hunch, float says)
        {
            var breath = Mathf.Sin(time * 1.5f);
            _m.MoveHips(new Vector3(0, 0.59f, 0));
            var bend = Mathf.Lerp(6, 24, hunch) + 0.5f * breath;
            _m.Turn(Bone.Hips, Quaternion.Euler(Mathf.Lerp(-6, 6, hunch), trunk * 0.1f, 0));
            _m.Turn(Bone.Spine, Quaternion.Euler(bend * 0.6f, trunk * 0.5f, 0));
            var chest = Quaternion.Euler(bend, trunk, 1.5f * Mathf.Sin(time * 0.31f));
            foreach (var b in new[] { Bone.Chest, Bone.ShoulderL, Bone.ShoulderR }) _m.Turn(b, chest);
            _m.Turn(Bone.Neck, Quaternion.Euler(bend * 0.6f + down * 0.45f, trunk + head * 0.45f, 0));
            _m.Turn(Bone.Head, Quaternion.Euler(down, trunk + head, 0));
            for (var k = 0; k < 2; k++)
            {
                var side = k == 0 ? -1 : 1;
                Plant(k, new Vector3(side * 0.21f, 0, 0.44f + (k == Further ? 0.07f : 0)), Quaternion.Euler(0, side * 9, 0), new Vector3(side * 0.22f, 0.5f, 1));
                var (arm, fore, hand) = k == 0 ? (Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
                var rest = new Vector3(side * 0.085f, 0.66f + 0.004f * breath, 0.45f + side * 0.02f);
                // (What a hand does when its owner's making a point: up a little, out a little, and back where it was.)
                var talk = k == 1 ? says : says * 0.25f;
                rest += talk * new Vector3(side * (0.09f + 0.05f * Mathf.Sin(time * 2.3f)), 0.13f + 0.05f * Mathf.Sin(time * 3.7f + 1), 0.04f + 0.03f * Mathf.Sin(time * 2.9f));
                _m.Reach(arm, fore, hand, rest, new Vector3(side * 0.9f, -0.5f, -0.5f), kept: true);
                _m.Turn(hand, Quaternion.Inverse(_m.Root.rotation) * _m.Facing(fore));
            }
        }

        /// <summary>The foot he sits with further out.</summary>
        private int Further => _hand > 0 ? 0 : 1;

        private const float Pace = 0.62f; // from one foot to the other

        private void Stand(float time, float gone, float share)
        {
            var beat = Mathf.Repeat(gone / (2 * Pace), 1);
            // (Down for a little more than half of it, so there's a moment on both.)
            const float Down = 0.56f;
            (float Ahead, float Up, float Toe) Foot(float at)
            {
                at = Mathf.Repeat(at, 1);
                var most = Pace * Down;
                if (at < Down) return (Mathf.Lerp(most, -most, at / Down), 0, at > 0.44f ? (at - 0.44f) / (Down - 0.44f) * 10 : 0);
                var t = (at - Down) / (1 - Down);
                return (Mathf.Lerp(-most, most, Mathf.SmoothStep(0, 1, t)), 0.085f * Mathf.Sin(t * Mathf.PI), Mathf.Lerp(16, -7, t));
            }
            var sway = share * Mathf.Sin(beat * 2 * Mathf.PI);
            var breath = Mathf.Sin(time * 1.6f);
            var top = _hand > 0 ? 1 : 0; // shoots left: the stick is in his right hand
            _m.MoveHips(_m.Rest(Bone.Hips) + new Vector3(-0.022f * sway, SkateHeight - _m.Rest(Bone.FootL).y - 0.02f - share * (0.045f - 0.014f * Mathf.Cos(beat * 4 * Mathf.PI)), 0));
            var trunk = Quaternion.Euler(3 + 0.6f * breath + 2 * share, 3 * sway, 1.2f * sway);
            foreach (var b in new[] { Bone.Hips, Bone.Spine, Bone.Chest, Bone.Neck, Bone.Head, Bone.ShoulderL, Bone.ShoulderR }) _m.Turn(b, b == Bone.Hips || b == Bone.Head ? Quaternion.identity : trunk);
            for (var k = 0; k < 2; k++)
            {
                var side = k == 0 ? -1 : 1;
                var foot = Foot(beat + (k == 0 ? 0 : 0.5f));
                Plant(k, new Vector3(side * Mathf.Lerp(0.17f, 0.13f, share), foot.Up * share, 0.02f + foot.Ahead * share), Quaternion.Euler(foot.Toe * share, side * 12, 0), new Vector3(side * 0.2f, 0.1f, 1));
                var swing = -foot.Ahead / Pace * share; // an arm goes with the other leg
                var (arm, fore, hand) = k == 0 ? (Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
                var shoulder = _m.At(arm);
                if (k != top)
                {
                    // It hangs by itself: a little bend in the elbow, his palm to his thigh.
                    _m.Reach(arm, fore, hand, shoulder + new Vector3(side * 0.13f, -0.53f + 0.03f * Mathf.Abs(swing), 0.05f + 0.004f * breath + 0.20f * swing), new Vector3(side * 0.35f, 0, -1));
                    _m.Turn(hand, Quaternion.Inverse(_m.Root.rotation) * _m.Facing(fore));
                    continue;
                }
                // The arm straight down, his hand near the top of the stick, and the rest of it out in front.
                const float Below = 0.20f;
                var Blade = 0.045f + 0.10f * share;
                var grip = shoulder + new Vector3(side * 0.14f, -0.625f + 0.05f * share, 0.07f + 0.06f * swing);
                var reach = StickLength - Below;
                var drop = grip.y - Blade;
                var out_ = new Vector3(-side * 0.12f, 0, 1).normalized * Mathf.Sqrt(reach * reach - drop * drop);
                var heel = new Vector3(grip.x, Blade, grip.z) + out_;
                var line = (grip - heel).normalized;
                _m.LayStick(heel + line * StickLength, heel, _hand);
                var easy = Hanging(side, trunk);
                easy.Elbow = new Vector3(side * 0.4f, 0, -1);
                _arms[k].Hold(grip, -line, trunk, easy, 1);
                _arms[k].Forget();
            }
        }

        /// <summary>How far his blade is moved over because somebody's shin, wherever his stride has it, is against the stick.</summary>
        private Vector3 _aside;

        /// <summary>The core keeps sticks out of where a man stands; a leg out in a stride is a little wide of that, and the stick rides round it.</summary>
        private static Vector3 Around(Vector3 knob, Vector3 blade, in MotionInput i)
        {
            const float Stick = 0.025f, Most = 0.18f;
            var by = Vector3.zero;
            for (var n = 0; n < i.MenCount; n++)
            {
                var post = i.Men![n];
                if (!post.Shin) continue;
                var (deep, at, way) = (0f, 1f, Vector3.zero);
                for (var k = 6; k <= 16; k++)
                {
                    var on = Vector3.Lerp(knob, blade + by, k / 16f);
                    var off = on - post.Nearest(on);
                    off.y = 0;
                    var d = post.Radius + Stick - off.magnitude;
                    if (d > deep) (deep, at, way) = (d, k / 16f, off.normalized);
                }
                by += way * (deep / at);
            }
            return Vector3.ClampMagnitude(by, Most);
        }

        /// <summary>A foot set down beside somebody else's, not in it: skate and shin both. He does half of it; the other man does the rest.</summary>
        private static Vector3 Clear(Vector3 foot, in MotionInput i)
        {
            const float Shin = 0.09f, Up = 0.28f;
            for (var n = 0; n < i.MenCount; n++)
            {
                var post = i.Men![n];
                if (!post.Shin) continue;
                var at = foot + Vector3.up * Up;
                var off = at - post.Nearest(at);
                off.y = 0;
                var deep = post.Radius + Shin - off.magnitude;
                if (deep <= 0) continue;
                foot += (off.sqrMagnitude > 1e-6f ? off.normalized : Vector3.right) * Mathf.Min(0.12f, 0.6f * deep);
            }
            return foot;
        }

        /// <summary>How far each heel is up off the ice because his ankle goes no further, and how fast it's moving (degrees).</summary>
        private readonly float[] _heel = new float[2], _heeling = new float[2];
        private float _dt;

        /// <summary>Put a skate on (or over) the ice and bend the leg to it.</summary>
        private void Plant(int k, Vector3 contact, Quaternion foot, Vector3 knee, float shinOut = 0)
        {
            var ankle = contact + foot * (Vector3.up * SkateHeight);
            // Toe down or tipped, the blade still doesn't go through the ice.
            var low = Mathf.Min(0, Mathf.Min((contact + foot * new Vector3(0, 0, 0.17f)).y, (contact + foot * new Vector3(0, 0, -0.11f)).y));
            // (Coming off his toe the skate leaves the ice gently.)
            const float gently = 0.012f;
            var near = Mathf.Max(0, gently - Mathf.Abs(Mathf.Min((contact + foot * new Vector3(0, 0, 0.17f)).y, (contact + foot * new Vector3(0, 0, -0.11f)).y))) / gently;
            low -= near * near * gently / 4;
            ankle.y -= low;
            // A bent knee lets the shin turn out a little under it, and the foot with it.
            (Quaternion, Quaternion)? own = shinOut > 0 ? (Quaternion.identity, Quaternion.Euler(0, k == 0 ? -shinOut : shinOut, 0)) : null;
            _m.Reach(k == 0 ? Bone.ThighL : Bone.ThighR, k == 0 ? Bone.ShinL : Bone.ShinR, k == 0 ? Bone.FootL : Bone.FootR, ankle, knee, foot, own: own);
            var skate = k == 0 ? Bone.FootL : Bone.FootR;
            _m.Turn(skate, foot);
            // Where his ankle doesn't go that far the heel comes up, and he's on the front of the blade.
            if (PlayerModel.Boneless) return;
            var toe = contact + Vector3.down * low + foot * new Vector3(0, 0, 0.12f);
            var up = 0f;
            for (var k2 = 0; k2 < 3; k2++)
            {
                var stiff = _m.Asked[(int)skate];
                if (stiff < 0.05f) break;
                up = Mathf.Min(up + stiff * 0.9f, 45);
                var raised = foot * Quaternion.Euler(up, 0, 0);
                ankle = toe + raised * new Vector3(0, SkateHeight, -0.12f);
                _m.Reach(k == 0 ? Bone.ThighL : Bone.ThighR, k == 0 ? Bone.ShinL : Bone.ShinR, skate, ankle, knee, raised, own: own);
                _m.Turn(skate, raised);
            }
            // The heel comes up and goes down again; it isn't up one moment and down the next.
            if (!_goalie)
            {
                _heel[k] = _dt > 0.1f ? up : Mathf.SmoothDamp(_heel[k], up, ref _heeling[k], Mathf.Lerp(0.05f, 0.008f, 4 * _shot), Mathf.Lerp(260, 2000, 4 * _shot), _dt);
                if (Mathf.Abs(_heel[k] - up) > 0.1f)
                {
                    var raised = foot * Quaternion.Euler(_heel[k], 0, 0);
                    ankle = toe + raised * new Vector3(0, SkateHeight, -0.12f);
                    _m.Reach(k == 0 ? Bone.ThighL : Bone.ThighR, k == 0 ? Bone.ShinL : Bone.ShinR, skate, ankle, knee, raised, own: own);
                    _m.Turn(skate, raised);
                }
            }
            // A leg that can't get across under him that far ends up short of there, and that mustn't put his skate through the ice.
            for (var pass = 0; pass < 2; pass++)
            {
                var sole = _m.At(skate);
                var turned = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(skate);
                var under = Mathf.Min((sole + turned * new Vector3(0, -SkateHeight, 0.17f)).y, (sole + turned * new Vector3(0, -SkateHeight, -0.11f)).y);
                if (under > -0.008f) return;
                ankle.y += Mathf.Min(0.10f, -1.3f * under);
                _m.Reach(k == 0 ? Bone.ThighL : Bone.ThighR, k == 0 ? Bone.ShinL : Bone.ShinR, skate, ankle, knee, turned);
                _m.Turn(skate, turned);
            }
        }

        /// <summary>The stick goes to the core's blade; both hands go to the stick.</summary>
        private void Hands(in MotionInput i)
        {
            var top = _hand > 0; // shoots left: right hand on top
            var (topArm, topFore, topHand) = top ? (Bone.UpperArmR, Bone.ForearmR, Bone.HandR) : (Bone.UpperArmL, Bone.ForearmL, Bone.HandL);
            var (lowArm, lowFore, lowHand) = top ? (Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
            var topSide = top ? 1f : -1f;
            foreach (var arm in _arms) arm.KeepOutOf(i.Men, i.MenCount);
            var blade = i.Blade + new Vector3(-_hand * _upper.Blade.x, _upper.Blade.y, _upper.Blade.z);
            var hip = _m.At(Bone.Hips);
            // Waiting for it, the stick is in nearer than the core has it, where both arms are easy; it's out there by the time the puck is.
            var inside = new Vector3(blade.x * 0.65f, 0, blade.z * 0.95f);
            // Never so near his feet that the stick stands on end, though: his low arm would have to come over the top of it.
            inside *= Mathf.Max(1, Mathf.Min(WaitLeast, new Vector2(blade.x, blade.z).magnitude) / Mathf.Max(0.1f, inside.magnitude));
            blade = Vector3.Lerp(blade, new Vector3(inside.x, blade.y, inside.z), _wait * (1 - _shot));
            _aside = Vector3.Lerp(_aside, i.MenCount > 0 && _held is Vector3 knob ? Around(knob, blade, i) : Vector3.zero, 1 - Mathf.Exp(-70 * i.Dt));
            blade += _aside * (1 - _shot);
            blade = Vector3.Lerp(blade, new Vector3(-_hand * _pose.Blade.x, _pose.Blade.y, _pose.Blade.z), _pose.Free * _shot);
            blade.y = Mathf.Max(0, blade.y);
            // Handling it, the blade goes behind the puck to push it one way, then hops over it to bring it back.
            var moved = i.Dt > 1e-4f ? (i.Blade.x - _bladeWas) / i.Dt : 0;
            _bladeWas = i.Blade.x;
            var handling = i.Carrying && i.Action == ActionKind.None ? 1f : 0;
            if (Mathf.Abs(moved) > 0.12f && Mathf.Abs(moved) < 12) _side = Mathf.MoveTowards(_side, Mathf.Sign(moved), 9 * i.Dt);
            _hop = Ease(_hop, handling, 10, i.Dt);
            // A toe drag: his wrists roll over, so the toe of the blade comes round the far side of the puck and pulls it in.
            _toe = Mathf.MoveTowards(_toe, i.Toe ? 1 : 0, 8 * i.Dt);
            var toed = Mathf.SmoothStep(0, 1, _toe) * (1 - _shot);
            _roll = ToeRoll * toed;
            _tucked = Mathf.MoveTowards(_tucked, i.Toe ? 1 : 0, (i.Toe ? 8 : 2.5f) * i.Dt); // his elbow stays in until that hand is down again
            blade += new Vector3(-0.055f * _side, 0.055f * (1 - _side * _side), 0) * (_hop * (1 - _shot) * (1 - toed));
            var chest = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(Bone.Chest);
            // His shoulders go with his hands.
            if (_held is Vector3 reaching) TopArm.Follow(reaching, chest, i.Dt);
            if (_lowAt is Vector3 other_ && _free < 0.5f) LowArm.Follow(other_, chest, i.Dt);
            var shoulder = _m.At(topArm);
            var trunk = _m.At(Bone.Chest);
            // With the blade in at his feet or behind him there's no holding it in both hands: the low one comes off.
            var atHisFeet = i.Blade.z < 0.22f && Mathf.Abs(i.Blade.x) < 0.75f || i.Blade.z < -0.15f;
            if (atHisFeet && _awkward < 1 && i.Action == ActionKind.None) (_awkward, _easyAgain) = (_awkward + i.Dt / 0.05f, 0);
            if (_shot > 0.05f || i.Down) _awkward = 0;
            else if (_awkward >= 1)
            {
                // Out in front of him again, and staying there: back it goes.
                _easyAgain = i.Blade.z > 0.35f && new Vector2(i.Blade.x, i.Blade.z).magnitude > 0.7f || i.Action != ActionKind.None ? _easyAgain + i.Dt : 0;
                if (_easyAgain > 0.15f) _awkward = 0;
            }
            _free = Mathf.MoveTowards(_free, i.Down ? 0 : i.Joy > 0 || i.Stumbling || i.Catch != null || _awkward >= 1 ? 1 : i.HandOff, (i.Catch != null ? 10 : 7) * i.Dt);
            var easyGoing = Mathf.SmoothStep(0, 1, _free);

            // Both hands on it and no puck about, the stick goes across a little with his shoulders as he strides.
            blade.x += 0.08f * Wave(Pushed + ArmsLate) * _beat * _loosely * _wait * (1 - easyGoing) * (1 - _shot);
            // Skating hard with nothing to do with it, the stick swings with the arm that has it, the blade just off the ice.
            var stroke = Swing(topSide) * _beat * _loosely;
            var loose = easyGoing * (1 - _shot) * (i.Carrying || i.Action != ActionKind.None || i.Reaching ? 0 : 1);
            _pump = Ease(_pump, loose * Mathf.Lerp(0.25f, 1, _sprint) * _stride, 8, i.Dt);
            // Nothing to do with it, he carries the stick on the side of the hand that has it, the blade out in front.
            _idle = Ease(_idle, loose, 6, i.Dt);
            blade = Vector3.Lerp(blade, new Vector3(topSide * 0.12f, blade.y, 1.28f), _idle * 0.8f * (1 - _shot));
            blade += new Vector3(topSide * 0.10f * stroke, 0.05f + 0.05f * stroke, 0.18f * stroke) * (_pump * (1 - _shot));

            // Where his top hand likes to be. Both hands on it: off his belt on that side, elbow bent and clear of his
            // body. One hand: out beside that hip.
            var both = new Vector3(topSide * (Mathf.Lerp(0.18f, 0.14f, _handle) + 0.10f * _wait), hip.y + Mathf.Lerp(0.10f, 0.15f, _handle), hip.z + 0.38f);
            // His hands go across with the puck, the top one too.
            both.x += 0.28f * Mathf.Clamp(i.Blade.x + _hand * 0.40f, -0.6f, 0.6f) * _handle;
            // With the puck on his backhand it goes back beside that hip, elbow behind him, not up.
            _behind = Ease(_behind, Smooth(0.05f, 0.60f, _hand * i.Blade.x) * _play, 20, i.Dt);
            both = Vector3.Lerp(both, new Vector3(topSide * 0.40f, hip.y + 0.12f, i.Blade.z - 0.98f), _behind);
            var one = new Vector3(topSide * 0.35f, hip.y - 0.09f, hip.z + 0.11f + 0.22f * stroke * _pump);
            // Leaning into a turn, he's a foot or so to the inside of his skates, and his hands are where he is.
            var aside = _goalie ? 0 : Mathf.Sign(trunk.x) * Mathf.Max(0, Mathf.Abs(trunk.x) - 0.08f) * Smooth(8, 20, _lean);
            (both.x, one.x) = (both.x + aside, one.x + aside);
            var easy = Vector3.Lerp(both, one, easyGoing);
            // A stick in the air is lifted by both hands: they come up with the blade.
            easy += new Vector3(0, 0.38f * _upper.Blade.y, 0.24f * Mathf.Clamp01(_upper.Blade.y));
            // Rolling them over, his top hand comes up and out in front of him, that elbow up over it: a forearm alone doesn't turn that far, the shoulder does the rest.
            easy = Vector3.Lerp(easy, new Vector3(topSide * 0.40f, hip.y + 0.20f, hip.z + 0.40f), toed);
            // Shooting, his top hand goes out away from his body, against the low one: that bends the shaft.
            easy = Vector3.Lerp(easy, new Vector3(-_hand * _pose.Hand.x, _pose.Hand.y, _pose.Hand.z), _shot);

            // Between two moments of a shot the blade goes round his hand; it doesn't cut the corner.
            if (_shot > 0 && _pose.Free > 0 && _pose.Free < 1)
            {
                var far = Mathf.Lerp((i.Blade - easy).magnitude, StickLength - Knob, _pose.Free);
                var to = (blade - easy).normalized * far;
                if (easy.y + to.y < 0) to = Vector3.ProjectOnPlane(to, Vector3.up).normalized * Mathf.Sqrt(Mathf.Max(0.01f, Sq(far) - easy.y * easy.y)) - Vector3.up * easy.y;
                blade = Vector3.Lerp(blade, easy + to, _shot);
            }

            if (_lift > 0)
            {
                // Stick in the air: that arm goes up, and the stick swings up round the hand from the ice in front of him.
                var raised = shoulder + new Vector3(topSide * LiftAt.x, LiftAt.y, LiftAt.z);
                var way = Vector3.Slerp((blade - easy).normalized, new Vector3(topSide * LiftWay.x, LiftWay.y, LiftWay.z).normalized, _lift);
                var far = Mathf.Lerp((blade - easy).magnitude, StickLength - Knob, Mathf.Min(1, 3 * _lift));
                easy = Vector3.Lerp(easy, raised, _lift) + new Vector3(topSide, 0, 0.5f) * (0.16f * Mathf.Sin(_lift * Mathf.PI));
                blade = easy + way * far;
                blade.y = Mathf.Max(0, blade.y);
            }

            var flat = blade - easy;
            flat.y = 0;
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
            // Up off the ice the blade goes the way the stick is turned in his hands.
            var aim = (blade - easy).normalized;
            var rising = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-50, -5, Mathf.Asin(Mathf.Clamp(aim.y, -1, 1)) * Mathf.Rad2Deg)) * _shot;
            // Taken back, the face of the blade opens; once the puck's away it closes over it.
            var swung = _shotAt < 0 ? (Shots.Swung(_shotKind) ? SwingOpen : 0) * rising : -FinishClosed * rising * (_shotKind == ActionKind.Backhand ? -0.5f : 1) * Mathf.InverseLerp(0, 0.12f, _shotAt);
            _open = Mathf.MoveTowards(_open, swung, 600 * i.Dt);
            // Handling it, the blade cups the puck, leaning over it whichever way it's going.
            _cup = Ease(_cup, handling * -_side * _hand * CupRoll * (1 - toed), 14, i.Dt);
            var turnedBy = _open + _cup;
            if (rising > 0) flat = Vector3.Slerp(flat, (Quaternion.AngleAxis(turnedBy * _hand, aim) * TopEdge(aim) + aim).normalized, rising).normalized;
            var heel = blade - flat * 0.13f + Vector3.up * 0.045f;
            if (toed > 0)
            {
                // Turned about the shaft like that the blade stands on its toe, heel in the air: the toe goes just past the puck.
                var up = ((_held ?? easy) - blade).normalized;
                var turned = Quaternion.AngleAxis(_roll * _hand, up) * PlayerModel.ToeOnIce(-up);
                var along = (turned - up).normalized;
                heel = Vector3.Lerp(heel, blade + flat * 0.05f - along * 0.20f + Vector3.up * 0.03f, toed);
            }
            // The knob is always in his palm, so wherever the blade is his hand is a stick's length from it. Of the places
            // that leaves, he takes the one nearest to where he likes it, at belt height before anything else.
            const float whole = StickLength - Knob;
            // In a shot his hand is where the pose has it, comfortable or not; but where the puck leaves his other hand short of the stick, he gives.
            var posed = heel + (easy - heel).normalized * whole;
            var asPosed = 0f;
            if (_shot > 0.2f)
            {
                var low = _m.At(lowArm);
                var shaft = (heel - posed).normalized;
                var short_ = (posed + shaft * Within(low, posed, shaft, _pose.Spread, 0.60f) - low).magnitude - 0.63f;
                asPosed = Mathf.InverseLerp(0.2f, 0.9f, _shot) * (1 - Mathf.Clamp01(short_ / 0.08f));
            }
            asPosed = Mathf.Max(asPosed, Mathf.Clamp01(3 * _lift));
            var grip = asPosed > 0.999f ? posed : HoldIt(heel, easy, whole, shoulder, trunk, chest, _m.At(lowArm), 1 - easyGoing);
            if (asPosed > 0) grip = heel + (Vector3.Lerp(grip, posed, asPosed) - heel).normalized * whole;
            if (_apart < 0) (_grip, _gripping) = (grip, Vector3.zero);
            else
            {
                // It gathers speed and loses it, like any hand; shooting, it's thrown.
                var thrown = _goalie || i.Cocked ? 1 : Mathf.Clamp01(5 * _shot);
                var quick = Vector3.MoveTowards(Vector3.Lerp(_grip, grip, 1 - Mathf.Exp(-Mathf.Lerp(30, 95, _shot) * i.Dt)), grip, 0.5f * i.Dt);
                _grip = thrown >= 1 ? quick : Vector3.Lerp(Vector3.SmoothDamp(_grip, grip, ref _gripping, 0.035f, 100, Mathf.Max(1e-5f, i.Dt)), quick, thrown);
                if (thrown >= 1) _gripping = Vector3.zero;
            }
            _grip = shoulder + Vector3.ClampMagnitude(_grip - shoulder, ArmReach);
            // Bent low over a blade at his feet, a stick's length would have that hand up over his shoulder, where no arm holds one: the hand
            // stays at his chest and the blade goes out along the ice instead.
            var tooHigh = _grip.y - (shoulder.y - 0.12f + 0.9f * Mathf.Max(_shot, _lift));
            if (tooHigh > 0)
            {
                _grip.y -= tooHigh;
                // (In front of him, not back under his arm.)
                _grip.z = Mathf.Max(_grip.z, Mathf.Lerp(_grip.z, shoulder.z - 0.04f, tooHigh / 0.08f));
                var away = heel - _grip;
                away.y = 0;
                away = away.magnitude > 0.05f ? away.normalized : flat;
                heel = new Vector3(_grip.x, heel.y, _grip.z) + away * Mathf.Sqrt(Mathf.Max(0.01f, Sq(whole) - Sq(_grip.y - heel.y)));
            }
            var line = (_grip - heel).normalized;
            // Only with the blade right in at his feet, or further out than he can reach, does he give any of that up.
            var hold = Mathf.Clamp((_grip - heel).magnitude, StickLength - 0.16f, whole);
            // The hand is where the arm can hold it; if that leaves the blade short, the stick goes with the hand.
            heel = _grip - line * hold;
            if (heel.y < 0.045f) heel.y = 0.045f;
            line = (_grip - heel).normalized;
            hold = Mathf.Min((_grip - heel).magnitude, StickLength - 0.03f);
            // A jab is quick, but a hand is only so quick: the stick comes a frame or two behind the core's.
            if (_held is Vector3 held)
            {
                // With no puck near and nothing on, there's no hurry about it at all.
                var urgent = i.Joy > 0 || i.Carrying || i.Reaching || i.Taking || i.Action != ActionKind.None || new Vector2(i.Watch.x - i.Blade.x, i.Watch.z - i.Blade.z).magnitude < 2.2f;
                _quick = Ease(_quick, urgent ? 1 : 0, urgent ? 25 : 4, i.Dt);
                var late = Vector3.ClampMagnitude(_grip - held, Mathf.Lerp(LazySpeed, HandSpeed, _quick) * (1 + 0.20f * _shot) * Mathf.Max(i.Dt, 1 / 240f)) + held - _grip;
                (_grip, heel) = (_grip + late, heel + late);
            }
            _held = _grip;
            // The narrow edge his thumbs lie along is the top one, wherever the stick goes: it only rolls as far as his wrists take it.
            var topEdge = TopEdge(-line);
            var toeAt = Quaternion.AngleAxis(_roll * _hand, line) * Quaternion.AngleAxis(turnedBy * _hand, -line) * topEdge;
            // Held up in the air it's turned however his hand comes easiest.
            if (_lift > 0) toeAt = Quaternion.AngleAxis(LiftRoll * _hand * _lift, line) * toeAt;
            _m.LayStick(heel + line * StickLength, heel, _hand, toeAt);
            var bow = Vector3.ProjectOnPlane(Vector3.forward, line).normalized * (0.72f * _pose.Bow * _shot * (1 - _pose.Free));
            _m.Bow(bow);
            BladeAt = Vector3.Lerp(heel + flat * 0.13f - Vector3.up * 0.045f, heel + (toeAt - line).normalized * 0.20f - flat * 0.05f - Vector3.up * 0.03f, toed);

            // Taking it back, that elbow stays down and out: it never comes up over the shaft.
            _down = Mathf.MoveTowards(_down, Shots.Swung(_shotKind) && _shotAt < 0 ? Mathf.SmoothStep(0, 1, 2 * _shot) : 0, 12 * i.Dt);
            // The top hand has the stick fast, palm on the outside of the shaft and thumb down its narrow top edge: however the
            // stick turns, that hand turned it.
            var round = Quaternion.AngleAxis(GripRoll * _hand, -line) * -toeAt;
            // The low hand is a loose ring round the shaft that steers it. It doesn't turn with the stick: the stick turns inside
            // it, and the hand stays as that arm likes it, palm in from its own side.
            var loosely = Quaternion.AngleAxis(LowRoll * _hand, -line) * -topEdge;
            var hanging = Hanging(topSide, chest);
            hanging.Elbow = Vector3.Lerp(hanging.Elbow, new Vector3(topSide * 0.9f, -0.55f, -0.25f), Mathf.SmoothStep(0, 1, _tucked));
            (hanging.Round, hanging.Give) = (round, Mathf.Lerp(TopGive, ToeGive, toed));
            hanging.Whip = !Shots.Swung(_shotKind) ? 0 : _shot * Mathf.InverseLerp(0.20f, 0.06f, Mathf.Abs(_shotAt));
            var calm = _shot < 0.05f && i.Action == ActionKind.None;
            (hanging.Calm, hanging.Easy) = (calm, calm && _tucked < 0.01f && !i.Cocked && i.Drawback <= 0);
            Swung(ref hanging, _pose.TopElbow * _shot, topSide, heel + line * hold - _m.At(topArm));
            var gap = TopArm.Hold(heel + line * hold, -line, chest, hanging, i.Dt);
            var other = _m.At(lowArm);
            // The low hand is nearly halfway down the shaft, that elbow a little bent.
            // Standing up straight, just skating along with it, his hands are nearer together.
            var down = Mathf.Lerp(Mathf.Min(Mathf.Lerp(0.42f, 0.57f, 2 * _set) + 0.7f * _upper.Slide, 0.72f), _pose.Spread, _shot);
            // Where that's a stretch he takes it wherever is nearest to that shoulder: up the shaft or down it.
            var stretch = Mathf.Lerp(Mathf.Lerp(0.60f, _shotKind == ActionKind.Backhand || _down > 0.5f ? 0.62f : 0.575f, _shot), ArmReach, Mathf.Max(0, i.Reaching ? 1 : 0));
            down = Within(other, heel + line * hold, -line, down, stretch);
            // (With that hand off it, nothing slides: it comes back to wherever on the shaft it's wanted.)
            _apart = _apart < 0 ? down : Mathf.MoveTowards(_apart, down, Mathf.Lerp(down < _apart ? 3.5f : 2f, 12, _free * 2) * i.Dt);
            HandGap = gap;
            var low_ = heel + line * (hold - _apart) + bow * PlayerModel.BowAt((StickLength - hold + _apart) / StickLength);
            _lowAt = low_;
            if (_free < 0.999f)
            {
                var easyLow = Hanging(-topSide, chest);
                // Across him to his backhand it hangs under the stick too.
                var across = Mathf.Max(_behind, _shotKind == ActionKind.Backhand ? _shot : 0);
                easyLow.Elbow = Vector3.Slerp(easyLow.Elbow.normalized, new Vector3(-topSide * 0.35f, -0.88f, 0.22f).normalized, across);
                easyLow.Firm = Mathf.Max(4 * _down, 2 * across);
                (easyLow.Round, easyLow.Give) = (loosely, LowGive);
                (easyLow.Calm, easyLow.Easy) = (calm, calm && _tucked < 0.01f && !i.Cocked && i.Drawback <= 0);
                Swung(ref easyLow, _pose.LowElbow * _shot, -topSide, low_ - other);
                var low = LowArm.Hold(low_, -line, chest, easyLow, i.Dt);
                // How far that arm gets depends on the angle he has hold of it at: if it comes up short, the hand slides up the shaft.
                if (low > 0.012f)
                {
                    var near = Mathf.Clamp(Vector3.Dot(other - (heel + line * hold), -line), 0.26f, 0.70f);
                    _apart = Mathf.MoveTowards(_apart, near, Mathf.Clamp(low, 1.5f * i.Dt, 6 * i.Dt));
                }
                HandGap = Mathf.Max(gap, low);
                // An arm only comes so far across a chest: past that his shoulders turn to bring it there.
                var past = _m.Asked[(int)lowArm];
                _brought = past > 0.5f ? Mathf.Clamp(_brought + topSide * past * 14 * i.Dt, -24, 24) : Mathf.MoveTowards(_brought, 0, 40 * i.Dt);
                if (_awkward < 1) (_awkward, _easyAgain) = (low > 0.03f && _shot < 0.05f ? _awkward + i.Dt / 0.08f : Mathf.Max(0, _awkward - i.Dt / 0.08f), 0);
            }
            else LowArm.Forget();
            if (_free > 0.001f)
            {
                if (_free < 0.999f) HandGap = gap; // on its way off or back
                FreeArm(i, lowArm, lowFore, lowHand, -topSide, chest, low_);
            }
            else _looseAt = _m.At(lowHand);
        }

        /// <summary>
        /// The arm that's off the stick: it swings with his stride, rides out to the side for balance when he glides or
        /// jabs, and goes out against a man he's holding off. Coming off the stick or back to it, it goes round, not through.
        /// </summary>
        private void FreeArm(in MotionInput i, Bone arm, Bone fore, Bone hand, float side, Quaternion chest, Vector3 onStick)
        {
            var shoulder = _m.At(arm);
            var turn = Quaternion.Slerp(Quaternion.identity, chest, 0.55f);
            // Opposite his legs: the arm goes forward as the leg on its own side pushes back.
            var swing = Swing(side) * _beat * _quiet * _loosely * (1 + 0.12f * Wander(_from2));
            var stretched = i.Action == ActionKind.PokeCheck ? 1 : 0;
            // Easy, it hangs by his side; skating hard it pumps, bent, from behind his hip to in front of his chest.
            var hard = Mathf.Lerp(0.40f, 1, Mathf.Max(_sprint, _dash));
            // It goes round, not to and fro: low on its way forward, a little higher and wider coming back.
            var round = Wave(Pushed + ArmsLate + 0.25f + (side < 0 ? 0 : 0.5f)) * _beat * _quiet * hard;
            // At speed it's thrown out sideways behind him as the other leg pushes, up toward his shoulder.
            var flung = Mathf.SmoothStep(0, 1, -swing / Mathf.Max(0.2f, _loosely)) * _sprint * (1 - _dash);
            var easy = turn * new Vector3(side * (0.14f + 0.13f * flung + 0.10f * _back + 0.17f * stretched - 0.13f * hard * swing + 0.03f * round), -0.53f + 0.05f * _beat * hard + (0.13f * swing + 0.07f) * hard * swing + 0.03f * round + 0.16f * flung + 0.08f * _back + 0.29f * stretched, 0.06f + (0.27f + 0.06f * swing) * swing * hard + 0.12f * flung + 0.10f * _back - 0.09f * stretched);
            _fend = Ease(_fend, i.Fend != null || i.Catch != null ? 1 : 0, i.Catch != null ? 13 : 9, i.Dt);
            if (i.Catch is Vector3 puck)
            {
                var up = puck - shoulder;
                if (up.x * side < -0.15f) up.x = side * -0.15f; // across himself, an arm only goes so far
                if (up.z < 0) up.z = 0;
                _against = Vector3.ClampMagnitude(up, 0.58f);
            }
            else if (i.Fend is Vector3 man)
            {
                var to = man - shoulder;
                to.y = 0;
                // Only as far round as an arm goes: ahead of him or out to its own side.
                if (to.x * side < 0.05f) to.x = side * 0.05f;
                if (to.z < -0.35f * Mathf.Abs(to.x)) to.z = -0.35f * Mathf.Abs(to.x);
                _against = to.normalized * Mathf.Min(0.50f, Mathf.Max(0.30f, to.magnitude - 0.25f)) + Vector3.down * 0.16f;
            }
            var at = shoulder + Vector3.Lerp(easy, _against, _fend);
            for (var n = 0; n < i.MenCount; n++)
            {
                // The hand rests on him, not in him.
                var post = i.Men![n];
                if (post.Shin) continue;
                var off = at - post.Nearest(at);
                if (off.sqrMagnitude > 1e-6f && off.magnitude < post.Radius + 0.06f) at += off.normalized * (post.Radius + 0.06f - off.magnitude);
            }
            _loose = _loose == Vector3.zero ? at : Vector3.Lerp(_loose, at, 1 - Mathf.Exp(-16 * i.Dt));
            var free = Mathf.SmoothStep(0, 1, _free);
            // (From behind him that's a longer way, wide of his ribs.)
            var wide = Mathf.InverseLerp(0.15f, -0.15f, _loose.z - _m.At(Bone.Hips).z);
            var wrist = _free < 0.999f ? Vector3.Lerp(_m.At(hand), _loose, free) + new Vector3(side * (0.10f + 0.16f * wide), 0, 0.06f + 0.06f * wide) * Mathf.Sin(free * Mathf.PI) : _loose;
            // Letting go of the stick or taking it again, a hand goes there; it isn't just there.
            if (_shot < 0.05f && _looseAt is Vector3 had) wrist = Vector3.MoveTowards(had, wrist, 8.5f * Mathf.Max(i.Dt, 1 / 240f));
            var gripped = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(hand);
            _looseAt = _m.Reach(arm, fore, hand, wrist, new Vector3(side * 0.55f, -0.75f, -0.75f));
            // A closed glove in line with the forearm, the palm turned in; flat out against a man.
            var along = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(fore);
            _m.Turn(hand, Quaternion.Slerp(gripped, along * Quaternion.AngleAxis(-35 * _fend, Vector3.right), free));
        }

        // ------------------------------------------------------------------ knocked about

        private readonly Ragdoll _doll = new Ragdoll();
        /// <summary>How much of his pose is the ragdoll's.</summary>
        private float _limp;
        /// <summary>How far a knock has him off his balance, and how fast that's changing.</summary>
        private Vector3 _sway, _swaying;
        private int _knocked = int.MaxValue;
        private static readonly Bone[] Bones = (Bone[])System.Enum.GetValues(typeof(Bone));
        private readonly Vector3[] _posed = new Vector3[Bones.Length];
        /// <summary>Seconds he takes to gather himself and get up, at the end of the time he's down.</summary>
        private const float Rising = 0.85f;

        public Ragdoll Doll => _doll;
        public float Limp => _limp;
        public Vector3 Sway => _sway;
        /// <summary>How far a knock has turned his shoulders, degrees, and how fast.</summary>
        private float _twist, _twisting, _wrung;
        private Vector3 _shoved;

        /// <summary>A knock since the last frame: off his feet the ragdoll takes him, on them he sways with it.</summary>
        private void Knocked(in MotionInput i, float dt)
        {
            var fresh = i.Knock.Kind != KnockKind.None && i.Knock.Ticks < _knocked && i.Knock.Ticks < 20;
            _knocked = i.Knock.Kind == KnockKind.None ? int.MaxValue : i.Knock.Ticks;
            if (fresh && i.Down)
            {
                _doll.Launch(_m, BladeAt + Vector3.up * 0.045f, _hand > 0 ? 1 : 0, i.Velocity, i.KnockPush, (float)i.Knock.Lift, (float)i.Knock.Spin, i.Knock.Kind == KnockKind.Fall ? 0.7f : 0.08f);
                _limp = 1;
            }
            else if (fresh)
            {
                // A shoulder takes it: he's moved off his line, turned a little, and his head comes after.
                _shoved = Vector3.ClampMagnitude(i.KnockPush, 7) * (i.Knock.Kind == KnockKind.Bump ? 0.56f : 0.46f);
                _wrung = Mathf.Clamp(i.KnockPush.x * 60 + (float)i.Knock.Spin * 22, -240, 240) * (1 - _shot);
            }
            // He pulls himself back over his skates.
            for (var left = Mathf.Min(dt, 0.1f); left > 0; left -= 1 / 120f)
            {
                var h = Mathf.Min(left, 1 / 120f);
                // Pads and muscle take it over a twentieth of a second; nothing about a body starts at once.
                var give = 1 - Mathf.Exp(-24 * h);
                _swaying += _shoved * give;
                _twisting += _wrung * give;
                _shoved *= 1 - give;
                _wrung *= 1 - give;
                _swaying += (-_sway * 62 - _swaying * 9.5f) * h;
                _sway += _swaying * h;
                _twisting += (-_twist * 95 - _twisting * 11) * h;
                _twist += _twisting * h;
            }
            if (!i.Down) _limp = Mathf.MoveTowards(_limp, 0, dt / 0.15f);
            else if (_doll.Live) _limp = Mathf.Min(_limp, Mathf.SmoothStep(0, 1, (i.DownLeft - 0.25f) / (Rising - 0.25f)));
            if (_limp <= 0.001f) _doll.Drop();
        }

        /// <summary>Put his body where the ragdoll is, as far as it still has him; the rest is the pose he's getting up into.</summary>
        private void Flop(in MotionInput i, float dt)
        {
            if (!_doll.Live)
            {
                // Up again: what's left of the way to where he's standing.
                if (_laid) _laid = Ease(_hand > 0 ? Bone.HandR : Bone.HandL, i, dt);
                return;
            }
            _m.Bow(Vector3.zero);
            _doll.Step(i.Velocity, i.Wall, i.WallOff, dt);
            var top = _hand > 0 ? 1 : 0;
            var hand = top == 1 ? Bone.HandR : Bone.HandL;
            var home = Quaternion.Inverse(_m.Root.rotation);
            // Joint by joint, each within its own range: turned in the room, a body half way between two poses is in neither.
            for (var b = 0; b < Bones.Length; b++) _posed[b] = _m.Swung(Bones[b]);
            var hips = _m.At(Bone.Hips);
            var (stickAt, stickTurn) = InHand(hand);

            _doll.Pose(_m);
            for (var k = 0; k < 2; k++)
            {
                var (arm, fore, end) = k == 0 ? (Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
                if (k == top)
                {
                    var line = (_doll.HandAt(k) - _doll.HeelAt).normalized;
                    _m.LayStick(_doll.HeelAt + line * StickLength, _doll.HeelAt, _hand);
                    var limp = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(Bone.Chest);
                    _arms[k].Hold(_doll.HandAt(k), -line, limp, Hanging(k == 0 ? -1 : 1, limp), dt);
                    continue;
                }
                _m.Reach(arm, fore, end, _doll.HandAt(k), _doll.ElbowOut(k));
                _m.Turn(end, home * _m.Facing(fore));
            }
            _m.Stick.position += _m.Root.TransformVector(_doll.Surface(_m, i.Wall, i.WallOff));
            _doll.Settle(_m, dt);
            if (_limp < 0.999f)
            {
                var (lyingAt, lyingTurn) = InHand(hand);
                var at = Vector3.Lerp(hips, _m.At(Bone.Hips), _limp);
                for (var b = 0; b < Bones.Length; b++) _posed[b] = Vector3.Lerp(Near(_posed[b], _m.Swung(Bones[b])), _m.Swung(Bones[b]), _limp);
                for (var b = 0; b < Bones.Length; b++) _m.Swing(Bones[b], _posed[b]);
                _m.MoveHips(at);
                _m.Stick.rotation = _m[hand].rotation * Quaternion.Slerp(stickTurn, lyingTurn, _limp);
                _m.Stick.position = _m[hand].TransformPoint(Vector3.Lerp(stickAt, lyingAt, _limp));
            }
            Ease(hand, i, dt);
            HandGap = 0;
        }

        /// <summary>The same turn, said the way round that's nearer to <paramref name="to"/>: 170 degrees one way is 190 the other.</summary>
        private static Vector3 Near(Vector3 v, Vector3 to)
        {
            var much = v.magnitude;
            if (much < 1) return v;
            var other = v * ((much - 360) / much);
            return (other - to).sqrMagnitude < (v - to).sqrMagnitude ? other : v;
        }

        /// <summary>How fast any part of a limp body turns, at most, degrees a second.</summary>
        private const float FlopSpeed = 500;
        private bool _laid;
        private readonly Vector3[] _lying = new Vector3[Bones.Length];

        /// <summary>
        /// The weights he's laid on can cross each other in a tick, and which way his chest or an elbow faces goes over with them. The body
        /// drawn follows, but no faster than a body turns. True while it's behind.
        /// </summary>
        private bool Ease(Bone hand, in MotionInput i, float dt)
        {
            var (at, turn) = InHand(hand);
            var late = false;
            for (var b = 0; b < Bones.Length; b++)
            {
                var want = _m.Swung(Bones[b]);
                var now = _laid ? Vector3.MoveTowards(_lying[b], Near(want, _lying[b]), FlopSpeed * dt) : want;
                late |= (now - Near(want, now)).sqrMagnitude > 0.01f;
                _lying[b] = now;
            }
            _laid = true;
            if (!late) return false;
            for (var b = 0; b < Bones.Length; b++)
            {
                _m.Swing(Bones[b], _lying[b]);
                _lying[b] = Near(_m.Swung(Bones[b]), _lying[b]);
            }
            _m.Stick.rotation = _m[hand].rotation * turn;
            _m.Stick.position = _m[hand].TransformPoint(at);
            _m.Stick.position += _m.Root.TransformVector(_doll.Surface(_m, i.Wall, i.WallOff));
            return true;
        }

        private (Vector3 At, Quaternion Turn) InHand(Bone hand) =>
            (_m[hand].InverseTransformPoint(_m.Stick.position), Quaternion.Inverse(_m[hand].rotation) * _m.Stick.rotation);

        private float _bladeWas;
        private Vector3 _against = Vector3.forward * 0.4f;
        /// <summary>Where his top hand was, and how fast it can go (m/s, past his body).</summary>
        private Vector3? _held;
        private const float HandSpeed = 9.5f, LazySpeed = 3.2f;
        private Vector3 _gripping;
        private float _quick;

        /// <summary>The place a stick's length from the heel where his top hand is most comfortable: a coarse look round, then a fine one.</summary>
        private Vector3 HoldIt(Vector3 heel, Vector3 easy, float whole, Vector3 shoulder, Vector3 trunk, Quaternion chest, Vector3 other, float both)
        {
            // A place for that hand, by which way it is from the blade and how high; and what it costs him to have it there.
            (Vector3, float) Try(float at, float y)
            {
                var rise = y - heel.y;
                if (Mathf.Abs(rise) > whole - 0.02f) return (easy, float.MaxValue);
                var level = Mathf.Sqrt(whole * whole - rise * rise);
                var p = new Vector3(heel.x + level * Mathf.Sin(at), y, heel.z + level * Mathf.Cos(at));
                var arm = (p - shoulder).magnitude;
                // Out to the side costs him little; up in front of his chest, or across himself, a lot.
                var off = (p.x - easy.x) * Mathf.Sign(shoulder.x);
                var cost = (p.y > easy.y ? 2.6f + 6 * _shot : 2.2f) * Sq(p.y - easy.y) + (off > 0 ? 1.0f : 3.0f) * Sq(off) + 1.8f * Sq(p.z - easy.z)
                    + 60 * Sq(Mathf.Max(0, arm - ArmReach)) + 14 * Sq(Mathf.Max(0, 0.42f - arm)) + 25 * Sq(Inside(p, trunk, chest));
                // The other hand has to get to the shaft as well, a forearm's length down from this one.
                cost += 40 * both * Sq(Mathf.Max(0, (Vector3.Lerp(p, heel, Mathf.Lerp(0.34f, 0.42f, _handle) / whole) - other).magnitude - ArmReach + 0.06f));
                if (_held is Vector3 was) cost += 0.12f * (p - was).sqrMagnitude;
                return (p, cost);
            }
            float bestTurn = Mathf.Atan2(easy.x - heel.x, easy.z - heel.z), bestHigh = easy.y, least = float.MaxValue;
            var best = easy;
            float across = 0, up = 0;
            for (var pass = 0; pass < 2; pass++)
            {
                float turn = bestTurn, high = bestHigh;
                least = float.MaxValue;
                (across, up) = pass == 0 ? (0.14f, 0.07f) : (0.025f, 0.012f);
                for (var h = -5; h <= 5; h++)
                    for (var a = -6; a <= 6; a++)
                    {
                        var (p, cost) = Try(turn + across * a, high + up * h);
                        if (cost < least) (least, bestTurn, bestHigh, best) = (cost, turn + across * a, high + up * h, p);
                    }
            }
            // The best place is somewhere between those tried: as they get dearer either side of it, so his hand glides there and doesn't hop.
            for (var again = 0; again < 2 && least < float.MaxValue && _shot < 0.05f; again++)
            {
                float Low(float before, float after) =>
                    before == float.MaxValue || after == float.MaxValue || before + after - 2 * least < 1e-9f ? 0 : Mathf.Clamp(0.5f * (before - after) / (before + after - 2 * least), -1, 1);
                var turn = bestTurn + across * Low(Try(bestTurn - across, bestHigh).Item2, Try(bestTurn + across, bestHigh).Item2);
                var (p, cost) = Try(turn, bestHigh);
                if (cost < least) (least, bestTurn, best) = (cost, turn, p);
                var high = bestHigh + up * Low(Try(bestTurn, bestHigh - up).Item2, Try(bestTurn, bestHigh + up).Item2);
                (p, cost) = Try(bestTurn, high);
                if (cost < least) (least, bestHigh, best) = (cost, high, p);
            }
            return best;
        }

        private static float Sq(float x) => x * x;

        /// <summary>How far a hand has to come forward to be clear of the trunk, sweater and arm.</summary>
        private static float Inside(Vector3 hand, Vector3 trunk, Quaternion chest)
        {
            var p = Quaternion.Inverse(chest) * (hand - trunk);
            var across = Mathf.Abs(p.x) / 0.34f;
            if (across >= 1 || p.y < -0.60f || p.y > 0.35f) return 0;
            return Mathf.Max(0, 0.29f * Mathf.Sqrt(1 - across * across) - p.z);
        }

        /// <summary>Shoulder to the middle of the palm, not quite straight.</summary>
        private const float ArmReach = 0.625f;
        /// <summary>Where his low hand has hold of the shaft.</summary>
        private Vector3? _lowAt;

        /// <summary>How much of a big swing he's in: his hands stay how they were on the stick, palms over the shaft.</summary>
        private float _down;
        /// <summary>How far out to the side the puck was when he went to shoot it.</summary>
        private float _wide;
        /// <summary>How far his top hand has gone back beside his hip, the puck on his backhand.</summary>
        private float _behind;
        /// <summary>How the shaft sits in his hands: how far they're rolled over its top edge from palms flat on its sides, how little the top hand gives, and how far round from there the low arm may take its own (degrees).</summary>
        private const float SwingOpen = 50, FinishClosed = 8, CupRoll = 24, WaitLeast = 1.05f, GripRoll = 12, LowRoll = 4, TopGive = 3, LowGive = 80;

        /// <summary>How far he rolls the stick over to drag a puck in with the toe, in degrees; how far into it he is; and how far it's rolled now.</summary>
        private const float ToeRoll = 75, ToeGive = 8 - 2;
        private float _toe, _roll, _tucked;
        /// <summary>How far the blade is opened (or closed, less than 0) by a swing, and leant over the puck, degrees round the shaft.</summary>
        private float _open, _cup;

        /// <summary>The way out of the narrow edge of the shaft that is on top, the toe's side: with the blade flat on the ice the toe is up that edge's way.</summary>
        private static Vector3 TopEdge(Vector3 shaft)
        {
            var up = Vector3.ProjectOnPlane(Vector3.up, shaft);
            return up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.forward;
        }

        private static Vector3 RestArm(float side) => new Vector3(side * 0.7071f, -0.7071f, 0);

        /// <summary>The place on the shaft nearest to this far down it (<paramref name="like"/>) that's within reach of a shoulder, or the nearest to the shoulder if none is.</summary>
        private static float Within(Vector3 shoulder, Vector3 top, Vector3 shaft, float like, float reach)
        {
            const float least = 0.26f, most = 0.74f;
            var along = Vector3.Dot(shoulder - top, shaft);
            var off = (shoulder - top - shaft * along).sqrMagnitude;
            var half = Mathf.Sqrt(Mathf.Max(0, reach * reach - off));
            return Mathf.Clamp(Mathf.Clamp(like, along - half, along + half), least, most);
        }

        /// <summary>An arm at its ease: the elbow hangs out from his side and behind.</summary>
        private static Arm.Wish Hanging(float side, Quaternion chest) => new Arm.Wish { Elbow = Quaternion.Slerp(Quaternion.identity, chest, 0.5f) * new Vector3(side * 0.74f, -0.20f, -0.64f) };

        /// <summary>Where a shot's pose has an elbow out from where it would hang: round the line from shoulder to hand, out and up.</summary>
        private static void Swung(ref Arm.Wish wish, float by, float side, Vector3 reach)
        {
            if (Mathf.Abs(by) < 0.5f) return;
            wish.Elbow = Quaternion.AngleAxis(side * by, reach.normalized) * wish.Elbow;
            wish.Firm = Mathf.Max(wish.Firm, 14 * Mathf.Clamp01(Mathf.Abs(by) / 15));
        }

        // ------------------------------------------------------------------ actions

        /// <summary>He's bringing a slap shot down: where in the swing he started from (0 if he has it all to do), and how far along the core was then.</summary>
        private bool _swinging;
        private float _swingFrom, _swingAt;

        /// <summary>
        /// Where he is in a shot (<see cref="Shots"/>). Up to the moment the puck leaves, the core's windup sets the clock; after
        /// it the clock is his own, so the swing goes on through and he holds his finish, whatever the core has him do next.
        /// </summary>
        private void Shoot(in MotionInput i, float dt)
        {
            if (_goalie || i.Official || i.Down || i.Joy > 0)
            {
                _shot = Ease(_shot, 0, 12, dt);
                _shotSpeed = 0;
                if (_shot < 0.004f) _shot = 0;
                return;
            }
            var (kind, at, rate) = (_shotKind, _shotAt, 0f);
            var p = i.Progress;
            if (i.Action != ActionKind.SlapShot && i.Action != ActionKind.SlapPass || p >= 1) _swinging = false;
            var act = i.Action == ActionKind.SlapPass ? ActionKind.SlapShot : i.Action; // to look at, there's nothing between them
            if (Shots.Has(act))
            {
                var spec = ActionSpec.Of(act);
                kind = act;
                var first = kind == ActionKind.OneTimer;
                if (p < 1) at = first ? Mathf.Lerp(-0.02f, Shots.Top, Mathf.Pow(1 - p, 1.8f)) : (p - 1) * spec.Windup / 60f;
                else if (first && p < 2 && !i.Struck) at = Mathf.Lerp(-0.02f, -0.004f, p - 1); // the blade's down and coming: it waits for the puck
                else at = _shotKind != kind || _shotAt < 0 ? 0 : _shotAt + dt;
                rate = p >= 1 ? 30 : kind == ActionKind.SlapShot ? 11 : 18;
                if (kind == ActionKind.SlapShot && p < 1)
                {
                    // Wound up already, he only comes down: from where the stick is, never back up first.
                    if (!_swinging) (_swinging, _swingFrom, _swingAt) = (true, _shot > 0.01f && _shotKind == kind && _shotAt < 0 && p > 0.5f ? Shots.Down(_pose.Blade.y) : 0, p);
                    if (_swingFrom < 0) (at, rate) = (Mathf.Lerp(_swingFrom, 0, Mathf.InverseLerp(_swingAt, 1, p)), 30);
                }
            }
            else if (i.Cocked)
            {
                // Seeing the pass come, he takes it back the way he does for a slap shot, and holds it at the top.
                var begun = _shot > 0.01f && Shots.Swung(_shotKind) && _shotAt < 0;
                (kind, at, rate) = (ActionKind.OneTimer, Mathf.Min(Shots.Top, (begun ? _shotAt : -0.50f) + 1.0f * dt), 14);
            }
            else if (i.Winding && i.Carrying) (kind, at, rate) = (ActionKind.SlapShot, Mathf.Lerp(Shots.Begins, Shots.Held, i.Wound), 16);
            else if (i.Drawback > 0 && i.Carrying) (kind, at, rate) = i.Drawback >= 1 ? (ActionKind.SlapShot, -0.20f, 12) : (ActionKind.WristShot, -0.12f, 10 * i.Drawback);
            else if (_shot > 0)
            {
                // It's gone: he holds his finish, then skates out of it. Or he thought better of it.
                if (at >= 0) at += dt;
                rate = at < 0 ? -6.5f : i.Carrying || i.Action != ActionKind.None ? -11 : at > Shots.Finish(kind) ? -6.5f : 0;
            }
            else return;

            // Going from one shot to another, or into the middle of one, he moves there from where he is.
            var same = Shots.Has(_shotKind) && (_shotKind == kind || (kind == ActionKind.OneTimer && _shotKind == ActionKind.SlapShot) || (kind == ActionKind.SlapShot && _shotKind == ActionKind.OneTimer));
            if (_shot > 0.01f && (!same || Mathf.Abs(at - _shotAt) > dt + 0.10f)) (_cameFrom, _shotFrom) = (_pose, 1);
            (_shotKind, _shotAt) = (kind, at);
            if (_shot < 0.01f || !same) _wide = Mathf.Abs(i.Blade.x);
            _wide = Mathf.Lerp(_wide, Mathf.Abs(i.Blade.x), at < 0 ? 1 - Mathf.Exp(-12 * dt) : 0);
            _pose = Shots.Pose(kind, at, _pace, _wide);
            if (_shotFrom > 0)
            {
                _shotFrom = Mathf.MoveTowards(_shotFrom, 0, dt / 0.10f);
                _pose = ShotPose.Mix(_pose, _cameFrom, Mathf.SmoothStep(0, 1, _shotFrom));
            }
            // A body has weight: he gathers speed into it, he isn't at full speed in the first frame.
            if (rate != 0) _shot = Mathf.Clamp01(Mathf.SmoothDamp(_shot, rate > 0 ? 1 : 0, ref _shotSpeed, 1.3f / Mathf.Abs(rate), Mathf.Infinity, dt));
            if (rate < 0 && _shot < 0.004f) (_shot, _shotSpeed) = (0, 0);
        }

        /// <summary>The trunk and stick at this point of the action, from the shot and pass phases in the notes.</summary>
        private Upper Playing(in MotionInput i)
        {
            var p = i.Progress;
            if (i.Fists.On && !i.Down) return Squared(i.Fists);
            var ready = U(0, 0, 0, 0, 0);
            var spec = ActionSpec.Of(i.Action);
            // One swing from the end of the windup to the end of the follow-through, fastest at the puck: he never stops at it.
            Upper Swing(in Upper wound, in Upper hit, in Upper through)
            {
                float w = spec.Windup, r = spec.Release, c = spec.Recovery;
                var at = p < 1 ? p * w : p < 2 ? w + (p - 1) * r : w + r + (p - 2) * c;
                float from = 0.45f * w, to = w + r + 0.40f * c;
                if (at <= from) return Upper.Mix(ready, wound, Mathf.SmoothStep(0, 1, at / from));
                if (at >= to) return Upper.Mix(through, ready, Mathf.SmoothStep(0, 1, (at - to) / Mathf.Max(1, w + r + c - to)));
                // (Two curves that meet at the puck, both going the same speed there; what's asked of the speed has to suit the shorter of them.)
                float before = w - from, after = to - w;
                var rate = Mathf.Min(1.5f / (before + after), 1.2f / Mathf.Max(before, after));
                var s = at < w ? (at - from) / before : (at - w) / after;
                float h1 = s * s * (3 - 2 * s), start = s * (1 - s) * (1 - s), end = s * s * (s - 1);
                var m = at < w ? end * before * rate : start * after * rate;
                var u = at < w ? Upper.Sum(wound, 1 - h1 - m, hit, h1, through, m) : Upper.Sum(wound, -m, hit, 1 - h1, through, h1 + m);
                // The blade's with the puck until it goes, and then the rest of him takes it on.
                u.Blade = at < w ? Vector3.Lerp(wound.Blade, hit.Blade, h1) : Vector3.Lerp(hit.Blade, through.Blade, h1);
                return u;
            }
            Upper Run(in Upper wound, in Upper hit, in Upper through)
            {
                if (p < 1) return Upper.Mix(ready, wound, Mathf.SmoothStep(0, 1, Mathf.Min(1, p / 0.6f))) is var w && p > 0.6f ? Upper.Mix(w, hit, Mathf.SmoothStep(0, 1, (p - 0.6f) / 0.4f)) : w;
                if (p < 2) return hit;
                var q = p - 2;
                return q < 0.35f ? Upper.Mix(hit, through, Mathf.SmoothStep(0, 1, q / 0.35f)) : Upper.Mix(through, ready, Mathf.SmoothStep(0, 1, (q - 0.35f) / 0.65f));
            }

            // Somebody has got under his stick: it jumps, his hands with it, and he has to bring it down again.
            if (i.Lifted > 0 && !i.Down) return Upper.Mix(ready, U(-8, -5, 0, -0.03f, 0, 0.10f, 0.62f, -0.12f), Mathf.SmoothStep(0, 1, Mathf.Min(1, i.Lifted * 1.6f)));
            switch (i.Action)
            {
                case ActionKind.ForehandPass:
                case ActionKind.Dump:
                    // Off his back foot, weight coming through it, and the blade finishes low, pointing where it went.
                    return Swing(With(U(32, 2, 0.05f, -0.05f, 0.10f), 16), With(U(0, 4, 0.05f, 0.05f, 0.10f), -6), With(U(-24, 5, 0.02f, 0.13f, 0.06f, -0.16f, 0.10f, 0.48f), -20));
                case ActionKind.SaucerPass:
                case ActionKind.FlipDump:
                case ActionKind.Chip:
                    return Swing(With(U(30, 2, 0.06f, -0.05f, 0.10f), 14), With(U(0, 3, 0.05f, 0.05f, 0.10f), -5), With(U(-22, 3, 0, 0.11f, 0.06f, -0.16f, 0.34f, 0.50f), -16));
                case ActionKind.BackhandPass:
                    return Swing(With(U(-36, 2, 0.05f, -0.07f, 0.02f), -14), With(U(-2, 4, 0.05f, 0.06f, 0.02f), 5), With(U(32, 4, 0.02f, 0.15f, 0, 0.2f, 0.12f, 0.55f), 18));
                case ActionKind.PokeCheck:
                    // The stick arm shoots straight out in one hand, the trunk turned and bent after it.
                    return Run(With(U(8, 10, 0.07f, -0.03f, 0), 6), With(U(-30, 22, 0.10f, 0.17f, 0), -16), With(U(-10, 9, 0.03f, 0.06f, 0), -6));
                case ActionKind.StickLift:
                    return Swing(With(U(14, 14, 0.09f, 0.02f, 0.1f), 6), With(U(-10, 5, 0.02f, 0.09f, 0.1f, 0, 0.44f, 0.1f), -8), With(U(-14, -1, -0.01f, 0.08f, 0.05f, 0, 0.16f, 0), -9));
                case ActionKind.BodyCheck: // low, then up and through with the shoulder, stick down across him
                    return Run(U(30, 22, 0.17f, 0, 0.1f, 0.05f, 0.06f, 0), U(62, 16, 0.05f, 0.34f, 0.12f, 0.22f, 0.18f, -0.10f), U(40, 8, 0.01f, 0.22f, 0.1f, 0.10f, 0.08f, 0));
                case ActionKind.ReverseHit:
                {
                    // Low, his weight back under him and the near shoulder turned to the man; then up into him, off both legs.
                    var out_ = -_hand * i.Toward.x;
                    var ahead = Mathf.Max(0, i.Toward.z);
                    var set = U(14 * ahead - 26 * out_, 20, 0.17f, 0, 0.10f, 0.05f, 0.05f, -0.04f);
                    var drive = U(50 * ahead - 44 * out_, 12, 0.06f, 0.20f * ahead, 0.12f, 0.14f, 0.14f, -0.08f);
                    if (p < 2) return i.Struck ? drive : Upper.Mix(ready, set, Mathf.SmoothStep(0, 1, p));
                    return Upper.Mix(i.Struck ? drive : set, ready, Mathf.SmoothStep(0, 1, p - 2));
                }
                case ActionKind.Spin: // low and tight, everything pulled in round the puck, and up out of it
                    return Upper.Mix(U(16, 13, 0.06f, 0, 0.06f, -0.06f, 0, -0.10f), ready, Mathf.SmoothStep(0, 1, p - 2));
                case ActionKind.OneHand: // the stick arm alone: it's swept through from the hip, the shoulder following it round
                    return Swing(With(U(26, 8, 0.08f, -0.03f, 0), 14), With(U(-6, 9, 0.07f, 0.06f, 0), -6), With(U(-34, 6, 0.03f, 0.12f, 0, -0.24f, 0.26f, 0.55f), -20));
                case ActionKind.ShotBlock: // down on a knee in the lane, stick along the ice
                    {
                    // He slides into it, his chest coming over his knee, then sits up square to it and braces, breathing with the slide.
                    var on = p < 1 ? 0 : p < 2 ? p - 1 : 1;
                    var settled = Mathf.SmoothStep(0, 1, Mathf.Min(1, on * 2.2f));
                    var brace = Mathf.Sin(on * Mathf.PI) * (1 - 0.5f * on);
                    var there = Upper.Mix(With(U(12, 24, 0.31f, 0.10f, 0), 8), With(U(-6 + 5 * brace, 7 + 5 * brace, 0.35f - 0.02f * brace, 0.03f + 0.04f * (1 - on), 0), -5), settled);
                    return Run(Down(With(U(16, 20, 0.24f, 0.07f, 0), 10), 0.85f), Down(there, 1), Down(U(-4, 16, 0.15f, 0.05f, 0), 0.3f));
                }
                case ActionKind.None when i.Pinning: // his chest and his near shoulder on him, legs back, driving
                    return U(24, 16, 0.03f, 0.10f, 0.05f, 0.05f, 0.10f, -0.06f);
                case ActionKind.None when i.Pinned: // over the puck, his weight in his skates
                    return U(-10, 12, 0.02f, -0.02f, 0.03f, -0.05f, 0, -0.10f);
                case ActionKind.None when i.Joy > 0:
                    // Down on a knee, sliding on it, if that's how he does it and he's going fast enough; or tall, his chest out.
                    if (i.Cheer == Cheer.Knee && _since is > 0.25f and < 2.1f && i.Velocity.magnitude > 1.6f) return Down(U(0, -10, 0.34f, 0.04f, 0), 1);
                    return U(0, i.Pal != null ? 2 : -14, -0.02f, 0, 0);
                default:
                    return ready;
            }
        }

        // ------------------------------------------------------------------ goalies

        /// <summary>
        /// The match says how he's set, where his hands are and what his edges are doing (<see cref="HockeyGM.Match.Physics.GoalieBody"/>);
        /// this puts a body to it. On his feet the pads ride on his shins. Down, each one lies on its inner edge, flat along
        /// the ice with its face to the shooter, and the leg turns behind it: the pad doesn't bend with the knee.
        /// </summary>
        private void GoalieBody(in MotionInput i, float dt, float speed)
        {
            var g = i.Keeper;
            var after = i.Joy > 0 || i.Gloom > 0;
            if (after)
            {
                // Play's over: at the other end he's up with both arms in the air. Beaten, he stays there a moment, then gets up slowly.
                if (i.Joy > 0 || _since > 1.3f) (g.Stance, g.Down, g.Kick, g.Move) = (GoalieStance.Stand, 0, 0, GoalieMove.Set);
                g.Hold = HoldKind.None;
                g.Cover = 0;
                var arms = i.Joy * Smooth(0.15f, 0.6f, _since) * Smooth(4.2f, 3.2f, _since);
                _lift = arms;
                var bob = 0.04f * Mathf.Sin(_since * 11);
                (g.Glove, g.Blocker) = (Vec3Of(g.Glove, new Vector3(-0.42f, 1.86f + bob, 0.10f), arms), Vec3Of(g.Blocker, new Vector3(0.42f, 1.80f + bob, 0.10f), arms));
                (g.Glove, g.Blocker) = (Vec3Of(g.Glove, new Vector3(-0.36f, 0.62f, 0.30f), _gloom), Vec3Of(g.Blocker, new Vector3(0.36f, 0.62f, 0.30f), _gloom));
            }
            _sideways = Ease(_sideways, i.Velocity.x, 9, dt); // his weight shifts, it doesn't flip
            var side = _sideways;
            Saving(ref g, i, dt);
            _butterfly = Mathf.Lerp(Ease(_butterfly, (float)g.Down, after ? 4 : 26, dt), (float)g.Down, _saving * _saving);
            // On his feet he goes nowhere without a skate that pushed him.
            if (_butterfly > 0.45f || _fall > 0.1f) _edges.Reset();
            _edges.Step(i.Velocity, i.Spin, g.Move == GoalieMove.Push, dt);
            var sat = Mathf.Max(_edges.Load, 0.8f * _edges.Brake) * (1 - _butterfly);
            // Sliding starts with one push, off the skate behind him: that knee comes up for it and then closes the ice again.
            if (g.Move == GoalieMove.Slide && speed > _slidWas + 0.8f && _butterfly > 0.4f && _slid <= 0) (_slid, _slidFrom) = (1, side > 0 ? -1 : 1);
            _slidWas = speed;
            _slid = Mathf.MoveTowards(_slid, 0, dt / 0.36f);
            var post = g.Side > 0 ? -1 : 1; // the match counts to his left, the model to his right
            var atPost = g.Stance == GoalieStance.Rvh || g.Stance == GoalieStance.Vh;
            _rvh = Ease(_rvh, g.Stance == GoalieStance.Rvh ? 1 : 0, 12, dt);
            _vh = Ease(_vh, g.Stance == GoalieStance.Vh ? 1 : 0, 12, dt);
            if (atPost) _post = post;
            var lean = (_rvh + _vh) * _butterfly * _post;
            _hunch = Ease(_hunch, g.Hold == HoldKind.Body ? 1 : 0, 12, dt);
            _cover = Ease(_cover, g.Hold == HoldKind.Cover || g.Cover > 3 ? 1 : 0, 14, dt);
            var quick = Mathf.Max(1 - Mathf.Exp((after ? -7 : -30) * dt), _saving * _saving);
            _held3 = Vector3.Lerp(_held3, new Vector3((float)-g.Glove.Y, (float)g.Glove.Z, (float)g.Glove.X), quick);
            _board = Vector3.Lerp(_board, new Vector3((float)-g.Blocker.Y, (float)g.Blocker.Z, (float)g.Blocker.X), quick);

            // A save is made with all of him: his shoulders go with the hand that reaches or over the leg that kicks, and he comes up for a high one.
            var (restGlove, restBlocker) = GoalieGear.Hands(g.Stance, g.Side);
            var gloved = g.Hold == HoldKind.None && !after ? 1f : 0;
            Vector2 Out(HockeyGM.Match.Maths.Vec3 at, HockeyGM.Match.Maths.Vec3 rest) => new Vector2((float)(rest.Y - at.Y), (float)(at.Z - rest.Z));
            var (left, right) = (Out(g.Glove, restGlove) * gloved, Out(g.Blocker, restBlocker) * gloved);
            var throwing = new Vector2(Mathf.Min(0, left.x) + Mathf.Max(0, right.x) - 1.3f * (float)g.Kick, Mathf.Clamp(left.y + right.y, -0.5f, 0.7f));
            throwing.x = Mathf.Clamp(throwing.x, -0.45f, 0.45f) * (1 - Mathf.Clamp01(_rvh + _vh));
            _throw = Vector2.SmoothDamp(_throw, throwing, ref _throwing, throwing.sqrMagnitude > _throw.sqrMagnitude ? 0.05f : g.Sprawl > 0 ? 0.26f : 0.16f, 12, Mathf.Max(dt, 1e-4f));
            // Stopping it, he gives a little.
            if (g.Hold != HoldKind.None && _holding == HoldKind.None || g.Sprawl > _sprawled + 4) _jolt = 1;
            (_holding, _sprawled) = (g.Hold, g.Sprawl);
            _jolt = Mathf.MoveTowards(_jolt, 0, dt / 0.30f);
            var give = Mathf.Sin(_jolt * Mathf.PI) * _jolt;

            var tall = Mathf.Lerp(Mathf.Lerp(0.74f - 0.045f * sat, 0.52f + 0.015f * _vh + 0.02f * _rvh - 0.035f * _cover, _butterfly), 0.26f, _fall) + 0.05f * Mathf.Clamp(_throw.y, -0.6f, 1) * (1 - _butterfly);
            var hips = new Vector3(Mathf.Clamp(side * 0.03f, -0.1f, 0.1f) * (1 - _butterfly) + 0.06f * lean + 0.16f * _throw.x - Mathf.Clamp(side, -1, 1) * (0.045f * _edges.Load + 0.05f * _edges.Brake) * (1 - _butterfly), tall, -0.12f + 0.06f * _butterfly + 0.14f * _cover - 0.03f * give);
            var fall = Quaternion.Euler(55 * _fall, 0, 0);
            var hipTurn = fall * Quaternion.Euler(Mathf.Lerp(24, 8 + 14 * _cover, _butterfly), Mathf.Clamp(_edges.Behind * 0.5f, -14, 14) * (1 - _butterfly), -6 * lean);
            var chestTurn = fall * Quaternion.Euler(Mathf.Lerp(34, 16, _butterfly) + 22 * _hunch + 56 * _cover - 26 * (i.Joy > 0 ? Mathf.Clamp01(_since * 2) : 0) - 14 * _throw.y - 6 * give,
                30 * _throw.x, Mathf.Clamp(-side * 2, -7, 7) * (1 - _butterfly) - 13 * lean - 40 * _throw.x);
            _m.MoveHips(hips);
            _m.Turn(Bone.Hips, hipTurn);
            _m.Turn(Bone.Spine, Quaternion.Slerp(hipTurn, chestTurn, 0.5f));
            _m.Turn(Bone.Chest, chestTurn);
            var to = i.Watch - new Vector3(0, tall + 0.7f, 0);
            var yaw = to.sqrMagnitude > 0.01f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : 0;
            // Behind the net he doesn't turn round: he looks back over the shoulder on his post's side, and out of the corner of his eye.
            if (to.z < 0.3f && g.Side != 0) yaw = post * Mathf.Max(Mathf.Abs(yaw), 60);
            else if (Mathf.Abs(yaw) > 100 && Mathf.Abs(_headYaw) > 20) yaw = Mathf.Abs(yaw) * Mathf.Sign(_headYaw);
            yaw = _headYaw = Mathf.Clamp(yaw, -82, 82);
            var pitch = Mathf.Clamp(Mathf.Atan2(-to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, 0, 38);
            var look = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(4 + pitch * 0.8f * (1 - 0.7f * _gloom) + 20 * _fall + 14 * _gloom, 0, 0);
            _look = Quaternion.Slerp(_look, look, 1 - Mathf.Exp(-12 * dt));
            _m.Turn(Bone.Neck, Quaternion.Slerp(chestTurn, _look, 0.5f));
            _m.Turn(Bone.Head, _look);

            for (var k = 0; k < 2; k++)
            {
                var s = k == 0 ? -1 : 1;
                var lead = s * side > 0;
                // Getting up, one leg and then the other: the one away from where he's going plants first and drives.
                var down = _butterfly;
                if (g.Move == GoalieMove.Recover) down = Mathf.Clamp01(_butterfly * 1.8f - (lead ? 0 : 0.8f));
                // Which leg is along the ice: both in the butterfly, the one by the post in RVH, the other one in VH.
                var flat = down * (1 - _rvh * (s == _post ? 0 : 1)) * (1 - _vh * (s == _post ? 1 : 0));
                var up = 1 - down;

                var pushes = _slid > 0 && s == _slidFrom ? Smooth(1, 0.7f, _slid) * Smooth(0, 0.65f, _slid) : 0;
                flat *= 1 - 0.8f * pushes;
                var stand = _edges.At(k);
                if (pushes > 0) stand = Vector3.Lerp(stand, new Vector3(s * (0.40f + 0.22f * Smooth(1, 0.4f, _slid)), 0, -0.02f), pushes);
                stand = Vector3.Lerp(stand, new Vector3(s * 0.50f, 0, 0.02f), _rvh * down);
                stand = Vector3.Lerp(stand, new Vector3(s * 0.24f, 0, 0.14f), _vh * down);
                var kick = s * -(float)g.Kick > 0 ? Mathf.Abs((float)g.Kick) : 0;

                // Where the pad lies along the ice, from its knee end to its toe, and which way it faces.
                var flare = Mathf.Lerp(14, -24, _rvh) * Mathf.Deg2Rad;
                if (_vh > 0.01f) flare = Mathf.Lerp(flare, 43 * Mathf.Deg2Rad, _vh);
                var along = new Vector3(s * Mathf.Cos(flare), 0, -Mathf.Sin(flare));
                var face = new Vector3(s * Mathf.Sin(flare), 0, Mathf.Cos(flare));
                var where = Vector3.Lerp(new Vector3(s * 0.415f, 0.145f, 0.13f), new Vector3(s * 0.17f, 0.145f, 0.15f), _rvh);
                where = Vector3.Lerp(where, new Vector3(s * 0.26f, 0.145f, 0.14f), _vh);
                // He drives his knees into the ice, and that's what lays the pads down: each lands on the stack inside the pad's knee,
                // close under him, and the pad turns a quarter round the leg. A hip only turns in so far, so the shin runs out and back
                // from there, more than the pad does, and the skate lies on its inside edge behind the toe of it.
                var kneel = where - along * (KneeOnPad - PlayerModel.PadMiddle.y) - face * (PlayerModel.PadMiddle.z - 0.01f);
                kneel = new Vector3(kneel.x + s * (0.3f * kick + 0.05f * _vh), KneeDown, kneel.z - 0.06f * _vh);
                var splay = Mathf.Lerp(Mathf.Lerp(57, 60, _rvh), 47, _vh) * Mathf.Deg2Rad;
                var shin = new Vector3(s * Mathf.Sin(splay), 0, -Mathf.Cos(splay));
                // (Kneeling, the front of a shin faces the ice. The foot turns out from there as far as shin and ankle go, toe pointed.)
                var thigh = (kneel - _m.At(k == 0 ? Bone.ThighL : Bone.ThighR)).normalized;
                var front = Vector3.ProjectOnPlane(thigh, shin).normalized;
                var outside = Vector3.Cross(front, shin) * s;
                var turned = 0.74f * front + 0.67f * outside;
                var laid = Quaternion.LookRotation(0.85f * turned + 0.53f * shin, 0.53f * turned - 0.85f * shin);
                var ankle = kneel + shin * 0.385f + new Vector3(s * 0.6f * kick, 0.09f - KneeDown, 0);
                // A slide is one push: the back leg reaches out behind it.
                if (g.Move == GoalieMove.Slide && !lead) ankle.x += s * Mathf.Clamp(speed * 0.04f, 0, 0.10f);
                where.x += s * kick;
                var at = Vector3.Lerp(stand, ankle - laid * (Vector3.up * SkateHeight), flat);
                var foot = Quaternion.Euler(0, _edges.Yaw(k) + s * 25 * _rvh * down, s * (_edges.Roll(k) * up + 14 * pushes));
                foot = Quaternion.Slerp(foot, laid, flat);
                if (_fall > 0.01f) at = Vector3.Lerp(at, new Vector3(s * 0.35f, 0.05f, -0.75f), _fall);
                var knee = Vector3.Lerp(new Vector3(s * 0.12f, 0.1f, 1), thigh, flat);
                if (_rvh > 0.01f && s != _post) knee = Vector3.Lerp(knee, new Vector3(-s * 0.5f, 0.15f, 1), _rvh * down);
                if (_vh > 0.01f && s == _post) knee = Vector3.Lerp(knee, new Vector3(s * 0.35f, 0.3f, 1), _vh * down);
                Plant(k, at, foot, knee, 25 * flat);

                // The pad: on his shin, or flat along the ice where the puck will meet it.
                var (middle, turn) = _m.PadOnShin(k);
                var ease = Mathf.SmoothStep(0, 1, flat) * (1 - _fall);
                _m.LayPad(k, Vector3.Lerp(middle, where, ease), Quaternion.Slerp(turn, Quaternion.LookRotation(face, -along), ease));
            }

            // Hands where the match has them: the pocket and the board, not the wrists behind them.
            foreach (var b in new[] { Bone.ShoulderL, Bone.ShoulderR }) _m.Turn(b, chestTurn);
            // His palm, and the pocket, face the shooter. An arm does that with the fingers out to the side at his waist, up for a
            // high one, down for one along the ice or across him.
            var tip = Mathf.Clamp((_held3.y - _m.At(Bone.UpperArmL).y + 0.35f) * 200, -62, 78) - 60 * Smooth(-0.38f, -0.10f, _held3.x);
            tip = Mathf.Max(tip, -80) * Mathf.Deg2Rad;
            var fingers = Vector3.Slerp(new Vector3(-Mathf.Cos(tip), Mathf.Sin(tip), 0.14f).normalized, new Vector3(0.25f, -0.26f, 0.93f).normalized, _cover);
            var palm = Vector3.Slerp(new Vector3(0.06f, 0.04f, 1), new Vector3(-0.1f, -0.96f, -0.24f), _cover);
            if (_hunch > 0.01f)
            {
                fingers = Vector3.Slerp(fingers, new Vector3(0.80f, -0.60f, 0.05f).normalized, _hunch);
                palm = Vector3.Slerp(palm, new Vector3(0, 0.1f, -1), _hunch);
            }
            Offer(0, _held3, 0.13f, Quaternion.LookRotation(Vector3.ProjectOnPlane(palm, fingers), fingers) * Quaternion.Inverse(Quaternion.LookRotation(Vector3.forward, RestArm(-1))), new Vector3(-0.7f, -0.9f, -0.3f));

            // The board faces the shooter.
            var normal = new Vector3(0.05f, 0.1f, 1).normalized;
            var restNormal = new Vector3(0.7071f, 0.7071f, 0);
            // (An arm in the air: his fingers go round by the outside till they're up, and the stick with them.)
            var hang = Quaternion.AngleAxis(150 * _lift, normal) * Vector3.ProjectOnPlane(new Vector3(0.15f, -1, 0.1f), normal);
            var got = Offer(1, _board, 0, Quaternion.LookRotation(normal, hang) * Quaternion.Inverse(Quaternion.LookRotation(restNormal, RestArm(1))), new Vector3(0.8f, -0.7f, -0.4f));
            var blade = i.Blade;
            blade.x = Mathf.Clamp(blade.x, -0.35f, 0.35f);
            blade.z = Mathf.Clamp(blade.z, 0.35f, 0.75f);
            blade.y = 0;
            var grip = got + new Vector3(0, -0.06f, 0.02f);
            var level = blade - grip;
            level.y = 0;
            level = level.sqrMagnitude > 1e-4f ? level.normalized : Vector3.left;
            var heel = blade - level * 0.18f + Vector3.up * 0.05f;
            if (_lift > 0)
            {
                var down = heel - grip;
                var up = new Vector3(0.25f, 1, -0.10f).normalized;
                var turning = Vector3.Slerp(down.normalized, new Vector3(0.9f, -0.1f, 0.45f).normalized, Mathf.Min(1, 2 * _lift));
                turning = Vector3.Slerp(turning, up, Mathf.Max(0, 2 * _lift - 1));
                heel = grip + turning * Mathf.Lerp(down.magnitude, 0.75f, Mathf.Min(1, 4 * _lift));
                heel.y = Mathf.Max(0.05f, heel.y);
                blade = Vector3.Lerp(blade, heel, Mathf.Min(1, 4 * _lift));
            }
            var line = (grip - heel).normalized;
            _m.LayStick(heel + line * GoalieStickLength, heel, 1);
            BladeAt = blade;
            HandGap = 0;
            if (_saving > 0) Pose(0);
        }

        /// <summary>Part of the way from where the match has a hand to a place in his own space (the match counts forward, left, up).</summary>
        private static HockeyGM.Match.Maths.Vec3 Vec3Of(HockeyGM.Match.Maths.Vec3 from, Vector3 to, float by) =>
            from + (new HockeyGM.Match.Maths.Vec3(to.z, -to.x, to.y) - from) * by;

        /// <summary>
        /// A goalie's hand turned as near this way as his arm lets it, with the place <paramref name="far"/> along it (the pocket
        /// of the glove) where it's wanted. Returns where the wrist is.
        /// </summary>
        private Vector3 Offer(int k, Vector3 spot, float far, Quaternion turn, Vector3 pole)
        {
            var (arm, fore, hand) = k == 0 ? (Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
            var along = turn * RestArm(k == 0 ? -1 : 1);
            var got = spot;
            for (var pass = 0; pass < (far > 0 ? 3 : 1); pass++)
            {
                var wrist = spot - along * far;
                wrist.y = Mathf.Max(wrist.y, 0.09f);
                got = _m.Reach(arm, fore, hand, wrist, pole, turn);
                _m.Turn(hand, turn);
                along = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(hand) * RestArm(k == 0 ? -1 : 1);
            }
            return got;
        }
    }
}
