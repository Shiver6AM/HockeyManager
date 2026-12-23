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
    /// The team editor with a gamepad. The left stick or the directions go from control to control; a layer is picked up and
    /// then moved with one stick, turned and sized with the other; letters are chosen from a board of them.
    /// </summary>
    public sealed partial class Studio
    {
        private bool _keeping;
        /// <summary>The control that opened the colours, to go back to.</summary>
        private string _opener = "";

        private VisualElement? Library_ => _centre.Q("library");
        private bool Mixing => _mixer.childCount > 0;

        /// <summary>What the arrows go round: what's open on top, or all of it.</summary>
        public VisualElement Scope => Mixing ? _mixer : Library_ ?? _root;

        /// <summary>A layer is in his hands: the sticks belong to it.</summary>
        public bool Holding => _canvas is { Held: true };

        /// <summary>With a gamepad there's always something to press.</summary>
        public void Land()
        {
            var at = Mixing ? _mixer.Q<Button>() : Library_ is { } l ? l.Q<Button>(className: "tile") ?? l.Q<Button>() : null;
            if (at != null) at.Focus();
            else if (OnLogo && _bench!.Shown.Any()) _canvas?.Focus();
            else (_left.Q<Button>(className: "on") ?? _left.Q<Button>())?.Focus();
        }

        /// <summary>Draw part of it again with whoever has the gamepad left on the control he was on.</summary>
        private void Kept(Action draw)
        {
            if (!Device.Pad || _keeping || !(_root.focusController?.focusedElement is VisualElement on))
            {
                draw();
                return;
            }
            var boxes = new Func<VisualElement?>[] { () => _layers, () => _right.contentContainer, () => _left, () => _palette, () => _top, () => _centre };
            var box = Array.FindIndex(boxes, b => b()?.Contains(on) == true);
            var canvas = on is LayerCanvas;
            var at = box < 0 || !(on is Button) ? -1 : boxes[box]()!.Query<Button>().ToList().IndexOf((Button)on);
            _keeping = true;
            try
            {
                draw();
            }
            finally
            {
                _keeping = false;
            }
            if (canvas) _canvas?.Focus();
            else if (at >= 0 && boxes[box]()?.Query<Button>().ToList() is { Count: > 0 } now) now[Math.Min(at, now.Count - 1)].Focus();
        }

        /// <summary>One step back out of whatever is open. False if nothing was.</summary>
        public bool Escape()
        {
            if (Holding) _canvas!.Hold(false);
            else if (Mixing)
            {
                CloseMixer();
                DrawSide();
                Return();
            }
            else if (Library_ is { } open)
            {
                open.RemoveFromHierarchy();
                if (Device.Pad) Land();
            }
            else return false;
            return true;
        }

        private void Return()
        {
            if (!Device.Pad) return;
            var back = _root.Query<Button>().Where(b => b.name == _opener).First();
            if (back != null) back.Focus();
            else Land();
        }

        /// <summary>The gamepad's shortcuts, once a frame.</summary>
        public void Keys(Gamepad pad, float dt)
        {
            var (left, right) = (pad.leftStick.ReadValue(), pad.rightStick.ReadValue());
            bool Now(UnityEngine.InputSystem.Controls.ButtonControl b) => b.wasPressedThisFrame;
            var shoulder = Now(pad.rightShoulder) ? 1 : Now(pad.leftShoulder) ? -1 : 0;
            var trigger = Now(pad.rightTrigger) ? 1 : Now(pad.leftTrigger) ? -1 : 0;
            if (Holding)
            {
                _canvas!.Steer(left, right, dt);
                var d = new Vector2((Now(pad.dpad.right) ? 1 : 0) - (Now(pad.dpad.left) ? 1 : 0), (Now(pad.dpad.down) ? 1 : 0) - (Now(pad.dpad.up) ? 1 : 0));
                if (d != Vector2.zero) Layer("nudge", b => b.Nudge(d.x * 0.5, d.y * 0.5));
                if (shoulder != 0) Layer("", b => b.Raise(shoulder));
                if (trigger != 0) Another(trigger);
                if (Now(pad.buttonNorth) && !_bench!.Full) Layer("", b => b.Duplicate(OnLogo ? 4 : 2));
                if (Now(pad.buttonWest)) Restore(_history.Undo());
                return;
            }
            if (Mixing || Library_ != null) return;
            if (shoulder != 0)
            {
                Show((Tab)(((int)_tab + shoulder + TabNames.Length) % TabNames.Length));
                Land();
                return;
            }
            if (_looks != null)
            {
                _looks.Keys(pad, dt, false);
                return;
            }
            if (Now(pad.buttonWest)) Restore(_history.Undo());
            else if (Now(pad.rightStickButton)) Restore(_history.Redo());
            else if (trigger != 0 && OnLogo) Another(trigger);
            else if (trigger != 0)
            {
                Show((Part)(((int)_part + trigger + PartNames.Length) % PartNames.Length));
                Land();
            }
            else if (Now(pad.buttonNorth))
            {
                if (_root.focusController?.focusedElement is Button { userData: DesignLayer l })
                {
                    _bench!.Pick(l, true);
                    _canvas!.Refresh();
                    DrawSide();
                }
                else if (!OnLogo && _stage != null) _stage.Goalie = !_stage.Goalie;
            }
            if (OnLogo || _stage == null) return;
            if (Mathf.Abs(right.x) > 0.2f) _stage.Turn -= right.x * 190 * dt;
            if (Mathf.Abs(right.y) > 0.3f) _stage.Near = Mathf.Clamp(_stage.Near * (1 + right.y * 1.5f * dt), 0.9f, _stage.Closest);
        }

        private void Layer(string what, Action<LayerBench> act)
        {
            act(_bench!);
            LayersChanged(what);
            _canvas!.Refresh();
            DrawSide();
        }

        /// <summary>The next layer up or down is the one to work on.</summary>
        private void Another(int by)
        {
            var all = _bench!.Shown.ToList();
            if (all.Count == 0) return;
            var at = all.FindIndex(_bench.Has);
            _bench.Pick(all[at < 0 ? all.Count - 1 : (at + by + all.Count) % all.Count], false);
            _canvas!.Refresh();
            DrawSide();
            _canvas.Focus();
        }

        /// <summary>What the prompts at the bottom depend on.</summary>
        public string Mode => $"{(Holding ? "held" : Mixing ? "mixing" : Library_ != null ? "library" : _tab.ToString())} {_root.focusController?.focusedElement is LayerCanvas} {(_root.focusController?.focusedElement as Button)?.userData is DesignLayer}";

        public void Hints(VisualElement at)
        {
            void Stick(string which, string words)
            {
                at.Text(Device.Sony ? which : which + "S", "cap");
                at.Text(words, "hint-words");
            }
            if (Holding)
            {
                Stick("L", "Move");
                Stick("R", "Turn and size");
                at.Hint(PadKeys.LT | PadKeys.RT, "Another layer");
                at.Hint(PadKeys.LB | PadKeys.RB, "Down or up");
                at.Hint(PadKeys.Y, "Copy");
                at.Hint(PadKeys.X, "Undo");
                at.Hint(PadKeys.A, "Let go");
                return;
            }
            if (Mixing || Library_ != null)
            {
                at.Hint(PadKeys.A, "Choose");
                if (Mixing && _mixer.Q<Dial>() != null) at.Hint(PadKeys.Left | PadKeys.Right, "Change");
                at.Hint(PadKeys.B, "Close");
                return;
            }
            var on = _root.focusController?.focusedElement;
            at.Hint(PadKeys.A, on is LayerCanvas ? "Pick up the layer" : "Choose");
            if (on is Button { userData: DesignLayer _ }) at.Hint(PadKeys.Y, "Pick several");
            at.Hint(PadKeys.LB | PadKeys.RB, "Tab");
            if (_looks != null)
            {
                at.Hint(PadKeys.LT | PadKeys.RT, "Part");
                Stick("R", "Turn him");
                at.Hint(PadKeys.Y, "Randomize");
            }
            else
            {
                at.Hint(PadKeys.LT | PadKeys.RT, OnLogo ? "Layer" : "Piece");
                if (!OnLogo)
                {
                    Stick("R", "Turn him");
                    at.Hint(PadKeys.Y, "Skater or goalie");
                }
            }
            at.Hint(PadKeys.X, "Undo");
            at.Hint(PadKeys.B, "Done");
        }

        // ---------------------------------------------------------------- letters without a keyboard

        private const string Board = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-'&";

        /// <summary>A board of letters to press, for a layer's words.</summary>
        private void Letters(DesignLayer l, TextField shown)
        {
            var again = Mixing;
            CloseMixer();
            if (again) return;
            _opener = "letter board";
            _mixer.Show(true);
            _mixer.AddToClassList("schemes");
            _mixer.Text("LETTERS", "section first");
            var now = _mixer.Text(l.Text ?? "", "letters-now");
            var grid = _mixer.Box("letters");
            void Say(string text)
            {
                if (text.Length > KitCheck.Letters) return;
                Reword(l, () => l.Text = text);
                now.text = text;
                shown.SetValueWithoutNotify(text);
                Changed("letters");
            }
            var small = false;
            var keys = new List<Button>();
            foreach (var c in Board)
            {
                var k = c;
                var b = grid.Press(k.ToString(), () => Say((l.Text ?? "") + (small ? char.ToLowerInvariant(k) : k)), "letter");
                keys.Add(b);
            }
            var foot = _mixer.Box("add-row");
            foot.Press("Space", () => Say((l.Text ?? "") + " "), "small-button");
            foot.Press("Delete", () => Say((l.Text ?? "").Length > 0 ? l.Text!.Substring(0, l.Text.Length - 1) : ""), "small-button");
            foot.Press("Clear", () => Say(""), "small-button");
            foot.Press("Aa", () =>
            {
                small = !small;
                for (var i = 0; i < keys.Count; i++) keys[i].text = (small ? char.ToLowerInvariant(Board[i]) : Board[i]).ToString();
            }, "small-button");
            foot.Press("OK", () => Escape(), "small-button main");
            if (Device.Pad) grid.Q<Button>()?.Focus();
        }

        // ---------------------------------------------------------------- the men who wear it

        private LookEditor? _looks;
        private string _who = "";

        /// <summary>The team's players down the left, and the one picked to change on the right.</summary>
        private void DrawPlayers()
        {
            var team = Team;
            var numbers = KitCheck.Numbers(team);
            Section(_left, "Players");
            var list = _left.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "scroll").contentContainer;
            var men = team.Players.OrderBy(p => p.IsGoalie ? 2 : p.Pos == "D" ? 1 : 0).ThenByDescending(p => p.Overall).ToList();
            if (men.All(p => p.Id != _who)) _who = men[0].Id;
            foreach (var p in men)
            {
                var b = list.Press("", () =>
                {
                    KeepLooks();
                    _who = p.Id;
                    DrawWork();
                }, "part man");
                b.name = $"player {p.Id}";
                b.EnableInClassList("on", p.Id == _who);
                b.Text(numbers[p.Id].ToString(), "man-number");
                b.Text($"{p.FirstName} {p.LastName}", "man-name");
                b.Text(p.Pos, "man-place");
            }
            var him = men.First(p => p.Id == _who);
            var chosen = him.Look;
            him.Look = null;
            var own = Look.Of(him);
            him.Look = chosen;
            _looks = new LookEditor(new LookEditor.Subject
            {
                First = him.FirstName, Last = him.LastName, Line = $"{him.Pos}, {him.Age}", Number = numbers[him.Id].ToString(), Team = team.Name,
                Design = _design, Goalie = him.IsGoalie, Now = Look.Of(him), Own = own,
            }, look => Looks.Save(team, him, look), null);
            _centre.Add(_looks);
        }

        /// <summary>Keep what was changed on the player who's open, and put him away.</summary>
        private void KeepLooks()
        {
            _looks?.Keep();
            _looks?.Dispose();
            _looks = null;
        }
    }
}
