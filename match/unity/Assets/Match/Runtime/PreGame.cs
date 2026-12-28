#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;
using Side = HockeyGM.Match.Sim.Side;

namespace HockeyGM.Game
{
    /// <summary>
    /// The evening before the puck drops: the building filling up, both teams warming up, the people in the seats, the lights going
    /// down, your team on its way out, the home team skating out one by one, the two lineups, the two goalies with what they've done
    /// this season, and the lights coming up. It's played by the game's own men, and the game itself hasn't begun: nothing here touches it.
    /// </summary>
    public sealed class PreGame
    {
        public enum Part { Building, Warmup, Crowd, Dark, Tunnel, Entrance, Lineups, Goalies, Faceoff }

        private static readonly (Part, float)[] Full =
        {
            (Part.Building, 5.5f), (Part.Warmup, 9), (Part.Crowd, 6), (Part.Dark, 5), (Part.Tunnel, 6.4f), (Part.Entrance, 10.5f), (Part.Lineups, 7), (Part.Goalies, 10), (Part.Faceoff, 5),
        };
        private static readonly (Part, float)[] Short = { (Part.Dark, 3.6f), (Part.Entrance, 10.5f), (Part.Goalies, 8), (Part.Faceoff, 4.5f) };
        private static readonly (Part, float)[] Card = { (Part.Faceoff, 6) };

        /// <summary>The names of the settings: all of it, the lights and the goalies, or only the card.</summary>
        public static readonly string[] Lengths = { "Full", "Short", "Off" };

        private readonly (Part Part, float Seconds)[] _plan;
        private readonly CoreMatch _m;
        private readonly MatchView _view;
        private readonly Transform _parent;
        private readonly Lens? _lens;
        private readonly ArenaView? _arena;
        private readonly SoundBooth? _booth;
        private readonly RinkTrim? _trim;
        private readonly LightShow? _lights;
        private readonly MatchFrame _start = new MatchFrame(), _a = new MatchFrame(), _b = new MatchFrame();
        private readonly Side _yours;
        private readonly int[] _homeSix, _awaySix;
        private readonly int[][] _skaters;
        private StageFilm? _walk;
        private readonly GameObject _pucks;
        private readonly Transform[] _puck = new Transform[14];
        private int _at = -1, _cut = -1, _said = -1;
        private float _t;
        private Vector3 _eye, _look;
        /// <summary>Which end the home team keeps: -1 or 1 along the ice.</summary>
        private readonly float _end;

        public Part Now => _plan[Mathf.Clamp(_at, 0, _plan.Length - 1)].Part;
        /// <summary>0 to 1 through this part, and the seconds it has been on.</summary>
        public float Through => Mathf.Clamp01(_t / _plan[_at].Seconds);
        public float Age => _t;
        public bool Over => _at >= _plan.Length;
        public float Seconds => _plan.Sum(p => p.Seconds);
        public int Parts => _plan.Length;
        public float Cheer { get; private set; }
        public float Buzz { get; private set; }
        public float Black { get; private set; }
        public float White { get; private set; }
        /// <summary>What's sharp, or null for all of it.</summary>
        public Vector3? Sharp { get; private set; }
        /// <summary>What everybody's looking at.</summary>
        public Vector3 Watched { get; private set; }
        /// <summary>The man who's being named, or -1; and in the lineups and for the goalies, whose turn it is.</summary>
        public int Named { get; private set; } = -1;
        public Side Turn { get; private set; }
        public int[] Six(Side s) => s == Side.Home ? _homeSix : _awaySix;
        public MatchFrame Frame => _b;

