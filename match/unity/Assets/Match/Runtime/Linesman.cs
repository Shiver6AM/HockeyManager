#nullable enable
using HockeyGM.Match;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The linesman who drops the puck: he holds it out over the dot, lets it go, and backs off to the boards at the blue line
    /// out of everyone's way. He's only drawn; the match doesn't know he's there.
    /// </summary>
    public sealed class Linesman
    {
        /// <summary>How far from the dot he stands, how fast he skates and how hard he pushes (metres and seconds).</summary>
        private const float Off = 0.85f, Fast = 5.5f, Hard = 5f;

        public readonly SkaterFigure Figure;
        private Vector3 _at, _going;
        private bool _placed;

        /// <summary>The other one: he's only there for a fight, and comes in from the other side.</summary>
        public bool Partner;
        /// <summary>Along the ice, away from whoever is watching: they keep to the far side of a fight, so it can be seen.</summary>
        public Vector3 Away = Vector3.forward;

        public Linesman(Transform parent, Font? font, int face = 41)
        {
            Figure = new SkaterFigure("Linesman", false, 1, 1.85f, 0.4f, parent, font, faced: false);
            Figure.Model.Detail = People.Detail.Streamed;
            Figure.Label.gameObject.SetActive(false);
            var m = Figure.Model;
            m.Stick.gameObject.SetActive(false);
            var black = new Color(0.03f, 0.03f, 0.035f);
            foreach (var piece in new[] { "Socks", "Pants", "Helmet", "Gloves", "Cuffs", "Rolls", "Skates" }) m.Paint(piece, black);
            m.Paint("Holders", Color.white);
            m.Face(Match.Design.Look.Of("Linesman", face));
            if (m.Piece("Jersey") is not Material jersey) return;
            jersey.SetTexture("_BaseMap", Stripes(black));
            jersey.SetTextureScale("_BaseMap", Vector2.one);
            Gear.Colour(jersey, Color.white);
        }

        private static Texture2D? _stripes;

        /// <summary>Black and white, up and down him.</summary>
        private static Texture2D Stripes(Color black)
        {
            if (_stripes != null) return _stripes;
            const int n = 512, each = 16;
            _stripes = new Texture2D(n, 4, TextureFormat.RGBA32, true) { name = "Official", filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * 4];
            for (var i = 0; i < px.Length; i++) px[i] = i % n / each % 2 == 0 ? black : new Color(0.95f, 0.95f, 0.95f);
            _stripes.SetPixels(px);
            _stripes.Apply(true, true);
            return _stripes;
        }

        /// <summary>Which side of the ice he works from: the boards nearer the dot.</summary>
        private static float Boards(MatchFrame f) => f.Spot.Y < -1 ? -1 : 1;

        /// <summary>
        /// A fight: one either side of it, a few steps off, letting them go. When somebody's down or it has gone on long enough they're in: each
        /// takes his man, a hand out to his chest.
        /// </summary>
        private void Watch(MatchFrame f, float dt)
        {
            var (a, b) = (Coords.ToUnity(f.Players[f.FightA.Man].Position), Coords.ToUnity(f.Players[f.FightB.Man].Position));
            var middle = (a + b) / 2;
            var line = (b - a).normalized;
            if (line.sqrMagnitude < 0.1f) line = Vector3.right;
            // Both on the far side of it from the cameras, one to each hand.
            var out_ = Vector3.Cross(Vector3.up, Away) * (Partner ? -0.82f : 0.82f) + Away * 0.57f;
            var over = f.Fight == FightStage.Over;
            var mine = Partner ? b : a;
            var to = over ? mine + ((middle - mine).normalized * 0.35f + Away * 0.62f) : middle + out_ * 3.1f;
            if (!_placed || Partner && f.Fight == FightStage.Squaring && f.FightTicks < 3)
            {
                _at = middle + out_ * 6;
                (_going, _placed) = (Vector3.zero, true);
            }
            var push = Vector3.zero;
            if (dt > 0)
            {
                var change = Vector3.ClampMagnitude(Vector3.ClampMagnitude((to - _at) * 2.6f, over ? 3.4f : 3) - _going, Hard * 1.6f * dt);
                push = change / dt;
                _going += change;
                _at += _going * dt;
            }
            var look = (over ? mine : middle) - _at;
            var facing = Mathf.Atan2(look.z, look.x);
            Figure.Draw(_at, facing, new MotionInput
            {
                Velocity = _going, Push = push, Driving = _going.magnitude > 1 && push.magnitude > 1, Dt = dt, Official = true, WallOff = 5,
                Blade = _at + Coords.Direction(facing) * 0.85f, Watch = (over ? mine : middle) + Vector3.up * 1.6f,
                Offer = over && look.magnitude < 1.3f && !f.Players[Partner ? f.FightB.Man : f.FightA.Man].Down ? look.normalized * Mathf.Max(0.3f, look.magnitude - 0.2f) + Vector3.up * 1.3f : null,
            });
        }

        public void Follow(MatchFrame f, float dt)
        {
            var brawl = f.Fight >= FightStage.Squaring;
            var shown = f.Phase != MatchPhase.Shootout && (!Partner || brawl);
            Figure.Show(shown);
            if (!shown)
            {
                _placed = false;
                return;
            }
            var side = Boards(f);
            var dot = Coords.ToUnity(f.Spot);
            var lining = f.Phase == MatchPhase.Faceoff;
            var there = dot + new Vector3(0, 0, side * Off);
            var push = Vector3.zero;
            if (lining || !_placed)
            {
                // Everyone is where they belong as soon as they line up, and so is he.
                if (!_placed || (there - _at).magnitude > 0.3f) _at = there;
                _going = Vector3.zero;
                _placed = true;
            }
            else if (dt > 0 && !brawl)
            {
                var line = Mathf.Clamp((float)f.Puck.X, -1, 1) * (float)RinkGeometry.BlueLineX;
                var to = new Vector3(line, 0, side * ((float)RinkGeometry.HalfWidth - 0.5f)) - _at;
                var want = Vector3.ClampMagnitude(to * 1.6f, Fast);
                // Around anyone in his way.
                foreach (var p in f.Players)
                {
                    if (!p.OnIce) continue;
                    var from = _at - Coords.ToUnity(p.Position);
                    if (from.magnitude < 1.8f) want += from.normalized * ((1.8f - from.magnitude) * 4);
                }
                var change = Vector3.ClampMagnitude(want - _going, Hard * dt);
                push = change / dt;
                _going += change;
                _at += _going * dt;
                _at.z = Mathf.Clamp(_at.z, -(float)RinkGeometry.HalfWidth + 0.45f, (float)RinkGeometry.HalfWidth - 0.45f);
            }
            if (brawl)
            {
                Watch(f, dt);
                return;
            }
            var watch = (lining ? dot : Coords.ToUnity(f.Puck)) - _at;
            watch.y = 0;
            var facing = watch.sqrMagnitude > 0.04f ? Mathf.Atan2(watch.z, watch.x) : 0;
            Figure.Draw(_at, facing, new MotionInput
            {
                Velocity = _going, Push = push, Driving = _going.magnitude > 1 && push.magnitude > 1, Dt = dt, Official = true, WallOff = 5,
                Blade = _at + Coords.Direction(facing) * 0.85f,
                Offer = lining && f.DrawTicks < f.DropTick + 8 ? dot + Vector3.up * ((float)DrawState.Hand + 0.05f) - _at : null,
            });
        }
    }

    /// <summary>
    /// The ring on the ice that times your faceoff: it waits wide around the dot, closes as the puck falls, and meets the small
    /// one as it lands. Once you've gone for it, it stops where it was.
    /// </summary>
    public sealed class DrawRing
    {
        private const float Wide = 1.7f, Small = 0.24f;
        private const int N = 48;
        private readonly LineRenderer _closing, _mark;

        public float Across { get; private set; }

        public DrawRing(Transform parent)
        {
            LineRenderer Line(string name, float width)
            {
                var l = new GameObject(name).AddComponent<LineRenderer>();
                l.transform.SetParent(parent, false);
                l.transform.localRotation = Quaternion.Euler(90, 0, 0);
                l.sharedMaterial = Mats.Lines();
                l.alignment = LineAlignment.TransformZ;
                l.loop = true;
                l.positionCount = N;
                l.startWidth = l.endWidth = width;
                l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                l.gameObject.SetActive(false);
                return l;
            }
            _closing = Line("Draw ring", 0.09f);
            _mark = Line("Draw mark", 0.05f);
        }

        private static void Lay(LineRenderer l, Vector3 at, float radius, Color c)
        {
            for (var k = 0; k < N; k++) l.SetPosition(k, at + new Vector3(Mathf.Cos(k * 2 * Mathf.PI / N) * radius, 0.03f, Mathf.Sin(k * 2 * Mathf.PI / N) * radius));
            l.startColor = l.endColor = c;
        }

        public void Show(MatchFrame f, float t, int controlled)
        {
            var on = controlled >= 0 && (controlled == f.HomeTaker || controlled == f.AwayTaker);
            _closing.gameObject.SetActive(on);
            _mark.gameObject.SetActive(on);
            Across = 0;
            if (!on) return;
            var swung = controlled == f.HomeTaker ? f.HomeSwung : f.AwaySwung;
            var now = swung >= 0 ? swung : f.DrawTicks - 1 + t;
            var fallen = Mathf.Clamp01((now - f.DropTick) / DrawState.FallTicks);
            var radius = Mathf.Lerp(Wide, Small, fallen);
            var at = Coords.ToUnity(f.Spot);
            var c = swung >= 0 ? Mathf.Abs(swung - f.DropTick - DrawState.FallTicks) <= 2 ? new Color(0.1f, 0.65f, 0.3f) : new Color(0.85f, 0.2f, 0.2f)
                : fallen > 0 ? new Color(0.95f, 0.6f, 0f) : new Color(0.1f, 0.2f, 0.4f, 0.45f);
            Lay(_closing, at, radius, c);
            Lay(_mark, at, Small, new Color(0.1f, 0.2f, 0.4f, 0.8f));
            Across = 2 * radius;
        }
    }
}
