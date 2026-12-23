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
        protected override Task<TeamPage> Read(ILeague league) => league.Team(Id);

        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));

        public void Show(int view)
        {
            if (view == _view) return;
            _view = view;
            Frame.Redraw();
        }

        internal override void Draw(VisualElement into)
        {
            Head(into.Box("team-head"));
            var bar = into.Box("team-bar");
            var views = bar.Box("segments");
            for (var i = 0; i < Views.Length; i++)
            {
                var k = i;
                views.Press(Views[i], () => Show(k), "segment" + (i == _view ? " on" : ""));
            }
            bar.Box("apart");
            var (up, down) = (Data.Players.Where(p => !p.Farm).ToList(), Data.Players.Where(p => p.Farm).ToList());
            var where = bar.Box("segments");
            where.Press($"Main roster {up.Count}", () => Send(false), "segment" + (_farm ? "" : " on"));
            where.Press($"{Data.Affiliate} {down.Count}", () => Send(true), "segment" + (_farm ? " on" : ""));

            var players = _farm ? down : up;
            var first = true;
            void Table(string title, Func<PlayerInfo, bool> who, bool goalies)
            {
                var rows = players.Where(who).OrderByDescending(p => p.Overall).ThenBy(p => p.LastName, StringComparer.Ordinal).ToList();
                if (rows.Count == 0) return;
                into.Text($"{title}  {rows.Count}", "section");
                var table = into.Add(new DataTable<PlayerInfo>($"players {goalies} {_view}", Columns(_view, goalies, _farm), rows, p => p.Id, (p, all) => Frame.OpenPlayer(p.Id, all.Select(x => x.Id).ToList())), "");
                if (first) table.Lead();
                first = false;
            }
            Table("FORWARDS", p => p.Pos is not ("D" or "G"), false);
            Table("DEFENCE", p => p.Pos == "D", false);
            Table("GOALIES", p => p.Goalie, true);
            if (first) into.Text("Nobody here.", "dim");
        }

        private void Send(bool farm)
        {
            if (_farm == farm) return;
            _farm = farm;
            Frame.Redraw();
        }

        private void Head(VisualElement head)
        {
            var (t, r) = (Data.Team, Data.Record);
            head.style.borderLeftColor = LeagueView.Paint(t);
            // The logo again, large and faint, behind.
            head.Logo(t, "crest-ghost");
            head.Logo(t, "crest-team");
            var words = head.Box("team-words");
            words.Text(t.City, "hero-city");
            words.Text(t.Name.ToUpperInvariant(), "team-title");
            words.Text($"{Words.Place(r.DivisionRank)} in the {t.Division} Division  ·  {t.Conference}ern Conference", "dim");
            var facts = head.Box("facts team-facts");
            HomeScreen.Fact(facts, Words.Record(r), "Record");
            HomeScreen.Fact(facts, Words.N(r.Pts), "Points");
            HomeScreen.Fact(facts, $"{Words.N(r.Gf)}-{Words.N(r.Ga)}", "Goals");
            HomeScreen.Fact(facts, Data.Rating.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), "Lineup rating");
            HomeScreen.Fact(facts, $"{Data.Active}/{Data.ActiveMax}", "Healthy roster");
            var cap = head.Box("cap-room");
            var over = Data.Payroll > Data.SalaryCap;
            cap.Text($"{Words.Money(Data.Payroll)} of {Words.Money(Data.SalaryCap)}", "cap-words");
            var bar = cap.Box("bar tall");
            var fill = bar.Box("bar-fill");
            fill.style.width = Length.Percent(Mathf.Clamp01((float)(Data.Payroll / Data.SalaryCap)) * 100);
            fill.style.backgroundColor = over ? new Color(0.9f, 0.28f, 0.3f) : LeagueView.Paint(t);
            cap.Text(over ? $"{Words.Money(Data.Payroll - Data.SalaryCap)} over the cap" : $"{Words.Money(Data.SalaryCap - Data.Payroll)} cap room", over ? "tone-bad" : "dim");
            if (Data.Mine || Frame.Overview!.MyTeam != null) return;
            head.Press("Manage this team", () => Frame.Do(Frame.League.ClaimTeam(Id), () => Frame.Tab("Home")), "button main first");
        }

        // ------------------------------------------------------------------ the columns

        private static Column<PlayerInfo> Name => new Column<PlayerInfo>
        {
            Title = "Name", Width = 250, Wide = true, ByName = p => $"{p.LastName} {p.FirstName}",
            Draw = (cell, p) =>
            {
                cell.Text(p.Name, "cell-name");
                foreach (var t in p.Traits)
                {
                    var mark = cell.Add(new VisualElement { tooltip = $"{t.TierName} {t.Label}. {t.Help}" }, $"trait tier-{t.Tier}");
                    mark.pickingMode = PickingMode.Position;
                }
                if (p.Injury != null) cell.Add(new Label(p.DayToDay ? "DTD" : $"OUT {Words.N(p.DaysOut)}d") { tooltip = $"{p.Injury}. {Words.Out(p)}." }, "tag hurt");
                if (p.OnWaivers) cell.Text("WAIVERS", "tag");
            },
        };

        private static Column<PlayerInfo> Number(string title, string help, Func<PlayerInfo, double> by, Func<PlayerInfo, string>? text = null, int width = 66, int spare = 0, Func<PlayerInfo, string>? style = null) =>
            new Column<PlayerInfo> { Title = title, Help = help, Width = width, By = by, Text = text ?? (p => Words.N(by(p))), Spare = spare, Class = style };

        private static readonly string[] Order = { "C", "LW", "RW", "D", "G" };
        private static Column<PlayerInfo> Pos => new Column<PlayerInfo> { Title = "Pos", Help = "Every position he plays, his best first", Width = 104, Left = true, ByName = p => $"{Array.IndexOf(Order, p.Pos)}{p.Positions}", Text = p => p.Positions };
        private static Column<PlayerInfo> Age => Number("Age", "", p => p.Age);

        private static Column<PlayerInfo> Overall => new Column<PlayerInfo>
        {
            Title = "OVR", Help = "Overall rating, and how it has changed since last season", Width = 96, By = p => p.Overall,
            Draw = (cell, p) =>
            {
                cell.AddToClassList("end");
                if (p.Change is double c && c != 0) cell.Text(Words.Signed(c), "change " + (c > 0 ? "tone-good" : "tone-bad"));
                cell.Text(Words.N(p.Overall), "pill " + Words.Tone(p.Overall));
            },
        };

        /// <summary>The columns of a view, for skaters or for goalies. At a glance, a farm player's games are the farm team's.</summary>
        internal static List<Column<PlayerInfo>> Columns(int view, bool goalies, bool farm = false)
        {
            const double none = double.NegativeInfinity;
            var c = new List<Column<PlayerInfo>> { Name, Pos };
            switch (view)
            {
                case 0:
                    c.Add(Age);
                    c.Add(new Column<PlayerInfo> { Title = "Style", Help = "The kind of player he is", Width = 160, Left = true, ByName = p => p.Archetype, Text = p => p.Archetype, Class = _ => "soft", Spare = 3 });
                    c.Add(new Column<PlayerInfo> { Title = "Size", Help = "Height and weight", Width = 128, By = p => p.Height * 1000 + p.Weight, Text = p => $"{Words.Height(p.Height)}  {Words.N(p.Weight)}", Class = _ => "soft", Spare = 5 });
                    c.Add(Overall);
                    c.Add(new Column<PlayerInfo>
                    {
                        Title = "Potential", Help = "How good your scouts think he can become", Width = 244, Left = true, By = p => -"A+A A-B+B B-C+C C-D F ".IndexOf(p.Grade.PadRight(2), StringComparison.Ordinal),
                        Draw = (cell, p) =>
                        {
                            cell.Text(p.Grade, "grade " + Words.GradeTone(p.Grade));
                            cell.Text(p.Projection, "soft small");
                        },
                    });
                    c.Add(new Column<PlayerInfo>
                    {
                        Title = "Trade value", Help = "What he'd be worth to other teams, out of 100", Width = 130, Left = true, By = p => p.TradeValue, Spare = 4,
                        Draw = (cell, p) =>
                        {
                            var bar = cell.Box("bar meter");
                            var fill = bar.Box("bar-fill " + (p.TradeValue >= 65 ? "fill-top" : p.TradeValue >= 40 ? "fill-good" : p.TradeValue >= 20 ? "fill-fair" : "fill-low"));
                            fill.style.width = Length.Percent((float)p.TradeValue);
                        },
                    });
                    if (farm)
                    {
                        c.Add(Number("GP", "Games for the farm team", p => p.MinorGames, spare: 1));
                        if (goalies) c.Add(new Column<PlayerInfo> { Title = "", Width = 198 });
                        else
                        {
                            c.Add(Number("G", "Goals for the farm team", p => p.MinorGoals, spare: 1));
                            c.Add(Number("A", "Assists for the farm team", p => p.MinorAssists, spare: 1));
                            c.Add(Number("P", "Points for the farm team", p => p.MinorGoals + p.MinorAssists, style: _ => "strong"));
                        }
                    }
                    else if (goalies)
                    {
                        c.Add(Number("GP", "Games played", p => p.GoalieStats?.Gp ?? 0, spare: 2));
                        c.Add(Number("W", "Wins", p => p.GoalieStats?.W ?? 0, spare: 1));
                        c.Add(Number("SV%", "Save percentage", p => p.GoalieStats?.SavePct ?? none, p => Words.Pct(p.GoalieStats?.SavePct), 198, 1));
                    }
                    else
                    {
                        c.Add(Number("GP", "Games played", p => p.Skater?.Gp ?? 0, spare: 2));
                        c.Add(Number("G", "Goals", p => p.Skater?.G ?? 0, spare: 1));
                        c.Add(Number("A", "Assists", p => p.Skater?.A ?? 0, spare: 1));
                        c.Add(Number("P", "Points", p => p.Skater?.P ?? 0, style: _ => "strong"));
                        c.Add(Number("+/−", "Goals for less goals against at even strength", p => p.Skater?.Pm ?? 0, p => Words.Signed(p.Skater?.Pm ?? 0), spare: 3));
                    }
                    c.Add(Number("Salary", "Salary a year", p => p.Salary ?? 0, p => p.Salary is double s ? Words.Money(s) : "–", 104));
                    break;
                case 1 when goalies:
                    c.Add(Number("GP", "Games played", p => p.GoalieStats?.Gp ?? 0));
                    c.Add(Number("W", "Wins", p => p.GoalieStats?.W ?? 0));
                    c.Add(Number("L", "Losses", p => p.GoalieStats?.L ?? 0));
                    c.Add(Number("OTL", "Losses in overtime or a shootout", p => p.GoalieStats?.Otl ?? 0));
                    c.Add(Number("SV%", "Save percentage", p => p.GoalieStats?.SavePct ?? none, p => Words.Pct(p.GoalieStats?.SavePct), 90, style: _ => "strong"));
                    c.Add(Number("GAA", "Goals against a game", p => -(p.GoalieStats?.Average ?? 99), p => Words.Average(p.GoalieStats?.Average), 90));
                    c.Add(Number("SO", "Shutouts", p => p.GoalieStats?.So ?? 0));
                    c.Add(Number("SA", "Shots against", p => p.GoalieStats?.Sa ?? 0, width: 90, spare: 1));
                    break;
                case 1:
                    c.Add(Number("GP", "Games played", p => p.Skater?.Gp ?? 0));
                    c.Add(Number("G", "Goals", p => p.Skater?.G ?? 0));
                    c.Add(Number("A", "Assists", p => p.Skater?.A ?? 0));
                    c.Add(Number("P", "Points", p => p.Skater?.P ?? 0, style: _ => "strong"));
                    c.Add(Number("+/−", "Goals for less goals against at even strength", p => p.Skater?.Pm ?? 0, p => Words.Signed(p.Skater?.Pm ?? 0)));
                    c.Add(Number("PIM", "Penalty minutes", p => p.Skater?.Pim ?? 0, spare: 2));
                    c.Add(Number("SOG", "Shots on goal", p => p.Skater?.Sog ?? 0));
                    c.Add(Number("SH%", "How many of his shots go in", p => p.Skater is { Sog: > 0 } s ? s.G / s.Sog : none, p => p.Skater is { Sog: > 0 } s ? $"{s.G / s.Sog * 100:0.0}" : "–", 74, 4));
                    c.Add(Number("PPG", "Power-play goals", p => p.Skater?.Ppg ?? 0));
                    c.Add(Number("PPA", "Power-play assists", p => p.Skater?.Ppa ?? 0, spare: 5));
                    c.Add(Number("SHG", "Short-handed goals", p => p.Skater?.Shg ?? 0, spare: 7));
                    c.Add(Number("GWG", "Game-winning goals", p => p.Skater?.Gwg ?? 0, spare: 6));
                    c.Add(Number("HIT", "Hits", p => p.Skater?.Hits ?? 0, spare: 1));
                    c.Add(Number("BLK", "Shots blocked", p => p.Skater?.Blk ?? 0, spare: 1));
                    c.Add(Number("FO%", "Faceoffs won", p => p.Skater is { } s && s.Fow + s.Fol > 0 ? s.Fow / (s.Fow + s.Fol) : none, p => p.Skater is { } s && s.Fow + s.Fol >= 10 ? $"{s.Fow / (s.Fow + s.Fol) * 100:0}" : "–", 74, 3));
                    c.Add(Number("TOI", "Ice time a game", p => p.Skater?.PerGame ?? 0, p => Words.Time(p.Skater?.PerGame ?? 0), 90));
                    break;
                case 2:
                    c.Add(Overall);
                    var (names, longer) = goalies ? (Words.GoalieShort, Words.GoalieLong) : (Words.SkaterShort, Words.SkaterLong);
                    for (var i = 0; i < names.Length; i++)
                    {
                        var k = i;
                        c.Add(Number(names[i], longer[i], p => p.Ratings[k], width: 84, style: p => Words.Tone(p.Ratings[k])));
                    }
                    c.Add(new Column<PlayerInfo> { Title = "Coaching", Help = "How well he takes to being coached", Width = 190, Left = true, ByName = p => p.Coachability, Text = p => p.Coachability, Class = _ => "soft", Spare = 1 });
                    break;
                default:
                    c.Add(Age);
                    c.Add(Overall);
                    c.Add(Number("Salary", "Salary a year", p => p.Salary ?? 0, p => p.Salary is double s ? Words.Money(s) : "–", 130, style: _ => "strong"));
                    c.Add(Number("Years", "Seasons left, with this one", p => p.YearsLeft, width: 90));
                    c.Add(new Column<PlayerInfo> { Title = "Then", Help = "What he is when it ends: a restricted free agent's team can match any offer", Width = 170, Left = true, ByName = p => p.ExpiresAs, Text = p => p.ExpiresAs == "UFA" ? "Unrestricted" : p.ExpiresAs == "RFA" ? "Restricted" : "–", Class = _ => "soft" });
                    c.Add(new Column<PlayerInfo> { Title = "Kind", Width = 150, Left = true, ByName = Kind, Text = Kind, Class = _ => "soft", Spare = 1 });
                    c.Add(Number("Next deal", "A new contract already agreed", p => p.NextSalary ?? 0, p => p.NextSalary is double s ? $"{Words.Money(s)} x {Words.N(p.NextYears)}" : "", 170, 2));
                    break;
            }
            return c;
        }

        private static string Kind(PlayerInfo p) => p.Salary == null ? "Unsigned" : p.EntryLevel ? "Entry level" : p.TwoWay ? "Two-way" : "One-way";
    }
}
