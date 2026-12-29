#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// Who to show, in a line over a table: each filter is a button that says what it's set to, lit if it's set to anything. Those that are
    /// on or off change at once; the others open what they can be set to.
    /// </summary>
    internal sealed class FilterBar : VisualElement
    {
        /// <summary>One number to filter by, in a list of them.</summary>
        internal sealed class Scale
        {
            public string Label = "";
            public Span Span = null!;
            public double Lo, Hi, Step = 1;
            public Func<double, string> Say = Words.N;
        }

        private readonly LeagueView _frame;
        private readonly Action _changed;
        private int _on;

        public FilterBar(LeagueView frame, Action changed)
        {
            (_frame, _changed) = (frame, changed);
            AddToClassList("filters");
        }

        private void Chip(string label, string value, bool set, Action act, string help = "", bool usual = false)
        {
            if (set != usual) _on++;
            var b = this.Press("", act, "filter" + (set ? " on" : ""));
            (b.name, b.tooltip) = ("filter " + label, help);
            b.Text(label, "filter-what");
            if (value != "") b.Text(value, "filter-how");
        }

        /// <summary>On or off, with one press.</summary>
        /// <param name="usual">What it is when nobody has touched it.</param>
        public void Toggle(string label, bool now, Action<bool> set, string help = "", bool usual = false) => Chip(label, "", now, () =>
        {
            set(!now);
            _changed();
        }, help, usual);

        /// <summary>One of a few. The first is "any".</summary>
        public void One<T>(string label, IReadOnlyList<(string Words, T To)> options, T now, Action<T> set, string help = "")
        {
            var at = Math.Max(0, options.ToList().FindIndex(o => Equals(o.To, now)));
            Chip(label, options[at].Words, at > 0, () =>
            {
                var list = _frame.OpenAsk(label).Box("needs");
                for (var i = 0; i < options.Count; i++)
                {
                    var to = options[i].To;
                    list.Press(options[i].Words, () =>
                    {
                        _frame.Shut();
                        set(to);
                        _changed();
                    }, "solid" + (i == at ? " first" : ""));
                }
                _frame.LandOn("");
            }, help);
        }

        /// <summary>Any number of them. None is all.</summary>
        public void Many(string label, IReadOnlyList<(string Id, string Words, string Group)> options, List<string> chosen, string none, string help = "")
        {
            string Name(string id) => options.FirstOrDefault(o => o.Id == id).Words ?? id;
            Chip(label, chosen.Count == 0 ? none : chosen.Count <= 2 ? string.Join(", ", chosen.Select(Name)) : $"{chosen.Count} chosen", chosen.Count > 0, () =>
            {
                var panel = _frame.OpenAsk(label);
                panel.AddToClassList("wide");
                var list = Scrolled(panel);
                foreach (var group in options.GroupBy(o => o.Group))
                {
                    if (group.Key != "") list.Text(group.Key, "section");
                    var box = list.Box("needs");
                    foreach (var (id, words, _) in group)
                    {
                        Button b = null!;
                        b = box.Press(words, () =>
                        {
                            if (!chosen.Remove(id)) chosen.Add(id);
                            b.EnableInClassList("first", chosen.Contains(id));
                            _changed();
                        }, "solid" + (chosen.Contains(id) ? " first" : ""));
                    }
                }
                Foot(panel, none, chosen.Clear);
            }, help);
        }

        /// <summary>At least so much, at most so much, or both.</summary>
        public void Range(string label, Span span, double lo, double hi, double step = 1, Func<double, string>? say = null, string help = "")
        {
            var scale = new Scale { Label = "", Span = span, Lo = lo, Hi = hi, Step = step, Say = say ?? Words.N };
            Chip(label, Said(scale), !span.Any, () =>
            {
                var panel = _frame.OpenAsk(label);
                panel.AddToClassList("wide");
                if (help != "") panel.Text(help, "ask-words");
                Row(panel, scale);
                Foot(panel, "Any", () => (span.Least, span.Most) = (null, null));
            }, help);
        }

        /// <summary>Several numbers behind one button.</summary>
        public void Ranges(string label, IReadOnlyList<Scale> scales, Action<VisualElement>? over = null)
        {
            var set = scales.Count(s => !s.Span.Any);
            Chip(label, set == 0 ? "Any" : $"{set} set", set > 0, () =>
            {
                var panel = _frame.OpenAsk(label);
                panel.AddToClassList("wide");
                over?.Invoke(panel);
                var list = Scrolled(panel);
                foreach (var s in scales) Row(list, s);
                Foot(panel, "Any", () =>
                {
                    foreach (var s in scales) (s.Span.Least, s.Span.Most) = (null, null);
                });
            });
        }

        /// <summary>Part of a name.</summary>
        public void Name(string now, Action<string> set) => Chip("Name", now == "" ? "Any" : now, now != "", () =>
        {
            var panel = _frame.OpenAsk("Name");
            var row = panel.Box("filter-name");
            var field = row.Add(new TextField { value = now, maxLength = 40 }, "league-field");
            field.RegisterValueChangedCallback(e =>
            {
                set(e.newValue.Trim());
                _changed();
            });
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter) _frame.Shut();
            }, TrickleDown.TrickleDown);
            LetterBoard.Beside(field, "Name");
            Foot(panel, "Any", () => set(""));
            if (!Device.Pad) field.schedule.Execute(field.Focus).StartingIn(30);
        });

        /// <summary>Last: all of them back to anybody.</summary>
        public void Clear(Action clear)
        {
            var b = this.Press(_on == 0 ? "Clear" : $"Clear ({_on})", () =>
            {
                clear();
                _changed();
            }, "filter clear");
            b.name = "clear filters";
            b.SetEnabled(_on > 0);
        }

        private static VisualElement Scrolled(VisualElement panel) => panel.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "filter-list").contentContainer;

        private void Foot(VisualElement panel, string any, Action clear)
        {
            var foot = panel.Box("ask-foot");
            foot.Press(any, () =>
            {
                _frame.Shut();
                clear();
                _changed();
            }, "solid").name = "any";
            foot.Press("Done", () => _frame.Shut(), "solid first").name = "done";
            _frame.LandOn(panel.Q<Dial>() != null ? "At least" : "done");
        }

        private static string Said(Scale s) => (s.Span.Least, s.Span.Most) switch
        {
            (null, null) => "Any", (double least, null) => $"{s.Say(least)} up", (null, double most) => $"to {s.Say(most)}", (double least, double most) => least == most ? s.Say(least) : $"{s.Say(least)} to {s.Say(most)}",
        };

        private void Row(VisualElement into, Scale s)
        {
            var row = into.Box("filter-span");
            if (s.Label != "") row.Text(s.Label, "filter-label");
            // (At the end of its track it isn't set.)
            row.Add(new Dial("At least", s.Lo, s.Hi, s.Span.Least ?? s.Lo, s.Step, v =>
            {
                s.Span.Least = v <= s.Lo + s.Step * 0.01 ? (double?)null : v;
                _changed();
            }, v => v <= s.Lo + s.Step * 0.01 ? "Any" : s.Say(v)));
            row.Add(new Dial("At most", s.Lo, s.Hi, s.Span.Most ?? s.Hi, s.Step, v =>
            {
                s.Span.Most = v >= s.Hi - s.Step * 0.01 ? (double?)null : v;
                _changed();
            }, v => v >= s.Hi - s.Step * 0.01 ? "Any" : s.Say(v)));
        }

        // ------------------------------------------------------------------ what several lists ask

        public static readonly (string Words, string To)[] Healths = { ("Any", ""), ("Healthy", "healthy"), ("Injured", "injured") };
        public static readonly (string Words, string To)[] Positions = { ("All", ""), ("Forwards", "F"), ("C", "C"), ("Wingers", "W"), ("LW", "LW"), ("RW", "RW"), ("D", "D"), ("G", "G") };

        public static bool At(string wanted, string pos) => wanted switch { "" => true, "F" => pos is "C" or "LW" or "RW", "W" => pos is "LW" or "RW", _ => pos == wanted };
        public static string Millions(double dollars) => Words.Money(dollars);
        public static string Grade(double at) => TargetAsk.Grades[Mathf.Clamp((int)Math.Round(at), 0, TargetAsk.Grades.Count - 1)];
    }

    /// <summary>The website's filter bar for a list of players under contract, and what it's set to.</summary>
    internal sealed class PlayerFilters
    {
        private string _pos = "", _type = "", _status = "", _health = "";
        private int _years;
        private Span _age = new Span(), _overall = new Span();
        private bool _block, _fits;

        private void Reset()
        {
            (_pos, _type, _status, _health, _years, _block, _fits) = ("", "", "", "", 0, false, false);
            (_age, _overall) = (new Span(), new Span());
        }

        public bool Has(AssetRow a)
        {
            if (_block && !a.OnBlock || _fits && !a.Fits) return false;
            if (a.Player is not { } p) return true;
            if (!FilterBar.At(_pos, p.Pos) || _type != "" && p.Archetype != _type || !_age.Has(p.Age) || !_overall.Has(p.Overall)) return false;
            var signed = p.Salary != null;
            if (_years switch { 0 => false, 5 => signed, 4 => !signed || p.YearsLeft < 4, _ => !signed || Math.Abs(p.YearsLeft - _years) > 0.5 }) return false;
            if (_status != "" && (!signed || (_status == "ELC" ? !p.EntryLevel : p.ExpiresAs != _status))) return false;
            return _health == "" || _health == "injured" == (p.Injury != null);
        }

        /// <param name="block">What only those on a trade block is called, if it can be asked for.</param>
        /// <param name="fits">The same for those who fill a need.</param>
        public FilterBar Draw(LeagueView frame, IEnumerable<AssetRow> all, Action changed, string? block, string? fits)
        {
            var bar = new FilterBar(frame, changed);
            bar.One("Position", FilterBar.Positions, _pos, v => _pos = v);
            bar.One("Type", new[] { ("All", "") }.Concat(all.Where(a => a.Player != null).Select(a => a.Player!.Archetype).Distinct().OrderBy(x => x, StringComparer.Ordinal).Select(x => (x, x))).ToList(), _type, v => _type = v);
            bar.Range("Age", _age, 17, 42);
            bar.One("Years left", new[] { ("Any", 0), ("1 (expiring)", 1), ("2", 2), ("3", 3), ("4 or more", 4), ("Unsigned", 5) }, _years, v => _years = v);
            bar.One("Status after", new[] { ("Any", ""), ("UFA", "UFA"), ("RFA", "RFA"), ("On an entry-level deal", "ELC") }, _status, v => _status = v);
            bar.Range("Overall", _overall, 40, 95);
            bar.One("Health", FilterBar.Healths, _health, v => _health = v);
            if (block != null) bar.Toggle(block, _block, v => _block = v);
            if (fits != null) bar.Toggle(fits, _fits, v => _fits = v);
            bar.Clear(Reset);
            return bar;
        }
    }
}
