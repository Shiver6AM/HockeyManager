#nullable enable
using HockeyGM.Match.Contract;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A stand-in player until the art stage, made to be read at a glance: shoulders, helmet and visor
    /// show which way he faces; he leans into the push (into a turn, back in a stop); his legs stride when
    /// he drives and are still when he glides; and his skates turn sideways when he digs in. Everything
    /// comes from the frames, so replays look the same as live play.
    /// </summary>
    public sealed class SkaterFigure
    {
        public readonly Transform Root;
        public readonly Transform Marker;
        public readonly Transform PassRing;
        public readonly Transform Label;
        public readonly TrailRenderer Track;

        /// <summary>How hard his edges are biting, 0 to 1 (hard stops and sharp cuts), for the snow.</summary>
        public float Dig { get; private set; }
        /// <summary>His lean, in degrees.</summary>
        public float LeanAngle { get; private set; }
        /// <summary>How far his skates are turned from the way he's moving, in degrees (0 along it, 90 across it).</summary>
        public float SkatesAcross { get; private set; }

        private const float Gravity = 9.8f;
        /// <summary>Changing speed or direction harder than this (m/s²) takes edges.</summary>
        private const float DigFrom = 7f;

        private readonly Transform _lean;
        private readonly Transform _shaft, _blade;
        private readonly Transform[] _legs = new Transform[2];
        private readonly Transform[] _skates = new Transform[2];
        private readonly Transform[] _arms = new Transform[2];
        private readonly Vector3[] _shoulders = new Vector3[2];
        private readonly float _size;
        private readonly bool _goalie;

        private Vector3 _push;
        private float _phase, _stride, _yaw;
        private bool _was;

        public SkaterFigure(string label, bool goalie, float height, float radius, Color jersey, Color trim, Transform parent, Font? font)
        {
            _goalie = goalie;
            _size = height / 1.85f;
            var shirt = Mats.Solid(jersey);
            var second = Mats.Solid(trim);
            var dark = Mats.Solid(new Color(0.1f, 0.1f, 0.12f));
            var steel = Mats.Solid(new Color(0.75f, 0.78f, 0.82f));
            var skin = Mats.Solid(new Color(0.85f, 0.68f, 0.56f));

            Root = new GameObject(label).transform;
            Root.SetParent(parent, false);
            Shape(PrimitiveType.Cylinder, "Shadow", Root, Mats.Clear(new Color(0.05f, 0.1f, 0.2f, 0.28f)),
                new Vector3(0, 0.009f, 0), new Vector3(2 * radius + 0.15f, 0.002f, 2 * radius + 0.15f));

            _lean = new GameObject("Lean").transform;
            _lean.SetParent(Root, false);
            _lean.localScale = Vector3.one * _size;

            var wide = goalie ? 1.25f : 1f;
            Shape(PrimitiveType.Capsule, "Trunk", _lean, shirt, new Vector3(0, 1.14f, 0.04f), new Vector3(0.46f * wide, 0.36f, 0.34f * wide), new Vector3(22, 0, 0));
            Shape(PrimitiveType.Capsule, "Shoulders", _lean, shirt, new Vector3(0, 1.38f, 0.13f), new Vector3(0.28f, 0.4f * wide, 0.3f), new Vector3(0, 0, 90));
            Shape(PrimitiveType.Cylinder, "Stripe", _lean, second, new Vector3(0, 1.02f, 0f), new Vector3(0.49f * wide, 0.06f, 0.38f * wide), new Vector3(22, 0, 0));
            Shape(PrimitiveType.Capsule, "Pants", _lean, dark, new Vector3(0, 0.82f, -0.04f), new Vector3(0.45f * wide, 0.22f, 0.36f));
            Shape(PrimitiveType.Sphere, "Helmet", _lean, goalie ? second : shirt, new Vector3(0, 1.66f, 0.2f), new Vector3(0.3f, 0.3f, 0.34f));
            Shape(PrimitiveType.Sphere, "Face", _lean, skin, new Vector3(0, 1.62f, 0.28f), new Vector3(0.22f, 0.2f, 0.22f));
            Shape(PrimitiveType.Cube, "Visor", _lean, dark, new Vector3(0, 1.68f, 0.38f), new Vector3(0.24f, 0.08f, 0.1f));

            for (var i = 0; i < 2; i++)
            {
                var side = i == 0 ? -1 : 1;
                var hip = new GameObject(i == 0 ? "Left leg" : "Right leg").transform;
                hip.SetParent(_lean, false);
                hip.localPosition = new Vector3(side * (goalie ? 0.2f : 0.14f), 0.82f, -0.02f);
                _legs[i] = hip;
                Shape(PrimitiveType.Capsule, "Shin", hip, second, new Vector3(0, -0.4f, 0), new Vector3(0.19f, 0.36f, 0.21f));
                if (goalie) Shape(PrimitiveType.Cube, "Pad", hip, Mats.Solid(Color.Lerp(trim, Color.white, 0.7f)), new Vector3(0, -0.38f, 0.13f), new Vector3(0.3f, 0.8f, 0.14f));
                var skate = new GameObject("Skate").transform;
                skate.SetParent(hip, false);
                skate.localPosition = new Vector3(0, -0.74f, 0);
                Shape(PrimitiveType.Cube, "Boot", skate, dark, new Vector3(0, 0.03f, 0.02f), new Vector3(0.12f, 0.12f, 0.32f));
                Shape(PrimitiveType.Cube, "Runner", skate, steel, new Vector3(0, -0.055f, 0.02f), new Vector3(0.035f, 0.05f, 0.38f));
                _skates[i] = skate;
                _shoulders[i] = new Vector3(side * 0.34f * wide, 1.36f, 0.14f);
                _arms[i] = Shapes.Primitive(PrimitiveType.Capsule, i == 0 ? "Left arm" : "Right arm", parent, shirt).transform;
            }

            _shaft = Shapes.Primitive(PrimitiveType.Cube, "Stick", parent, dark).transform;
            _blade = Shapes.Primitive(PrimitiveType.Cube, "Blade", parent, dark).transform;
            _blade.localScale = new Vector3(0.09f, 0.07f, goalie ? 0.42f : 0.34f);

            var text = new GameObject("Number").AddComponent<TextMesh>();
            text.text = label;
            text.font = font;
            text.fontSize = 48;
            text.characterSize = 0.06f;
            text.anchor = TextAnchor.MiddleCenter;
            text.color = new Color(0.1f, 0.12f, 0.16f);
            if (font != null) text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            Label = text.transform;
            Label.SetParent(Root, false);

            Marker = Ring("Controlled", new Color(1f, 0.8f, 0.05f), radius + 0.45f, true);
            PassRing = Ring("Pass target", new Color(0.1f, 0.75f, 0.95f), radius + 0.35f, false);

            // The line his skates leave: a carve curves, a hard stop ends it.
            Track = new GameObject("Track").AddComponent<TrailRenderer>();
            Track.transform.SetParent(parent, false);
            Track.sharedMaterial = Mats.Lines();
            Track.time = 1.4f;
            Track.minVertexDistance = 0.12f;
            Track.startWidth = 0.1f;
            Track.endWidth = 0.03f;
            Track.startColor = new Color(0.5f, 0.64f, 0.8f, 0.75f);
            Track.endColor = new Color(0.5f, 0.64f, 0.8f, 0f);
        }

        private static Transform Shape(PrimitiveType type, string name, Transform parent, Material? mat, Vector3 at, Vector3 scale, Vector3 turn = default)
        {
            var t = Shapes.Primitive(type, name, parent, mat).transform;
            t.localPosition = at;
            t.localScale = scale;
            t.localRotation = Quaternion.Euler(turn);
            return t;
        }

        /// <summary>A flat ring on the ice around him, with an arrow the way he faces if asked.</summary>
        private Transform Ring(string name, Color colour, float radius, bool arrow)
        {
            const float height = 0.012f;
            const int n = 32;
            var b = new MeshBuilder();
            Vector3 P(int k, float r) => new Vector3(Mathf.Sin(k * 2 * Mathf.PI / n) * r, height, Mathf.Cos(k * 2 * Mathf.PI / n) * r);
            for (var i = 0; i < n; i++) b.Quad(P(i, radius), P(i + 1, radius), P(i + 1, radius - 0.13f), P(i, radius - 0.13f));
            if (arrow) b.Tri(new Vector3(-0.3f, height, radius + 0.08f), new Vector3(0, height, radius + 0.6f), new Vector3(0.3f, height, radius + 0.08f));
            var go = b.Spawn(name, Root, Mats.Flat(colour));
            go.SetActive(false);
            return go.transform;
        }

        public void Show(bool on)
        {
            Root.gameObject.SetActive(on);
            _shaft.gameObject.SetActive(on);
            _blade.gameObject.SetActive(on);
            foreach (var a in _arms) a.gameObject.SetActive(on);
            Track.emitting = on;
            if (on) return;
            Track.Clear();
            (_push, _was, Dig) = (Vector3.zero, false, 0);
        }

        /// <param name="push">His change of velocity this tick, m/s².</param>
        /// <param name="driving">He's trying to skate somewhere, not gliding.</param>
        /// <param name="dt">Match seconds since the last draw.</param>
        public void Draw(Vector3 pos, double facing, Vector3 velocity, Vector3 push, bool driving, bool down, Vector3 blade, float dt)
        {
            var jumped = !_was || (Root.position - pos).sqrMagnitude > 4;
            Root.SetPositionAndRotation(pos, Coords.Facing(facing));
            Track.transform.position = pos + Vector3.up * 0.015f;
            if (jumped) Track.Clear();
            _was = true;

            _push = Vector3.Lerp(_push, Vector3.ClampMagnitude(push, 25), 1 - Mathf.Exp(-14 * dt));
            var speed = velocity.magnitude;
            var hard = _push.magnitude;
            Dig = down || _goalie || speed < 1.5f ? 0 : Mathf.Clamp01((hard - DigFrom) / 8);

            if (down)
            {
                LeanAngle = 80;
                _lean.localPosition = new Vector3(0, 0.2f, -0.6f);
                _lean.localRotation = Quaternion.Euler(80, 0, 0);
            }
            else
            {
                // Balance: the harder the ice pushes him, the further he leans that way.
                LeanAngle = _goalie ? 0 : Mathf.Min(26, Mathf.Atan(hard / Gravity) * Mathf.Rad2Deg * 0.7f);
                _lean.localPosition = Vector3.zero;
                _lean.rotation = hard > 0.3f && !_goalie ? Quaternion.AngleAxis(LeanAngle, Vector3.Cross(Vector3.up, _push / hard)) * Root.rotation : Root.rotation;
            }

            // Skates run along the way he's going, and turn across it to dig in.
            var braking = speed > 0.5f && Vector3.Dot(_push, velocity / speed) < -DigFrom;
            var along = 0f;
            if (speed > 0.8f && !_goalie)
            {
                along = Vector3.SignedAngle(Root.forward, velocity, Vector3.up);
                if (braking) along += along > 0 ? -90 : 90;
                while (along > 90) along -= 180;
                while (along < -90) along += 180;
            }
            _yaw = Mathf.LerpAngle(_yaw, along, 1 - Mathf.Exp(-18 * dt));
            SkatesAcross = 0;
            if (speed > 0.8f)
            {
                var off = Vector3.Angle(Quaternion.Euler(0, _yaw, 0) * Root.forward, velocity);
                SkatesAcross = off > 90 ? 180 - off : off;
            }

            // Strides: he pushes out and back, one leg at a time, when he's driving; he glides otherwise.
            _stride = Mathf.Lerp(_stride, driving && !braking && !down && !_goalie ? 1 : 0, 1 - Mathf.Exp(-8 * dt));
            _phase += dt * (5 + speed * 0.9f);
            for (var i = 0; i < 2; i++)
            {
                var side = i == 0 ? -1 : 1;
                var kick = Mathf.Sin(_phase + (i == 0 ? 0 : Mathf.PI)) * _stride;
                var stance = _goalie ? 9 : braking ? 14 : 5;
                _legs[i].localRotation = Quaternion.Euler(8 + kick * 30, 0, side * (stance + Mathf.Max(0, kick) * 20));
                _skates[i].localRotation = Quaternion.Euler(0, _yaw + side * Mathf.Max(0, kick) * 25, 0);
            }

            // The stick runs from his top hand to the blade; both arms reach for it.
            var top = pos + Vector3.up * (down ? 0.3f : 1.02f * _size) + Root.forward * 0.36f;
            var shaft = blade - top;
            _shaft.position = (top + blade) / 2;
            if (shaft.sqrMagnitude > 1e-6f) _shaft.rotation = Quaternion.LookRotation(shaft);
            _shaft.localScale = new Vector3(0.05f, 0.05f, shaft.magnitude);
            _blade.position = blade + Vector3.up * 0.03f;
            _blade.rotation = Coords.Facing(facing) * Quaternion.Euler(0, 90, 0);
            var bladeRight = Vector3.Dot(blade - pos, Root.right) > 0;
            for (var i = 0; i < 2; i++)
            {
                var lower = (i == 1) == bladeRight; // the hand on the blade's side goes down the shaft
                Between(_arms[i], _lean.TransformPoint(_shoulders[i]), lower ? top + shaft * 0.3f : top, 0.16f);
            }
        }

        private static void Between(Transform t, Vector3 a, Vector3 b, float thick)
        {
            var d = b - a;
            t.position = (a + b) / 2;
            if (d.sqrMagnitude > 1e-6f) t.rotation = Quaternion.FromToRotation(Vector3.up, d);
            t.localScale = new Vector3(thick, d.magnitude / 2, thick);
        }

        /// <summary>The name, flat to the screen and just up it from him.</summary>
        public void FaceCamera(Transform camera, float height)
        {
            Label.position = Root.position + Vector3.up * (height + 0.15f) + camera.up * 0.9f;
            Label.rotation = camera.rotation;
        }
    }
}
