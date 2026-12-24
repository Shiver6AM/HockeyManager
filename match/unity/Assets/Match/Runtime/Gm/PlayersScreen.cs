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
    /// <summary>What the page has been told: only what the view it's turned to needs.</summary>
    public sealed class PlayersData
    {
        public StatsPage? Stats;
        public MinorsPage? Minors;
        public List<TeamStatsRow>? Teams;
    }

    /// <summary>Everybody in the league: their numbers, ratings and pay, who's coming up, the teams' numbers and the best at each thing.</summary>
    public sealed class PlayersScreen : LeaguePage<PlayersData>
    {
        public static readonly string[] Views = { "Skaters", "Goalies", "Rookies", "Prospects", "Teams", "Awards" };
        private static readonly string[] Shows = { "Stats", "Ratings", "Contract" }, Positions = { "All", "C", "LW", "RW", "D" }, Whose = { "Everyone", "My team", "Free agents" }, Ages = { "Any", "Under 23", "23 to 29", "30 and up" };
        private static int _view, _show, _pos, _whose, _age;
        private static bool _undrafted;
        /// <summary>Which numbers: null for the season that's on.</summary>
        private static double? _season;
        private static bool _ever, _playoffs;
        private static ILeague? _of;

        public override string Title => "Players";
        public override string Tab => "Players";
        public override bool Turns => true;
        public override string Press => _view == 4 ? "Team page" : "Player page";
        public override string? Option => _view switch { 3 => "Which prospects", 4 => null, 5 => "Season", _ => "What to show" };
        public override bool Sorts => _sort != null;
        private Action<int>? _sort;

        protected override async Task<PlayersData> Read(ILeague league)
        {
            // (Another league starts from the beginning.)
            if (!ReferenceEquals(_of, league)) (_of, _season, _ever, _playoffs, _whose, _undrafted) = (league, null, false, false, 0, false);
            var (view, ask, undrafted) = (_view, new StatsAsk { Season = _season, AllTime = _ever, Playoffs = _playoffs }, _undrafted);
            var d = new PlayersData();
            if (view == 3) d.Minors = await league.Minors(undrafted, _season).ConfigureAwait(false);
            else if (view == 4) d.Teams = await league.TeamStats().ConfigureAwait(false);
            else d.Stats = await league.Stats(view == 2 && ask.AllTime ? new StatsAsk { Playoffs = ask.Playoffs } : ask).ConfigureAwait(false);
            return d;
        }

        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override void Sort(int by) => _sort?.Invoke(by);

        public void Show(int view)
        {
            if (view == _view) return;
            var had = Data != null && Data.Stats != null && _view != 2 && view is 0 or 1 or 5 && _view is 0 or 1 or 5;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            if (had) Frame.Reframe();
            else Frame.Again();
        }

        private string When => _view != 2 && _ever ? "All time" : Words.Season(_season ?? Frame.Overview!.Season);

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                yield return (When, _playoffs && _view != 3 && _view != 4 ? "playoffs" : "", false);
                if (Data.Stats is { } s && _view < 3) yield return (Rows(s).Count.ToString("#,0"), _view == 1 ? "goalies" : _view == 2 ? "rookies" : "skaters", false);
                if (Data.Minors is { } m && _undrafted) yield return (Words.N(m.Watching), "on your list to watch", false);
            }
        }

        // ------------------------------------------------------------------ what to show

        public override void Opt()
        {
            if (Option == null) return;
            var panel = Frame.OpenAsk(Option);
            var seasons = (Data.Stats?.Seasons ?? Data.Minors?.Seasons ?? new List<double>()).Take(5).ToList();
            var now = _ever ? seasons.Count : Math.Max(0, seasons.IndexOf(_season ?? Frame.Overview!.Season));
            void Again()
            {
                (At, Scroll) = (null, Vector2.zero);
                Frame.Again();
            }
            void Redraw()
            {
                (At, Scroll) = (null, Vector2.zero);
                Frame.Reframe();
            }
            if (_view < 3)
            {
                panel.Pick("Columns", Shows, _show, i =>
                {
                    _show = i;
                    Redraw();
                });
                if (_view != 1)
                    panel.Pick("Position", Positions, _pos, i =>
                    {
                        _pos = i;
                        Redraw();
                    });
                panel.Pick("Who", Whose, _whose, i =>
                {
                    _whose = i;
                    Redraw();
                });
                if (_view != 2)
                    panel.Pick("Age", Ages, _age, i =>
                    {
                        _age = i;
                        Redraw();
                    });
            }
            if (_view == 3)
                panel.Pick("Who", new[] { "Drafted", "Still to be drafted" }, _undrafted ? 1 : 0, i =>
                {
                    _undrafted = i == 1;
                    Again();
                });
            var all = _view is 0 or 1 or 5;
            if (seasons.Count > 1 || all)
                panel.Pick("Season", seasons.Select(Words.Season).Concat(all ? new[] { "All time" } : Array.Empty<string>()).ToList(), Math.Min(now, seasons.Count - (all ? 0 : 1)), i =>
                {
                    (_ever, _season) = (i == seasons.Count, i == 0 || i == seasons.Count ? (double?)null : seasons[i]);
                    Again();
                });
            if (_view != 3)
                panel.Pick("Games", new[] { "Season", "Playoffs" }, _playoffs ? 1 : 0, i =>
                {
                    _playoffs = i == 1;
                    Again();
                });
            panel.Box("ask-foot").Press("Done", () => Frame.Shut(), "solid first").name = "done";
            Frame.LandOn("done");
        }

        // ------------------------------------------------------------------ the views

        internal override void Draw(VisualElement into)
        {
            var sheet = into.Box("roster");
            var bar = sheet.Views(Views, _view, Show);
            if (Option != null) bar.Option(Option, Opt);
            _sort = null;
            if (_view == 3 && Data.Minors != null) Prospects(sheet, Data.Minors);
            else if (_view == 4 && Data.Teams != null) Teams(sheet, Data.Teams);
            else if (_view == 5 && Data.Stats != null) Best(sheet, Data.Stats);
            else if (_view < 3 && Data.Stats != null) Players(sheet, Data.Stats);
        }

        private List<StatsRow> Rows(StatsPage s)
        {
            var mine = Frame.Overview!.MyTeam?.Id;
            var rows = _view == 1 ? s.Goalies : _view == 2 ? s.Skaters.Concat(s.Goalies).Where(r => r.Rookie) : s.Skaters;
            if (_view != 1 && _pos > 0) rows = rows.Where(r => r.Now != null ? r.Now.Positions.Split(new[] { ' ', ',', '/' }).Contains(Positions[_pos]) || r.Player.Pos == Positions[_pos] : r.Player.Pos == Positions[_pos]);
            if (_whose == 1) rows = rows.Where(r => mine != null && r.Team?.Id == mine);
            if (_whose == 2) rows = rows.Where(r => r.Now is { Team: null });
            if (_view != 2 && _age > 0) rows = rows.Where(r => r.Age is double a && (_age == 1 ? a < 23 : _age == 2 ? a is >= 23 and < 30 : a >= 30));
            return rows.ToList();
        }

        private static Column<StatsRow> S(string title, string help, Func<SkaterLine, double> by, Func<SkaterLine, string>? text = null, int width = 50, int spare = 0, string style = "") =>
            new Column<StatsRow> { Title = title, Help = help, Width = width, Spare = spare, By = r => r.Skater == null ? Cells.None : by(r.Skater), Text = r => r.Skater == null ? "" : text != null ? text(r.Skater) : Words.N(by(r.Skater)), Class = _ => style };
        private static Column<StatsRow> G(string title, string help, Func<GoalieLine, double> by, Func<GoalieLine, string>? text = null, int width = 64, string style = "") =>
            new Column<StatsRow> { Title = title, Help = help, Width = width, By = r => r.Goalie == null ? Cells.None : by(r.Goalie), Text = r => r.Goalie == null ? "" : text != null ? text(r.Goalie) : Words.N(by(r.Goalie)), Class = _ => style };
        private static string One(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        private void Players(VisualElement sheet, StatsPage s)
        {
            var rows = Rows(s);
            // (Rookies are both: skaters first, and their goalies under them.)
            var tables = new List<DataTable<StatsRow>>();
            foreach (var goalies in _view == 2 ? new[] { false, true } : new[] { _view == 1 })
            {
                var some = rows.Where(r => (r.Player.Pos == "G") == goalies).ToList();
                if (some.Count == 0) continue;
                var columns = Columns(goalies);
                var table = sheet.Add(new DataTable<StatsRow>($"league {(goalies ? "goalies" : "skaters")} {_show}", columns, some, r => r.Player.Id, (r, shown) => Open(r, shown), r => r.Team != null && r.Team.Id == Frame.Overview!.MyTeam?.Id, _show == 0 ? goalies ? "W" : "P" : _show == 1 ? "OVR" : "Salary", 30), tables.Count > 0 ? "after" : "");
                tables.Add(table);
            }
            if (tables.Count == 0)
            {
                sheet.Text(_playoffs ? "Nobody has played in the playoffs." : _view == 2 && s.Skaters.All(r => r.Skater == null) ? "The rookies turn up here once they've played." : "Nobody like that.", "dim");
                return;
            }
            tables[0].Lead();
            _sort = tables[0].SortNext;
        }

        private void Open(StatsRow r, IReadOnlyList<StatsRow> shown)
        {
            if (r.Now == null) Frame.Say($"{r.Player.Name} has retired.");
            else Frame.OpenPlayer(r.Player.Id, shown.Where(x => x.Now != null).Take(200).Select(x => x.Player.Id).ToList());
        }

        private List<Column<StatsRow>> Columns(bool goalies)
        {
            static Column<StatsRow> Now(Column<PlayerInfo> c) => Cells.Over<StatsRow, PlayerInfo>(c, r => r.Now);
            var c = new List<Column<StatsRow>>
            {
                new Column<StatsRow> { Width = 44, Place = true, Class = _ => "soft" },
                new Column<StatsRow>
                {
                    Title = "Name", Width = 226, Left = true, ByName = r => r.Now != null ? $"{r.Now.LastName} {r.Now.FirstName}" : r.Player.LastName,
                    Draw = (cell, r) =>
                    {
                        cell.Text(r.Player.Name, "cell-name");
                        if (r.Now == null) cell.Text("retired", "cell-small soft");
                        else if (r.Now.Injury != null) cell.Add(new Label(r.Now.DayToDay ? "Day to day" : "Hurt") { tooltip = $"{r.Now.Injury}. {Words.Out(r.Now)}." }, "cell-note");
                    },
                },
                Cells.Team<StatsRow>("Team", r => r.Team, 168, "Free agent"),
                new Column<StatsRow> { Title = "Pos", Help = "Every position he plays, his best first", Width = 80, Left = true, ByName = r => r.Player.Pos, Text = r => r.Now?.Positions ?? r.Player.Pos },
                new Column<StatsRow> { Title = "Age", Width = 46, By = r => r.Age ?? Cells.None, Text = r => r.Age is double a ? Words.N(a) : "" },
                Now(Cells.Overall<PlayerInfo>(p => p)), Now(Cells.Potential<PlayerInfo>(p => p)),
            };
            if (_show == 1)
            {
                c.AddRange(TeamScreen.Columns(2, goalies).Skip(5).Select(Now));
                return c;
            }
            if (_show == 2)
            {
                c.Add(Now(Cells.Salary<PlayerInfo>(p => p)));
                c.Add(Now(Cells.Years<PlayerInfo>(p => p)));
                c.Add(Now(Cells.Written<PlayerInfo>("Kind", "A two-way deal pays less while he's on the farm", Words.Deal, 120)));
                c.Add(Now(Cells.Written<PlayerInfo>("After that", "What he is when it ends", p => Words.Then(p.ExpiresAs), 220)));
                c.Add(Now(Cells.Written<PlayerInfo>("Style", "The kind of player he is", Words.Style, 130)));
                c.Add(Now(Cells.Number<PlayerInfo>("Value", "What he'd be worth to other teams, out of 100", p => p.TradeValue, width: 70)));
                if (goalies)
                {
                    c.Add(G("W", "Wins", g => g.W, style: "strong"));
                    c.Add(G("SV%", "Save percentage", g => g.SavePct ?? 0, g => Words.Pct(g.SavePct)));
                }
                else
                {
                    c.Add(S("GP", "Games played", x => x.Gp));
                    c.Add(S("P", "Points", x => x.P, style: "strong"));
                }
                return c;
            }
            if (goalies)
            {
                c.Add(G("GP", "Games played", g => g.Gp));
                c.Add(G("W", "Wins", g => g.W, style: "strong"));
                c.Add(G("L", "Losses, not counting overtime's", g => g.L));
                c.Add(G("OTL", "Losses in overtime or a shootout", g => g.Otl));
                c.Add(G("SV%", "Save percentage", g => g.SavePct ?? 0, g => Words.Pct(g.SavePct), 74, "strong"));
                c.Add(G("GAA", "Goals against a game", g => -(g.Average ?? 99), g => Words.Average(g.Average), 74));
                c.Add(G("SO", "Shutouts", g => g.So));
                c.Add(G("Shots", "Shots against", g => g.Sa, width: 80));
                c.Add(G("Saves", "", g => g.Sa - g.Ga, width: 80));
                c.Add(G("GA", "Goals against", g => g.Ga));
                c.Add(G("Ice time", "Ice time a game", g => g.Gp > 0 ? g.Toi / g.Gp : 0, g => Words.Time(g.Gp > 0 ? g.Toi / g.Gp : 0), 90));
                return c;
            }
            c.Add(S("GP", "Games played", x => x.Gp, width: 48));
            c.Add(S("G", "Goals", x => x.G, width: 44));
            c.Add(S("A", "Assists", x => x.A, width: 44));
            c.Add(S("P", "Points", x => x.P, width: 48, style: "strong"));
            c.Add(S("P/GP", "Points a game", x => x.Gp > 0 ? x.P / x.Gp : 0, x => Words.Average(x.Gp > 0 ? x.P / x.Gp : 0), 56));
            c.Add(S("+/−", "Goals for less goals against at even strength", x => x.Pm, x => Words.Signed(x.Pm), 50));
            c.Add(S("PIM", "Penalty minutes", x => x.Pim));
            c.Add(S("PPG", "Power-play goals", x => x.Ppg));
            c.Add(S("PPP", "Power-play points", x => x.Ppg + x.Ppa));
            c.Add(S("SHG", "Short-handed goals", x => x.Shg, spare: 5));
            c.Add(S("GWG", "Game-winning goals", x => x.Gwg, width: 54, spare: 4));
            c.Add(S("Shots", "Shots on goal", x => x.Sog, width: 60));
            c.Add(S("Sh%", "How many of his shots go in", x => x.Sog > 0 ? x.G / x.Sog : Cells.None, x => x.Sog > 0 ? One(x.G / x.Sog * 100) : "–", 54, 3));
            c.Add(S("Hits", "", x => x.Hits));
            c.Add(S("Blk", "Shots blocked", x => x.Blk));
            c.Add(S("FO%", "Faceoffs won", x => x.Fow + x.Fol >= 10 ? x.Fow / (x.Fow + x.Fol) : Cells.None, x => x.Fow + x.Fol >= 10 ? Words.N(x.Fow / (x.Fow + x.Fol) * 100) : "–", 54, 2));
            c.Add(S("Ice time", "Ice time a game", x => x.PerGame, x => Words.Time(x.PerGame), 80));
            return c;
        }

        // ------------------------------------------------------------------ who's coming up

        private void Prospects(VisualElement sheet, MinorsPage m)
        {
            var tables = new List<DataTable<MinorRow>>();
            foreach (var goalies in new[] { false, true })
            {
                var rows = goalies ? m.Goalies : m.Skaters;
                if (rows.Count == 0) continue;
                var columns = new List<Column<MinorRow>>
                {
                    new Column<MinorRow> { Width = 44, Place = true, Class = _ => "soft" }, Cells.Name<MinorRow>(r => r.Player, 230, goalies ? "Goalies" : "Skaters"), Cells.Pos<MinorRow>(r => r.Player), Cells.Number<MinorRow>("Age", "", r => r.Age, width: 50),
                    Cells.Overall<MinorRow>(r => r.Player), Cells.Potential<MinorRow>(r => r.Player), Cells.Written<MinorRow>("Could be", "What your scouts see him becoming", r => r.Player.Projection, 190, 3), Cells.Written<MinorRow>("Playing for", "", r => r.Club == "" ? r.LeagueName : $"{r.Club}, {r.LeagueName}", 210),
                };
                if (_undrafted)
                    columns.Add(new Column<MinorRow> { Title = "Watching", Help = "He's on your list for the draft. His page puts him on it.", Width = 100, By = r => r.Watched ? 1 : 0, Text = r => r.Watched ? "Yes" : "", Class = _ => "ends" });
                else
                {
                    columns.Add(Cells.Team<MinorRow>("Belongs to", r => r.Org, 180));
                    columns.Add(new Column<MinorRow> { Title = "Drafted", Width = 130, Left = true, Spare = 1, By = r => r.Draft is { } d ? -(d.Season * 1000 + d.Overall) : Cells.None, Text = r => r.Draft is { } d ? $"{Words.N(d.Season)}, {Words.Place((int)d.Overall)}" : "" });
                }
                columns.Add(Cells.Number<MinorRow>("GP", "Games played", r => r.Gp));
                if (goalies)
                {
                    columns.Add(Cells.Number<MinorRow>("W", "Wins", r => r.W, style: "strong"));
                    columns.Add(Cells.Number<MinorRow>("SV%", "Save percentage", r => r.SavePct ?? 0, r => Words.Pct(r.SavePct)));
                    columns.Add(Cells.Number<MinorRow>("SO", "Shutouts", r => r.So));
                    columns.Add(Cells.Gap<MinorRow>(56));
                }
                else
                {
                    columns.Add(Cells.Number<MinorRow>("G", "Goals", r => r.G));
                    columns.Add(Cells.Number<MinorRow>("A", "Assists", r => r.A));
                    columns.Add(Cells.Number<MinorRow>("P", "Points", r => r.P, style: "strong"));
                    columns.Add(Cells.Number<MinorRow>("PIM", "Penalty minutes", r => r.Pim));
                }
                var mine = Frame.Overview!.MyTeam?.Id;
                tables.Add(sheet.Add(new DataTable<MinorRow>($"minors {goalies}", columns, rows, r => r.Player.Id, (r, shown) => Frame.OpenPlayer(r.Player.Id, shown.Select(x => x.Player.Id).ToList()), r => r.Org != null && r.Org.Id == mine, goalies ? "W" : "P", 30), tables.Count > 0 ? "after" : ""));
            }
            if (tables.Count == 0)
            {
                sheet.Text("Nobody has played yet this season.", "dim");
                return;
            }
            tables[0].Lead();
            _sort = tables[0].SortNext;
        }

        // ------------------------------------------------------------------ the teams

        private void Teams(VisualElement sheet, List<TeamStatsRow> all)
        {
            static Column<TeamStatsRow> N(string title, string help, Func<TeamStatsRow, double> by, Func<TeamStatsRow, string>? text = null, int width = 70, string style = "") => Cells.Number(title, help, by, text, width, 0, style);
            static double Each(TeamStatsRow r, double of) => r.Games > 0 ? of / r.Games : 0;
            static double Goals(TeamStatsRow r, double of) => r.Record.Gp > 0 ? of / r.Record.Gp : 0;
            var mine = Frame.Overview!.MyTeam?.Id;
            var table = sheet.Add(new DataTable<TeamStatsRow>("team stats", new List<Column<TeamStatsRow>>
            {
                new Column<TeamStatsRow> { Width = 44, Place = true, Class = _ => "soft" },
                new Column<TeamStatsRow>
                {
                    Title = "Team", Width = 270, Left = true, ByName = r => r.Record.Team.City,
                    Draw = (cell, r) =>
                    {
                        cell.Logo(r.Record.Team, "crest-row");
                        cell.Text($"{r.Record.Team.City} {r.Record.Team.Name}", "cell-name");
                    },
                },
                N("GP", "Games played", r => r.Record.Gp, width: 54), N("PTS", "Points", r => r.Record.Pts, width: 60, style: "strong"), N("Goals", "Goals a game", r => Goals(r, r.Record.Gf), r => Words.Average(Goals(r, r.Record.Gf))),
                N("Against", "Goals against a game", r => -Goals(r, r.Record.Ga), r => Words.Average(Goals(r, r.Record.Ga)), 78), N("Diff", "Goals scored, less those let in", r => r.Record.Gf - r.Record.Ga, r => Words.Signed(r.Record.Gf - r.Record.Ga), 60),
                N("PP%", "Power plays that end in a goal", r => r.PpPct ?? 0, r => r.PpPct is double p ? One(p * 100) : "–", style: "strong"), N("PP", "Its place in the league on the power play", r => -r.PpRank, r => r.PpRank > 0 ? Words.Place(r.PpRank) : "", 60, "soft"),
                N("PK%", "Penalties killed", r => r.PkPct ?? 0, r => r.PkPct is double p ? One(p * 100) : "–", style: "strong"), N("PK", "Its place in the league killing penalties", r => -r.PkRank, r => r.PkRank > 0 ? Words.Place(r.PkRank) : "", 60, "soft"),
                N("Shots", "Shots a game", r => Each(r, r.Sf), r => One(Each(r, r.Sf))), N("Allowed", "Shots against a game", r => -Each(r, r.Sa), r => One(Each(r, r.Sa)), 80), N("PIM", "Penalty minutes a game", r => Each(r, r.Pim), r => One(Each(r, r.Pim)), 60),
                N("FO%", "Faceoffs won", r => r.Fo > 0 ? r.Fow / r.Fo : 0, r => r.Fo > 0 ? One(r.Fow / r.Fo * 100) : "–"),
            }, all, r => $"team {r.Record.Team.Id}", (r, _) => Frame.OpenTeam(r.Record.Team.Id), r => r.Record.Team.Id == mine, "PTS", 27), "");
            table.Lead();
            _sort = table.SortNext;
        }

        // ------------------------------------------------------------------ the best at each thing

        private void Best(VisualElement sheet, StatsPage s)
        {
            if (s.Awards.Count > 0)
            {
                sheet.Text($"Trophies, {When}", "section in");
                var won = sheet.Box("trophies");
                foreach (var a in s.Awards)
                {
                    var box = won.Press("", () =>
                    {
                        if (a.Player is { } p && s.Skaters.Concat(s.Goalies).FirstOrDefault(r => r.Player.Id == p.Id) is { Now: not null }) Frame.OpenPlayer(p.Id);
                        else if (a.Player == null && a.Team != null) Frame.OpenTeam(a.Team.Id);
                    }, "trophy opens");
                    box.name = $"trophy {a.Trophy}";
                    if (a.Team != null) box.Logo(a.Team, "crest-pick");
                    var words = box.Box("star-words");
                    words.Text(a.Trophy, "who-text");
                    words.Text(a.Player?.Name ?? a.Team?.City ?? "–", "cell-name");
                    words.Text(a.Note, "dim small");
                }
            }
            var most = s.Goalies.Select(r => r.Goalie?.Gp ?? 0).DefaultIfEmpty(0).Max();
            var regular = s.Goalies.Where(r => r.Goalie is { } g && g.Gp >= most * 0.3).ToList();
            var played = s.Skaters.Where(r => r.Skater != null).ToList();
            if (played.Count == 0)
            {
                sheet.Text(_playoffs ? "Nobody has played in the playoffs." : "Nobody has played yet.", "dim");
                return;
            }
            var all = sheet.Box("boards");
            var first = true;
            void Board(string title, string words, IEnumerable<StatsRow> from, Func<StatsRow, double> by, Func<StatsRow, string>? text = null)
            {
                var board = all.Box("board");
                board.Text(title, "section");
                board.Text(words, "who-text");
                var rows = from.OrderByDescending(by).Take(5).ToList();
                foreach (var r in rows)
                {
                    var row = board.Press("", () => Open(r, rows), "line opens leader" + (first ? " first" : ""));
                    row.name = $"{title} {r.Player.Id}";
                    first = false;
                    if (r.Team != null) row.Logo(r.Team, "crest-row");
                    else row.Box("crest crest-row");
                    row.Text(r.Player.Name, "line-name strong");
                    row.Text(r.Team?.City ?? (r.Now == null ? "retired" : "free agent"), "leader-team");
                    row.Text(text?.Invoke(r) ?? Words.N(by(r)), "line-end");
                }
            }
            Board("Points", "The Art Ross", played, r => r.Skater!.P);
            Board("Goals", "The Rocket Richard", played, r => r.Skater!.G);
            Board("Assists", "", played, r => r.Skater!.A);
            Board("Defensemen", "By points, for the Norris", played.Where(r => r.Player.Pos == "D"), r => r.Skater!.P);
            Board("Goalies", "By save percentage, for the Vezina", regular, r => r.Goalie!.SavePct ?? 0, r => Words.Pct(r.Goalie!.SavePct));
            Board("Rookies", "By points, for the Calder", played.Where(r => r.Rookie), r => r.Skater!.P);
            Board("Plus-minus", "At even strength", played, r => r.Skater!.Pm, r => Words.Signed(r.Skater!.Pm));
            Board("Shutouts", "", s.Goalies.Where(r => r.Goalie is { So: > 0 }), r => r.Goalie!.So);
            Board("Winning goals", "", played, r => r.Skater!.Gwg);
            Board("Hits", "", played, r => r.Skater!.Hits);
            Board("Blocked shots", "", played, r => r.Skater!.Blk);
            Board("Goals on the power play", "", played, r => r.Skater!.Ppg);
        }
    }
}
