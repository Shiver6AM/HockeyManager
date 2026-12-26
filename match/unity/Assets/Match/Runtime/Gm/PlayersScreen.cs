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
        private static readonly string[] Shows = { "Stats", "Ratings", "Contract" }, Positions = { "All", "F", "C", "LW", "RW", "D" }, Whose = { "Everyone", "My team", "Free agents", "Active only" }, Ages = { "Any", "Under 23", "23 to 29", "30 and up" }, Kids = { "All", "F", "D" };
        private static int _view, _show, _pos, _whose, _age, _kids;
        private static bool _undrafted;
        /// <summary>Which numbers: null for the season that's on.</summary>
        private static double? _season;
        private static bool _ever, _playoffs;
        private static ILeague? _of;

        public override string Title => "Players";
        public override string Tab => "Players";
        public override bool Turns => true;
        public override string Press => _view == 4 ? "Team page" : "Player page";
        // (The same as over the table, for a gamepad that's a long way down it.)
        public override string? Option => !Device.Pad || _view == 4 ? null : _view == 5 ? "Season" : "What to show";
        public override bool Sorts => _sort != null;
        private Action<int>? _sort;

        protected override async Task<PlayersData> Read(ILeague league)
        {
            // (Another league starts from the beginning.)
            if (!ReferenceEquals(_of, league)) (_of, _season, _ever, _playoffs, _whose, _undrafted) = (league, null, false, Frame.Overview?.Phase == "playoffs", 0, false);
            var (view, ask, undrafted) = (_view, new StatsAsk { Season = _season, AllTime = _ever, Playoffs = _playoffs && CanPlayoffs }, _undrafted);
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
                yield return (When, _playoffs && CanPlayoffs ? "playoffs" : "", false);
                if (Data.Stats is { } s && _view < 3) yield return (Rows(s).Count.ToString("#,0"), _view == 1 ? "goalies" : _view == 2 ? "rookies" : "skaters", false);
                if (Data.Minors is { } m && _undrafted) yield return (Words.N(m.Watching), "on your list to watch", false);
            }
        }

        // ------------------------------------------------------------------ what to show

        private List<double> Seasons => Data.Stats?.Seasons ?? Data.Minors?.Seasons ?? new List<double>();
        private double Season => _season ?? Frame.Overview!.Season;
        private bool CanPlayoffs => _view is not (3 or 4) && (_view != 2 && _ever || _season != null || Frame.Overview!.Phase != "regular-season");

        /// <summary>One choice out of a few, done with one press. The gamepad stays on it when the page is drawn again.</summary>
        private void Pick(VisualElement into, string label, string[] options, int now, Action<int> set, bool asks = false) => into.Pick(label, options, now, i =>
        {
            set(i);
            (At, Scroll) = ($"{label} {options[i]}", Vector2.zero);
            if (asks) Frame.Again();
            else Frame.Reframe();
        }).Query<Button>().ForEach(b => b.name = $"{label} {b.text}");

        /// <summary>Who's in the table and what's said of them.</summary>
        private void Filters(VisualElement into)
        {
            if (_view < 3)
            {
                Pick(into, "Show", Shows, _show, i => _show = i);
                if (_view != 1) Pick(into, "Position", Positions, _pos, i => _pos = i);
                Pick(into, "Who", _ever && _view != 2 ? Whose : Whose.Take(3).ToArray(), _whose, i => _whose = i);
                if (_view != 2) Pick(into, "Age", Ages, _age, i => _age = i);
            }
            else if (_view == 3)
            {
                Pick(into, "Players", new[] { "Top 100 prospects", "Top 100 undrafted" }, _undrafted ? 1 : 0, i => _undrafted = i == 1, true);
                Pick(into, "Position", Kids, _kids, i => _kids = i);
            }
        }

        private void SetYear(double? season, bool ever)
        {
            (_season, _ever, At, Scroll) = (season == Frame.Overview!.Season ? null : season, ever, null, Vector2.zero);
            if (!_ever && _whose == 3) _whose = 0;
            Frame.Again();
        }

        private void Another(int by)
        {
            var at = Seasons.IndexOf(Season) - by; // (the latest is first)
            if (at >= 0 && at < Seasons.Count) SetYear(Seasons[at], false);
        }

        /// <summary>Which season, on the bar along the top.</summary>
        private void Year(VisualElement bar)
        {
            if (_view == 4) return;
            var (ever, at) = (_ever && _view is not (2 or 3), Seasons.IndexOf(Season));
            if (CanPlayoffs)
                foreach (var playoffs in new[] { false, true })
                {
                    var b = bar.Press(playoffs ? "Playoffs" : "Regular season", () =>
                    {
                        if (_playoffs == playoffs) return;
                        (_playoffs, Scroll) = (playoffs, Vector2.zero);
                        Frame.Again();
                    }, "choice-word" + (_playoffs == playoffs ? " on" : ""));
                    b.name = playoffs ? "in the playoffs" : "in the season";
                }
            bar.Box("choice-gap");
            if (!ever)
            {
                var before = bar.Press("‹", () => Another(-1), "solid step");
                (before.name, before.tooltip) = ("before", "The season before");
                before.SetEnabled(at >= 0 && at < Seasons.Count - 1);
                bar.Text(Words.Season(Season), "bar-words strong");
                var after = bar.Press("›", () => Another(1), "solid step");
                (after.name, after.tooltip) = ("after", "The season after");
                after.SetEnabled(at > 0);
            }
            if (_view is not (2 or 3)) bar.Press(ever ? "One season" : "All time", () => SetYear(null, !ever), "solid").name = "all time";
        }

        public override void Opt()
        {
            if (Option == null) return;
            var panel = Frame.OpenAsk(Option);
            Filters(panel);
            var seasons = Seasons.Take(5).ToList();
            var all = _view is 0 or 1 or 5;
            var now = _ever && all ? seasons.Count : Math.Max(0, seasons.IndexOf(Season));
            if (seasons.Count > 1 || all)
                panel.Pick("Season", seasons.Select(Words.Season).Concat(all ? new[] { "All time" } : Array.Empty<string>()).ToList(), now, i => SetYear(i == seasons.Count ? (double?)null : seasons[i], i == seasons.Count));
            if (CanPlayoffs)
                panel.Pick("Games", new[] { "Season", "Playoffs" }, _playoffs ? 1 : 0, i =>
                {
                    (_playoffs, At, Scroll) = (i == 1, null, Vector2.zero);
                    Frame.Again();
                });
            panel.Box("ask-foot").Press("Done", () => Frame.Shut(), "solid first").name = "done";
            Frame.LandOn("done");
        }

        // ------------------------------------------------------------------ the views

        internal override void Draw(VisualElement into)
        {
            var sheet = into.Box(_view == 5 ? "roster whole" : "roster");
            var bar = sheet.Views(Views, _view, Show);
            Year(bar);
            if (Option != null) bar.Option(Option, Opt);
            _sort = null;
            if (_view < 4) Filters(sheet.Box("filters"));
            if (_view == 3 && Data.Minors != null) Prospects(sheet, Data.Minors);
            else if (_view == 4 && Data.Teams != null) Teams(sheet, Data.Teams);
            else if (_view == 5 && Data.Stats != null) Best(sheet, Data.Stats);
            else if (_view < 3 && Data.Stats != null) Players(sheet, Data.Stats);
        }

        private List<StatsRow> Rows(StatsPage s)
        {
            var mine = Frame.Overview!.MyTeam?.Id;
            var rows = _view == 1 ? s.Goalies : _view == 2 ? s.Skaters.Concat(s.Goalies).Where(r => r.Rookie) : s.Skaters;
            if (_view != 1 && _pos > 0) rows = rows.Where(r => r.Now != null ? r.Now.Positions.Split(new[] { ' ', ',', '/' }).Any(p => Plays(p, Positions[_pos])) || Plays(r.Player.Pos, Positions[_pos]) : Plays(r.Player.Pos, Positions[_pos]));
            if (_whose == 1) rows = rows.Where(r => mine != null && r.Team?.Id == mine);
            if (_whose == 2) rows = rows.Where(r => r.Now is { Team: null });
            if (_whose == 3) rows = rows.Where(r => r.Now != null);
            if (_view != 2 && _age > 0) rows = rows.Where(r => r.Age is double a && (_age == 1 ? a < 23 : _age == 2 ? a is >= 23 and < 30 : a >= 30));
            return rows.ToList();
        }

        private static bool Plays(string pos, string group) => group switch { "All" => true, "F" => pos is "C" or "LW" or "RW", _ => pos == group };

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
                sheet.Text(_playoffs && CanPlayoffs ? "Nobody has played in the playoffs." : _view == 2 && s.Skaters.All(r => r.Skater == null) ? "The rookies turn up here once they've played." : "Nobody like that.", "dim");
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
                    Title = "Name", Width = 204, Left = true, ByName = r => r.Now != null ? $"{r.Now.LastName} {r.Now.FirstName}" : r.Player.LastName,
                    Draw = (cell, r) =>
                    {
                        cell.Text(r.Player.Name, "cell-name");
                        if (r.Now == null) cell.Text("retired", "cell-small soft");
                        else if (r.Now.Injury != null) cell.Add(new Label(r.Now.DayToDay ? "Day to day" : "Hurt") { tooltip = $"{r.Now.Injury}. {Words.Out(r.Now)}." }, "cell-note");
                    },
                },
                Cells.Team<StatsRow>("Team", r => r.Team, 158, "Free agent"),
                new Column<StatsRow> { Title = "Pos", Help = "Every position he plays, his best first", Width = 76, Left = true, ByName = r => r.Player.Pos, Text = r => r.Now?.Positions ?? r.Player.Pos },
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
                c.Add(G("GS", "Games started", g => g.Gs));
                c.Add(G("W", "Wins", g => g.W, style: "strong"));
                c.Add(G("L", "Losses, not counting overtime's", g => g.L));
                c.Add(G("OTL", "Losses in overtime or a shootout", g => g.Otl));
                c.Add(G("Shots", "Shots against", g => g.Sa, width: 80));
                c.Add(G("GA", "Goals against", g => g.Ga));
                c.Add(G("SV%", "Save percentage", g => g.SavePct ?? 0, g => Words.Pct(g.SavePct), 74, "strong"));
                c.Add(G("GAA", "Goals against a game", g => -(g.Average ?? 99), g => Words.Average(g.Average), 74));
                c.Add(G("SO", "Shutouts", g => g.So));
                c.Add(G("Minutes", "", g => g.Toi / 60, g => Math.Round(g.Toi / 60).ToString("#,0", CultureInfo.InvariantCulture), 90));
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
            c.Add(S("FO%", "Faceoffs won, for those who have taken 20", x => x.Fow + x.Fol >= 20 ? x.Fow / (x.Fow + x.Fol) : Cells.None, x => x.Fow + x.Fol >= 20 ? One(x.Fow / (x.Fow + x.Fol) * 100) : "–", 54, 2));
            c.Add(S("Ice time", "Ice time a game", x => x.PerGame, x => Words.Time(x.PerGame), 80));
            return c;
        }

        // ------------------------------------------------------------------ who's coming up

        private void Prospects(VisualElement sheet, MinorsPage m)
        {
            sheet.Text(_undrafted ? $"Players who hadn't been drafted yet, in every league. Watch puts one on your list for the draft ({Words.N(m.Watching)} of 100)." : "Drafted players outside the league: junior, college, Europe and the farm teams.", "dim");
            var tables = new List<DataTable<MinorRow>>();
            foreach (var goalies in new[] { false, true })
            {
                var rows = goalies ? m.Goalies : m.Skaters.Where(r => Plays(r.Player.Pos, Kids[_kids])).ToList();
                if (rows.Count == 0) continue;
                var columns = new List<Column<MinorRow>>
                {
                    new Column<MinorRow> { Width = 44, Place = true, Class = _ => "soft" }, Cells.Name<MinorRow>(r => r.Player, 210, goalies ? "Goalies (5+ games)" : "Skaters"), Cells.Pos<MinorRow>(r => r.Player), Cells.Number<MinorRow>("Age", "", r => r.Age, width: 50),
                    Cells.Overall<MinorRow>(r => r.Player), Cells.Potential<MinorRow>(r => r.Player), Cells.Written<MinorRow>("Could be", "What your scouts see him becoming", r => r.Player.Projection, 170, 3), Cells.Written<MinorRow>("League", "", r => r.LeagueName, 90), Cells.Written<MinorRow>("Club", "", r => r.Club == "" ? "–" : r.Club, 140),
                };
                if (!_undrafted)
                {
                    columns.Add(Cells.Team<MinorRow>("Rights", r => r.Org, 160));
                    columns.Add(new Column<MinorRow> { Title = "Drafted", Width = 120, Left = true, Spare = 1, By = r => r.Draft is { } d ? -(d.Season * 1000 + d.Overall) : Cells.None, Text = r => r.Draft is { } d ? $"{Words.N(d.Season)}, {Words.Place((int)d.Overall)}" : "–" });
                }
                columns.Add(Cells.Number<MinorRow>("GP", "Games played", r => r.Gp));
                if (goalies)
                {
                    columns.Add(Cells.Number<MinorRow>("W", "Wins", r => r.W, style: "strong"));
                    columns.Add(Cells.Number<MinorRow>("SV%", "Save percentage", r => r.SavePct ?? 0, r => Words.Pct(r.SavePct)));
                    columns.Add(Cells.Number<MinorRow>("SO", "Shutouts", r => r.So));
                    columns.Add(Cells.Gap<MinorRow>(112));
                }
                else
                {
                    columns.Add(Cells.Number<MinorRow>("G", "Goals", r => r.G));
                    columns.Add(Cells.Number<MinorRow>("A", "Assists", r => r.A));
                    columns.Add(Cells.Number<MinorRow>("P", "Points", r => r.P, style: "strong"));
                    columns.Add(Cells.Number<MinorRow>("P/GP", "Points a game", r => r.Gp > 0 ? r.P / r.Gp : 0, r => Words.Average(r.Gp > 0 ? r.P / r.Gp : 0)));
                    columns.Add(Cells.Number<MinorRow>("PIM", "Penalty minutes", r => r.Pim));
                }
                if (_undrafted && rows.Exists(r => r.CanWatch))
                    columns.Add(Gm.Rows.Acts<MinorRow>(120, r => !r.CanWatch ? Array.Empty<RowAct>() : new[]
                    {
                        new RowAct(r.Watched ? "Watching" : "Watch", () => Frame.Do(Frame.League.WatchProspect(r.Player.Id, !r.Watched))) { On = r.Watched, Help = r.Watched ? "Take him off your list for the draft" : "Put him on your list for the draft" },
                    }));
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
            string Tone(int rank) => rank == 0 ? "strong" : rank <= Math.Round(all.Count / 4.0) ? "strong up" : rank > all.Count - Math.Round(all.Count / 4.0) ? "strong down" : "strong";
            static Column<TeamStatsRow> Toned(Column<TeamStatsRow> c, Func<TeamStatsRow, string> tone)
            {
                c.Class = tone;
                return c;
            }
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
                Toned(N("PP%", "Power plays that end in a goal", r => r.PpPct ?? 0, r => r.PpPct is double p ? One(p * 100) : "–"), r => Tone(r.PpRank)), N("PP", "Goals on the power play, out of how many", r => r.Ppg, r => $"{Words.N(r.Ppg)}/{Words.N(r.Ppo)}", 78, "soft"),
                Toned(N("PK%", "Penalties killed", r => r.PkPct ?? 0, r => r.PkPct is double p ? One(p * 100) : "–"), r => Tone(r.PkRank)), N("PK", "Goals let in short-handed, out of how many times", r => -r.Ppga, r => $"{Words.N(r.Ppga)}/{Words.N(r.Tsh)}", 78, "soft"),
                N("Shots", "Shots a game", r => Each(r, r.Sf), r => One(Each(r, r.Sf))), N("Allowed", "Shots against a game", r => -Each(r, r.Sa), r => One(Each(r, r.Sa)), 80), N("PIM", "Penalty minutes a game", r => Each(r, r.Pim), r => One(Each(r, r.Pim)), 60),
                N("FO%", "Faceoffs won", r => r.Fo > 0 ? r.Fow / r.Fo : 0, r => r.Fo > 0 ? One(r.Fow / r.Fo * 100) : "–"),
            }, all, r => $"team {r.Record.Team.Id}", (r, _) => Frame.OpenTeam(r.Record.Team.Id), r => r.Record.Team.Id == mine, "PTS", 27), "");
            table.Lead();
            _sort = table.SortNext;
            var (kept, played) = (all.Sum(r => r.Games) / 2, all.Sum(r => r.Record.Gp) / 2);
            sheet.Text("Green is the best quarter of the league, red the worst." + (kept < played ? $" Shots, power plays, penalties and faceoffs are from {Words.N(kept)} of the {Words.N(played)} games played." : ""), "dim");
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
            var played = s.Skaters.Where(r => r.Skater != null).ToList();
            if (played.Count == 0)
            {
                sheet.Text(_playoffs && CanPlayoffs ? "Nobody has played in the playoffs." : "Nobody has played yet.", "dim");
                return;
            }
            var least = Math.Max(1, Math.Round(played.Max(r => r.Skater!.Gp) * 0.3));
            var regular = s.Goalies.Where(r => r.Goalie is { } g && g.Gp >= least).ToList();
            VisualElement all = null!;
            var first = true;
            void Board(string title, string words, IEnumerable<StatsRow> from, Func<StatsRow, double> by, Func<StatsRow, string>? text = null, int most = 10)
            {
                var board = all.Box("board");
                board.Text(title, "section");
                if (words != "") board.Text(words, "who-text");
                var rows = from.OrderByDescending(by).Take(most).ToList();
                foreach (var r in rows)
                {
                    var row = board.Press("", () => Open(r, rows), "line opens leader" + (first ? " first" : ""));
                    row.name = $"{title} {r.Player.Id}";
                    first = false;
                    row.Text($"{rows.IndexOf(r) + 1}", "leader-place");
                    row.Text(r.Player.Name, "line-name" + (r == rows[0] ? " strong" : ""));
                    row.Text(r.Player.Pos, "leader-pos");
                    if (r.Team != null) row.Logo(r.Team, "crest-row");
                    else row.Box("crest crest-row");
                    row.Text(r.Team?.Abbr ?? (r.Now == null ? "Ret." : "FA"), "leader-team");
                    row.Text(text?.Invoke(r) ?? Words.N(by(r)), "line-end");
                }
            }
            all = sheet.Box("boards");
            Board("Points", "", played, r => r.Skater!.P);
            Board("Goals", "", played, r => r.Skater!.G);
            Board("Assists", "", played, r => r.Skater!.A);
            Board("Plus/minus", "", played, r => r.Skater!.Pm, r => Words.Signed(r.Skater!.Pm));
            Board("Power-play goals", "", played, r => r.Skater!.Ppg);
            Board("Hits", "", played, r => r.Skater!.Hits);
            sheet.Text($"Goalies, {Words.Some(least, "game")} or more", "section in");
            all = sheet.Box("boards four");
            Board("Wins", "", regular, r => r.Goalie!.W);
            Board("Save percentage", "", regular, r => r.Goalie!.SavePct ?? 0, r => Words.Pct(r.Goalie!.SavePct));
            Board("Goals against average", "", regular, r => -(r.Goalie!.Average ?? 99), r => Words.Average(r.Goalie!.Average));
            Board("Shutouts", "", regular, r => r.Goalie!.So);
            sheet.Text("And for the trophies", "section in");
            all = sheet.Box("boards four");
            Board("Defensemen", "By points", played.Where(r => r.Player.Pos == "D"), r => r.Skater!.P, null, 5);
            Board("Rookies", "By points", played.Where(r => r.Rookie), r => r.Skater!.P, null, 5);
            Board("Winning goals", "", played, r => r.Skater!.Gwg, null, 5);
            Board("Blocked shots", "", played, r => r.Skater!.Blk, null, 5);
        }
    }
}
