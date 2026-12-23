#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>A column of a <see cref="DataTable{T}"/>.</summary>
    public sealed class Column<T>
    {
        public string Title = "";
        /// <summary>What it is, for whoever points at its heading.</summary>
        public string Help = "";
        public int Width = 70;
        /// <summary>Takes the room that's left.</summary>
        public bool Wide;
        /// <summary>Starts at the left, with room before it: for pictures and words.</summary>
        public bool Left;
        /// <summary>Left out first when there isn't room for everything: the highest goes first, 0 never does.</summary>
        public int Spare;
        public Func<T, string> Text = _ => "";
        /// <summary>Sorted by this, the most first. Null can't be sorted by.</summary>
        public Func<T, double>? By;
        /// <summary>Sorted by this instead, from A to Z.</summary>
        public Func<T, string>? ByName;
        public Func<T, string>? Class;
        /// <summary>For more than text: fill the cell.</summary>
        public Action<VisualElement, T>? Draw;
        internal bool Sorts => By != null || ByName != null;
    }

    /// <summary>
    /// The table every list of players, teams and games is shown in. Press a heading to sort by it, and again to turn it round;
    /// press a row to open it. Columns drop out when it's narrow, and a long list grows as it's scrolled.
    /// </summary>
    public sealed class DataTable<T> : VisualElement
    {
        private const int Batch = 50;
        /// <summary>How each kind of table was last sorted, to find it that way again.</summary>
        private static readonly Dictionary<string, (string Title, bool Turned)> Sorted = new Dictionary<string, (string, bool)>();

        private readonly string _kind;
        private readonly IReadOnlyList<Column<T>> _columns;
        private readonly Func<T, string> _id;
        private readonly Action<T, IReadOnlyList<T>>? _open;
        private readonly Func<T, bool>? _marked;
        private readonly VisualElement _head, _body;
        private IReadOnlyList<T> _rows, _shown;
        private List<Column<T>> _fits;
        private int _built;
        private bool _leads;
        private ScrollView? _list;

        /// <summary>The rows in the order they're in now.</summary>
        public IReadOnlyList<T> Shown => _shown;
        /// <summary>The headings there's room for.</summary>
        public IEnumerable<string> Headings => _fits.Select(c => c.Title);

        /// <param name="kind">Tables of a kind are sorted alike.</param>
        /// <param name="open">Given the row, and all of them in order (to go from one to the next).</param>
        public DataTable(string kind, IReadOnlyList<Column<T>> columns, IReadOnlyList<T> rows, Func<T, string> id, Action<T, IReadOnlyList<T>>? open = null, Func<T, bool>? marked = null)
        {
            (_kind, _columns, _rows, _shown, _id, _open, _marked) = (kind, columns, rows, rows, id, open, marked);
            _fits = columns.ToList();
            AddToClassList("data");
            pickingMode = PickingMode.Ignore;
            _head = this.Box("data-row data-head");
            _body = this.Box();
            Sort();
            RegisterCallback<GeometryChangedEvent>(e => Fit(e.newRect.width));
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                _list = GetFirstAncestorOfType<ScrollView>();
                if (_list != null) _list.verticalScroller.valueChanged += Scrolled;
            });
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (_list != null) _list.verticalScroller.valueChanged -= Scrolled;
            });
        }

        /// <summary>Leave out what there isn't room for.</summary>
        public void Fit(float width)
        {
            if (float.IsNaN(width) || width <= 0) return;
            var fits = _columns.ToList();
            while (fits.Sum(c => c.Width) > width && fits.Where(c => c.Spare > 0).OrderByDescending(c => c.Spare).FirstOrDefault() is { } spare) fits.Remove(spare);
            if (fits.SequenceEqual(_fits)) return;
            _fits = fits;
            Draw(Math.Max(_built, Batch));
        }

        /// <summary>A gamepad starts on this table's first row.</summary>
        public void Lead()
        {
            _leads = true;
            if (_body.childCount > 0) _body[0].AddToClassList("first");
        }

        public void SortBy(string title)
        {
            Sorted[_kind] = (title, Sorted.TryGetValue(_kind, out var s) && s.Title == title && !s.Turned);
            Sort();
        }

        private void Sort()
        {
            if (Sorted.TryGetValue(_kind, out var s) && _columns.FirstOrDefault(c => c.Title == s.Title) is { Sorts: true } by)
            {
                // (Ties stay in the order they came in.)
                if (by.ByName != null) _shown = (s.Turned ? _rows.OrderByDescending(by.ByName, StringComparer.CurrentCultureIgnoreCase) : _rows.OrderBy(by.ByName, StringComparer.CurrentCultureIgnoreCase)).ToList();
                else _shown = (s.Turned ? _rows.OrderBy(by.By!) : _rows.OrderByDescending(by.By!)).ToList();
            }
            else _shown = _rows;
            Draw(Batch);
        }

        private void Draw(int count)
        {
            Sorted.TryGetValue(_kind, out var s);
            var at = _head.focusController?.focusedElement is Button b && _head.Contains(b) ? b.name : null;
            _head.Clear();
            foreach (var c in _fits)
            {
                Button? sort = null;
                if (c.Sorts) sort = _head.Press(c.Title, () => SortBy(c.Title), "cell-head sorts" + (c.Title != s.Title ? "" : s.Turned ? " up" : " down"));
                VisualElement cell = sort ?? (VisualElement)_head.Text(c.Title, "cell-head");
                cell.name = $"sort {c.Title}";
                cell.tooltip = c.Help;
                Lay(cell, c);
                if (cell.name == at) cell.Focus();
            }
            _body.Clear();
            _built = 0;
            More(count);
            if (_leads) Lead();
        }

        private static void Lay(VisualElement cell, Column<T> c)
        {
            if (c.Wide) cell.AddToClassList("wide");
            if (c.Left) cell.AddToClassList(cell.ClassListContains("cell-head") ? "from" : "gap");
            if (c.Wide) cell.style.minWidth = c.Width;
            else cell.style.width = c.Width;
        }

        private void Scrolled(float _)
        {
            if (_built < _shown.Count && _list != null && worldBound.yMax < _list.worldBound.yMax + 600) More(Batch);
        }

        private void More(int count)
        {
            for (var end = Math.Min(_shown.Count, _built + count); _built < end; _built++)
            {
                var x = _shown[_built];
                var row = _open == null ? _body.Box("data-row") : _body.Press("", () => _open(x, _shown), "data-row opens");
                row.name = _id(x);
                if (_marked?.Invoke(x) == true) row.AddToClassList("marked");
                foreach (var c in _fits)
                {
                    VisualElement cell = c.Draw != null ? row.Box("cell-box") : row.Text(c.Text(x), "cell-text " + c.Class?.Invoke(x));
                    Lay(cell, c);
                    c.Draw?.Invoke(cell, x);
                }
            }
        }
    }
}
