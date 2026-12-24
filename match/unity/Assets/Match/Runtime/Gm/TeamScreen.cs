#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>What a team's page has been told so far: the players, and what each view it has been turned to needs besides.</summary>
    public sealed class TeamData
    {
        public TeamPage Page = null!;
        public ContractsPage? Contracts;
        public List<ProspectRow>? Prospects;
        public TrendsPage? Trends;
        public RecordsPage? Records;
    }

    /// <summary>A team: yours, or any other. Its players looked at four ways, who's coming up, how the season has gone, and the best it has had.</summary>
    public sealed class TeamScreen : LeaguePage<TeamData>
    {
        public static readonly string[] Views = { "Overview", "Season", "Ratings", "Contracts", "Prospects", "Trends", "Records" };
        private static int _view;

        public readonly string Id;
        public TeamScreen(string id) => Id = id;

        private TeamPage Team => Data.Page;
        public override string Title => Data == null ? "Team" : Team.Mine ? "My team" : $"{Team.Team.City} {Team.Team.Name}";
        public override string Tab => Id == Frame.Overview?.MyTeam?.Id ? "My team" : "";
        public override bool Turns => true;
        public override bool Side => _view == 0;
        public override bool Sorts => _sort != null;
        public override string Press => _view == 5 ? "Select" : "Player page";
        private Action<int>? _sort;

        protected override async Task<TeamData> Read(ILeague league)
        {
            var view = _view;
            var d = new TeamData { Page = await league.Team(Id).ConfigureAwait(false) };
            if (view == 3) d.Contracts = await league.TeamContracts(Id).ConfigureAwait(false);
            if (view == 4) d.Prospects = await league.TeamProspects(Id).ConfigureAwait(false);
            if (view == 5) d.Trends = await league.TeamTrends(Id).ConfigureAwait(false);
            if (view == 6) d.Records = await league.TeamRecords(Id).ConfigureAwait(false);
            return d;
        }

        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override void Sort(int by) => _sort?.Invoke(by);

        public void Show(int view)
        {
            if (view == _view) return;
            _view = view;
            At = null;
            Scroll = Vector2.zero;
            if (view > 2) Frame.Again();
            else Frame.Reframe();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                yield return (Words.Record(Team.Record), _view < 3 ? $"{Words.Place(Team.Record.DivisionRank)} in the {Team.Team.Division}" : $"{Words.Place(Team.Record.Rank)} of {Frame.Overview!.Teams.Count}", false);
                var room = Team.SalaryCap - Team.Payroll;
                switch (_view)
                {
                    case 4 when Data.Prospects is { } all:
                        yield return (Words.N(all.Count(p => p.Unsigned)), "prospects", false);
                        yield return (Words.N(all.Count(p => !p.Unsigned)), "on the farm", false);
                        break;
                    case 5:
                        yield return (Words.Signed(Team.Record.Gf - Team.Record.Ga), "goals", false);
                        if (Team.Record.Gp > 0 && Data.Trends is { } t) yield return ($"{Words.N(Team.Record.Pts / Team.Record.Gp * t.Games)}-point", "pace", false);
                        break;
                    case 6 when Data.Records is { } r:
                        yield return r.Since == Frame.Overview!.Season ? ("First", "season", false) : ($"Since {Words.Season(r.Since)}", "", false);
                        break;
                    default:
                        yield return room >= 0 ? (Words.Money(room), "cap room", false) : (Words.Money(-room), "over the cap", true);
                        yield return (Team.Rating.ToString("0.0", CultureInfo.InvariantCulture), $"lineup, {Words.Place(Team.RatingRank)}", false);
                        if (_view == 3)
                        {
                            yield return ($"{Team.Signed} of {Team.SignedMax}", "contracts", false);
                            yield return ($"{Team.Active} of {Team.ActiveMax}", "healthy", Team.Active > Team.ActiveMax);
                        }
                        else if (Team.Players.Count(p => p.Injury != null && !p.Farm) is var hurt && hurt > 0) yield return (Words.N(hurt), "hurt", false);
                        break;
                }
            }
        }

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster");
            var bar = sheet.Box("roster-bar");
            if (Device.Pad) bar.Cap(PadKeys.LT);
            for (var i = 0; i < Views.Length; i++)
            {
                var k = i;
                bar.Press(Views[i], () => Show(k), "view" + (i == _view ? " on" : "")).focusable = !Device.Pad;
            }
            if (Device.Pad) bar.Cap(PadKeys.RT);
            bar.Box("apart");
            if (!Team.Mine && Frame.Overview!.MyTeam == null) bar.Press("Manage this team", () => Frame.Do(Frame.League.ClaimTeam(Id), () => Frame.Tab("Home")), "solid first");
            _sort = null;
            switch (_view)
            {
                case 3 when Data.Contracts != null: Contracts(sheet, Data.Contracts); break;
                case 4 when Data.Prospects != null: Prospects(sheet, Data.Prospects); break;
                case 5 when Data.Trends != null: Trends(sheet, Data.Trends); break;
                case 6 when Data.Records != null: Records(sheet, page.Box("roster side-sheet"), Data.Records); break;
                case < 3: Players(sheet); break;
            }
        }

        // ------------------------------------------------------------------ the players

        private void Players(VisualElement sheet)
        {
            var tables = new List<DataTable<PlayerInfo>>();
            var groups = new (string Title, Func<PlayerInfo, bool> Who, bool Goalies, bool Farm)[]
                {
                    ("Skaters", p => !p.Goalie && !p.Farm, false, false), ("Goalies", p => p.Goalie && !p.Farm, true, false),
                    ($"{Team.Affiliate}, skaters", p => !p.Goalie && p.Farm, false, true), ($"{Team.Affiliate}, goalies", p => p.Goalie && p.Farm, true, true),
                }
                .Select(g => (g.Title, g.Goalies, g.Farm, Rows: Team.Players.Where(g.Who).OrderByDescending(p => p.Overall).ThenBy(p => p.LastName, StringComparer.Ordinal).ToList())).Where(g => g.Rows.Count > 0).ToList();
            void Open(PlayerInfo p) => Frame.PressRow(p.Id, tables.SelectMany(t => t.Shown).Select(x => x.Id).ToList());
            foreach (var (title, goalies, farm, rows) in groups)
            {
                var columns = Columns(_view, goalies, farm);
                columns.Find(c => c.Title == "Name").Heading = title;
                var table = new DataTable<PlayerInfo>($"players {_view}", columns, rows, p => p.Id, (p, _) => Open(p), by: "OVR");
                if (Side)
                {
                    table.Chosen = () => Frame.Chosen;
                    table.Stepped = p =>
                    {
                        if (Device.Pad) Frame.Choose(p.Id, tables.SelectMany(t => t.Shown).Select(x => x.Id).ToList());
                    };
                }
                tables.Add(sheet.Add(table, tables.Count > 0 ? "after" : ""));
            }
            DataTable<PlayerInfo>.Joined(tables);
            if (tables.Count == 0)
            {
                sheet.Text("Nobody here.", "dim");
                return;
            }
            tables[0].Lead();
            _sort = tables[0].SortNext;
            if (Side) Frame.Keep(tables.SelectMany(t => t.Shown).Select(x => x.Id).ToList());
        }

        /// <summary>The columns of a view, for skaters or for goalies: as wide in the same places. A farm player's games are the farm team's.</summary>
        internal static List<Column<PlayerInfo>> Columns(int view, bool goalies, bool farm = false)
        {
            static Column<PlayerInfo> N(string title, string help, Func<PlayerInfo, double> by, Func<PlayerInfo, string>? text = null, int width = 54, int spare = 0, string style = "") => Cells.Number(title, help, by, text, width, spare, style);
            static Column<PlayerInfo> Gap(int width, int spare = 0) => Cells.Gap<PlayerInfo>(width, spare);
            static string Time(double toi, double gp) => Words.Time(gp > 0 ? toi / gp : 0);
            var c = new List<Column<PlayerInfo>> { Cells.Name<PlayerInfo>(p => p, view == 0 ? 236 : 250), Cells.Pos<PlayerInfo>(p => p), Cells.Age<PlayerInfo>(p => p), Cells.Overall<PlayerInfo>(p => p), Cells.Potential<PlayerInfo>(p => p) };
            var pct = N("SV%", "Save percentage", p => p.GoalieStats?.SavePct ?? Cells.None, p => Words.Pct(p.GoalieStats?.SavePct), 54, style: "strong");
            var average = N("GAA", "Goals against a game", p => -(p.GoalieStats?.Average ?? 99), p => Words.Average(p.GoalieStats?.Average));
            var strong = "strong";
            if (view == 2)
            {
                var (names, longer) = goalies ? (Words.GoalieHeads, Words.GoalieLong) : (Words.SkaterHeads, Words.SkaterLong);
                for (var i = 0; i < Words.SkaterHeads.Length; i++)
                {
                    var k = i;
                    c.Add(i >= names.Length ? Gap(74) : new Column<PlayerInfo>
                    {
                        Title = names[i], Help = longer[i], Width = 74, By = p => p.Ratings[k], Text = p => Words.N(p.Ratings[k]), Class = p => "strong " + Heat.Of(p.Ratings[k]),
                    });
                }
                c.Add(Cells.Written<PlayerInfo>("Style", "The kind of player he is", Words.Style, 104, 3));
                c.Add(Cells.Traits<PlayerInfo>(p => p, 4));
                c.Add(Cells.Written<PlayerInfo>("Coaching", "How well he takes to being coached", p => p.Coachability, 120, 1));
                c.Add(N("Value", "What he'd be worth to other teams, out of 100", p => p.TradeValue, width: 62, spare: 2));
                return c;
            }
            if (farm)
            {
                c.Add(N("GP", "Games for the farm team", p => p.MinorGames));
                c.Add(goalies ? Gap(48) : N("G", "Goals for the farm team", p => p.MinorGoals, width: 48));
                c.Add(goalies ? Gap(48) : N("A", "Assists for the farm team", p => p.MinorAssists, width: 48));
                c.Add(goalies ? Gap(54) : N("P", "Points for the farm team", p => p.MinorGoals + p.MinorAssists, style: strong));
                c.Add(Gap(54));
                if (view == 1) c.Add(Gap(770));
            }
            else if (goalies)
            {
                c.Add(N("GP", "Games played", p => p.GoalieStats?.Gp ?? 0));
                c.Add(N("W", "Wins", p => p.GoalieStats?.W ?? 0, width: 48));
                c.Add(N("L", "Losses, not counting overtime's", p => p.GoalieStats?.L ?? 0, width: 48));
                if (view == 1) c.Add(N("OTL", "Losses in overtime or a shootout", p => p.GoalieStats?.Otl ?? 0));
                c.Add(pct);
                c.Add(average);
                if (view == 1)
                {
                    c.Add(N("Shots", "Shots against", p => p.GoalieStats?.Sa ?? 0, width: 70));
                    c.Add(N("SO", "Shutouts", p => p.GoalieStats?.So ?? 0));
                    c.Add(N("Ice time", "Ice time a game", p => p.GoalieStats is { Gp: > 0 } g ? g.Toi / g.Gp : 0, p => Time(p.GoalieStats?.Toi ?? 0, p.GoalieStats?.Gp ?? 0), 90));
                    c.Add(Gap(502));
                }
            }
            else
            {
                c.Add(N("GP", "Games played", p => p.Skater?.Gp ?? 0));
                c.Add(N("G", "Goals", p => p.Skater?.G ?? 0, width: 48));
                c.Add(N("A", "Assists", p => p.Skater?.A ?? 0, width: 48));
                c.Add(N("P", "Points", p => p.Skater?.P ?? 0, style: strong));
                c.Add(N("+/−", "Goals for less goals against at even strength", p => p.Skater?.Pm ?? 0, p => Words.Signed(p.Skater?.Pm ?? 0)));
                if (view == 1)
                {
                    c.Add(N("PIM", "Penalty minutes", p => p.Skater?.Pim ?? 0));
                    c.Add(N("Shots", "Shots on goal", p => p.Skater?.Sog ?? 0, width: 70));
                    c.Add(N("Sh%", "How many of his shots go in", p => p.Skater is { Sog: > 0 } s ? s.G / s.Sog : Cells.None, p => p.Skater is { Sog: > 0 } s ? (s.G / s.Sog * 100).ToString("0.0", CultureInfo.InvariantCulture) : "–", 60));
                    c.Add(N("PPG", "Power-play goals", p => p.Skater?.Ppg ?? 0));
                    c.Add(N("PPA", "Power-play assists", p => p.Skater?.Ppa ?? 0, spare: 5));
                    c.Add(N("SHG", "Short-handed goals", p => p.Skater?.Shg ?? 0, spare: 7));
                    c.Add(N("GWG", "Game-winning goals", p => p.Skater?.Gwg ?? 0, width: 60, spare: 6));
                    c.Add(N("Hits", "", p => p.Skater?.Hits ?? 0, width: 60));
                    c.Add(N("Blocks", "Shots blocked", p => p.Skater?.Blk ?? 0, width: 68));
                    c.Add(N("FO%", "Faceoffs won", p => p.Skater is { } s && s.Fow + s.Fol >= 10 ? s.Fow / (s.Fow + s.Fol) : Cells.None, p => p.Skater is { } s && s.Fow + s.Fol >= 10 ? Words.N(s.Fow / (s.Fow + s.Fol) * 100) : "–", 60, 3));
                    c.Add(N("Ice time", "Ice time a game", p => p.Skater?.PerGame ?? 0, p => Words.Time(p.Skater?.PerGame ?? 0), 90));
                }
            }
            if (view == 0)
            {
                c.Add(Cells.Salary<PlayerInfo>(p => p));
                c.Add(Cells.Years<PlayerInfo>(p => p));
            }
            return c;
        }

        // ------------------------------------------------------------------ contracts

        private void Contracts(VisualElement sheet, ContractsPage page)
        {
            Column<ContractRow> Year(int i) => new Column<ContractRow>
            {
                Title = Words.Season(page.Seasons[i]), Width = 98, By = r => r.Years[i].Salary ?? 0,
                Text = r => r.Years[i].Kind switch { DealYear.Ufa => "UFA", DealYear.Rfa => "RFA", DealYear.None => "", _ => Words.Money(r.Years[i].Salary!.Value) },
                Class = r => r.Years[i].Kind switch { DealYear.Ufa => "ends", DealYear.Rfa => "strong", DealYear.Extension => "up", DealYear.Offer => "soft", _ => "" },
            };
            var columns = new List<Column<ContractRow>>
            {
                Cells.Name<ContractRow>(r => r.Player), Cells.Pos<ContractRow>(r => r.Player), Cells.Age<ContractRow>(r => r.Player), Cells.Overall<ContractRow>(r => r.Player), Cells.Potential<ContractRow>(r => r.Player),
                Cells.Written<ContractRow>("Kind", "A two-way deal pays less while he's on the farm", r => Words.Deal(r.Player), 104), Cells.Years<ContractRow>(r => r.Player),
            };
            for (var i = 0; i < page.Seasons.Count; i++) columns.Add(Year(i));
            if (Team.Mine)
                columns.Add(new Column<ContractRow>
                {
                    Title = "Wants to stay", Width = 226, Left = true, By = r => r.InterestScore,
                    Draw = (cell, r) =>
                    {
                        var said = cell.Text(r.Interest ?? "", "cell-plain");
                        (said.pickingMode, said.tooltip) = (PickingMode.Position, string.Join("\n", r.Reasons.Select(x => (x.Good ? "+ " : "− ") + x.Why)));
                        if (r.CanExtend) cell.Text("can re-sign", "cell-small up");
                    },
                });
            var tables = new List<DataTable<ContractRow>>();
            foreach (var (title, rows) in new[] { ("Main roster", page.Players.Where(r => !r.Player.Farm).ToList()), (Team.Affiliate, page.Players.Where(r => r.Player.Farm).ToList()) })
            {
                if (rows.Count == 0) continue;
                var mine = columns.ToList();
                mine[0] = Cells.Name<ContractRow>(r => r.Player, heading: title);
                tables.Add(sheet.Add(new DataTable<ContractRow>("contracts", mine, rows, r => r.Player.Id, (r, _) => Frame.OpenPlayer(r.Player.Id, tables.SelectMany(t => t.Shown).Select(x => x.Player.Id).ToList()), tall: 29), tables.Count > 0 ? "after" : ""));
                if (tables.Count == 1) Sums(sheet, page, columns);
            }
            DataTable<ContractRow>.Joined(tables);
            if (tables.Count == 0) return;
            tables[0].Lead();
            _sort = tables[0].SortNext;
            foreach (var (name, amount, until) in page.Dead) sheet.Text($"{name} is still paid {Words.Money(amount)} a season, to {Words.N(until + 1)}.", "dim");
        }

        /// <summary>What each season comes to, under the seasons.</summary>
        private void Sums(VisualElement sheet, ContractsPage page, IReadOnlyList<Column<ContractRow>> like)
        {
            var rows = new (string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)[]
            {
                ("Signed", y => Words.N(y.Signed), _ => ""), ("Salaries", y => y.Salaries > 0 ? Words.Money(y.Salaries) : "–", _ => ""), ("Paid to men who've left", y => y.Dead > 0 ? Words.Money(y.Dead) : "–", _ => ""),
                ("Offers out", y => y.Offered > 0 ? Words.Money(y.Offered) : "–", _ => ""), ("Cap", y => Words.Money(y.Cap), _ => ""), ("Cap room", y => Words.Money(y.Room), y => y.Room < 0 ? "strong down" : "strong"),
            };
            var before = like.TakeWhile(c => c.Title != Words.Season(page.Seasons[0])).Sum(c => c.Width);
            var columns = new List<Column<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)>> { new Column<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)> { Title = "", Width = before, Left = true, Text = r => r.Name, Class = _ => "strong" } };
            foreach (var y in page.Cap) columns.Add(new Column<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)> { Title = Words.Season(y.Season), Width = 98, Text = r => r.Of(y), Class = r => r.Style(y) });
            if (Team.Mine) columns.Add(new Column<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)> { Width = 226 });
            sheet.Add(new DataTable<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)>("cap", columns, rows, r => r.Name, tall: 29), "after headless");
        }

        // ------------------------------------------------------------------ who's coming up

        private void Prospects(VisualElement sheet, List<ProspectRow> all)
        {
            var tables = new List<DataTable<ProspectRow>>();
            foreach (var (title, rows) in new[] { ("Not signed yet", all.Where(p => p.Unsigned).ToList()), ($"{Team.Affiliate}, farm team", all.Where(p => !p.Unsigned).ToList()) })
            {
                if (rows.Count == 0) continue;
                var columns = new List<Column<ProspectRow>>
                {
                    Cells.Name<ProspectRow>(p => p.Player, heading: title), Cells.Pos<ProspectRow>(p => p.Player), Cells.Age<ProspectRow>(p => p.Player), Cells.Overall<ProspectRow>(p => p.Player), Cells.Potential<ProspectRow>(p => p.Player),
                    Cells.Written<ProspectRow>("Could be", "What your scouts see him becoming", p => p.Player.Projection, 190), Cells.Written<ProspectRow>("Style", "The kind of player he is", p => p.Player.Archetype, 130, 2),
                    Cells.Written<ProspectRow>("Playing for", "", p => $"{p.Club}, {p.LeagueName}", 190),
                    Cells.Number<ProspectRow>("GP", "Games played there", p => p.Gp, width: 50),
                    Cells.Number<ProspectRow>("G", "Goals, or a goalie's wins", p => p.Player.Goalie ? p.W : p.G, p => p.Player.Goalie ? $"{Words.N(p.W)} W" : Words.N(p.G), 52),
                    Cells.Number<ProspectRow>("A", "Assists", p => p.Player.Goalie ? 0 : p.A, p => p.Player.Goalie ? "" : Words.N(p.A), 50),
                    Cells.Number<ProspectRow>("P", "Points, or a goalie's save percentage", p => p.Player.Goalie ? p.SavePct ?? 0 : p.P, p => p.Player.Goalie ? Words.Pct(p.SavePct) : Words.N(p.P), 58, style: "strong"),
                    Cells.Written<ProspectRow>("Drafted", "", p => p.DraftSeason is double d ? $"{Words.N(d)}, round {Words.N(p.DraftRound ?? 0)}" : "–", 136, 1),
                    Cells.Salary<ProspectRow>(p => p.Player), Cells.Years<ProspectRow>(p => p.Player),
                };
                tables.Add(sheet.Add(new DataTable<ProspectRow>("prospects", columns, rows, p => p.Player.Id, (p, _) => Frame.OpenPlayer(p.Player.Id, tables.SelectMany(t => t.Shown).Select(x => x.Player.Id).ToList()), by: "OVR"), tables.Count > 0 ? "after" : ""));
            }
            DataTable<ProspectRow>.Joined(tables);
            if (tables.Count == 0)
            {
                sheet.Text("Nobody yet. The men you draft turn up here until they sign, and then on the farm.", "dim");
                return;
            }
            tables[0].Lead();
            _sort = tables[0].SortNext;
        }

        // ------------------------------------------------------------------ the season so far

        private static readonly Color White = new Color32(0xED, 0xEF, 0xF2, 255), Grey = new Color32(0xA2, 0xAA, 0xB5, 255), Yellow = new Color32(0xF0, 0xDC, 0x64, 255), Red = new Color32(0xF5, 0x90, 0x78, 255);

        private void Trends(VisualElement sheet, TrendsPage t)
        {
            var n = t.Points.Count;
            if (n < 2)
            {
                sheet.Text("Nothing to draw yet. Come back once you've played a couple of games.", "dim");
                return;
            }
            var all = sheet.Box("charts");
            void Chart(string title, string words, double lo, double hi, double step, Func<double, string> scale, params ChartLine[] lines)
            {
                var one = all.Box("chart-box");
                one.Text(title, "section");
                one.Text(words, "who-text");
                one.Add(new LineChart(lines, lo, hi, step, scale, "Game 1", $"Game {n}"));
            }
            string F(double? v, string format) => v?.ToString(format, CultureInfo.InvariantCulture) ?? "–";
            List<double?> Flat(double? v) => Enumerable.Repeat(v, n).ToList();
            (double Lo, double Hi, double Step) Scale(IEnumerable<double?> xs, double least, double step)
            {
                var known = xs.Where(x => x != null).Select(x => x!.Value).DefaultIfEmpty(0).ToList();
                var hi = Math.Max(least, Math.Ceiling(known.Max() / step) * step);
                return (0, hi, hi / step > 6 ? step * Math.Ceiling(hi / step / 5) : step);
            }

            // (The last to have played as many games may be a few behind us.)
            var last = t.InLine.FindLastIndex(x => x != null);
            var points = t.Points[n - 1]!.Value;
            var needed = last < 0 ? null : t.InLine[last];
            var behind = needed is double line ? t.Points[last]!.Value - line : (double?)null;
            var most = Scale(t.Points.Concat(t.Average).Concat(t.InLine), 10, 10);
            Chart("Points", behind is not double b ? "Against the league's average." : b == 0 ? "Level with the last play-off spot's pace." : $"{Words.N(Math.Abs(b))} {(b > 0 ? "ahead of" : "behind")} the last play-off spot's pace.", 0, most.Hi, most.Step, Words.N,
                new ChartLine { Name = "Average", At = t.Average, Colour = Grey, Dashed = true, Thick = 2 }, new ChartLine { Name = "Last one in", At = t.InLine, Colour = Yellow, Dashed = true, Thick = 3 },
                new ChartLine { Name = $"{(Team.Mine ? "You" : Team.Team.Abbr)}, {Words.N(points)}", At = t.Points, Colour = White });
            var goals = Scale(t.For.Concat(t.Against), 4, 1);
            Chart("Goals a game", "Over the last ten games.", 0, goals.Hi, goals.Step, Words.N,
                new ChartLine { Name = $"Against {F(t.Against[n - 1], "0.0")}", At = t.Against, Colour = Red, Thick = 3 }, new ChartLine { Name = $"For {F(t.For[n - 1], "0.0")}", At = t.For, Colour = White });
            var s = t.Season;
            var us = Team.Mine ? "You" : Team.Team.Abbr;
            var pp = Scale(t.PowerPlay.Append(t.LeaguePowerPlay), 40, 20);
            Chart(s.PpRank > 0 ? $"Power play, {Words.Place(s.PpRank)}" : "Power play", $"{Words.Some(s.Ppg, "goal")} on {Words.N(s.Ppo)}. The last ten games.", 0, pp.Hi, pp.Step, v => $"{Words.N(v)}%",
                new ChartLine { Name = "Average", At = Flat(t.LeaguePowerPlay), Colour = Grey, Dashed = true, Thick = 2 }, new ChartLine { Name = $"{us} {F(t.PowerPlay[n - 1], "0")}%", At = t.PowerPlay, Colour = White });
            var least = Math.Min(60, Math.Floor((t.PenaltyKill.Where(x => x != null).Select(x => x!.Value).DefaultIfEmpty(60).Min()) / 20) * 20);
            Chart(s.PkRank > 0 ? $"Penalty kill, {Words.Place(s.PkRank)}" : "Penalty kill", $"{Words.N(s.Ppga)} allowed on {Words.N(s.Tsh)}. The last ten games.", least, 100, 20, v => $"{Words.N(v)}%",
                new ChartLine { Name = "Average", At = Flat(t.LeaguePenaltyKill), Colour = Grey, Dashed = true, Thick = 2 }, new ChartLine { Name = $"{us} {F(t.PenaltyKill[n - 1], "0")}%", At = t.PenaltyKill, Colour = White });
        }

        // ------------------------------------------------------------------ the best it has had

        private void Records(VisualElement sheet, VisualElement side, RecordsPage page)
        {
            static Column<RecordRow> N(string title, string help, Func<RecordRow, double> of, int width = 58, string style = "", Func<RecordRow, string>? text = null) => Cells.Number(title, help, of, text, width, 0, style);
            Column<RecordRow> Name(IReadOnlyList<RecordRow> rows, string title, int width) => new Column<RecordRow>
            {
                Title = title, Width = width, Left = true,
                Draw = (cell, r) =>
                {
                    cell.Text($"{rows.ToList().IndexOf(r) + 1}", "cell-place");
                    cell.Text(r.Player.Name, "cell-name");
                    if (!r.Here) cell.Text(r.Gone ? "retired" : "left", "cell-small soft");
                },
            };
            void Open(RecordRow r)
            {
                if (r.Gone) Frame.Say($"{r.Player.Name} has retired.");
                else Frame.OpenPlayer(r.Player.Id, page.Skaters.Concat(page.Goalies).Where(x => !x.Gone).Select(x => x.Player.Id).ToList());
            }
            if (page.Skaters.Count == 0)
            {
                sheet.Text("Nobody has played for them yet.", "dim");
                return;
            }
            var all = sheet.Add(new DataTable<RecordRow>("records", new List<Column<RecordRow>>
            {
                Name(page.Skaters, "All-time scoring", 290), new Column<RecordRow> { Title = "Pos", Width = 56, Left = true, Text = r => r.Player.Pos }, N("Seasons", "", r => r.Seasons, 80), N("GP", "Games played", r => r.Gp), N("G", "Goals", r => r.G),
                N("A", "Assists", r => r.A), N("P", "Points", r => r.P, 58, "strong"), N("+/−", "Goals for less goals against at even strength", r => r.Pm, 60, "", r => Words.Signed(r.Pm)), N("PIM", "Penalty minutes", r => r.Pim), N("PPG", "Power-play goals", r => r.Ppg),
                N("GWG", "Game-winning goals", r => r.Gwg, 60), N("Shots", "Shots on goal", r => r.Sog, 68),
            }, page.Skaters, r => $"record {r.Player.Id}", (r, _) => Open(r)), "");
            all.Lead();
            _sort = all.SortNext;
            side.Add(new DataTable<RecordRow>("best seasons", new List<Column<RecordRow>>
            {
                Name(page.Best, "Best seasons", 230), new Column<RecordRow> { Title = "Season", Width = 84, Left = true, Text = r => Words.Season(r.Season) }, N("GP", "Games played", r => r.Gp, 48), N("G", "Goals", r => r.G, 48), N("A", "Assists", r => r.A, 48), N("P", "Points", r => r.P, 48, "strong"),
            }, page.Best, r => $"best {r.Player.Id} {Words.N(r.Season)}", (r, _) => Open(r)), "");
            if (page.Goalies.Count > 0)
                side.Add(new DataTable<RecordRow>("best goalies", new List<Column<RecordRow>>
                {
                    Name(page.Goalies, "Goalies", 230), N("GP", "Games played", r => r.Gp, 50), N("W", "Wins", r => r.W, 50, "strong"), N("SV%", "Save percentage", r => r.SavePct ?? 0, 60, "", r => Words.Pct(r.SavePct)),
                    N("GAA", "Goals against a game", r => -(r.Average ?? 99), 56, "", r => Words.Average(r.Average)), N("SO", "Shutouts", r => r.So, 44),
                }, page.Goalies, r => $"goalie {r.Player.Id}", (r, _) => Open(r)), "after");
            side.Text("The list fills up as seasons go by. Men who've left or retired stay on it.", "dim");
        }
    }
}
