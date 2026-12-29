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
        private VisualElement? _beside;
        /// <summary>The first thing to do about that day, for X on a gamepad.</summary>
        private RowAct? _does;

        /// <param name="playoffs">Come to by the rail's Playoffs, which is there while they're on. Schedule is then about the games.</param>
        public ScheduleScreen(bool? playoffs = null)
        {
            if (playoffs == true) _view = 3;
            else if (playoffs == false && _view == 3) _view = 0;
        }

        public override string Title => Tab;
        public override string Tab => _view == 3 && Frame.On(LeagueView.Playoffs) ? LeagueView.Playoffs : "Schedule";
        public override bool Turns => true;
        public override string Press => _view switch { 0 => "Open the day", 3 => "Open it", _ => "Box score or matchup" };
        public override bool Sorts => _view != 3;
        public override string SortWords => _view switch { 0 => "Month", 2 => "Days", _ => "Sort by" };
        public override string? Option => _view == 0 ? _does?.Words : null;
        public override void Opt() => _does?.Act();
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
            (_sort, _does) = (null, null);
            if (_view < 2 && Mine == null) sheet.Text("Take over a team to see its games here. Everybody's are on Whole league.", "dim");
            else if (_view == 0) Month(sheet, bar, page.Box("roster side-sheet pad"));
            else if (_view == 1) List(sheet);
            else if (_view == 2) Everybody(sheet, bar);
            else Playoffs(sheet);
        }

        /// <summary>What can be done about a game or a day, wherever it's shown: its box score, watching it, or having the days go by until it.</summary>
        private IEnumerable<RowAct> Acts(double day, GameInfo? g)
        {
            if (g is { Played: true }) yield return new RowAct("Box score", () => Frame.OpenGame(g.Id));
            else if (g != null && Data.Watchable.Contains(g.Id))
            {
                var live = Frame.Overview?.Friends?.Live;
                yield return new RowAct(live?.Id == g.Id ? "Join" : "Simcast", () => Frame.Go(new WatchScreen(g.Id)))
                {
                    Help = live?.Id == g.Id ? $"{live.Host} is showing it now" : Frame.Overview?.Friends != null ? "Watch it play by play, and the others can join you. It counts as you see it." : "Watch it play by play. It counts as you see it.",
                    Why = Frame.Running ? "The days are going by" : live != null && live.Id != g.Id ? $"{live.Host} is showing another game" : null,
                };
                if (Frame.Watches) yield return new RowAct("Watch in 3D", () => Frame.WatchOnIce(g.Id)) { Help = "Watch the AI play it on the ice. It counts if you see it out.", Why = Frame.Running ? "The days are going by" : Data.Simmed.Contains(g.Id) ? "It has been simmed: go in from its simcast" : null };
                if (g.Has(Mine)) yield return new RowAct("Go to the game", () => Frame.Tab("Home")) { Help = "The day of the game: play it, or sim it" };
            }
            else if (Ahead(day)) yield return new RowAct("Sim to this day", () => Frame.Advance(AdvanceTarget.For(day - Data.Today))) { Help = $"Stops the morning of {Date(day)}, before its games", Why = Frame.Running ? "The days are going by already" : null };
        }

        private bool Ahead(double day) => Frame.Overview is { CanAdvance: true } o && o.Phase != "offseason" && day > Data.Today;

        /// <summary>Back to today, on the bar. (A gamepad presses the right stick.)</summary>
        private static void Today(VisualElement bar, Action go)
        {
            if (!Device.Pad) bar.Press("Today", go, "solid today-button").name = "today";
        }

        private string Date(double day) => Words.Date(Data.Season, day);
        private RecordInfo Table(string teamId) => Data.Table.Find(r => r.Team.Id == teamId)!;

        // ------------------------------------------------------------------ a month

        private void Month(VisualElement sheet, VisualElement bar, VisualElement side)
        {
            var ours = Data.Games.Where(g => g.Has(Mine)).ToLookup(g => g.Day);
            var end = Data.LastDay + 75; // (into June, for the play-offs)
            var opening = Calendar.DateOf(Data.Season, 0);
            DateTime First(int month) => new DateTime(opening.Year, opening.Month, 1).AddMonths(month);
            int MonthOf(double day) => Calendar.DateOf(Data.Season, day) is var d ? (d.Year - opening.Year) * 12 + d.Month - opening.Month : 0;
            var today = Math.Min(Data.Today, end);
            var now = _month ??= MonthOf(today);
            void Go(int by)
            {
                var to = by == 0 ? MonthOf(today) : Mathf.Clamp(now + by, 0, MonthOf(end));
                if (to == now && by != 0) return;
                (_month, _day, At) = (to, null, null);
                Frame.Redraw();
            }
            _sort = Go;
            bar.Through(First(now).ToString("MMMM", System.Globalization.CultureInfo.InvariantCulture), Go);
            Today(bar, () => Go(0));

            var names = sheet.Box("month-head");
            foreach (var d in new[] { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" }) names.Text(d, "month-name");
            var month = sheet.Box("month");
            var first = First(now);
            var offset = (int)first.DayOfWeek;
            var days = DateTime.DaysInMonth(first.Year, first.Month);
            var start = (first - opening).Days;
            // The day beside it: today, or the first game of a month that isn't this one.
            var chosen = _day ?? (MonthOf(today) == now ? today : Enumerable.Range(start, days).Select(d => (double)d).Where(d => ours[d].Any()).DefaultIfEmpty(Math.Max(0, start)).First());
            VisualElement? week = null;
            var many = Data.Games.GroupBy(g => g.Day).ToDictionary(d => d.Key, d => d.Count());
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
                var on = day >= 0 && day <= end;
                var cell = on ? week!.Press("", () => Pressed(day), "day opens" + (day == chosen ? " first" : "")) : week!.Box("day");
                cell.name = $"day {Words.N(day)}";
                cell.EnableInClassList("home-game", g != null && g.Home.Id == Mine);
                cell.EnableInClassList("today", day == Data.Today && Frame.Overview!.Phase != "offseason");
                var top = cell.Box("day-top");
                top.Text($"{n}", "day-number");
                var dates = Data.KeyDates.Where(d => d.Day == day).Select(d => d.What).ToList();
                if (dates.Count > 0) top.Add(new Label(dates[0]) { tooltip = string.Join(". ", dates), enableRichText = false }, "day-date");
                else if (many.TryGetValue(day, out var count)) top.Text(Words.Some(count, "game"), "day-count");
                if (g != null)
                {
                    var game = cell.Link("", () => Frame.OpenGame(g.Id), "day-game");
                    game.name = $"our game {Words.N(g.Id)}";
                    game.Text(Words.Against(g, Mine!), "day-who");
                    if (g.Played) game.Text(Words.Result(g, Mine!), Won(g, Mine!) ? "day-how up" : "day-how");
                    else game.Text(Words.Record(Table(g.Home.Id == Mine ? g.Away.Id : g.Home.Id)), "day-how soft");
                }
                if (!on) continue;
                cell.RegisterCallback<FocusInEvent>(_ => Beside(side, day));
                // (Its button comes up when the mouse is on it. A gamepad's X does the same.)
                if (Device.Pad || g is { Played: true }) continue;
                var does = cell.Box("day-act");
                does.Acts(Acts(day, g).Take(1));
                does.Query<Button>().ForEach(b => b.focusable = false);
            }
            _beside = null;
            Beside(side, chosen);

            void Pressed(double day)
            {
                if (Device.Pad) Open(day);
                else Beside(side, day);
            }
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
            var month = side.parent;
            month.Query(className: "day").ForEach(d => d.EnableInClassList("chosen", d.name == $"day {Words.N(day)}"));
            var o = Frame.Overview!;
            var games = Data.Games.Where(g => g.Day == day).ToList();
            var ours = games.Find(g => g.Has(Mine));
            _does = Acts(day, ours).FirstOrDefault(a => a.Why == null);
            side.Text(day == Data.Today && o.Phase != "offseason" ? $"{Date(day)}, today" : Date(day), "section");
            foreach (var (_, what, _) in Data.KeyDates.Where(d => d.Day == day)) side.Text(what, "who-text strong");
            if (ours is { } g)
            {
                var them = Table(g.Home.Id == Mine ? g.Away.Id : g.Home.Id);
                var row = side.Press("", () => Frame.OpenGame(g.Id), "home-club");
                row.name = $"game {Words.N(g.Id)}";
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
            }
            var acts = Acts(day, ours).ToList();
            if (acts.Count > 0)
            {
                var does = side.Box("side-does");
                foreach (var a in acts)
                {
                    var b = does.Press(a.Words, a.Act, "solid" + (a == acts[0] ? " first" : ""));
                    (b.name, b.tooltip) = (a.Words.ToLowerInvariant(), a.Why ?? a.Help);
                    b.SetEnabled(a.Why == null);
                }
                if (Ahead(day)) side.Text($"Stops that morning, before its games, in {Words.Some(day - Data.Today, "day")}.", "who-text soft");
            }
            var others = games.Where(x => !x.Has(Mine)).ToList();
            if (others.Count > 0)
            {
                side.Text(ours != null ? "Also that day" : "Around the league", "section spaced");
                var all = side.Box("day-games");
                foreach (var x in others) Line(all, x);
            }
            else if (ours == null) side.Text($"No games{(day > Data.LastDay && o.Phase != "offseason" ? " set. The playoffs are scheduled round by round" : "")}.", "who-text");

            side.Text("Key dates", "section spaced");
            foreach (var (on, what, _) in Data.KeyDates)
            {
                var row = side.Press("", () =>
                {
                    var (d, first) = (Calendar.DateOf(Data.Season, on), Calendar.DateOf(Data.Season, 0));
                    (_day, _month, At) = (on, (d.Year - first.Year) * 12 + d.Month - first.Month, null);
                    Frame.Redraw();
                }, "line opens key-date" + (on < Data.Today || o.Phase == "offseason" ? " gone" : ""));
                row.name = $"date {what}";
                row.Text(Date(on), "key-when");
                row.Text(what, "line-name");
                if (o.Phase != "offseason" && on > Data.Today) row.Text($"in {Words.Some(on - Data.Today, "day")}", "line-end soft-end");
            }
            side.Text("Then the summer", "section spaced");
            foreach (var step in Data.Summer) side.Said(step.Name, step.Note, "small-said");
        }

        private static string Scorers(GameNote note, int most)
        {
            var all = note.Scorers.Select(s => s.Goals > 1 ? $"{s.Name} {s.Goals}" : s.Name).ToList();
            return all.Count <= most ? string.Join(", ", all) : $"{string.Join(", ", all.Take(most - 1))}, {all.Count - most + 1} more";
        }

        /// <summary>"OMA 3, AUS 5 (OT)", to press, and a button to watch it if it's on.</summary>
        private void Line(VisualElement into, GameInfo g)
        {
            var row = into.Press("", () => Frame.OpenGame(g.Id), "line opens game-line");
            (row.name, row.tooltip) = ($"game {Words.N(g.Id)}", $"{g.Away.City} at {g.Home.City}");
            row.Text(Brief(g), "line-name");
            if (Data.Watchable.Contains(g.Id)) row.Acts(Acts(g.Day, g).Take(1));
        }

        private static string Brief(GameInfo g) => !g.Played ? $"{g.Away.Abbr} at {g.Home.Abbr}" : $"{g.Away.Abbr} {Words.N(g.AwayScore)}, {g.Home.Abbr} {Words.N(g.HomeScore)}{(g.Shootout ? " (SO)" : g.Overtime ? " (OT)" : "")}";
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
                new Column<GameInfo> { Title = "Date", Width = 130, Left = true, By = g => -g.Day, Text = g => Date(g.Day) },
                new Column<GameInfo>
                {
                    Title = "Opponent", Width = 310, Left = true, ByName = g => Them(g).City,
                    Draw = (cell, g) =>
                    {
                        cell.Text(g.Home.Id == Mine ? "" : "at", "cell-at");
                        cell.Logo(Them(g), "crest-row");
                        cell.Text($"{Them(g).City} {Them(g).Name}", "cell-name");
                    },
                },
                new Column<GameInfo> { Title = "Their record", Width = 130, By = g => Table(Them(g).Id).Pts, Text = g => Words.Record(Table(Them(g).Id)) },
                new Column<GameInfo> { Title = "Result", Width = 160, Left = true, By = g => !g.Played ? Cells.None : (Won(g, Mine!) ? 100 : 0) + (g.Home.Id == Mine ? 1 : -1) * (g.HomeScore - g.AwayScore), Text = g => g.Played ? Words.Result(g, Mine!) : g.Day == Data.Today ? "Tonight" : "", Class = g => g.Played ? Won(g, Mine!) ? "strong up" : "strong" : "ends" },
                new Column<GameInfo> { Title = "Our goals", Width = 410, Left = true, Text = g => Note(g) is { } n ? Scorers(n, 5) : "" },
                new Column<GameInfo> { Title = "In goal", Width = 240, Left = true, ByName = g => Note(g)?.Goalie ?? "~", Text = g => Note(g) is { } n ? $"{n.Goalie}, {Words.Some(n.Saves, "save")}" : ReferenceEquals(g, next) && Data.Starter != null && !g.Played ? $"{Data.Starter}, most likely" : "", Class = g => g.Played ? "" : "soft" },
                Rows.Acts<GameInfo>(220, g => Acts(g.Day, g)),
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
                var to = Math.Max(0, Math.Min(by == 0 ? Data.Today - Before : from + by * Page, end - Page + 1));
                if (to == from) return;
                (_from, At, Scroll) = (to, null, Vector2.zero);
                Frame.Redraw();
            }
            _sort = Go;
            var (a, b) = (Calendar.DateOf(Data.Season, from), Calendar.DateOf(Data.Season, from + Page - 1));
            var c = System.Globalization.CultureInfo.InvariantCulture;
            bar.Through($"{a.ToString("MMM d", c)} to {(a.Month == b.Month ? b.Day.ToString(c) : b.ToString("MMM d", c))}", Go);
            Today(bar, () => Go(0));
            var by = Data.Games.ToLookup(g => g.Day);
            var all = sheet.Box("days");
            for (var i = 0; i < Page; i += 5)
            {
                var row = all.Box("days-row");
                for (var k = 0; k < 5; k++)
                {
                    var day = from + i + k;
                    var box = row.Box("days-day" + (day == Data.Today ? " today" : ""));
                    var head = box.Box("days-head");
                    head.Text(day == Data.Today ? $"{Date(day)}, today" : Date(day), "section");
                    if (Ahead(day)) head.Box().Acts(Acts(day, null));
                    foreach (var g in by[day])
                    {
                        var line = box.Press("", () => Frame.OpenGame(g.Id), "days-game" + (g.Has(Mine) ? " ours" : "") + (day == Data.Today && (g.Has(Mine) || !by[day].Any(x => x.Has(Mine)) && by[day].First() == g) ? " first" : ""));
                        line.name = $"game {Words.N(g.Id)}";
                        line.Text(g.Played ? Score(g) : $"{g.Away.City} at {g.Home.City}", "days-words");
                        if (Data.Watchable.Contains(g.Id)) line.Acts(Acts(day, g).Take(1));
                    }
                    if (!by[day].Any()) box.Text(day > Data.LastDay && Data.Playoffs is not { Expected: false } ? "" : "No games", "days-none");
                }
            }
        }

        // ------------------------------------------------------------------ the play-offs

        /// <summary>The bracket across the page: the West coming in from the left, the East from the right, and the Final in the middle. Then every series, game by game.</summary>
        private void Playoffs(VisualElement sheet)
        {
            if (Data.Playoffs is not { } b)
            {
                sheet.Text("Who would meet in the playoffs is shown here once the season is under way.", "dim");
                return;
            }
            var all = b.Rounds.SelectMany(r => r).ToList();
            if (b.Expected) sheet.Text("Who would meet if the season ended today, with the points each has.", "dim");
            else if (Mine != null)
            {
                var last = all.LastOrDefault(s => s.Has(Mine));
                string Other() => (last!.High.Id == Mine ? last.Low : last.High).City;
                sheet.Text(last == null ? "You missed the playoffs." : last.Winner == null ? $"You're playing {Other()}." : last.Winner != Mine ? $"{Other()} put you out in {Words.N(last.HighWins + last.LowWins)} games." : b.Champion?.Id == Mine ? "You won it all."
                    : $"You beat {Other()}. The next round starts when the others are done.", "dim");
            }
            var sides = b.Rounds[0].Select(s => s.Conference!).Distinct().OrderByDescending(c => c, StringComparer.Ordinal).ToList(); // (the West first)
            var bracket = sheet.Box("bouts");
            VisualElement Column(string title, bool final = false)
            {
                var col = bracket.Box("bout-round" + (final ? " final" : ""));
                col.Text(title, "section middle");
                return col.Box("bout-body");
            }
            void Half(string conference, int round)
            {
                var got = b.Rounds.Count > round ? b.Rounds[round].Where(s => s.Conference == conference).ToList() : new List<SeriesRow>();
                var into = Column(round == 0 ? $"{conference}, first round" : round == 1 ? "Second round" : $"{conference} final");
                for (var i = 0; i < 4 >> round; i++) Bout(into, i < got.Count ? got[i] : null);
            }
            for (var round = 0; round < 3; round++) Half(sides[0], round);
            var middle = Column("The Final", true);
            if (b.Champion is { } won)
            {
                var cup = middle.Press("", () => Frame.OpenTeam(won.Id), "champion");
                cup.name = "champion";
                cup.Logo(won, "crest-next");
                cup.Text(won.City, "side-name");
                cup.Text("Champions", "who-text");
            }
            Bout(middle, b.Rounds.Count > 3 ? b.Rounds[3][0] : null);
            for (var round = 2; round >= 0; round--) Half(sides[^1], round);
            if (bracket.Query<Button>(className: "ours").ToList().LastOrDefault() is { } mine) mine.AddToClassList("first");

            if (b.Expected) return;
            sheet.Text("Every series, game by game", "section in spaced");
            var every = sheet.Box("bouts-games");
            for (var i = 0; i < b.Rounds.Count; i++)
            {
                var col = every.Box("bout-games");
                col.Text(new[] { "First round", "Second round", "Conference finals", "The Final" }[Math.Min(i, 3)], "section");
                foreach (var s in b.Rounds[i])
                {
                    col.Text($"{s.High.City} and {s.Low.City}", "strong bout-name");
                    col.Text(How(s), "who-text");
                    foreach (var g in s.Games) Line(col, g);
                    if (Next(s) is { } on) Line(col, on);
                }
            }
        }

        private GameInfo? Next(SeriesRow s) => Data.Games.Find(g => g.Series == s.Id && !g.Played);

        private static string How(SeriesRow s)
        {
            var (most, least) = (Words.N(Math.Max(s.HighWins, s.LowWins)), Words.N(Math.Min(s.HighWins, s.LowWins)));
            return s.Winner != null ? $"{(s.Winner == s.High.Id ? s.High : s.Low).City} won it {most}-{least}" : s.HighWins + s.LowWins == 0 ? "Just starting" : most == least ? $"Tied {most}-{least}" : $"{(s.HighWins > s.LowWins ? s.High : s.Low).City} lead {most}-{least}";
        }

        /// <summary>A series in the bracket: each team opens its page, and under them is its game tonight or its last one.</summary>
        private void Bout(VisualElement into, SeriesRow? s)
        {
            var box = into.Box("bout" + (s == null ? " empty" : ""));
            if (s == null)
            {
                box.Text("To be decided", "dim middle");
                return;
            }
            foreach (var (t, wins) in new[] { (s.High, s.HighWins), (s.Low, s.LowWins) })
            {
                var row = box.Press("", () => Frame.OpenTeam(t.Id), "bout-team series-team" + (s.Winner != null && s.Winner != t.Id ? " out" : "") + (t.Id == Mine ? " ours" : ""));
                row.name = $"team {t.Id}";
                row.Logo(t, "crest-row");
                row.Text(t.City, "series-name");
                row.Text(Data.Playoffs!.Expected ? Words.N(Table(t.Id).Pts) : Words.N(wins), "series-wins");
            }
            if (Next(s) is { } on) Line(box, on);
            else if (s.Winner == null && s.Games.Count > 0) Line(box, s.Games[^1]);
        }
    }
}
