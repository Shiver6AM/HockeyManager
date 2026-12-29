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
    /// What the draft and the fantasy draft have in common: where it stands along the top, the views under it, and a table across the
    /// page with what can be done in each row. After something is done in a row, a gamepad is still on that button.
    /// </summary>
    public abstract class DraftRoom<T> : LeaguePage<T> where T : class
    {
        private Action<int>? _sort;
        public override bool Turns => true;
        public override bool Sorts => _sort != null;
        public override void Sort(int by) => _sort?.Invoke(by);

        /// <summary>The page is drawn from the start: nothing on it sorts yet.</summary>
        protected void Begin() => _sort = null;

        /// <summary>From the top again: it shows somebody else now.</summary>
        protected void Afresh()
        {
            (At, Scroll) = (null, Vector2.zero);
            Frame.Reframe();
        }

        /// <summary>A table, drawn at least as far as the row the page was left on.</summary>
        protected DataTable<TRow> Put<TRow>(VisualElement into, DataTable<TRow> table, bool after = false)
        {
            into.Add(table, after ? "after" : "");
            if (At != null) table.Reach(RowOf(At));
            if (_sort == null)
            {
                table.Lead();
                _sort = table.SortNext;
            }
            return table;
        }

        /// <summary>The buttons of each row, each with a name of its own, so it's found again when the page has been drawn again.</summary>
        protected static Column<TRow> Acts<TRow>(int width, Func<TRow, string> id, Func<TRow, IEnumerable<RowAct>> acts) => new Column<TRow>
        {
            Width = width,
            Draw = (cell, x) =>
            {
                cell.Acts(acts(x));
                var i = 0;
                foreach (var b in cell.Children()) b.name = $"{id(x)} act {i++}";
            },
        };

        private static string RowOf(string name) => name.IndexOf(" act ", StringComparison.Ordinal) is > 0 and var at ? name.Substring(0, at) : name;

        // ------------------------------------------------------------------ a list in the player's own order

        /// <summary>Up, down, to the top and off, for somebody on a list.</summary>
        protected static IEnumerable<RowAct> Moving(IReadOnlyList<string> list, string id, Action<IReadOnlyList<string>> set)
        {
            var at = list.ToList().IndexOf(id);
            Action To(int place) => () =>
            {
                var ids = list.Where(x => x != id).ToList();
                ids.Insert(place, id);
                set(ids);
            };
            yield return new RowAct("Up", To(Math.Max(0, at - 1))) { Why = at > 0 ? null : "He's first" };
            yield return new RowAct("Down", To(Math.Min(list.Count - 1, at + 1))) { Why = at < list.Count - 1 ? null : "He's last" };
            yield return new RowAct("Top", To(0)) { Help = "To the top of your list", Why = at > 0 ? null : "He's first" };
            yield return new RowAct("Remove", () => set(list.Where(x => x != id).ToList())) { Harsh = true };
        }

        /// <summary>On the list with one press, and off it with another.</summary>
        protected static RowAct Listing(IReadOnlyList<string> list, string id, Action<IReadOnlyList<string>> set) => list.Contains(id)
            ? new RowAct("Listed", () => set(list.Where(x => x != id).ToList())) { On = true, Help = $"{Words.Place(list.ToList().IndexOf(id) + 1)} on your list. Press to take him off." }
            : new RowAct("+ List", () => set(list.Append(id).ToList())) { Help = "Add him to your list" };

        // ------------------------------------------------------------------ who to show

        protected static readonly string[] Positions = { "All", "Forwards", "C", "Wing", "D", "G" };
        protected static bool Plays(PlayerInfo p, int pos) => pos switch { 0 => true, 1 => p.Pos is not ("D" or "G"), 2 => p.Pos == "C", 3 => p.Pos is "LW" or "RW", 4 => p.Pos == "D", _ => p.Pos == "G" };

        /// <summary>A line of choices over a table, each one press.</summary>
        protected static VisualElement Chips(VisualElement sheet) => sheet.Box("roster-bar draft-chips");

        protected static void Chip(VisualElement chips, string words, bool on, Action act, string help = "")
        {
            var b = chips.Press(words, act, "view" + (on ? " on" : ""));
            (b.name, b.tooltip) = ("show " + words, help);
        }

        protected void PositionChips(VisualElement chips, int now, Action<int> set)
        {
            for (var i = 0; i < Positions.Length; i++)
            {
                var k = i;
                Chip(chips, Positions[i], i == now, () =>
                {
                    set(k);
                    Afresh();
                });
            }
        }

        /// <summary>One of many, from a list that opens over the page.</summary>
        protected void OneOf(string title, IReadOnlyList<(string Words, string Id)> options, string now, Action<string> set)
        {
            var panel = Frame.OpenAsk(title);
            var list = panel.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "").contentContainer;
            foreach (var (words, id) in options)
                list.Press(words, () =>
                {
                    Frame.Shut();
                    set(id);
                }, "pop-item" + (id == now ? " first" : ""));
            panel.Box("ask-foot").Press("Cancel", () => Frame.Shut(), "solid");
            Frame.LandOn("");
        }

        // ------------------------------------------------------------------ where it stands

        private static string _heard = "";

        /// <summary>Whose pick it is, along the top of the page. What can be done about it is added at the right.</summary>
        internal static VisualElement OnTheClock(VisualElement strip, PickRow now, string more)
        {
            var row = strip.Box("draft-clock" + (now.Mine ? " mine" : ""));
            // (Your turn has come round: it's heard, and the bar lights up as it does.)
            if (now.Mine && _heard != now.Key)
            {
                Ui.Heard?.Invoke(HockeyGM.Match.Sound.Sfx.Chime, 1.8f);
                row.AddToClassList("called");
                row.schedule.Execute(() => row.RemoveFromClassList("called")).ExecuteLater(120);
            }
            _heard = now.Mine ? now.Key : "";
            row.Logo(now.Team, "crest-pick");
            var words = row.Box("draft-who");
            words.Text(now.Mine ? "You're on the clock" : $"{now.Team.City} {now.Team.Name}", "draft-team");
            words.Text($"Round {Words.N(now.Round)}, pick {Words.N(now.Overall)}{more}{(now.From == null ? "" : $", from {now.From.City}")}", "who-text");
            return row;
        }
    }
}
