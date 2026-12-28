#nullable enable
using HockeyGM.Match.Sim;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>What a man is doing in a fight, in his own space: the match's <see cref="Fighter"/>, and where the other man is.</summary>
    public struct Fists
    {
        /// <summary>His gloves are off (from there on), and it's over: his hands come down.</summary>
        public bool On, Over;
        /// <summary>He punches with his left.</summary>
        public bool Lefty;
        /// <summary>The other man's sweater, where a hand takes hold of it on his punching side and on the other, and his face.</summary>
        public Vector3 Sweater, Far, Face;
        /// <summary>0 to 1: his hold on it, and how far his chin is tucked in.</summary>
        public float Hold, Tuck;
        /// <summary>The punch, and how far through it he is: 0 to 1 back, to 2 through, to 3 home.</summary>
        public ActionKind Punch;
        public float At;
        /// <summary>0 to 1: how badly he has just been caught.</summary>
        public float Rocked;
        /// <summary>Toward the other man or away from him, -1 to 1, and how steady he is, 1 down to 0.</summary>
        public float Push, Balance;
    }

    /// <summary>
    /// Two men with their gloves off (docs/fighting-plan.md). One hand has a fistful of the other's sweater at the shoulder and the
    /// other punches, from beside the ear and over the top or from the hip and up; the trunk winds and unwinds behind it. A man in trouble
    /// puts his chin on his chest and holds on with both. They stand up to it, a foot ahead and a foot behind, knees soft.
    /// </summary>
    public sealed partial class SkaterMotion
    {
        /// <summary>How much of his arms the fight has, and where each hand is (his own space), how fast it's going, and how he was hit last.</summary>
        private float _fists, _rocked, _guard;
        private readonly Vector3[] _fist = new Vector3[2], _fisting = new Vector3[2];
        private readonly Quaternion[] _fistTurn = new Quaternion[2];

        /// <summary>The quickest a fist goes, m/s past his own body: a hard overhand is about nine.</summary>
        private const float FistSpeed = 10;

        /// <summary>Before anything else: with his gloves off, there's no stick to look after.</summary>
        private void Squared(ref MotionInput i, float dt)
        {
            if (!i.Fists.On)
            {
                _fists = 0;
                return;
            }
            var f = i.Fists;
            i.Blade = new Vector3(0, 0, 1);
            (i.HandOff, i.Reaching, i.Carrying, i.Cocked, i.Hustle) = (0, false, false, false, false);
            i.Watch = f.Over ? i.Watch : f.Face;
            if (f.Rocked > _rocked + 0.05f && !i.Down)
            {
                // His head goes and the rest of him after it.
                var hard = f.Rocked - _rocked;
                _shoved += new Vector3(f.Lefty ? 0.35f : -0.35f, 0, -1) * (0.9f + 1.4f * hard);
                _wrung += (f.Lefty ? 1 : -1) * (60 + 90 * hard);
            }
            _rocked = f.Rocked;
        }

        /// <summary>
        /// The match has a punch go through in a couple of ticks. An arm takes longer than that to get there, so it leaves early, to be there as it lands:
        /// how far back it is, and how far out, 0 to 1 each.
        /// </summary>
        private static (float Back, float Out) Thrown(in Fists f)
        {
            const float Leaves = 0.55f;
            var s = CoreMatch.Swing(f.Punch);
            var early = (1 - Leaves) * (float)s.Back;
            var all = early + 0.5f * (float)s.Through;
            var gone = f.At < Leaves ? 0 : f.At < 1 ? (f.At - Leaves) * (float)s.Back : early + (f.At - 1) * (float)s.Through;
            return (Mathf.SmoothStep(0, 1, f.At / Leaves), Mathf.Clamp01(gone / all));
        }

        /// <summary>What a fight does to his trunk.</summary>
        private Upper Squared(in Fists f)
        {
            // Turned to his punching side, less the more he has thrown; a tuck brings him down behind his shoulder.
            var right = f.Lefty ? -1f : 1f;
            float turn = 14, pitch = 5, dip = 0, lunge = 0.03f;
            if (f.Punch != ActionKind.None)
            {
                var over = f.Punch == ActionKind.Overhand;
                var (back, through) = over ? (34f, -30f) : (24f, -22f);
                var (wound, out_) = Thrown(f);
                var gone = Mathf.SmoothStep(0, 1, out_);
                var home = Mathf.SmoothStep(0, 1, f.At - 2);
                turn = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(14, back, wound), through, gone), 14, home);
                pitch += over ? Mathf.Lerp(-3 * wound, 9, gone) * (1 - home) : Mathf.Lerp(6 * wound, -3, gone) * (1 - home);
                dip += over ? 0 : 0.045f * wound * (1 - gone);
                lunge = 0.03f + 0.09f * gone * (1 - home);
            }
            pitch += 17 * f.Tuck - 6 * Mathf.Clamp01(-f.Push) + 6 * Mathf.Clamp01(f.Push);
            lunge -= 0.05f * Mathf.Clamp01(-f.Push);
            dip += 0.02f * f.Tuck + 0.03f * (1 - f.Balance);
            if (f.Over) (turn, pitch, dip, lunge) = (0, 2, 0, 0);
            return U(-_hand * right * turn, pitch, dip, lunge, 0);
        }

        /// <summary>His arms in a fight.</summary>
        private void FistsUp(in MotionInput i, Quaternion chest)
        {
            var f = i.Fists;
            var dt = Mathf.Max(i.Dt, 1 / 240f);
            var fresh = _fists <= 0;
            _fists = Mathf.MoveTowards(_fists, 1, i.Dt / 0.35f);
            _guard = Mathf.MoveTowards(_guard, f.Over ? 0 : 1, i.Dt / 0.45f);
            var turn = Quaternion.Slerp(Quaternion.identity, chest, 0.75f);
            var home = Quaternion.Inverse(_m.Root.rotation);
            for (var k = 0; k < 2; k++)
            {
                var side = k == 0 ? -1f : 1f;
                var (arm, fore, hand) = k == 0 ? (Bone.UpperArmL, Bone.ForearmL, Bone.HandL) : (Bone.UpperArmR, Bone.ForearmR, Bone.HandR);
                var shoulder = _m.At(arm);
                var punches = side > 0 != f.Lefty;
                var hanging = shoulder + turn * new Vector3(side * 0.13f, -0.51f, 0.08f);
                // Up in front of his chin, elbow down.
                var up = shoulder + turn * new Vector3(-side * 0.05f, -0.03f + 0.05f * f.Tuck, 0.30f);
                var at = Vector3.Lerp(hanging, up, Mathf.SmoothStep(0, 1, _guard));
                var pole = new Vector3(side * 0.55f, -1, -0.25f);
                var quick = 15f;
                if (!f.Over && !punches) at = Vector3.Lerp(at, f.Sweater, Mathf.SmoothStep(0, 1, f.Hold));
                else if (!f.Over && f.Punch == ActionKind.None)
                    at = Vector3.Lerp(at, f.Far, Mathf.SmoothStep(0, 1, f.Tuck) * Mathf.SmoothStep(0, 1, f.Hold)); // tying him up with both
                else if (!f.Over)
                {
                    var over = f.Punch == ActionKind.Overhand;
                    var back = shoulder + turn * (over ? new Vector3(side * 0.20f, 0.10f, 0.05f) : new Vector3(side * 0.09f, -0.40f, 0.12f));
                    // Knuckles to his cheek or under his chin, not into his head.
                    var way = f.Face - shoulder;
                    var hit = shoulder + way.normalized * Mathf.Max(0.2f, way.magnitude - 0.20f) + (over ? Vector3.zero : Vector3.down * 0.07f);
                    // Over the top it comes round and down; from underneath, straight up in front of him.
                    var middle = Vector3.Lerp(back, hit, 0.5f) + (over ? turn * new Vector3(side * 0.11f, 0.09f, 0) : turn * new Vector3(0, -0.10f, 0.06f));
                    var past = hit + turn * (over ? new Vector3(-side * 0.13f, -0.13f, 0.02f) : new Vector3(-side * 0.04f, 0.13f, -0.04f));
                    var (wound, q) = Thrown(f);
                    if (q <= 0) at = Vector3.Lerp(up, back, wound);
                    else if (f.At < 1.5f)
                    {
                        q *= q * (1.6f - 0.6f * q); // slow away, quick there
                        at = Vector3.Lerp(Vector3.Lerp(back, middle, q), Vector3.Lerp(middle, hit, q), q);
                    }
                    else if (f.At < 2) at = Vector3.Lerp(hit, past, (f.At - 1.5f) * 2);
                    else at = Vector3.Lerp(past, up, Mathf.SmoothStep(0, 1, f.At - 2));
                    if (over) pole = new Vector3(side * 1.0f, -0.25f, -0.35f); // the elbow comes up behind it
                    quick = 60;
                }
                if (fresh) (_fist[k], _fisting[k], _fistTurn[k]) = (_looseAt is Vector3 loose && k == (_hand > 0 ? 0 : 1) ? loose : _m.At(hand), Vector3.zero, home * _m.Facing(hand));
                // It's there in no time when he throws it, but it always goes there.
                _fist[k] = Vector3.SmoothDamp(_fist[k], at, ref _fisting[k], 1 / quick, FistSpeed, dt);
                var got = _m.Reach(arm, fore, hand, _fist[k], pole);
                if ((got - _fist[k]).sqrMagnitude > 0.0025f) _fist[k] = got;
                // In line with the forearm; the punching hand rolls over so its knuckles land flat, a hold is thumb up.
                var roll = punches && f.Punch != ActionKind.None ? side * (f.Punch == ActionKind.Overhand ? -40 : 35) * Mathf.Clamp01(1.5f - Mathf.Abs(f.At - 1.5f)) : 0;
                var along = home * _m.Facing(fore);
                var want = Quaternion.AngleAxis(roll, along * _m.Along(hand)) * along;
                _fistTurn[k] = Quaternion.Slerp(_fistTurn[k], want, 1 - Mathf.Exp(-22 * dt));
                _m.Turn(hand, _fistTurn[k]);
            }
            _looseAt = null;
            _held = _lowAt = null;
            foreach (var a in _arms) a.Forget();
        }
    }
}
