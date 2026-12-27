#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// Pages where men are signed and traded: tables as wide as the page, with what can be done about somebody in his row, and an offer to
    /// him right under it. Which row that's under is kept while the page is drawn again.
    /// </summary>
    public abstract class MovesPage<TData> : LeaguePage<TData> where TData : class
    {
        /// <summary>What the buttons in rows are called: many have the same name, so a page drawn again goes back to the row instead.</summary>
        private static readonly HashSet<string> Names = new HashSet<string>();

        /// <summary>Whose offer is open, by his id.</summary>
        protected string Open = "";
        private protected readonly OfferForm Offer = new OfferForm();
        /// <summary>The filters have been changed: seen to once whatever they were changed in is closed.</summary>
        private bool _filtered;
        private string _on = "";
        private Action<int>? _sort;
        private readonly List<(VisualElement Table, Func<IEnumerable<string>> Ids, Func<string> Opened, Action<string> Reach, Func<string, string> Toggle, Action Lead)> _tables = new List<(VisualElement, Func<IEnumerable<string>>, Func<string>, Action<string>, Func<string, string>, Action)>();
        private readonly List<(Task Task, Action Then)> _asked = new List<(Task, Action)>();

        public override bool Sorts => _sort != null;
        public override void Sort(int by) => _sort?.Invoke(by);
        public override string? Within => Open != "" ? "Close the offer" : null;
        public override void Out() => Under(Open);

        private protected static RowAct Act(string words, Action act, string help = "", bool main = false, bool harsh = false, bool on = false, string? why = null)
        {
            Names.Add(words);
            return new RowAct(words, act) { Help = help, Main = main, Harsh = harsh, On = on, Why = why };
        }

        /// <summary>The page is about to be drawn.</summary>
        protected void Fresh()
        {
            _tables.Clear();
            _sort = null;
            if (At != null && Names.Contains(At) && _on != "") At = _on;
        }

        /// <summary>It has been: open again what was open.</summary>
        protected void Settle()
        {
            if (_tables.Count > 0) _tables[0].Lead();
            if (Open == "") return;
            var t = _tables.Find(x => x.Ids().Contains(Open));
            if (t.Table == null) Open = "";
            else
            {
                t.Reach(Open);
                Open = t.Toggle(Open);
            }
        }

        /// <summary>Open the offer under his row, or close it.</summary>
        protected void Under(string id)
        {
            var was = Open;
            foreach (var t in _tables)
                if (t.Opened() is var o && o != "") t.Toggle(o);
            Open = "";
            Offer.Forget();
            var at = _tables.Find(x => x.Ids().Contains(id));
            if (at.Table == null) return;
            if (was != id) Open = at.Toggle(id);
            if (!Device.Pad) return;
            var to = Open == "" ? id : "make offer";
            at.Table.schedule.Execute(() =>
            {
                var b = at.Table.Query<Button>().ToList().Find(x => x.name == to);
                (b is { enabledSelf: true } ? b : at.Table.Query<Button>().ToList().Find(x => x.name == "Salary"))?.Focus();
            });
        }

        /// <summary>Everybody on the page, in order, to go through from his own page.</summary>
        protected IReadOnlyList<string> Everybody => _tables.SelectMany(t => t.Ids()).Distinct().ToList();

        /// <summary>A table on this page: what's stepped onto, sorted and opened in it is kept track of.</summary>
        protected DataTable<T> Listed<T>(VisualElement into, DataTable<T> table, Func<T, string> id)
        {
            table.Stepped = x => _on = id(x);
            _tables.Add((table, () => table.Shown.Select(id), () => table.Opened, table.Reach, table.Toggle, table.Lead));
            _sort ??= table.SortNext;
            into.Add(table);
            return table;
        }

        /// <summary>Skaters, and the goalies under them as one table with it. A row opens his page.</summary>
        protected void Men<T>(VisualElement into, string kind, IReadOnlyList<T> rows, Func<T, PlayerInfo> of, Func<bool, List<Column<T>>> columns, string? heading = null, Func<T, bool>? marked = null, Action<T, VisualElement>? below = null)
        {
            var tables = new List<DataTable<T>>();
            foreach (var goalies in new[] { false, true })
            {
                var men = rows.Where(r => of(r).Goalie == goalies).ToList();
                if (men.Count == 0) continue;
                var cs = columns(goalies);
                cs[0].Heading = goalies ? "Goalies" : heading;
                var table = new DataTable<T>(kind, cs, men, r => of(r).Id, (r, _) => Frame.OpenPlayer(of(r).Id, Everybody), marked, "OVR") { Below = below };
                if (tables.Count > 0 || into.childCount > 1) table.AddToClassList("after");
                tables.Add(Listed(into, table, r => of(r).Id));
            }
            if (tables.Count > 1) DataTable<T>.Joined(tables);
        }

        /// <summary>A row that isn't in a table: an offer.</summary>
        protected Button Lined(VisualElement into, string id, Action open, string classes)
        {
            var row = into.Press("", open, "data-row opens " + classes);
            row.name = id;
            row.RegisterCallback<FocusInEvent>(_ => _on = id);
            return row;
        }

        /// <summary>Numbers and what they are, in a line over a table.</summary>
        private protected static void Line(VisualElement into, params (string Strong, string Soft, bool Warn)[] facts)
        {
            var line = into.Box("moves-line");
            foreach (var (strong, soft, warn) in facts)
            {
                if (strong != "") line.Text(strong, "strong" + (warn ? " warn" : ""));
                line.Text(soft, "moves-soft");
            }
        }

        /// <summary>Ask the league something without having the page drawn again for it.</summary>
        protected void Ask(Task task, Action then) => _asked.Add((task, then));

        protected void Filtered() => _filtered = true;
        /// <summary>Show who's left. A page that has the league look for them asks it again.</summary>
        protected virtual void Refilter() => Frame.Redraw();

        internal override void Tick(float dt)
        {
            if (_filtered)
            {
                _filtered = false;
                Refilter();
            }
            foreach (var x in _asked.Where(x => x.Task.IsCompleted).ToList())
            {
                _asked.Remove(x);
                if (x.Task.IsFaulted) Frame.Do(x.Task); // (which says why)
                else x.Then();
            }
        }
    }
}
