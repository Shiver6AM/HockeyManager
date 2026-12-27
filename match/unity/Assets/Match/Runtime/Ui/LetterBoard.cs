#nullable enable
using System;
using System.Linq;
using HockeyGM.Match.View;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>Letters to press for whoever has a gamepad and something to write. What's pressed goes into the field as it goes.</summary>
    public sealed class LetterBoard : VisualElement
    {
        private static readonly string[] Rows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL-", "ZXCVBNM.'&" };
        /// <summary>The marks that take the place of the numbers and the last few, for an address.</summary>
        private static readonly string[] Marks = { "!@#$%^*()_", "+=[]{}\\|;&", "/?,<>~`\"-:", "ZXCVBNM.'&" };

        private static LetterBoard? _open;
        /// <summary>The one on screen, if there is one.</summary>
        public static LetterBoard? Open => _open?.parent != null ? _open : null;

        private readonly TextField _field;
        private readonly Action? _done;
        private readonly Label _now;
        private readonly VisualElement _keys;
        private VisualElement? _last;
        private int _case; // 0 capitals for one letter, 1 small, 2 capitals, 3 marks

        private LetterBoard(TextField field, string title, Action? done)
        {
            (_field, _done) = (field, done);
            AddToClassList("letter-board");
            this.Text(title, "letters-title");
            _now = this.Text("", "letters-now");
            _keys = this.Box("letters-keys");
            _case = field.value.Length == 0 || field.value.EndsWith(" ") ? 0 : 1;
            Lay();
            var foot = this.Box("letters-foot");
            foot.Press("Shift", () => Turn(_case is 0 ? 2 : _case is 2 ? 1 : 0), "letter wide");
            foot.Press("Marks", () => Turn(_case == 3 ? 1 : 3), "letter wide");
            foot.Press("Space", () => Put(" "), "letter widest");
            foot.Press("Delete", Back, "letter wide");
            foot.Press("OK", () => Close(true), "letter wide main");
            var hints = this.Box("letters-hints");
            hints.Hint(PadKeys.X, "Delete");
            hints.Hint(PadKeys.Y, "Space");
            hints.Hint(PadKeys.LB, "Capitals");
            hints.Hint(PadKeys.B, "Done");
            RegisterCallback<FocusInEvent>(e => _last = e.target as VisualElement);
            Say();
        }

        /// <summary>Write in this field with a board of letters over the screen it's on.</summary>
        /// <param name="done">When he's finished with it.</param>
        public static LetterBoard Over(VisualElement screen, TextField field, string title, Action? done = null, string at = "")
        {
            _open?.RemoveFromHierarchy();
            var b = _open = new LetterBoard(field, title, done);
            if (at != "") b.AddToClassList(at);
            screen.Add(b);
            b.Land();
            return b;
        }

        /// <summary>Beside a field, for a gamepad only: a button that opens the letters.</summary>
        public static void Beside(TextField field, string title)
        {
            var row = field.parent;
            var b = row.Press("Write", () =>
            {
                var screen = (VisualElement)field;
                while (screen.parent != null && !screen.ClassListContains("screen")) screen = screen.parent;
                var from = row.Q<Button>($"write {title}");
                Over(screen, field, title, () => from?.Focus());
            }, "small-button type-button");
            b.name = $"write {title}";
            b.PlaceInFront(field);
        }

        /// <summary>Back to the key he was on.</summary>
        public void Land()
        {
            if (_last?.panel != null && Contains(_last)) _last.Focus();
            else (_keys.Query<Button>().ToList().FirstOrDefault(k => k.name == "key G") ?? _keys.Q<Button>())?.Focus();
        }

        private void Lay()
        {
            var at = _last is Button b && _keys.Contains(b) ? _keys.Query<Button>().ToList().IndexOf(b) : -1;
            _keys.Clear();
            foreach (var row in _case == 3 ? Marks : Rows)
            {
                var line = _keys.Box("letters-row");
                foreach (var c in row)
                {
                    var k = _case == 1 ? char.ToLowerInvariant(c) : c;
                    line.Press(k.ToString(), () => Put(k.ToString()), "letter").name = "key " + char.ToUpperInvariant(k);
                }
            }
            if (at >= 0 && at < _keys.Query<Button>().ToList().Count) _keys.Query<Button>().ToList()[at].Focus();
        }

        private void Turn(int to)
        {
            if (to == _case) return;
            _case = to;
            Lay();
        }

        private void Put(string s)
        {
            if (_field.maxLength > 0 && _field.value.Length + s.Length > _field.maxLength) return;
            _field.value += s;
            Say();
            if (s == " " && _case == 1) Turn(0);
            else if (s != " " && _case == 0) Turn(1);
        }

        private void Back()
        {
            if (_field.value.Length > 0) _field.value = _field.value.Substring(0, _field.value.Length - 1);
            Say();
        }

        private void Say() => _now.text = _field.value + "|";

        public void Close(bool ok)
        {
            RemoveFromHierarchy();
            if (_open == this) _open = null;
            _done?.Invoke();
        }

        /// <summary>Its shortcuts, once a frame.</summary>
        public void Keys(Gamepad pad)
        {
            if (pad.buttonWest.wasPressedThisFrame) Back();
            else if (pad.buttonNorth.wasPressedThisFrame) Put(" ");
            else if (pad.leftShoulder.wasPressedThisFrame) Turn(_case is 0 or 2 ? 1 : 2);
        }
    }
}
