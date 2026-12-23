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
    /// <summary>A team and its players: yours, or any other. One table looked at four ways, and the farm team behind a button.</summary>
    public sealed class TeamScreen : LeaguePage<TeamPage>
    {
        public static readonly string[] Views = { "Overview", "Season", "Ratings", "Contracts" };
        private static int _view;
        private bool _farm;

        public readonly string Id;
        public TeamScreen(string id) => Id = id;

        public override string Title => Data == null ? "Team" : Data.Mine ? "My team" : $"{Data.Team.City} {Data.Team.Name}";
        public override string Tab => Id == Frame.Overview?.MyTeam?.Id ? "My team" : "";
        public override bool Turns => true;
        public override bool Sorts => true;
        public override string Press => "Player page";
        protected override Task<TeamPage> Read(ILeague league) => league.Team(Id);

        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override void Sort(int by) => _tables.FirstOrDefault()?.SortNext(by);

        public void Show(int view)
        {
            if (view == _view) return;
            _view = view;
            Frame.Redraw();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                yield return (Words.Record(Data.Record), $"{Words.Place(Data.Record.DivisionRank)} in the {Data.Team.Division}", false);
                var room = Data.SalaryCap - Data.Payroll;
                yield return room >= 0 ? (Words.Money(room), "cap room", false) : (Words.Money(-room), "over the cap", true);
                var hurt = Data.Players.Count(p => p.Injury != null && !p.Farm);
                if (hurt > 0) yield return (Words.N(hurt), "hurt", false);
            }
        }

        public override RoomView? Room
        {
            get
            {
                var numbers = Numbers.Of(Data.Players);
                var men = Data.Players.Where(p => !p.Farm).OrderBy(p => p.Goalie ? 2 : p.Pos == "D" ? 1 : 0).ThenByDescending(p => p.Overall).ThenBy(p => p.Id, StringComparer.Ordinal).Select(p => (p.LastName, Words.N(numbers[p.Id]))).ToList();
                var next = Data.Upcoming.Count > 0 && Frame.Overview!.Phase != "offseason" ? Data.Upcoming[0] : null;
                return new RoomView { From = "team", Team = Data.Team, Men = men, Next = next == null ? null : next.Home.Id == Id ? next.Away : next.Home, When = next == null ? "" : Words.When(Frame.Overview!, next.Day) };
            }
        }

        private readonly List<DataTable<PlayerInfo>> _tables = new List<DataTable<PlayerInfo>>();

        internal override void Draw(VisualElement into)
        {
            var sheet = into.Box("roster");
            var bar = sheet.Box("roster-bar");
            if (Device.Pad) bar.Cap(PadKeys.LT);
            for (var i = 0; i < Views.Length; i++)
            {
                var k = i;
                bar.Press(Views[i], () => Show(k), "view" + (i == _view ? " on" : "")).focusable = !Device.Pad;
            }
            if (Device.Pad) bar.Cap(PadKeys.RT);
            bar.Box("apart");
            if (!Data.Mine && Frame.Overview!.MyTeam == null) bar.Press("Manage this team", () => Frame.Do(Frame.League.ClaimTeam(Id), () => Frame.Tab("Home")), "solid first");
            var (up, down) = (Data.Players.Where(p => !p.Farm).ToList(), Data.Players.Where(p => p.Farm).ToList());
            bar.Press($"Main roster {up.Count}", () => Send(false), "view" + (_farm ? "" : " on"));
            bar.Press($"{Data.Affiliate} {down.Count}", () => Send(true), "view" + (_farm ? " on" : ""));

            var players = _farm ? down : up;
            var numbers = Numbers.Of(Data.Players);
            _tables.Clear();
            var groups = new (string Title, Func<PlayerInfo, bool> Who, bool Goalies)[] { ("Forwards", p => p.Pos is not ("D" or "G"), false), ("Defence", p => p.Pos == "D", false), ("Goalies", p => p.Goalie, true) }
                .Select(g => (g.Title, g.Goalies, Rows: players.Where(g.Who).OrderByDescending(p => p.Overall).ThenBy(p => p.LastName, StringComparer.Ordinal).ToList())).Where(g => g.Rows.Count > 0).ToList();
            // Everyone's on one screen if he can be: a full team's rows are a little lower.
            var tall = Mathf.Clamp(Mathf.Floor(774f / (players.Count + groups.Count)), 26, 29);
            foreach (var (title, goalies, rows) in groups)
            {
                var columns = Columns(_view, goalies, _farm, numbers);
                columns.Find(c => c.Title == "Name").Heading = $"{title} {rows.Count}";
                _tables.Add(sheet.Add(new DataTable<PlayerInfo>($"players {_view}", columns, rows, p => p.Id, (p, _) => Open(p), by: "OVR", tall: tall), ""));
            }
            DataTable<PlayerInfo>.Joined(_tables);
            if (_tables.Count > 0) _tables[0].Lead();
            else sheet.Text("Nobody here.", "dim");
        }

        /// <summary>His card, and from it everyone on the page in the order they're in.</summary>
        private void Open(PlayerInfo p) => Frame.OpenPlayer(p.Id, _tables.SelectMany(t => t.Shown).Select(x => x.Id).ToList());

        private void Send(bool farm)
        {
            if (_farm == farm) return;
            _farm = farm;
            Frame.Redraw();
        }

        // ------------------------------------------------------------------ the columns

        private const double None = double.NegativeInfinity;

        private static Column<PlayerInfo> Name => new Column<PlayerInfo>
        {
            Title = "Name", Width = 270, Left = true, ByName = p => $"{p.LastName} {p.FirstName}",
            Draw = (cell, p) =>
            {
                cell.Text(p.Name, "cell-name");
                if (p.Injury != null) cell.Add(new Label(Words.Out(p)) { tooltip = $"{p.Injury}. {Words.Out(p)}." }, "cell-note");
                if (p.OnWaivers) cell.Text("On waivers", "cell-note");
            },
        };

        private static Column<PlayerInfo> Number(string title, string help, Func<PlayerInfo, double> by, Func<PlayerInfo, string>? text = null, int width = 64, int spare = 0, Func<PlayerInfo, string>? style = null) =>
            new Column<PlayerInfo> { Title = title, Help = help, Width = width, By = by, Text = text ?? (p => Words.N(by(p))), Spare = spare, Class = style };

        private static Column<PlayerInfo> Written(string title, string help, Func<PlayerInfo, string> by, int width, int spare = 0, Func<PlayerInfo, string>? style = null) =>
            new Column<PlayerInfo> { Title = title, Help = help, Width = width, Left = true, ByName = by, Text = by, Spare = spare, Class = style };

        private static readonly string[] Order = { "C", "LW", "RW", "D", "G" };
        private static string Strong(PlayerInfo _) => "strong";

        /// <summary>The columns of a view, for skaters or for goalies: as wide in the same places. A farm player's games are the farm team's.</summary>
        internal static List<Column<PlayerInfo>> Columns(int view, bool goalies, bool farm = false, IReadOnlyDictionary<string, int>? numbers = null)
        {
            double Worn(PlayerInfo p) => numbers != null && numbers.TryGetValue(p.Id, out var n) ? n : 0;
            var c = new List<Column<PlayerInfo>>
            {
                Number("#", "", p => -Worn(p), p => Words.N(Worn(p)), 46),
                Name,
                new Column<PlayerInfo> { Title = "Pos", Help = "Every position he plays, his best first", Width = 96, Left = true, ByName = p => $"{Array.IndexOf(Order, p.Pos)}{p.Positions}", Text = p => p.Positions },
                Number("Age", "", p => p.Age, width: 58),
            };
            var overall = Number("OVR", "Overall rating", p => p.Overall, width: 78, style: Strong);
            var potential = Number("Pot", "How good your scouts think he can become", p => -"A+A A-B+B B-C+C C-D F ".IndexOf(p.Grade.PadRight(2), StringComparison.Ordinal), p => p.Grade, 62);
            string Pay(PlayerInfo p) => p.Salary is double s ? Words.Money(s) : "–";
            string Last(PlayerInfo p) => p.YearsLeft == 1 ? "warn" : "";
            switch (view)
            {
                case 0:
                    c.Add(Written("Style", "The kind of player he is", p => p.Archetype, 150, 3));
                    c.Add(new Column<PlayerInfo> { Title = "Size", Help = "Height and weight", Width = 104, By = p => p.Height * 1000 + p.Weight, Text = p => $"{Words.Height(p.Height)} {Words.N(p.Weight)}", Spare = 5 });
                    c.Add(overall);
                    c.Add(potential);
                    if (farm)
                    {
                        c.Add(Number("GP", "Games for the farm team", p => p.MinorGames, spare: 1));
                        c.Add(goalies ? new Column<PlayerInfo> { Width = 64, Spare = 1 } : Number("G", "Goals for the farm team", p => p.MinorGoals, spare: 1));
                        c.Add(goalies ? new Column<PlayerInfo> { Width = 64, Spare = 1 } : Number("A", "Assists for the farm team", p => p.MinorAssists, spare: 1));
                        c.Add(goalies ? new Column<PlayerInfo> { Width = 64 } : Number("P", "Points for the farm team", p => p.MinorGoals + p.MinorAssists, style: Strong));
                    }
                    else if (goalies)
                    {
                        c.Add(Number("GP", "Games played", p => p.GoalieStats?.Gp ?? 0, spare: 2));
                        c.Add(Number("W", "Wins", p => p.GoalieStats?.W ?? 0, spare: 1));
                        c.Add(Number("L", "Losses, not counting overtime's", p => p.GoalieStats?.L ?? 0, spare: 1));
                        c.Add(Number("SV%", "Save percentage", p => p.GoalieStats?.SavePct ?? None, p => Words.Pct(p.GoalieStats?.SavePct), style: Strong));
                        c.Add(Number("GAA", "Goals against a game", p => -(p.GoalieStats?.Average ?? 99), p => Words.Average(p.GoalieStats?.Average), spare: 4));
                        c.Add(Number("Shots", "Shots against", p => p.GoalieStats?.Sa ?? 0, width: 80, spare: 6));
                        c.Add(Number("Ice time", "Ice time a game", p => p.GoalieStats is { Gp: > 0 } g ? g.Toi / g.Gp : 0, p => Words.Time(p.GoalieStats is { Gp: > 0 } g ? g.Toi / g.Gp : 0), 92, 6));
                    }
                    else
                    {
                        c.Add(Number("GP", "Games played", p => p.Skater?.Gp ?? 0, spare: 2));
                        c.Add(Number("G", "Goals", p => p.Skater?.G ?? 0, spare: 1));
                        c.Add(Number("A", "Assists", p => p.Skater?.A ?? 0, spare: 1));
                        c.Add(Number("P", "Points", p => p.Skater?.P ?? 0, style: Strong));
                        c.Add(Number("+/−", "Goals for less goals against at even strength", p => p.Skater?.Pm ?? 0, p => Words.Signed(p.Skater?.Pm ?? 0), spare: 4));
                        c.Add(Number("Shots", "Shots on goal", p => p.Skater?.Sog ?? 0, width: 80, spare: 6));
                        c.Add(Number("Ice time", "Ice time a game", p => p.Skater?.PerGame ?? 0, p => Words.Time(p.Skater?.PerGame ?? 0), 92, 6));
                    }
                    c.Add(Number("Salary", "Salary a year", p => p.Salary ?? 0, Pay, 104));
                    c.Add(Number("Years", "Seasons left, with this one", p => p.YearsLeft, width: 72, spare: 3, style: Last));
                    break;
                case 1 when goalies:
                    c.Add(Number("GP", "Games played", p => p.GoalieStats?.Gp ?? 0));
                    c.Add(Number("W", "Wins", p => p.GoalieStats?.W ?? 0));
                    c.Add(Number("L", "Losses, not counting overtime's", p => p.GoalieStats?.L ?? 0));
                    c.Add(Number("OTL", "Losses in overtime or a shootout", p => p.GoalieStats?.Otl ?? 0));
                    c.Add(Number("SV%", "Save percentage", p => p.GoalieStats?.SavePct ?? None, p => Words.Pct(p.GoalieStats?.SavePct), style: Strong));
                    c.Add(Number("GAA", "Goals against a game", p => -(p.GoalieStats?.Average ?? 99), p => Words.Average(p.GoalieStats?.Average), spare: 2));
                    c.Add(Number("Shots", "Shots against", p => p.GoalieStats?.Sa ?? 0, width: 80));
                    c.Add(Number("SO", "Shutouts", p => p.GoalieStats?.So ?? 0, width: 70, spare: 4));
                    foreach (var (width, spare) in new[] { (64, 0), (64, 5), (64, 7), (68, 6), (68, 1), (74, 1), (70, 3), (92, 0) }) c.Add(new Column<PlayerInfo> { Width = width, Spare = spare });
                    break;
                case 1:
                    c.Add(Number("GP", "Games played", p => p.Skater?.Gp ?? 0));
                    c.Add(Number("G", "Goals", p => p.Skater?.G ?? 0));
                    c.Add(Number("A", "Assists", p => p.Skater?.A ?? 0));
                    c.Add(Number("P", "Points", p => p.Skater?.P ?? 0, style: Strong));
                    c.Add(Number("+/−", "Goals for less goals against at even strength", p => p.Skater?.Pm ?? 0, p => Words.Signed(p.Skater?.Pm ?? 0)));
                    c.Add(Number("PIM", "Penalty minutes", p => p.Skater?.Pim ?? 0, spare: 2));
                    c.Add(Number("Shots", "Shots on goal", p => p.Skater?.Sog ?? 0, width: 80));
                    c.Add(Number("Sh%", "How many of his shots go in", p => p.Skater is { Sog: > 0 } s ? s.G / s.Sog : None, p => p.Skater is { Sog: > 0 } s ? $"{s.G / s.Sog * 100:0.0}" : "–", 70, 4));
                    c.Add(Number("PPG", "Power-play goals", p => p.Skater?.Ppg ?? 0));
                    c.Add(Number("PPA", "Power-play assists", p => p.Skater?.Ppa ?? 0, spare: 5));
                    c.Add(Number("SHG", "Short-handed goals", p => p.Skater?.Shg ?? 0, spare: 7));
                    c.Add(Number("GWG", "Game-winning goals", p => p.Skater?.Gwg ?? 0, width: 68, spare: 6));
                    c.Add(Number("Hits", "", p => p.Skater?.Hits ?? 0, width: 68, spare: 1));
                    c.Add(Number("Blocks", "Shots blocked", p => p.Skater?.Blk ?? 0, width: 74, spare: 1));
                    c.Add(Number("FO%", "Faceoffs won", p => p.Skater is { } s && s.Fow + s.Fol > 0 ? s.Fow / (s.Fow + s.Fol) : None, p => p.Skater is { } s && s.Fow + s.Fol >= 10 ? $"{s.Fow / (s.Fow + s.Fol) * 100:0}" : "–", 70, 3));
                    c.Add(Number("Ice time", "Ice time a game", p => p.Skater?.PerGame ?? 0, p => Words.Time(p.Skater?.PerGame ?? 0), 92));
                    break;
                case 2:
                    c.Add(overall);
                    var (names, longer) = goalies ? (Words.GoalieHeads, Words.GoalieLong) : (Words.SkaterHeads, Words.SkaterLong);
                    for (var i = 0; i < Words.SkaterHeads.Length; i++)
                    {
                        var k = i;
                        c.Add(i < names.Length ? Number(names[i], longer[i], p => p.Ratings[k], width: 88) : new Column<PlayerInfo> { Width = 88 });
                    }
                    c.Add(potential);
                    c.Add(Number("Change", "How his overall has changed since last season", p => p.Change ?? 0, p => p.Change is double d ? Words.Signed(d) : "–", 80, 2));
                    c.Add(Written("Coaching", "How well he takes to being coached", p => p.Coachability, 120, 1));
                    break;
                default:
                    c.Add(overall);
                    c.Add(potential);
                    c.Add(Number("Salary", "Salary a year", p => p.Salary ?? 0, Pay, 116, style: Strong));
                    c.Add(Number("Years", "Seasons left, with this one", p => p.YearsLeft, width: 84, style: Last));
                    c.Add(Written("Then", "What he is when it ends: a restricted free agent's team can match any offer", p => p.ExpiresAs == "UFA" ? "Unrestricted" : p.ExpiresAs == "RFA" ? "Restricted" : "–", 140));
                    c.Add(Written("Kind", "", Kind, 120, 1));
                    c.Add(Number("Next deal", "A new contract already agreed", p => p.NextSalary ?? 0, p => p.NextSalary is double s ? $"{Words.Money(s)} for {Words.N(p.NextYears)}" : "", 150, 2));
                    c.Add(Number("Trade value", "What he'd be worth to other teams, out of 100", p => p.TradeValue, width: 116, spare: 3));
                    break;
            }
            return c;
        }

        private static string Kind(PlayerInfo p) => p.Salary == null ? "Unsigned" : p.EntryLevel ? "Entry level" : p.TwoWay ? "Two-way" : "One-way";
    }
}
