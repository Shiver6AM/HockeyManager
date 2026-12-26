#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A goalie's skates while he's on his feet (docs/hockey-motion-notes.md). The match moves him; this works out which
    /// skate did it. A skate with weight on it bites and stays where it is on the ice while he goes on over it; the other one
    /// glides under him.
    /// <list type="bullet">
    /// <item>Shuffle: toes forward, a short push off the back skate's inside edge, and it comes back under him.</item>
    /// <item>T-push: the front skate turns to where he's going and carries him, the back one drives and trails; the front one turns back square to stop him.</item>
    /// <item>In and out of his net: C-cuts, one skate and then the other, neither leaving the ice.</item>
    /// <item>Turning to stay square: the skates wait, then come round one at a time, the one on the side he's turning to first.</item>
    /// </list>
    /// </summary>
    public sealed class GoalieEdges
    {
        /// <summary>His stance: how far each skate is from under the middle of him, and how far its toe is turned out.</summary>
        public const float Apart = 0.30f, Ahead = 0.02f, Out = 9;
        /// <summary>How far a skate is left behind before it has to come along: shuffling, and driving a T-push.</summary>
        public const float ShuffleReach = 0.15f, PushReach = 0.27f;
        /// <summary>How far he turns over a skate before he moves it, degrees.</summary>
        public const float TurnReach = 13;

        private struct Skate
        {
            public Vector3 At, From;
            public float Yaw, FromYaw, Roll, Lift;
            /// <summary>How far through a step it is; 1 with the skate down.</summary>
            public float Step, Takes, High;
            public bool Bites;
        }

        private readonly Skate[] _skates = new Skate[2];
        private Vector3 _was, _gain;
        private float _clock, _turning;
        private bool _started;

        /// <summary>How hard he's sitting into a push, and into a stop, 0 to 1.</summary>
        public float Load { get; private set; }
        public float Brake { get; private set; }

        /// <param name="k">0 left, 1 right.</param>
        public Vector3 At(int k) => _skates[k].At + Vector3.up * _skates[k].Lift;
        /// <summary>How far that toe is turned to his right, degrees.</summary>
        public float Yaw(int k) => _skates[k].Yaw;
        /// <summary>How far that skate is tipped onto its inside edge, degrees.</summary>
        public float Roll(int k) => _skates[k].Roll;
        /// <summary>It has hold of the ice: it's not going anywhere.</summary>
        public bool Bites(int k) => _skates[k].Bites;
        /// <summary>How far his feet lag behind the way he's facing, degrees to his right.</summary>
        public float Behind => (_skates[0].Yaw + _skates[1].Yaw) / 2;

        public void Reset() => _started = false;

        /// <param name="v">How fast he's going in his own space, m/s.</param>
        /// <param name="spin">How fast he's turning to his right, degrees a second.</param>
        /// <param name="driving">A T-push, not a shuffle.</param>
        public void Step(Vector3 v, float spin, bool driving, float dt)
        {
            v.y = 0;
            if (!_started)
            {
                for (var k = 0; k < 2; k++) _skates[k] = new Skate { At = Home(k), Yaw = Side(k) * Out, Step = 1 };
                (_was, _gain, _started) = (v, Vector3.zero, true);
            }
            dt = Mathf.Clamp(dt, 1e-4f, 0.05f);
            _gain = Vector3.Lerp(_gain, (v - _was) / dt, 1 - Mathf.Exp(-22 * dt));
            _was = v;
            var across = Mathf.Abs(v.x);
            var way = across > 0.12f ? Mathf.Sign(v.x) : 0;
            var gaining = way != 0 ? _gain.x * way : Mathf.Abs(_gain.x);
            var sideways = across > 0.25f && across > 0.6f * Mathf.Abs(v.z);
            var depth = sideways ? 0 : Mathf.Clamp01((Mathf.Abs(v.z) - 0.15f) / 0.9f);
            var braking = sideways && gaining < -3.5f;
            Load = Mathf.MoveTowards(Load, sideways && gaining > 2.5f ? driving ? 1 : 0.55f : 0, 8 * dt);
            Brake = Mathf.MoveTowards(Brake, braking ? Mathf.Clamp01(across / 2) : 0, 14 * dt);
            _clock += dt * (1.1f + 0.5f * Mathf.Abs(v.z)) * (depth > 0 ? 1 : 0);
            _turning = Mathf.Abs(spin) > 15 ? Mathf.Sign(spin) : _turning;

            for (var k = 0; k < 2; k++)
            {
                ref var it = ref _skates[k];
                var s = Side(k);
                var (home, yaw) = (Home(k), s * Out);
                var roll = 3f;
                var leads = s * way > 0;
                // On the ice it stays put: under him it goes the other way.
                it.Bites = it.Step >= 1 && depth < 0.3f && !(sideways && leads) && !(sideways && !leads && gaining < 1 && across > 1.2f);
                if (it.Bites)
                {
                    it.At = Quaternion.Euler(0, -spin * dt, 0) * (it.At - v * dt);
                    it.Yaw -= spin * dt;
                    var off = it.At - home;
                    off.y = 0;
                    var reach = driving && sideways ? PushReach : ShuffleReach;
                    var turned = Mathf.Abs(Mathf.DeltaAngle(yaw, it.Yaw));
                    var other = _skates[1 - k];
                    // One at a time, unless he'd be pulled in two. Turning, the skate on the side he's turning to goes first.
                    var due = off.magnitude > reach || turned > TurnReach && (s == _turning || other.Step >= 1 && Mathf.Abs(Mathf.DeltaAngle(-s * Out, other.Yaw)) < 0.6f * TurnReach);
                    // Come to rest, he sets his feet again.
                    due |= across < 0.1f && Mathf.Abs(spin) < 12 && (off.magnitude > 0.035f || turned > 5);
                    if (due && (other.Step >= 1 || off.magnitude > 1.35f * reach || turned > 1.6f * TurnReach))
                    {
                        (it.From, it.FromYaw, it.Step) = (it.At, it.Yaw, 0);
                        var pushed = sideways && !leads;
                        (it.Takes, it.High) = pushed ? driving ? (0.20f, 0.045f) : (0.12f, 0.022f) : (0.14f, 0);
                    }
                    if (sideways && !leads) roll += 14 * Load;
                }
                else if (it.Step < 1)
                {
                    it.Step = Mathf.Min(1, it.Step + dt / it.Takes);
                    var on = Mathf.SmoothStep(0, 1, it.Step);
                    // Not picked up, it cuts a C on its way round.
                    var bow = Mathf.Sin(it.Step * Mathf.PI);
                    it.At = Vector3.Lerp(it.From, home, on) + (it.High > 0 ? Vector3.zero : new Vector3(s * 0.045f * bow, 0, 0));
                    it.Yaw = Mathf.LerpAngle(it.FromYaw, yaw, on);
                    it.Lift = it.High * bow;
                }
                else
                {
                    if (sideways)
                    {
                        // The front skate: turned to where he's going while it carries him, and back across it to stop him.
                        if (leads)
                        {
                            yaw = s * (driving ? Mathf.Lerp(58, 3, Brake) : 6);
                            home.x += s * (0.03f + 0.09f * Brake);
                            roll += 13 * Brake;
                        }
                        // The back one trails, just clear of the ice.
                        else
                        {
                            home.x += s * (driving ? 0.09f * (1 - Brake) : 0.02f);
                            home.z -= driving ? 0.07f * (1 - Brake) : 0;
                            yaw = s * (driving ? 14 : 8);
                        }
                    }
                    else if (depth > 0)
                    {
                        // C-cuts: forward off the heels with the toes going out, backward off the toes with them turned in.
                        var turn = (_clock + k * 0.5f) * 2 * Mathf.PI;
                        var push = Mathf.Max(0, Mathf.Sin(turn)) * depth;
                        var on = Mathf.Sign(v.z);
                        home += new Vector3(s * 0.11f * push, 0, -on * 0.09f * Mathf.Cos(turn) * depth * (Mathf.Sin(turn) > 0 ? 1 : 0.35f));
                        yaw += s * (on > 0 ? 20 : -21) * push;
                        roll += 10 * push;
                    }
                    var ease = 1 - Mathf.Exp(-(sideways && leads ? 20 : 13) * dt);
                    it.At = Vector3.Lerp(it.At, home, ease);
                    it.Yaw = Mathf.LerpAngle(it.Yaw, yaw, ease);
                }
                var lift = it.Step < 1 ? it.Lift : sideways && !leads && !it.Bites && driving ? 0.022f * (1 - Brake) : 0;
                it.Lift = Mathf.Lerp(it.Lift, lift, 1 - Mathf.Exp(-25 * dt));
                it.Roll = Mathf.Lerp(it.Roll, roll, 1 - Mathf.Exp(-16 * dt));
            }
        }

        private static float Side(int k) => k == 0 ? -1 : 1;
        private static Vector3 Home(int k) => new Vector3(Side(k) * Apart, 0, Ahead);
    }
}
