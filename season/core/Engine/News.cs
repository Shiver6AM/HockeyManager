using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// League news and the Hall of Fame. Stories from games are written as they're played; the rest (trades, big signings,
    /// injuries, retirements) come from the transaction log. The twin of sim-core's news.ts.
    /// </summary>
    public static class News
    {
        private const int Max = 400;
        public const double HallOfFameThreshold = 700;

        private static LeagueNewsState State(League league) => league.NewsState ??= new LeagueNewsState { TxCursor = league.Transactions.Count, NextId = 1 };

        public static void Add(League league, string kind, string headline, List<string>? teamIds = null, List<string>? playerIds = null)
        {
            var s = State(league);
            var news = league.News ??= new List<NewsItem>();
            news.Add(new NewsItem { Id = s.NextId++, Season = league.Season, Day = league.Day, Kind = kind, Headline = headline, TeamIds = teamIds ?? new List<string>(), PlayerIds = playerIds ?? new List<string>() });
            if (news.Count > Max) news.RemoveRange(0, news.Count - Max);
        }

        private static List<string> Ids(params string[] ids) => ids.ToList();
        private static string Name(Player p) => $"{p.FirstName} {p.LastName}";
        private static string City(League league, string id) => league.Teams.TryGet(id, out var t) ? t.City : id;

        /// <summary>Stories from a finished game. <paramref name="before"/> has the skaters' season totals before it.</summary>
        internal static void OfGame(League league, ScheduledGame g, BoxScore box, bool playoff, Dictionary<string, (double Goals, double Points)> before)
        {
            var r = g.Result!;
            foreach (var x in box.Skaters.Entries())
            {
                var (id, l) = (x.Key, x.Value);
                if (!league.Players.TryGet(id, out var p)) continue;
                var team = p.TeamId ?? "";
                if (l.G >= 3) Add(league, "game", $"{Name(p)} scores {(l.G == 3 ? "a hat trick" : $"{Js.Text(l.G)} goals")} for {City(league, team)}{(playoff ? " in the playoffs" : "")}", Ids(team), Ids(id));
                else if (l.G + l.A >= 5) Add(league, "game", $"{Name(p)} piles up {Js.Text(l.G + l.A)} points for {City(league, team)}", Ids(team), Ids(id));
                if (playoff) continue;
                before.TryGetValue(id, out var b);
                if (!league.SkaterStats.TryGet(id, out var s)) continue;
                if (b.Goals < 50 && s.G >= 50) Add(league, "milestone", $"{Name(p)} hits 50 goals", Ids(team), Ids(id));
                if (b.Points < 100 && s.G + s.A >= 100) Add(league, "milestone", $"{Name(p)} reaches 100 points", Ids(team), Ids(id));
            }
            if (playoff)
            {
                foreach (var x in box.Goalies.Entries())
                    if (x.Value.Ga == 0 && x.Value.Decision == "W" && x.Value.Toi >= 3000 && league.Players.TryGet(x.Key, out var p))
                        Add(league, "game", $"{Name(p)} posts a playoff shutout", Ids(p.TeamId ?? ""), Ids(x.Key));
                if (r.Overtime && box.Goals.Count > 0)
                {
                    var last = box.Goals[^1];
                    if (league.Players.TryGet(last.Scorer, out var p)) Add(league, "game", $"{Name(p)} ends it in overtime for {City(league, last.TeamId)}", Ids(last.TeamId), Ids(p.Id));
                }
                return;
            }
            var streaks = State(league).Streaks;
            var winner = r.HomeScore > r.AwayScore ? g.Home : g.Away;
            var loser = winner == g.Home ? g.Away : g.Home;
            var up = streaks[winner] = Math.Max(0, streaks.Or(winner, 0)) + 1;
            var down = streaks[loser] = Math.Min(0, streaks.Or(loser, 0)) - 1;
            if (up >= 8 && up % 2 == 0) Add(league, "streak", $"{City(league, winner)} win {Js.Text(up)} straight", Ids(winner));
            if (down <= -8 && down % 2 == 0) Add(league, "streak", $"{City(league, loser)} have lost {Js.Text(-down)} in a row", Ids(loser));
        }

        /// <summary>Turn new transactions into headlines. Called after anything that logs them.</summary>
        public static void FromTransactions(League league)
        {
            var s = State(league);
            var all = league.Transactions;
            if (s.TxCursor > all.Count) s.TxCursor = all.Count; // the log was trimmed
            var trades = new HashSet<string>();
            for (var i = (int)s.TxCursor; i < all.Count; i++)
            {
                var t = all[i];
                league.Players.TryGet(t.PlayerId, out var p);
                var salary = p?.Contract?.Salary ?? -1;
                void Post(string kind, string headline) => Add(league, kind, headline, Ids(t.TeamId), Ids(t.PlayerId));
                switch (t.Type)
                {
                    case "trade":
                        if (trades.Add(t.Note)) Add(league, "trade", t.Note, t.TeamIds ?? Ids(t.TeamId), t.PlayerIds ?? (t.PlayerId.Length > 0 ? Ids(t.PlayerId) : Ids()));
                        break;
                    case "signing":
                    case "re-sign":
                        if (salary >= 6_000_000) Post("signing", $"{City(league, t.TeamId)}: {t.Note}");
                        break;
                    case "injury":
                        if (p?.Injury != null && Ratings.Overall(p) >= 80 && p.Injury.DaysLeft >= 20)
                            Post("injury", $"{City(league, t.TeamId)} lose {Name(p)}: {p.Injury.Type}, about {Js.Text(Js.Round(p.Injury.DaysLeft / 7))} weeks");
                        break;
                    case "offer-sheet":
                        Post("signing", t.Note);
                        break;
                    case "arbitration":
                        if (salary >= 4_000_000) Post("signing", $"{City(league, t.TeamId)}: {t.Note}");
                        break;
                    case "retirement":
                        if (league.Retired != null && league.Retired.TryGet(t.PlayerId, out var r) && r.PeakOverall >= 80) Post("retirement", t.Note);
                        break;
                    case "draft":
                        const string first = "Round 1, #1: ";
                        if (t.Note.StartsWith("Round 1, #1:", StringComparison.Ordinal))
                            Post("draft", $"{City(league, t.TeamId)} take {(t.Note.StartsWith(first, StringComparison.Ordinal) ? t.Note.Substring(first.Length) : t.Note)} first overall");
                        break;
                }
            }
            s.TxCursor = all.Count;
        }

        // ---- Hall of Fame ----

        public static double HallOfFameScore(League league, RetiredPlayer r)
        {
            double awards = 0, cups = 0;
            foreach (var h in league.History) awards += h.Awards.Values().Count(w => w.PlayerId == r.Id);
            foreach (var h in league.History)
                if (!string.IsNullOrEmpty(h.Champion) && r.Career.Any(c => c.Season == h.Season && c.TeamId == h.Champion)) cups++;
            var peak = Math.Max(0, r.PeakOverall - 84) * 60;
            double production = 0;
            foreach (var c in r.Career) production += r.Pos == "G" ? (c.Goalie?.W ?? 0) * 2 : c.Skater != null ? c.Skater.G + c.Skater.A : 0;
            // Credit seasons from before the league existed, estimated from how good he was at his peak.
            var pro = Math.Max(0, r.RetiredAfter - r.BirthYear - 19);
            var missing = Math.Max(0, pro - Prospects.ProSeasons(r.Career).Count);
            var perSeason = r.Pos == "G" ? Math.Max(0, r.PeakOverall - 65) * 3 : Math.Max(0, r.PeakOverall - 60) * 2.2;
            production += missing * perSeason * 0.8;
            return production + awards * 150 + cups * 40 + peak;
        }

        internal static void ConsiderForHallOfFame(League league, RetiredPlayer r)
        {
            if (HallOfFameScore(league, r) < HallOfFameThreshold) return;
            double gp = 0, pts = 0, w = 0;
            foreach (var c in r.Career)
            {
                gp += c.Skater?.Gp ?? c.Goalie?.Gp ?? 0;
                pts += c.Skater != null ? c.Skater.G + c.Skater.A : 0;
                w += c.Goalie?.W ?? 0;
            }
            (league.HallOfFame ??= new List<HallOfFamer>()).Add(new HallOfFamer
            {
                PlayerId = r.Id, Name = r.Name, Pos = r.Pos, Inducted = league.Season, Seasons = Prospects.ProSeasons(r.Career).Count, LastTeamId = r.LastTeamId,
                Summary = r.Pos == "G" ? $"{Js.Text(gp)} GP, {Js.Text(w)} wins, peak {Js.Text(r.PeakOverall)} OVR" : $"{Js.Text(gp)} GP, {Js.Text(pts)} points, peak {Js.Text(r.PeakOverall)} OVR",
            });
            Add(league, "hof", $"{r.Name} is inducted into the Hall of Fame", string.IsNullOrEmpty(r.LastTeamId) ? Ids() : Ids(r.LastTeamId!), Ids(r.Id));
        }
    }
}
