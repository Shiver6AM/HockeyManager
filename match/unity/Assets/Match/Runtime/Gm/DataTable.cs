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
        /// <summary>What each column that shows takes, when an even share would cut something short (<see cref="Share"/>). Null while it wouldn't.</summary>
        private float[]? _shares;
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
            RegisterCallback<GeometryChangedEvent>(e =>
            {
                Fit(e.newRect.width);
                Share();
            });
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
            (_fits, _shares) = (fits, null);
            // (A gamepad may be on one of its rows already.)
            var at = panel?.focusController?.focusedElement is VisualElement on && _body.Contains(on) ? Rows.Name(on) : null;
            Draw(Math.Max(_built, Batch));
            if (at != null) Rows.Find(_body, at)?.Focus();
        }

        private bool AsWide(DataTable<T> other) => other._fits.Count == _fits.Count && other._fits.Select(c => c.Width).SequenceEqual(_fits.Select(c => c.Width));

        /// <summary>
        /// The columns share the row out by their widths, as long as everything in them fits. When it doesn't, each gets what's in it
        /// first, out of what the others have to spare, so a word is only cut short when there's no room for it anywhere.
        /// </summary>
        private void Share()
        {
            var room = _head.contentRect.width;
            if (panel == null || float.IsNaN(room) || room <= 0) return;
            // Tables that stand as one keep their columns under each other.
            var all = _joined.Where(t => t != this && t.panel != null && t._head.contentRect.width == room && AsWide(t)).Append(this).ToList();
            var needs = _fits.Select((_, i) => all.Max(t => t.Need(i))).ToArray();
            var even = _fits.Select(c => c.Width * room / _fits.Sum(o => o.Width)).ToArray();
            float[]? shares = null;
            if (needs.Where((n, i) => n > even[i] + 0.5f).Any())
            {
                var least = needs.Sum() <= room ? needs.ToArray() : needs.Select((n, i) => Math.Min(n, _fits[i].Width)).ToArray();
                // What's left goes to the ones that want the most over what they have: their share of the row, or all that's in them.
                var want = _fits.Select((c, i) => Math.Max(0, (needs.Sum() <= room ? Math.Max(even[i], needs[i]) : needs[i]) - least[i])).ToArray();
                var (left, wanted) = (Math.Max(0, room - least.Sum()), Math.Max(0.01f, want.Sum()));
                shares = least.Select((l, i) => l + left * want[i] / wanted).ToArray();
            }
            foreach (var t in all) t.Take(shares);
        }

        private void Take(float[]? shares)
        {
            if (shares == null ? _shares == null : _shares != null && _shares.Zip(shares, (a, b) => Math.Abs(a - b) < 0.5f).All(x => x)) return;
            _shares = shares;
            foreach (var row in _body.Children().Where(r => r.ClassListContains("data-row")).Append(_head))
                for (var i = 0; i < _fits.Count && i < row.childCount; i++) Lay(row[i], i);
        }

        /// <summary>The widest thing in a column, its heading too.</summary>
        private float Need(int column)
        {
            var most = 0f;
            foreach (var row in _body.Children().Where(r => r.ClassListContains("data-row")).Append(_head))
                if (column < row.childCount) most = Math.Max(most, Need(row[column]));
            return most + 2;
        }

        private static float Need(VisualElement e)
        {
            var s = e.resolvedStyle;
            if (s.display == DisplayStyle.None || s.position == Position.Absolute) return 0;
            var round = s.paddingLeft + s.paddingRight + s.borderLeftWidth + s.borderRightWidth;
            if (e is TextElement { text: { Length: > 0 } words } t)
                return Math.Max(round + t.MeasureTextSize(words, 0, MeasureMode.Undefined, 0, MeasureMode.Undefined).x, s.flexShrink == 0 ? s.width : 0);
            // (A crest or a mark. A bar takes what it's given.)
            if (e.childCount == 0) return e.parent?.ClassListContains("data-row") == true ? 0 : Math.Min(s.width, 40);
            var inside = e.Children().Select(c => Need(c) is > 0 and var n ? n + c.resolvedStyle.marginLeft + c.resolvedStyle.marginRight : 0).ToList();
            return round + (s.flexDirection == FlexDirection.Row ? inside.Sum() : inside.Max());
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
            for (var i = 0; i < _fits.Count; i++)
            {
                var c = _fits[i];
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
                Lay(cell, i);
                if (cell.name == at) cell.Focus();
            }
            _body.Clear();
            _built = 0;
            More(count);
            if (_leads) Lead();
        }

        private void Lay(VisualElement cell, int i)
        {
            var c = _fits[i];
            if (c.Left) cell.AddToClassList("left");
            if (c.Tags) cell.AddToClassList("tags");
            var wide = _shares?[i] ?? c.Width;
            (cell.style.flexBasis, cell.style.flexGrow) = (wide, wide);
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
                for (var i = 0; i < _fits.Count; i++)
                {
                    var c = _fits[i];
                    VisualElement cell = c.Draw != null ? row.Box("cell-box") : row.Text(c.Place ? $"{_built + 1}" : c.Text(x), "cell-text " + c.Class?.Invoke(x));
                    Lay(cell, i);
                    c.Draw?.Invoke(cell, x);
                }
                if (Opened != "" && Opened == row.name) Under(x, row);
            }
            // (Once they've been laid out. The first time, that's told by the table's size.)
            if (panel != null) schedule.Execute(Share);
        }
    }
}