        public PreGame(int length, CoreMatch m, MatchView view, Side yours, Transform parent, Lens? lens, ArenaView? arena, SoundBooth? booth, RinkTrim? trim = null)
        {
            (_m, _view, _yours, _parent, _lens, _arena, _booth, _trim) = (m, view, yours, parent, lens, arena, booth, trim);
            _plan = length switch { 0 => Full, 1 => Short, _ => Card };
            _start.Capture(m);
            _b.CopyFrom(_start);
            _end = Mathf.Sign((float)m.Players[m.Home.Goalie].Position.X);
            (_homeSix, _awaySix) = (Starters(m, m.Home), Starters(m, m.Away));
            _skaters = new[] { Side.Home, Side.Away }.Select(s => m.Players.Where(p => p.Side == s && !p.IsGoalie).Select(p => p.Index).ToArray()).ToArray();
            _pucks = new GameObject("Warm-up pucks");
            _pucks.transform.SetParent(parent, false);
            var rubber = Mats.Hard(new Color(0.03f, 0.03f, 0.035f), 0.35f);
            for (var i = 0; i < _puck.Length; i++)
            {
                _puck[i] = Shapes.Primitive(PrimitiveType.Cylinder, "Puck", _pucks.transform, rubber).transform;
                _puck[i].localScale = new Vector3(0.0762f, 0.0127f, 0.0762f);
            }
            _pucks.SetActive(false);
            if (_plan.Length > 1)
                _lights = new LightShow(parent, view.Home.Cloth, view.Home.Second, Designs.Logo(view.Home.Design), arena != null ? arena.Heads() : Array.Empty<Vector3>(), arena is { Small: true });
            Next();
        }

        /// <summary>The goalie, the defence and the first line, as they come out.</summary>
        private static int[] Starters(CoreMatch m, TeamState t)
        {
            var l = t.Setup.Lines;
            var ids = new List<string> { t.Setup.StartingGoalie };
            if (l.Defense.Count > 0) ids.AddRange(l.Defense[0]);
            if (l.Forwards.Count > 0) ids.AddRange(l.Forwards[0]);
            return ids.Select(m.IndexOf).Where(i => i >= 0).Distinct().Take(6).ToArray();
        }

        public void Dispose()
        {
            _walk?.Dispose();
            _walk = null;
            _lights?.Dispose();
            if (Application.isPlaying) UnityEngine.Object.Destroy(_pucks);
            else UnityEngine.Object.DestroyImmediate(_pucks);
            Lights(1);
            _view.Stage(false);
            if (_trim != null) _trim.Open = true;
        }

        /// <summary>On to the next part of it.</summary>
        public void Next()
        {
            _walk?.Dispose();
            _walk = null;
            (_t, _cut, Named) = (0, -1, -1);
            if (++_at >= _plan.Length) return;
            var part = Now;
            _view.Stage(part != Part.Faceoff);
            _pucks.SetActive(part == Part.Warmup);
            // (Nobody's sitting down until they've all been out.)
            if (_trim != null) _trim.Open = part >= Part.Lineups;
            switch (part)
            {
                case Part.Building:
                    _booth?.Music(Sfx.OrganWalk, 0.8f);
                    break;
                case Part.Dark:
                    _booth?.Quiet();
                    _said = -1;
                    break;
                case Part.Tunnel:
                    var his = _yours == Side.Home ? _homeSix : _awaySix;
                    _walk = new StageFilm("walk", _m, his.Last(i => !_m.Players[i].IsGoalie), _view, _parent);
                    _walk.To(5.05f);
                    break;
                case Part.Entrance:
                    _booth?.Music(Sfx.Entrance, 1);
                    break;
                case Part.Faceoff:
                    if (_plan.Length == 1) _booth?.Music(Sfx.OrganWalk, 0.8f);
                    else
                    {
                        _booth?.Quiet();
                        _booth?.Say(Sfx.Roar, 0.6f);
                    }
                    break;
            }
        }

        // ------------------------------------------------------------------ frame by frame

        public void Step(Camera camera, float dt, bool film = true)
        {
            if (Over) return;
            _t += dt;
            if (_t >= _plan[_at].Seconds) Next();
            if (Over) return;
            (Black, White, Sharp, Watched) = (0, 0, null, Vector3.zero);
            if (Now == Part.Tunnel)
            {
                Out(camera, dt, film);
                return;
            }
            _a.CopyFrom(_b);
            _b.CopyFrom(_start);
            (_b.Tick, _b.Phase) = (_a.Tick + 1, MatchPhase.Stoppage);
            (_b.HomeTaker, _b.AwayTaker, _b.Carrier) = (-1, -1, -1);
            if (Now != Part.Faceoff)
                for (var i = 0; i < _b.Players.Length; i++) _b.Players[i].OnIce = false;
            switch (Now)
            {
                case Part.Building: Warm(dt, 0); Building(camera, dt, film); break;
                case Part.Warmup: Warm(dt, 5.5f); Warmup(camera, dt, film); break;
                case Part.Crowd: Warm(dt, 14.5f); Crowd(camera, dt, film); break;
                case Part.Dark: Dark(camera, dt, film); break;
                case Part.Entrance: Entrance(camera, dt, film); break;
                case Part.Lineups: Lineups(camera, dt, film); break;
                case Part.Goalies: Goalies(camera, dt, film); break;
                default: Faceoff(camera, dt, film); break;
            }
            for (var i = 0; i < _b.Players.Length; i++)
                if (!_b.Players[i].OnIce) _pace[i] = null;
            if (Now == Part.Faceoff) _view.Apply(_start, _start, 1, -1, camera, -1, dt);
            else _view.Apply(_a, _b, 1, -1, camera, -1, dt);
            if (Now == Part.Lineups) Stand();
        }

