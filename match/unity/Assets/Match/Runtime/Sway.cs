#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// What hangs from a man's head: long hair, or a big beard. It has a weight on the end of a spring, so it lags when he starts,
    /// swings on when he stops, streams a little in the wind of his skating, and never goes through his chest or his back.
    /// </summary>
    internal sealed class Sway
    {
        private const float Spring = 120, Drag = 7.5f, Wind = 0.9f, Furthest = 34, Step = 1 / 120f;
        /// <summary>It lies on his chest and shoulders, so it turns with them more than with his head.</summary>
        private const float OnChest = 0.6f;

        private readonly Transform _root, _head, _chest;
        private readonly Quaternion _headRest, _chestRest;
        private readonly float _long, _front;
        private Vector3 _at, _speed, _goal;
        private bool _was;

        public readonly Transform Bone;

        /// <param name="from">Where it hangs from, in the resting man's own space.</param>
        /// <param name="front">1 if it hangs in front of him, -1 behind.</param>
        public Sway(string name, Transform root, Transform head, Transform chest, Vector3 from, float longness, float front)
        {
            (_root, _head, _chest, _long, _front) = (root, head, chest, longness, front);
            (_headRest, _chestRest) = (Quaternion.Inverse(root.rotation) * head.rotation, Quaternion.Inverse(root.rotation) * chest.rotation);
            Bone = new GameObject(name).transform;
            Bone.SetPositionAndRotation(root.TransformPoint(from), root.rotation);
            Bone.SetParent(head, true);
        }

        /// <summary>He has been posed: let it catch up by this long.</summary>
        public void Tick(float dt)
        {
            var chest = _chest.rotation * Quaternion.Inverse(_chestRest);
            var turn = Quaternion.Slerp(_head.rotation * Quaternion.Inverse(_headRest), chest, OnChest);
            var from = Bone.position;
            var rest = turn * Vector3.down;
            var goal = from + Vector3.Slerp(rest, Vector3.down, 0.35f) * _long;
            if (!_was || dt < 0.001f || (goal - _goal).sqrMagnitude > 1) (_at, _speed, _was) = (goal, Vector3.zero, dt >= 0.001f);
            else
            {
                var (n, moved) = (Mathf.Clamp(Mathf.CeilToInt(dt / Step), 1, 12), (goal - _goal) / dt);
                var h = Mathf.Min(dt, 12 * Step) / n;
                for (var k = 1; k <= n; k++)
                {
                    var to = Vector3.Lerp(_goal, goal, (float)k / n);
                    _speed += ((to - _at) * Spring - (_speed - moved) * Drag - _speed * Wind) * h;
                    _at += _speed * h;
                }
            }
            _goal = goal;

            var way = (_at - from).normalized;
            // Not into him.
            var ahead = chest * Vector3.forward * _front;
            var into = 0.02f - Vector3.Dot(way, ahead);
            if (into > 0) way = (way + ahead * into).normalized;
            way = Vector3.RotateTowards(rest, way, Furthest * Mathf.Deg2Rad, 0);
            _at = from + way * Mathf.Clamp((_at - from).magnitude, _long * 0.8f, _long * 1.2f);
            Bone.rotation = Quaternion.FromToRotation(rest, way) * turn;
        }
    }
}
