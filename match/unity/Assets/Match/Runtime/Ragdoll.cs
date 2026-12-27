#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A man off his feet (stage 15.10): his joints as weights held together by his bones, thrown by the knock the match
    /// gave him, sliding on the ice and stopped by the boards. It works in his own space, which moves with where the match has
    /// him, so his middle stays there whatever his arms and legs do. It's stepped at a fixed rate from the frames alone, so a
    /// replay or slow motion looks the same, and nothing in the match depends on it.
    /// </summary>
    public sealed class Ragdoll
    {
        // The joints. Left is even in each pair, right is odd.
        private const int Shoulder = 0, Hip = 2, Elbow = 4, Hand = 6, Knee = 8, Foot = 10, Head = 12, Heel = 13, Count = 14;
        private static readonly float[] Mass = { 15, 15, 16, 16, 3, 3, 2, 2, 7, 7, 4.5f, 4.5f, 6.5f, 0.6f };
        /// <summary>How thick he is at each joint: how near the ice it gets.</summary>
        private static readonly float[] Thick = { 0.17f, 0.17f, 0.16f, 0.16f, 0.08f, 0.08f, 0.07f, 0.07f, 0.10f, 0.10f, 0.10f, 0.10f, 0.15f, 0.045f };
        private const float Rate = 1 / 120f;
        private const float Gravity = 9.81f;
        /// <summary>A sweater and pants on ice: slippery, but not as slippery as steel.</summary>
        private const float Friction = 0.16f;

        private readonly Vector3[] _at = new Vector3[Count], _was = new Vector3[Count];
        private readonly float[,] _far = new float[Count, Count];
        private Vector3 _velocity;
        private float _left, _tone;
        private int _topHand;

        public bool Live { get; private set; }
        /// <summary>How far his joints are from the lengths of his bones, at worst (for tests), and how low his head and hips are.</summary>
        public float Stretch { get; private set; }
        public float HeadHeight => _at[Head].y;
        public float HipHeight => (_at[Hip].y + _at[Hip + 1].y) / 2;
        public Vector3 Middle => (_at[Shoulder] + _at[Shoulder + 1] + _at[Hip] + _at[Hip + 1]) / 4;

        public void Drop() => Live = false;

        /// <summary>Let go of him as he is now.</summary>
        /// <param name="push">The change of velocity of the knock, m/s, in his space; his feet lag it and his shoulders lead it.</param>
        /// <param name="tone">0 to 1: how much fight there is left in him. A man who only lost his feet draws his arms and legs in; a flattened one doesn't.</param>
        public void Launch(PlayerModel m, Vector3 heel, int topHand, Vector3 velocity, Vector3 push, float lift, float spin, float tone)
        {
            _topHand = topHand;
            for (var k = 0; k < 2; k++)
            {
                _at[Shoulder + k] = m.At(k == 0 ? Bone.UpperArmL : Bone.UpperArmR);
                _at[Elbow + k] = m.At(k == 0 ? Bone.ForearmL : Bone.ForearmR);
                _at[Hand + k] = m.At(k == 0 ? Bone.HandL : Bone.HandR);
                _at[Hip + k] = m.At(k == 0 ? Bone.ThighL : Bone.ThighR);
                _at[Knee + k] = m.At(k == 0 ? Bone.ShinL : Bone.ShinR);
                _at[Foot + k] = m.At(k == 0 ? Bone.FootL : Bone.FootR);
            }
            _at[Head] = m.At(Bone.Head) + (m.At(Bone.Head) - m.At(Bone.Neck)).normalized * 0.10f;
            _at[Heel] = heel;
            // Bones are as long as they are in the model; the trunk and head keep the shape they have standing.
            float L(Bone a, Bone b) => (m.Rest(a) - m.Rest(b)).magnitude;
            for (var k = 0; k < 2; k++)
            {
                Set(Shoulder + k, Elbow + k, L(Bone.UpperArmL, Bone.ForearmL));
                Set(Elbow + k, Hand + k, L(Bone.ForearmL, Bone.HandL));
                Set(Hip + k, Knee + k, L(Bone.ThighL, Bone.ShinL));
                Set(Knee + k, Foot + k, L(Bone.ShinL, Bone.FootL));
                Set(Shoulder + k, Hip + k, L(Bone.UpperArmL, Bone.ThighL));
                Set(Shoulder + k, Hip + 1 - k, L(Bone.UpperArmL, Bone.ThighR));
                Set(Shoulder + k, Head, (m.Rest(Bone.UpperArmL) - m.Rest(Bone.Head) - Vector3.up * 0.10f).magnitude);
                Set(Hip + k, Head, (m.Rest(Bone.ThighL) - m.Rest(Bone.Head) - Vector3.up * 0.10f).magnitude);
            }
            Set(Shoulder, Shoulder + 1, L(Bone.UpperArmL, Bone.UpperArmR));
            Set(Hip, Hip + 1, L(Bone.ThighL, Bone.ThighR));
            Set(Hand + topHand, Heel, Mathf.Clamp((_at[Hand + topHand] - heel).magnitude, 0.5f, SkaterMotion.StickLength));

            float all = 0, mean = 0;
            var share = new float[Count];
            for (var j = 0; j < Count; j++)
            {
                share[j] = Mathf.Lerp(0.30f, 1.6f, _at[j].y / 1.45f);
                all += Mass[j];
                mean += Mass[j] * share[j];
            }
            mean /= all;
            var middle = Middle;
            for (var j = 0; j < Count; j++)
            {
                var v = push * (share[j] / mean - 1) + Vector3.up * lift * (0.7f + 0.3f * share[j]);
                v += Vector3.Cross(Vector3.up * -spin, new Vector3(_at[j].x - middle.x, 0, _at[j].z - middle.z));
                _was[j] = _at[j] - v * Rate;
            }
            (_velocity, _left, _tone, Live) = (velocity, 0, tone, true);
        }

        private void Set(int a, int b, float far) => _far[a, b] = _far[b, a] = far;

        /// <param name="velocity">Where the match is taking him, m/s in his space. What it changes by, his body has to catch up with.</param>
        /// <param name="wall">Out from the boards, in his space, and how far off they are.</param>
        public void Step(Vector3 velocity, Vector3 wall, float off, float dt)
        {
            if (!Live) return;
            var change = velocity - _velocity;
            _velocity = velocity;
            for (var j = 0; j < Count; j++) _was[j] += change * Rate;
            _left += Mathf.Min(dt, 0.1f);
            while (_left >= Rate)
            {
                _left -= Rate;
                Move(wall, off);
            }
        }

        private void Move(Vector3 wall, float off)
        {
            // Where his weight is, against where the match has him: the whole of him is drawn back over it.
            Vector3 centre = Vector3.zero, going = Vector3.zero;
            float all = 0;
            for (var j = 0; j < Heel; j++)
            {
                centre += _at[j] * Mass[j];
                going += (_at[j] - _was[j]) / Rate * Mass[j];
                all += Mass[j];
            }
            centre /= all;
            going /= all;
            var back = -centre * 26 - going * 8;
            back.y = 0;
            var air = Mathf.Exp(-(0.5f + 3.2f * _tone) * Rate);
            for (var j = 0; j < Count; j++)
            {
                var v = (_at[j] - _was[j]) / Rate;
                // His limbs work against each other, not against the air: only what differs from the rest of him dies away.
                v = going + (v - going) * air + (back + Vector3.down * Gravity) * Rate;
                if (v.sqrMagnitude > 196) v = v.normalized * 14;
                _was[j] = _at[j];
                _at[j] += v * Rate;
            }
            Vector3 front = Front(Hip), chest = Front(Shoulder);
            for (var pass = 0; pass < 10; pass++)
            {
                for (var k = 0; k < 2; k++)
                {
                    Hold(Shoulder + k, Elbow + k, 1);
                    Hold(Elbow + k, Hand + k, 1);
                    Hold(Hip + k, Knee + k, 1);
                    Hold(Knee + k, Foot + k, 1);
                    Hold(Shoulder + k, Hip + k, 0.9f);
                    Hold(Shoulder + k, Hip + 1 - k, 0.35f); // he twists at the waist
                    Hold(Shoulder + k, Head, 0.9f);
                    Hold(Hip + k, Head, 0.12f); // and his neck and back give
                    Bend(Hip + k, Knee + k, Foot + k, front, 0.02f);
                    Bend(Shoulder + k, Elbow + k, Hand + k, -chest, 0.02f);
                    Apart(Hip + k, Foot + k, 0.36f);
                    Apart(Shoulder + k, Hand + k, 0.24f);
                    Apart(Hand + k, Hip + k, 0.20f);
                    Apart(Hand + k, Head, 0.24f);
                    Apart(Knee + k, Shoulder + k, 0.42f);
                    Apart(Elbow + k, Hip + 1 - k, 0.26f);
                    if (_tone > 0)
                    {
                        Draw(Hip + k, Foot + k, 0.62f, 0.02f * _tone);
                        Draw(Shoulder + k, Hand + k, 0.44f, 0.02f * _tone);
                    }
                }
                Hold(Shoulder, Shoulder + 1, 1);
                Hold(Hip, Hip + 1, 1);
                Apart(Knee, Knee + 1, 0.20f);
                Apart(Foot, Foot + 1, 0.19f);
                Hold(Hand + _topHand, Heel, 1);
                for (var j = 0; j < Count; j++)
                {
                    if (_at[j].y < Thick[j]) _at[j].y = Thick[j];
                    var into = Vector3.Dot(_at[j], wall) + off - Thick[j];
                    if (into < 0) _at[j] -= wall * into;
                }
            }
            // An arm caught between him and the boards folds; it doesn't squash.
            for (var k = 0; k < 2; k++)
            {
                Rigid(Shoulder + k, Elbow + k);
                Rigid(Elbow + k, Hand + k);
            }
            Stretch = 0;
            for (var j = 0; j < Count; j++)
            {
                if (_at[j].y > Thick[j] + 0.004f) continue;
                // On the ice: it stops falling, and drags by how hard it's pressed down.
                var v = (_at[j] - _was[j]) / Rate;
                var press = Mathf.Max(0, -(v.y)) + Gravity * Rate * 2;
                var slide = v + _velocity;
                slide.y = 0;
                var drag = Mathf.Min(slide.magnitude, Friction * press);
                v -= slide.normalized * drag;
                v.y = Mathf.Clamp(v.y, 0, 0.6f);
                _was[j] = _at[j] - v * Rate;
            }
            for (var k = 0; k < 2; k++)
            {
                Check(Shoulder + k, Elbow + k);
                Check(Elbow + k, Hand + k);
                Check(Hip + k, Knee + k);
                Check(Knee + k, Foot + k);
            }
        }

        /// <summary>What's left wrong with a bone's length after all that is put right at its far end, without making it go any faster.</summary>
        private void Rigid(int a, int b)
        {
            var d = _at[b] - _at[a];
            var len = d.magnitude;
            if (Mathf.Abs(len - _far[a, b]) < 0.03f) return;
            var to = _at[a] + (len > 1e-3f ? d / len : Vector3.down) * _far[a, b];
            if (to.y < Thick[b])
            {
                // Down on the ice it lies out along it.
                var drop = Mathf.Min(_at[a].y - Thick[b], _far[a, b]);
                var out_ = new Vector3(d.x, 0, d.z);
                out_ = out_.sqrMagnitude > 1e-6f ? out_.normalized : Vector3.forward;
                to = _at[a] + out_ * Mathf.Sqrt(Mathf.Max(0, _far[a, b] * _far[a, b] - drop * drop)) + Vector3.down * drop;
            }
            _was[b] += to - _at[b];
            _at[b] = to;
        }

        private void Check(int a, int b) => Stretch = Mathf.Max(Stretch, Mathf.Abs((_at[a] - _at[b]).magnitude - _far[a, b]));

        /// <summary>Which way his front is at his hips or his shoulders.</summary>
        private Vector3 Front(int pair)
        {
            var up = (_at[Shoulder] + _at[Shoulder + 1] - _at[Hip] - _at[Hip + 1]) * 0.5f;
            var f = Vector3.Cross(_at[pair + 1] - _at[pair], up);
            return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
        }

        private void Pull(int a, int b, float want, float stiff)
        {
            var d = _at[b] - _at[a];
            var len = d.magnitude;
            if (len < 1e-5f) return;
            float wa = 1 / Mass[a], wb = 1 / Mass[b];
            d *= (len - want) / len * stiff / (wa + wb);
            _at[a] += d * wa;
            _at[b] -= d * wb;
        }

        private void Hold(int a, int b, float stiff) => Pull(a, b, _far[a, b], stiff);

        private void Apart(int a, int b, float least)
        {
            if ((_at[a] - _at[b]).sqrMagnitude < least * least) Pull(a, b, least, 0.8f);
        }

        private void Draw(int a, int b, float most, float how)
        {
            if ((_at[a] - _at[b]).sqrMagnitude > most * most) Pull(a, b, most, how);
        }

        /// <summary>A knee or an elbow only bends one way: its middle stays on the <paramref name="side"/> side of the line through its ends.</summary>
        private void Bend(int a, int mid, int b, Vector3 side, float least)
        {
            var line = _at[b] - _at[a];
            var across = Vector3.ProjectOnPlane(side, line);
            if (across.sqrMagnitude < 0.04f) return; // the limb points along it: no telling
            across.Normalize();
            var off = Vector3.Dot(_at[mid] - _at[a], across) - least;
            if (off >= 0) return;
            var fix = across * (-off * 0.5f);
            _at[mid] += fix;
            _at[a] -= fix * 0.3f;
            _at[b] -= fix * 0.5f;
        }

        // ---- putting the model in it ----

        public Vector3 HeelAt => _at[Heel];
        public Vector3 HandAt(int k) => _at[Hand + k];
        public Vector3 ElbowOut(int k) => Out(Shoulder + k, Elbow + k, Hand + k, -Front(Shoulder));

        private Vector3 Out(int a, int mid, int b, Vector3 otherwise)
        {
            var o = Vector3.ProjectOnPlane(_at[mid] - _at[a], _at[b] - _at[a]);
            return o.sqrMagnitude > 4e-4f ? o.normalized : (o * 30 + otherwise).normalized;
        }

        /// <summary>
        /// His joints only go so far (<see cref="Joints"/>), and the weights know nothing of that: where the body they're in had to
        /// stop short of them, they come back to it, without going any faster for it.
        /// </summary>
        public void Settle(PlayerModel m, float dt)
        {
            var by = 1 - Mathf.Exp(-25 * dt);
            void To(int j, Bone b)
            {
                var move = (m.At(b) - _at[j]) * by;
                if (_at[j].y + move.y < Thick[j]) move.y = Mathf.Max(0, Thick[j] - _at[j].y);
                _at[j] += move;
                _was[j] += move;
            }
            for (var k = 0; k < 2; k++)
            {
                To(Shoulder + k, k == 0 ? Bone.UpperArmL : Bone.UpperArmR);
                To(Elbow + k, k == 0 ? Bone.ForearmL : Bone.ForearmR);
                if (k != _topHand) To(Hand + k, k == 0 ? Bone.HandL : Bone.HandR);
                To(Knee + k, k == 0 ? Bone.ShinL : Bone.ShinR);
                To(Foot + k, k == 0 ? Bone.FootL : Bone.FootR);
            }
        }

        /// <summary>His trunk, head and legs.</summary>
        public void Pose(PlayerModel m)
        {
            Vector3 hips = (_at[Hip] + _at[Hip + 1]) / 2, chest = (_at[Shoulder] + _at[Shoulder + 1]) / 2;
            var up = (chest - hips).normalized;
            Vector3 low = Front(Hip), high = Front(Shoulder);
            Quaternion hipTurn = Quaternion.LookRotation(low, up), chestTurn = Quaternion.LookRotation(high, up);
            m.Turn(Bone.Hips, hipTurn);
            m.MoveHips(hips + hipTurn * (m.Rest(Bone.Hips) - (m.Rest(Bone.ThighL) + m.Rest(Bone.ThighR)) / 2));
            m.Turn(Bone.Spine, Quaternion.Slerp(hipTurn, chestTurn, 0.5f));
            m.Turn(Bone.Chest, chestTurn);
            var crown = _at[Head] - m.At(Bone.Neck);
            var nod = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(up, crown.normalized), 50);
            m.Turn(Bone.Neck, Quaternion.Slerp(Quaternion.identity, nod, 0.5f) * chestTurn);
            m.Turn(Bone.Head, nod * chestTurn);
            m.Turn(Bone.ShoulderL, chestTurn);
            m.Turn(Bone.ShoulderR, chestTurn);
            for (var k = 0; k < 2; k++)
            {
                var knee = Out(Hip + k, Knee + k, Foot + k, low);
                m.Reach(k == 0 ? Bone.ThighL : Bone.ThighR, k == 0 ? Bone.ShinL : Bone.ShinR, k == 0 ? Bone.FootL : Bone.FootR, _at[Foot + k], knee);
                // The boot follows the shin, toe dropped a little.
                var shin = Quaternion.Inverse(m.Root.rotation) * m.Facing(k == 0 ? Bone.ShinL : Bone.ShinR);
                m.Turn(k == 0 ? Bone.FootL : Bone.FootR, shin * Quaternion.Euler(18, 0, 0));
            }
        }

        private static readonly (Bone, float)[] Skin =
        {
            (Bone.ShinL, 0.07f), (Bone.ShinR, 0.07f), (Bone.FootL, 0.06f), (Bone.FootR, 0.06f), (Bone.HandL, 0.04f), (Bone.HandR, 0.04f),
            (Bone.ForearmL, 0.05f), (Bone.ForearmR, 0.05f), (Bone.Hips, 0.12f), (Bone.Chest, 0.12f), (Bone.Head, 0.08f),
        };

        /// <summary>Whatever his joints made of it, none of him is under the ice or through the boards: returns how far he had to be moved.</summary>
        public Vector3 Surface(PlayerModel m, Vector3 wall, float off)
        {
            float under = 0, through = 0;
            foreach (var (bone, thick) in Skin)
            {
                var at = m.At(bone);
                under = Mathf.Max(under, thick - at.y);
                if (wall != Vector3.zero) through = Mathf.Max(through, thick - off - Vector3.Dot(at, wall));
            }
            var by = Vector3.up * under + wall * through;
            if (by != Vector3.zero) m.MoveHips(m.At(Bone.Hips) + by);
            return by;
        }
    }
}
