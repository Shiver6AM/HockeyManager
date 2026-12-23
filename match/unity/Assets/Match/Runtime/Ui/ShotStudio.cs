#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// The shots, stopped at any frame, with handles on his hands, elbows and blade to drag them where they should be. What's
    /// changed is kept as it's changed, and the game plays it from then on (<see cref="ShotDesk"/>).
    /// </summary>
    public sealed class ShotStudio : VisualElement, IDisposable
    {
        private static readonly (ActionKind Kind, string Name)[] Kinds =
        {
            (ActionKind.SlapShot, "Slap shot"), (ActionKind.WristShot, "Wrist shot"), (ActionKind.SnapShot, "Snap shot"), (ActionKind.Backhand, "Backhand"),
        };
        private static readonly (ShotDesk.Grab Grab, string Name, string Class)[] Handles =
        {
            (ShotDesk.Grab.TopElbow, "Top elbow", "elbow"), (ShotDesk.Grab.LowElbow, "Low elbow", "elbow"), (ShotDesk.Grab.Blade, "Blade", "blade"),
            (ShotDesk.Grab.LowHand, "Low hand", "hand"), (ShotDesk.Grab.TopHand, "Top hand", "hand"),
        };
        private static readonly string[] Parts = { "Hands", "Elbows", "Stick", "Body", "Skates" };
        private static readonly float[] Speeds = { 1, 0.25f, 0.1f };

        private readonly Vector3 _place = new Vector3(0, -900, 0);
        private readonly GameObject _root;
        private readonly Camera _camera;
        private readonly SkaterFigure _man;
        private readonly TeamKit _kit;
        private readonly Transform _puck;
        private RenderTexture? _picture;
        private readonly ShotDesk _desk;

        private readonly VisualElement _view, _track, _marks, _needle;
        private readonly ScrollView _side;
        private readonly Label _what, _trouble, _time;
        private readonly Button _play, _undo, _redo, _drop, _reset;
        private readonly List<Button> _tabs = new List<Button>(), _parts = new List<Button>(), _looks = new List<Button>();
        private readonly Dictionary<ShotDesk.Grab, VisualElement> _handles = new Dictionary<ShotDesk.Grab, VisualElement>();
        private readonly List<(ShotDesk.Setting Setting, Dial Dial)> _dials = new List<(ShotDesk.Setting, Dial)>();
        private string _part = "Hands", _marked = "";
        private bool _playing, _stale = true;
        private float _speed = 0.25f, _run, _rest, _turn = 25, _tilt = 4, _near = 1, _turnNow = 25, _tiltNow = 4, _nearNow = 1;
        private ShotDesk.Grab? _held;
        private Vector2 _from;
        /// <summary>Where it was when it was taken hold of.</summary>
        private Vector3 _grabbed;

        public ShotDesk Desk => _desk;
        public bool Playing => _playing;

        /// <param name="team">Whose jersey he wears.</param>
        public ShotStudio(TeamSetup team, PlayerSetup him, string number, Action done)
        {
            AddToClassList("looks");
            AddToClassList("shots");
            _root = new GameObject("Shot studio");
            _root.transform.position = _place;
            _man = new SkaterFigure("Shooter", false, 1, 1.85f, 0.45f, _root.transform, null);
            _man.Label.gameObject.SetActive(false);
            _man.Marker.gameObject.SetActive(false);
            _man.Track.enabled = false;
            _man.Root.position = _place;
            var d = Designs.For(team);
            _kit = new TeamKit(d, d.Home, team.Name);
            _kit.Dress(_man.Model, him.LastName, number, now: true);
            _man.Model.Face(Look(him));
            var ice = Shapes.Primitive(PrimitiveType.Cylinder, "Ice", _root.transform, Mats.Hard(new Color(0.42f, 0.48f, 0.57f), 0.82f));
            ice.transform.localPosition = new Vector3(0, -0.05f, 0);
            ice.transform.localScale = new Vector3(14, 0.05f, 14);
            _puck = Shapes.Primitive(PrimitiveType.Cylinder, "Puck", _root.transform, Mats.Solid(new Color(0.03f, 0.03f, 0.035f))).transform;
            _puck.localScale = new Vector3(0.076f, 0.0127f, 0.076f);
            _camera = new GameObject("Shot camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform, false);
            (_camera.fieldOfView, _camera.nearClipPlane, _camera.farClipPlane) = (26, 0.05f, 40);
            (_camera.clearFlags, _camera.backgroundColor, _camera.enabled) = (CameraClearFlags.SolidColor, new Color(0.075f, 0.105f, 0.17f), false);
            Lens.Television(_camera);
            Lamp(new Vector3(-2.5f, 4.2f, 3.5f), 34);
            Lamp(new Vector3(3.2f, 3.6f, 2.5f), 16);
            Lamp(new Vector3(0.5f, 4.0f, -3.8f), 22);
            _desk = new ShotDesk(_man.Model, 1, Shots.Sheet, Keep);

            var left = this.Box("looks-man");
            _view = left.Box("shots-view");
            _view.pickingMode = PickingMode.Position;
            _view.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            _view.RegisterCallback<PointerDownEvent>(e => _view.CapturePointer(e.pointerId));
            _view.RegisterCallback<PointerUpEvent>(e => _view.ReleasePointer(e.pointerId));
            _view.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_view.HasPointerCapture(e.pointerId)) return;
                _turn -= e.deltaPosition.x * 0.4f;
                _tilt = Mathf.Clamp(_tilt + e.deltaPosition.y * 0.3f, 0, 88);
            });
            _view.RegisterCallback<WheelEvent>(e => Closer(e.delta.y < 0 ? 1.12f : 1 / 1.12f));
            foreach (var (grab, words, kind) in Handles) Handle(grab, words, kind);
            var name = left.Box("looks-name");
            name.Text("Shot studio", "looks-last shots-title");
            _what = name.Text("", "looks-line");
            _trouble = name.Text("", "looks-line shots-trouble");
            var views = left.Box("shots-views");
            foreach (var (words, turn, tilt) in new[] { ("Front", 0f, 4f), ("Puck side", 1f, 4f), ("Behind", 180f, 8f), ("Other side", -1f, 4f), ("Above", 0f, 80f) })
                views.Press(words, () => (_turn, _tilt) = (Mathf.Abs(turn) == 1 ? turn * _desk.Hand * -90 * (_desk.Kind == ActionKind.Backhand ? -1 : 1) : turn, tilt), "button");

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

            var right = this.Box("looks-side");
            var tabs = right.Box("looks-tabs");
            foreach (var (kind, words) in Kinds)
            {
                var b = tabs.Press(words, () => Open(kind), "looks-tab");
                b.focusable = false;
                _tabs.Add(b);
            }
            var parts = right.Box("shots-parts");
            foreach (var part in Parts) _parts.Add(parts.Press(part, () => Part(part), "button"));
            _side = right.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "looks-list");
            var set = right.Box("shots-set");
            set.Pick("Change", new[] { "This moment", "Whole shot" }, 0, k => _desk.Whole = k == 1);
            set.Pick("He shoots", new[] { "Left", "Right" }, 0, k => Seen(() => _desk.Open(_desk.Kind, k == 0 ? 1 : -1)));
            set.Pick("Skating", new[] { "Standing", "At speed" }, 0, k => Seen(() => _desk.Open(_desk.Kind, null, k == 0 ? 0 : 7)));
            var foot = right.Box("looks-foot");
            _undo = foot.Press("Undo", () => Seen(_desk.Undo), "button");
            _redo = foot.Press("Redo", () => Seen(_desk.Redo), "button");
            _drop = foot.Press("Remove moment", () => Seen(_desk.Drop), "button");
            _reset = foot.Press("Original", () => Seen(_desk.Reset), "button");
            foot.Press("Done", done, "button main");
            Pace(_speed);
            Open(ActionKind.SlapShot);
        }

        private void Lamp(Vector3 at, float power)
        {
            var l = new GameObject("Lamp").AddComponent<Light>();
            l.transform.SetParent(_root.transform, false);
            l.transform.localPosition = at;
            l.transform.LookAt(_place + Vector3.up);
            (l.type, l.color, l.intensity, l.range, l.spotAngle) = (LightType.Spot, new Color(1f, 0.98f, 0.95f), power, 12, 60);
        }

        private static HockeyGM.Match.Design.Look Look(PlayerSetup p) => HockeyGM.Match.Design.Look.Of(p);

        /// <summary>Kept on this computer as soon as it's changed; nothing is kept that's no different from the game's own.</summary>
        private void Keep(ShotSheet sheet)
        {
            try
            {
                if (_desk != null && _desk.AllOriginal) ShotSheet.Forget();
                else sheet.Save();
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { Debug.LogWarning("The shots couldn't be saved: " + e.Message); }
        }

        // ------------------------------------------------------------------ what's showing

        public void Open(ActionKind kind)
        {
            for (var i = 0; i < Kinds.Length; i++) _tabs[i].EnableInClassList("on", Kinds[i].Kind == kind);
            Seen(() => _desk.Open(kind));
            Part(_part);
        }

        private void Part(string part)
        {
            _part = part;
            for (var i = 0; i < Parts.Length; i++) _parts[i].EnableInClassList("on", Parts[i] == part);
            _side.Clear();
            _dials.Clear();
            foreach (var s in ShotDesk.Settings.Where(s => s.Part == part))
            {
                var set = s;
                var dial = new Dial(s.Name, s.Low, s.High, 0, s.Step, v => Seen(() => _desk.Set(set, (float)v)), v => $"{v:0}{set.Unit}");
                _side.Add(dial);
                _dials.Add((s, dial));
            }
            _side.contentContainer.Text(part switch
            {
                "Hands" => "Out is toward his forehand, ahead is toward the net. Or drag the dots on his hands.",
                "Elbows" => "More swings the elbow away from his body. Left at 0 it hangs where it likes.",
                "Stick" => "While the blade is on the puck the game puts it there, so only the bend can be set.",
                "Body" => "Turns are toward his forehand.",
                _ => "The front skate is the one nearer the net.",
            }, "shots-note");
            _stale = true;
        }

        private void Seen(Action act)
        {
            act();
            _stale = true;
        }

        public void Play()
        {
            _playing = !_playing;
            if (_playing && _desk.At >= _desk.To - 0.02f) _desk.Go(_desk.From);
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
            Seen(() => _desk.Go(_desk.At + by * ShotRig.Frame));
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

        private void Closer(float by) => _near = Mathf.Clamp(_near * by, 0.7f, 5);

        // ------------------------------------------------------------------ the handles

        private void Handle(ShotDesk.Grab grab, string words, string kind)
        {
            var h = _view.Box("shots-handle " + kind);
            h.pickingMode = PickingMode.Position;
            h.name = words;
            h.Text(words, "shots-handle-name");
            _handles[grab] = h;
            h.RegisterCallback<PointerDownEvent>(e =>
            {
                e.StopPropagation();
                _playing = false;
                h.CapturePointer(e.pointerId);
                (_held, _from) = (grab, e.position);
                _desk.Hold();
                _grabbed = _desk.Place(grab);
                h.AddToClassList("held");
                Part(kind == "hand" ? "Hands" : kind == "elbow" ? "Elbows" : "Stick");
            });
            h.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_held != grab || !h.HasPointerCapture(e.pointerId)) return;
                e.StopPropagation();
                Pull(grab, (Vector2)e.position - _from);
            });
            void Let()
            {
                if (_held != grab) return;
                _held = null;
                h.RemoveFromClassList("held");
                Seen(_desk.Release);
            }
            h.RegisterCallback<PointerUpEvent>(e =>
            {
                e.StopPropagation();
                Let();
                h.ReleasePointer(e.pointerId);
            });
            h.RegisterCallback<PointerCaptureOutEvent>(_ => Let());
        }

        /// <summary>Move what's held this far across the picture: it goes with the pointer, flat to the screen.</summary>
        public void Pull(ShotDesk.Grab grab, Vector2 by)
        {
            var high = _view.layout.height;
            if (!(high > 0)) return;
            var eye = _camera.transform;
            var far = Vector3.Dot(_man.Model.Root.TransformPoint(_grabbed) - eye.position, eye.forward);
            var dot = 2 * far * Mathf.Tan(_camera.fieldOfView * Mathf.Deg2Rad / 2) / high;
            Seen(() => _desk.Drag(grab, _man.Model.Root.InverseTransformVector((eye.right * by.x - eye.up * by.y) * dot)));
        }

        private void Fit()
        {
            var (w, h) = (_view.layout.width, _view.layout.height);
            if (!(w > 10 && h > 10)) return;
            var fine = Mathf.Max(1, Screen.height / Mathf.Max(1, panel?.visualTree.layout.height ?? Screen.height));
            var (x, y) = (Mathf.Min(4096, Mathf.RoundToInt(w * fine)), Mathf.Min(4096, Mathf.RoundToInt(h * fine)));
            if (_picture != null && _picture.width == x && _picture.height == y) return;
            var old = _picture;
            _picture = new RenderTexture(x, y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4, name = "Shot studio" };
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
                    if (_desk.At < _desk.To - 1e-3f) _desk.Rig.Step();
                    else if ((_rest += 1 / _speed) > 40) // a look at the finish, then from the top
                    {
                        _rest = 0;
                        _desk.Go(_desk.From);
                    }
                }
            }
            if (_held != null) for (var go = 0; go < 2 && _desk.Closer(); go++) _stale = true;
            var k = 1 - Mathf.Exp(-14 * dt);
            (_turnNow, _tiltNow, _nearNow) = (Mathf.LerpAngle(_turnNow, _turn, k), Mathf.Lerp(_tiltNow, _tilt, k), Mathf.Lerp(_nearNow, _near, k));
            var look = _place + new Vector3(0, Mathf.Lerp(1.02f, 1.10f, Mathf.InverseLerp(1, 2, _nearNow)), 0.2f);
            var eye = look + Quaternion.Euler(-_tiltNow, _turnNow, 0) * new Vector3(0, 0, 5.7f / _nearNow);
            eye.y = Mathf.Max(eye.y, _place.y + 0.1f);
            _camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, _tiltNow > 85 ? Quaternion.Euler(0, _turnNow, 0) * Vector3.back : Vector3.up));
            _puck.localPosition = _desk.Rig.Puck + Vector3.up * 0.0127f;
            Point();
            if (_stale || _playing) Tell();
        }

        /// <summary>Every handle over what it holds.</summary>
        private void Point()
        {
            var (w, h) = (_view.layout.width, _view.layout.height);
            if (!(w > 0) || _picture == null) return;
            foreach (var (grab, dot) in _handles)
            {
                var at = _camera.WorldToViewportPoint(_man.Model.Root.TransformPoint(_desk.Place(grab)));
                dot.Show(!_playing && at.z > 0 && !(grab == ShotDesk.Grab.Blade && _desk.OnPuck));
                (dot.style.left, dot.style.top) = (at.x * w, (1 - at.y) * h);
            }
        }

        private void Tell()
        {
            _stale = false;
            var at = _desk.At;
            _play.text = _playing ? "Stop" : "Play";
            var moment = _desk.Moment;
            _time.text = $"Frame {_desk.Frame + 1} of {_desk.Frames + 1}   {(Mathf.Abs(at) < 0.005f ? "the puck leaves" : at < 0 ? $"{-at:0.00} s before the puck leaves" : $"{at:0.00} s after")}";
            _needle.style.left = Length.Percent(100 * Mathf.InverseLerp(_desk.From, _desk.To, at));
            if (_playing) return;
            _what.text = moment >= 0 ? "On a moment. Drag a dot to change it." : "Between moments. Drag a dot and this frame becomes one.";
            var wrong = _desk.Stretched ? _held == ShotDesk.Grab.Blade ? "That's as far as the stick reaches from his hands" : _desk.OnPuck && _held == ShotDesk.Grab.TopHand ? "The blade is on the puck, so his hand goes round it" : "That's as far as his arm goes" : _desk.Trouble();
            _trouble.text = wrong;
            _trouble.Show(wrong != "");
            var now = _desk.Now();
            foreach (var (s, dial) in _dials)
            {
                if (!dial.Held) dial.Say(Mathf.Round(now[s.Index] * s.Times));
                dial.SetEnabled(!(_desk.OnPuck && s.Index >= ShotSheet.Blade && s.Index < ShotSheet.Free));
            }
            _undo.SetEnabled(_desk.CanUndo);
            _redo.SetEnabled(_desk.CanRedo);
            _drop.SetEnabled(_desk.CanDrop);
            _reset.SetEnabled(!_desk.Original);
            Marks();
        }

        private void Marks()
        {
            var some = _desk.Shot.Moments.Select(m => m[0]).Where(t => t > _desk.From - 0.005f && t < _desk.To + 0.005f).ToList();
            var key = $"{_desk.Kind} {_desk.Frames} {string.Join(" ", some)}";
            if (key == _marked) return;
            _marked = key;
            _marks.Clear();
            float Along(float t) => 100 * Mathf.InverseLerp(_desk.From, _desk.To, t);
            for (var f = 0; f <= _desk.Frames; f++) _marks.Box("shots-frame").style.left = Length.Percent(100f * f / _desk.Frames);
            var gone = _marks.Box("shots-gone");
            gone.style.left = Length.Percent(Along(0));
            gone.Text("Puck leaves", "shots-gone-words");
            foreach (var t in some) _marks.Box("shots-moment").style.left = Length.Percent(Along(t));
        }

        // ------------------------------------------------------------------ gamepad and keys

        public void Keys(Gamepad? pad, Keyboard? keys, float dt)
        {
            if (keys != null)
            {
                if (keys.spaceKey.wasPressedThisFrame) Play();
                if (keys.commaKey.wasPressedThisFrame) Step(-1);
                if (keys.periodKey.wasPressedThisFrame) Step(1);
                if (keys.ctrlKey.isPressed && keys.zKey.wasPressedThisFrame) Seen(_desk.Undo);
                if (keys.ctrlKey.isPressed && keys.yKey.wasPressedThisFrame) Seen(_desk.Redo);
            }
            if (pad == null || !Device.Pad) return;
            var stick = pad.rightStick.ReadValue();
            if (stick.magnitude > 0.2f) (_turn, _tilt) = (_turn - stick.x * 150 * dt, Mathf.Clamp(_tilt + stick.y * 80 * dt, 0, 88));
            if (pad.leftShoulder.wasPressedThisFrame) Step(-1);
            if (pad.rightShoulder.wasPressedThisFrame) Step(1);
            if (pad.leftTrigger.wasPressedThisFrame) Hop(-1);
            if (pad.rightTrigger.wasPressedThisFrame) Hop(1);
            if (pad.buttonNorth.wasPressedThisFrame) Play();
            if (pad.buttonWest.wasPressedThisFrame) Seen(_desk.Undo);
            if (pad.selectButton.wasPressedThisFrame) Open(Kinds[(Array.FindIndex(Kinds, x => x.Kind == _desk.Kind) + 1) % Kinds.Length].Kind);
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
