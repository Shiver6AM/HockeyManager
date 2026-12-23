#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// What a player looks like, with him standing there while it's changed: hair, beard, skin and eyes, and the shape of his face.
    /// Every choice is a picture of him with it. The same editor is used on a league's players and on the exhibition teams'.
    /// </summary>
    public sealed class LookEditor : VisualElement, IDisposable
    {
        public enum Tab { Hair, Beard, Skin, Face }

        private static readonly string[] TabNames = { "Hair", "Beard", "Skin and eyes", "Face" };
        /// <summary>The face's numbers in the order they're offered, and what they're called.</summary>
        private static readonly (string Shape, string Name)[] Dials =
        {
            ("Long", "Face length"), ("Wide", "Head width"), ("Full", "Fullness"), ("Cheek", "Cheekbones"), ("Jaw", "Jaw"), ("Chin", "Chin"), ("ChinWide", "Chin width"), ("ChinLong", "Chin length"),
            ("Slope", "Forehead"), ("Brow", "Brow"), ("BrowHigh", "Eyebrow height"), ("EyeOpen", "Eyelids"), ("Apart", "Eye spacing"), ("EyeDeep", "Eye depth"), ("Tilt", "Eye tilt"),
            ("Nose", "Nose size"), ("NoseWide", "Nose width"), ("NoseLong", "Nose length"), ("Tip", "Nose tip"), ("Bridge", "Nose bridge"), ("BridgeWide", "Bridge width"), ("Bent", "Broken nose"),
            ("Mouth", "Mouth width"), ("Lips", "Lips"), ("Corners", "Mouth corners"), ("MouthLow", "Mouth height"), ("EarBig", "Ear size"), ("EarOut", "Ears out"), ("Neck", "Neck"),
        };

        /// <summary>Who's in front of the camera.</summary>
        public sealed class Subject
        {
            public string First = "", Last = "", Line = "", Number = "", Team = "";
            public TeamDesign Design = null!;
            public bool Goalie;
            /// <summary>How he looks now, and how he'd look if nobody had chosen.</summary>
            public Look Now = null!, Own = null!;
        }

        private readonly Subject _who;
        private readonly Action<string?> _keep;
        private readonly Bust _bust = new Bust();
        private readonly Portraits _small = new Portraits(192);
        private readonly RenderTexture _picture = Bust.Paper(1100);
        private readonly VisualElement _view, _tabs;
        private readonly ScrollView _side;
        private readonly Button _undo, _own, _hat;
        private readonly List<(VisualElement Tile, Portraits.Sitter Sitter)> _tiles = new List<(VisualElement, Portraits.Sitter)>();
        private readonly List<string> _past = new List<string>();
        private readonly string _began;
        private Look _look;
        private Tab _tab;
        private bool _quiet;
        private bool _bare = true, _changed = true;
        private string _what = "";
        private float _settle, _dt;

        public Look Look => _look;
        public Tab Open => _tab;

        /// <param name="keep">Called when he's done, if anything has changed: the look to keep, or null for his own.</param>
        public LookEditor(Subject who, Action<string?> keep, Action? done)
        {
            (_who, _keep, _look, _quiet) = (who, keep, who.Now.Copy(), done == null);
            _began = _look.Write();
            AddToClassList("looks");
            var left = this.Box("looks-man");
            _view = left.Box("looks-view");
            _view.pickingMode = PickingMode.Position;
            _view.style.backgroundImage = Background.FromRenderTexture(_picture);
            _view.RegisterCallback<PointerDownEvent>(e => _view.CapturePointer(e.pointerId));
            _view.RegisterCallback<PointerUpEvent>(e => _view.ReleasePointer(e.pointerId));
            _view.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_view.HasPointerCapture(e.pointerId)) _bust.Turn -= e.deltaPosition.x * 0.5f;
            });
            _view.RegisterCallback<WheelEvent>(e => Closer(e.delta.y < 0 ? 1.12f : 1 / 1.12f));
            var name = left.Box("looks-name");
            name.Text(who.First, "looks-first");
            name.Text(who.Last, "looks-last");
            name.Text(who.Line, "looks-line");
            var right = this.Box("looks-side");
            _tabs = right.Box("looks-tabs");
            for (var i = 0; i < TabNames.Length; i++)
            {
                var t = (Tab)i;
                var b = _tabs.Press(TabNames[i], () => Show(t), "looks-tab");
                b.focusable = false;
            }
            _side = right.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "looks-list");
            var foot = right.Box("looks-foot");
            foot.Press("Randomize", Randomize, "button");
            _undo = foot.Press("Undo", Undo, "button");
            _own = foot.Press("His own look", Reset, "button");
            _hat = foot.Press("", () => Hat(!_bare), "button");
            if (done != null) foot.Press("Done", done, "button main");
            _bust.Dress(who.Design, who.Team, who.Goalie, who.Last, who.Number);
            (_bust.Turn, _bust.Near) = (18, 1);
            Hat(true);
            Show(Tab.Hair);
        }

        // ------------------------------------------------------------------ changing him

        /// <summary>Change something. The same <paramref name="what"/> twice running is one step to undo; "" is always a step of its own.</summary>
        private void Set(string what, Action<Look> change)
        {
            var was = _look.Write();
            change(_look);
            if (_look.Write() == was) return;
            if (what == "" || what != _what) _past.Add(was);
            _what = what;
            After(what == "");
        }

        private void After(bool redraw)
        {
            (_changed, _settle) = (true, redraw ? 0 : 0.35f);
            _undo.SetEnabled(_past.Count > 0);
            _own.SetEnabled(_look.Write() != _who.Own.Write());
            if (redraw) Draw();
        }

        public void Randomize() => Set("", l =>
        {
            var r = Look.Of(Guid.NewGuid().ToString(), UnityEngine.Random.Range(19, 39));
            Take(l, r);
        });

        public void Reset() => Set("", l => Take(l, _who.Own));

        private static void Take(Look to, Look from)
        {
            (to.Skin, to.Hair, to.HairColour, to.Beard, to.BeardColour, to.Eyes, to.Grey) = (from.Skin, from.Hair, from.HairColour, from.Beard, from.BeardColour, from.Eyes, from.Grey);
            to.Face = (double[])from.Face.Clone();
        }

        public void Undo()
        {
            if (_past.Count == 0) return;
            _look = Look.Read(_past[^1])!;
            _past.RemoveAt(_past.Count - 1);
            _what = "";
            After(true);
        }

        public void Hat(bool off)
        {
            _bare = off;
            _hat.text = _who.Goalie ? (off ? "Mask on" : "Mask off") : off ? "Helmet on" : "Helmet off";
            _changed = true;
        }

        private void Closer(float by) => _bust.Near = Mathf.Clamp(_bust.Near * by, 0.75f, 2.2f);

        /// <summary>Keep what was changed, if anything was.</summary>
        public void Keep()
        {
            var now = _look.Write();
            if (now != _began) _keep(now == _who.Own.Write() ? null : now);
        }

        // ------------------------------------------------------------------ the choices

        public void Show(Tab tab)
        {
            _tab = tab;
            _what = "";
            _bust.Near = tab == Tab.Hair ? 1.15f : tab == Tab.Beard ? 1.35f : 1.55f;
            for (var i = 0; i < _tabs.childCount; i++) _tabs[i].EnableInClassList("on", i == (int)tab);
            _side.contentContainer.Clear();
            _side.scrollOffset = Vector2.zero;
            Draw();
            Land();
        }

        /// <summary>With a gamepad there's always something to press: start on what he has now.</summary>
        private void Land() => schedule.Execute(() =>
        {
            // (Beside a list of players he stays on the list until he asks for the choices.)
            if (_quiet) _quiet = false;
            else if (Device.Pad && panel != null) (_side.Q<Button>(className: "on") ?? _side.Q<Button>())?.Focus();
        });

        private void Draw()
        {
            var p = _side.contentContainer;
            var at = panel?.focusController?.focusedElement is VisualElement f && p.Contains(f) ? f.name : null;
            var scroll = _side.scrollOffset;
            p.Clear();
            _tiles.Clear();
            _small.Drop();
            switch (_tab)
            {
                case Tab.Hair:
                    Tiles(p, Look.Hairs, l => l.Hair, (l, i) => l.Hair = i, 1.75f);
                    Swatches(p, "Colour", Look.HairColours, l => l.HairColour, (l, i) =>
                    {
                        if (l.BeardColour == l.HairColour) l.BeardColour = i;
                        l.HairColour = i;
                    });
                    Grey(p);
                    break;
                case Tab.Beard:
                    Tiles(p, Look.Beards, l => l.Beard, (l, i) => l.Beard = i, 1.95f);
                    Swatches(p, "Colour", Look.HairColours, l => l.BeardColour, (l, i) => l.BeardColour = i);
                    Grey(p);
                    break;
                case Tab.Skin:
                    Swatches(p, "Skin", Look.Skins, l => l.Skin, (l, i) => l.Skin = i, "large");
                    Swatches(p, "Eyes", Look.EyeColours, l => l.Eyes, (l, i) => l.Eyes = i, "large");
                    break;
                default:
                    foreach (var (shape, name) in Dials)
                    {
                        var k = Array.IndexOf(Look.Shapes, shape);
                        p.Add(new Dial(name, -100, 100, Math.Round(_look.Face[k] * 100), 5, v => Set(shape, l => l.Face[k] = v / 100), v => v == 0 ? "0" : v.ToString("+0;−0")));
                    }
                    break;
            }
            _side.scrollOffset = scroll;
            if (at != null) p.Query<Button>().ToList().Find(b => b.name == at)?.Focus();
        }

        private void Grey(VisualElement p) => p.Add(new Dial("Grey", 0, 100, Math.Round(_look.Grey * 100), 5, v => Set("Grey", l => l.Grey = v / 100), v => $"{v:0}%"));

        private void Tiles(VisualElement p, (string Name, string Model)[] list, Func<Look, int> get, Action<Look, int> set, float near)
        {
            var grid = p.Box("looks-grid");
            for (var i = 0; i < list.Length; i++)
            {
                var k = i;
                var b = grid.Press("", () => Set("", l => set(l, k)), "looks-tile");
                b.name = list[i].Name;
                b.EnableInClassList("on", get(_look) == i);
                var him = _look.Copy();
                set(him, i);
                _tiles.Add((b.Box("looks-picture"), new Portraits.Sitter { Design = _who.Design, Team = _who.Team, Name = _who.Last, Number = _who.Number, Goalie = _who.Goalie, Look = him, Near = near, Turn = 30 }));
                b.Text(list[i].Name, "looks-tile-name");
            }
            Hang();
        }

        private void Swatches(VisualElement p, string title, (string Name, string Hex)[] list, Func<Look, int> get, Action<Look, int> set, string classes = "")
        {
            var head = p.Box("looks-head");
            head.Text(title, "looks-title");
            head.Text(list[get(_look)].Name, "looks-now");
            var row = p.Box("looks-swatches " + classes);
            for (var i = 0; i < list.Length; i++)
            {
                var k = i;
                var b = row.Press("", () => Set("", l => set(l, k)), "looks-swatch");
                (b.name, b.tooltip) = ($"{title} {list[i].Name}", list[i].Name);
                b.style.backgroundColor = Shapes.Parse(list[i].Hex, Color.gray);
                b.EnableInClassList("on", get(_look) == i);
            }
        }

        /// <summary>Put up the small pictures that are ready, and ask for the rest.</summary>
        private void Hang()
        {
            foreach (var (tile, sitter) in _tiles)
                if (_small.Of(sitter) is { } picture && tile.style.backgroundImage.value.renderTexture != picture)
                    tile.style.backgroundImage = Background.FromRenderTexture(picture);
        }

        // ------------------------------------------------------------------ keeping up

        public void Tick(float dt)
        {
            if (_changed)
            {
                _bust.Face(_look, _bare);
                _changed = false;
            }
            // Fifty times a second is enough for a man standing still.
            if ((_dt += dt) >= 0.018f)
            {
                _bust.Take(_picture, _dt);
                _dt = 0;
            }
            if (_settle > 0 && (_settle -= dt) <= 0 && _tab is Tab.Hair or Tab.Beard && _settle <= 0 && _tiles.Count > 0 && _what != "") Draw(); // (grey, once it's let go)
            if (_small.Step()) Hang();
        }

        /// <summary>A gamepad's shortcuts, once a frame: the right stick turns him and comes closer.</summary>
        public void Keys(Gamepad pad, float dt, bool shoulders = true)
        {
            var stick = pad.rightStick.ReadValue();
            if (Mathf.Abs(stick.x) > 0.2f) _bust.Turn -= stick.x * 190 * dt;
            if (Mathf.Abs(stick.y) > 0.3f) Closer(1 + stick.y * 1.4f * dt);
            var by = shoulders && pad.rightShoulder.wasPressedThisFrame || pad.rightTrigger.wasPressedThisFrame ? 1 : shoulders && pad.leftShoulder.wasPressedThisFrame || pad.leftTrigger.wasPressedThisFrame ? -1 : 0;
            if (by != 0) Show((Tab)(((int)_tab + by + TabNames.Length) % TabNames.Length));
            else if (pad.buttonNorth.wasPressedThisFrame) Randomize();
            else if (pad.buttonWest.wasPressedThisFrame) Undo();
            else if (pad.rightStickButton.wasPressedThisFrame) Hat(!_bare);
        }

        /// <summary>What a gamepad's buttons do here.</summary>
        public void Hints(VisualElement at)
        {
            at.Hint(PadKeys.A, "Choose");
            at.Hint(PadKeys.LB | PadKeys.RB, "Part");
            at.Text(Device.Sony ? "R" : "RS", "cap");
            at.Text(_who.Goalie ? "Turn him, press for his mask" : "Turn him, press for his helmet", "hint-words");
            at.Hint(PadKeys.Y, "Randomize");
            at.Hint(PadKeys.X, "Undo");
            at.Hint(PadKeys.B, "Done");
        }

        public void Dispose()
        {
            _bust.Dispose();
            _small.Dispose();
            Gm.Room.Drop(_picture);
        }
    }

    /// <summary>The looks chosen for the exhibition teams' players on this computer, a line each in a file beside the teams' designs.</summary>
    public static class Looks
    {
        private static Dictionary<string, string>? _all;
        private static string? _from;

        private static string? File_ => Designs.Folder == null ? null : System.IO.Path.Combine(Designs.Folder, "looks.txt");

        private static Dictionary<string, string> All()
        {
            if (_all != null && _from == File_) return _all;
            (_all, _from) = (new Dictionary<string, string>(), File_);
            if (_from == null || !System.IO.File.Exists(_from)) return _all;
            try
            {
                foreach (var line in System.IO.File.ReadAllLines(_from))
                {
                    var at = line.LastIndexOf(' ');
                    if (at > 0 && Look.Read(line.Substring(at + 1)) != null) _all[line.Substring(0, at)] = line.Substring(at + 1);
                }
            }
            catch (System.IO.IOException e)
            {
                Debug.LogWarning($"Can't read {_from}: {e.Message}");
            }
            return _all;
        }

        private static string Key(TeamSetup t, PlayerSetup p) => $"{t.Abbr} {p.Id}";

        /// <summary>Give a team's players the looks chosen for them here.</summary>
        public static void Wear(TeamSetup t)
        {
            foreach (var p in t.Players)
                if (All().TryGetValue(Key(t, p), out var look)) p.Look = look;
        }

        public static void Save(TeamSetup t, PlayerSetup p, string? look)
        {
            var all = All();
            if (look == null) all.Remove(Key(t, p));
            else all[Key(t, p)] = look;
            p.Look = look;
            if (File_ is not { } to) return;
            System.IO.Directory.CreateDirectory(Designs.Folder!);
            System.IO.File.WriteAllLines(to, all.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key} {a.Value}"));
            Site.Save();
        }
    }
}
