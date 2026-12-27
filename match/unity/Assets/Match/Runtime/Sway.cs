#nullable enable
using System;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// What hangs from a man's head: long hair, or a big beard. A few guide locks stand for all of it, each a short chain of weights
    /// that can bend but not stretch, and every strand goes with the two it's between. Each weight is drawn back to how the hair was
    /// combed, lags when he starts, swings on when he stops, streams in the wind of his skating, and never goes into him.
    ///
    /// The chains are followed from the root down, each link put straight back to its length, and what that took from a weight is given
    /// back to the one above it (Müller, Kim and Chentanez, "Fast Simulation of Inextensible Hair and Fur", 2012): a single pass is
    /// always the right length, however hard he's hit, so there's nothing to go unstable.
    /// </summary>
    internal sealed class Sway
    {
        private const float Drag = 5.5f, Wind = 1.1f, GiveBack = 0.9f, Step = 1 / 90f, Skin = 0.004f;
        private const int Most = 8;

        /// <summary>Where the locks hang from and how: each the weights of one, from its root, on the resting man.</summary>
        private static readonly Vector3[][] Behind = Round(new[] { -82f, -128f, 180f, 128f, 82f }, new[] { (1.712f, 0.086f), (1.652f, 0.090f), (1.588f, 0.108f), (1.518f, 0.128f) });
        private static readonly Vector3[][] Below =
        {
            new[] { new Vector3(-0.034f, 1.660f, 0.076f), new Vector3(-0.034f, 1.612f, 0.094f), new Vector3(-0.030f, 1.560f, 0.104f), new Vector3(-0.024f, 1.500f, 0.104f) },
            new[] { new Vector3(0, 1.656f, 0.090f), new Vector3(0, 1.606f, 0.108f), new Vector3(0, 1.552f, 0.116f), new Vector3(0, 1.490f, 0.114f) },
            new[] { new Vector3(0.034f, 1.660f, 0.076f), new Vector3(0.034f, 1.612f, 0.094f), new Vector3(0.030f, 1.560f, 0.104f), new Vector3(0.024f, 1.500f, 0.104f) },
        };

        private static Vector3[][] Round(float[] turns, (float Up, float Out)[] at) => Array.ConvertAll(turns, t =>
            Array.ConvertAll(at, a => new Vector3(Mathf.Sin(t * Mathf.Deg2Rad) * a.Out, a.Up, Mathf.Cos(t * Mathf.Deg2Rad) * a.Out - 0.008f)));

        private readonly Transform _root, _head, _chest;
        private readonly Quaternion _headRest, _chestRest;
        private readonly Vector3 _headAt, _chestAt;
        private readonly Vector3[][] _rest;
        private readonly bool _beard;
        private readonly float _firm;
        private readonly Vector3[] _at, _speed, _goal, _last, _out;
        private bool _was;
        /// <summary>How far it hangs straight down, and not along his back: more when he sits still with his head up than when he's bent over his stick.</summary>
        public float Falls = Skating;
        public const float Skating = 0.22f;

        /// <summary>His head, and then a bone for each link of each lock.</summary>
        public readonly Transform[] Bones;

        /// <param name="headRest">From the resting man's own space to his head's, and the same for his chest.</param>
        /// <param name="firm">How strongly it goes back to how it was combed.</param>
        public Sway(Transform root, Transform head, Transform chest, Matrix4x4 headRest, Matrix4x4 chestRest, bool beard, float firm)
        {
            (_root, _head, _chest, _beard, _firm) = (root, head, chest, beard, firm);
            _rest = beard ? Below : Behind;
            (_headRest, _chestRest) = (headRest.rotation, chestRest.rotation); // (from the resting man to the bone)
            (_headAt, _chestAt) = (headRest.inverse.GetColumn(3), chestRest.inverse.GetColumn(3));
            var n = _rest.Length * _rest[0].Length;
            (_at, _speed, _goal, _last, _out) = (new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n]);
            var links = _rest[0].Length - 1;
            Bones = new Transform[1 + _rest.Length * links];
            Bones[0] = head;
            for (var c = 0; c < _rest.Length; c++)
                for (var k = 0; k < links; k++)
                {
                    var b = new GameObject(beard ? "Beard lock" : "Hair lock").transform;
                    // As it would lie if he held his head as he does now, and stood still.
                    var here = head.localToWorldMatrix * headRest;
                    b.SetPositionAndRotation(here.MultiplyPoint3x4(_rest[c][k]), here.rotation);
                    b.SetParent(head, true);
                    Bones[1 + c * links + k] = b;
                }
        }

        /// <summary>From the resting man's own space to each bone's, given his head's.</summary>
        public Matrix4x4[] Binds(Matrix4x4 head)
        {
            var links = _rest[0].Length - 1;
            var b = new Matrix4x4[Bones.Length];
            b[0] = head;
            for (var i = 1; i < b.Length; i++) b[i] = Matrix4x4.Translate(-_rest[(i - 1) / links][(i - 1) % links]);
            return b;
        }

        /// <summary>Which links a spot of the resting man's hair goes with.</summary>
        public BoneWeight On(Vector3 p)
        {
            var links = _rest[0].Length - 1;
            // Which two locks it's between.
            float across;
            if (_beard) across = Mathf.Clamp(p.x / 0.034f + 1, 0, _rest.Length - 1.001f);
            else
            {
                var turn = Mathf.Atan2(p.x, p.z + 0.008f) * Mathf.Rad2Deg; // 0 is his face, and the locks go from his left round the back
                var round = turn < 0 ? turn + 360 : turn;                  // 82 to 278
                across = round <= 82 ? 4 : round >= 278 ? 0 : round <= 128 ? 4 - (round - 82) / 46 : round <= 180 ? 3 - (round - 128) / 52 : round <= 232 ? 2 - (round - 180) / 52 : 1 - (round - 232) / 46;
                across = Mathf.Clamp(across, 0, _rest.Length - 1.001f);
            }
            var lock_ = (int)across;
            across -= lock_;
            // And how far down them.
            var (a, b) = (_rest[lock_], _rest[lock_ + 1]);
            float Y(int k) => Mathf.Lerp(a[k].y, b[k].y, across);
            var down = 0f;
            for (var k = 0; k < links; k++) down += Mathf.Clamp01((Y(k) - p.y) / (Y(k) - Y(k + 1)));
            var u = down - 0.5f;
            if (down <= 0) return new BoneWeight { boneIndex0 = 0, weight0 = 1 };
            var link = Mathf.FloorToInt(u);
            var f = u - link;
            var (up, low) = (link < 0 ? -1 : Mathf.Min(link, links - 1), Mathf.Min(link + 1, links - 1));
            int Bone(int c, int k) => 1 + c * links + k;
            if (up < 0) return new BoneWeight { boneIndex0 = 0, weight0 = 1 - f, boneIndex1 = Bone(lock_, low), weight1 = f * (1 - across), boneIndex2 = Bone(lock_ + 1, low), weight2 = f * across };
            return new BoneWeight
            {
                boneIndex0 = Bone(lock_, up), weight0 = (1 - f) * (1 - across), boneIndex1 = Bone(lock_ + 1, up), weight1 = (1 - f) * across,
                boneIndex2 = Bone(lock_, low), weight2 = f * (1 - across), boneIndex3 = Bone(lock_ + 1, low), weight3 = f * across,
            };
        }

        /// <summary>Nobody was looking: when somebody does, it starts from how it hangs.</summary>
        public void Forget() => _was = false;

        /// <summary>He has been posed: let it catch up by this long.</summary>
        public void Tick(float dt)
        {
            var (head, chest, size) = (_head.rotation * _headRest, _chest.rotation * _chestRest, _root.lossyScale.y);
            var (points, links) = (_rest[0].Length, _rest[0].Length - 1);
            // It lies on his chest and back however they lean, but turns with his chin: it slides across them.
            var up = chest * Vector3.up;
            var facing = Vector3.ProjectOnPlane(head * Vector3.forward, up);
            if (facing.sqrMagnitude > 0.05f) chest = Quaternion.Slerp(chest, Quaternion.LookRotation(facing, up), _beard ? 1 : 0.8f);
            var far = false;
            for (var c = 0; c < _rest.Length; c++)
                for (var k = 0; k < points; k++)
                {
                    var (i, r) = (c * points + k, _rest[c][k]);
                    // The lower it hangs the more it lies on his chest and back, and goes with them; and it hangs down, whichever way he leans.
                    var low = k == 0 ? 0 : 0.18f + 0.24f * k;
                    var with = _head.position + head * ((r - _headAt) * size);
                    if (k > 0)
                    {
                        with = Vector3.Lerp(with, _chest.position + chest * ((r - _chestAt) * size), low);
                        var above = _goal[i - 1];
                        var (long_, way) = (Vector3.Distance(r, _rest[c][k - 1]) * size, (with - above).normalized);
                        with = above + Vector3.Slerp(way, Vector3.down, Falls) * long_;
                    }
                    (_last[i], _goal[i]) = (_goal[i], with);
                    _out[i] = Quaternion.Slerp(head, chest, low) * (_beard ? new Vector3(0, 0, 1) : new Vector3(r.x, 0, r.z).normalized);
                    far |= (_goal[i] - _last[i]).sqrMagnitude > 1;
                }
            if (!_was || far || dt < 0.0005f)
            {
                Array.Copy(_goal, _at, _at.Length);
                Array.Clear(_speed, 0, _speed.Length);
                _was = dt >= 0.0005f;
            }
            else
            {
                var n = Mathf.Clamp(Mathf.CeilToInt(dt / Step), 1, Most);
                var h = Mathf.Min(dt, Most * Step) / n;
                for (var s = 1; s <= n; s++) Move(h, (float)s / n, size, points);
            }
            // Each link's bone, from where it starts toward where it ends.
            for (var c = 0; c < _rest.Length; c++)
                for (var k = 0; k < links; k++)
                {
                    var i = c * points + k;
                    var turn = Quaternion.Slerp(head, chest, 0.18f + 0.24f * (k + 1));
                    var bone = Bones[1 + c * links + k];
                    bone.SetPositionAndRotation(_at[i], Quaternion.FromToRotation(turn * (_rest[c][k + 1] - _rest[c][k]), _at[i + 1] - _at[i]) * turn);
                }
        }

        private void Move(float h, float part, float size, int points)
        {
            for (var c = 0; c < _rest.Length; c++)
            {
                var root = c * points;
                var before = _at[root];
                _at[root] = Vector3.Lerp(_last[root], _goal[root], part);
                _speed[root] = (_at[root] - before) / h;
                for (var k = 1; k < points; k++)
                {
                    var i = root + k;
                    var goal = Vector3.Lerp(_last[i], _goal[i], part);
                    var firm = _firm * (1.5f - 0.25f * k);
                    _speed[i] += ((goal - _at[i]) * firm - (_speed[i] - _speed[root]) * Drag - _speed[i] * Wind) * h;
                    var was = _at[i];
                    var free = was + _speed[i] * h;
                    // Not into him.
                    var into = Vector3.Dot(goal - free, _out[i]) - Skin * size;
                    if (into > 0) free += _out[i] * into;
                    // Nor round behind his ears.
                    var (off, most) = (free - goal, 0.045f * k * size);
                    if (off.sqrMagnitude > most * most) free = goal + off.normalized * most;
                    // The link's own length.
                    var above = _at[i - 1];
                    var now = above + (free - above).normalized * (Vector3.Distance(_rest[c][k], _rest[c][k - 1]) * size);
                    var moved = now - free;
                    if (k > 1) _speed[i - 1] -= GiveBack * moved / h * 0.5f;
                    _at[i] = now;
                    _speed[i] = Vector3.ClampMagnitude((now - was) / h, 14);
                }
            }
        }
    }
}
