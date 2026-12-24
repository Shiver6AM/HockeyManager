#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>The standings four ways: by division, the race for the last places, everybody in one list, and drawn.</summary>
    public sealed class StandingsScreen : LeaguePage<StandingsPage>
    {
        public static readonly string[] Views = { "Divisions", "The race", "League", "Charts" };
        private static int _view;
        private static string? _conference;

        public override string Title => "Standings";
        public override string Tab => "Standings";
        public override bool Turns => true;
        public override string Press => "Team page";
        public override bool Sorts => _sort != null;
        private Action<int>? _sort;
        public override string? Option => _view == 1 ? "Other conference" : null;

        protected override Task<StandingsPage> Read(ILeague league) => league.Standings();
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override void Sort(int by) => _sort?.Invoke(by);

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            Frame.Reframe();
        }

        public override void Opt()
        {
            _conference = Data.Rows.Select(r => r.Record.Team.Conference).First(c => c != Conference);
            (At, Scroll) = (null, Vector2.zero);
            Frame.Reframe();
        }

        private string Conference => _conference ?? Frame.Overview!.MyTeam?.Conference ?? Data.Rows[0].Record.Team.Conference;

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                if (Data.Rows.Find(r => r.Mine) is not { } mine) yield break;
                yield return (Words.Record(mine.Record), $"{Words.Place(mine.Record.DivisionRank)} in the {mine.Record.Team.Division}", false);
                if (mine.Record.Gp == 0) yield break;
                // (How far a team with a place of its own is from having none: from the first one out.)
                var next = Data.Rows.Find(r => r.Record.Team.Conference == mine.Record.Team.Conference && r.WildCard == 3);
                var ahead = mine.FromSpot ?? (next == null ? 0 : mine.Record.Pts - next.Record.Pts);
                yield return ahead == 0 ? ("Level", mine.In ? "with the first team out" : "with the last team in", false)
                    : (Words.Some(Math.Abs(ahead), "point"), mine.In ? "clear of missing the playoffs" : "out of a playoff spot", !mine.In);
            }
        }

        internal override void Draw(VisualElement into)
        {
            var sheet = into.Box("roster");
            var bar = sheet.Views(Views, _view, Show);
            _sort = null;
            switch (_view)
            {
                case 0: Divisions(sheet); break;
                case 1:
                    bar.Text($"{Conference}ern Conference", "bar-words strong");
                    if (!Device.Pad) bar.Option("Other conference", Opt);
                    Race(sheet);
                    break;
                case 2: League(sheet); break;
                default: Charts(sheet); break;
            }
        }

        private void Open(StandingRow r) => Frame.OpenTeam(r.Record.Team.Id);

        private static Column<StandingRow> N(string title, string help, Func<StandingRow, double> by, Func<StandingRow, string>? text = null, int width = 52, int spare = 0, string style = "", bool sorts = true)
        {
            var c = Cells.Number(title, help, by, text, width, spare, style);
            if (!sorts) c.By = null;
            return c;
        }

        private static Column<StandingRow> Team(string title, int width, bool full = false, bool sorts = true) => new Column<StandingRow>
        {
            Title = "Team", Heading = title, Width = width, Left = true, ByName = sorts ? r => r.Record.Team.City : (Func<StandingRow, string>?)null,
            Draw = (cell, r) =>
            {
                cell.Logo(r.Record.Team, "crest-row");
                cell.Text(full ? $"{r.Record.Team.City} {r.Record.Team.Name}" : r.Record.Team.City, "cell-name");
            },
        };

        private static List<Column<StandingRow>> Record(bool sorts = true, int width = 50) => new List<Column<StandingRow>>
        {
            N("GP", "Games played", r => r.Record.Gp, width: width, sorts: sorts), N("W", "Wins", r => r.Record.W, width: width, sorts: sorts), N("L", "Losses, not counting overtime's", r => r.Record.L, width: width, sorts: sorts),
            N("OTL", "Losses in overtime or a shootout: one point each", r => r.Record.Otl, width: width + 4, sorts: sorts), N("PTS", "Points", r => r.Record.Pts, width: width + 6, style: "strong", sorts: sorts),
        };

        private static Column<StandingRow> Share(int width = 62, bool sorts = true) => N("P%", "Points won, out of those played for", r => r.PointsPct ?? 0, r => Words.Pct(r.PointsPct), width, sorts: sorts);
        private static Column<StandingRow> Gap(bool sorts = true, int width = 60) => N("Diff", "Goals scored, less those let in", r => r.Record.Gf - r.Record.Ga, r => Words.Signed(r.Record.Gf - r.Record.Ga), width, sorts: sorts);
        private static Column<StandingRow> Streak(int width = 66) => new Column<StandingRow> { Title = "Streak", Help = "How its last games have gone", Width = width, Text = r => r.Record.Streak == "" ? "–" : r.Record.Streak, Class = r => r.Record.Streak.StartsWith("W", StringComparison.Ordinal) ? "up" : "" };

        // ------------------------------------------------------------------ by division

        private void Divisions(VisualElement sheet)
        {
            var tables = new List<DataTable<StandingRow>>();
            var all = sheet.Box("divisions");
            var first = Frame.Overview!.MyTeam?.Conference;
            foreach (var conference in Data.Rows.GroupBy(r => r.Record.Team.Conference).OrderBy(c => c.Key == first ? 0 : 1).ThenBy(c => c.Key, StringComparer.Ordinal))
            {
                var side = all.Box("division-side");
                foreach (var division in conference.GroupBy(r => r.Record.Team.Division).OrderBy(d => d.Any(r => r.Mine) ? 0 : 1).ThenBy(d => d.Key, StringComparer.Ordinal))
                {
                    var columns = new List<Column<StandingRow>> { new Column<StandingRow> { Width = 34, Text = r => $"{r.Record.DivisionRank}", Class = _ => "soft" }, Team(division.Key, 180) };
                    columns.AddRange(Record(width: 46));
                    columns.Add(Share(58));
                    columns.Add(N("RW", "Wins in regulation: they settle it for teams with as many points", r => r.Rw, width: 44));
                    columns.Add(N("GF", "Goals for", r => r.Record.Gf, width: 46, spare: 3));
                    columns.Add(N("GA", "Goals against", r => r.Record.Ga, width: 46, spare: 3));
                    columns.Add(new Column<StandingRow> { Title = "Last ten", Width = 74, Spare = 2, Text = r => r.Record.Last10 });
                    columns.Add(new Column<StandingRow> { Title = "Spot", Help = "Where it would come in if the season ended today", Width = 56, Text = r => r.Record.Gp > 0 ? r.Seed : "" });
                    var table = new DataTable<StandingRow>("division", columns, division.ToList(), r => $"team {r.Record.Team.Id}", (r, _) => Open(r), r => r.Mine, "PTS", 40, r => r.Record.DivisionRank == 3 ? "cut" : "");
                    tables.Add(side.Add(table, "division-table"));
                }
            }
            DataTable<StandingRow>.Joined(tables);
            tables[0].Lead();
            _sort = tables[0].SortNext;
            sheet.Text("Above the yellow line, a team is in on its own. The next two in each conference get in too.", "dim");
        }

        // ------------------------------------------------------------------ who's in

        private void Race(VisualElement sheet)
        {
            var rows = Data.Rows.Where(r => r.Record.Team.Conference == Conference).ToList();
            var columns = new List<Column<StandingRow>> { Team("Team", 300, true, false) };
            columns.AddRange(Record(false, 80));
            columns.Add(Share(80, false));
            columns.Add(N("From a spot", "How far ahead of the first team out, or behind the last one in", r => r.FromSpot ?? 0, r => r.FromSpot is not double d ? "" : d == 0 ? "level" : Words.Signed(d), 130, sorts: false));
            columns.Add(N("GF", "Goals for", r => r.Record.Gf, width: 80, sorts: false));
            columns.Add(N("GA", "Goals against", r => r.Record.Ga, width: 80, sorts: false));
            columns.Add(Gap(false, 80));
            columns.Add(new Column<StandingRow>
            {
                Title = "Last ten", Help = "The latest on the right: full for a win, yellow for a point from a loss in overtime", Width = 220,
                Draw = (cell, r) =>
                {
                    cell.AddToClassList("ten");
                    foreach (var g in r.Ten) cell.Box($"ten-{g}");
                },
            });
            columns.Add(Streak(90));
            var first = true;
            foreach (var (title, some) in rows.Where(r => r.WildCard == null).GroupBy(r => r.Record.Team.Division).OrderBy(d => d.Key == Frame.Overview!.MyTeam?.Division ? 0 : 1).ThenBy(d => d.Key, StringComparer.Ordinal).Select(d => (d.Key, d.ToList()))
                         .Append(("Wild card: the top two get in", rows.Where(r => r.WildCard != null).OrderBy(r => r.WildCard).ToList())))
            {
                var mine = columns.ToList();
                mine[0] = Team(title, 300, true, false);
                var table = sheet.Add(new DataTable<StandingRow>("race", mine, some, r => $"team {r.Record.Team.Id}", (r, _) => Open(r), r => r.Mine, tall: 38, style: r => r.WildCard == 2 ? "cut" : ""), first ? "" : "after unnamed");
                if (first) table.Lead();
                first = false;
            }
        }

        // ------------------------------------------------------------------ everybody

        private void League(VisualElement sheet)
        {
            var mine = Frame.Overview!.MyTeam?.Id;
            var columns = new List<Column<StandingRow>>
            {
                new Column<StandingRow> { Width = 40, Text = r => $"{r.Record.Rank}", Class = _ => "soft" }, Team("Team", 260, true),
                new Column<StandingRow> { Title = "Lineup", Help = "How strong the lineup it would dress today is", Width = 70, Tags = true, By = r => r.Rating, Draw = (cell, r) => cell.Text(r.Rating.ToString("0.0", CultureInfo.InvariantCulture), "tag wide " + Heat.OfTeam(r.Rating)) },
            };
            columns.AddRange(Record(true, 54));
            columns.Add(Share());
            columns.Add(N("RW", "Wins in regulation", r => r.Rw));
            columns.Add(N("ROW", "Wins in regulation or overtime", r => r.Row, width: 58, spare: 4));
            columns.Add(N("GF", "Goals for", r => r.Record.Gf, width: 58));
            columns.Add(N("GA", "Goals against", r => r.Record.Ga, width: 58));
            columns.Add(Gap());
            columns.Add(new Column<StandingRow> { Title = "Last ten", Width = 84, Text = r => r.Record.Last10 });
            columns.Add(Streak());
            columns.Add(new Column<StandingRow>
            {
                Title = "Best scorer ever", Help = "Whoever has the most points for the team, with how many", Width = 250, Left = true, Spare = 2, By = r => r.BestPoints,
                Draw = (cell, r) =>
                {
                    if (r.Best == null) return;
                    cell.Text(r.Best.Name, "cell-plain");
                    cell.Text(Words.N(r.BestPoints), "cell-small soft");
                },
            });
            columns.Add(new Column<StandingRow> { Title = "Run by", Width = 76, Left = true, Spare = 1, Text = r => r.Record.Team.Id == mine ? "You" : "AI", Class = r => r.Record.Team.Id == mine ? "strong" : "soft" });
            var table = sheet.Add(new DataTable<StandingRow>("league", columns, Data.Rows, r => $"team {r.Record.Team.Id}", (r, _) => Open(r), r => r.Mine, "PTS", 27), "");
            table.Lead();
            _sort = table.SortNext;
        }

        // ------------------------------------------------------------------ drawn

        private void Charts(VisualElement sheet)
        {
            if (Data.Rows.All(r => r.Record.Gp == 0))
            {
                sheet.Text("Nothing to draw yet. Come back once some games have been played.", "dim");
                return;
            }
            var two = sheet.Box("drawn");
            var left = two.Box("drawn-dots");
            left.Text("Goals scored and allowed", "section");
            left.Text("Down and to the right is better. Below the line, a team has scored more than it has let in.", "who-text");
            left.Add(new DotChart(Data.Rows.Select(r => new DotChart.Dot { Name = r.Record.Team.Abbr, X = r.Record.Gf, Y = r.Record.Ga, Lit = r.Mine }).ToList(), "Goals scored", "Goals allowed"));
            var right = two.Box("drawn-bars");
            right.Text("Points won, out of those played for", "section");
            var table = right.Add(new DataTable<StandingRow>("share", new List<Column<StandingRow>>
            {
                new Column<StandingRow> { Width = 170, Left = true, Text = r => r.Record.Team.City, Class = r => r.Mine ? "ends" : "" },
                new Column<StandingRow> { Width = 430, Draw = (cell, r) => cell.Box("share").Box("share-fill" + (r.Mine ? " lit" : "")).style.width = Length.Percent((float)(r.PointsPct ?? 0) * 100) },
                new Column<StandingRow> { Width = 70, Text = r => Words.Pct(r.PointsPct), Class = r => r.Mine ? "ends" : "strong" },
            }, Data.Rows.OrderByDescending(r => r.PointsPct ?? 0).ToList(), r => $"team {r.Record.Team.Id}", (r, _) => Open(r), tall: 25.5f), "headless plain");
            table.Lead();
        }
    }
}
