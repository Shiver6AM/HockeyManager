#nullable enable
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A player on the ice: his model and how it moves (<see cref="SkaterMotion"/>), the rings under him, his
    /// name and the line his skates leave. Everything comes from the frames, so replays look the same as
    /// live play.
    /// </summary>
    public sealed class SkaterFigure
    {
        public readonly Transform Root;
        public readonly Transform Marker;
        public readonly Transform PassRing;
        public readonly Transform Label;
        public readonly TrailRenderer Track;
        public readonly PlayerModel Model;
        public readonly SkaterMotion Motion;

        /// <summary>How hard his edges are biting, 0 to 1 (hard stops and sharp cuts), for the snow.</summary>
        public float Dig { get; private set; }
        /// <summary>His lean, in degrees.</summary>
        public float LeanAngle => Motion.LeanAngle;
        /// <summary>How far his skates are turned from the way he's moving, in degrees (0 along it, 90 across it).</summary>
        public float SkatesAcross { get; private set; }

        /// <summary>Changing speed or direction harder than this (m/s²) takes edges.</summary>
        private const float DigFrom = 7f;
        /// <summary>His body follows the way he faces about this many seconds behind, so quick turns look turned, not cut.</summary>
        private const float Turning = 0.05f;
        /// <summary>How far he turns to where he's sending the puck, over and above the way he's skating (degrees): a shot, and a pass.</summary>
        private const float ShotTurn = 65, PassTurn = 30;
        /// <summary>...keeping the puck at least this far round from straight ahead of him, on the side he's playing it from (degrees); he drags a wrist shot from further out.</summary>
        private const float Beside = 22, Dragged = 42;
        /// <summary>How far he's turned to it now, and how fast that's changing.</summary>
        private float _square, _squaring;

        private static Material? _under;
        private readonly float _size;
        private static int _eyeFrame = -1;
        private static Camera? _eye;
        private readonly bool _goalie, _left;
        private Vector3 _push;
        private float _face, _spin, _blink = 2;
        private bool _was;

        /// <param name="faced">With a face; if not, somebody gives him his own next.</param>
        public SkaterFigure(string label, bool goalie, int hand, float height, float radius, Transform parent, Font? font, bool faced = true)
        {
            (_goalie, _left) = (goalie, hand > 0);
            _size = height / PlayerModel.Height;
            Root = new GameObject(label).transform;
            Root.SetParent(parent, false);
            // The light all the lamps together don't get under him; the shadow with a shape comes from the light itself.
            var under = Shapes.Primitive(PrimitiveType.Quad, "Shadow", Root, _under != null ? _under : _under = Mats.Picture(Shapes.SoftSpot, 2, new Color(0.05f, 0.09f, 0.18f, 0.38f)));
            under.transform.localPosition = new Vector3(0, 0.009f, 0);
            under.transform.localRotation = Quaternion.Euler(90, 0, 0);
            under.transform.localScale = Vector3.one * (2 * radius + 0.75f);
            under.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Model = new PlayerModel(goalie, Root, faced);
            Model.Root.localScale = Vector3.one * _size;
            Motion = new SkaterMotion(Model, hand);

            var text = new GameObject("Number").AddComponent<TextMesh>();
            text.text = label;
            text.font = font;
            text.fontSize = 48;
            text.characterSize = 0.07f;
            text.anchor = TextAnchor.MiddleCenter;
            text.color = new Color(0.05f, 0.09f, 0.18f);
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
            Track.startWidth = 0.035f;
            Track.endWidth = 0.015f;
            Track.startColor = new Color(0.55f, 0.66f, 0.78f, 0.55f);
            Track.endColor = new Color(0.55f, 0.66f, 0.78f, 0f);
        }

        /// <summary>A flat ring on the ice around him, with an arrow the way he faces if asked.</summary>
        private Transform? _whose;
        private Renderer? _whoseRing;

        /// <summary>Somebody else who's playing has him: their name over him, and a ring in their colour. Null and nobody has.</summary>
        public void HeldBy(string? name, Color colour, Transform? camera, float height)
        {
            if (name == null && _whose == null) return;
            if (_whose == null)
            {
                var number = Label.GetComponent<TextMesh>();
                var t = new GameObject("Whose").AddComponent<TextMesh>();
                (t.font, t.fontSize, t.characterSize, t.anchor) = (number.font, 48, 0.075f, TextAnchor.MiddleCenter);
                if (number.font != null) t.GetComponent<MeshRenderer>().sharedMaterial = number.font.material;
                _whose = t.transform;
                _whose.SetParent(Root, false);
                _whoseRing = Ring("Whose ring", colour, Marker.GetComponent<MeshFilter>().sharedMesh.bounds.extents.x, false).GetComponent<Renderer>();
            }
            _whose.gameObject.SetActive(name != null);
            _whoseRing!.gameObject.SetActive(name != null);
            if (name == null) return;
            var words = _whose.GetComponent<TextMesh>();
            (words.text, words.color, words.fontStyle) = (name, Color.Lerp(colour, Color.black, 0.35f), FontStyle.Bold);
            if (camera == null) return;
            _whose.position = Root.position + Vector3.up * (height + 0.15f) + camera.up * (Label.gameObject.activeSelf ? 1.55f : 0.9f);
            _whose.rotation = camera.rotation;
        }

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
            Track.emitting = on;
            if (on) return;
            Track.Clear();
            (_push, _was, Dig) = (Vector3.zero, false, 0);
        }

        /// <param name="i">What he's doing, in rink directions (Unity's); it's turned into his own space here.</param>
        public void Draw(Vector3 pos, double facing, MotionInput i)
        {
            var turn = Coords.Facing(facing).eulerAngles.y;
            var jumped = !_was || (Root.position - pos).sqrMagnitude > 4;
            if (jumped)
            {
                (_face, _spin, _square, _squaring) = (turn, 0, 0, 0);
                Motion.Reset();
            }
            _face = Mathf.SmoothDampAngle(_face, turn, ref _spin, Turning, 900, Mathf.Max(1e-5f, i.Dt));
            Square(i, pos);
            Root.SetPositionAndRotation(pos, Quaternion.Euler(0, _face + _square, 0));
            Track.transform.position = pos + Vector3.up * 0.015f;
            if (jumped) Track.Clear();
            _was = true;

            _push = Vector3.Lerp(_push, Vector3.ClampMagnitude(i.Push, 25), 1 - Mathf.Exp(-14 * i.Dt));
            var velocity = i.Velocity;
            var speed = velocity.magnitude;
            Dig = i.Down || _goalie || speed < 1.5f ? 0 : Mathf.Clamp01((_push.magnitude - DigFrom) / 8);

            var home = Quaternion.Inverse(Root.rotation);
            i.Velocity = home * i.Velocity;
            i.Spin = _spin + _squaring;
            i.Push = home * i.Push;
            i.KnockPush = home * i.KnockPush;
            i.Toward = home * i.Toward;
            i.Wall = home * i.Wall;
            i.WallOff /= _size;
            i.Blade = home * (i.Blade - pos) / _size;
            i.Watch = home * (i.Watch - pos) / _size;
            if (i.Fists.On)
            {
                ref var f = ref i.Fists;
                (f.Sweater, f.Far, f.Face) = (home * (f.Sweater - pos) / _size, home * (f.Far - pos) / _size, home * (f.Face - pos) / _size);
            }
            Model.Gloves(!i.Fists.On);
            if (i.Fend is Vector3 man) i.Fend = home * man / _size;
            if (i.Catch is Vector3 puck) i.Catch = home * puck / _size;
            if (i.Offer is Vector3 offer) i.Offer = home * offer / _size;
            for (var n = 0; n < i.MenCount; n++)
            {
                ref var post = ref i.Men![n];
                (post.Low, post.High, post.Radius) = (home * (post.Low - pos) / _size, home * (post.High - pos) / _size, post.Radius / _size);
            }
            Motion.Step(i);
            Alive(i, jumped);

            SkatesAcross = 0;
            if (speed > 0.8f)
            {
                var off = Vector3.Angle(Quaternion.Euler(0, Motion.Along, 0) * Root.forward, velocity);
                SkatesAcross = off > 90 ? 180 - off : off;
            }
        }

        /// <summary>
        /// Shooting or passing off to the side of the way he's skating, his body comes round to where the puck's going, as far as it can with the
        /// puck where it is: on his forehand he can open right up to it, but he can't turn past the puck and leave it behind him. Then he goes
        /// back to the way he's skating, in his own time.
        /// </summary>
        private void Square(in MotionInput i, Vector3 pos)
        {
            var to = 0f;
            var spec = i.Action == ActionKind.None ? null : ActionSpec.Of(i.Action);
            var sends = !_goalie && !i.Down && spec != null && (spec.IsShot || spec.IsPass) && i.Action != ActionKind.OneHand && i.Toward.sqrMagnitude > 1e-6f;
            if (sends)
            {
                var ahead = Quaternion.Euler(0, _face, 0) * Vector3.forward;
                var most = spec!.IsShot ? ShotTurn : PassTurn;
                to = Mathf.Clamp(Vector3.SignedAngle(ahead, i.Toward, Vector3.up), -most, most);
                // Where the puck is, round from straight ahead: he keeps it between there and square off the side he's playing it from.
                var blade = i.Blade - pos;
                blade.y = 0;
                var at = Vector3.SignedAngle(ahead, blade, Vector3.up);
                var side = (_left ? -1 : 1) * (i.Action is ActionKind.Backhand or ActionKind.BackhandPass ? -1 : 1);
                var beside = i.Action == ActionKind.WristShot ? Dragged : Beside;
                var (least, far) = (at - (side > 0 ? 100 : -beside), at + (side > 0 ? -beside : 100));
                to = Mathf.Clamp(to, Mathf.Min(0, least), Mathf.Max(0, far));
            }
            _square = Mathf.SmoothDamp(_square, to, ref _squaring, sends ? Mathf.Clamp(spec!.Windup * 0.0055f, 0.07f, 0.16f) : 0.22f, 600, Mathf.Max(1e-5f, i.Dt));
        }

        /// <summary>What his face, hair and beard do: his eyes stay on the puck, he blinks (as they get past him, mostly), and what hangs swings.</summary>
        private void Alive(in MotionInput i, bool jumped)
        {
            var head = Model.Head;
            head.Swing(jumped ? 0 : i.Dt);
            if (Model.Detail == People.Detail.Streamed)
            {
                if (_eyeFrame != Time.frameCount) (_eyeFrame, _eye) = (Time.frameCount, Camera.main);
                if (_eye != null)
                {
                    var to = Model.Root.position - _eye.transform.position;
                    // (Behind the camera he may be about to be in front of it, but not yet.)
                    if (Vector3.Dot(to, _eye.transform.forward) > 0) Model.Seen(PlayerModel.Height / (2 * to.magnitude * Mathf.Tan(_eye.fieldOfView * Mathf.Deg2Rad / 2)));
                }
            }
            var way = Quaternion.Inverse(Model.Facing(Bone.Head)) * (Model.Root.TransformPoint(i.Watch) - Model[Bone.Head].position - Vector3.up * 0.1f);
            var (round, up) = (Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, Mathf.Atan2(way.y, new Vector2(way.x, way.z).magnitude) * Mathf.Rad2Deg);
            if (i.Official && i.Watch == Vector3.zero || Mathf.Abs(round) > 100) (round, up) = (0, 0); // behind him: he isn't looking at it
            head.LookAt(round, up, i.Dt);
            if ((_blink -= i.Dt) < 0) _blink = Random.Range(1.6f, 5.5f);
            var shut = i.Down ? 0.8f : _blink < 0.15f ? Mathf.Sin(_blink / 0.15f * Mathf.PI) : 0;
            head.Blink(Mathf.Max(0.22f * Mathf.Clamp01(-up / 40), shut)); // his lids come down with his eyes
            head.Smile(i.Joy);
        }

        /// <summary>The name, flat to the screen and just up it from him.</summary>
        public void FaceCamera(Transform camera, float height)
        {
            Label.position = Root.position + Vector3.up * (height + 0.15f) + camera.up * 0.9f;
            Label.rotation = camera.rotation;
        }
    }
}
