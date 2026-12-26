#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// Something that can be done about a row, as a button in the row itself, as on the website: one press, without choosing the row
    /// first. The first of a row's is what X does on a gamepad; the rest are to its right on the d-pad.
    /// </summary>
    public sealed class RowAct
    {
        public readonly string Words;
        public readonly Action Act;
        /// <summary>The usual thing to do here: it stands out.</summary>
        public bool Main;
        /// <summary>It takes something away.</summary>
        public bool Harsh;
        /// <summary>It's on already: a star that's lit, a block he's on.</summary>
        public bool On;
        /// <summary>Why it can't be done now: the button is there, greyed, and says so.</summary>
        public string? Why;
        public string Help = "";

        public RowAct(string words, Action act) => (Words, Act) = (words, act);
    }

    /// <summary>Those buttons, and going to them with a gamepad or the arrows.</summary>
    public static class Rows
    {
        /// <summary>A column of them, the last in the table: it never drops out.</summary>
        public static Column<T> Acts<T>(int width, Func<T, IEnumerable<RowAct>> acts, string title = "") => new Column<T> { Title = title, Width = width, Draw = (cell, x) => cell.Acts(acts(x)) };

        /// <summary>The buttons, in a row of anything: a cell of a table, a line of a list.</summary>
        public static void Acts(this VisualElement cell, IEnumerable<RowAct> acts)
        {
            cell.AddToClassList("row-acts");
            foreach (var a in acts)
            {
                var b = cell.Press(a.Words, a.Act, "row-act" + (a.Main ? " main" : "") + (a.Harsh ? " harsh" : "") + (a.On ? " on" : ""));
                b.tooltip = a.Why ?? a.Help;
                b.SetEnabled(a.Why == null);
                b.userData = a;
                // (The row is a button itself: a press on one of these isn't one on it.)
                b.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                b.RegisterCallback<ClickEvent>(e => e.StopPropagation());
                b.RegisterCallback<NavigationSubmitEvent>(e => e.StopPropagation());
            }
        }

        private static VisualElement? Row(VisualElement at) => at.ClassListContains("data-row") ? at : at.GetFirstAncestorOfType<VisualElement>() is { } up ? Row(up) : null;
        private static List<Button> In(VisualElement row) => row.Query<Button>(className: "row-act").Where(b => b.enabledSelf).ToList();

        /// <summary>
        /// What to look for once the page has been drawn again. The buttons in every row say the same, so one of those goes by whose row
        /// it is and which row that was.
        /// </summary>
        internal static string Name(VisualElement on) =>
            Row(on) is { } row && row != on && row.name != "" ? $"{row.name}\n{on.name}\n{row.parent.IndexOf(row)}" : on.name;

        /// <summary>The same button in the same row. When the row has gone, the one now in its place, but never its buttons: a second press would be about somebody else.</summary>
        internal static VisualElement? Find(VisualElement page, string name)
        {
            var parts = name.Split('\n');
            if (parts.Length < 3) return page.Query<Button>().ToList().Find(b => b.name == name);
            var rows = page.Query(className: "data-row").ToList();
            if (rows.Find(r => r.name == parts[0]) is { } row) return row.Query<Button>().ToList().Find(b => b != row && b.name == parts[1]) ?? (row.focusable ? row : null);
            var i = int.Parse(parts[2]);
            return rows.Where(r => r.focusable && r.parent.IndexOf(r) <= i).LastOrDefault();
        }

        /// <summary>What X does on the row a gamepad is on, if there's anything.</summary>
        public static RowAct? Main(VisualElement? at)
        {
            if (at == null || Row(at) is not { } row) return null;
            return (at.ClassListContains("row-act") ? at : In(row).FirstOrDefault())?.userData as RowAct;
        }

        /// <summary>Where a step goes from a row, or from a button in one: into it and along it, and up and down to the same button of the next. Null leaves it to the page.</summary>
        public static VisualElement? Step(VisualElement from, Vector2 by)
        {
            if (Row(from) is not { } row) return null;
            var acts = In(row);
            var i = from is Button b ? acts.IndexOf(b) : -1;
            if (i < 0) return by.x > 0 && acts.Count > 0 ? acts[0] : null;
            if (by.x > 0) return acts[Math.Min(i + 1, acts.Count - 1)];
            if (by.x < 0) return i > 0 ? acts[i - 1] : row.focusable ? row : null;
            var rows = row.parent.Children().Where(r => r.ClassListContains("data-row")).ToList();
            var to = rows.IndexOf(row) + (by.y > 0 ? 1 : -1);
            if (to < 0 || to >= rows.Count) return null;
            var there = In(rows[to]);
            return there.Find(x => (x.userData as RowAct)?.Words == (from.userData as RowAct)?.Words) ?? (there.Count > 0 ? there[Math.Min(i, there.Count - 1)] : rows[to].focusable ? rows[to] : null);
        }
    }
}
