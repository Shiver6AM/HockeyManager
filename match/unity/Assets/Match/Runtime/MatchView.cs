#nullable enable
using System;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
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
    public sealed class MatchView : MonoBehaviour
    {
        /// <summary>The puck is drawn about this share of the screen's height across: the real one, 7.6 cm, is a few pixels.</summary>
        public const float PuckOnScreen = 0.018f;
        private static readonly Color PuckGlow = new Color(1f, 0.42f, 0f);

        private SkaterFigure[] _figures = Array.Empty<SkaterFigure>();
        private float[] _heights = Array.Empty<float>();
        /// <summary>The side of each goalie, -1 for skaters.</summary>
        private int[] _goalies = Array.Empty<int>();
        /// <summary>What the teams wear in this game.</summary>
        public Color HomeColour { get; private set; }
        public Color HomeTrim { get; private set; }
        public Color AwayColour { get; private set; }
        private Side[] _sides = Array.Empty<Side>();
        /// <summary>Whose names show on the ice.</summary>
        public Names Named = Names.Everyone;
        public Side You = Side.Home;
        private Transform _puck = null!;
        private Transform _disc = null!;
        private Transform _glow = null!;
        private Transform _post = null!;
        private TrailRenderer _trail = null!;
        private ParticleSystem _snow = null!;

        public Transform Puck => _puck;
        /// <summary>How wide the puck is drawn, metres.</summary>
        public float PuckDrawn => _disc.localScale.x;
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

        /// <summary>The team's own second colour where it stands out from the jersey, or else plain white or black.</summary>
        private static Color Trim(Color jersey, System.Collections.Generic.List<string> colours)
        {
            foreach (var c in colours)
                if (Shapes.Parse(c, jersey) is var other && Distance(jersey, other) > 0.45f) return other;
            return jersey.grayscale > 0.55f ? new Color(0.1f, 0.1f, 0.1f) : Color.white;
        }

        private void Bind(CoreMatch match)
        {
            var home = Shapes.Parse(match.Setup.Home.Colors.Count > 0 ? match.Setup.Home.Colors[0] : null, new Color(0.15f, 0.3f, 0.8f));
            var away = Shapes.Parse(match.Setup.Away.Colors.Count > 0 ? match.Setup.Away.Colors[0] : null, new Color(0.8f, 0.15f, 0.15f));
            // Two dark or two similar colours are hard to tell apart: the away side wears its second colour, or white.
            if (Distance(home, away) < 0.35f)
                away = Shapes.Parse(match.Setup.Away.Colors.Count > 1 ? match.Setup.Away.Colors[1] : null, Color.white);
            if (Distance(home, away) < 0.35f) away = Color.white;

            var homeTrim = Trim(home, match.Setup.Home.Colors);
            (HomeColour, HomeTrim, AwayColour) = (home, homeTrim, away);
            var awayTrim = Trim(away, match.Setup.Away.Colors);
            var font = Resources.Load<Font>("UI/Oswald-Medium") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _figures = new SkaterFigure[match.Players.Count];
            _heights = new float[match.Players.Count];
            _goalies = new int[match.Players.Count];
            _sides = match.Players.Select(p => p.Side).ToArray();
            for (var i = 0; i < match.Players.Count; i++)
            {
                var p = match.Players[i];
                var colour = p.Side == Side.Home ? home : away;
                var trim = p.Side == Side.Home ? homeTrim : awayTrim;
                _heights[i] = (float)p.BodyHeight;
                _goalies[i] = p.IsGoalie ? (int)p.Side : -1;
                _figures[i] = new SkaterFigure(Label(p.Setup), p.IsGoalie, p.IsGoalie ? 1 : p.Hand, _heights[i], (float)(p.IsGoalie ? 0.5 : p.Radius), colour, trim, transform, font);
            }

            _puck = new GameObject("Puck").transform;
            _puck.SetParent(transform, false);
            _disc = Shapes.Primitive(PrimitiveType.Cylinder, "Disc", _puck, Mats.Flat(new Color(0.02f, 0.02f, 0.02f))).transform;
            _glow = Shapes.Primitive(PrimitiveType.Cylinder, "Glow", transform, Mats.Flat(PuckGlow)).transform;
            _post = Shapes.Primitive(PrimitiveType.Cube, "Height", transform, Mats.Flat(PuckGlow)).transform;
            _trail = new GameObject("Trail").AddComponent<TrailRenderer>();
            _trail.transform.SetParent(transform, false);
            _trail.sharedMaterial = Mats.Lines();
            _trail.time = 0.35f;
            _trail.minVertexDistance = 0.1f;
            _trail.startColor = new Color(PuckGlow.r, PuckGlow.g, PuckGlow.b, 0.75f);
            _trail.endColor = new Color(PuckGlow.r, PuckGlow.g, PuckGlow.b, 0);
            SizePuck(0.25f);

            _snow = new GameObject("Snow").AddComponent<ParticleSystem>();
            _snow.transform.SetParent(transform, false);
            var main = _snow.main;
            main.playOnAwake = false;
            main.maxParticles = 1500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.8f;
            var emission = _snow.emission;
            emission.enabled = false;
            var fade = _snow.sizeOverLifetime;
            fade.enabled = true;
            fade.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.2f));
            _snow.GetComponent<ParticleSystemRenderer>().sharedMaterial = Mats.Lines();
        }

        private void SizePuck(float across)
        {
            across = Mathf.Max(across, (float)(2 * PuckState.Radius));
            _disc.localScale = new Vector3(across, Mathf.Max((float)(PuckState.Thickness / 2), across * 0.12f), across);
            _disc.localPosition = Vector3.up * (_disc.localScale.y + 0.02f);
            _glow.localScale = new Vector3(across * 2.1f, 0.003f, across * 2.1f);
            _trail.startWidth = across * 0.9f;
            _trail.endWidth = across * 0.2f;
        }

        /// <summary>His number if he has one (HockeyManager doesn't assign them yet), else his last name.</summary>
        public static string Label(PlayerSetup p) => p.Number?.ToString() ?? (string.IsNullOrEmpty(p.LastName) ? p.Pos : p.LastName);

        private static float Distance(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        /// <summary>Draw <paramref name="t"/> of the way from frame a to frame b (0..1).</summary>
        /// <param name="controlled">The skater you control (ringed in yellow), or -1.</param>
        /// <param name="passTarget">The teammate a pass would go to (ringed in cyan), or -1.</param>
        /// <param name="dt">Match seconds since the last draw, for strides, leans and snow (0 when paused).</param>
        public void Apply(MatchFrame a, MatchFrame b, float t, int controlled = -1, Camera? camera = null, int passTarget = -1, float dt = 0)
        {
            for (var i = 0; i < _figures.Length && i < b.Players.Length; i++)
            {
                var f = _figures[i];
                var pa = a.Players.Length > i ? a.Players[i] : b.Players[i];
                var pb = b.Players[i];
                f.Show(pb.OnIce);
                if (!pb.OnIce) continue;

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
                Spray(f, pos, velocity, dt);
            }

            var puck = Coords.ToUnity(MatchFrame.LerpPuck(a, b, t));
            var jumped = (puck - _puck.position).sqrMagnitude > 9;
            _puck.position = puck;
            if (camera != null)
            {
                var far = Vector3.Distance(camera.transform.position, puck);
                SizePuck(PuckOnScreen * 2 * far * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2));
            }
            _glow.position = new Vector3(puck.x, 0.018f, puck.z);
            // Off the ice, a post down to its spot shows how high it is.
            _post.gameObject.SetActive(puck.y > 0.15f);
            _post.position = new Vector3(puck.x, puck.y / 2, puck.z);
            _post.localScale = new Vector3(0.05f, puck.y, 0.05f);
            _trail.transform.position = puck + Vector3.up * 0.03f;
            if (jumped) _trail.Clear();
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
                Drawback = Mathf.Clamp01(p.Drawback / 20f), Dt = dt,
            };
            if (_goalies[i] < 0) return input;
            var x = pos.x > 0 ? RinkGeometry.GoalLineX : -RinkGeometry.GoalLineX;
            input.ShotAt = new Vector3((float)x, (float)b.ShotZ, (float)b.ShotY);
            input.ShotComing = b.ShotOnNet && (int)b.ShotSide != _goalies[i];
            input.Save = input.ShotComing ? b.ShotSave : SaveKind.None;
            var puck = Coords.ToUnity(b.Puck);
            input.Scramble = !b.PuckInNet && b.Carrier != i && puck.y < 0.5f && (puck - pos).magnitude < 2.2f && Mathf.Abs(puck.x) < RinkGeometry.GoalLineX;
            return input;
        }

        /// <summary>Snow thrown the way he was going, when his edges bite.</summary>
        private void Spray(SkaterFigure f, Vector3 pos, Vector3 velocity, float dt)
        {
            if (f.Dig <= 0.05f || dt <= 0) return;
            var expected = f.Dig * 160 * dt;
            var n = (int)expected + (UnityEngine.Random.value < expected - (int)expected ? 1 : 0);
            for (var k = 0; k < n; k++)
            {
                var r = UnityEngine.Random.insideUnitSphere;
                _snow.Emit(new ParticleSystem.EmitParams
                {
                    position = pos + new Vector3(r.x * 0.3f, 0.05f, r.z * 0.3f),
                    velocity = velocity * 0.75f + new Vector3(r.x * 1.6f, 1f + Mathf.Abs(r.y) * 1.6f, r.z * 1.6f),
                    startSize = 0.1f + UnityEngine.Random.value * 0.16f,
                    startLifetime = 0.35f + UnityEngine.Random.value * 0.35f,
                    startColor = new Color(0.55f, 0.72f, 0.9f, 0.95f),
                }, 1);
            }
        }
    }
}
