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
        /// <summary>Shown over it instead: "Forwards 14" over their names.</summary>
        public string? Heading;
        /// <summary>What it is, for whoever points at its heading.</summary>
        public string Help = "";
        /// <summary>The least it takes. What's left over is shared out in proportion.</summary>
        public int Width = 70;
        /// <summary>Starts at the left: for words.</summary>
        public bool Left;
        /// <summary>A tag, in the middle under its heading.</summary>
        public bool Tags;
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
        /// <summary>Where the row is in the table as it's sorted: 1, 2, 3...</summary>
        public bool Place;
        internal bool Sorts => By != null || ByName != null;
    }

    /// <summary>
    /// The table every list of players, teams and games is shown in. Press a heading to sort by it, and again to turn it round;
    /// press a row to open it. Columns drop out when it's narrow, and a long list grows as it's scrolled. Several can stand one
    /// under the other as one (<see cref="Joined"/>), if their columns are as wide.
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
        /// <summary>Told of the row a gamepad or the arrows have stepped onto.</summary>
        public Action<T>? Stepped;
        /// <summary>More classes for a row, as long as the rows are in the order they came in: a line under the last one in, say.</summary>
        private readonly Func<T, string>? _style;
        /// <summary>
        /// What opens under a row when it's asked for (<see cref="Toggle"/>): an offer to him, say, right where he is. Given the row and where to draw it.
        /// The page keeps which one is open in <see cref="Opened"/>, so it's still open when the page is drawn again.
        /// </summary>
        public Action<T, VisualElement>? Below;
        public string Opened = "";
        /// <summary>Whose sheet is beside the table: his row stays lit.</summary>
        public Func<string>? Chosen;
        private readonly VisualElement _head, _body;
        private IReadOnlyList<T> _rows, _shown;
        private List<Column<T>> _fits;
        private int _built;
        private bool _leads;
        private readonly float? _tall;
        private ScrollView? _list;
        private IReadOnlyList<DataTable<T>> _joined = Array.Empty<DataTable<T>>();

        /// <summary>The rows in the order they're in now.</summary>
        public IReadOnlyList<T> Shown => _shown;
        /// <summary>The headings there's room for.</summary>
        public IEnumerable<string> Headings => _fits.Select(c => c.Title);

        /// <summary>Make these one table: sorting one sorts them all.</summary>
        public static void Joined(IReadOnlyList<DataTable<T>> tables)
        {
            foreach (var t in tables) t._joined = tables;
        }

        /// <param name="kind">Tables of a kind are sorted alike.</param>
        /// <param name="by">The column they come sorted by, the most first.</param>
        /// <param name="tall">The height of a row, when it isn't the usual one.</param>
        /// <param name="open">Given the row, and all of them in order (to go from one to the next).</param>
        public DataTable(string kind, IReadOnlyList<Column<T>> columns, IReadOnlyList<T> rows, Func<T, string> id, Action<T, IReadOnlyList<T>>? open = null, Func<T, bool>? marked = null, string? by = null, float? tall = null, Func<T, string>? style = null)
        {
            (_tall, _style) = (tall, style);
            if (by != null && !Sorted.ContainsKey(kind)) Sorted[kind] = (by, false);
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

        /// <summary>A gamepad starts on this table: on whoever is chosen, or its first row.</summary>
        public void Lead()
        {
            _leads = true;
            if (_body.childCount == 0) return;
            var at = Chosen?.Invoke();
            (_body.Children().FirstOrDefault(r => r.name == at) ?? _body[0]).AddToClassList("first");
        }

        /// <summary>Open what's under this row, or close it. Only one is open at a time. Returns the one that's open now, or "".</summary>
        public string Toggle(string id)
        {
            _body.Q(className: "row-below")?.RemoveFromHierarchy();
            foreach (var r in _body.Children()) r.RemoveFromClassList("opened");
            Opened = Opened == id ? "" : id;
            var i = _shown.ToList().FindIndex(x => _id(x) == Opened);
            if (i < 0 || _body.Children().FirstOrDefault(r => r.name == Opened) is not { } row) return Opened = "";
            Under(_shown[i], row);
            return Opened;
        }

        private void Under(T x, VisualElement row)
        {
            if (Below == null) return;
            row.AddToClassList("opened");
            var under = new VisualElement();
            under.AddToClassList("row-below");
            _body.Insert(_body.IndexOf(row) + 1, under);
            Below(x, under);
        }

        public void SortBy(string title)
        {
            Sorted[_kind] = (title, Sorted.TryGetValue(_kind, out var s) && s.Title == title && !s.Turned);
            Sort();
            foreach (var t in _joined)
                if (t != this) t.Sort();
        }

        /// <summary>Sort by the next column that way, or with 0, the other way up.</summary>
        public void SortNext(int by)
        {
            var can = _fits.Where(c => c.Sorts).Select(c => c.Title).ToList();
            if (can.Count == 0) return;
            var at = Sorted.TryGetValue(_kind, out var s) ? can.IndexOf(s.Title) : -1;
            SortBy(can[at < 0 ? 0 : (at + by + can.Count) % can.Count]);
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
            if (_tall is float high) _head.style.height = high;
            foreach (var c in _fits)
            {
                Button? sort = null;
                var on = c.Sorts && c.Title == s.Title;
                var words = c.Heading ?? c.Title;
                if (c.Sorts)
                {
                    sort = _head.Press(words, () => SortBy(c.Title), "cell-head sorts" + (on ? " by" : ""));
                    sort.focusable = !Device.Pad; // (the right stick does it)
                }
                VisualElement cell = sort ?? (VisualElement)_head.Text(words, "cell-head");
                cell.EnableInClassList("named", c.Heading != null);
                cell.name = $"sort {c.Title}";
                cell.tooltip = c.Help;
                if (on) cell.Add(new Heat.Arrow(s.Turned), "cell-turned");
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
            if (c.Left) cell.AddToClassList("left");
            if (c.Tags) cell.AddToClassList("tags");
            (cell.style.flexBasis, cell.style.flexGrow) = (c.Width, c.Width);
        }

        /// <summary>Draw as far as this row, so it can be gone to.</summary>
        public void Reach(string id)
        {
            for (var i = _built; i < _shown.Count; i++)
                if (_id(_shown[i]) == id)
                {
                    More(i + Batch / 2 - _built);
                    return;
                }
        }

        private void Scrolled(float _)
        {
            if (_built < _shown.Count && _list != null && worldBound.yMax < _list.worldBound.yMax + 600) More(Batch);
        }

        private void More(int count)
        {
            var own = _style != null && _shown.SequenceEqual(_rows);
            for (var end = Math.Min(_shown.Count, _built + count); _built < end; _built++)
            {
                var x = _shown[_built];
                var row = _open == null ? _body.Box("data-row") : _body.Press("", () => _open(x, _shown), "data-row opens");
                row.name = _id(x);
                if (_marked?.Invoke(x) == true) row.AddToClassList("marked");
                if (own)
                    foreach (var style in _style!(x).Split(' '))
                        if (style != "") row.AddToClassList(style);
                if (Chosen?.Invoke() == row.name) row.AddToClassList("chosen");
                row.RegisterCallback<FocusInEvent>(_ => Stepped?.Invoke(x));
                if (_tall is float tall) row.style.height = tall;
                foreach (var c in _fits)
                {
                    VisualElement cell = c.Draw != null ? row.Box("cell-box") : row.Text(c.Place ? $"{_built + 1}" : c.Text(x), "cell-text " + c.Class?.Invoke(x));
                    Lay(cell, c);
                    c.Draw?.Invoke(cell, x);
                }
                if (Opened != "" && Opened == row.name) Under(x, row);
            }
        }
    }
}
