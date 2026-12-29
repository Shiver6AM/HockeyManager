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

    /// <summary>
    /// A team: yours, or any other. The website's team page: everyone on it with what can be done about him in his row, their
    /// contracts, who's coming up, how the season has gone, its games, and the best it has had.
    /// </summary>
    public sealed class TeamScreen : LeaguePage<TeamData>
    {
        private const string Men = "Overview", Year = "Season", Rated = "Ratings", Deals = "Contracts", Lined = "Lines", Coming = "Prospects", Going = "Trends", Games = "Schedule", Best = "Records";
        /// <summary>One's own lines have a page of their own.</summary>
        private static readonly string[] Ours = { Men, Year, Rated, Deals, Coming, Going, Games, Best }, Theirs = { Men, Year, Rated, Deals, Lined, Coming, Going, Games, Best };
        private static string _open = Men;
        /// <summary>Only those whose deals run out.</summary>
        private static bool _ending;

        private bool Own => Data?.Page.Mine ?? Id == Frame.Overview?.MyTeam?.Id;
        private string[] Views => Own ? Ours : Theirs;
        /// <summary>The view that's open. (One's own team hasn't got them all.)</summary>
        private string View => Array.IndexOf(Views, _open) >= 0 ? _open : Men;
        /// <summary>Which season's numbers the players are shown with: null for this one, 0 for all of them together.</summary>
        private double? _numbers;
        /// <summary>The whole list of scorers.</summary>
        private bool _everyone;

        public readonly string Id;
        public TeamScreen(string id) => Id = id;

        private TeamPage Team => Data.Page;
        public override string Title => Data == null ? "Team" : Team.Mine ? "My team" : $"{Team.Team.City} {Team.Team.Name}";
        public override string Tab => Id == Frame.Overview?.MyTeam?.Id ? "My team" : "";
        public override bool Turns => true;
        public override bool Sorts => _sort != null;
        public override string Press => View switch { Going => "Select", Games => "Open the game", _ => "Player page" };
        private Action<int>? _sort;
        /// <summary>Our own has a place on the rail.</summary>
        public override string? Option => Data is { Page: { Mine: false } } ? "Their staff" : null;
        public override void Opt()
        {
            if (Option != null) Frame.Go(new StaffScreen(Id));
        }

        protected override async Task<TeamData> Read(ILeague league)
        {
            var d = new TeamData { Page = await league.Team(Id).ConfigureAwait(false) };
            if (_open == Deals) d.Contracts = await league.TeamContracts(Id).ConfigureAwait(false);
            if (_open == Coming) d.Prospects = await league.TeamProspects(Id).ConfigureAwait(false);
            if (_open == Going) d.Trends = await league.TeamTrends(Id).ConfigureAwait(false);
            if (_open == Best) d.Records = await league.TeamRecords(Id).ConfigureAwait(false);
            return d;
        }

        public override void Turn(int by) => Show(Mathf.Clamp(Array.IndexOf(Views, View) + by, 0, Views.Length - 1));
        public override void Sort(int by) => _sort?.Invoke(by);

        public void Show(int view)
        {
            if (Views[view] == View) return;
            _open = Views[view];
            At = null;
            Scroll = Vector2.zero;
            if (View is Deals or Coming or Going or Best) Frame.Again();
            else Frame.Reframe();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                yield return (Words.Record(Team.Record), $"{Words.Some(Team.Record.Pts, "point")}, {Words.Place(Team.Record.Rank)} of {Frame.Overview!.Teams.Count}, {Words.Place(Team.Record.DivisionRank)} in the {Team.Team.Division}", false);
                switch (View)
                {
                    case Coming when Data.Prospects is { } all:
                        yield return (Words.N(all.Count(p => p.Unsigned)), "prospects", false);
                        yield return (Words.N(all.Count(p => !p.Unsigned)), "on the farm", false);
                        break;
                    case Going:
                        yield return (Words.Signed(Team.Record.Gf - Team.Record.Ga), "goals", false);
                        if (Team.Record.Gp > 0 && Data.Trends is { } t) yield return ($"{Words.N(Team.Record.Pts / Team.Record.Gp * t.Games)}-point", "pace", false);
                        break;
                    case Best when Data.Records is { } r:
                        yield return r.Since == Frame.Overview!.Season ? ("First", "season", false) : ($"Since {Words.Season(r.Since)}", "", false);
                        break;
                    default:
                        foreach (var fact in CapWords.Facts(Team.Cap, Team.NextCap)) yield return fact;
                        yield return (Team.Rating.ToString("0.0", CultureInfo.InvariantCulture), $"lineup, {Words.Place(Team.RatingRank)}", false);
                        if (Team.Players.Count(p => p.Injury != null && !p.Farm) is var hurt && hurt > 0) yield return (Words.N(hurt), "hurt", false);
                        break;
                }
            }
        }

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster");
            var bar = sheet.Views(Views, Array.IndexOf(Views, View), Show);
            if (View is Men or Year) bar.Press($"Stats: {Numbers(_numbers)}", ChooseNumbers, "solid").name = "which stats";
            if (View is Men or Year or Rated) bar.Press(_filtering ? "Everyone" : "Filter", () =>
            {
                (_filtering, _filters) = (!_filtering, new PlayerFilters());
                Frame.Redraw();
            }, "solid").name = "filter";
            if (View == Deals) bar.Press(_ending ? "Show everyone" : "Running out only", () =>
            {
                _ending = !_ending;
                Frame.Redraw();
            }, "solid").name = "running out";
            if (View is Men or Year or Rated && Team.Mine) bar.Press("Roster moves", () => RosterMoves.Open(Frame, Team), "solid").name = "roster moves";
            var men = Team.Players.OrderByDescending(p => p.Overall).ToList();
            if (Frame.DesignTeam is { } design && (Team.Mine || Frame.Overview!.Friends == null) && men.Find(p => p.Pos != "G") is { } skater && men.Find(p => p.Pos == "G") is { } goalie)
                bar.Press("Design", () => design(Team.Team, skater, goalie), "solid").name = "uniforms";
            if (!Team.Mine && Frame.Overview!.MyTeam != null) bar.Press("Their staff", Opt, "solid").name = "their staff";
            if (!Team.Mine && Frame.Overview!.MyTeam == null && Team.Team.Controller != "human") bar.Press("Manage this team", () => Frame.Do(Frame.League.ClaimTeam(Id), () => Frame.Tab("Home")), "solid first");
            _sort = null;
            switch (View)
            {
                case Deals when Data.Contracts != null: Contracts(sheet, Data.Contracts); break;
                case Coming when Data.Prospects != null: Prospects(sheet, Data.Prospects); break;
                case Going when Data.Trends != null: Trends(sheet, Data.Trends); break;
                case Best when Data.Records != null: Records(sheet, Data.Records); break;
                case Games: Schedule(sheet); break;
                case Lined: Units(sheet); break;
                case Men or Year or Rated: Players(sheet); break;
            }
        }

        // ------------------------------------------------------------------ the players

        /// <summary>What the website says over the roster, in a line or two.</summary>
        private void Sum(VisualElement sheet)
        {
            var room = Team.Cap.Room;
            var words = new[]
            {
                $"{Words.Season(Team.Cap.Season)} payroll {Words.Money(Team.Payroll)} of {Words.Money(Team.SalaryCap)}, {(room >= 0 ? $"{Words.Money(room)} of room" : $"{Words.Money(-room)} over")}", $"{Team.Active} of {Team.ActiveMax} healthy (the hurt don't count)",
                $"{Team.Signed} of {Team.SignedMax} contracts", $"Farm team: {Team.Affiliate}", Team.Mine ? "You run it" : Team.Team.Controller == "human" ? $"Run by {Frame.Overview!.Friends?.Members.Find(m => m.TeamId == Id)?.Name ?? "a manager"}" : "Run by the AI",
            };
            // How much of the cap is spent: it turns as the room runs out.
            var spent = Team.Payroll / Math.Max(1, Team.SalaryCap);
            var fill = sheet.Box("bar cap-bar").Box("bar-fill " + (spent > 1 ? "down" : spent > 0.97 ? "hot-2" : spent > 0.9 ? "hot-3" : "hot-5"));
            fill.style.width = Length.Percent((float)Math.Min(100, 100 * spent));
            sheet.Text(string.Join(".  ", words) + ".", "team-line");
            if (Team.DeadNow > 0) sheet.Text($"{Words.Money(Team.DeadNow)} of the payroll goes to men who've left: {string.Join("; ", Team.Dead.Select(d => $"{d.Name}, {Words.Money(d.Amount)} through {Words.Season(d.Until)}"))}.", "team-line team-bad");
            // Why the room isn't what it was in the winter, or won't be next summer.
            var summer = Team.NextCap == null;
            if (summer && Team.Cap.Ending > 0) sheet.Text($"That's next season's cap. {CapWords.Without(Team.Cap, true)}", "team-line");
            if (Team.NextCap is { } next) sheet.Text($"{Words.Season(next.Season)}: {(next.Room >= 0 ? $"{Words.Money(next.Room)} of room" : $"{Words.Money(-next.Room)} over")}, under a cap of {Words.Money(next.Cap)}. {CapWords.Without(next, false)}", "team-line");
            var hurt = Team.Players.Where(p => p.Injury != null).OrderByDescending(p => p.Overall).ToList();
            if (hurt.Count > 0) sheet.Text($"Hurt: {string.Join("; ", hurt.Select(p => $"{p.Name}, {p.Injury!.ToLowerInvariant()}, {(p.DayToDay ? "day to day, " : "")}{Words.Some(p.DaysOut, "day")}"))}.", "team-line team-bad");
        }

        private static string Numbers(double? season) => season == null ? "this season" : season == 0 ? "all time" : Words.Season(season.Value);

        /// <summary>Which season the players' numbers are from, or all of them.</summary>
        private void ChooseNumbers()
        {
            var panel = Frame.OpenAsk("Which season's stats");
            var all = panel.Box("team-choices");
            foreach (var season in new double?[] { null }.Concat(Team.Past.Select(x => (double?)x.Season)).Append(0))
                all.Press(Words.First(Numbers(season)), () =>
                {
                    _numbers = season;
                    Frame.Shut();
                    Frame.Redraw();
                }, "solid" + (season == _numbers ? " first" : ""));
            Frame.LandOn(Words.First(Numbers(_numbers)));
        }

        private (SkaterLine? Skater, GoalieLine? Goalie) Did(PlayerInfo p)
        {
            if (_numbers == null) return (p.Skater, p.GoalieStats);
            var men = _numbers == 0 ? Team.AllTime : Team.Past.Find(x => x.Season == _numbers).Men;
            return men != null && men.TryGetValue(p.Id, out var did) ? did : (null, null);
        }

        /// <summary>Only some of them, by the same things as in a trade: from one page to the next, until everyone is asked for.</summary>
        private bool _filtering;
        private PlayerFilters _filters = new PlayerFilters();

        private void Players(VisualElement sheet)
        {
            Sum(sheet);
            if (_filtering) sheet.Add(_filters.Draw(Frame, Team.Players.Select(Asset), Frame.Redraw, null, null));
            var tables = new List<DataTable<PlayerInfo>>();
            var groups = new (string Title, Func<PlayerInfo, bool> Who, bool Goalies, bool Farm)[]
                {
                    ("Forwards", p => !p.Goalie && p.Pos != "D" && !p.Farm, false, false), ("Defense", p => p.Pos == "D" && !p.Farm, false, false), ("Goalies", p => p.Goalie && !p.Farm, true, false),
                    ("Farm, skaters", p => !p.Goalie && p.Farm, false, true), ("Farm, goalies", p => p.Goalie && p.Farm, true, true),
                }
                .Select(g => (g.Title, g.Goalies, g.Farm, Rows: Team.Players.Where(g.Who).Where(p => !_filtering || _filters.Has(Asset(p))).OrderByDescending(p => p.Overall).ThenBy(p => p.LastName, StringComparer.Ordinal).ToList())).Where(g => g.Rows.Count > 0).ToList();
            void Open(PlayerInfo p) => Frame.OpenPlayer(p.Id, tables.SelectMany(t => t.Shown).Select(x => x.Id).ToList());
            var view = Array.IndexOf(Ours, View);
            foreach (var (title, goalies, farm, rows) in groups)
            {
                var columns = Columns(view, goalies, farm, Did, Team.Notes);
                if (view == 2) columns.RemoveAll(c => c.Title is "Style" or "Coaching" or "Value"); // (on the first view or his page: there's a button or two to fit in)
                if (Team.Mine || Frame.Overview!.MyTeam != null) columns.Add(Rows.Acts<PlayerInfo>(Team.Mine ? 256 : 110, Does));
                columns.Find(c => c.Title == "Name").Heading = $"{title} ({rows.Count})";
                tables.Add(sheet.Add(new DataTable<PlayerInfo>($"players {view}", columns, rows, p => p.Id, (p, _) => Open(p), by: "OVR"), "team-table" + (tables.Count > 0 ? " after" : "")));
            }
            DataTable<PlayerInfo>.Joined(tables);
            if (tables.Count == 0)
            {
                sheet.Text(_filtering && Team.Players.Count > 0 ? "Nobody like that here." : "Nobody here.", "dim");
                return;
            }
            tables[0].Lead();
            _sort = tables[0].SortNext;
            sheet.Text($"Men on the farm are shown with this season's games for {Team.Affiliate}, and count against the cap only above $1.15M.", "dim");
        }

        private static AssetRow Asset(PlayerInfo p) => new AssetRow { Id = p.Id, Player = p };

        /// <summary>What can be done about a man, in his row.</summary>
        private IEnumerable<RowAct> Does(PlayerInfo p)
        {
            if (!Team.Mine)
            {
                yield return Ask(p);
                yield break;
            }
            var n = Team.Notes[p.Id];
            if (n.CanExtend) yield return new RowAct("Extend", () => RosterActs.Extend(Frame, p.Id)) { Main = true, Help = n.Offered ? "He's thinking over your offer: change it" : "Offer him a new deal" };
            if (p.Farm)
                yield return new RowAct("Call up", () => RosterActs.CallUp(Frame, p.Id, p.Name))
                {
                    Help = "Bring him up to the team", Why = Team.Active >= Team.ActiveMax && p.Injury == null ? $"You have {Team.ActiveMax} healthy players. Send someone down first." : null,
                };
            else yield return new RowAct("Send down", () => RosterActs.SendDown(Frame, p.Id)) { Help = RosterActs.Down(n.Exempt), Why = p.OnWaivers ? "He's on waivers already" : null };
            yield return Release(p, n.Buyout);
        }

        private RowAct Release(PlayerInfo p, (double PerSeason, double Seasons, double Total)? buyout) => new RowAct("Release", () => RosterActs.Release(Frame, p.Id, p.Name, buyout))
        {
            Harsh = true, Help = buyout is { PerSeason: > 0 } b ? $"To buy him out: {Words.Money(b.PerSeason)} a season for {Words.Some(b.Seasons, "season")}" : "Nothing left to pay",
        };

        private RowAct Ask(PlayerInfo p) => new RowAct("Trade for", () => Frame.Go(TradesScreen.For(Frame.League, Id, p.Id))) { Help = $"Open a deal with {Team.Team.City}, with {p.Name} in it" };

        /// <summary>
        /// The columns of a view (0, everything at a glance; 1, the season; 2, their ratings), for skaters or for goalies: as wide in the same places. A
        /// farm player's games are the farm team's. All of a view's and the buttons after them fit the page at 1920.
        /// </summary>
        /// <param name="did">His numbers, when they aren't this season's.</param>
        internal static List<Column<PlayerInfo>> Columns(int view, bool goalies, bool farm = false, Func<PlayerInfo, (SkaterLine? Skater, GoalieLine? Goalie)>? did = null, IReadOnlyDictionary<string, RosterNote>? notes = null)
        {
            static Column<PlayerInfo> N(string title, string help, Func<PlayerInfo, double> by, Func<PlayerInfo, string>? text = null, int width = 54, int spare = 0, string style = "") => Cells.Number(title, help, by, text, width, spare, style);
            static Column<PlayerInfo> Gap(int width, int spare = 0) => Cells.Gap<PlayerInfo>(width, spare);
            SkaterLine? S(PlayerInfo p) => did == null ? p.Skater : did(p).Skater;
            GoalieLine? G(PlayerInfo p) => did == null ? p.GoalieStats : did(p).Goalie;
            var c = new List<Column<PlayerInfo>> { Cells.Name<PlayerInfo>(p => p, view == 1 ? 205 : 222), Wide(Cells.Pos<PlayerInfo>(p => p), 86), Wide(Cells.Age<PlayerInfo>(p => p), 46), Wide(Cells.Overall<PlayerInfo>(p => p), 84), Wide(Cells.Potential<PlayerInfo>(p => p), 50) };
            const string strong = "strong";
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
            if (view == 0)
            {
                c.Insert(3, N("Ht", "Height", p => p.Height, p => Words.Height(p.Height), 50, 6));
                c.Insert(4, N("Wt", "Weight in pounds", p => p.Weight, width: 46, spare: 7));
                c.Add(N("Value", "What he's worth in a trade to your front office, out of 100", p => p.TradeValue, width: 52));
            }
            // (The season's view has more of the same, and a little more room for each.)
            int Of(int glance, int season) => view == 0 ? glance : season;
            if (farm)
            {
                c.Add(N("GP", "Games for the farm team", p => p.MinorGames, width: Of(46, 50)));
                if (goalies)
                {
                    c.Add(N("W", "Wins for the farm team", p => notes?[p.Id].MinorWins ?? 0, width: Of(42, 44)));
                    c.Add(Gap(Of(42, 44)));
                    c.Add(N("SV%", "Save percentage for the farm team", p => notes?[p.Id].MinorSavePct ?? Cells.None, p => Words.Pct(notes?[p.Id].MinorSavePct), 48, style: strong));
                }
                else
                {
                    c.Add(N("G", "Goals for the farm team", p => p.MinorGoals, width: Of(42, 44)));
                    c.Add(N("A", "Assists for the farm team", p => p.MinorAssists, width: Of(42, 44)));
                    c.Add(N("P", "Points for the farm team", p => p.MinorGoals + p.MinorAssists, width: 48, style: strong));
                }
                c.AddRange(view == 0 ? new[] { Gap(48), Gap(46, 5), Gap(46, 4), Gap(70) } : new[] { Gap(270), Gap(52, 5), Gap(52, 7), Gap(58, 6), Gap(118), Gap(54, 3), Gap(80) });
            }
            else if (goalies)
            {
                c.Add(N("GP", "Games played", p => G(p)?.Gp ?? 0, width: Of(46, 50)));
                c.Add(N("W", "Wins", p => G(p)?.W ?? 0, width: Of(42, 44), style: strong));
                c.Add(N("L", "Losses, not counting overtime's", p => G(p)?.L ?? 0, width: Of(42, 44)));
                c.Add(N("OTL", "Losses in overtime or a shootout", p => G(p)?.Otl ?? 0, width: 48));
                c.Add(N("SV%", "Save percentage", p => G(p)?.SavePct ?? Cells.None, p => Words.Pct(G(p)?.SavePct), Of(48, 52), style: strong));
                c.Add(N("GAA", "Goals against a game", p => -(G(p)?.Average ?? 99), p => Words.Average(G(p)?.Average), Of(46, 50), Of(5, 0)));
                if (view == 0) c.AddRange(new[] { N("SO", "Shutouts", p => G(p)?.So ?? 0, width: 46, spare: 4), Gap(70) });
                else
                {
                    c.Add(N("Shots", "Shots against", p => G(p)?.Sa ?? 0, width: 62));
                    c.Add(N("SO", "Shutouts", p => G(p)?.So ?? 0));
                    c.Add(N("GS", "Games started", p => G(p)?.Gs ?? 0, width: 52));
                    c.AddRange(new[] { Gap(52, 5), Gap(52, 7), Gap(58, 6), Gap(118), Gap(54, 3) });
                    c.Add(N("Ice time", "Ice time a game", p => G(p) is { Gp: > 0 } g ? g.Toi / g.Gp : 0, p => G(p) is { Gp: > 0 } g ? Words.Time(g.Toi / g.Gp) : "–", 80));
                }
            }
            else
            {
                c.Add(N("GP", "Games played", p => S(p)?.Gp ?? 0, width: Of(46, 50)));
                c.Add(N("G", "Goals", p => S(p)?.G ?? 0, width: Of(42, 44)));
                c.Add(N("A", "Assists", p => S(p)?.A ?? 0, width: Of(42, 44)));
                c.Add(N("P", "Points", p => S(p)?.P ?? 0, width: 48, style: strong));
                c.Add(N("+/−", "Goals for less goals against at even strength", p => S(p)?.Pm ?? 0, p => Words.Signed(S(p)?.Pm ?? 0), Of(48, 52)));
                c.Add(N("PIM", "Penalty minutes", p => S(p)?.Pim ?? 0, width: Of(46, 50), spare: Of(5, 0)));
                if (view == 1)
                {
                    c.Add(N("Shots", "Shots on goal", p => S(p)?.Sog ?? 0, width: 62));
                    c.Add(N("Sh%", "How many of his shots go in", p => S(p) is { Sog: > 0 } s ? s.G / s.Sog : Cells.None, p => S(p) is { Sog: > 0 } s ? (s.G / s.Sog * 100).ToString("0.0", CultureInfo.InvariantCulture) : "–"));
                    c.Add(N("PPG", "Power-play goals", p => S(p)?.Ppg ?? 0, width: 52));
                    c.Add(N("PPA", "Power-play assists", p => S(p)?.Ppa ?? 0, width: 52, spare: 5));
                    c.Add(N("SHG", "Short-handed goals", p => S(p)?.Shg ?? 0, width: 52, spare: 7));
                    c.Add(N("GWG", "Game-winning goals", p => S(p)?.Gwg ?? 0, width: 58, spare: 6));
                }
                c.Add(N("Hits", "", p => S(p)?.Hits ?? 0, width: Of(46, 52), spare: Of(4, 0)));
                if (view == 1)
                {
                    c.Add(N("Blocks", "Shots blocked", p => S(p)?.Blk ?? 0, width: 66));
                    c.Add(N("FO%", "Faceoffs won", p => S(p) is { } s && s.Fow + s.Fol >= 10 ? s.Fow / (s.Fow + s.Fol) : Cells.None, p => S(p) is { } s && s.Fow + s.Fol >= 10 ? Words.N(s.Fow / (s.Fow + s.Fol) * 100) : "–", 54, 3));
                }
                c.Add(N("Ice time", "Ice time a game", p => S(p)?.PerGame ?? 0, p => S(p) is { Gp: > 0 } s ? Words.Time(s.PerGame) : "–", Of(70, 80)));
            }
            if (view == 1) return c;
            c.Add(Wide(Cells.Salary<PlayerInfo>(p => p), 80));
            c.Add(Wide(Cells.Years<PlayerInfo>(p => p), 50));
            c.Add(new Column<PlayerInfo>
            {
                Title = "Expiry", Help = "What he'll be when his deal ends, or the new deal he has agreed to", Width = 104, ByName = p => p.NextSalary != null ? "~" : p.ExpiresAs,
                Text = p => p.NextSalary is double next ? $"{Words.Money(next)} × {Words.N(p.NextYears)}" : p.Salary == null ? "–" : p.EntryLevel ? $"ELC, {p.ExpiresAs}" : p.ExpiresAs,
                Class = p => p.NextSalary != null ? "up" : p.Salary != null && p.YearsLeft <= 1 ? "ends" : "soft",
            });
            c.Add(Cells.Written<PlayerInfo>("Style", "The kind of player he is", Words.Style, 104, 8));
            return c;
        }

        private static Column<T> Wide<T>(Column<T> c, int width)
        {
            c.Width = width;
            return c;
        }

        // ------------------------------------------------------------------ contracts

        private void Contracts(VisualElement sheet, ContractsPage page)
        {
            Column<ContractRow> Of(int i) => new Column<ContractRow>
            {
                Title = Words.Season(page.Seasons[i]), Width = 80, By = r => r.Years[i].Salary ?? 0,
                Text = r => r.Years[i].Kind switch { DealYear.Ufa => "UFA", DealYear.Rfa => "RFA", DealYear.None => "", DealYear.Qualifying => $"{Words.Money(r.Years[i].Salary!.Value)} QO", _ => Words.Money(r.Years[i].Salary!.Value) },
                Class = r => r.Years[i].Kind switch { DealYear.Ufa => "ends", DealYear.Rfa => "strong", DealYear.Extension => "up", DealYear.Offer => "soft", _ => "" },
            };
            static string Kind(ContractRow r) => r.MinorSalary is double m ? $"{(r.Player.EntryLevel ? "ELC" : "2-way")} (${Words.N(m / 1000)}K)" : r.Player.Salary == null ? "–" : r.Player.EntryLevel ? "ELC" : "1-way";
            var columns = new List<Column<ContractRow>>
            {
                Cells.Name<ContractRow>(r => r.Player, 220), Wide(Cells.Pos<ContractRow>(r => r.Player), 80), Wide(Cells.Age<ContractRow>(r => r.Player), 46), Wide(Cells.Overall<ContractRow>(r => r.Player), 84), Wide(Cells.Potential<ContractRow>(r => r.Player), 50),
                Cells.Number<ContractRow>("Cap hit", $"What he counts against the {Words.Season(page.Seasons[0])} cap. On the farm, only what's above $1.15M", r => r.CapHit, r => r.CapHit > 0 ? Words.Money(r.CapHit) : "–", 76),
                Wide(Cells.Years<ContractRow>(r => r.Player), 50), Cells.Written<ContractRow>("Kind", "A two-way deal pays less while he's on the farm, as it says", Kind, 112),
            };
            for (var i = 0; i < page.Seasons.Count; i++) columns.Add(Of(i));
            var after = 0;
            if (Team.Mine)
            {
                columns.Add(new Column<ContractRow>
                {
                    Title = "Wants to stay", Width = 128, Left = true, By = r => r.InterestScore,
                    Draw = (cell, r) =>
                    {
                        var said = cell.Text(r.Interest ?? "", "cell-plain");
                        (said.pickingMode, said.tooltip) = (PickingMode.Position, string.Join("\n", r.Reasons.Select(x => (x.Good ? "+ " : "− ") + x.Why)));
                    },
                });
                columns.Add(Rows.Acts<ContractRow>(204, Signed));
                after = 128 + 204;
            }
            else if (Frame.Overview!.MyTeam != null) columns.Add(Rows.Acts<ContractRow>(after = 110, r => new[] { Ask(r.Player) }));
            Outlook(sheet, page, columns.TakeWhile(c => c.Title != Words.Season(page.Seasons[0])).Sum(c => c.Width), after);
            foreach (var (name, amount, until) in page.Dead) sheet.Text($"{name} is still paid {Words.Money(amount)} a season, to {Words.N(until + 1)}.", "dim");
            Offers(sheet, page);

            var tables = new List<DataTable<ContractRow>>();
            foreach (var (title, all) in new[] { ("Main roster", page.Players.Where(r => !r.Player.Farm)), (Team.Affiliate, page.Players.Where(r => r.Player.Farm)) })
            {
                var rows = all.Where(r => !_ending || r.RunsOut).ToList();
                if (rows.Count == 0) continue;
                var mine = columns.ToList();
                mine[0] = Cells.Name<ContractRow>(r => r.Player, 220, $"{title} ({rows.Count})");
                tables.Add(sheet.Add(new DataTable<ContractRow>("contracts", mine, rows, r => r.Player.Id, (r, _) => Frame.OpenPlayer(r.Player.Id, tables.SelectMany(t => t.Shown).Select(x => x.Player.Id).ToList())), "team-table after"));
            }
            DataTable<ContractRow>.Joined(tables);
            if (tables.Count == 0)
            {
                sheet.Text(_ending ? "Nobody's deal is running out." : "Nobody is signed.", "dim");
                return;
            }
            tables[0].Lead();
            _sort = tables[0].SortNext;
            sheet.Text($"Green is a new deal he has agreed to, grey an offer he's thinking over{(page.Players.Any(r => r.Years[0].Kind == DealYear.Qualifying) ? ", QO a qualifying offer" : "")}. In his last season he can be extended; let go with seasons left, he's bought out.", "dim");
        }

        private IEnumerable<RowAct> Signed(ContractRow r)
        {
            if (r.CanExtend) yield return new RowAct(r.Offered ? "Change offer" : "Extend", () => RosterActs.Extend(Frame, r.Player.Id)) { Main = true, Help = "Offer him a new deal" };
            yield return Release(r.Player, r.Buyout);
        }

        /// <summary>What each season comes to, with the seasons where they are in the table under it.</summary>
        private void Outlook(VisualElement sheet, ContractsPage page, int before, int after)
        {
            var rows = new List<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)>
            {
                ("Cap", y => Words.Money(y.Cap), _ => ""), ("Salaries", y => y.Salaries > 0 ? Words.Money(y.Salaries) : "–", _ => ""),
                ("Qualifying offers", y => y.Qualifying > 0 ? Words.Money(y.Qualifying) : "–", _ => ""), ("Paid to men who've left", y => y.Dead > 0 ? Words.Money(y.Dead) : "–", y => y.Dead > 0 ? "down" : ""),
                ("Cap room", y => Words.Money(y.Room), y => y.Room < 0 ? "strong down" : "strong up"), ("Signed", y => Words.N(y.Signed), _ => ""),
            };
            if (page.Cap.All(y => y.Qualifying <= 0)) rows.RemoveAt(2);
            if (Team.Mine)
            {
                rows.Add(("Offers out", y => y.Offered > 0 ? Words.Money(y.Offered) : "–", y => y.Offered > 0 ? "ends" : ""));
                if (page.Cap.Any(y => y.Offered > 0)) rows.Add(("Cap room if they're all taken", y => y.Offered > 0 ? Words.Money(y.RoomIfTaken) : "–", y => y.RoomIfTaken < 0 ? "strong down" : ""));
            }
            var columns = new List<Column<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)>>
            {
                new Column<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)> { Title = "Cap outlook", Heading = "Cap outlook", Help = "The cap is expected to grow by about 2.5% a year, unless the league's settings say otherwise", Width = before, Left = true, Text = r => r.Name, Class = _ => "strong" },
            };
            foreach (var y in page.Cap) columns.Add(new Column<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)> { Title = Words.Season(y.Season), Width = 80, Text = r => r.Of(y), Class = r => r.Style(y) });
            if (after > 0) columns.Add(new Column<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)> { Width = after });
            sheet.Add(new DataTable<(string Name, Func<CapYear, string> Of, Func<CapYear, string> Style)>("cap", columns, rows, r => r.Name, tall: 29), "");
        }

        /// <summary>Every offer you have out, and how it stands.</summary>
        private void Offers(VisualElement sheet, ContractsPage page)
        {
            if (page.Open.Count == 0) return;
            sheet.Add(new DataTable<OpenOffer>("offers out", new List<Column<OpenOffer>>
            {
                new Column<OpenOffer> { Title = "Name", Heading = $"Your open offers ({page.Open.Count})", Width = 330, Left = true, Text = o => $"{o.Player.Name}, {o.Player.Pos}", Class = _ => "strong" },
                new Column<OpenOffer> { Title = "What for", Width = 200, Left = true, Text = o => o.Kind },
                new Column<OpenOffer> { Title = "Offer", Width = 260, Left = true, Text = o => $"{Words.Money(o.Salary)} for {Words.Some(o.Years, "season")}", Class = _ => "strong" },
                new Column<OpenOffer> { Title = "Seasons", Width = 260, Left = true, Text = o => o.Years > 1 ? $"{Words.Season(o.From)} to {Words.Season(o.From + o.Years - 1)}" : Words.Season(o.From) },
                new Column<OpenOffer> { Title = "How it stands", Width = 260, Left = true, Text = o => o.Status, Class = _ => "ends" },
            }, page.Open, o => $"offer {o.Kind} {o.Player.Id}", (o, _) => Frame.OpenPlayer(o.Player.Id)), "after");
        }

        // ------------------------------------------------------------------ who's coming up

        private IEnumerable<RowAct> Unsigned(PlayerInfo p)
        {
            yield return new RowAct("Sign", () => RosterActs.Do(Frame, Frame.League.SignProspect(p.Id, false), $"{p.Name} signs his entry-level deal.")) { Main = true, Help = "Three seasons, entry level. He joins the team, or the farm if there's no room for him" };
            yield return new RowAct("To the farm", () => RosterActs.Do(Frame, Frame.League.SignProspect(p.Id, true), $"{p.Name} signs his entry-level deal and reports to the farm.")) { Help = "Sign him, and start him on the farm" };
            yield return Release(p, null);
        }

        private void Prospects(VisualElement sheet, List<ProspectRow> all)
        {
            if (Team.Mine) sheet.Text("Men you've drafted play on where they were until you sign them. They don't count against the cap, the roster or the 50 contracts, and go free at 23.", "team-line");
            var tables = new List<DataTable<ProspectRow>>();
            foreach (var (title, rows) in new[] { ("Not signed yet", all.Where(p => p.Unsigned).ToList()), ($"{Team.Affiliate}, farm team", all.Where(p => !p.Unsigned).ToList()) })
            {
                if (rows.Count == 0) continue;
                var columns = new List<Column<ProspectRow>>
                {
                    Cells.Name<ProspectRow>(p => p.Player, 222, $"{title} ({rows.Count})"), Wide(Cells.Pos<ProspectRow>(p => p.Player), 86), Wide(Cells.Age<ProspectRow>(p => p.Player), 46), Wide(Cells.Overall<ProspectRow>(p => p.Player), 84), Wide(Cells.Potential<ProspectRow>(p => p.Player), 50),
                    Cells.Written<ProspectRow>("Could be", "What your scouts see him becoming", p => p.Player.Projection, 170), Cells.Written<ProspectRow>("Playing for", "", p => $"{p.Club}, {p.LeagueName}", 200),
                    Cells.Written<ProspectRow>("Where", "The part of the world he plays in", p => p.Region, 160, 2),
                    Cells.Number<ProspectRow>("GP", "Games played there", p => p.Gp, width: 50),
                    Cells.Number<ProspectRow>("G/W", "Goals, or a goalie's wins", p => p.Player.Goalie ? p.W : p.G, width: 50),
                    Cells.Number<ProspectRow>("A/SV%", "Assists, or a goalie's save percentage", p => p.Player.Goalie ? p.SavePct ?? 0 : p.A, p => p.Player.Goalie ? Words.Pct(p.SavePct) : Words.N(p.A), 60),
                    Cells.Number<ProspectRow>("P/GAA", "Points, or a goalie's goals against a game", p => p.Player.Goalie ? -(p.Average ?? 99) : p.P, p => p.Player.Goalie ? Words.Average(p.Average) : Words.N(p.P), 64, style: "strong"),
                    Cells.Written<ProspectRow>("Drafted", "The year, the round, and which pick of them all", p => p.DraftSeason is double d ? $"{Words.N(d)} R{Words.N(p.DraftRound ?? 0)} #{Words.N(p.DraftOverall ?? 0)}" : "–", 122, 1),
                };
                if (Team.Mine) columns.Add(Rows.Acts<ProspectRow>(256, p => p.Unsigned ? Unsigned(p.Player) : Does(p.Player)));
                else if (Frame.Overview!.MyTeam != null) columns.Add(Rows.Acts<ProspectRow>(110, p => new[] { Ask(p.Player) }));
                tables.Add(sheet.Add(new DataTable<ProspectRow>("prospects", columns, rows, p => p.Player.Id, (p, _) => Frame.OpenPlayer(p.Player.Id, tables.SelectMany(t => t.Shown).Select(x => x.Player.Id).ToList()), by: "Pot"), "team-table" + (tables.Count > 0 ? " after" : "")));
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
                one.style.height = 400; // (five of them: the page is scrolled for the last)
                one.Text(title, "section");
                one.Text(words, "who-text");
                one.Add(new LineChart(lines, lo, hi, step, scale, "Game 1", $"Game {n}") { Steps = i => $"Game {i + 1}" });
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
            Chart("Points", behind is not double b ? "Against the league's average." : b == 0 ? "Level with the last playoff spot's pace." : $"{Words.N(Math.Abs(b))} {(b > 0 ? "ahead of" : "behind")} the last playoff spot's pace.", 0, most.Hi, most.Step, Words.N,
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
            var far = Math.Max(4, Math.Ceiling(t.Margin.Max(x => Math.Abs(x ?? 0)) / 2) * 2);
            Chart("Goal difference, game by game", $"{Words.Signed(Team.Record.Gf - Team.Record.Ga)} over the season.", -far, far, far / 2, Words.Signed,
                new ChartLine { Name = "Even", At = Flat(0), Colour = Grey, Dashed = true, Thick = 2 }, new ChartLine { Name = $"Last {Words.Signed(t.Margin[n - 1] ?? 0)}", At = t.Margin, Colour = White, Bars = true });
        }

        // ------------------------------------------------------------------ its games, and its lines

        private void Schedule(VisualElement sheet)
        {
            var two = sheet.Box("man-two pad");
            void Side(string title, List<GameInfo> games, string none, bool last)
            {
                var side = two.Box("man-column" + (last ? " last" : ""));
                side.Text(title, "section");
                if (games.Count == 0) side.Text(none, "who-text");
                foreach (var g in games)
                {
                    var row = side.Press("", () => Frame.OpenGame(g.Id), "line opens tall");
                    row.name = $"game {Words.N(g.Id)}";
                    row.Logo(g.Home.Id == Id ? g.Away : g.Home, "crest-row");
                    row.Text(Words.Against(g, Id), "line-name");
                    var on = Words.Date(Frame.Overview!.Season, g.Day);
                    row.Text(g.Played ? $"{Words.Result(g, Id)}, {on}" : on, "line-end");
                }
            }
            Side("Recent results", Enumerable.Reverse(Team.Recent).ToList(), "No games played yet.", false);
            Side("Coming up", Team.Upcoming, "No games scheduled.", true);
        }

        /// <summary>Another team's lines, to look at.</summary>
        private void Units(VisualElement sheet)
        {
            if (Team.Units.Count == 0)
            {
                sheet.Text("No lines yet: the roster is still being put together.", "dim");
                return;
            }
            var two = sheet.Box("man-two pad");
            var beside = Team.Units.SelectMany(u => u.Men).Select(x => x.Id).Distinct().ToList();
            void Side(VisualElement side, string title, params string[] kinds)
            {
                side.Text(title, "section");
                foreach (var (unit, men) in Team.Units)
                {
                    if (!kinds.Any(k => unit.StartsWith(k, StringComparison.Ordinal))) continue;
                    var row = side.Box("team-unit");
                    row.Text(unit, "team-unit-name");
                    foreach (var p in men) row.Press(men.Count > 3 ? Short(p.Name) : p.Name, () => Frame.OpenPlayer(p.Id, beside), "solid team-man").name = $"man {p.Id}";
                }
            }
            var (left, right) = (two.Box("man-column"), two.Box("man-column last"));
            Side(left, "Forwards", "Line");
            Side(right, "Defense and goalies", "Pair", "Goalies");
            Side(left, "Power play", "Power play");
            Side(right, "Penalty kill", "Penalty kill");
            // How it plays, with one board for all four: it shows the one that's pointed at.
            two = sheet.Box("man-two pad");
            (left, right) = (two.Box("man-column"), two.Box("man-column last"));
            left.Text("How they play", "section");
            var boards = Team.Systems.ToDictionary(g => g.Id, g => new SystemBoard(g.Id, Team.Systems[0].Choices[0].Id));
            void See(SystemGroup g)
            {
                _way = g.Id;
                foreach (var (id, board) in boards) board.style.display = id == g.Id ? DisplayStyle.Flex : DisplayStyle.None;
                boards[g.Id].Show(g.Choices[0].Id, g.Choices[0].Name);
                foreach (var row in left.Query<Button>(className: "way").ToList()) row.EnableInClassList("on", row.name == $"way {g.Id}");
            }
            foreach (var g in Team.Systems)
            {
                right.Add(boards[g.Id]);
                var row = left.Press("", () => See(g), "way opens tall");
                row.name = $"way {g.Id}";
                var top = row.Box("way-top");
                top.Text(g.Name, "way-what way-group");
                top.Text(g.Choices[0].Name, "strong");
                row.Text(g.Choices[0].Note, "way-help flush");
                row.RegisterCallback<PointerEnterEvent>(_ => See(g));
                row.RegisterCallback<FocusInEvent>(_ => See(g));
            }
            See(Team.Systems.Find(g => g.Id == _way) ?? Team.Systems[0]);
        }

        /// <summary>D. Rushbrook: five to a row leaves no room for more.</summary>
        private static string Short(string name) => name.IndexOf(' ') is var at && at > 0 ? $"{name[0]}. {name.Substring(at + 1)}" : name;

        /// <summary>The system whose board is shown on another team's page.</summary>
        private static string _way = "";

        // ------------------------------------------------------------------ the best it has had

        private void Records(VisualElement sheet, RecordsPage page)
        {
            static Column<RecordRow> N(string title, string help, Func<RecordRow, double> of, int width = 58, string style = "", Func<RecordRow, string>? text = null) => Cells.Number(title, help, of, text, width, 0, style);
            static string Still(RecordRow r) => r.Here ? "" : r.Gone ? "retired" : "left";
            static Column<RecordRow> Name(IReadOnlyList<RecordRow> rows, string title, int width, bool still = true) => new Column<RecordRow>
            {
                Title = title, Width = width, Left = true,
                Draw = (cell, r) =>
                {
                    cell.Text($"{rows.ToList().IndexOf(r) + 1}", "cell-place");
                    cell.Text(r.Player.Name, "cell-name");
                    if (still && Still(r) != "") cell.Text(Still(r), "cell-small soft");
                },
            };
            static Column<RecordRow> Span(int width) => new Column<RecordRow>
            {
                Title = "Years", Help = "From his first season with them to his last", Width = width, Left = true, By = r => r.First, Text = r => r.First == r.Season ? Words.Season(r.First) : $"{Words.N(r.First)} to {Words.N(r.Season + 1)}", Class = _ => "soft",
            };
            static Column<RecordRow> Which() => new Column<RecordRow> { Title = "Season", Width = 90, Left = true, Text = r => Words.Season(r.Season), Class = _ => "soft" };
            if (page.Skaters.Count == 0 && page.Goalies.Count == 0)
            {
                sheet.Text("Nobody has played for them yet.", "dim");
                return;
            }
            var beside = page.Skaters.Concat(page.Goalies).Select(x => x.Player.Id).ToList();
            void Open(RecordRow r) => Frame.OpenPlayer(r.Player.Id, beside);
            var tops = sheet.Box("team-tops");
            foreach (var (title, of) in new (string, Func<RecordRow, double>)[] { ("Points", r => r.P), ("Goals", r => r.G), ("Assists", r => r.A), ("Games played", r => r.Gp) })
            {
                var top = tops.Box("team-top");
                top.Text(title, "section");
                foreach (var r in page.Skaters.OrderByDescending(of).Take(5))
                {
                    var row = top.Press("", () => Open(r), "line opens");
                    row.name = $"top {title} {r.Player.Id}";
                    row.Text(r.Player.Name, "line-name");
                    if (Still(r) != "") row.Text(Still(r), "cell-small soft");
                    row.Text(Words.N(of(r)), "line-end");
                }
            }
            const int most = 25;
            if (page.Skaters.Count > 0)
            {
                var all = sheet.Add(new DataTable<RecordRow>("records", new List<Column<RecordRow>>
                {
                    Name(page.Skaters, "All-time scoring", 330), new Column<RecordRow> { Title = "Pos", Width = 60, Left = true, Text = r => r.Player.Pos }, Span(140), N("Seasons", "Seasons with the team", r => r.Seasons, 80), N("GP", "Games played", r => r.Gp), N("G", "Goals", r => r.G),
                    N("A", "Assists", r => r.A), N("P", "Points", r => r.P, 58, "strong"), N("P/GP", "Points a game", r => r.Gp > 0 ? r.P / r.Gp : 0, 66, "", r => r.Gp > 0 ? (r.P / r.Gp).ToString("0.00", CultureInfo.InvariantCulture) : "–"),
                    N("+/−", "Goals for less goals against at even strength", r => r.Pm, 60, "", r => Words.Signed(r.Pm)), N("PIM", "Penalty minutes", r => r.Pim), N("PPG", "Power-play goals", r => r.Ppg), N("GWG", "Game-winning goals", r => r.Gwg, 60), N("Shots", "Shots on goal", r => r.Sog, 68),
                }, _everyone ? page.Skaters : page.Skaters.Take(most).ToList(), r => $"record {r.Player.Id}", (r, _) => Open(r)), "after");
                all.Lead();
                _sort = all.SortNext;
                if (page.Skaters.Count > most)
                    sheet.Box("team-more").Press(_everyone ? $"Only the first {most}" : $"Show {page.Skaters.Count - most} more", () =>
                    {
                        _everyone = !_everyone;
                        Frame.Redraw();
                    }, "row-act").name = "more scorers";
            }
            var two = sheet.Box("man-two spaced");
            var (left, right) = (two.Box("man-column"), two.Box("man-column last"));
            if (page.Best.Count > 0)
                left.Add(new DataTable<RecordRow>("best seasons", new List<Column<RecordRow>>
                {
                    Name(page.Best, "Best seasons", 230, false), Which(), N("GP", "Games played", r => r.Gp, 48), N("G", "Goals", r => r.G, 48), N("A", "Assists", r => r.A, 48), N("P", "Points", r => r.P, 48, "strong"),
                }, page.Best, r => $"best {r.Player.Id} {Words.N(r.Season)}", (r, _) => Open(r)), "");
            if (page.Goalies.Count > 0)
            {
                right.Add(new DataTable<RecordRow>("best goalies", new List<Column<RecordRow>>
                {
                    Name(page.Goalies, "Goalies", 230), Span(130), N("GP", "Games played", r => r.Gp, 50), N("W", "Wins", r => r.W, 50, "strong"), N("SV%", "Save percentage", r => r.SavePct ?? 0, 60, "", r => Words.Pct(r.SavePct)),
                    N("GAA", "Goals against a game", r => -(r.Average ?? 99), 56, "", r => Words.Average(r.Average)), N("SO", "Shutouts", r => r.So, 44),
                }, page.Goalies.Take(8).ToList(), r => $"goalie {r.Player.Id}", (r, _) => Open(r)), "");
                right.Add(new DataTable<RecordRow>("most wins", new List<Column<RecordRow>>
                {
                    Name(page.BestGoalies, "Most wins in a season", 230, false), Which(), N("W", "Wins", r => r.W, 50, "strong"), N("SV%", "Save percentage", r => r.SavePct ?? 0, 60, "", r => Words.Pct(r.SavePct)),
                }, page.BestGoalies, r => $"wins {r.Player.Id} {Words.N(r.Season)}", (r, _) => Open(r)), "after");
            }
            sheet.Text("The list fills up as seasons go by. Men who've left or retired stay on it.", "dim");
        }
    }
}
