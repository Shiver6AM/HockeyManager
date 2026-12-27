#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Game.Gm;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>
    /// The skill web, to walk about on: a stick goes from skill to skill, a mouse drags it and turns the wheel to come closer. Whatever he's
    /// standing on is told about on the right, with the road to it and what that costs.
    /// </summary>
    public sealed class SkillWebView : VisualElement
    {
        private const float Half = 1400;
        private static readonly Color Dark = new Color(0.071f, 0.078f, 0.09f), Pale = new Color(0.93f, 0.94f, 0.95f), Road = new Color(0.94f, 0.86f, 0.39f);

        private readonly Action<string, double?> _take;
        private readonly Action<string> _give;
        private readonly Action<int, string?, string?> _mark;
        private readonly VisualElement _sky, _map, _lines, _road, _dots, _ring;
        private readonly ScrollView _side;
        private readonly Dictionary<WebNode, Label> _names = new Dictionary<WebNode, Label>();
        private CareerPage? _data;
        private HashSet<string> _taken = new HashSet<string>(), _taught = new HashSet<string>();
        private HashSet<WebNode> _onRoad = new HashSet<WebNode>();
        private WebNode _at;
        private Vector2 _pan, _to;
        private float _near = 0.95f, _nearTo = 0.95f;
        private bool _began, _dragged;
        private double _spot;

        /// <summary>The one he's standing on.</summary>
        public WebNode At => _at;

        public SkillWebView(Action<string, double?> take, Action<string> give, Action<int, string?, string?> mark)
        {
            (_take, _give, _mark) = (take, give, mark);
            AddToClassList("web");
            focusable = true;
            _sky = this.Box("web-sky");
            _sky.pickingMode = PickingMode.Position;
            _map = _sky.Box("web-map");
            _lines = Layer(Lines);
            _road = Layer(Roads);
            _dots = Layer(Dots);
            _ring = _map.Box("web-ring");
            foreach (var r in SkillWeb.Regions)
            {
                var own = SkillWeb.Nodes.Where(n => n.Region == r && n.Region2 == null).ToList();
                var far = own.OrderByDescending(n => n.X * n.X + n.Y * n.Y).First();
                var way = new Vector2((float)own.Average(n => n.X), (float)own.Average(n => n.Y)).normalized;
                var l = Said(r.Name, way * (new Vector2(far.X, far.Y).magnitude + 110), "web-region");
                l.style.color = Colour(r);
            }
            foreach (var n in SkillWeb.Nodes.Where(n => n.Kind is "skill" or "key"))
                _names[n] = Said(n.Name, new Vector2(n.X, n.Y + Size(n) + 4), n.IsKey ? "web-name key" : "web-name");
            _side = this.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "web-side");
            _at = SkillWeb.Nodes[0];

            var from = Vector2.zero;
            _sky.RegisterCallback<PointerDownEvent>(e =>
            {
                _sky.CapturePointer(e.pointerId);
                (_dragged, from) = (false, e.localPosition);
                Focus();
            });
            _sky.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_sky.HasPointerCapture(e.pointerId)) return;
                if (!_dragged && ((Vector2)e.localPosition - from).magnitude < 6) return;
                _dragged = true;
                _pan = _to = _pan + (Vector2)e.deltaPosition;
                Place();
            });
            _sky.RegisterCallback<PointerUpEvent>(e =>
            {
                _sky.ReleasePointer(e.pointerId);
                if (_dragged) return;
                var on = On(((Vector2)e.localPosition - _sky.layout.size / 2 - _pan) / _near);
                if (on == null) return;
                if (on == _at) Act();
                else Stand(on, false);
            });
            _sky.RegisterCallback<WheelEvent>(e =>
            {
                Closer(e.delta.y < 0 ? 1.15f : 1 / 1.15f, e.localMousePosition - _sky.layout.size / 2);
                e.StopPropagation();
            });
            RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.target != this) return;
                var by = e.direction switch
                {
                    NavigationMoveEvent.Direction.Up => Vector2.down, NavigationMoveEvent.Direction.Down => Vector2.up,
                    NavigationMoveEvent.Direction.Left => Vector2.left, NavigationMoveEvent.Direction.Right => Vector2.right, _ => Vector2.zero,
                };
                if (by == Vector2.zero) return;
                e.StopPropagation();
                focusController?.IgnoreEvent(e);
                if (Beyond(by) is { } next) Stand(next, true);
            });
            RegisterCallback<NavigationSubmitEvent>(e =>
            {
                if (e.target != this) return;
                e.StopPropagation();
                Act();
            });
            RegisterCallback<GeometryChangedEvent>(_ => Place());
        }

        private VisualElement Layer(Action<Painter2D> draw)
        {
            var e = _map.Box("web-layer");
            e.generateVisualContent += c => draw(c.painter2D);
            return e;
        }

        private Label Said(string words, Vector2 at, string classes)
        {
            var l = _map.Text(words, classes);
            (l.style.left, l.style.top) = (at.x + Half - 100, at.y + Half);
            return l;
        }

        private static Color Colour(WebRegion r) => ColorUtility.TryParseHtmlString(r.Color, out var c) ? c : Color.gray;
        private static float Size(WebNode n) => n.Kind switch { "key" => 27, "skill" => 17, "start" => 21, "socket" => 11, _ => 8 };
        private static Vector2 Of(WebNode n) => new Vector2(n.X + Half, n.Y + Half);

        // ------------------------------------------------------------------ what's on it

        /// <summary>What the league now says of him.</summary>
        public void Set(CareerPage d)
        {
            _data = d;
            _taken = new HashSet<string>(d.Career.Taken);
            _taught = new HashSet<string>((d.Career.Life?.Taught ?? new List<CareerLesson>()).Select(t => t.Skill));
            if (d.Career.Spot is double spot) _spot = spot;
            if (!_began)
            {
                _began = true;
                // (At the last he took, where he left off.)
                _at = SkillWeb.Find(d.Career.Taken.LastOrDefault() ?? "") ?? _at;
                _pan = _to = -new Vector2(_at.X, _at.Y) * _near;
            }
            foreach (var (n, l) in _names)
            {
                l.EnableInClassList("has", _taken.Contains(n.Id) || _taught.Contains(n.Id));
                l.EnableInClassList("later", !n.Works);
            }
            _lines.MarkDirtyRepaint();
            _dots.MarkDirtyRepaint();
            Stand(_at, false);
        }

        private static void Edges(Action<WebNode, WebNode> each)
        {
            foreach (var a in SkillWeb.Nodes)
                foreach (var b in a.Next)
                    if (string.CompareOrdinal(a.Id, b.Id) < 0) each(a, b);
        }

        private void Lines(Painter2D p)
        {
            foreach (var has in new[] { false, true })
            {
                (p.lineWidth, p.strokeColor, p.lineCap) = (has ? 5 : 2, has ? Pale : new Color(0.29f, 0.32f, 0.37f), LineCap.Round);
                p.BeginPath();
                Edges((a, b) =>
                {
                    if ((_taken.Contains(a.Id) && _taken.Contains(b.Id)) != has) return;
                    p.MoveTo(Of(a));
                    p.LineTo(Of(b));
                });
                p.Stroke();
            }
        }

        private void Roads(Painter2D p)
        {
            if (_at?.Kind == "socket")
            {
                // How far it reaches.
                p.BeginPath();
                p.Arc(Of(_at), (float)Marks.Reach, 0, 360);
                (p.lineWidth, p.strokeColor) = (3, new Color(0.94f, 0.86f, 0.39f, 0.5f));
                p.Stroke();
            }
            if (_onRoad.Count == 0) return;
            (p.lineWidth, p.strokeColor, p.lineCap) = (5, Road, LineCap.Round);
            p.BeginPath();
            Edges((a, b) =>
            {
                bool Has(WebNode n) => _onRoad.Contains(n) || _taken.Contains(n.Id);
                if (!Has(a) || !Has(b) || !_onRoad.Contains(a) && !_onRoad.Contains(b)) return;
                // (Only from the one of his it starts at.)
                if (_taken.Contains(a.Id) || _taken.Contains(b.Id))
                {
                    var own = _taken.Contains(a.Id) ? b : a;
                    if (own != _first) return;
                }
                p.MoveTo(Of(a));
                p.LineTo(Of(b));
            });
            p.Stroke();
        }

        private WebNode? _first;

        private void Dots(Painter2D p)
        {
            foreach (var n in SkillWeb.Nodes)
            {
                var (at, r, c, has) = (Of(n), Size(n), Colour(n.Region), _taken.Contains(n.Id) || _taught.Contains(n.Id));
                var near = !has && n.Next.Any(x => _taken.Contains(x.Id));
                var faint = !n.Works && !has;
                p.BeginPath();
                if (n.IsKey)
                {
                    // Eight sides.
                    for (var k = 0; k < 8; k++)
                    {
                        var a = Mathf.PI / 8 + k * Mathf.PI / 4;
                        var v = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                        if (k == 0) p.MoveTo(v);
                        else p.LineTo(v);
                    }
                    p.ClosePath();
                }
                else p.Arc(at, r, 0, 360);
                p.fillColor = has ? c : Color.Lerp(Dark, c, faint ? 0.05f : near ? 0.35f : 0.16f);
                p.Fill();
                (p.lineWidth, p.strokeColor) = (n.IsKey ? 4 : n.Kind == "skill" ? 3 : 2, has ? Pale : Color.Lerp(Dark, c, faint ? 0.3f : near ? 1 : 0.62f));
                p.Stroke();
                if (n.Region2 == null || has) continue;
                p.BeginPath();
                p.Arc(at, r, -90, 90);
                p.strokeColor = Color.Lerp(Dark, Colour(n.Region2), faint ? 0.3f : near ? 1 : 0.62f);
                p.Stroke();
            }
        }

        // ------------------------------------------------------------------ getting about

        private void Place()
        {
            _map.style.translate = new Translate(_pan.x, _pan.y);
            _map.style.scale = new Scale(new Vector3(_near, _near, 1));
        }

        private void Closer(float by, Vector2 around)
        {
            var was = _near;
            _near = _nearTo = Mathf.Clamp(_near * by, 0.33f, 1.8f);
            _pan = _to = around + (_pan - around) * (_near / was);
            Place();
        }

        public void Tick(float dt)
        {
            if ((_pan - _to).sqrMagnitude < 0.2f && Mathf.Abs(_near - _nearTo) < 0.001f) return;
            var k = 1 - Mathf.Exp(-12 * dt);
            _pan = Vector2.Lerp(_pan, _to, k);
            _near = Mathf.Lerp(_near, _nearTo, k);
            Place();
        }

        /// <summary>The one under a place on the map.</summary>
        private static WebNode? On(Vector2 at) => SkillWeb.Nodes.Select(n => (n, Off: (new Vector2(n.X, n.Y) - at).magnitude - Size(n))).Where(x => x.Off < 14).OrderBy(x => x.Off).FirstOrDefault().n;

        /// <summary>The next one that way: along a line of the web if there is one, or else whatever's nearest.</summary>
        private WebNode? Beyond(Vector2 by)
        {
            var here = new Vector2(_at.X, _at.Y);
            WebNode? best = null;
            var least = float.MaxValue;
            foreach (var n in SkillWeb.Nodes)
            {
                if (n == _at) continue;
                var off = new Vector2(n.X, n.Y) - here;
                var far = off.magnitude;
                var along = Vector2.Dot(off / Mathf.Max(1, far), by);
                var linked = _at.Next.Contains(n);
                if (along < (linked ? 0.45f : 0.72f) || far > 700) continue;
                var score = far * (1 + 2.2f * (1 - along)) * (linked ? 0.4f : 1);
                if (score < least) (least, best) = (score, n);
            }
            return best;
        }

        /// <summary>Stand on this one: the road to it lights up, and the side says what it is.</summary>
        public void Stand(WebNode n, bool follow)
        {
            _at = n;
            if (follow) _to = -new Vector2(n.X, n.Y) * _nearTo;
            var r = Size(n) + 9;
            var c = Of(n);
            (_ring.style.left, _ring.style.top, _ring.style.width, _ring.style.height) = (c.x - r, c.y - r, 2 * r, 2 * r);
            var road = _data == null ? null : SkillWeb.Road(_taken, n);
            _onRoad = new HashSet<WebNode>(road ?? new List<WebNode>());
            _first = road?.FirstOrDefault();
            _road.MarkDirtyRepaint();
            Tell(road);
        }

        internal static void Hints(VisualElement into)
        {
            into.Hint(PadKeys.A, "Take it");
            into.Hint(PadKeys.X, "Give it back");
            into.Hint(PadKeys.LB | PadKeys.RB, "Part of the web");
            into.Hint(PadKeys.LT | PadKeys.RT, "Closer");
            into.Text(Device.Sony ? "R" : "RS", "cap");
            into.Text("Look around", "hint-words");
            into.Hint(PadKeys.B, "Back");
        }

        internal void Keys(Gamepad pad, float dt)
        {
            var look = pad.rightStick.ReadValue();
            if (look.sqrMagnitude > 0.04f) _to = _pan += new Vector2(-look.x, look.y) * (1500 * dt);
            var zoom = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
            if (Mathf.Abs(zoom) > 0.1f) Closer(Mathf.Exp(zoom * 1.6f * dt), Vector2.zero);
            else if (look.sqrMagnitude > 0.04f) Place();
            if (pad.buttonWest.wasPressedThisFrame) Give();
            var by = (pad.rightShoulder.wasPressedThisFrame ? 1 : 0) - (pad.leftShoulder.wasPressedThisFrame ? 1 : 0);
            if (by == 0) return;
            var all = SkillWeb.Regions;
            Stand(all[(all.IndexOf(_at.Region) + by + all.Count) % all.Count].Start, true);
        }

        // ------------------------------------------------------------------ taking it

        private int CostOf(List<WebNode> road) => SkillWeb.Cost(_data!.Career.Taken.Concat(road.Select(n => n.Id))) - SkillWeb.Cost(_data.Career.Taken);

        /// <summary>He's among the marks in the side panel, and not on the web.</summary>
        internal bool Inside => focusController?.focusedElement is VisualElement f && f != this && _side.Contains(f);

        private void Act()
        {
            if (_at.Kind == "socket" && _taken.Contains(_at.Id))
            {
                _side.Q<Button>("mark 0")?.Focus();
                return;
            }
            if (_data == null || HockeyGM.Season.Careers.Check(_data.Career, _at.Id, out _) is not { } road) return;
            Ui.Pressed?.Invoke();
            _take(_at.Id, road.Any(n => n.Name == "One Spot") ? _spot >= 1 ? _spot : 2 : (double?)null);
        }

        private void Give()
        {
            if (_data == null || _data.Career.Back < 1 || !SkillWeb.CanGiveBack(_data.Career.Taken, _at)) return;
            Ui.Pressed?.Invoke();
            _give(_at.Id);
        }

        private static readonly string[] Spots = { "Top left", "Top right", "Bottom left", "Bottom right", "Between the legs" };

        private void Tell(List<WebNode>? road)
        {
            var into = _side.contentContainer;
            into.Clear();
            if (_data is not { } d) return;
            var top = into.Box("web-points");
            top.Text(Words.N(d.Points), "web-count" + (d.Points > 0 ? " some" : ""));
            var said = top.Box("");
            said.Text(d.Points == 1 ? "point to spend" : "points to spend", "home-words");
            said.Text($"Level {d.Level}, {d.Into:N0} of {d.Of:N0}", "dim");

            var n = _at;
            var has = _taken.Contains(n.Id);
            var kind = into.Text(n.Region2 == null ? n.Region.Name : $"{n.Region.Name} and {n.Region2.Name}", "web-kind");
            kind.style.color = Colour(n.Region);
            into.Text(n.Name, "web-title");
            if (n.Kind is "key" or "socket") into.Text(n.IsKey ? "Keystone: it changes how you play" : "Socket", "dim");
            into.Text(n.Does, "web-does");
            if (n.Price != "")
            {
                into.Text("What it costs you", "home-head");
                into.Text(n.Price, "web-price");
            }
            Rating(into, n, has);
            if (n.Name == "One Spot" && !has && n.Works)
            {
                into.Text("Your spot", "home-head");
                var row = into.Box("web-spots");
                for (var i = 1; i <= Spots.Length; i++)
                {
                    var k = i;
                    var b = row.Press(Spots[i - 1], () =>
                    {
                        _spot = k;
                        Tell(road);
                    }, "view" + ((_spot >= 1 ? _spot : 2) == i ? " on" : ""));
                    b.focusable = !Device.Pad;
                }
            }
            if (SkillWeb.Rival(n) is { } rival) into.Said("Can't be had with", rival, d.Career.Taken.Any(id => SkillWeb.Find(id)?.Name == rival) ? "down" : "");
            if (!n.Works) into.Text(n.IsKey ? "Still to come: it can't be taken yet." : "Still to come. You can go through it, and it works from the day it's in the game.", "web-later");

            if (has && n.Kind == "socket") Socket(into, d, n);
            else if (n.Kind == "socket") foreach (var m in d.Career.Marks ?? new List<CareerMark>()) if (m.At == null) into.Said("A mark of yours", Marks.Kind(m.Id).Name);
            if (has)
            {
                into.Said(n.Kind == "start" ? "This is where you began" : "You have it", "", "");
                if (n.Kind == "start") return;
                var can = SkillWeb.CanGiveBack(d.Career.Taken, n);
                if (d.Career.Back >= 1 && can)
                {
                    var b = into.Press("Give it back", Give, "solid career-play");
                    b.focusable = !Device.Pad;
                }
                into.Text(can ? $"You can take {Words.Some(d.Career.Back, "more point")} back this year." : "Others you have hang on it.", "dim wrap");
                return;
            }
            if (d.Career.Life?.Taught?.Find(t => t.Skill == n.Id) is { } lesson)
            {
                into.Said($"{lesson.Name} taught you this", "You have it", "up");
                into.Text("It cost no point. You can still take it to get past it.", "dim wrap");
            }
            if (road == null || n.Kind == "start") return;
            var cost = CostOf(road);
            into.Said("Price", Words.Some(cost, "point"), cost > d.Points ? "down" : "up");
            if (road.Count > 1)
            {
                into.Text("The road there", "home-head");
                foreach (var g in road.Take(road.Count - 1).GroupBy(x => x.Name)) into.Text(g.Count() > 1 ? $"{g.Key}, {(g.Count() == 2 ? "twice" : $"{g.Count()} times")}" : g.Key, "career-story");
            }
            if (HockeyGM.Season.Careers.Check(d.Career, n.Id, out var why) == null)
            {
                into.Text(why + ".", "web-later");
                return;
            }
            var take = into.Press(road.Count > 1 ? $"Take all {road.Count}" : "Take it", Act, "solid tall first career-play");
            take.focusable = !Device.Pad;
        }

        /// <summary>The mark being put in, while there's still a skill to choose for it.</summary>
        private int _choosing = -1;

        /// <summary>What's in a socket he has, and what else could be.</summary>
        private void Socket(VisualElement into, CareerPage d, WebNode n)
        {
            var marks = d.Career.Marks ?? new List<CareerMark>();
            into.Text(marks.Count == 0 ? "You have no marks yet. They come from what happens to you: a game seven, a year in the press box, a friend who retires." : "Your marks", marks.Count == 0 ? "web-later" : "home-head");
            for (var i = 0; i < marks.Count; i++)
            {
                var (m, k, kind) = (marks[i], i, Marks.Kind(marks[i].Id));
                var here = m.At == n.Id;
                var b = into.Press("", () =>
                {
                    if (here) _mark(k, null, null);
                    else if (kind.Picks && _choosing != k)
                    {
                        _choosing = k;
                        Stand(n, false);
                    }
                    else if (!kind.Picks) _mark(k, n.Id, null);
                }, "scene-answer evening" + (here ? " on" : "") + (i == 0 ? " first" : ""));
                b.name = "mark " + i;
                var words = b.Box("scene-answer-words");
                words.Text(kind.Name + (m.Team != null && d.Teams.TryGetValue(m.Team, out var t) ? $", {t.City}" : "") + (m.Done == true ? ", made up for" : ""), "scene-answer-text");
                words.Text(kind.How, "scene-terms");
                words.Text(kind.Does, "scene-terms");
                if (here) words.Text(m.Skill == null ? "It's in this one. Press to take it out." : $"It's in this one, for {SkillWeb.Find(m.Skill)?.Name}. Press to take it out.", "scene-terms against");
                else if (m.At != null) words.Text($"It's in the {SkillWeb.Find(m.At)?.Region.Name} socket.", "scene-terms against");
                if (_choosing != k || here) continue;
                var row = into.Box("web-spots");
                var some = Marks.InReach(n).Where(x => _taken.Contains(x.Id) == (m.Id == "kid")).ToList();
                foreach (var x in some)
                    row.Press(x.Name, () =>
                    {
                        _choosing = -1;
                        _mark(k, n.Id, x.Id);
                    }, "view").name = "for " + x.Id;
                if (some.Count == 0) into.Text(m.Id == "kid" ? "You have no named skill near this one to teach." : "There's none near this one that you haven't got.", "dim wrap");
            }
        }

        /// <summary>A small one that adds to a rating: from what to what.</summary>
        private void Rating(VisualElement into, WebNode n, bool has)
        {
            if (!n.Name.EndsWith(" +2") || _data!.Me.Skater is not { } r) return;
            var name = n.Name.Substring(0, n.Name.Length - 3);
            var k = Array.IndexOf(Words.SkaterLong, name == "Handling" ? "Puck handling" : name);
            if (k < 0) return;
            var now = r[(SkaterRating)k];
            into.Skill(Words.SkaterLong[k], has ? now : Math.Min(99, now + 2));
            if (!has) into.Text($"It's {Words.N(now)} now.", "dim");
        }
    }
}
