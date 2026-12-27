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
    /// <summary>One game: its score sheet if it has been played, or how the two compare if it hasn't.</summary>
    public sealed class GameScreen : LeaguePage<GamePage>
    {
        public readonly double Id;
        public GameScreen(double id) => Id = id;

        private GameInfo G => Data.Game;
        public override string Title => Data == null ? "Game" : !G.Played ? (G.Day == Frame.Overview!.Day ? "Tonight" : "Coming up") : G.Shootout ? "Final, shootout" : G.Overtime ? "Final, overtime" : "Final";
        public override string? Steps => "Another game";
        public override string Press => "Player page";
        public override string? Option => Data is { CanWatch: true } ? "Simcast" : null;

        protected override async Task<GamePage> Read(ILeague league) => await league.Game(Id).ConfigureAwait(false) ?? throw new InvalidOperationException("That game isn't on the schedule any more.");

        public override bool Sorts => _sort != null;
        private Action<int>? _sort;
        public override void Sort(int by) => _sort?.Invoke(by);

        public override void Opt() => Frame.Go(new WatchScreen(Id));

        public override void Step(int by)
        {
            if (Data != null && (by > 0 ? Data.After : Data.Before) is double to) Frame.Swap(new GameScreen(to));
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                yield return (Words.Date(Data.Season, G.Day), "", false);
                if (Data.Series is { } s) yield return (s.Round == 4 ? "The Final" : $"Round {Words.N(s.Round)}", $"game {Words.N(G.Number ?? 1)}", false);
                if (G.PlayedFor is { } by) yield return ("Played", $"on the ice, {by.Level}", false);
                if (Data.Hurt.Count > 0) yield return (Words.N(Data.Hurt.Count), "hurt", false);
            }
        }

        internal override void Draw(VisualElement into)
        {
            var sheet = into.Box("roster game");
            _sort = null;
            if (!Device.Pad)
            {
                var bar = sheet.Box("game-steps");
                if (Data.Before != null) bar.Press("‹", () => Step(-1), "solid step").name = "before";
                if (Data.After != null) bar.Press("›", () => Step(1), "solid step").name = "after";
            }
            Heads(sheet);
            if (!G.Played) Ahead(sheet);
            else if (!Data.Kept) sheet.Text("Nothing else was kept of this one.", "dim");
            else After(sheet);
        }

        private void Heads(VisualElement sheet)
        {
            var top = sheet.Box("game-top");
            void Side(GameTeam t, bool home)
            {
                var club = top.Press("", () => Frame.OpenTeam(t.Team.Id), "game-club opens" + (home ? " home-side" : ""));
                club.name = $"team {t.Team.Id}";
                var words = club.Box("game-club-words");
                words.Text(t.Team.City, "game-city");
                words.Text($"{(home ? "Home" : "Away")}: {t.Team.Name}, {Words.Record(t.Record)}", "who-text");
                club.Logo(t.Team, "crest-game");
            }
            Side(Data.Away, false);
            var middle = top.Box("game-score");
            if (G.Played)
            {
                middle.Text(Words.N(G.AwayScore), "game-goals" + (G.AwayScore > G.HomeScore ? "" : " lost"));
                middle.Text(Words.N(G.HomeScore), "game-goals" + (G.HomeScore > G.AwayScore ? "" : " lost"));
            }
            else middle.Text("at", "game-at");
            Side(Data.Home, true);
        }

        private static string Period(double p) => p <= 3 ? Words.Place((int)p) : "OT";

        /// <summary>The clock counts down, so a goal's time is what was left. (As it's written on the website: how far into the period.)</summary>
        private static string At(double seconds) => Words.Time(seconds);

        // ------------------------------------------------------------------ how it went

        private void After(VisualElement sheet)
        {
            var (a, h) = (Data.Away, Data.Home);
            var tiles = sheet.Box("tiles");
            void Tile(string what, string away, string home)
            {
                var tile = tiles.Box("tile");
                tile.Text(what, "tile-what");
                tile.Text($"{away} – {home}", "tile-how");
            }
            Tile("Shots", Words.N(a.Shots), Words.N(h.Shots));
            Tile("Power play", $"{Words.N(a.PpGoals)}/{Words.N(a.PpChances)}", $"{Words.N(h.PpGoals)}/{Words.N(h.PpChances)}");
            Tile("Faceoffs", Words.N(a.Faceoffs), Words.N(h.Faceoffs));
            Tile("Hits", Words.N(a.Hits), Words.N(h.Hits));
            Tile("Blocks", Words.N(a.Blocks), Words.N(h.Blocks));
            Tile("Penalty minutes", Words.N(a.Pim), Words.N(h.Pim));
            Tile("Attempts", Words.N(a.Attempts), Words.N(h.Attempts));

            var mid = sheet.Box("game-middle");
            var left = mid.Box("game-left wide");
            left.Text("Scoring", "section");
            var men = a.Skaters.Concat(h.Skaters).Select(r => r.Player.Id).ToList();
            for (var period = 1.0; period <= Math.Max(3, Data.Goals.Select(g => g.Period).DefaultIfEmpty(3).Max()); period++)
            {
                var scored = Data.Goals.Where(g => g.Period == period).ToList();
                if (scored.Count == 0 && period > 3) continue;
                left.Text(Words.First(WatchedGame.Named(period, G.Series != null)), "goal-period");
                if (scored.Count == 0) left.Text("No scoring", "who-text soft");
                foreach (var g in scored)
                {
                    var row = left.Press("", () => Frame.OpenPlayer(g.Scorer.Id, men), "line opens goal" + (g == Data.Goals[0] ? " first" : ""));
                    row.name = $"goal {Data.Goals.IndexOf(g)}";
                    row.Text(At(g.Time), "goal-when");
                    row.Logo(g.TeamId == G.Home.Id ? G.Home : G.Away, "crest-row");
                    row.Text(g.Scorer.Name, "cell-name");
                    row.Text(g.Assists.Count == 0 ? "unassisted" : "from " + string.Join(" and ", g.Assists.Select(x => x.Name)), "goal-from");
                    var kind = g.Strength switch { "PP" => "Power play", "SH" => "Short-handed", "EN" => "Empty net", _ => "" };
                    row.Text(g.Winner && kind != "" ? $"{kind}, winner" : g.Winner ? "Winner" : kind, "line-end");
                }
            }
            if (G.Shootout) left.Text("Decided in a shootout.", "who-text spaced");

            var right = mid.Box("game-right");
            var over = Data.Goals.Any(g => g.Period > 3) || G.Overtime;
            var periods = new List<Column<GameTeam>> { new Column<GameTeam> { Width = 190, Left = true, Text = t => t.Team.City, Class = _ => "strong" } };
            for (var i = 1; i <= (over ? 4 : 3); i++)
            {
                var k = i;
                periods.Add(new Column<GameTeam> { Title = k > 3 ? "OT" : $"{k}", Width = 50, Text = t => Words.N(Data.Goals.Count(g => g.TeamId == t.Team.Id && (k > 3 ? g.Period > 3 : g.Period == k))) });
            }
            if (G.Shootout) periods.Add(new Column<GameTeam> { Title = "SO", Width = 50, Text = t => t.Goals > Math.Min(G.HomeScore, G.AwayScore) ? "1" : "0" });
            periods.Add(new Column<GameTeam> { Title = "Goals", Width = 64, Text = t => Words.N(t.Goals), Class = _ => "strong" });
            right.Add(new DataTable<GameTeam>("periods", periods, new[] { a, h }, t => $"by period {t.Team.Id}", tall: 30));
            if (Data.Stars.Count > 0)
            {
                right.Text("Three stars", "section spaced");
                var all = Data.Stars.Select(s => s.Player.Id).ToList();
                foreach (var (p, did) in Data.Stars)
                {
                    var star = right.Press("", () => Frame.OpenPlayer(p.Id, all), "line opens");
                    star.name = $"star {p.Id}";
                    star.Text(Words.Place(all.IndexOf(p.Id) + 1), "star-place");
                    star.Text(p.Name, "cell-name");
                    star.Text(p.Team?.Abbr ?? "", "star-team");
                    star.Text(did, "line-end soft-end");
                }
            }
            string Side(string teamId) => teamId == G.Home.Id ? G.Home.Abbr : G.Away.Abbr;
            right.Text("Penalties", "section spaced");
            if (Data.Penalties.Count == 0) right.Text("None", "who-text soft");
            foreach (var p in Data.Penalties)
            {
                var row = right.Box("penalty");
                row.Text($"{Period(p.Period)}  {At(p.Time)}", "goal-when");
                row.Text(Side(p.TeamId), "penalty-team");
                row.Text($"{p.Player.Name}, {p.What.ToLowerInvariant()}", "line-name");
                row.Text($"{Words.N(p.Minutes)} min", p.Minutes > 2 ? "penalty-minutes" : "penalty-minutes minor");
            }
            if (Data.Hurt.Count > 0) right.Text("Injuries", "section spaced");
            foreach (var (p, teamId, what, days) in Data.Hurt) right.Text($"{Side(teamId)}, {p.Name}: {what.ToLowerInvariant()}, {(days <= 1 ? "a day" : $"about {Words.N(days)} days")}", "who-text");

            var both = sheet.Box("game-men");
            var tables = new List<DataTable<GameRow>>();
            foreach (var t in new[] { a, h })
            {
                var side = both.Box("game-side");
                tables.Add(side.Add(Skaters(t, men), ""));
                side.Add(Goalies(t), "after");
            }
            DataTable<GameRow>.Joined(tables);
            _sort = tables[0].SortNext;
        }

        private static Column<GameRow> N(string title, string help, Func<GameRow, double> by, int width = 46, string style = "", Func<GameRow, string>? text = null) => Cells.Number(title, help, by, text, width, 0, style);

        private DataTable<GameRow> Skaters(GameTeam t, IReadOnlyList<string> men) => new DataTable<GameRow>("game men", new List<Column<GameRow>>
        {
            new Column<GameRow> { Title = "Skaters", Heading = $"{t.Team.City} {t.Team.Name}", Width = 210, Left = true, ByName = r => r.Player.LastName, Text = r => r.Player.Name, Class = _ => "strong" },
            new Column<GameRow> { Title = "Pos", Help = "Forwards, then the defense, by ice time", Width = 46, Left = true, By = r => r.Toi - (r.Player.Pos == "D" ? 100000 : 0), Text = r => r.Player.Pos },
            N("G", "Goals", r => r.G, 34), N("A", "Assists", r => r.A, 34), N("P", "Points", r => r.P, 34, "strong"), N("+/−", "Goals for less goals against at even strength", r => r.Pm, 46, "", r => Words.Signed(r.Pm)), N("Shots", "Shots on goal", r => r.Sog, 56), N("Hits", "", r => r.Hits),
            N("Blk", "Shots blocked", r => r.Blk), N("PIM", "Penalty minutes", r => r.Pim), N("FO", "Faceoffs won and lost", r => r.Fow + r.Fol > 0 ? r.Fow / (r.Fow + r.Fol) : Cells.None, 60, "", r => r.Fow + r.Fol > 0 ? $"{Words.N(r.Fow)}-{Words.N(r.Fol)}" : ""), N("Ice time", "", r => r.Toi, 76, "", r => Words.Time(r.Toi)),
        }, t.Skaters, r => r.Player.Id, (r, _) => Frame.OpenPlayer(r.Player.Id, men), by: "Pos", tall: 27);

        private DataTable<GameRow> Goalies(GameTeam t) => new DataTable<GameRow>("game goalies", new List<Column<GameRow>>
        {
            new Column<GameRow> { Title = "Goalies", Width = 256, Left = true, Text = r => r.Player.Name, Class = _ => "strong" },
            N("Shots", "Shots against", r => r.Sa, 80), N("GA", "Goals against", r => r.Ga, 60), N("SV%", "Save percentage", r => r.SavePct ?? 0, 80, "strong", r => Words.Pct(r.SavePct)), N("GAA", "Goals against, by the full game", r => -(r.Average ?? 99), 80, "", r => Words.Average(r.Average)),
            N("Ice time", "", r => r.Toi, 90, "", r => Words.Time(r.Toi)), new Column<GameRow> { Title = "Decision", Help = "Whose win or loss it is", Width = 88, Text = r => r.Decision },
        }, t.Goalies, r => r.Player.Id, (r, _) => Frame.OpenPlayer(r.Player.Id, t.Goalies.Select(x => x.Player.Id).ToList()), by: "Ice time", tall: 27);

        // ------------------------------------------------------------------ one still to come

        private void Ahead(VisualElement sheet)
        {
            var o = Frame.Overview!;
            var (a, h) = (Data.Away, Data.Home);
            var does = sheet.Box("game-does");
            var ours = G.Has(o.MyTeam?.Id);
            if (G.Day == o.Day && ours) does.Press("Go to the game", () => Frame.Tab("Home"), "solid first");
            if (Data.CanWatch && !Device.Pad) does.Press("Simcast", Opt, "solid" + (ours ? "" : " first"));
            if (Data.CanWatch && !Data.Simmed && Frame.Watches && !Frame.Running) does.Press("Watch in 3D", () => Frame.WatchOnIce(Id), "solid" + (Device.Pad && !ours ? " first" : "")).name = "on the ice";
            if (G.Day > o.Day && G.Series == null && o.CanAdvance) does.Press("Sim to this day", () => Frame.Advance(AdvanceTarget.For((int)(G.Day - o.Day))), "solid first");

            var three = sheet.Box("ahead");
            Men(three.Box("ahead-side"), a);
            var middle = three.Box("ahead-middle");
            middle.Text("This season", "section middle");
            void Row(string what, string away, string home, int better = 0)
            {
                var row = middle.Box("versus tall");
                row.Text(away, "versus-ours" + (better > 0 ? " up" : ""));
                row.Text(what, "versus-what");
                row.Text(home, "versus-theirs" + (better < 0 ? " up" : ""));
            }
            void Compare(string what, Func<TeamStatsRow, double?> of, Func<double, string> words, bool least = false)
            {
                var (x, y) = (a.Season == null ? null : of(a.Season), h.Season == null ? null : of(h.Season));
                var by = x is double p && y is double q ? Math.Sign(p - q) * (least ? -1 : 1) : 0;
                if (x is double p2 && y is double q2 && words(p2) == words(q2)) by = 0;
                Row(what, x is double v ? words(v) : "–", y is double w ? words(w) : "–", by);
            }
            string One(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
            string Two(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            string Percent(double v) => One(v * 100) + "%";
            double? Each(TeamStatsRow s, double of) => s.Games > 0 ? of / s.Games : (double?)null;
            Row("Place", $"{Words.Place(a.Record.DivisionRank)}, {a.Team.Division}", $"{Words.Place(h.Record.DivisionRank)}, {h.Team.Division}");
            Compare("Points", s => s.Record.Pts, Words.N);
            Row("Last ten", a.Record.Last10, h.Record.Last10);
            Compare("Goals a game", s => s.Record.Gp > 0 ? s.Record.Gf / s.Record.Gp : (double?)null, Two);
            Compare("Allowed", s => s.Record.Gp > 0 ? s.Record.Ga / s.Record.Gp : (double?)null, Two, true);
            Compare("Power play", s => s.PpPct, Percent);
            Compare("Penalty kill", s => s.PkPct, Percent);
            Compare("Shots a game", s => Each(s, s.Sf), One);
            Compare("Shots allowed", s => Each(s, s.Sa), One, true);
            Compare("Faceoffs won", s => s.Fo > 0 ? s.Fow / s.Fo : (double?)null, Percent);
            if (Data.Meetings.Count > 0)
            {
                middle.Text(Data.Series != null ? "The series, and before it" : "Their other games", "section middle spaced");
                foreach (var m in Data.Meetings.Take(7))
                {
                    var row = middle.Press("", () => Frame.Swap(new GameScreen(m.Id)), "line opens game-line");
                    row.name = $"game {Words.N(m.Id)}";
                    row.Text(m.Played ? $"{m.Away.City} {Words.N(m.AwayScore)}, {m.Home.City} {Words.N(m.HomeScore)}{(m.Shootout ? " (SO)" : m.Overtime ? " (OT)" : "")}" : $"{m.Away.City} at {m.Home.City}", "line-name");
                    row.Text(Words.Date(Data.Season, m.Day), "line-end soft-end");
                }
            }
            Men(three.Box("ahead-side"), h);
        }

        /// <summary>Who to look out for on a team, who's in goal and how it has been going.</summary>
        private void Men(VisualElement side, GameTeam t)
        {
            void Man(string what, PlayerInfo? p, string said)
            {
                if (p == null) return;
                side.Text(what, "section" + (side.childCount > 0 ? " spaced" : ""));
                var row = side.Press("", () => Frame.OpenPlayer(p.Id), "star wide opens");
                row.name = $"man {p.Id}";
                var words = row.Box("star-words");
                words.Text(p.Name, "cell-name");
                words.Text(said, "who-text");
                row.Overall(p);
            }
            var (star, goalie) = (t.Side?.Star, t.Side?.Goalie);
            Man("To watch", star, star?.Skater is { Gp: > 0 } s ? $"{Words.Position(star.Pos)}, {Words.Some(s.G, "goal")}, {Words.Some(s.A, "assist")}" : star == null ? "" : Words.About(star));
            Man("In goal", goalie, goalie?.GoalieStats is { Gp: > 0 } k ? $"{Words.Some(k.W, "win")}, {Words.Pct(k.SavePct)}" : goalie == null ? "" : Words.About(goalie));
            if (t.Recent.Count == 0) return;
            side.Text("Their last games", "section spaced");
            foreach (var g in Enumerable.Reverse(t.Recent))
            {
                var row = side.Press("", () => Frame.Swap(new GameScreen(g.Id)), "line opens game-line");
                row.name = $"game {Words.N(g.Id)}";
                row.Text(Words.Against(g, t.Team.Id), "line-name");
                row.Text(Words.Result(g, t.Team.Id), "line-end" + (ScheduleScreen.Won(g, t.Team.Id) ? " up" : " soft-end"));
            }
        }
    }
}
