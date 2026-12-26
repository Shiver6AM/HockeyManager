#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// One arm holding a stick. Where the stick is leaves an arm three choices: how far round the shaft the hand sits, how
    /// slantwise the shaft lies across the palm, and where the elbow hangs. He takes the easiest of them a real arm can do: a
    /// forearm only turns so far, a wrist only bends so far, an elbow stays out of the ribs. He looks for it from where the arm
    /// was a moment ago, so it moves there; it never jumps.
    /// </summary>
    /// <remarks>Directions are in the man's own frame. "Long" is the way the hand points, wrist to knuckles; the thumb runs down the shaft toward the blade.</remarks>
    public sealed class Arm
    {
        /// <summary>How far a forearm turns either way from thumb-up, comfortably and at all; the same for how far a wrist bends (degrees).</summary>
        public const float TwistEasy = 42, TwistMost = 80, WristEasy = 18, WristMost = 50;
        /// <summary>Wrist to the middle of the palm.</summary>
        public const float Palm = 0.075f;
        /// <summary>The shaft lies across the palm at an angle: square to it is 90, down along the fingers is less.</summary>
        private const float SlantLeast = 42, SlantMost = 97, SlantLiked = 68;
        /// <summary>How far a shoulder comes forward, up or down on his chest to follow a hand, metres.</summary>
        private const float Girdle = 0.060f;
        /// <summary>The quickest a hand turns over or an elbow swings, degrees a second.</summary>
        private const float TurnSpeed = 720, FlipSpeed = 2700, SweepSpeed = 1400;
        private float _sweep = 180;
        /// <summary>And the quickest it goes anywhere, m/s, past his body.</summary>
        private const float HandSpeed = 8.5f;

        private readonly PlayerModel _m;
        private readonly Bone _girdle, _upper, _fore, _hand;
        private readonly float _side;

        /// <summary>The pose he is after and the one he's in: the hand's long way and where the elbow is off the line from shoulder to wrist, in his chest's frame.</summary>
        private Vector3 _long, _bend, _longNow, _bendNow, _shift;
        private bool _started, _set;
        private Quaternion _turned;
        private Vector3? _palmAt;
        private int _roll;

        /// <summary>What the arm is doing now, for tests: the forearm's turn (palm down is more), the wrist's bend, the elbow's, in degrees.</summary>
        public float Twist { get; private set; }
        public float Wrist { get; private set; }
        public float Elbow { get; private set; }

        /// <param name="k">0 left, 1 right.</param>
        public Arm(PlayerModel m, int k)
        {
            (_m, _side) = (m, k == 0 ? -1 : 1);
            (_girdle, _upper, _fore, _hand) = k == 0 ? (Bone.ShoulderL, Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.ShoulderR, Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
        }

        private Post[]? _men;
        private int _menCount;

        /// <summary>Other men near him: his elbow and forearm go round them if they can.</summary>
        public void KeepOutOf(Post[]? men, int count) => (_men, _menCount) = (men, men == null ? 0 : count);

        /// <summary>The way the arm hangs in the model's rest pose.</summary>
        private Vector3 Rest => new Vector3(_side * 0.7071f, -0.7071f, 0);

        /// <summary>Off the stick, or thrown about: the next hold starts afresh.</summary>
        public void Forget() => (_started, _set, _palmAt) = (false, false, null);

        /// <summary>
        /// The shoulder goes with the hand: out toward a long reach, back and down for one in close. Do this before asking
        /// where the arm is.
        /// </summary>
        public void Follow(Vector3 to, Quaternion chest, float dt)
        {
            _m.Turn(_girdle, chest);
            var (pivot, joint) = (_m.At(_girdle), _m.At(_upper));
            var way = Quaternion.Inverse(chest) * (to - joint);
            var far = way.magnitude;
            var off = far < 1e-3f ? Vector3.zero : way / far * Mathf.Lerp(-0.010f, Girdle, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.36f, 0.62f, far)));
            // Forward and up it goes easily; down and back, hardly.
            off = new Vector3(off.x * 0.4f, off.y > 0 ? off.y : off.y * 0.35f, off.z > 0 ? off.z : off.z * 0.5f);
            _shift = Vector3.Lerp(_shift, off, 1 - Mathf.Exp(-16 * dt));
            _m.Turn(_girdle, Quaternion.FromToRotation(joint - pivot, joint + chest * _shift - pivot) * chest);
        }

        /// <summary>What he'd like of a hold besides an easy arm.</summary>
        public struct Wish
        {
            /// <summary>Where the elbow likes to be.</summary>
            public Vector3 Elbow;
            /// <summary>How much more than usual that matters.</summary>
            public float Firm;
            /// <summary>Which way his knuckles point off the shaft, square to it, and how many degrees the shaft can roll in his hand from there (left out: on from his arm). A hand never leaves its side of the stick: what changes is the wrist.</summary>
            public Vector3 Round;
            public float Give;
            /// <summary>Whipping the stick through a shot (0 to 1): the hand goes round with it quicker than it would otherwise.</summary>
            public float Whip;
            /// <summary>Not shooting, and on his feet: his hands go no quicker than a man's do.</summary>
            public bool Calm;
            /// <summary>Nor loading a shot or dragging the puck in: his elbows take their time too.</summary>
            public bool Easy;
        }

        /// <summary>Close the hand on the shaft at <paramref name="grip"/>. Returns how far short of it the arm comes.</summary>
        /// <param name="shaft">From the knob to the blade.</param>
        public float Hold(Vector3 grip, Vector3 shaft, Quaternion chest, in Wish wish, float dt)
        {
            // His elbow swings round to where it has to be; only throwing his hands at a shot is that all but at once.
            _sweep = _started && wish.Easy ? SweepSpeed * Mathf.Max(dt, 1 / 240f) : 180;
            var a = new Problem(this, grip, shaft, chest, wish);
            var back = Quaternion.Inverse(chest);
            if (!_started) (_long, _bend) = Look(a, chest);
            var (long_, bend) = a.Fit(chest * _long, chest * _bend);
            var best = a.Cost(long_, bend);
            // A look round from where he was, in smaller and smaller steps.
            var quick = Mathf.Clamp(dt * 60, 0.25f, 3);
            for (var step = 9f * quick; step > 0.4f; step *= 0.45f)
                for (var k = 0; k < 6; k++)
                {
                    var by = k % 2 == 0 ? step : -step;
                    var (l, b) = k < 2 ? (Quaternion.AngleAxis(by, shaft) * long_, bend) : k < 4 ? (Vector3.RotateTowards(long_, by > 0 ? shaft : -shaft, step * Mathf.Deg2Rad, 0), bend) : (long_, a.Swing(long_, bend, by * 1.6f));
                    (l, b) = a.Fit(l, b);
                    var c = a.Cost(l, b);
                    if (c < best) (best, long_, bend) = (c, l, b);
                }
            // Now and then he finds a better way of holding it altogether.
            for (var k = 0; k < 5; k++)
            {
                var (l, b) = a.Try(_roll++);
                var c = a.Cost(l, b);
                if (c < best * 0.8f - 0.15f) (best, long_, bend) = (c, l, b);
            }
            (_long, _bend) = (back * long_, back * bend);
            if (!_started) (_longNow, _bendNow, _started) = (_long, _bend, true);
            var ease = 1 - Mathf.Exp(-26 * (1 + 0.8f * wish.Whip) * dt);
            var most = TurnSpeed * (1 + 1.2f * wish.Whip) * Mathf.Deg2Rad * Mathf.Max(dt, 1 / 240f);
            _longNow = Turned(_longNow, _long, ease, most);
            _bendNow = Turned(_bendNow, _bend, ease, most);
            (long_, bend) = a.Fit(chest * _longNow, chest * _bendNow);
            var had = _turned;
            var off = Set(a, long_, bend, dt);
            if (off < 0.04f) return Steady(a, bend, wish, off, dt);
            // On the way from one hold to another his arm can't quite do the ones between: he's there already, then.
            var (between, bent) = (_longNow, _bendNow);
            _turned = had;
            (_longNow, _bendNow) = (_long, _bend);
            (long_, bend) = a.Fit(chest * _long, chest * _bend);
            var there = Set(a, long_, bend, dt);
            if (there < off - 0.01f) return Steady(a, bend, wish, there, dt);
            _turned = had;
            (_longNow, _bendNow) = (between, bent);
            (long_, bend) = a.Fit(chest * between, chest * bent);
            return Steady(a, bend, wish, Set(a, long_, bend, dt), dt);
        }

        /// <summary>A hand is only so quick: where the stick is suddenly somewhere else, it's a moment before he has it there.</summary>
        private float Steady(in Problem a, Vector3 bend, in Wish wish, float off, float dt)
        {
            Vector3 Palm_() => _m.At(_hand) + Quaternion.Inverse(_m.Root.rotation) * _m.Facing(_hand) * Rest * Palm;
            var at = Palm_();
            var most = HandSpeed * Mathf.Max(dt, 1 / 240f);
            if (wish.Calm && _palmAt is Vector3 was && (at - was).sqrMagnitude > most * most)
            {
                _m.Reach(_upper, _fore, _hand, Vector3.MoveTowards(was, at, most) - (at - _m.At(_hand)), bend, _turned, true, sweep: _sweep);
                _m.Turn(_hand, _turned);
                at = Palm_();
                off = (at - a.Grip).magnitude;
            }
            _palmAt = at;
            return off;
        }

        private static Vector3 Turned(Vector3 from, Vector3 to, float ease, float most) =>
            Vector3.RotateTowards(from, to, Mathf.Min(most, Vector3.Angle(from, to) * Mathf.Deg2Rad * ease), 0).normalized;

        private (Vector3, Vector3) Look(in Problem a, Quaternion chest)
        {
            var best = a.Try(0);
            var least = float.MaxValue;
            for (var k = 0; k < Problem.Tries; k++)
            {
                var (l, b) = a.Try(k);
                var c = a.Cost(l, b);
                if (c < least) (least, best) = (c, (l, b));
            }
            return (Quaternion.Inverse(chest) * best.Item1, Quaternion.Inverse(chest) * best.Item2);
        }

        private float Set(in Problem a, Vector3 long_, Vector3 bend, float dt)
        {
            var wrist = a.Grip - long_ * Palm;
            var turn = Quaternion.LookRotation(a.Thumb(long_), long_) * Quaternion.Inverse(Quaternion.LookRotation(Vector3.forward, Rest));
            // However the stick whips round, a hand is never seen to flip.
            _turned = _set ? Quaternion.RotateTowards(_turned, turn, FlipSpeed * Mathf.Max(dt, 1 / 240f)) : turn;
            _set = true;
            var got = _m.Reach(_upper, _fore, _hand, wrist, bend, _turned, true, sweep: _sweep);
            _m.Turn(_hand, _turned);
            // Where the wrist doesn't go all that way it's still his palm that has the stick.
            var palm = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(_hand) * Rest * Palm;
            if ((got + palm - a.Grip).sqrMagnitude > 2.5e-5f)
            {
                got = _m.Reach(_upper, _fore, _hand, a.Grip - palm, bend, _turned, true, sweep: _sweep);
                _m.Turn(_hand, _turned);
                palm = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(_hand) * Rest * Palm;
            }
            // The elbow is where the arm let it be: he goes on from there.
            var held = Vector3.ProjectOnPlane(_m.At(_fore) - _m.At(_upper), _m.At(_hand) - _m.At(_upper));
            if (held.sqrMagnitude > 4e-4f) _bendNow = a.OutOfChest(held.normalized);
            var joint = _m.Joint(_hand);
            (Twist, Wrist, Elbow) = (-_side * joint.x, new Vector2(joint.y, joint.z).magnitude, _m.Joint(_fore).x);
            return (got + palm - a.Grip).magnitude;
        }

        /// <summary>One moment's hold: how good each way of doing it would be.</summary>
        private readonly struct Problem
        {
            public readonly Vector3 Grip;
            private readonly Vector3 _shaft, _shoulder, _hips, _up, _liked, _round, _over;
            private readonly Quaternion _outOfChest, _outOfHips;
            private readonly float _tall;
            private readonly float _side, _l1, _l2;
            private readonly Wish _wish;
            private readonly PlayerModel _m;
            private readonly Bone _upper;
            private readonly Post[]? _men;
            private readonly int _menCount;

            public Problem(Arm arm, Vector3 grip, Vector3 shaft, Quaternion chest, in Wish wish)
            {
                (Grip, _shaft, _wish, _side) = (grip, shaft, wish, arm._side);
                var m = arm._m;
                // Nobody said which way his knuckles point: on from his arm, the way a hand closes on something it's only carrying.
                if (wish.Round.sqrMagnitude < 1e-6f)
                {
                    var on = Vector3.ProjectOnPlane(grip - m.At(arm._upper), shaft);
                    (_wish.Round, _wish.Give) = (on.sqrMagnitude > 1e-6f ? on : Vector3.ProjectOnPlane(Vector3.down + Vector3.forward * 0.1f, shaft), 25);
                }
                (_m, _upper, _men, _menCount) = (m, arm._upper, arm._men, arm._menCount);
                (_outOfChest, _outOfHips) = (Quaternion.Inverse(chest), Quaternion.Inverse(m.Facing(Bone.Hips)) * m.Root.rotation);
                _hips = m.At(Bone.Hips);
                _up = m.At(Bone.Neck) - _hips;
                _tall = _up.magnitude;
                _up /= _tall;
                _shoulder = m.At(arm._upper);
                _l1 = (arm._m.Rest(arm._fore) - arm._m.Rest(arm._upper)).magnitude;
                _l2 = (arm._m.Rest(arm._hand) - arm._m.Rest(arm._fore)).magnitude;
                _liked = wish.Elbow.normalized;
                _round = Vector3.ProjectOnPlane(_wish.Round, shaft).normalized;
                _over = Vector3.Cross(shaft, _round);
            }

            /// <summary>The thumb: along the shaft as near as the hand lets it.</summary>
            public Vector3 Thumb(Vector3 long_) => Vector3.ProjectOnPlane(_shaft, long_).normalized;

            public Vector3 OutOfChest(Vector3 v) => _outOfChest * v;

            /// <summary>Bring a hold back to one that is possible: the shaft within the palm, the elbow square to the arm's line.</summary>
            public (Vector3, Vector3) Fit(Vector3 long_, Vector3 bend)
            {
                var out_ = Vector3.ProjectOnPlane(long_, _shaft);
                out_ = out_.sqrMagnitude > 1e-6f ? Vector3.RotateTowards(_round, out_.normalized, _wish.Give * Mathf.Deg2Rad, 0) : _round;
                var s = Mathf.Clamp(Vector3.Angle(long_, _shaft), SlantLeast, SlantMost) * Mathf.Deg2Rad;
                long_ = _shaft * Mathf.Cos(s) + out_ * Mathf.Sin(s);
                var line = Grip - long_ * Palm - _shoulder;
                bend = Vector3.ProjectOnPlane(bend, line);
                if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(_liked, line);
                return (long_, bend.normalized);
            }

            public Vector3 Swing(Vector3 long_, Vector3 bend, float by) => Quaternion.AngleAxis(by, Grip - long_ * Palm - _shoulder) * bend;

            public const int Tries = 12 * 8 * 2;

            /// <summary>One of a spread of holds that covers them all, numbered.</summary>
            public (Vector3, Vector3) Try(int k)
            {
                k = (int)((uint)(k * 77) % Tries);
                float round = (k % 12 / 5.5f - 1) * _wish.Give * Mathf.Deg2Rad, slant = (k / 96 == 0 ? 60 : 85) * Mathf.Deg2Rad;
                var out_ = _round * Mathf.Cos(round) + _over * Mathf.Sin(round);
                var long_ = _shaft * Mathf.Cos(slant) + out_ * Mathf.Sin(slant);
                var (l, b) = Fit(long_, _liked);
                return (l, Swing(l, b, k / 12 % 8 * 45));
            }

            private float Off(float len) => (_l1 * _l1 - _l2 * _l2 + len * len) / (2 * len);

            private (Vector3 elbow, Vector3 wrist, float short_) Bones(Vector3 long_, Vector3 bend)
            {
                var d = Grip - long_ * Palm - _shoulder;
                var far = d.magnitude;
                var len = Mathf.Clamp(far, 0.05f, (_l1 + _l2) * 0.998f);
                var (dir, along) = (d / Mathf.Max(1e-4f, far), Off(len));
                return (_shoulder + dir * along + bend * Mathf.Sqrt(Mathf.Max(0, _l1 * _l1 - along * along)), _shoulder + dir * len, far - len);
            }

            /// <summary>How far the forearm is turned (palm down is more), and the wrist bent, toward the palm or back and toward the thumb or the little finger.</summary>
            private (float twist, float flex, float slant) Angles(Vector3 long_, Vector3 bend, Vector3 fore)
            {
                var thumb = Thumb(long_);
                // Thumb up with the elbow bent is neither palm up nor down.
                var turned = Quaternion.FromToRotation(long_, fore) * thumb;
                var twist = _side * Vector3.SignedAngle(Vector3.ProjectOnPlane(-bend, fore), turned, fore);
                var straight = Vector3.Dot(fore, long_);
                float Lean(Vector3 v) => Mathf.Atan2(Vector3.Dot(fore, v), straight) * Mathf.Rad2Deg;
                return (twist, Lean(Vector3.Cross(long_, thumb)), Lean(thumb));
            }

            /// <summary>How deep a place on the arm is in his body, metres. His sweater is an oval tube from his hips to his neck, and a sleeve lies against it: cloth and padding give a little.</summary>
            private float Inside(Vector3 at)
            {
                var v = at - _hips;
                var h = Vector3.Dot(v, _up);
                if (h < -0.14f || h > _tall - 0.06f) return 0;
                v = (h > 0.5f * _tall ? _outOfChest : _outOfHips) * (v - _up * h);
                var e = Mathf.Sqrt(Sq(v.x / 0.260f) + Sq((v.z - 0.01f) / 0.205f));
                return e < 1 ? (1 - e) * 0.205f : 0;
            }

            private static float Sq(float x) => x * x;
            private static float Past(float x, float free, float per) => Sq(Mathf.Max(0, x - free) / per);

            public float Cost(Vector3 long_, Vector3 bend)
            {
                var (elbow, wrist, short_) = Bones(long_, bend);
                var fore = (wrist - elbow).normalized;
                var (twist, flex, slant) = Angles(long_, bend, fore);
                var cost = 0.15f * Sq(twist / 60) + Past(Mathf.Abs(twist), TwistEasy, 28) + 8 * Past(Mathf.Abs(twist), TwistMost - 6, 10);
                cost += 0.2f * Sq(flex / 40) + Past(Mathf.Abs(flex), WristEasy, 18) + 4 * Past(Mathf.Abs(flex), WristMost - 6, 10);
                // Toward the little finger a wrist gives a good deal; toward the thumb hardly at all.
                cost += Past(slant, 14, 14) + 1.3f * Past(-slant, 6, 10);
                cost += 0.25f * Sq((Vector3.Angle(long_, _shaft) - SlantLiked) / 22);
                cost += 60 * Mathf.Max(0, short_ - 0.004f);
                // The elbow: near where he likes it, out of his ribs, and below his shoulder unless the hands are up there too.
                var out_ = (elbow - _shoulder - Vector3.Project(elbow - _shoulder, wrist - _shoulder)).magnitude;
                cost += 2.6f * (1 + _wish.Firm) * Sq(1 - Vector3.Dot(bend, _liked)) * Mathf.Clamp01(out_ / 0.12f);
                // A shoulder only turns so far, whatever would suit the hand.
                cost += Sq(_m.Shoulder(_upper, elbow - _shoulder, bend, _outOfChest) / 7);
                // All of the arm stays out of his body, not only the elbow: across him it goes round in front.
                cost += 900 * (Sq(0.7f * Inside(Vector3.Lerp(_shoulder, elbow, 0.8f))) + Sq(Inside(elbow)) + Sq(Inside(Vector3.Lerp(elbow, wrist, 0.35f))) + Sq(Inside(Vector3.Lerp(elbow, wrist, 0.7f))) + Sq(Inside(wrist)));
                // And out of anybody beside him.
                for (var n = 0; n < _menCount; n++)
                    if (!_men![n].Shin) cost += 500 * (Sq(_men[n].Deep(elbow)) + Sq(_men[n].Deep(Vector3.Lerp(elbow, wrist, 0.5f))) + Sq(_men[n].Deep(Vector3.Lerp(_shoulder, elbow, 0.6f))));
                cost += 1.2f * Past(elbow.y - Mathf.Max(_shoulder.y, wrist.y - 0.05f), 0, 0.06f);
                cost += 0.5f * Sq(Vector3.Angle(Vector3.ProjectOnPlane(long_, _shaft), _round) / 30);
                return cost;
            }
        }
    }
}
