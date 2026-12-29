#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// Pages with a list on the left and a sheet about whoever is chosen on the right, where something is done about him: free
    /// agents, the draft. The list scrolls by itself, so the sheet stays. With a gamepad, whoever is stepped onto is chosen, A goes to his
    /// sheet and B back to the list; with a mouse, a press chooses him.
    /// </summary>
    public abstract class ManPage<TData> : LeaguePage<TData> where TData : class
    {
        /// <summary>Whose sheet is on the right: his id.</summary>
        protected string Him = "";
        private VisualElement? _side, _list;
        private Action<int>? _sort;
        /// <summary>Everybody in the list, in order, and whatever fills the sheet.</summary>
        private readonly List<(Func<IEnumerable<string>> Ids, Action<string> Lead)> _all = new List<(Func<IEnumerable<string>>, Action<string>)>();

        public override bool Sorts => _sort != null;
        public override void Sort(int by) => _sort?.Invoke(by);
        protected VisualElement SideSheet => _side!;

        /// <summary>A gamepad is on the sheet, not in the list.</summary>
        protected bool Aside => Device.Pad && _side != null && _side.focusController?.focusedElement is VisualElement e && _side.Contains(e);
        public override string? Within => Aside ? "Back to the list" : null;
        public override void Out() => Frame.Root.Query<Button>(className: "data-row").ToList().Find(b => b.name == Him && _list!.Contains(b))?.Focus();

        /// <summary>The list's sheet and the one beside it, as tall as there's room for.</summary>
        protected (VisualElement List, VisualElement Side) Sheets(VisualElement into, string side = "")
        {
            (_sort, _side) = (null, null);
            _all.Clear();
            var page = into.Box("two-sheets man-sheets");
            var list = page.Box("roster");
            // (It scrolls too, for when there's more to say than room.)
            _side = page.Box("roster side-sheet pad man-side " + side).Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "man-list").contentContainer;
            // (A scroll view's contents are as tall as they like; these are to be as tall as what's seen of it.)
            void Fit()
            {
                if (into.GetFirstAncestorOfType<ScrollView>() is { } s && s.contentViewport.layout.height is > 100 and var h && Mathf.Abs(page.resolvedStyle.height - (h - 18)) > 1) page.style.height = h - 18;
            }
            page.RegisterCallback<AttachToPanelEvent>(_ => Fit());
            page.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            Fit();
            return (list, _side);
        }

        /// <summary>Where the tables go, under the bar.</summary>
        protected VisualElement Listing(VisualElement sheet) => _list = sheet.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "man-list").contentContainer;

        /// <summary>Skaters, and the goalies under them as one table with it.</summary>
        protected void Men<T>(VisualElement into, string kind, IReadOnlyList<T> rows, Func<T, PlayerInfo> of, Func<bool, List<Column<T>>> columns, string by, string? heading = null, Func<T, bool>? marked = null, int most = int.MaxValue)
        {
            var tables = new List<DataTable<T>>();
            foreach (var goalies in new[] { false, true })
            {
                var men = rows.Where(r => of(r).Goalie == goalies).ToList();
                if (men.Count == 0) continue;
                var cs = columns(goalies);
                cs[0].Heading = goalies ? "Goalies" : heading;
                var table = new DataTable<T>(kind, cs, men, r => of(r).Id, (r, _) => Pressed(of(r).Id), marked, by) { Chosen = () => Him, Stepped = r => Stepped(of(r).Id) };
                tables.Add(table);
                into.Add(table, into.childCount > 0 ? "after" : "");
                _all.Add((() => table.Shown.Select(r => of(r).Id), id =>
                {
                    table.Reach(id);
                    table.Lead();
                }));
            }
            if (tables.Count == 0) return;
            DataTable<T>.Joined(tables);
            _sort ??= tables[0].SortNext;
        }

        /// <summary>A table of anything else that can be chosen: scouts, say.</summary>
        protected void Rows<T>(VisualElement into, DataTable<T> table, Func<T, string> id)
        {
            (table.Chosen, table.Stepped) = (() => Him, r => Stepped(id(r)));
            into.Add(table, into.childCount > 0 ? "after" : "");
            _all.Add((() => table.Shown.Select(id), at =>
            {
                table.Reach(at);
                table.Lead();
            }));
            _sort ??= table.SortNext;
        }

        /// <summary>The sheet is about whoever is chosen, so it's filled again for somebody else.</summary>
        protected virtual bool About => true;

        protected IReadOnlyList<string> Everybody => _all.SelectMany(a => a.Ids()).Distinct().ToList();

        /// <summary>Whoever was chosen, if he's still there, or the first of them; and his sheet.</summary>
        protected void Keep()
        {
            var all = Everybody;
            if (!all.Contains(Him)) Choose(all.FirstOrDefault() ?? "", false);
            else Mark();
            if (_all.Count > 0) (_all.Find(a => a.Ids().Contains(Him)) is { Lead: { } lead } ? lead : _all[0].Lead)(Him);
            Beside();
        }

        private void Stepped(string id)
        {
            if (Device.Pad) Choose(id);
        }

        protected void Choose(string id, bool draw = true)
        {
            if (id == Him) return;
            Him = id;
            Chosen();
            Mark();
            if (draw && About) Beside();
        }

        /// <summary>Somebody else is chosen.</summary>
        protected virtual void Chosen() { }

        private void Mark() => _list?.Query(className: "data-row").ForEach(r => r.EnableInClassList("chosen", r.name == Him));

        protected virtual void Pressed(string id)
        {
            Choose(id);
            if (Device.Pad) (_side!.Q<Button>(className: "first") ?? _side!.Q<Button>())?.Focus();
        }

        /// <summary>Fill the sheet again.</summary>
        protected void Beside()
        {
            if (_side == null) return;
            var at = _side.focusController?.focusedElement is Button b && _side.Contains(b) ? b.name : null;
            _side.Clear();
            Sheet(_side);
            if (at != null) (_side.Query<Button>().ToList().Find(x => x.name == at) ?? _side.Q<Button>())?.Focus();
        }

        /// <summary>What the sheet says about <see cref="Him"/> ("" if there's nobody), and what can be done.</summary>
        protected abstract void Sheet(VisualElement side);
    }

    /// <summary>The parts of those sheets.</summary>
    internal static class ManSheet
    {
        /// <summary>Who he is: his name, what he's rated, how good he could get.</summary>
        public static void Who(this VisualElement side, PlayerInfo p, string? more = null)
        {
            side.Text(p.Name, "who-name").style.fontSize = Mathf.Clamp(620f / p.Name.Length, 26, 40);
            side.Text($"{Words.About(p)}{(p.Team == null ? "" : $", {p.Team.City}")}", "who-text");
            var now = side.Box("who-now");
            if (p.Scouted)
            {
                now.Overall(p);
                now.Text(p.Projection == "" ? "could reach" : Words.First(p.Projection), "who-text");
                now.Pot(p.Grade, "beside");
            }
            else now.Text("Your scouts haven't watched him yet", "who-text");
            if (p.Traits.Count > 0) side.Text(string.Join(", ", p.Traits.Select(t => $"{t.Label} ({t.TierName.ToLowerInvariant()})")), "who-text soft");
            if (p.Injury != null) side.Text($"{p.Injury}. {Words.Out(p)}.", "who-hurt");
            if (more != null) side.Text(more, "who-text");
        }

        /// <summary>What he's after, what each length of deal would take, and how he feels about the team.</summary>
        public static void Wants(this VisualElement side, DealTerms t, double most = 8)
        {
            side.Text("What he wants", "section spaced");
            side.Said("First of all", string.Join(". ", t.Priorities));
            if (t.Term != "") side.Said("Length", t.Term);
            var prices = t.Estimates.Where(e => e.Years <= most).ToList();
            for (var from = 0; from < prices.Count; from += 4)
            {
                var (years, pay) = (side.Box("price-row head"), side.Box("price-row"));
                years.Text(from == 0 ? "Years" : "", "price-what");
                pay.Text(from == 0 ? "A year" : "", "price-what");
                for (var i = from; i < from + 4; i++)
                {
                    var on = i < prices.Count && Math.Abs(prices[i].Years - t.AskYears) < 0.5 ? " strong" : "";
                    years.Text(i < prices.Count ? Words.N(prices[i].Years) : "", "price-cell" + on);
                    pay.Text(i < prices.Count ? Words.Money(prices[i].Salary) : "", "price-cell" + on);
                }
            }
            Feels(side, t);
        }

        public static void Feels(this VisualElement side, DealTerms t)
        {
            var head = side.Box("feels");
            head.Text("How he feels about you", "section");
            head.Text(t.Interest, "said-how " + OfInterest(t.InterestScore));
            foreach (var (why, good) in t.Reasons)
            {
                var row = side.Box("who-now why");
                row.Add(new Heat.Arrow(good), "moved-by " + (good ? "up" : "down"));
                row.Text(why, "who-text");
            }
        }

        /// <summary>The same in a word, for a column.</summary>
        public static string Feeling(string interest) => interest switch { "Very interested" => "Eager", "Not interested" => "Not at all", _ => interest };

        public static string OfInterest(double score) => score >= 75 ? "hot-5" : score >= 60 ? "hot-4" : score >= 40 ? "hot-3" : score >= 25 ? "hot-2" : "hot-1";

        /// <summary>Last season's numbers, in the same width for skaters and for goalies.</summary>
        public static IEnumerable<Column<T>> Stats<T>(Func<T, PlayerInfo> of, bool goalies, int spare = 0)
        {
            Column<T> S(string title, string help, Func<PlayerInfo, double?> by, Func<double, string>? text = null, int width = 46, string style = "", bool least = false) => new Column<T>
            {
                Title = title, Help = help, Width = width, Spare = title is "GP" ? 0 : spare, By = x => by(of(x)) is double v ? least ? -v : v : Cells.None, Text = x => by(of(x)) is double v ? (text ?? Words.N)(v) : "–", Class = _ => style,
            };
            const string Last = ", in the last season he played";
            if (goalies)
                return new[]
                {
                    S("GP", "Games" + Last, p => p.GoalieStats?.Gp), S("W", "Wins" + Last, p => p.GoalieStats?.W), S("SV%", "Save percentage" + Last, p => p.GoalieStats?.SavePct, v => Words.Pct(v), style: "strong"),
                    S("GAA", "Goals against a game" + Last, p => p.GoalieStats?.Average, v => Words.Average(v), least: true), Cells.Gap<T>(46, spare),
                };
            return new[]
            {
                S("GP", "Games" + Last, p => p.Skater?.Gp), S("G", "Goals" + Last, p => p.Skater?.G), S("A", "Assists" + Last, p => p.Skater?.A), S("P", "Points" + Last, p => p.Skater?.P, style: "strong"),
                S("+/−", "Goals for less goals against at even strength" + Last, p => p.Skater?.Pm, Words.Signed),
            };
        }

        private static readonly string[] SkaterShort = { "Skate", "Shot", "Pass", "Hands", "Off", "Def", "Check", "Draws", "Disc", "Stam" }, GoalieShort = { "Reflex", "Place", "Reb", "Mental" };

        /// <summary>Every rating, in its colour.</summary>
        public static IEnumerable<Column<T>> Ratings<T>(Func<T, PlayerInfo> of, bool goalies, int width = 70)
        {
            var (names, longer) = goalies ? (GoalieShort, Words.GoalieLong) : (SkaterShort, Words.SkaterLong);
            for (var i = 0; i < Words.SkaterHeads.Length; i++)
            {
                var k = i;
                double At(T x) => of(x).Ratings.Length > k ? of(x).Ratings[k] : Cells.None;
                yield return i >= names.Length ? Cells.Gap<T>(width) : new Column<T>
                {
                    Title = names[i], Help = longer[i], Width = width, By = At, Text = x => of(x).Ratings.Length > k ? Words.N(At(x)) : "–", Class = x => of(x).Ratings.Length > k ? "strong " + Heat.Of(At(x)) : "soft",
                };
            }
        }

        public static List<Column<T>> Him<T>(Func<T, PlayerInfo> of, int name = 186) => new List<Column<T>> { Cells.Name<T>(of, name), Cells.Pos<T>(of), Cells.Age<T>(of), Cells.Overall<T>(of), Cells.Potential<T>(of) };

        public static Column<T> Style<T>(Func<T, PlayerInfo> of, int spare = 0) => Cells.Written<T>("Style", "The kind of player he is", x => Words.Style(of(x)), 114, spare);

        public static string Terms(DealInfo d) => $"{Words.Money(d.Salary)} for {Words.Some(d.Years, "year")}{(d.TwoWay ? ", two-way" : "")}";
    }

    /// <summary>What an offer is made against, and what's done with it.</summary>
    internal sealed class OfferTo
    {
        public DealTerms Terms = null!;
        public double Longest = 8;
        /// <summary>It can be a two-way deal; other teams may be in on him; it's answered there and then, so he only hears so many.</summary>
        public bool Kinds = true, Sealed, Counts = true;
        public string Make = "Make offer";
        /// <summary>Room under the cap, which it has to fit in. Null if that's not known here.</summary>
        public double? Room;
        /// <summary>The season that room is in.</summary>
        public double? Season;
        /// <summary>Why nothing can be offered now.</summary>
        public string? Blocked;
        /// <summary>What else it would mean, said again with every change.</summary>
        public Func<OfferForm, string>? Says;
        public Func<OfferForm, Task> Act = null!;
        public Action Close = null!;
    }

    /// <summary>An offer being put together under a man's row: how much, for how long, and which kind. It's kept while the page is drawn again.</summary>
    internal sealed class OfferForm
    {
        public double Salary, Years;
        public bool TwoWay;
        /// <summary>Whose it is, and what he said to the last one.</summary>
        private string _for = "";
        public string Answer = "";

        /// <summary>Start from what's offered already, or from what he asks.</summary>
        public void For(string id, DealTerms t, DealInfo? now)
        {
            if (_for == id) return;
            (_for, Answer) = (id, "");
            (Salary, Years, TwoWay) = now != null ? (now.Salary, now.Years, now.TwoWay) : (t.AskSalary, t.AskYears, false);
        }

        public void Forget() => _for = "";

        /// <summary>His agent's read of it, from what he says that length would take.</summary>
        private (string Words, string Level, float Along) Read(DealTerms t)
        {
            var at = t.Estimates.FindIndex(e => Math.Abs(e.Years - Years) < 0.5);
            var needed = at >= 0 ? t.Estimates[at].Salary : t.AskSalary;
            // (What he asks for himself is always enough.)
            var ratio = Math.Abs(Years - t.AskYears) < 0.5 && Salary >= t.AskSalary ? Math.Max(1, Salary / needed) : Salary / needed;
            var along = Mathf.Clamp((float)((ratio - 0.7) / 0.4) * 100, 3, 100);
            return ratio >= 1 ? ("Should get it done", "hot-5", along) : ratio >= 0.92 ? ("Close: expect a counter", "hot-3", along) : ratio >= 0.82 ? ("Far apart", "hot-2", along) : ("He'll call that insulting", "hot-1", along);
        }

        /// <summary>The form: the money, the years, what his agent makes of it and what each length would take, and beside it how he feels about the team.</summary>
        public void Under(VisualElement into, OfferTo o)
        {
            var t = o.Terms;
            var two = into.Box("under");
            var (left, right) = (two.Box("under-left"), two.Box("under-right"));
            var most = new[] { 2_000_000, Math.Round(t.AskSalary * 1.6 / 25_000) * 25_000 }.Concat(t.Estimates.Select(e => e.Salary)).Max();
            most = Math.Max(Math.Min(16_500_000, most), Math.Max(t.AskSalary, Salary));
            Action again = () => { };
            var pay = left.Add(new Dial("Salary", Season.Contracts.MinSalary, most, Salary, 25_000, v =>
            {
                Salary = v;
                again();
            }, Words.Money), "");
            var term = left.Add(new Dial("Years", 1, o.Longest, Years = Math.Min(Years, o.Longest), 1, v =>
            {
                Years = v;
                again();
            }), "");
            var read = left.Box("under-read");
            read.Text("Agent's read", "under-what");
            var fill = read.Box("bar").Box("bar-fill");
            var reads = read.Text("", "under-reads");

            var terms = left.Box("under-terms");
            var tiles = new List<(double Years, Button Tile)>();
            foreach (var (years, salary) in t.Estimates.Where(e => e.Years <= o.Longest))
            {
                var tile = terms.Press("", () =>
                {
                    pay.Say(Salary = salary);
                    term.Say(Years = years);
                    again();
                }, "under-term");
                (tile.name, tile.tooltip) = ($"term {Words.N(years)}", "Use his agent's estimate for this length");
                tile.Text(Words.Some(years, "year"), "strong");
                tile.Text(Words.Money(salary), "under-pay");
                tiles.Add((years, tile));
            }
            left.Text($"He asks for {Words.Money(t.AskSalary)} for {Words.Some(t.AskYears, "year")}. The rest are his agent's estimates, not promises{(o.Sealed ? ", and other teams may bid too" : "")}.", "under-note");
            if (o.Kinds)
            {
                var kind = left.Box("offer-form");
                var note = left.Text("", "under-note");
                void Kind() => note.text = TwoWay ? "He earns much less whenever he's on the farm. Established players don't like it, and want more or a one-way deal." : "He earns his full salary on the farm too. It's what most regulars expect.";
                kind.Pick("Kind", new[] { "One-way", "Two-way" }, TwoWay ? 1 : 0, i =>
                {
                    TwoWay = i == 1;
                    Kind();
                    again();
                });
                Kind();
            }
            var says = o.Says == null ? null : left.Text("", "who-text offer-says");
            if (Answer != "") left.Text(Answer, "ask-answer said-back");

            var foot = left.Box("under-foot");
            Button make = null!;
            make = foot.Press("", () =>
            {
                make.SetEnabled(false);
                var asked = o.Act(this);
                // (Refused by the league, for want of cap room say: he can still be made another.)
                make.schedule.Execute(() =>
                {
                    if (asked.IsFaulted) make.SetEnabled(true);
                }).Every(200).Until(() => asked.IsCompleted);
            }, "solid first");
            make.name = "make offer";
            foot.Press("Close", o.Close, "solid").name = "close offer";
            var why = foot.Text("", "under-why");
            again = () =>
            {
                var (words, level, along) = Read(t);
                (reads.text, fill.style.width) = (words, Length.Percent(along));
                foreach (var c in new[] { "hot-1", "hot-2", "hot-3", "hot-5" }) fill.EnableInClassList(c, c == level);
                foreach (var (years, tile) in tiles) tile.EnableInClassList("on", Math.Abs(years - Years) < 0.5);
                if (says != null) says.text = o.Says!(this);
                make.text = $"{o.Make}: {Words.Money(Salary)} for {Words.Some(Years, "year")}{(o.Kinds && TwoWay ? ", two-way" : "")}";
                var over = o.Room is double room && Salary > room;
                var no = o.Blocked ?? (over ? $"Over your {(o.Season is double s ? Words.Season(s) + " " : "")}cap room of {Words.Money(o.Room!.Value)}" : o.Counts && t.AttemptsLeft <= 0 ? "He isn't talking to you any more" : null);
                make.SetEnabled(no == null);
                why.text = no ?? (o.Counts ? $"{Words.Some(t.AttemptsLeft, "offer")} left" : "");
                why.EnableInClassList("warn", no != null);
            };
            again();

            right.Feels(t);
            right.Text(string.Join(". ", t.Priorities.Concat(new[] { t.Term }).Where(x => x != "")) + ".", "who-text soft spaced");
        }

        /// <summary>What came of it. True if that's the end of it, which is said at the bottom; else his answer is in the form, with the deal he'd take put in.</summary>
        public bool Answered(LeagueView frame, OfferAnswer a)
        {
            if (a.Accepted || a.Waiting || a.Over)
            {
                Forget();
                frame.Say(a.Message);
                return true;
            }
            Answer = a.Message;
            if (a.CounterSalary is double counter) (Salary, Years, TwoWay) = (counter, a.CounterYears ?? Years, TwoWay && a.CounterTwoWay);
            return false;
        }
    }
}
