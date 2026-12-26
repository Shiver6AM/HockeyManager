#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Rink;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// A system on a coach's board: where all five are for each place the puck can be, the way each skates when it moves on to the next,
    /// and what each one's job is. It's drawn from <see cref="SystemsBook"/>, which is what the players are told on the ice.
    /// </summary>
    internal sealed class SystemBoard : VisualElement
    {
        private const float Tall = 400, MoveSeconds = 0.8f, StaySeconds = 1.6f;
        private static readonly Color Paper = new Color32(0x1B, 0x1F, 0x24, 255), Lines = new Color32(0x4A, 0x53, 0x5E, 255), Blue = new Color32(0x4F, 0x7F, 0xB8, 255), Red = new Color32(0xA8, 0x4B, 0x4B, 255),
            Path = new Color32(0xCD, 0xD3, 0xDA, 255), Puck = new Color32(0xF0, 0xDC, 0x64, 255);

        /// <summary>Which part of the game, and where the puck is, for each kind of system: kept while the page is drawn again.</summary>
        private static readonly Dictionary<string, (int Phase, int Board)> Seen = new Dictionary<string, (int, int)>();

        private readonly string _group, _forecheck;
        private readonly VisualElement _phases, _rink, _pucks, _jobs;
        private readonly Label _title;
        private readonly List<Label> _men = new List<Label>();
        private string _option = "";
        private List<SystemsBook.Phase> _show = new List<SystemsBook.Phase>();
        private int _phase, _board;
        /// <summary>Where they're coming from, and how much of the way they've come: 1 when they're there.</summary>
        private Dictionary<string, Vector2> _from = new Dictionary<string, Vector2>();
        private float _way = 1;
        private bool _running;
        private double _since;

        /// <param name="forecheck">How the team forechecks now: an offense shows what they do when the puck is lost.</param>
        public SystemBoard(string group, string forecheck)
        {
            (_group, _forecheck) = (group, forecheck);
            pickingMode = PickingMode.Ignore;
            AddToClassList("system-board");
            var top = this.Box("system-top");
            _title = top.Text("", "lines-title");
            _phases = top.Box("system-tabs");
            _rink = this.Box("system-rink");
            _rink.style.height = Tall;
            _rink.generateVisualContent += Paint;
            _rink.RegisterCallback<GeometryChangedEvent>(_ => Place());
            _pucks = this.Box("system-tabs pucks");
            _jobs = this.Box("system-jobs");
            schedule.Execute(Tick).Every(16);
        }

        private SystemsBook.Phase Phase => _show[_phase];
        private SystemsBook.Board Board => Phase.Boards[_board];
        private SystemsBook.Board? Next => _board + 1 < Phase.Boards.Count && !Phase.Boards[_board + 1].Apart ? Phase.Boards[_board + 1] : null;

        /// <summary>Show another way to play; the puck stays where it is, so they can be told apart.</summary>
        public void Show(string option, string name)
        {
            if (option == _option) return;
            var was = _show.Count > 0 ? Spots(1) : null;
            (_option, _show, _title.text) = (option, SystemsBook.Show(_group, option, _forecheck), name);
            var (phase, board) = Seen.TryGetValue(_group, out var s) ? s : (0, 0);
            _phase = Math.Min(phase, _show.Count - 1);
            _board = Math.Min(board, Phase.Boards.Count - 1);
            Build(was);
        }

        private void Go(int phase, int board, bool running = false)
        {
            var was = phase == _phase ? Spots(_way) : null;
            (_phase, _board, _running) = (phase, board, running);
            Seen[_group] = (phase, board);
            Build(was);
        }

        private void Build(Dictionary<string, Vector2>? from)
        {
            (_from, _way, _since) = (from ?? new Dictionary<string, Vector2>(), from == null ? 1 : 0, Time.realtimeSinceStartupAsDouble);
            var focused = (focusController?.focusedElement as VisualElement)?.name;
            _phases.Clear();
            if (_show.Count > 1)
                for (var i = 0; i < _show.Count; i++)
                {
                    var k = i;
                    _phases.Press(_show[i].Name, () => Go(k, 0), "view" + (i == _phase ? " on" : "")).name = $"{_group} phase {i}";
                }
            else _phases.Text(Phase.Name, "dim");
            _pucks.Clear();
            _pucks.Text("Puck", "dim");
            for (var i = 0; i < Phase.Boards.Count; i++)
            {
                var k = i;
                _pucks.Press(Phase.Boards[i].Puck, () => Go(_phase, k), "view" + (i == _board ? " on" : "")).name = $"{_group} puck {i}";
            }
            _pucks.Box("apart");
            _pucks.Press(_running ? "Stop" : "Run it", () => Go(_phase, _running ? _board : 0, !_running), "row-act").name = $"{_group} run";
            // (Only when the board was what a gamepad was on.)
            if (focused != null && focused.StartsWith(_group + " ")) this.Query<Button>().ToList().Find(b => b.name == focused)?.Focus();

            _jobs.Clear();
            _rink.Clear();
            _men.Clear();
            for (var i = 0; i < Board.Men.Count; i++)
            {
                var m = Board.Men[i];
                var look = "system-man" + (m.Defence ? " back" : "") + (m.OnPuck ? " on" : "");
                _men.Add(_rink.Text(Short(m.Tag, i), look));
                var row = _jobs.Box("system-job");
                row.Text(Short(m.Tag, i), look);
                if (m.Tag.Length > 2) row.Text(m.Tag, "strong system-name");
                row.Text(m.Job, "system-does");
            }
            Place();
        }

        /// <summary>F1 to D2; the spots on a power play have names, so there they're numbered.</summary>
        private static string Short(string tag, int i) => tag.Length <= 2 ? tag : $"{i + 1}";

        private void Tick()
        {
            if (_show.Count == 0 || panel == null) return;
            var gone = (float)(Time.realtimeSinceStartupAsDouble - _since);
            if (_way < 1)
            {
                _way = Mathf.Min(1, gone / MoveSeconds);
                Place();
            }
            else if (_running && gone > MoveSeconds + StaySeconds)
            {
                if (Next != null) Go(_phase, _board + 1, true);
                else Go(_phase, _board);
            }
        }

        private static Vector2 V(HockeyGM.Match.Maths.Vec2 p) => new Vector2((float)p.X, (float)p.Y);

        /// <summary>Where everyone is now, in metres, with the puck under "puck".</summary>
        private Dictionary<string, Vector2> Spots(float way)
        {
            var k = way * way * (3 - 2 * way);
            Vector2 At(string who, Vector2 to) => _from.TryGetValue(who, out var a) ? Vector2.Lerp(a, to, k) : to;
            var all = new Dictionary<string, Vector2> { ["puck"] = At("puck", V(Board.PuckAt)) };
            foreach (var m in Board.Men) all[m.Tag] = At(m.Tag, V(m.At));
            return all;
        }

        private float Scale => Mathf.Min((_rink.contentRect.width - 8) / (float)(Phase.To - Phase.From), (Tall - 8) / (float)RinkGeometry.Width);

        /// <summary>From metres to the board: the net attacked is on the right.</summary>
        private Vector2 To(Vector2 p) => new Vector2((_rink.contentRect.width - (float)(Phase.To - Phase.From) * Scale) / 2 + (p.x - (float)Phase.From) * Scale, Tall / 2 - p.y * Scale);

        private void Place()
        {
            if (_show.Count == 0 || !(_rink.contentRect.width > 0)) return;
            var spots = Spots(_way);
            for (var i = 0; i < _men.Count; i++)
            {
                var at = To(spots[Board.Men[i].Tag]);
                (_men[i].style.left, _men[i].style.top) = (at.x - 15, at.y - 15);
            }
            _rink.MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext c)
        {
            if (_show.Count == 0 || !(_rink.contentRect.width > 0)) return;
            var p = c.painter2D;
            var s = Scale;
            Ice(p, s);
            var spots = Spots(_way);
            var puck = To(spots["puck"]);
            // The ways they go next, once they've got there.
            if (Next is { } next && _way >= 1)
            {
                Dashed(p, puck, To(V(next.PuckAt)), Puck);
                foreach (var m in Board.Men)
                    if (next.Men.Find(x => x.Tag == m.Tag) is { } then) Arrow(p, To(V(m.At)), To(V(then.At)), To(new Vector2((float)RinkGeometry.GoalLineX * (Phase.To > 0 ? 1 : -1), 0)));
            }
            // The puck, and whoever of theirs has it when it isn't ours.
            var beside = Board.Ours ? puck + new Vector2(15, 13) : puck;
            if (!Board.Ours)
            {
                (p.lineWidth, p.strokeColor, p.lineCap) = (3, Red, LineCap.Round);
                foreach (var way in new[] { 1, -1 }) Line(p, puck + new Vector2(-10, -10 * way), puck + new Vector2(10, 10 * way));
            }
            p.fillColor = Puck;
            p.BeginPath();
            p.Arc(beside, 5, 0, 360);
            p.Fill();
        }

        private void Ice(Painter2D p, float s)
        {
            Vector2 At(double x, double y) => To(new Vector2((float)x, (float)y));
            double w = RinkGeometry.HalfWidth, end = RinkGeometry.HalfLength, r = RinkGeometry.CornerRadius;
            var far = Phase.To > end - 1; // the end on the right is in the picture; otherwise the one on the left may be
            var near = Phase.From < -end + 1;
            double from = near ? -end : Phase.From, to = far ? end : Phase.To;
            (p.lineWidth, p.strokeColor, p.fillColor, p.lineCap) = (2, Lines, Paper, LineCap.Butt);
            // The ice, then the boards around it: none where the picture stops short of an end.
            foreach (var boards in new[] { false, true })
            {
                void On(Vector2 to_, bool cut)
                {
                    if (boards && cut) p.MoveTo(to_);
                    else p.LineTo(to_);
                }
                p.BeginPath();
                p.MoveTo(At(from + (near ? r : 0), w));
                p.LineTo(At(to - (far ? r : 0), w));
                if (far)
                {
                    p.ArcTo(At(end, w), At(end, 0), (float)r * s);
                    p.ArcTo(At(end, -w), At(0, -w), (float)r * s);
                }
                On(At(to - (far ? r : 0), -w), !far);
                p.LineTo(At(from + (near ? r : 0), -w));
                if (near)
                {
                    p.ArcTo(At(-end, -w), At(-end, 0), (float)r * s);
                    p.ArcTo(At(-end, w), At(0, w), (float)r * s);
                    p.LineTo(At(from + r, w));
                }
                if (boards) p.Stroke();
                else p.Fill();
            }
            void Across(double x, Color colour, float wide, double half)
            {
                if (x <= from || x >= to) return;
                (p.lineWidth, p.strokeColor) = (wide, colour);
                Line(p, At(x, half), At(x, -half));
            }
            Across(0, Red, 4, w);
            foreach (var side in new[] { -1, 1 })
            {
                Across(side * RinkGeometry.BlueLineX, Blue, 4, w);
                var goal = side * RinkGeometry.GoalLineX;
                if (goal <= from || goal >= to) continue;
                Across(goal, Red, 1.5f, w - 1.2);
                (p.lineWidth, p.strokeColor) = (1.5f, Lines);
                foreach (var y in new[] { -1, 1 })
                {
                    p.BeginPath();
                    p.Arc(At(goal - side * 20 * RinkGeometry.Feet, y * 22 * RinkGeometry.Feet), (float)RinkGeometry.FaceoffCircleRadius * s, 0, 360);
                    p.Stroke();
                }
                // The net.
                (p.lineWidth, p.strokeColor) = (2.5f, Path);
                p.BeginPath();
                p.MoveTo(At(goal, 0.92));
                p.LineTo(At(goal + side * 1.05, 0.92));
                p.LineTo(At(goal + side * 1.05, -0.92));
                p.LineTo(At(goal, -0.92));
                p.Stroke();
            }
        }

        private static void Line(Painter2D p, Vector2 a, Vector2 b)
        {
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }

        private static void Dashed(Painter2D p, Vector2 a, Vector2 b, Color colour)
        {
            (p.lineWidth, p.strokeColor, p.lineCap) = (2, colour, LineCap.Butt);
            var length = Vector2.Distance(a, b);
            for (float at = 8; at < length; at += 14) Line(p, Vector2.Lerp(a, b, at / length), Vector2.Lerp(a, b, Mathf.Min(length, at + 7) / length));
        }

        /// <summary>A man's way to his next spot: he skates it in a curve, bent toward the net.</summary>
        private static void Arrow(Painter2D p, Vector2 a, Vector2 b, Vector2 net)
        {
            var length = Vector2.Distance(a, b);
            if (length < 24) return; // he's as good as there
            var across = new Vector2(b.y - a.y, a.x - b.x) / length;
            var mid = (a + b) / 2;
            if (Vector2.Dot(across, net - mid) < 0) across = -across;
            var bend = mid + across * (length * 0.14f);
            var start = a + (bend - a).normalized * 17;
            var dir = (b - bend).normalized;
            (p.lineWidth, p.strokeColor, p.fillColor, p.lineCap) = (2, Path, Path, LineCap.Butt);
            p.BeginPath();
            p.MoveTo(start);
            p.QuadraticCurveTo(bend, b - dir * 6);
            p.Stroke();
            var out_ = new Vector2(-dir.y, dir.x);
            p.BeginPath();
            p.MoveTo(b);
            p.LineTo(b - dir * 11 + out_ * 5);
            p.LineTo(b - dir * 11 - out_ * 5);
            p.ClosePath();
            p.Fill();
        }
    }
}