        private static float Ease(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(t));

        /// <summary>The building's own lights, 0 to 1.</summary>
        private void Lights(float on, float near = -1)
        {
            _lens?.Lit(on, near < 0 ? Mathf.Lerp(0.17f, 1, on) : near);
            if (_arena != null) _arena.House = Mathf.Lerp(0.15f, 1, on);
        }

        private void Shoot(Camera camera, int cut, Vector3 eye, Vector3 look, float fov, float quick, float dt, bool film)
        {
            if (!film) return;
            var fresh = cut != _cut;
            _cut = cut;
            _eye = fresh ? eye : Vector3.Lerp(_eye, eye, 1 - Mathf.Exp(-quick * dt));
            _look = fresh ? look : Vector3.Lerp(_look, look, 1 - Mathf.Exp(-quick * dt));
            camera.transform.SetPositionAndRotation(_eye, Quaternion.LookRotation(_look - _eye, Vector3.up));
            camera.fieldOfView = fov;
        }

        /// <summary>Where a man is and how he got there: his way and his pushes come from the path he's on.</summary>
        private void Skate(int i, Func<float, Vector3> path, float t, Vector3? face = null)
        {
            const float h = 0.05f;
            var (was, at, next) = (path(t - h), path(t), path(t + h));
            var go = (next - was) / (2 * h);
            var push = (next - 2 * at + was) / (h * h);
            Put(i, at, face ?? (go.magnitude > 0.3f ? go : Vector3.right * -_end), go, push);
        }

        private readonly Vector3?[] _pace = new Vector3?[64];

        private void Put(int i, Vector3 at, Vector3 face, Vector3 go, Vector3 push = default)
        {
            ref var p = ref _b.Players[i];
            var way = face.normalized;
            p.OnIce = true;
            p.Position = Coords.ToCore(at);
            p.Velocity = Coords.ToCore(go);
            p.Facing = Math.Atan2(way.z, way.x);
            p.Move = go.magnitude > 0.5f ? Coords.ToCore(way) : Vec2.Zero;
            (p.Down, p.DownTicks, p.StumbleTicks, p.Knock, p.Action, p.Drawback, p.HandOff) = (false, 0, 0, default, ActionKind.None, 0, 0);
            var hand = (float)_m.Players[i].Hand;
            p.Blade = Coords.ToCore(at + way * 0.95f + Vector3.Cross(Vector3.up, way) * (0.45f * hand));
            // (The tick before, so that he's seen to push: as much as he does in a sixtieth of a second.)
            ref var q = ref _a.Players[i];
            q = p;
            q.Velocity = Coords.ToCore(go - Vector3.ClampMagnitude(push, 9) / CoreInfo.TickRate);
        }

