#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// Draws a match from <see cref="MatchFrame"/>s: the players (<see cref="SkaterFigure"/>), the snow off
    /// their skates, and the puck. It reads frames only, so live play and replays draw the same way,
    /// between two ticks.
    /// </summary>
    [ExecuteAlways] // so that what it made is freed in the editor's tests too
    public sealed class MatchView : MonoBehaviour
    {
        /// <summary>
        /// The puck is drawn at its real size, which from the overhead camera is a few pixels. Its shadow is what you follow: never less
        /// across than this share of the screen's height, soft edge and all.
        /// </summary>
        public const float ShadowOnScreen = 0.024f;
        /// <summary>Close up, the shadow is this many pucks across.</summary>
        private const float ShadowPucks = 2.4f;

        private SkaterFigure[] _figures = Array.Empty<SkaterFigure>();
        private float[] _heights = Array.Empty<float>();
        /// <summary>The side of each goalie, -1 for skaters.</summary>
        private int[] _goalies = Array.Empty<int>();
        /// <summary>What the teams wear in this game.</summary>
        public TeamKit Home { get; private set; } = null!;
        public TeamKit Away { get; private set; } = null!;
        private Side[] _sides = Array.Empty<Side>();
        /// <summary>Whose names show on the ice.</summary>
        public Names Named = Names.Everyone;
        public Side You = Side.Home;
        /// <summary>The skaters other people have, online, and their names.</summary>
        public readonly List<(int Man, string Name)> Others = new List<(int, string)>();
        private static readonly Color Friend = new Color(0.35f, 0.95f, 0.5f), Foe = new Color(1f, 0.45f, 0.2f);
        private Transform _puck = null!;
        private Transform _disc = null!;
        private Transform _shadow = null!;
        private Renderer _shade = null!;
        private MaterialPropertyBlock _dim = null!;
        private ParticleSystem _snow = null!;
        private DrawRing _ring = null!;
        /// <summary>Where your shot is aimed, on the net.</summary>
        public AimMark Aim { get; private set; } = null!;
        /// <summary>The puck, seen through the near boards.</summary>
        public PuckMark Behind { get; private set; } = null!;
        public IceMarks Marks { get; private set; } = null!;
        public Vector3 PuckAt => _puckAt;
        /// <summary>The man who drops the puck.</summary>
        public Linesman Linesman { get; private set; } = null!;
        /// <summary>How wide the ring that times your faceoff is now, metres across; 0 when it isn't there.</summary>
        public float RingAcross => _ring.Across;

        public Transform Puck => _puck;
        /// <summary>How wide the puck and its shadow are drawn, metres.</summary>
        public float PuckDrawn => _disc.localScale.x;
        public float ShadowDrawn => _shadow.localScale.x;
        public int Count => _figures.Length;
        public Transform Player(int i) => _figures[i].Root;
        public SkaterFigure Figure(int i) => _figures[i];

        public static MatchView Build(CoreMatch match, Transform? parent = null)
        {
            var go = new GameObject("Match view");
            if (parent != null) go.transform.SetParent(parent, false);
            var view = go.AddComponent<MatchView>();
            view.Bind(match);
            return view;
        }

        private void Bind(CoreMatch match)
        {
            _solid = match.Contact > 0;
            // The visitors change if the two could be mixed up, and numbers that can't be read are swapped for ones that can.
            var (hd, ad) = (Designs.For(match.Setup.Home), Designs.For(match.Setup.Away));
            var (home, away) = KitCheck.Choose(Designs.Parts, hd, ad);
            Home = new TeamKit(hd, KitCheck.WithReadableNumber(Designs.Parts, hd, home), match.Setup.Home.Name);
            Away = new TeamKit(ad, KitCheck.WithReadableNumber(Designs.Parts, ad, away), match.Setup.Away.Name);
            var numbers = new[] { KitCheck.Numbers(match.Setup.Home), KitCheck.Numbers(match.Setup.Away) };
            var font = Resources.Load<Font>("UI/Oswald-Medium") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _figures = new SkaterFigure[match.Players.Count];
            _heights = new float[match.Players.Count];
            _goalies = new int[match.Players.Count];
            _sides = match.Players.Select(p => p.Side).ToArray();
            People.Expect(match.Players.Select(p => (Match.Design.Look.Of(p.Setup), p.IsGoalie ? People.Hat.Mask : People.Hat.Helmet)));
            for (var i = 0; i < match.Players.Count; i++)
            {
                var p = match.Players[i];
                _heights[i] = (float)p.BodyHeight;
                _goalies[i] = p.IsGoalie ? (int)p.Side : -1;
                _figures[i] = new SkaterFigure(Label(p.Setup), p.IsGoalie, p.IsGoalie ? 1 : p.Hand, _heights[i], (float)(p.IsGoalie ? 0.5 : p.Radius), transform, font, faced: false);
                _figures[i].Model.Detail = People.Detail.Streamed;
                _figures[i].Motion.Own(p.Setup.LastName + p.Id);
                (p.Side == Side.Home ? Home : Away).Dress(_figures[i].Model, p.Setup.LastName, numbers[(int)p.Side][p.Id].ToString(), look: Match.Design.Look.Of(p.Setup));
            }

            _puck = new GameObject("Puck").transform;
            _puck.SetParent(transform, false);
            _disc = Shapes.Primitive(PrimitiveType.Cylinder, "Disc", _puck, Mats.Flat(new Color(0.02f, 0.02f, 0.02f))).transform;
            _disc.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Its shadow is painted straight below it, so it shows where the puck is over the ice.
            _shadow = Shapes.Primitive(PrimitiveType.Quad, "Shadow", transform, Mats.Picture(Shapes.SoftSpot, 2, Color.black)).transform;
            _shadow.localRotation = Quaternion.Euler(90, 0, 0);
            _shade = _shadow.GetComponent<Renderer>();
            _shade.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _dim = new MaterialPropertyBlock();
            // Its real size. (Unity's cylinder is two high, so half the thickness makes all of it.) Just clear of the shadow and the paint.
            _disc.localScale = new Vector3((float)(2 * PuckState.Radius), (float)(PuckState.Thickness / 2), (float)(2 * PuckState.Radius));
            _disc.localPosition = Vector3.up * (_disc.localScale.y + 0.02f);
            Linesman = new Linesman(transform, font);
            Partner = new Linesman(transform, font, 57) { Partner = true };
            Partner.Figure.Show(false);
            Down = new Dropped(transform);
            _ring = new DrawRing(transform);
            Aim = new AimMark(transform);
            Behind = new PuckMark(transform);
            Marks = new IceMarks(transform);

            _snow = new GameObject("Snow").AddComponent<ParticleSystem>();
            _snow.transform.SetParent(transform, false);
            var main = _snow.main;
            main.playOnAwake = false;
            main.maxParticles = 5000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.8f;
            var emission = _snow.emission;
            emission.enabled = false;
            var fade = _snow.sizeOverLifetime;
            fade.enabled = true;
            fade.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.2f));
            _snow.GetComponent<ParticleSystemRenderer>().sharedMaterial = Mats.Picture(Shapes.SoftSpot, 2, new Color(0.86f, 0.92f, 0.98f, 0.9f));
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            Home.Step();
            Away.Step();
        }

        private void OnDestroy()
        {
            Home?.Dispose();
            Away?.Dispose();
        }

        /// <summary>His number if he has one (HockeyManager doesn't assign them yet), else his last name.</summary>
        public static string Label(PlayerSetup p) => p.Number?.ToString() ?? (string.IsNullOrEmpty(p.LastName) ? p.Pos : p.LastName);

        /// <summary>The only man there is, or -1 for all of them.</summary>
        public int Only = -1;
        private bool _staged;

        /// <summary>For a scene that's nobody's game: no puck, no linesman and no boards beside anyone.</summary>
        public void Stage(bool on = true)
        {
            _staged = on;
            _puck.gameObject.SetActive(!on);
            _shadow.gameObject.SetActive(!on);
            if (!on) return;
            Linesman.Figure.Show(false);
            Partner.Figure.Show(false);
        }

        /// <summary>The other linesman, who's only there to break up a fight, and what the two men in it threw down.</summary>
        public Linesman Partner { get; private set; } = null!;
        public Dropped Down { get; private set; } = null!;

        /// <summary>Gloves are off this many ticks after they've both said yes.</summary>
        private const int ThrownDown = 14;

        /// <summary>Draw <paramref name="t"/> of the way from frame a to frame b (0..1).</summary>
        /// <param name="controlled">The skater you control (ringed in yellow), or -1.</param>
        /// <param name="passTarget">The teammate a pass would go to (ringed in cyan), or -1.</param>
        /// <param name="dt">Match seconds since the last draw, for strides, leans and snow (0 when paused).</param>
        /// <param name="aim">The spot on the net your shot is aimed at, if you're aiming one.</param>
        public void Apply(MatchFrame a, MatchFrame b, float t, int controlled = -1, Camera? camera = null, int passTarget = -1, float dt = 0, Vec3? aim = null)
        {
            _puckAt = Coords.ToUnity(MatchFrame.LerpPuck(a, b, t));
            if (b.Tick > a.Tick) _puckGoes = (Coords.ToUnity(b.Puck) - Coords.ToUnity(a.Puck)) * ((float)CoreInfo.TickRate / (b.Tick - a.Tick));
            if (b.Fight < FightStage.Squaring && Down.Count > 0) Down.Clear();
            Down.Step(dt);
            if (camera != null && b.Fight >= FightStage.Squaring)
            {
                var way = camera.transform.forward;
                way.y = 0;
                if (way.sqrMagnitude > 0.01f) Linesman.Away = Partner.Away = way.normalized;
            }
            for (var i = 0; i < _figures.Length && i < b.Players.Length; i++)
            {
                var f = _figures[i];
                if (b.Fights(i) && Bare(b)) Down.From(i, f); // (from his hands as they were)
                var pa = a.Players.Length > i ? a.Players[i] : b.Players[i];
                var pb = b.Players[i];
                var here = pb.OnIce && (Only < 0 || Only == i);
                f.Show(here);
                if (!here) continue;

                var pos = Coords.ToUnity(MatchFrame.Lerp(pa, pb, t));
                var facing = pa.OnIce ? MatchFrame.LerpAngle(pa.Facing, pb.Facing, t) : pb.Facing;
                var blade = Coords.ToUnity(MatchFrame.Lerp(
                    new PlayerFrame { Position = pa.Blade, OnIce = pa.OnIce },
                    new PlayerFrame { Position = pb.Blade, OnIce = pb.OnIce }, t), 0.015);
                var push = b.Tick > a.Tick && pa.OnIce ? Coords.ToUnity(pb.Velocity - pa.Velocity) * ((float)CoreInfo.TickRate / (b.Tick - a.Tick)) : Vector3.zero;
                var velocity = Coords.ToUnity(pb.Velocity);
                f.Draw(pos, facing, Motion(b, pb, i, t, velocity, push, blade, pos, dt));
                f.Marker.gameObject.SetActive(i == controlled);
                f.PassRing.gameObject.SetActive(i == passTarget);
                var named = Named == Names.Everyone || (Named == Names.YourTeam && _sides[i] == You);
                f.Label.gameObject.SetActive(named);
                if (camera != null && named) f.FaceCamera(camera.transform, _heights[i]);
                var held = Others.FindIndex(o => o.Man == i);
                f.HeldBy(held < 0 ? null : Others[held].Name, _sides[i] == You ? Friend : Foe, camera != null ? camera.transform : null, _heights[i]);
                Spray(f, pos, velocity, dt);
            }

            if (_staged) return;
            if (Only < 0)
            {
                Linesman.Follow(b, dt);
                Partner.Follow(b, dt);
            }
            else
            {
                Linesman.Figure.Show(false);
                Partner.Figure.Show(false);
            }
            _ring.Show(b, t, controlled);
            Aim.Show(aim, dt, camera);

            var puck = _puckAt;
            _puck.position = puck;
            Behind.Show(puck, dt, camera);
            var shadow = _disc.localScale.x * ShadowPucks;
            if (camera != null)
            {
                var far = Vector3.Distance(camera.transform.position, puck);
                shadow = Mathf.Max(shadow, ShadowOnScreen * 2 * far * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2));
            }
            // The higher it is, the wider and fainter its shadow.
            var high = Mathf.Clamp01(puck.y / 3);
            _shadow.position = new Vector3(puck.x, 0.018f, puck.z);
            _shadow.localScale = Vector3.one * (shadow * (1 + 0.5f * high));
            _dim.SetColor("_BaseColor", new Color(0.02f, 0.05f, 0.1f, 0.85f - 0.35f * high));
            _shade.SetPropertyBlock(_dim);
        }

        /// <summary>What a player is doing, for his animation.</summary>
        private MotionInput Motion(MatchFrame b, in PlayerFrame p, int i, float t, Vector3 velocity, Vector3 push, Vector3 blade, Vector3 pos, float dt)
        {
            var spec = ActionSpec.Of(p.Action);
            var ticks = p.ActionPhase switch { ActionPhase.Windup => spec.Windup, ActionPhase.Release => spec.Release, _ => spec.Recovery };
            var input = new MotionInput
            {
                Velocity = velocity, Push = push, Driving = p.Move.Length > 0.2, Down = p.Down, Blade = blade, Action = p.Action,
                Progress = (int)p.ActionPhase + Mathf.Clamp01((p.ActionTicks + t) / Mathf.Max(1, ticks)),
                Drawback = Mathf.Clamp01(p.Drawback / 20f), Winding = p.Winding, Wound = (float)ActionSpec.Wound(p.Drawback), Dt = dt, HandOff = p.HandOff,
                Hustle = p.Hustle, Carrying = b.Carrier == i, Reaching = p.Reaching, Cocked = p.Cocked, Toe = p.Toe, Struck = p.Struck, Watch = Coords.ToUnity(b.Puck),
            };
            if (b.Scorer >= 0 && !p.Down) Enjoy(b, i, pos, ref input);
            if (b.Fights(i)) Brawl(b, i, t, ref input);
            if (_goalies[i] < 0 && p.HandOff > 0 && b.Carrier == i) input.Fend = Holding(b, i, pos);
            if (p.Glove && b.Puck.Z > 0.35) input.Catch = Coords.ToUnity(b.Puck) - pos;
            input.Taking = i == b.HomeTaker || i == b.AwayTaker;
            input.DownLeft = Mathf.Max(0, p.DownTicks - t) / CoreInfo.TickRate;
            if (_solid) Beside(b, i, pos, ref input);
            input.Knock = p.Knock;
            input.KnockPush = Coords.ToUnity(p.Knock.Push);
            input.Toward = Coords.ToUnity(p.Aim);
            (input.Lifted, input.Pinned, input.Pinning) = (p.Lifted, p.Pinned, p.Pinning);
            input.Stumbling = p.StumbleTicks > 8;
            input.WallOff = 9;
            if (!_staged)
            {
                input.Wall = Coords.ToUnity(RinkGeometry.InwardNormal(p.Position));
                input.WallOff = (float)-RinkGeometry.BoardDistance(p.Position);
            }
            if (_goalies[i] < 0) return input;
            input.Keeper = p.Keeper;
            input.Watch = Coords.ToUnity(b.Puck);
            if (b.ShotOnNet && b.ShotSide != _sides[i]) input.Coming = Meets(pos, (float)p.Facing);
            return input;
        }

        private static bool Bare(MatchFrame b) => b.Fight > FightStage.Squaring || b.FightTicks >= ThrownDown;

        /// <summary>He's in a fight: what he's doing with his hands, and where on the other man.</summary>
        private void Brawl(MatchFrame b, int i, float t, ref MotionInput input)
        {
            var (f, h) = b.FightA.Man == i ? (b.FightA, b.FightB) : (b.FightB, b.FightA);
            var him = _figures[h.Man].Model;
            input.Watch = him.Where(Bone.Head);
            if (!Bare(b)) return;
            // His sweater, in front of each shoulder: my left hand is across from his right.
            var lefty = i % 6 == 1;
            var out_ = _figures[h.Man].Root.forward;
            Vector3 Front(Bone shoulder) => Vector3.Lerp(him.Where(shoulder), him.Where(Bone.Chest), 0.22f) + out_ * 0.13f + Vector3.up * 0.02f;
            var (across, far) = lefty ? (Bone.UpperArmL, Bone.UpperArmR) : (Bone.UpperArmR, Bone.UpperArmL);
            var punching = f.Punch != ActionKind.None;
            input.Fists = new Fists
            {
                On = true, Over = b.Fight == FightStage.Over, Lefty = lefty, Sweater = Front(across), Far = Front(far), Face = him.Where(Bone.Head) + Vector3.up * 0.07f,
                Hold = (float)f.Grip, Tuck = (float)f.Tuck, Punch = f.Punch, At = punching ? (float)f.At : 0, Rocked = Mathf.Clamp01(f.Rocked / 12f), Push = (float)f.Push,
                Balance = Mathf.Clamp01((float)f.Balance),
            };
        }

        /// <summary>How fast the puck is going.</summary>
        private Vector3 _puckGoes;
        private Vector3 _puckAt;

        /// <summary>Where a shot will get to a goalie, to his right and up, and in how many seconds.</summary>
        private Vector3? Meets(Vector3 goalie, float facing)
        {
            const float InFront = 0.25f;
            var home = Quaternion.Inverse(Quaternion.LookRotation(Coords.ToUnity(HockeyGM.Match.Maths.Vec2.FromAngle(facing))));
            var (at, go) = (home * (_puckAt - goalie), home * _puckGoes);
            if (go.z > -3) return null;
            var t = (at.z - InFront) / -go.z;
            if (t < 0 || t > 0.8f) return null;
            var up = Mathf.Max(0, at.y + go.y * t - 4.9f * t * t);
            var out_ = at.x + go.x * t;
            return Mathf.Abs(out_) < 1.6f && up < 1.7f ? new Vector3(out_, up, t) : (Vector3?)null;
        }

        /// <summary>A goal has been scored: what it does to him.</summary>
        private void Enjoy(MatchFrame b, int i, Vector3 pos, ref MotionInput input)
        {
            if (_sides[i] != _sides[b.Scorer])
            {
                input.Gloom = 1;
                return;
            }
            input.Joy = 1;
            // The man who scored it has a way of his own; the others throw their arms up.
            input.Cheer = i == b.Scorer ? (Cheer)((i * 7 + b.HomeScore + b.AwayScore) % 4) : (i & 1) == 0 ? Cheer.ArmsUp : Cheer.StickUp;
            var near = 1.9f;
            for (var k = 0; k < b.Players.Length; k++)
            {
                if (k == i || _goalies[i] >= 0 || _goalies[k] >= 0 || _sides[k] != _sides[i] || !b.Players[k].OnIce || b.Players[k].Down || (i != b.Scorer && k != b.Scorer)) continue;
                var to = Coords.ToUnity(b.Players[k].Position) - pos;
                to.y = 0;
                if (to.magnitude >= near) continue;
                near = to.magnitude;
                input.Pal = to;
            }
        }

        /// <summary>Whether men keep out of each other: not if the game's contact is off.</summary>
        private bool _solid;
        private readonly Post[] _posts = new Post[2 * Post.EachMan];

        /// <summary>The two men nearest him, if they're close enough to touch, as they were last drawn.</summary>
        private void Beside(MatchFrame b, int i, Vector3 pos, ref MotionInput input)
        {
            var (first, second) = (-1, -1);
            var (near, next) = (Touching, Touching);
            for (var k = 0; k < b.Players.Length && k < _figures.Length; k++)
            {
                if (k == i || !b.Players[k].OnIce) continue;
                var far = (_figures[k].Root.position - pos).magnitude;
                if (far < near) (second, next, first, near) = (first, near, k, far);
                else if (far < next) (second, next) = (k, far);
            }
            var count = 0;
            if (first >= 0) Post.Of(_figures[first].Model, _posts, ref count);
            if (second >= 0) Post.Of(_figures[second].Model, _posts, ref count);
            (input.Men, input.MenCount) = (_posts, count);
        }

        /// <summary>Further apart than this, metres, no arm or leg of one man reaches the other.</summary>
        private const float Touching = 1.7f;

        /// <summary>The man a carrier with a hand free holds off: the nearest opponent within an arm and a stride, from where the carrier is.</summary>
        private Vector3? Holding(MatchFrame b, int i, Vector3 pos)
        {
            Vector3? man = null;
            var near = 1.9f;
            for (var k = 0; k < b.Players.Length; k++)
            {
                if (_sides[k] == _sides[i] || _goalies[k] >= 0 || !b.Players[k].OnIce || b.Players[k].Down) continue;
                var to = Coords.ToUnity(b.Players[k].Position) - pos;
                to.y = 0;
                if (to.magnitude >= near) continue;
                near = to.magnitude;
                man = to;
            }
            return man;
        }

        /// <summary>Snow thrown the way he was going, when his edges bite.</summary>
        private void Spray(SkaterFigure f, Vector3 pos, Vector3 velocity, float dt)
        {
            if (f.Dig <= 0.05f || dt <= 0) return;
            // Ice shaved off in a sheet: thick low down and out in front of the blades, rising to about his hips, with a fine mist hanging after it.
            var hard = f.Dig * f.Dig;
            var way = velocity.sqrMagnitude > 0.01f ? velocity.normalized : Vector3.forward;
            Throw((60 + 460 * hard) * f.Dig * dt, false);
            Throw(70 * hard * dt, true);

            void Throw(float expected, bool mist)
            {
                var n = (int)expected + (UnityEngine.Random.value < expected - (int)expected ? 1 : 0);
                for (var k = 0; k < n; k++)
                {
                    var r = UnityEngine.Random.insideUnitSphere;
                    var u = UnityEngine.Random.value;
                    _snow.Emit(new ParticleSystem.EmitParams
                    {
                        position = pos + way * (0.10f + 0.12f * u) + new Vector3(r.x * 0.28f, 0.04f, r.z * 0.28f),
                        velocity = velocity * (0.45f + 0.55f * u) + new Vector3(r.x * 1.1f, (0.7f + 2.1f * u * hard) * (mist ? 0.9f : 1), r.z * 1.1f),
                        startSize = mist ? 0.25f + 0.35f * u : 0.025f + 0.10f * u * u,
                        startLifetime = mist ? 0.5f + 0.4f * u : 0.30f + 0.40f * u,
                        startColor = mist ? new Color(0.90f, 0.95f, 1f, 0.10f) : new Color(0.93f, 0.97f, 1f, 0.85f),
                        randomSeed = (uint)UnityEngine.Random.Range(1, int.MaxValue),
                    }, 1);
                }
            }
        }
    }
}
