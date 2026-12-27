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
    /// <summary>The standings: by division, the race for the wild cards, by conference and all together. Then every team with who runs it, and the league drawn.</summary>
    public sealed class StandingsScreen : LeaguePage<StandingsPage>
    {
        public static readonly string[] Views = { "Divisions", "Wild card", "Conferences", "League", "Teams", "Charts" };
        private static int _view;

        public override string Title => "Standings";
        public override string Tab => "Standings";
        public override bool Turns => true;
        public override string Press => "Team page";
        public override bool Sorts => _sort != null;
        private Action<int>? _sort;

        protected override Task<StandingsPage> Read(ILeague league) => league.Standings();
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
            sheet.Views(Views, _view, Show);
            _sort = null;
            if (_view < 4) sheet.Text("The top three of each division get in, and two wild cards (WC) from each conference. Ties go by points percentage, regulation wins, ROW, wins, then goal difference.", "dim");
            switch (_view)
            {
                case 0: Halves(sheet, "division", 40, c => c.GroupBy(r => r.Record.Team.Division).OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => (d.Key, d.ToList()))); break;
                case 1:
                    Halves(sheet, "wild card", 36, c => c.Where(r => r.WildCard == null).GroupBy(r => r.Record.Team.Division).OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => (d.Key, d.ToList()))
                        .Append(($"{c.Key}, wild card", c.Where(r => r.WildCard != null).OrderBy(r => r.WildCard).ToList())));
                    break;
                case 2: Whole(sheet, "conference", ByConference().Select(c => ($"{c.Key}ern Conference", c.ToList())).ToList(), 28); break;
                case 3: Whole(sheet, "league", new List<(string, List<StandingRow>)> { ("Team", Data.Rows) }, 27); break;
                case 4: Teams(sheet); break;
                default: Charts(sheet); break;
            }
        }

        private void Open(StandingRow r) => Frame.OpenTeam(r.Record.Team.Id);
        private IEnumerable<IGrouping<string, StandingRow>> ByConference() => Data.Rows.GroupBy(r => r.Record.Team.Conference).OrderBy(c => c.Key, StringComparer.Ordinal);

        private static Column<StandingRow> N(string title, string help, Func<StandingRow, double> by, Func<StandingRow, string>? text = null, int width = 52, int spare = 0, string style = "") => Cells.Number(title, help, by, text, width, spare, style);

        private static Column<StandingRow> Team(string title, int width, bool full = false) => new Column<StandingRow>
        {
            Title = "Team", Heading = title, Width = width, Left = true, ByName = r => r.Record.Team.City,
            Draw = (cell, r) =>
            {
                cell.Logo(r.Record.Team, "crest-row");
                cell.Text(full ? $"{r.Record.Team.City} {r.Record.Team.Name}" : r.Record.Team.City, "cell-name");
            },
        };

        /// <summary>The website's columns, in its order. With the whole width there's room for a few more.</summary>
        private static List<Column<StandingRow>> Columns(string title, bool wide)
        {
            int W(int narrow, int more) => wide ? more : narrow;
            var c = new List<Column<StandingRow>>
            {
                new Column<StandingRow> { Title = "#", Width = W(28, 40), Place = true, By = r => -r.Record.Rank, Class = _ => "soft" }, Team(title, W(180, 290), wide),
                new Column<StandingRow>
                {
                    Title = "", Width = W(50, 60),
                    Draw = (cell, r) =>
                    {
                        if (r.Record.Gp > 0 && r.In) cell.Text(r.Seed, "pot " + (r.WildCard == null ? "hot-5" : "hot-3"));
                    },
                },
                N("GP", "Games played", r => r.Record.Gp, width: W(32, 60)), N("W", "Wins", r => r.Record.W, width: W(32, 60)), N("L", "Losses, not counting overtime's", r => r.Record.L, width: W(32, 60)),
                N("OTL", "Losses in overtime or a shootout: one point each", r => r.Record.Otl, width: W(40, 64)), N("PTS", "Points", r => r.Record.Pts, width: W(42, 66), style: "strong"),
                N("P%", "Points won, out of those played for", r => r.PointsPct ?? 0, r => Words.Pct(r.PointsPct), W(46, 72)), N("RW", "Wins in regulation: they settle it for teams with as many points", r => r.Rw, width: W(36, 60)),
            };
            if (wide) c.Add(N("ROW", "Wins in regulation or overtime", r => r.Row, width: 64, spare: 4));
            c.Add(N("GF", "Goals for", r => r.Record.Gf, width: W(40, 62), spare: 3));
            c.Add(N("GA", "Goals against", r => r.Record.Ga, width: W(40, 62), spare: 3));
            var gap = N("Diff", "Goals scored, less those let in", r => r.Record.Gf - r.Record.Ga, r => Words.Signed(r.Record.Gf - r.Record.Ga), W(48, 68));
            gap.Class = r => Heat.OfGain(r.Record.Gf - r.Record.Ga);
            c.Add(gap);
            if (wide)
            {
                c.Add(N("From a spot", "How far ahead of the first team out, or behind the last one in. Nothing for the top three of a division.", r => r.FromSpot ?? 99, r => r.FromSpot is not double d ? "" : d == 0 ? "level" : Words.Signed(d), 112, 2));
                c.Add(new Column<StandingRow>
                {
                    Title = "", Help = "The latest on the right: full for a win, yellow for a point from a loss in overtime", Width = 220, Spare = 5,
                    Draw = (cell, r) =>
                    {
                        cell.AddToClassList("ten");
                        foreach (var g in r.Ten) cell.Box($"ten-{g}");
                    },
                });
            }
            c.Add(new Column<StandingRow> { Title = "Last ten", Width = W(68, 86), By = r => r.Ten.Sum(g => g == 'W' ? 2 : g == 'O' ? 1 : 0), Text = r => r.Record.Last10 });
            c.Add(new Column<StandingRow>
            {
                Title = "Streak", Help = "How its last games have gone", Width = W(56, 76), Text = r => r.Record.Streak == "" ? "–" : r.Record.Streak, Class = r => r.Record.Streak.StartsWith("W", StringComparison.Ordinal) ? "up" : "",
                By = r => r.Record.Streak.Length > 1 && int.TryParse(r.Record.Streak.Substring(r.Record.Streak.LastIndexOfAny("WLTO".ToCharArray()) + 1), out var n) ? r.Record.Streak[0] == 'W' ? n : -n : 0,
            });
            return c;
        }

        /// <summary>A conference on each side, with its groups one under the other.</summary>
        private void Halves(VisualElement sheet, string kind, float tall, Func<IGrouping<string, StandingRow>, IEnumerable<(string Name, List<StandingRow> Rows)>> groups)
        {
            var all = sheet.Box("divisions");
            var tables = new List<DataTable<StandingRow>>();
            foreach (var conference in ByConference())
            {
                var side = all.Box("division-side");
                foreach (var (name, rows) in groups(conference)) tables.Add(side.Add(Table(kind, name, rows, false, tall), "division-table"));
            }
            Lead(tables);
        }

        private void Whole(VisualElement sheet, string kind, List<(string Name, List<StandingRow> Rows)> groups, float tall)
        {
            var tables = new List<DataTable<StandingRow>>();
            foreach (var (name, rows) in groups) tables.Add(sheet.Add(Table(kind, name, rows, true, tall), tables.Count > 0 ? "after" : ""));
            Lead(tables);
        }

        /// <summary>(In a wild card race, a line under the last one in.)</summary>
        private DataTable<StandingRow> Table(string kind, string name, List<StandingRow> rows, bool wide, float tall) =>
            new DataTable<StandingRow>("standings " + kind, Columns(name, wide), rows, r => $"team {r.Record.Team.Id}", (r, _) => Open(r), r => r.Mine, "#", tall, r => kind == "wild card" && r.WildCard == 2 ? "cut" : "");

        private void Lead(List<DataTable<StandingRow>> tables)
        {
            DataTable<StandingRow>.Joined(tables);
            tables[0].Lead();
            _sort = tables[0].SortNext;
        }

        // ------------------------------------------------------------------ every team, and who runs it

        private void Teams(VisualElement sheet)
        {
            var free = Frame.Overview!.MyTeam == null && !Frame.Looking;
            sheet.Text(free ? "Pick any team nobody runs yet. The rating is the average overall of the lineup it would dress today." : "The rating is the average overall of the lineup a team would dress today.", "dim");
            var all = sheet.Box("divisions");
            var tables = new List<DataTable<StandingRow>>();
            foreach (var conference in ByConference())
            {
                var side = all.Box("division-side");
                foreach (var division in conference.GroupBy(r => r.Record.Team.Division).OrderBy(d => d.Key, StringComparer.Ordinal))
                    tables.Add(side.Add(new DataTable<StandingRow>("teams", new List<Column<StandingRow>>
                    {
                        Team(division.Key, 280, true),
                        new Column<StandingRow>
                        {
                            Title = "All-time leader", Help = "Whoever has the most points for the team", Width = 290, Left = true, By = r => r.BestPoints,
                            Draw = (cell, r) =>
                            {
                                if (r.Best == null) return;
                                if (r.BestGone) cell.Text(r.Best.Name, "cell-plain");
                                else cell.Link(r.Best.Name, () => Frame.OpenPlayer(r.Best.Id), "cell-plain");
                                cell.Text($"{Words.N(r.BestPoints)} P in {Words.N(r.BestGames)} GP", "cell-small soft");
                            },
                        },
                        new Column<StandingRow> { Title = "Rating", Help = "How strong the lineup it would dress today is", Width = 76, Tags = true, By = r => r.Rating, Draw = (cell, r) => cell.Text(r.Rating.ToString("0.0", CultureInfo.InvariantCulture), "tag wide " + Heat.OfTeam(r.Rating)) },
                        new Column<StandingRow>
                        {
                            Title = "Run by", Width = 104,
                            Draw = (cell, r) =>
                            {
                                var team = r.Record.Team;
                                if (free && team.Controller != "human") cell.Acts(new[] { new RowAct("Manage", () => Frame.Do(Frame.League.ClaimTeam(team.Id), () => Frame.OpenTeam(team.Id))) { Main = true, Help = $"Take over {team.City}" } });
                                else
                                {
                                    cell.AddToClassList("row-acts");
                                    cell.Text(r.Mine ? "You" : team.Controller == "human" ? Frame.Overview!.Friends?.Members.Find(m => m.TeamId == team.Id)?.Name ?? "A manager" : "AI", r.Mine ? "cell-plain strong" : "cell-plain soft");
                                }
                            },
                        },
                    }, division.ToList(), r => $"team {r.Record.Team.Id}", (r, _) => Open(r), r => r.Mine, "Rating", 40), "division-table"));
            }
            Lead(tables);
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