        private static Vector3 Curve(Vector3[] p, float u)
        {
            // Once round a closed line through these, u from 0 to 1.
            var n = p.Length;
            var x = Mathf.Repeat(u, 1) * n;
            var k = (int)x;
            var t = x - k;
            var (a, b, c, d) = (p[(k + n - 1) % n], p[k % n], p[(k + 1) % n], p[(k + 2) % n]);
            return 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));
        }

        // ------------------------------------------------------------------ warming up

        private const float Loop = 9.9f, Lets = 5.2f;

        /// <summary>In from the middle, a shot from the slot, round by the boards and back: for a net at +x.</summary>
        private static readonly Vector3[] Rush =
        {
            new Vector3(6.5f, 0, 1.0f), new Vector3(10.5f, 0, 2.6f), new Vector3(14.5f, 0, 2.2f), new Vector3(18.2f, 0, 0.8f), new Vector3(21.2f, 0, -2.6f), new Vector3(19.2f, 0, -6.4f), new Vector3(13.8f, 0, -6.8f), new Vector3(8.4f, 0, -4.2f),
        };

        /// <summary>Both teams, each in its own end: most go round, some come in and shoot, and two are talking at the middle.</summary>
        /// <param name="from">How long they've been at it when this part begins.</param>
        private void Warm(float dt, float from)
        {
            var t = from + _t + 20;
            var pucks = 0;
            _b.ShotOnNet = false;
            for (var s = 0; s < 2; s++)
            {
                var end = s == 0 ? _end : -_end;
                var men = _skaters[s];
                Vector3 There(Vector3 v) => new Vector3(v.x * end, 0, v.z * end);
                var goalie = s == 0 ? _m.Home.Goalie : _m.Away.Goalie;
                var net = There(new Vector3((float)RinkGeometry.GoalLineX, 0, 0));
                Put(goalie, net - Vector3.right * (end * 1.25f), Vector3.right * -end, Vector3.zero);
                for (var k = 0; k < men.Length && k < 13; k++)
                {
                    var i = men[k];
                    if (k < 1)
                    {
                        // By the red line, with a man he used to play with.
                        Put(i, new Vector3(end * 0.85f, 0, 1.3f + 0.05f * Mathf.Sin(t * 0.7f)), new Vector3(-end, 0, 0.15f), Vector3.zero);
                        continue;
                    }
                    if (k < 4)
                    {
                        var began = (k - 1) * Loop / 3 + (s == 0 ? 0 : 1.4f);
                        var u = Mathf.Repeat(t - began, Loop);
                        Skate(i, x => There(Curve(Rush, x / Loop)), u);
                        Shot(i, u, end, net, pucks++, ref _b.Players[i]);
                        continue;
                    }
                    // Round and round: some a lane further in than others.
                    var lane = k % 3 * 0.75f;
                    var pace = 0.385f;
                    var turn = -t * pace * end * (s == 0 ? 1 : -1) * end + (k - 4) * Mathf.PI * 2 / 9 + 0.12f * Mathf.Sin(t * 0.4f + k * 2);
                    var centre = new Vector3(end * 15.4f, 0, 0);
                    Skate(i, x =>
                    {
                        var a = turn - (x - t) * pace * (s == 0 ? 1 : -1);
                        return centre + new Vector3(Mathf.Cos(a) * (13.0f - lane), 0, Mathf.Sin(a) * (11.6f - lane));
                    }, t);
                    if (k % 3 == 1) Carry(i, t + k, pucks++);
                }
            }
            for (var i = pucks; i < _puck.Length; i++) _puck[i].gameObject.SetActive(false);
            _pucks.SetActive(true);
        }

        private void Lay(int k, Vector3 at)
        {
            if (k >= _puck.Length) return;
            _puck[k].gameObject.SetActive(true);
            _puck[k].position = at + Vector3.up * 0.0127f;
        }

        /// <summary>A puck on his stick, from side to side.</summary>
        private void Carry(int i, float t, int k)
        {
            ref var p = ref _b.Players[i];
            var at = Coords.ToUnity(p.Blade);
            var across = Vector3.Cross(Vector3.up, Coords.Direction(p.Facing));
            at += across * (0.13f * Mathf.Sin(t * 5.2f));
            p.Blade = Coords.ToCore(at);
            _a.Players[i].Blade = p.Blade;
            Lay(k, at + across * (0.05f * -Mathf.Sign(Mathf.Cos(t * 5.2f))));
        }

        private void Shot(int i, float u, float end, Vector3 net, int k, ref PlayerFrame p)
        {
            var spec = ActionSpec.Of(ActionKind.WristShot);
            var tick = (int)((u - Lets) * CoreInfo.TickRate) + spec.Windup;
            if (tick < 0) Carry(i, u, k);
            if (tick < 0 || tick >= spec.Windup + spec.Release + spec.Recovery && u < Lets) return;
            if (tick < spec.Windup + spec.Release + spec.Recovery)
            {
                p.Action = ActionKind.WristShot;
                (p.ActionPhase, p.ActionTicks) = tick < spec.Windup ? (ActionPhase.Windup, tick) : tick < spec.Windup + spec.Release ? (ActionPhase.Release, tick - spec.Windup) : (ActionPhase.Recovery, tick - spec.Windup - spec.Release);
                _a.Players[i].Action = p.Action;
                p.Aim = Coords.ToCore(net);
            }
            if (u < Lets)
            {
                Lay(k, Coords.ToUnity(p.Blade));
                return;
            }
            // Gone: at the goalie, or by him, and then wherever it ends up.
            var from = new Vector3(Curve(Rush, Lets / Loop).x * end, 0, Curve(Rush, Lets / Loop).z * end) + Vector3.right * (end * 1.1f);
            var round = i * 7 % 5;
            var high = 0.25f + 0.17f * round;
            var goal = net + new Vector3(round is 1 or 3 ? end * 0.25f : -end * 1.55f, high, (round - 2) * 0.36f);
            const float quick = 27;
            var fly = (goal - from).magnitude / quick;
            var gone = u - Lets;
            Vector3 at;
            if (gone < fly)
            {
                at = Vector3.Lerp(from, goal, gone / fly);
                var goes = (goal - from).normalized * quick;
                _b.Puck = new Vec3(at.x, at.z, at.y);
                _a.Puck = new Vec3(at.x - goes.x / 60, at.z - goes.z / 60, at.y - goes.y / 60);
                (_b.ShotOnNet, _b.ShotSide) = (true, _m.Players[i].Side == Side.Home ? Side.Away : Side.Home);
            }
            else
            {
                var t = gone - fly;
                var back = round is 1 or 3 ? new Vector3(end * 0.45f, 0, 0.1f) : new Vector3(-end * 1.6f, 0, (round - 2) * 1.7f + 1.1f);
                at = goal + back * (1 - Mathf.Exp(-1.5f * t));
                at.y = Mathf.Max(0, high - 4.9f * t * t);
            }
            Lay(k, at);
        }

        private void Building(Camera camera, float dt, bool film)
        {
            Lights(1);
            (Buzz, Cheer) = (0.35f, 0.08f);
            Black = Mathf.Clamp01(1 - _t / 0.9f);
            Watched = new Vector3(_end * 12, 0, 0);
            // From the top of the stands, down over the people's heads.
            var k = Ease(_t / 6.5f);
            var small = _arena is { Small: true };
            var (far, high) = small ? (17.5f, 7.6f) : (27, 15.5f);
            Shoot(camera, 0, new Vector3(_end * Mathf.Lerp(30, 21, k), Mathf.Lerp(high, high * 0.66f, k), -Mathf.Lerp(far, far * 0.77f, k)), new Vector3(_end * Mathf.Lerp(0, 9, k), 0, 1.5f), Mathf.Lerp(58, 46, k), 40, dt, film);
        }

        private void Warmup(Camera camera, float dt, bool film)
        {
            Lights(1);
            (Buzz, Cheer) = (0.4f, 0.1f);
            Watched = new Vector3(_end * 16, 0, 0);
            if (_t < 4.8f)
            {
                // Low on the ice, by the slot: they come right by.
                var k = _t / 4.8f;
                Shoot(camera, 0, new Vector3(_end * Mathf.Lerp(8.2f, 9.8f, k), 0.72f, -_end * 7.6f), new Vector3(_end * Mathf.Lerp(17, 20, k), 1.05f, _end * 0.6f), 44, 30, dt, film);
            }
            else
            {
                var k = (_t - 4.8f) / 4.2f;
                Shoot(camera, 1, new Vector3(-_end * 24.2f, 1.5f, -_end * (3.4f - k)), new Vector3(-_end * 14, 0.95f, _end * (0.8f - k)), 48, 30, dt, film);
            }
        }

        // ------------------------------------------------------------------ the people

        private void Crowd(Camera camera, float dt, bool film)
        {
            Lights(1);
            Buzz = 0.6f;
            Cheer = Mathf.Lerp(0.25f, 0.62f, Ease(_t / 1.5f));
            // Over the glass and up into them, with a long lens: they've seen the camera.
            var small = _arena is { Small: true };
            if (_t < 2.1f)
            {
                var x = -_end * 18.5f + _t * 0.55f;
                Shoot(camera, 0, new Vector3(x, 3.4f, 5.5f), new Vector3(x - 1.2f + _t * 0.3f, 2.35f, 17.6f), 24, 40, dt, film);
            }
            else if (_t < 4.1f)
            {
                var k = _t - 2.1f;
                Shoot(camera, 1, new Vector3(_end * 15.5f, 3.3f, -4.6f + k * 0.4f), new Vector3(_end * 36.2f, 3.2f, -7.4f + k * 0.9f), 21, 40, dt, film);
            }
            else
            {
                var k = _t - 4.1f;
                var up = small ? 4.2f : 12.6f;
                Shoot(camera, 2, new Vector3(-_end * 3 + k * 0.7f, small ? 4 : 7.5f, 3.5f), new Vector3(_end * 8 + k * 1.6f, up, small ? 20 : 32), 34, 40, dt, film);
            }
            Watched = camera.transform.position;
        }

        // ------------------------------------------------------------------ the lights go down

        private void Dark(Camera camera, float dt, bool film)
        {
            // Bank by bank, and then only the phones.
            var banks = _t < 0.45f ? 1 : _t < 0.75f ? 0.62f : _t < 1.05f ? 0.30f : _t < 1.35f ? 0.12f : 0;
            Lights(banks);
            var bank = _t < 0.45f ? 0 : _t < 0.75f ? 1 : _t < 1.05f ? 2 : _t < 1.35f ? 3 : 4;
            if (_said >= 0 && bank > _said) _booth?.Say(bank < 4 ? Sfx.Boards : Sfx.Roar, bank < 4 ? 0.35f : 0.8f);
            _said = bank;
            Buzz = Mathf.Lerp(0.5f, 1, Ease(_t / 1.5f));
            Cheer = Ease((_t - 1) / 0.8f) * 0.85f;
            var lamps = Ease((_t - 2.1f) / 0.5f);
            _lights?.Set(lamps, Ease((_t - 0.9f) / 1.8f));
            _lights?.Point(_t + 4, dt, (Mathf.Lerp(4, 13, Ease((_t - 2.2f) / 1.4f)), 0.8f));
            Watched = new Vector3(0, 0, 0);
            var small = _arena is { Small: true };
            var k = Ease(_t / 5.5f);
            Shoot(camera, 0, new Vector3(-_end * Mathf.Lerp(24, 17, k), small ? 7.5f : Mathf.Lerp(13, 9, k), -Mathf.Lerp(16, 12, k)), new Vector3(_end * 4, 1.5f, 4), 56, 40, dt, film);
        }

        // ------------------------------------------------------------------ out they come

        private void Out(Camera camera, float dt, bool film)
        {
            _lights?.Set(0, 0);
            _lens?.Lit(0, 0.16f);
            // Two pictures of it: his face, and all of them on their way into the light.
            if (_cut != 9 && _walk!.Age > 7.7f)
            {
                _cut = 9;
                _walk.To(9.5f);
            }
            _walk!.Step(camera, dt, film);
            (Buzz, Cheer, White) = (Mathf.Max(0.35f, _walk.Buzz), _walk.Cheer, _walk.White);
            Black = Mathf.Clamp01(1 - _t / 0.4f);
            Watched = _walk.Watched ?? Vector3.zero;
            Sharp = _walk.Watched;
        }

        private const float Each = 1.12f;

        /// <summary>From the corner by their own net, across the middle, and round the far side.</summary>
        private Vector3 Way(float d)
        {
            Vector3 P(float x, float z) => new Vector3(_end * x, 0, _end * z);
            // (Metres along: a line through these, each about as far from the last.)
            var p = new[] { P(27.0f, -9.4f), P(24.6f, -8.0f), P(18.6f, -4.6f), P(12.0f, -1.6f), P(5.0f, 0.5f), P(-2.2f, 1.2f), P(-9.0f, 3.4f), P(-13.0f, 8.2f), P(-9.0f, 11.0f), P(-1.8f, 11.2f), P(5.4f, 11.1f), P(12.6f, 10.8f), P(18.6f, 8.0f) };
            var x = Mathf.Clamp(d / 6.9f + 0.6f, 0, p.Length - 1.001f);
            var k = (int)x;
            var t = x - k;
            var (a, b, c, e) = (p[Mathf.Max(0, k - 1)], p[k], p[k + 1], p[Mathf.Min(p.Length - 1, k + 2)]);
            return 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - e) * (t * t) + (3 * b - a - 3 * c + e) * (t * t * t));
        }

        private void Entrance(Camera camera, float dt, bool film)
        {
            Lights(0);
            (Buzz, Cheer) = (1, 0.92f);
            White = _at > 0 && _plan[_at - 1].Part == Part.Tunnel ? Mathf.Clamp01(1 - _t / 0.5f) : 0;
            var men = _homeSix.Concat(_skaters[0].Where(i => !_homeSix.Contains(i))).ToArray();
            const float pace = 7.4f, first = 0.35f;
            var on = _end * new Vector3(26, 0, -9);
            Vector3? before = null;
            for (var k = 0; k < men.Length; k++)
            {
                // The rest of them come in a bunch, after the six who are named.
                var began = first + (k < 6 ? k * Each : 6 * Each + 0.25f + (k - 6) * 0.42f);
                var t = _t - began;
                if (t < 0 || t * pace > 76) continue;
                var lane = k < 6 ? 0 : (k % 2 == 0 ? 0.7f : -0.7f);
                Skate(men[k], x =>
                {
                    var at = Way(Mathf.Max(0, x) * pace);
                    return at + new Vector3(0, 0, lane);
                }, t);
                // (His name when he's out of the smoke, and not while the last one's still in the picture.)
                if (k < 6 && t > 0.7f)
                {
                    if (k > 0) before = Way((t + Each) * pace);
                    on = Way(Mathf.Max(0, t) * pace);
                    Named = men[k];
                }
            }
            if (_t > first + 6 * Each + 0.5f) Named = -1;
            _b.Puck = new Vec3(-_end * 6, 0, 1.2);
            Watched = on;
            var way = new Vector3(-_end * 0.88f, 0, _end * 0.48f);
            _lights?.Set(1, 0.85f);
            _lights?.Gate(new Vector3(_end * 25.6f, 0, -_end * 8.6f), way, 1);
            _lights?.Point(_t, dt, (13, 0.75f), on, before);
            if (_t < first + 3 * Each + 0.25f)
            {
                // Low, looking at where they come from: out of the smoke, with the lamp behind them.
                Shoot(camera, 0, new Vector3(_end * 11.4f, 0.62f, _end * 0.9f), Vector3.Lerp(new Vector3(_end * 23, 1.15f, -_end * 7.4f), on + Vector3.up * 1.15f, 0.35f), 40, 5, dt, film);
                Sharp = on;
            }
            else if (_t < first + 6 * Each + 0.1f)
                // From the boards on the other side: they go by one after another, from the smoke into the lamps.
                Shoot(camera, 1, new Vector3(_end * 12.6f, 1.25f, -_end * 8.4f), Vector3.Lerp(new Vector3(_end * 17.4f, 1.1f, -_end * 3.8f), on + Vector3.up * 1.1f, 0.5f), 46, 4, dt, film);
            else
            {
                var k = _t - (first + 6 * Each + 0.1f);
                Shoot(camera, 2, new Vector3(-_end * (15 - k * 0.8f), 8.6f - k * 0.5f, -8.5f), new Vector3(_end * 5, 0, 1), 52, 40, dt, film);
            }
        }

        // ------------------------------------------------------------------ on the blue lines

        private void Lineups(Camera camera, float dt, bool film)
        {
            Lights(0.05f, 0.15f);
            (Buzz, Cheer) = (0.8f, 0.35f);
            _lights?.Set(0.75f, 0.6f);
            Turn = _t < 3.5f ? Side.Away : Side.Home;
            var t = _t < 3.5f ? _t : _t - 3.5f;
            var line = (float)RinkGeometry.BlueLineX - 0.6f;
            foreach (var s in new[] { Side.Home, Side.Away })
            {
                var end = s == Side.Home ? _end : -_end;
                var six = Six(s);
                for (var k = 0; k < six.Length; k++) Put(six[k], new Vector3(end * line, 0, (k - 2.5f) * 1.7f * end), new Vector3(-end, 0, 0), Vector3.zero);
            }
            var side = Turn == Side.Home ? _end : -_end;
            // Along the faces, one after another.
            var z = Mathf.Lerp(-5.6f, 4.0f, t / 3.5f) * side;
            var mid = new Vector3(side * line, 0, z + side * 1.1f);
            _b.Puck = new Vec3(0, z, 2.4);
            Watched = new Vector3(0, 0, 0);
            _lights?.Point(_t + 20, dt, (11, 0.5f), mid);
            Shoot(camera, Turn == Side.Home ? 1 : 0, new Vector3(side * (line - 2.9f), 1.62f, z - side * 0.9f), mid + Vector3.up * 1.52f + new Vector3(0, 0, -side * 0.60f), 38, 40, dt, film);
            Sharp = mid;
            Named = Six(Turn)[Mathf.Clamp(Mathf.RoundToInt(mid.z * side / 1.7f + 2.5f), 0, Six(Turn).Length - 1)];
        }

        /// <summary>For this they stand like people, and not like players waiting for a puck.</summary>
        private void Stand()
        {
            foreach (var six in new[] { _homeSix, _awaySix })
                for (var k = 0; k < six.Length; k++)
                    if (!_m.Players[six[k]].IsGoalie) _view.Figure(six[k]).Motion.Stand(_t + k * 1.7f);
        }

        // ------------------------------------------------------------------ the goalies

        private void Goalies(Camera camera, float dt, bool film)
        {
            var half = _plan[_at].Seconds / 2;
            Turn = _t < half ? Side.Away : Side.Home;
            var t = Turn == Side.Away ? _t : _t - half;
            (Buzz, Cheer) = (0.75f, Turn == Side.Home ? 0.75f * Mathf.Clamp01(1.4f - t * 0.4f) : 0.12f);
            Lights(0.05f, 0.16f);
            _lights?.Set(0.8f, 0.5f);
            var end = Turn == Side.Home ? _end : -_end;
            var i = Turn == Side.Home ? _m.Home.Goalie : _m.Away.Goalie;
            Named = i;
            var net = new Vector3(end * (float)RinkGeometry.GoalLineX, 0, 0);
            // From post to post and back, and then he waits.
            Skate(i, x => net + new Vector3(-end * 1.15f, 0, 0.62f * Mathf.Sin(Mathf.Min(x, 2.6f) * 2.4f)), t, new Vector3(-end, 0, 0));
            _b.Puck = new Vec3(end * 12, 0, 0.6);
            Watched = net;
            _lights?.Point(_t + 30, dt, (12, 0.35f), net - Vector3.right * (end * 1.2f));
            var k = Ease(t / half);
            // (He's to one side of the picture: on the other is what he has done.)
            var eye = net + new Vector3(-end * Mathf.Lerp(6.3f, 4.9f, k), Mathf.Lerp(0.55f, 1.0f, k), end * Mathf.Lerp(2.3f, 1.2f, k));
            var look = net + new Vector3(-end * 1.15f, 1.02f, 0);
            var right = Vector3.Cross(Vector3.up, (look - eye).normalized);
            Shoot(camera, Turn == Side.Home ? 1 : 0, eye, look + right * 0.98f, 38, 40, dt, film);
            Sharp = look;
        }

        // ------------------------------------------------------------------ and the lights come up

        private void Faceoff(Camera camera, float dt, bool film)
        {
            if (_plan.Length > 1)
            {
                // Up again at once, as they do, and a flicker as they catch.
                var on = _t < 0.12f ? 0.1f : _t < 0.2f ? 0.55f : _t < 0.28f ? 0.3f : 1;
                Lights(Mathf.Min(1, on * Ease(0.5f + _t / 1.2f)));
                _lights?.Set(1 - Ease(_t / 0.35f), 1 - Ease(_t / 1.2f));
                _lights?.Point(_t, dt, (12, 0.4f));
                (Buzz, Cheer) = (0.8f, Mathf.Lerp(0.95f, 0.2f, Ease(_t / 4)));
            }
            else (Buzz, Cheer) = (0.4f, 0.1f);
            if (film) Opening.Film(camera, Through);
        }
    }
}
