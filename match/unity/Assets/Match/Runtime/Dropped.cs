#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>The gloves and sticks two men have thrown down: they fall, bounce once and slide, and lie there until it's over.</summary>
    public sealed class Dropped
    {
        private sealed class Thing
        {
            public Transform On = null!;
            public Vector3 At, Going;
            public Quaternion Flat;
            public float Lies, Spin;
            public bool Down;
        }

        private readonly Transform _parent;
        private readonly List<Thing> _things = new List<Thing>();
        private readonly HashSet<int> _who = new HashSet<int>();

        public Dropped(Transform parent) => _parent = parent;

        public int Count => _things.Count;

        /// <summary>Off they come, from where his hands are.</summary>
        public void From(int who, SkaterFigure f)
        {
            if (!_who.Add(who)) return;
            var m = f.Model;
            for (var k = 0; k < 2; k++)
            {
                var hand = k == 0 ? Bone.HandL : Bone.HandR;
                var glove = m.Glove(k);
                if (glove == null) continue;
                glove.SetParent(_parent, true);
                var side = f.Root.right * (k == 0 ? -1 : 1);
                Add(glove, m.Where(hand), side * 1.3f + f.Root.forward * (0.3f - 0.9f * k) + Vector3.up * 0.7f, Quaternion.Euler(90, f.Root.eulerAngles.y + 40 + 130 * k + 57 * who, 0), 0.055f, 260 - 480 * k);
            }
            var stick = Object.Instantiate(m.Stick.gameObject, m.Stick.position, m.Stick.rotation, _parent);
            stick.name = "Dropped stick";
            stick.transform.localScale = Vector3.Scale(m.Stick.localScale, m.Root.localScale);
            stick.SetActive(true);
            // Flat on the ice: whichever way its shaft was pointing, laid down.
            var shaft = m.Stick.rotation * Vector3.forward; // (the way its model runs)
            var laid = Vector3.ProjectOnPlane(shaft, Vector3.up);
            if (laid.sqrMagnitude < 1e-4f) laid = f.Root.right;
            Add(stick.transform, m.Stick.position, f.Root.right * (who % 2 == 0 ? 1.5f : -1.5f) + Vector3.up * 0.2f, Quaternion.FromToRotation(shaft, laid.normalized) * m.Stick.rotation, 0.03f, 70);
        }

        private void Add(Transform on, Vector3 at, Vector3 going, Quaternion flat, float lies, float spin)
        {
            on.position = at;
            _things.Add(new Thing { On = on, At = at, Going = going, Flat = flat, Lies = lies, Spin = spin });
        }

        public void Step(float dt)
        {
            foreach (var t in _things)
            {
                if (dt <= 0) break;
                t.Going += Vector3.down * (9.8f * dt);
                t.At += t.Going * dt;
                if (t.At.y <= t.Lies)
                {
                    t.At.y = t.Lies;
                    t.Going = new Vector3(t.Going.x, t.Down ? 0 : -t.Going.y * 0.22f, t.Going.z);
                    t.Down = true;
                }
                if (t.Down)
                {
                    var slow = Mathf.Exp(-2.6f * dt);
                    (t.Going.x, t.Going.z, t.Spin) = (t.Going.x * slow, t.Going.z * slow, t.Spin * slow);
                }
                t.Flat = Quaternion.AngleAxis(t.Spin * dt, Vector3.up) * t.Flat;
                t.On.SetPositionAndRotation(t.At, Quaternion.Slerp(t.On.rotation, t.Flat, 1 - Mathf.Exp(-(t.Down ? 24 : 7) * dt)));
            }
        }

        public void Clear()
        {
            foreach (var t in _things)
            {
                if (t.On == null) continue;
                if (Application.isPlaying) Object.Destroy(t.On.gameObject);
                else Object.DestroyImmediate(t.On.gameObject);
            }
            _things.Clear();
            _who.Clear();
        }
    }
}
