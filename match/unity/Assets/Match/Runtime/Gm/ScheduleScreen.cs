#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>The season's games: your month, all of yours, everybody's day by day, and the play-offs.</summary>
    public sealed class ScheduleScreen : LeaguePage<SchedulePage>
    {
        public static readonly string[] Views = { "Month", "List", "Whole league", "Playoffs" };
        /// <summary>Days on a page of the whole league's games, and how many of them are before today on the first.</summary>
        private const int Page = 15, Before = 5;
        private static int _view;

        /// <summary>Which month it's turned to, counted from the first; which day the whole league's page starts on; and which day is beside the month.</summary>
        private int? _month;
        private double? _from, _day;
        /// <summary>The series whose games are listed.</summary>
        private string? _series;
        private VisualElement? _beside;

        public override string Title => "Schedule";
        public override string Tab => "Schedule";
        public override bool Turns => true;
        public override string Press => _view switch { 0 => "Open the day", 3 => "Its games", _ => "Box score or matchup" };
        public override bool Sorts => _view != 3;
        public override string SortWords => _view switch { 0 => "Month", 2 => "Days", _ => "Sort by" };
        private Action<int>? _sort;
        private string? Mine => Frame.Overview!.MyTeam?.Id;

        protected override Task<SchedulePage> Read(ILeague league) => league.Schedule();
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override void Sort(int by) => _sort?.Invoke(by);

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            Frame.Reframe();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                var ours = Data.Games.Where(g => g.Has(Mine)).ToList();
                if (_view == 3)
                {
                    if (Data.Playoffs is not { } b) yield break;
                    if (b.Champion != null) yield return ($"{b.Champion.City} {b.Champion.Name}", "won it all", false);
                    else if (b.Expected) yield return ("If it ended today", "this is who would meet", false);
                    else yield return (Words.N(b.Rounds[0].Count * 2 - b.Rounds.Sum(r => r.Count(s => s.Winner != null))), "teams left", false);
                    yield break;
                }
                if (_view == 2 || Mine == null)
                {
                    if (Data.Games.Count(g => g.Day == Data.Today && !g.Played) is var tonight && tonight > 0) yield return (Words.Some(tonight, "game"), "tonight", false);
                    yield return (Data.Games.Count(g => g.Played).ToString("#,0"), "played so far", false);
                    yield break;
                }
                var mine = Data.Table.Find(r => r.Team.Id == Mine)!;
                yield return (Words.Record(mine), $"{Words.Place(mine.DivisionRank)} in the {mine.Team.Division}", false);
                yield return (Words.Some(ours.Count(g => !g.Played), "game"), "left", false);
                yield return (Record(ours.Where(g => g.Series == null && g.Home.Id == Mine)), "at home", false);
                yield return (Record(ours.Where(g => g.Series == null && g.Away.Id == Mine)), "away", false);
            }
        }

        private string Record(IEnumerable<GameInfo> games)
        {
            var (w, l, o) = (0, 0, 0);
            foreach (var g in games.Where(g => g.Played))
                if (Won(g, Mine!)) w++;
                else if (g.Overtime || g.Shootout) o++;
                else l++;
            return $"{w}-{l}-{o}";
        }

        internal static bool Won(GameInfo g, string teamId) => g.Home.Id == teamId ? g.HomeScore > g.AwayScore : g.AwayScore > g.HomeScore;

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster");
            var bar = sheet.Views(Views, _view, Show);
            _sort = null;
            if (_view < 2 && Mine == null) sheet.Text("Take over a team to see its games here. Everybody's are on Whole league.", "dim");
            else if (_view == 0) Month(sheet, bar, page.Box("roster side-sheet pad"));
            else if (_view == 1) List(sheet);
            else if (_view == 2) Everybody(sheet, bar);
            else Playoffs(sheet, page);
        }

        private string Date(double day) => Words.Date(Data.Season, day);
        private RecordInfo Table(string teamId) => Data.Table.Find(r => r.Team.Id == teamId)!;

        // ------------------------------------------------------------------ a month

        private void Month(VisualElement sheet, VisualElement bar, VisualElement side)
        {
            var ours = Data.Games.Where(g => g.Has(Mine)).ToLookup(g => g.Day);
            var end = Math.Max(Data.LastDay, Data.Games.Count == 0 ? 0 : Data.Games[^1].Day);
            var opening = Calendar.DateOf(Data.Season, 0);
            DateTime First(int month) => new DateTime(opening.Year, opening.Month, 1).AddMonths(month);
            int MonthOf(double day) => Calendar.DateOf(Data.Season, day) is var d ? (d.Year - opening.Year) * 12 + d.Month - opening.Month : 0;
            var today = Math.Min(Data.Today, end);
            var now = _month ??= MonthOf(today);
            void Go(int by)
            {
                var to = Mathf.Clamp(now + by, 0, MonthOf(end));
                if (by == 0 || to == now) return;
                (_month, _day, At) = (to, null, null);
                Frame.Redraw();
            }
            _sort = Go;
            bar.Through(First(now).ToString("MMMM", System.Globalization.CultureInfo.InvariantCulture), Go);

            var names = sheet.Box("month-head");
            foreach (var d in new[] { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" }) names.Text(d, "month-name");
            var month = sheet.Box("month");
            var first = First(now);
            var offset = (int)first.DayOfWeek;
            var days = DateTime.DaysInMonth(first.Year, first.Month);
            var start = (first - opening).Days;
            // The day beside it: today, or the first game of a month that isn't this one.
            var chosen = _day ?? (MonthOf(today) == now ? today : Enumerable.Range(start, days).Select(d => (double)d).FirstOrDefault(d => ours[d].Any()));
            VisualElement? week = null;
            for (var i = 0; i < (offset + days + 6) / 7 * 7; i++)
            {
                if (i % 7 == 0) week = month.Box("week");
                var n = i - offset + 1;
                var day = (double)(start + n - 1);
                if (n < 1 || n > days)
                {
                    week!.Box("day");
                    continue;
                }
                var g = ours[day].FirstOrDefault();
                var any = day >= 0 && day <= end && Data.Games.Any(x => x.Day == day);
                var cell = any ? week!.Press("", () => Open(day), "day opens" + (day == chosen ? " first" : "")) : week!.Box("day");
                cell.name = $"day {Words.N(day)}";
                cell.EnableInClassList("home-game", g != null && g.Home.Id == Mine);
                cell.EnableInClassList("today", day == Data.Today);
                cell.Text($"{n}", "day-number");
                if (g != null)
                {
                    cell.Text(Words.Against(g, Mine!), "day-who");
                    if (g.Played) cell.Text(Words.Result(g, Mine!), Won(g, Mine!) ? "day-how up" : "day-how");
                    else cell.Text(Words.Record(Table(g.Home.Id == Mine ? g.Away.Id : g.Home.Id)), "day-how soft");
                }
                if (!any) continue;
                cell.RegisterCallback<FocusInEvent>(_ => Beside(side, day));
                cell.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    if (!Device.Pad) Beside(side, day);
                });
            }
            _beside = null;
            Beside(side, chosen);
        }

        /// <summary>A day was pressed: our game on it, or if there isn't one, everybody's.</summary>
        private void Open(double day)
        {
            if (Data.Games.Find(g => g.Day == day && g.Has(Mine)) is { } g) Frame.OpenGame(g.Id);
            else
            {
                _from = day - Before;
                Show(2);
            }
        }

        private void Beside(VisualElement side, double day)
        {
            if (_beside == side && _day == day) return;
            (_beside, _day) = (side, day);
            side.Clear();
            var o = Frame.Overview!;
            var games = Data.Games.Where(g => g.Day == day).ToList();
            side.Text(day == Data.Today && o.Phase != "offseason" ? "Tonight" : Date(day), "section");
            if (games.Find(g => g.Has(Mine)) is { } g)
            {
                var them = Table(g.Home.Id == Mine ? g.Away.Id : g.Home.Id);
                var row = side.Box("home-club");
                row.Logo(them.Team, "crest-side");
                var words = row.Box("home-club-words");
                words.Text(Words.Against(g, Mine!), "side-name");
                words.Text($"{Words.Record(them)}, {Words.Place(them.DivisionRank)} in the {them.Team.Division}{(them.Last10 == "" ? "" : $". Last ten: {them.Last10}")}", "who-text");
                if (g.Played)
                {
                    words.Text(Words.Result(g, Mine!), "side-result" + (Won(g, Mine!) ? " up" : ""));
                    if (Data.Notes.TryGetValue(g.Id, out var note))
                    {
                        if (note.Scorers.Count > 0) side.Text("Our goals: " + Scorers(note, 9), "who-text");
                        side.Text($"In goal: {note.Goalie}, {Words.Some(note.Saves, "save")}", "who-text");
                    }
                }
                Actions(side, g, day);
            }
            else side.Text("You're off.", "who-text");
            var others = games.Where(x => !x.Has(Mine)).ToList();
            if (others.Count > 0)
            {
                side.Text(games.Count > others.Count ? "Also that day" : "Around the league", "section spaced");
                foreach (var x in others.Take(8)) Line(side, x);
                if (others.Count > 8) side.Text($"and {others.Count - 8} more", "who-text");
            }
            var next = Data.Games.Where(x => x.Has(Mine) && x.Day > day && !x.Played).Take(others.Count > 5 ? 3 : 5).ToList();
            if (next.Count > 0)
            {
                side.Text("After that", "section spaced");
                foreach (var x in next) side.Said($"{Date(x.Day)}  {Words.Against(x, Mine!)}", Words.Record(Table(x.Home.Id == Mine ? x.Away.Id : x.Home.Id)));
            }
            if (Data.Dates.Count > 0)
            {
                side.Text("Dates to know", "section spaced");
                foreach (var (on, what) in Data.Dates.Take(4)) side.Said(what, Date(on));
            }
            side.Text("Shaded days are home games.", "dim");
        }

        /// <summary>What can be done about a game: go to it, watch it, or have the days go by until it.</summary>
        private void Actions(VisualElement side, GameInfo g, double day)
        {
            var does = side.Box("side-does");
            if (g.Played) does.Press("Box score", () => Frame.OpenGame(g.Id), "solid").name = "box score";
            else if (day == Data.Today)
            {
                does.Press("Go to the game", () => Frame.Tab("Home"), "solid first").name = "go to it";
                if (Data.Watchable.Contains(g.Id)) does.Press("Watch it", () => Frame.Go(new WatchScreen(g.Id)), "solid").name = "watch it";
            }
            else if (g.Series == null && Frame.Overview!.CanAdvance) does.Press("Sim to this day", () => Frame.Advance(AdvanceTarget.For((int)(day - Data.Today))), "solid").name = "sim to it";
        }

        private static string Scorers(GameNote note, int most)
        {
            var all = note.Scorers.Select(s => s.Goals > 1 ? $"{s.Name} {s.Goals}" : s.Name).ToList();
            return all.Count <= most ? string.Join(", ", all) : $"{string.Join(", ", all.Take(most - 1))}, {all.Count - most + 1} more";
        }

        /// <summary>"Omaha 3, Austin 5 (OT)", to press.</summary>
        private void Line(VisualElement into, GameInfo g)
        {
            var row = into.Press("", () => Frame.OpenGame(g.Id), "line opens game-line");
            row.name = $"game {Words.N(g.Id)}";
            row.Text(g.Played ? Score(g) : $"{g.Away.City} at {g.Home.City}", "line-name");
        }

        private static string Score(GameInfo g) => $"{g.Away.City} {Words.N(g.AwayScore)}, {g.Home.City} {Words.N(g.HomeScore)}{(g.Shootout ? " (SO)" : g.Overtime ? " (OT)" : "")}";

        // ------------------------------------------------------------------ all of ours

        private void List(VisualElement sheet)
        {
            var ours = Data.Games.Where(g => g.Has(Mine)).ToList();
            var next = ours.Find(g => !g.Played) ?? ours.LastOrDefault();
            GameNote? Note(GameInfo g) => Data.Notes.TryGetValue(g.Id, out var n) ? n : null;
            TeamInfo Them(GameInfo g) => g.Home.Id == Mine ? g.Away : g.Home;
            var table = sheet.Add(new DataTable<GameInfo>("our games", new List<Column<GameInfo>>
            {
                new Column<GameInfo> { Title = "Date", Width = 140, Left = true, By = g => -g.Day, Text = g => Date(g.Day) },
                new Column<GameInfo>
                {
                    Title = "Opponent", Width = 320, Left = true, ByName = g => Them(g).City,
                    Draw = (cell, g) =>
                    {
                        cell.Text(g.Home.Id == Mine ? "" : "at", "cell-at");
                        cell.Logo(Them(g), "crest-row");
                        cell.Text($"{Them(g).City} {Them(g).Name}", "cell-name");
                    },
                },
                new Column<GameInfo> { Title = "Their record", Width = 130, By = g => Table(Them(g).Id).Pts, Text = g => Words.Record(Table(Them(g).Id)) },
                new Column<GameInfo> { Title = "Result", Width = 200, Left = true, By = g => !g.Played ? Cells.None : (Won(g, Mine!) ? 100 : 0) + (g.Home.Id == Mine ? 1 : -1) * (g.HomeScore - g.AwayScore), Text = g => g.Played ? Words.Result(g, Mine!) : g.Day == Data.Today ? "Tonight" : "", Class = g => g.Played ? Won(g, Mine!) ? "strong up" : "strong" : "ends" },
                new Column<GameInfo> { Title = "Our goals", Width = 470, Left = true, Text = g => Note(g) is { } n ? Scorers(n, 5) : "" },
                new Column<GameInfo> { Title = "In goal", Width = 260, Left = true, ByName = g => Note(g)?.Goalie ?? "~", Text = g => Note(g) is { } n ? $"{n.Goalie}, {Words.Some(n.Saves, "save")}" : ReferenceEquals(g, next) && Data.Starter != null && !g.Played ? $"{Data.Starter}, most likely" : "", Class = g => g.Played ? "" : "soft" },
            }, ours, g => $"game {Words.N(g.Id)}", (g, _) => Frame.OpenGame(g.Id), g => g == next && !g.Played, tall: 34), "");
            _sort = table.SortNext;
            if (next == null || At != null) return;
            // It opens at the next game, a few down from the top.
            var id = $"game {Words.N(next.Id)}";
            table.Reach(id);
            At = id;
            var above = Mathf.Max(0, ours.IndexOf(next) - 8) * 34;
            Scroll = new Vector2(0, above);
        }

        // ------------------------------------------------------------------ everybody's

        private void Everybody(VisualElement sheet, VisualElement bar)
        {
            var end = Math.Max(Data.LastDay, Data.Games.Count == 0 ? 0 : Data.Games[^1].Day);
            var from = Math.Max(0, Math.Min(_from ??= Data.Today - Before, end - Page + 1));
            void Go(int by)
            {
                var to = Math.Max(0, Math.Min(from + by * Page, end - Page + 1));
                if (by == 0 || to == from) return;
                (_from, At, Scroll) = (to, null, Vector2.zero);
                Frame.Redraw();
            }
            _sort = Go;
            var (a, b) = (Calendar.DateOf(Data.Season, from), Calendar.DateOf(Data.Season, from + Page - 1));
            var c = System.Globalization.CultureInfo.InvariantCulture;
            bar.Through($"{a.ToString("MMM d", c)} to {(a.Month == b.Month ? b.Day.ToString(c) : b.ToString("MMM d", c))}", Go);
            var by = Data.Games.ToLookup(g => g.Day);
            var all = sheet.Box("days");
            for (var i = 0; i < Page; i += 5)
            {
                var row = all.Box("days-row");
                for (var k = 0; k < 5; k++)
                {
                    var day = from + i + k;
                    var box = row.Box("days-day" + (day == Data.Today ? " today" : ""));
                    box.Text(day == Data.Today ? $"{Date(day)}, today" : Date(day), "section");
                    foreach (var g in by[day])
                    {
                        var line = box.Press("", () => Frame.OpenGame(g.Id), "days-game" + (g.Has(Mine) ? " ours" : "") + (day == Data.Today && (g.Has(Mine) || !by[day].Any(x => x.Has(Mine)) && by[day].First() == g) ? " first" : ""));
                        line.name = $"game {Words.N(g.Id)}";
                        line.Text(g.Played ? Score(g) : $"{g.Away.City} at {g.Home.City}", "days-words");
                    }
                    if (!by[day].Any()) box.Text(day > Data.LastDay && Data.Playoffs is not { Expected: false } ? "" : "No games", "days-none");
                }
            }
        }

        // ------------------------------------------------------------------ the play-offs

        private void Playoffs(VisualElement sheet, VisualElement page)
        {
            if (Data.Playoffs is not { } b)
            {
                sheet.Text("Who would meet in the playoffs is shown here once the season is under way.", "dim");
                return;
            }
            var all = b.Rounds.SelectMany(r => r).ToList();
            var about = all.Find(s => s.Id == _series) ?? all.LastOrDefault(s => s.Has(Mine)) ?? (b.Expected ? all.OrderBy(s => s.Conference == Frame.Overview!.MyTeam?.Conference ? 0 : 1).FirstOrDefault() : all.LastOrDefault());
            _series = about?.Id;
            var names = new[] { "First round", "Second round", "Conference final" };
            var first = Frame.Overview!.MyTeam?.Conference;
            foreach (var conference in b.Rounds[0].GroupBy(s => s.Conference).OrderBy(c => c.Key == first ? 0 : 1).ThenBy(c => c.Key, StringComparer.Ordinal))
            {
                var half = sheet.Box("bracket");
                for (var round = 0; round < 3; round++)
                {
                    var col = half.Box("bracket-round");
                    col.Text(round == 0 ? $"{conference.Key}, {names[0].ToLowerInvariant()}" : names[round], "section");
                    var body = col.Box("bracket-body");
                    var series = b.Rounds.Count > round ? b.Rounds[round].Where(s => s.Conference == conference.Key).ToList() : new List<SeriesRow>();
                    for (var i = 0; i < 4 >> round; i++) Series(body, i < series.Count ? series[i] : null, about);
                }
            }
            var side = page.Box("roster side-sheet pad");
            side.Text("The Final", "section");
            if (b.Rounds.Count > 3) Series(side, b.Rounds[3][0], about);
            else side.Text("It starts when both conferences are done.", "who-text");
            if (b.Champion is { } won) side.Text($"{won.City} are the champions.", "side-result up");
            if (Mine != null && !b.Expected)
            {
                var last = all.LastOrDefault(s => s.Has(Mine));
                side.Text("Your spring", "section spaced");
                side.Text(last == null ? "You missed the playoffs." : last.Winner == null ? $"You're playing {(last.High.Id == Mine ? last.Low : last.High).City}." : last.Winner != Mine ? $"{(last.High.Id == Mine ? last.Low : last.High).City} put you out in {Words.N(last.HighWins + last.LowWins)} games."
                    : b.Champion?.Id == Mine ? "You won it all." : $"You beat {(last.High.Id == Mine ? last.Low : last.High).City}. The next round starts when the others are done.", "who-text");
            }
            if (about == null) return;
            side.Text($"{about.High.City} and {about.Low.City}", "section spaced");
            if (b.Expected)
            {
                foreach (var t in new[] { about.High, about.Low }) side.Said(t.City, $"{Words.Record(Table(t.Id))}, {Words.Some(Table(t.Id).Pts, "point")}");
                foreach (var g in Data.Games.Where(g => g.Has(about.High.Id) && g.Has(about.Low.Id))) Line(side, g);
                return;
            }
            side.Text(about.Winner != null ? $"{(about.Winner == about.High.Id ? about.High : about.Low).City} won it {Words.N(Math.Max(about.HighWins, about.LowWins))}-{Words.N(Math.Min(about.HighWins, about.LowWins))}." : about.HighWins == about.LowWins ? $"Tied {Words.N(about.HighWins)}-{Words.N(about.LowWins)}."
                : $"{(about.HighWins > about.LowWins ? about.High : about.Low).City} lead {Words.N(Math.Max(about.HighWins, about.LowWins))}-{Words.N(Math.Min(about.HighWins, about.LowWins))}.", "who-text");
            foreach (var g in about.Games) Line(side, g);
            if (Data.Games.Find(g => g.Series == about.Id && !g.Played) is { } on)
            {
                Line(side, on);
                if (Data.Watchable.Contains(on.Id)) side.Box("side-does").Press("Watch tonight's game", () => Frame.Go(new WatchScreen(on.Id)), "solid").name = "watch it";
            }
        }

        private void Series(VisualElement into, SeriesRow? s, SeriesRow? about)
        {
            if (s == null)
            {
                into.Box("series empty");
                return;
            }
            var box = into.Press("", () =>
            {
                (_series, At) = (s.Id, $"series {s.Id}");
                Frame.Redraw();
            }, "series" + (s == about ? " chosen first" : ""));
            box.name = $"series {s.Id}";
            foreach (var (t, wins) in new[] { (s.High, s.HighWins), (s.Low, s.LowWins) })
            {
                var row = box.Box("series-team" + (s.Winner != null && s.Winner != t.Id ? " out" : "") + (t.Id == Mine ? " ours" : ""));
                row.Logo(t, "crest-row");
                row.Text(t.City, "series-name");
                row.Text(Data.Playoffs!.Expected ? Words.N(Table(t.Id).Pts) : Words.N(wins), "series-wins");
            }
        }
    }
}
