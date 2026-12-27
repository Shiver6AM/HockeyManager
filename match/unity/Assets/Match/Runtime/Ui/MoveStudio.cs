#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// The animation studio: shots, passes, skating and goalies' saves, stopped at any frame. Every joint can be taken hold of and moved or turned
    /// about all three axes. What's changed is kept as it's changed, and the game plays it from then on (<see cref="MoveDesk"/>).
    /// </summary>
    public sealed class MoveStudio : VisualElement, IDisposable
    {
        private static readonly (MoveGroup Group, string Name)[] Groups = { (MoveGroup.Shot, "Shots"), (MoveGroup.Pass, "Passes"), (MoveGroup.Skate, "Skating"), (MoveGroup.Save, "Goalie saves") };
        private static readonly float[] Speeds = { 1, 0.25f, 0.1f };
        private static readonly Color[] Axes = { new Color(1f, 0.36f, 0.34f), new Color(0.45f, 0.90f, 0.42f), new Color(0.38f, 0.66f, 1f) };
        private static readonly StopWith[] Stops = { StopWith.Glove, StopWith.Blocker, StopWith.LeftPad, StopWith.RightPad, StopWith.Stick, StopWith.Body };
        /// <summary>The handles' arrows and rings, metres.</summary>
        private const float Arrow = 0.26f, Ring = 0.19f;

        private readonly Vector3 _place = new Vector3(0, -900, 0);
        private readonly GameObject _root;
        private readonly Camera _camera;
        private readonly SkaterFigure _skater, _goalie;
        private readonly TeamKit _kit;
        private readonly Transform _puck;
        private RenderTexture? _picture;
        private readonly MoveDesk _desk;

        private readonly VisualElement _view, _gizmo, _track, _marks, _needle, _moves, _nodes, _set, _aim;
        private readonly ScrollView _side;
        private readonly Label _title, _what, _trouble, _time;
        private readonly Button _play, _undo, _redo, _drop, _reset;
        private readonly List<Button> _groups = new List<Button>(), _looks = new List<Button>();
        private readonly Dictionary<Node, (VisualElement Dot, Button Name)> _handles = new Dictionary<Node, (VisualElement, Button)>();
        private readonly List<(int K, float Times, Dial Dial)> _dials = new List<(int, float, Dial)>();
        private Button? _moveMode, _turnMode;
        private Node _node = Node.TopHand;
        private bool _turning, _playing, _stale = true;
        private string _marked = "";
        private float _speed = 0.25f, _run, _rest, _turn = 25, _tilt = 4, _near = 1, _turnNow = 25, _tiltNow = 4, _nearNow = 1;

        /// <summary>What's being dragged: the whole node (3) or one axis of it (0 to 2), from where.</summary>
        private int _held = -1;
        private Vector2 _from, _last;
        private Vector3 _at, _was, _shaft, _blade;
        private float _slide, _apart, _spun;
        private Vector3 _axis;

        public MoveDesk Desk => _desk;
        public bool Playing => _playing;
        public Node Selected => _node;

        /// <param name="team">Whose jersey they wear.</param>
        public MoveStudio(TeamSetup team, PlayerSetup him, string number, PlayerSetup keeper, string his, Action done)
        {
            AddToClassList("looks");
            AddToClassList("shots");
            _root = new GameObject("Animation studio");
            _root.transform.position = _place;
            var d = Designs.For(team);
            _kit = new TeamKit(d, d.Home, team.Name);
            SkaterFigure Man(string name, bool goalie, PlayerSetup p, string worn)
            {
                var f = new SkaterFigure(name, goalie, 1, 1.85f, 0.45f, _root.transform, null);
                f.Label.gameObject.SetActive(false);
                f.Marker.gameObject.SetActive(false);
                f.Track.enabled = false;
                f.Root.position = _place;
                _kit.Dress(f.Model, p.LastName, worn, now: true);
                f.Model.Face(HockeyGM.Match.Design.Look.Of(p));
                return f;
            }
            (_skater, _goalie) = (Man("Skater", false, him, number), Man("Goalie", true, keeper, his));
            var ice = Shapes.Primitive(PrimitiveType.Cylinder, "Ice", _root.transform, Mats.Hard(new Color(0.42f, 0.48f, 0.57f), 0.82f));
            ice.transform.localPosition = new Vector3(0, -0.05f, 0);
            ice.transform.localScale = new Vector3(14, 0.05f, 14);
            _puck = Shapes.Primitive(PrimitiveType.Cylinder, "Puck", _root.transform, Mats.Solid(new Color(0.03f, 0.03f, 0.035f))).transform;
            _puck.localScale = new Vector3(0.076f, 0.0127f, 0.076f);
            _camera = new GameObject("Studio camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform, false);
            (_camera.fieldOfView, _camera.nearClipPlane, _camera.farClipPlane) = (26, 0.05f, 40);
            (_camera.clearFlags, _camera.backgroundColor, _camera.enabled) = (CameraClearFlags.SolidColor, new Color(0.075f, 0.105f, 0.17f), false);
            Lens.Television(_camera);
            Lamp(new Vector3(-2.5f, 4.2f, 3.5f), 34);
            Lamp(new Vector3(3.2f, 3.6f, 2.5f), 16);
            Lamp(new Vector3(0.5f, 4.0f, -3.8f), 22);
            _desk = new MoveDesk(_skater.Model, _goalie.Model, MoveSheet.Now, Keep);

            // ---- him, and what can be taken hold of ----
            var left = this.Box("looks-man");
            _view = left.Box("shots-view");
            _view.pickingMode = PickingMode.Position;
            _view.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            _gizmo = _view.Box("shots-gizmo");
            _gizmo.pickingMode = PickingMode.Ignore;
            _gizmo.generateVisualContent += Gizmo;
            foreach (Node n in Enum.GetValues(typeof(Node))) Handle(n);
            _view.RegisterCallback<PointerDownEvent>(e =>
            {
                _view.CapturePointer(e.pointerId);
                if (Hit(e.localPosition) is var axis && axis >= 0) Grab(axis, e.position);
            });
            _view.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_view.HasPointerCapture(e.pointerId)) return;
                if (_held >= 0) Pull(e.position);
                else (_turn, _tilt) = (_turn - e.deltaPosition.x * 0.4f, Mathf.Clamp(_tilt + e.deltaPosition.y * 0.3f, 0, 88));
            });
            _view.RegisterCallback<PointerUpEvent>(e =>
            {
                Let();
                _view.ReleasePointer(e.pointerId);
            });
            _view.RegisterCallback<PointerCaptureOutEvent>(_ => Let());
            _view.RegisterCallback<WheelEvent>(e => _near = Mathf.Clamp(_near * (e.delta.y < 0 ? 1.12f : 1 / 1.12f), 0.7f, 5));
            var name = left.Box("looks-name");
            name.Text("Animation studio", "looks-line");
            _title = name.Text("", "looks-last shots-title");
            _what = name.Text("", "looks-line");
            _trouble = name.Text("", "looks-line shots-trouble");
            var views = left.Box("shots-views");
            foreach (var (words, turn, tilt) in new[] { ("Front", 0f, 4f), ("His left", -90f, 4f), ("Behind", 180f, 8f), ("His right", 90f, 4f), ("Above", 0f, 80f) })
                views.Press(words, () => (_turn, _tilt) = (turn, tilt), "button");

            // ---- the film ----
            var film = left.Box("shots-film");
            var row = film.Box("shots-row");
            row.Press("|<", () => Hop(-1), "button").tooltip = "The moment before";
            row.Press("<", () => Step(-1), "button").name = "Frame back";
            _play = row.Press("Play", Play, "button shots-play");
            row.Press(">", () => Step(1), "button").name = "Frame on";
            row.Press(">|", () => Hop(1), "button").tooltip = "The next moment";
            for (var i = 0; i < Speeds.Length; i++)
            {
                var s = Speeds[i];
                _looks.Add(row.Press(s == 1 ? "Full speed" : s == 0.25f ? "1/4" : "1/10", () => Pace(s), "button shots-speed"));
            }
            _time = row.Text("", "shots-time");
            _track = film.Box("shots-track");
            _track.pickingMode = PickingMode.Position;
            _marks = _track.Box("shots-marks");
            _needle = _track.Box("shots-needle");
            _track.RegisterCallback<PointerDownEvent>(e =>
            {
                _track.CapturePointer(e.pointerId);
                Scrub(e.localPosition.x);
            });
            _track.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_track.HasPointerCapture(e.pointerId)) Scrub(e.localPosition.x);
            });
            _track.RegisterCallback<PointerUpEvent>(e => _track.ReleasePointer(e.pointerId));

            // ---- what's being changed ----
            var right = this.Box("looks-side");
            var tabs = right.Box("looks-tabs");
            foreach (var (group, words) in Groups) _groups.Add(tabs.Press(words, () => Open(group, _desk.List(group).Select(m => m.Name).FirstOrDefault() ?? ""), "looks-tab"));
            _moves = right.Box("shots-picks");
            _aim = right.Box("shots-aim");
            _nodes = right.Box("shots-picks shots-nodes");
            foreach (Node n in Enum.GetValues(typeof(Node)))
            {
                var node = n;
                _handles[n] = (_handles[n].Dot, _nodes.Press("", () => Pick(node), "button"));
            }
            _side = right.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "looks-list");
            _set = right.Box("shots-set");
            var foot = right.Box("looks-foot");
            _undo = foot.Press("Undo", () => Seen(_desk.Undo, true), "button");
            _redo = foot.Press("Redo", () => Seen(_desk.Redo, true), "button");
            _drop = foot.Press("Remove moment", () => Seen(_desk.Drop), "button");
            _reset = foot.Press("Original", () => Seen(_desk.Reset, true), "button");
            foot.Press("Done", done, "button main");
            Pace(_speed);
            Open(MoveGroup.Shot, "Slap");
        }

        private void Lamp(Vector3 at, float power)
        {
            var l = new GameObject("Lamp").AddComponent<Light>();
            l.transform.SetParent(_root.transform, false);
            l.transform.localPosition = at;
            l.transform.LookAt(_place + Vector3.up);
            (l.type, l.color, l.intensity, l.range, l.spotAngle) = (LightType.Spot, new Color(1f, 0.98f, 0.95f), power, 12, 60);
        }

        /// <summary>Kept on this computer as soon as it's changed.</summary>
        private static void Keep(MoveSheet sheet)
        {
            try { sheet.Save(); }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { Debug.LogWarning("The movements couldn't be saved: " + e.Message); }
        }

        // ------------------------------------------------------------------ what's showing

        public void Open(MoveGroup group, string name)
        {
            _playing = false;
            Seen(() => _desk.Open(group, name), true);
        }

        /// <summary>All the saves' names are showing.</summary>
        private bool _every;

        private void Seen(Action act, bool all = false)
        {
            act();
            _stale = true;
            if (all) Lay();
        }

        /// <summary>Everything down the side, for the movement that's open.</summary>
        private void Lay()
        {
            var save = _desk.Group == MoveGroup.Save;
            for (var i = 0; i < Groups.Length; i++) _groups[i].EnableInClassList("on", Groups[i].Group == _desk.Group);
            _skater.Root.gameObject.SetActive(!save);
            _goalie.Root.gameObject.SetActive(save);
            _moves.Clear();
            var list = _desk.List(_desk.Group).ToList();
            // There are many saves: one line of them, that opens into all their names.
            if (save && list.Count > 0)
            {
                var at = Mathf.Max(0, list.FindIndex(m => m.Name == _desk.Name));
                void Next(int by) => Open(MoveGroup.Save, list[(at + by + list.Count) % list.Count].Name);
                _moves.Press("<", () => Next(-1), "button");
                _moves.Press(_every ? "Close the list" : $"{list[at].Title}   {at + 1} of {list.Count}", () => { _every = !_every; Lay(); }, "button shots-one").EnableInClassList("on", !_every);
                _moves.Press(">", () => Next(1), "button");
                _title.text = list[at].Title;
            }
            foreach (var (name, title) in list)
            {
                if (save && !_every) break;
                var b = _moves.Press(title, () => Open(_desk.Group, name), "button");
                b.EnableInClassList("on", name == _desk.Name);
                b.EnableInClassList("unused", save && _desk.Sheet.Find(MoveGroup.Save, name) is { Used: false });
                if (name == _desk.Name) _title.text = title;
            }
            Puck(save && !_every);
            var has = _desk.Nodes.ToList();
            foreach (var (n, (dot, name)) in _handles)
            {
                name.Show(has.Contains(n));
                name.text = dot.name = _desk.Called(n);
                dot.Q<Label>().text = name.text;
            }
            _set.Clear();
            _set.Pick("Change", new[] { "This moment", "All of it" }, _desk.Whole ? 1 : 0, k => _desk.Whole = k == 1);
            if (!save)
            {
                _set.Pick("Shoots", new[] { "Left", "Right" }, _desk.Hand > 0 ? 0 : 1, k => Seen(() => _desk.Open(_desk.Group, _desk.Name, hand: k == 0 ? 1 : -1), true));
                if (_desk.Group == MoveGroup.Skate) _set.Pick("The puck", new[] { "Without it", "Carrying it" }, _desk.WithPuck ? 1 : 0, k => Seen(() => _desk.Open(_desk.Group, _desk.Name, puck: k == 1)));
                else _set.Pick("Skating", new[] { "Standing", "At speed" }, _desk.Pace > 0 ? 1 : 0, k => Seen(() => _desk.Open(_desk.Group, _desk.Name, pace: k == 0 ? 0 : 7)));
            }
            Pick(has.Contains(_node) ? _node : Node.TopHand);
        }

        /// <summary>Take up one of his joints: its dials down the side, its arrows or rings on him.</summary>
        public void Pick(Node n)
        {
            _node = n;
            foreach (var (k, (dot, name)) in _handles)
            {
                dot.EnableInClassList("held", k == n);
                name.EnableInClassList("on", k == n);
            }
            var save = _desk.Group == MoveGroup.Save;
            _side.Clear();
            _dials.Clear();
            var how = _side.contentContainer.Box("shots-row shots-how");
            _moveMode = how.Press("Move", () => Mode(false), "button");
            _turnMode = how.Press(n == Node.Stick || n == Node.TopHand && !save ? "Turn the stick" : "Turn", () => Mode(true), "button");
            _turnMode.Show(MoveDesk.Turns(n));
            var k0 = MovePose.At(n);
            var hand = !save && n == Node.LowHand;
            if (hand)
            {
                Add("Down the stick", MovePose.Slide, 100, -45, 60, " cm");
                Add("Off the stick", MovePose.Off, 100, 0, 100, "%");
            }
            var (glove, side) = (save && (n == Node.LowHand || n == Node.TopHand), 90);
            Add(glove ? "Where: to his right" : "To his right", k0, 100, glove ? -130 : -90, glove ? 130 : 90, " cm");
            Add(glove ? "Where: up" : "Up", k0 + 1, 100, glove ? 0 : -90, glove ? 190 : 120, " cm");
            Add(glove ? "Where: ahead" : "Ahead", k0 + 2, 100, glove ? -40 : -90, 90, " cm");
            if (MoveDesk.Turns(n))
            {
                var stick = n == Node.Stick || n == Node.TopHand;
                if (n == Node.LeftSkate || n == Node.RightSkate) side = 120;
                Add(stick ? "Tip it up or down" : "Bend forward", k0 + 3, 1, -side, side, "°");
                Add(stick ? "Swing it round" : "Turn to his right", k0 + 4, 1, stick ? -180 : -side, stick ? 180 : side, "°");
                Add(stick ? "Roll it in his hands" : "Tip to his left", k0 + 5, 1, stick ? -180 : -side, stick ? 180 : side, "°");
            }
            if (save && (n == Node.Hips || n == Node.LeftSkate || n == Node.RightSkate || n == Node.LeftPad || n == Node.RightPad))
            {
                Add("Down in the butterfly", MovePose.Down, 100, 0, 100, "%");
                Add("Pad kicked out", MovePose.Pad, 100, -60, 60, " cm");
            }
            _side.contentContainer.Text(n switch
            {
                Node.LowHand when hand => "It slides along the stick as far as you like. Pulled across the stick, it steers it. Take it off the stick and it goes anywhere.",
                Node.TopHand when !save => "The end of the stick is in this hand: the blade stays where it is while the hand moves.",
                Node.Blade => "The stick goes round his top hand to follow it.",
                Node.Stick => "The whole stick, both hands with it.",
                Node.TopElbow or Node.LowElbow or Node.LeftKnee or Node.RightKnee => "It swings round between the joints either side of it, as far as they let it.",
                Node.Hips or Node.Chest => "His skates and his hands stay where they are while his body moves.",
                Node.LowHand => "Where the pocket of his glove is. His shoulders go with it.",
                Node.TopHand => "Where the board is. His shoulders go with it, and the stick.",
                _ => "Drag an arrow or a ring on him, or use these.",
            }, "shots-note");
            Mode(_turning && MoveDesk.Turns(n));
            _stale = true;

            void Add(string words, int k, float times, float low, float high, string unit)
            {
                var dial = new Dial(words, low, high, 0, 1, v => Seen(() =>
                {
                    _desk.Hold($"dial {k} {_desk.At:0.000}");
                    _desk.Set(k, (float)v / times);
                    _desk.Release();
                }), v => $"{v:0}{unit}");
                _side.Add(dial);
                _dials.Add((k, times, dial));
            }
        }

        private void Mode(bool turning)
        {
            _turning = turning;
            _moveMode?.EnableInClassList("on", !turning);
            _turnMode?.EnableInClassList("on", turning);
        }

        public void Play()
        {
            _playing = !_playing;
            if (_playing && !_desk.Rig.Round && _desk.At >= _desk.To - 0.02f) _desk.Go(_desk.From);
            (_run, _rest) = (0, 0);
            _stale = true;
        }

        private void Pace(float speed)
        {
            _speed = speed;
            for (var i = 0; i < Speeds.Length; i++) _looks[i].EnableInClassList("on", Speeds[i] == speed);
        }

        public void Step(int by)
        {
            _playing = false;
            Seen(() => _desk.Step(by));
        }

        public void Hop(int by)
        {
            _playing = false;
            Seen(() => _desk.Hop(by));
        }

        private void Scrub(float x)
        {
            var w = _track.layout.width;
            if (w <= 0) return;
            _playing = false;
            Seen(() => _desk.Go(Mathf.Lerp(_desk.From, _desk.To, Mathf.Clamp01(x / w))));
        }

        // ------------------------------------------------------------------ where the puck's going

        /// <summary>Metres across, and up, that the picture of the net takes in.</summary>
        private const float Across = 2.6f, High = 1.5f;

        private void Puck(bool save)
        {
            _aim.Clear();
            _aim.Show(save);
            if (!save) return;
            var net = _aim.Box("shots-net");
            net.pickingMode = PickingMode.Position;
            net.Box("shots-goal");
            var body = net.Box("shots-body");
            body.Box("shots-body-head");
            Vector2 At(Vector2 local) => new Vector2((0.5f - local.x / Mathf.Max(1, net.layout.width)) * Across, (1 - local.y / Mathf.Max(1, net.layout.height)) * High);
            void Lie(VisualElement dot, Vector2 aim) => (dot.style.left, dot.style.top) = (Length.Percent(100 * (0.5f - aim.x / Across)), Length.Percent(100 * (1 - aim.y / High)));
            foreach (var m in _desk.Sheet.Saves)
            {
                if (m == _desk.Move) continue;
                var other = net.Box(m.Used ? "shots-other" : "shots-other unused");
                other.tooltip = m.Name;
                other.pickingMode = PickingMode.Position;
                var name = m.Name;
                other.RegisterCallback<PointerDownEvent>(e =>
                {
                    e.StopPropagation();
                    Open(MoveGroup.Save, name);
                });
                Lie(other, m.Aim);
            }
            var puck = net.Box("shots-puck");
            Lie(puck, _desk.Move.Aim);
            void Aim(Vector2 local)
            {
                var to = At(local);
                to = new Vector2(Mathf.Clamp(to.x, -1.2f, 1.2f), Mathf.Clamp(to.y, 0, 1.4f));
                Lie(puck, to);
                Seen(() => _desk.AimAt(to));
            }
            net.RegisterCallback<PointerDownEvent>(e =>
            {
                net.CapturePointer(e.pointerId);
                _playing = false;
                _desk.Hold("");
                Aim(e.localPosition);
            });
            net.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (net.HasPointerCapture(e.pointerId)) Aim(e.localPosition);
            });
            net.RegisterCallback<PointerUpEvent>(e =>
            {
                net.ReleasePointer(e.pointerId);
                _desk.Release();
            });
            var with = _aim.Box("shots-with");
            with.Text("Drag the puck to where it's going, as the shooter sees him. The dots are the other saves.", "shots-note");
            var row = with.Box("shots-row");
            row.Press("New save", () => Seen(() => _desk.New(_desk.Move.Aim, false), true), "button");
            row.Press("New, from his knees", () => Seen(() => _desk.New(_desk.Move.Aim, true), true), "button");
            row = with.Box("shots-row");
            row.Press("Copy", () => Seen(() => _desk.Copy(false), true), "button");
            row.Press("Copy to other side", () => Seen(() => _desk.Copy(true), true), "button");
            row = with.Box("shots-row");
            var called = new TextField { value = _desk.Name, isDelayed = true, name = "Its name" };
            called.AddToClassList("shots-called");
            called.RegisterValueChangedCallback(e =>
            {
                if (_desk.Rename(e.newValue)) Lay();
                else called.SetValueWithoutNotify(_desk.Name);
            });
            row.Add(called);
            var own = MoveSheet.Built().Find(MoveGroup.Save, _desk.Name) == null;
            called.SetEnabled(own);
            row.Press(own ? "Delete" : _desk.Move.Used ? "Don't use it" : "Use it", () => Seen(_desk.Remove, true), "button");
            _aim.Pick("Stops it with", new[] { "Glove", "Blocker", "L pad", "R pad", "Stick", "Body" }, Array.IndexOf(Stops, _desk.Move.With), k => Seen(() => _desk.StopIt(Stops[k]))).AddToClassList("shots-stop");
        }

        // ------------------------------------------------------------------ the handles

        private void Handle(Node n)
        {
            var kind = n switch { Node.TopHand or Node.LowHand => "hand", Node.Stick or Node.Blade => "blade", Node.TopElbow or Node.LowElbow or Node.LeftKnee or Node.RightKnee => "elbow", _ => "joint" };
            var h = _view.Box("shots-handle " + kind);
            h.pickingMode = PickingMode.Position;
            h.name = n.ToString();
            h.Text(n.ToString(), "shots-handle-name");
            _handles[n] = (h, null!);
            h.RegisterCallback<PointerDownEvent>(e =>
            {
                e.StopPropagation();
                h.CapturePointer(e.pointerId);
                if (_node != n) Pick(n);
                Grab(3, e.position);
            });
            h.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_held < 0 || !h.HasPointerCapture(e.pointerId)) return;
                e.StopPropagation();
                Pull(e.position);
            });
            h.RegisterCallback<PointerUpEvent>(e =>
            {
                e.StopPropagation();
                Let();
                h.ReleasePointer(e.pointerId);
            });
            h.RegisterCallback<PointerCaptureOutEvent>(_ => Let());
        }

        /// <summary>The three ways the node's arrows go or its rings turn: his right, up and ahead, or the stick's own.</summary>
        private Vector3 Way(int axis)
        {
            if (_turning && (_node == Node.Stick || _node == Node.TopHand && _desk.Group != MoveGroup.Save) && axis != 1)
            {
                var shaft = _desk.Shaft;
                var level = Vector3.Cross(Vector3.up, shaft);
                return axis == 2 ? shaft : level.sqrMagnitude > 1e-4f ? level.normalized : Vector3.right;
            }
            return axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
        }

        private Vector2 Seen(Vector3 his)
        {
            var at = _camera.WorldToViewportPoint(_desk.Man.Root.TransformPoint(his));
            return new Vector2(at.x * _view.layout.width, (1 - at.y) * _view.layout.height);
        }

        private Vector3 OnRing(Vector3 middle, int axis, float turn)
        {
            var way = Way(axis);
            var out_ = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            return middle + Quaternion.AngleAxis(turn, way) * out_ * Ring;
        }

        /// <summary>Which arrow or ring is under the pointer, or -1.</summary>
        private int Hit(Vector2 at)
        {
            if (_playing) return -1;
            var middle = _desk.Place(_node);
            var (best, near) = (-1, 13f);
            for (var axis = 0; axis < 3; axis++)
            {
                if (_turning)
                {
                    var was = Seen(OnRing(middle, axis, 0));
                    for (var a = 12; a <= 360; a += 12)
                    {
                        var to = Seen(OnRing(middle, axis, a));
                        Try(axis, was, to);
                        was = to;
                    }
                }
                else Try(axis, Seen(middle + Way(axis) * 0.05f), Seen(middle + Way(axis) * Arrow));
            }
            return best;

            void Try(int axis, Vector2 a, Vector2 b)
            {
                var d = b - a;
                var u = d.sqrMagnitude > 0.01f ? Mathf.Clamp01(Vector2.Dot(at - a, d) / d.sqrMagnitude) : 0;
                var far = (at - a - d * u).magnitude;
                if (far < near) (best, near) = (axis, far);
            }
        }

        private void Gizmo(MeshGenerationContext c)
        {
            if (_playing || _picture == null || !(_view.layout.width > 0)) return;
            var p = c.painter2D;
            var middle = _desk.Place(_node);
            for (var axis = 0; axis < 3; axis++)
            {
                p.strokeColor = p.fillColor = _held == axis ? Color.white : Axes[axis];
                p.lineWidth = _held == axis ? 6 : 4;
                if (_turning)
                {
                    p.BeginPath();
                    for (var a = 0; a <= 360; a += 12)
                    {
                        var at = Seen(OnRing(middle, axis, a));
                        if (a == 0) p.MoveTo(at);
                        else p.LineTo(at);
                    }
                    p.Stroke();
                    continue;
                }
                var (from, to) = (Seen(middle + Way(axis) * 0.05f), Seen(middle + Way(axis) * Arrow));
                p.BeginPath();
                p.MoveTo(from);
                p.LineTo(to);
                p.Stroke();
                var d = to - from;
                if (d.sqrMagnitude < 16) continue;
                d = d.normalized;
                var side = new Vector2(-d.y, d.x);
                p.BeginPath();
                p.MoveTo(to + d * 14);
                p.LineTo(to + side * 8);
                p.LineTo(to - side * 8);
                p.ClosePath();
                p.Fill();
            }
        }

        private void Grab(int axis, Vector2 at)
        {
            _playing = false;
            (_held, _from, _last, _spun) = (axis, at, at, 0);
            _desk.Hold("");
            _at = _desk.Place(_node);
            _was = _turning && axis < 3 ? _desk.Turned(_node) : _desk.Moved(_node);
            if (axis < 3) _axis = Way(axis);
            if (!_desk.OnStick(_node)) return;
            (_shaft, _slide, _blade) = (_desk.Shaft, _desk.Get(MovePose.Slide), _desk.Moved(Node.Blade));
            _apart = Vector3.Dot(_at - _desk.Place(Node.TopHand), _shaft);
        }

        /// <summary>What's held goes with the pointer: along its arrow, round its ring, or flat to the screen.</summary>
        public void Pull(Vector2 to)
        {
            var high = _view.layout.height;
            if (_held < 0 || !(high > 0)) return;
            var by = to - _from;
            if (_held < 3 && _turning)
            {
                var middle = _view.LocalToWorld(Seen(_at));
                var turned = Vector2.SignedAngle(_last - middle, to - middle);
                // Seen from its other end it goes the other way round.
                var eye = _desk.Man.Root.InverseTransformPoint(_camera.transform.position) - _at;
                _spun += Vector3.Dot(eye, _axis) > 0 ? -turned : turned;
                _last = to;
                Seen(() => _desk.Turn(_node, Round(_was, _axis, _held, _spun)));
                return;
            }
            Vector3 go;
            if (_held < 3)
            {
                var along = Seen(_at + _axis * 0.1f) - Seen(_at);
                if (along.sqrMagnitude < 1) return;
                go = _axis * (0.1f * Vector2.Dot(by, along) / along.sqrMagnitude);
            }
            else
            {
                var eye = _camera.transform;
                var far = Vector3.Dot(_desk.Man.Root.TransformPoint(_at) - eye.position, eye.forward);
                var dot = 2 * far * Mathf.Tan(_camera.fieldOfView * Mathf.Deg2Rad / 2) / high;
                go = _desk.Man.Root.InverseTransformVector((eye.right * by.x - eye.up * by.y) * dot);
            }
            Drag(go);
        }

        /// <summary>Move what's held this far from where it was, in his own space.</summary>
        public void Drag(Vector3 go) => Seen(() =>
        {
            if (_desk.OnStick(_node)) _desk.Steer(_slide, _blade, go, _shaft, _apart);
            else _desk.Put(_node, _was + go);
        });

        private Vector3 Round(Vector3 was, Vector3 axis, int k, float by)
        {
            // The stick's turns are about its own axes already.
            if (_node == Node.Stick || _node == Node.TopHand && _desk.Group != MoveGroup.Save)
            {
                was[k] += by;
                return was;
            }
            return (Quaternion.AngleAxis(by, axis) * Quaternion.Euler(was)).eulerAngles;
        }

        private void Let()
        {
            if (_held < 0) return;
            _held = -1;
            Seen(_desk.Release);
        }

        private void Fit()
        {
            var (w, h) = (_view.layout.width, _view.layout.height);
            if (!(w > 10 && h > 10)) return;
            var fine = Mathf.Max(1, Screen.height / Mathf.Max(1, panel?.visualTree.layout.height ?? Screen.height));
            var (x, y) = (Mathf.Min(4096, Mathf.RoundToInt(w * fine)), Mathf.Min(4096, Mathf.RoundToInt(h * fine)));
            if (_picture != null && _picture.width == x && _picture.height == y) return;
            var old = _picture;
            _picture = new RenderTexture(x, y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4, name = "Animation studio" };
            _camera.targetTexture = _picture;
            _camera.enabled = true;
            _view.style.backgroundImage = Background.FromRenderTexture(_picture);
            if (old != null) Gm.Room.Drop(old);
        }

        public void Update(float dt)
        {
            EnableInClassList("by-pad", Device.Pad); // room for the buttons' names along the bottom
            if (_playing)
            {
                _run += dt * _speed / ShotRig.Frame;
                for (; _run >= 1 && _playing; _run--)
                {
                    if (_desk.Rig.Round || _desk.At < _desk.To - 1e-3f) _desk.Rig.Step();
                    else if ((_rest += 1 / _speed) > 40) // a look at the finish, then from the top
                    {
                        _rest = 0;
                        _desk.Go(_desk.From);
                    }
                }
            }
            var k = 1 - Mathf.Exp(-14 * dt);
            (_turnNow, _tiltNow, _nearNow) = (Mathf.LerpAngle(_turnNow, _turn, k), Mathf.Lerp(_tiltNow, _tilt, k), Mathf.Lerp(_nearNow, _near, k));
            var save = _desk.Group == MoveGroup.Save;
            var look = _place + new Vector3(0, save ? 0.80f : Mathf.Lerp(1.02f, 1.10f, Mathf.InverseLerp(1, 2, _nearNow)), 0.2f);
            // Near, it's what's being worked on that's looked at.
            look = Vector3.Lerp(look, _desk.Man.Root.TransformPoint(_desk.Place(_node)), Mathf.InverseLerp(1.3f, 2.6f, _nearNow));
            var eye = look + Quaternion.Euler(-_tiltNow, _turnNow, 0) * new Vector3(0, 0, 5.7f / _nearNow);
            eye.y = Mathf.Max(eye.y, _place.y + 0.1f);
            _camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, _tiltNow > 85 ? Quaternion.Euler(0, _turnNow, 0) * Vector3.back : Vector3.up));
            _puck.gameObject.SetActive(_desk.Rig.PuckSeen);
            _puck.localPosition = _desk.Rig.Puck + Vector3.up * 0.0127f;
            Point();
            _gizmo.MarkDirtyRepaint();
            if (_stale || _playing) Tell();
        }

        /// <summary>Every handle over what it holds.</summary>
        private void Point()
        {
            var (w, h) = (_view.layout.width, _view.layout.height);
            if (!(w > 0) || _picture == null) return;
            var has = _desk.Nodes;
            foreach (var (n, (dot, _)) in _handles)
            {
                var on = !_playing && has.Contains(n);
                dot.Show(on);
                if (!on) continue;
                var at = Seen(_desk.Place(n));
                (dot.style.left, dot.style.top) = (at.x, at.y);
            }
        }

        private void Tell()
        {
            _stale = false;
            var at = _desk.At;
            _play.text = _playing ? "Stop" : "Play";
            var gone = _desk.Group == MoveGroup.Save ? "the puck gets to him" : "the puck leaves";
            _time.text = $"Frame {_desk.On + 1} of {_desk.Frames + (_desk.Rig.Round ? 0 : 1)}   " + (_desk.Rig.Round ? $"{at * 100:0}% of the way round" : Mathf.Abs(at) < 0.009f ? gone : at < 0 ? $"{-at:0.00} s before {gone}" : $"{at:0.00} s after");
            _needle.style.left = Length.Percent(100 * Mathf.InverseLerp(_desk.From, _desk.To, at));
            if (_playing) return;
            _what.text = _desk.Moment >= 0 ? "On a moment. Move something to change it." : "Between moments. Move something and this frame becomes one.";
            var wrong = _desk.Trouble();
            _trouble.text = wrong;
            _trouble.Show(wrong != "");
            foreach (var (k, times, dial) in _dials)
            {
                if (!dial.Held) dial.Say(Mathf.Round(_desk.Get(k) * times));
                // Moved some other way while it's on the stick.
                if (_node == Node.LowHand && k >= MovePose.At(Node.LowHand) && k < MovePose.At(Node.LowHand) + 3) dial.SetEnabled(!_desk.OnStick(_node));
            }
            _undo.SetEnabled(_desk.CanUndo);
            _redo.SetEnabled(_desk.CanRedo);
            _drop.SetEnabled(_desk.CanDrop);
            _reset.SetEnabled(!_desk.Original);
            Marks(gone);
        }

        private void Marks(string gone)
        {
            var some = _desk.Move.Moments.Select(m => m.At).Where(t => t > _desk.From - 0.005f && t < _desk.To + 0.005f).ToList();
            var key = $"{_desk.Group} {_desk.Name} {_desk.Frames} {string.Join(" ", some)}";
            if (key == _marked) return;
            _marked = key;
            _marks.Clear();
            float Along(float t) => 100 * Mathf.InverseLerp(_desk.From, _desk.To, t);
            for (var f = 0; f <= _desk.Frames; f++) _marks.Box("shots-frame").style.left = Length.Percent(100f * f / _desk.Frames);
            if (!_desk.Rig.Round)
            {
                var line = _marks.Box("shots-gone");
                line.style.left = Length.Percent(Along(0));
                line.Text(char.ToUpperInvariant(gone[0]) + gone.Substring(1), "shots-gone-words");
            }
            foreach (var t in some) _marks.Box("shots-moment").style.left = Length.Percent(Along(t));
        }

        // ------------------------------------------------------------------ gamepad and keys

        /// <summary>A letter typed into a save's name isn't an order.</summary>
        private bool Typing => focusController?.focusedElement is VisualElement e && (e is TextField || e.GetFirstAncestorOfType<TextField>() != null);

        public void Keys(Gamepad? pad, Keyboard? keys, float dt)
        {
            if (keys != null && !Typing)
            {
                if (keys.spaceKey.wasPressedThisFrame) Play();
                if (keys.commaKey.wasPressedThisFrame) Step(-1);
                if (keys.periodKey.wasPressedThisFrame) Step(1);
                if (keys.wKey.wasPressedThisFrame) Mode(false);
                if (keys.eKey.wasPressedThisFrame && MoveDesk.Turns(_node)) Mode(true);
                if (keys.ctrlKey.isPressed && keys.zKey.wasPressedThisFrame) Seen(_desk.Undo, true);
                if (keys.ctrlKey.isPressed && keys.yKey.wasPressedThisFrame) Seen(_desk.Redo, true);
            }
            if (pad == null || !Device.Pad) return;
            var stick = pad.rightStick.ReadValue();
            if (stick.magnitude > 0.2f) (_turn, _tilt) = (_turn - stick.x * 150 * dt, Mathf.Clamp(_tilt + stick.y * 80 * dt, 0, 88));
            if (pad.leftShoulder.wasPressedThisFrame) Step(-1);
            if (pad.rightShoulder.wasPressedThisFrame) Step(1);
            if (pad.leftTrigger.wasPressedThisFrame) Hop(-1);
            if (pad.rightTrigger.wasPressedThisFrame) Hop(1);
            if (pad.buttonNorth.wasPressedThisFrame) Play();
            if (pad.buttonWest.wasPressedThisFrame) Seen(_desk.Undo, true);
            if (pad.selectButton.wasPressedThisFrame)
            {
                var has = _desk.Nodes.ToList();
                Pick(has[(has.IndexOf(_node) + 1) % has.Count]);
            }
        }

        public void Hints(VisualElement at)
        {
            at.Hint(PadKeys.LB | PadKeys.RB, "Frame");
            at.Hint(PadKeys.LT | PadKeys.RT, "Moment");
            at.Hint(PadKeys.Left | PadKeys.Right, "Change");
            at.Text(Device.Sony ? "R" : "RS", "cap");
            at.Text("Look round", "hint-words");
            at.Hint(PadKeys.Y, "Play");
            at.Hint(PadKeys.X, "Undo");
            at.Hint(PadKeys.B, "Done");
        }

        public void Dispose()
        {
            _camera.targetTexture = null;
            _kit.Dispose();
            if (_picture != null) Gm.Room.Drop(_picture);
            Gm.Room.Drop(_root);
        }
    }
}
