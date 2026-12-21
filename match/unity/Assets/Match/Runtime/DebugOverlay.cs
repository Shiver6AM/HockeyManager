#nullable enable
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// The debug overlay: each skater's intended skating direction, his action and phase, his role,
    /// target spot and decision when the input source can say (the AI from stage 5), who has the
    /// puck, and the loose puck's predicted path.
    /// </summary>
    public sealed class DebugOverlay : MonoBehaviour
    {
        public bool Visible = true;
        public IDebugSource? Source;

        private CoreMatch? _match;
        private Camera? _camera;
        private readonly List<LineRenderer> _lines = new List<LineRenderer>();
        private int _used;
        private readonly List<Vec3> _path = new List<Vec3>();
        private readonly List<(Vector3 at, string text, Color colour)> _labels = new List<(Vector3, string, Color)>();
        private Material? _lineMat;
        private GUIStyle? _style;

        public void Show(CoreMatch match, Camera camera)
        {
            _match = match;
            _camera = camera;
        }

        private void LateUpdate()
        {
            _used = 0;
            _labels.Clear();
            if (Visible && _match != null) Draw(_match);
            for (var i = _used; i < _lines.Count; i++) _lines[i].enabled = false;
        }

        private void Draw(CoreMatch m)
        {
            foreach (var p in m.Players)
            {
                if (!p.OnIce) continue;
                var at = Coords.ToUnity(p.Position, 0.05);
                var move = p.Intent.Move;
                if (move.Length > 0.05) Line(Color.cyan, at, Coords.ToUnity(p.Position + move * 2.0, 0.05));
                var text = p.Action == ActionKind.None ? "" : $"{p.Action} {p.ActionPhase}";
                if (p.DownTicks > 0) text = "down";
                if (Source != null && Source.Describe(m, p.Index, out var note))
                {
                    if (note.Target is Vec2 target) Line(Color.magenta, at, Coords.ToUnity(target, 0.05));
                    text = $"{note.Role} {note.Decision} {text}".Trim();
                }
                if (m.Puck.Carrier == p.Index) Circle(Color.yellow, p.Position, p.Radius + 0.3);
                if (text.Length > 0) _labels.Add((Coords.ToUnity(p.Position, p.BodyHeight + 0.9), text, Color.white));
            }
            if (m.Puck.Carrier < 0)
            {
                PuckPrediction.Predict(m.Puck.Position, m.Puck.Velocity, m.Puck.InNet, 90, _path);
                var pts = new Vector3[_path.Count];
                for (var i = 0; i < pts.Length; i++) pts[i] = Coords.ToUnity(_path[i]) + Vector3.up * 0.02f;
                Polyline(new Color(1f, 0.5f, 0f), pts);
            }
        }

        private LineRenderer Next(Color c)
        {
            if (_used == _lines.Count)
            {
                var go = new GameObject("Debug line");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.widthMultiplier = 0.06f;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _lineMat ??= Mats.Lines();
                if (_lineMat != null) lr.sharedMaterial = _lineMat;
                _lines.Add(lr);
            }
            var line = _lines[_used++];
            line.enabled = true;
            line.startColor = line.endColor = c;
            return line;
        }

        private void Line(Color c, Vector3 a, Vector3 b) => Polyline(c, new[] { a, b });

        private void Polyline(Color c, Vector3[] pts)
        {
            if (pts.Length < 2) return;
            var lr = Next(c);
            lr.positionCount = pts.Length;
            lr.SetPositions(pts);
        }

        private void Circle(Color c, Vec2 centre, double r)
        {
            var pts = new Vector3[25];
            for (var i = 0; i < pts.Length; i++) pts[i] = Coords.ToUnity(centre + Vec2.FromAngle(i * 2 * System.Math.PI / 24) * r, 0.03);
            Polyline(c, pts);
        }

        private void OnGUI()
        {
            if (!Visible || _camera == null) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter };
            foreach (var (at, text, colour) in _labels)
            {
                var s = _camera.WorldToScreenPoint(at);
                if (s.z < 0) continue;
                _style.normal.textColor = colour;
                GUI.Label(new Rect(s.x - 80, Screen.height - s.y - 10, 160, 20), text, _style);
            }
        }
    }
}
