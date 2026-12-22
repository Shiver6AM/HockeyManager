using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Team finances and owners. Revenue is the gate (driven by market size, winning and stars), a share of the league's media
    /// deal and sponsorship; expenses are salaries, staff and operations. Every owner has a goal for the season and confidence
    /// in the manager that moves with results. The twin of sim-core's finances.ts.
    /// </summary>
    public static class Finances
    {
        public const double ArenaCapacity = 18_000;
        private const double MediaPerSeason = 60_000_000, SponsorshipBase = 35_000_000, OperationsPerSeason = 45_000_000, TicketBase = 88, RegularSeasonGames = 82;

        /// <summary>Market sizes of the built-in franchises (1 is average).</summary>
        internal static readonly Dictionary<string, double> Markets = new Dictionary<string, double>
        {
            ["HOU"] = 1.5, ["ATL"] = 1.35, ["SD"] = 1.3, ["BAL"] = 1.25, ["CLE"] = 1.2, ["CIN"] = 1.15, ["KC"] = 1.15, ["MIL"] = 1.1,
            ["POR"] = 1.15, ["SAC"] = 1.1, ["AUS"] = 1.3, ["OKC"] = 1.0, ["MEM"] = 1.0, ["OMA"] = 0.95, ["ABQ"] = 0.95, ["BHM"] = 0.95,
            ["PRV"] = 1.0, ["HFD"] = 1.0, ["ROC"] = 0.95, ["HER"] = 0.85, ["QUE"] = 1.05, ["HAL"] = 0.95, ["HAM"] = 1.05, ["LDN"] = 0.9,
            ["KGN"] = 0.8, ["MON"] = 0.8, ["TBY"] = 0.75, ["SAS"] = 0.8, ["REG"] = 0.8, ["VIC"] = 0.9, ["SPO"] = 0.85, ["KAM"] = 0.7,
        };

        public static string GoalLabel(string goal) => goal switch
        {
            "win-now" => "Contend for the championship",
            "make-playoffs" => "Make the playoffs",
            "develop-youth" => "Develop young talent",
            _ => "Turn a profit",
        };

        private static TeamFinances Books(double season) => new TeamFinances { Season = season };
        private static OwnerState Owner() => new OwnerState { Goal = "make-playoffs", Confidence = 60 };

        internal static void Init(League league)
        {
            foreach (var t in league.Teams.Values())
            {
                t.Market ??= Markets.TryGetValue(t.Id, out var m) ? m : 1;
                t.Finances = Books(league.Season);
                t.FinanceHistory = new List<TeamFinances>();
                t.Cash = 0;
                t.Owner = Owner();
            }
            SetOwnerGoals(league);
        }

        public static double Revenue(TeamFinances f) => f.Gate + f.Media + f.Sponsorship + f.PlayoffGate;

        public static double Expenses(TeamFinances f) => f.Salaries + f.Staff + f.Operations;

        /// <summary>Fans' appetite for a home game: 0.45 to 1 of capacity.</summary>
        public static double Demand(League league, Team team)
        {
            var f = team.Finances!;
            var pct = f.Gp != 0 ? f.Pts / (2 * f.Gp) : 0.5;
            var star = team.Roster.Any(id => league.Players.TryGet(id, out var p) && Ratings.Overall(p) >= 88) ? 0.05 : 0;
            var champions = league.History.Count > 0 && league.History[^1].Champion == team.Id ? 0.08 : 0;
            var m = team.Market ?? 1;
            return Math.Min(1, Math.Max(0.45, 0.86 + 0.15 * (m - 1) + 0.6 * (pct - 0.5) + star + champions));
        }

        public static double TicketPrice(Team team, bool playoff) => TicketBase * Math.Sqrt(team.Market ?? 1) * (playoff ? 1.6 : 1);

        /// <summary>Book a game: the gate for the home team, and in the regular season a game's worth of the rest for both.</summary>
        internal static void BookGame(League league, Team home, Team away, double homePts, double awayPts, bool playoff)
        {
            home.Finances ??= Books(league.Season);
            away.Finances ??= Books(league.Season);
            var hf = home.Finances;
            var attendance = Js.Round(ArenaCapacity * Demand(league, home));
            var gate = attendance * TicketPrice(home, playoff);
            if (playoff)
            {
                hf.PlayoffGate += gate;
                return;
            }
            hf.HomeGames++;
            hf.Attendance += attendance;
            hf.Gate += gate;
            const double n = RegularSeasonGames;
            foreach (var (t, pts) in new[] { (home, homePts), (away, awayPts) })
            {
                var f = t.Finances!;
                f.Gp++;
                f.Pts += pts;
                f.Media += MediaPerSeason / n;
                f.Sponsorship += SponsorshipBase * (t.Market ?? 1) / n;
                f.Salaries += Contracts.CashPayroll(league, t) / n;
                f.Staff += (Season.Staff.Payroll(t) + Skills.Payroll(t) + Scouting.Payroll(t)) / n;
                f.Operations += OperationsPerSeason / n;
            }
        }

        /// <summary>Close the books at the end of a season.</summary>
        internal static void CloseBooks(League league)
        {
            foreach (var t in league.Teams.Values())
            {
                var f = t.Finances ?? Books(league.Season);
                t.Cash = (t.Cash ?? 0) + Revenue(f) - Expenses(f);
                var history = t.FinanceHistory ??= new List<TeamFinances>();
                history.Add(f);
                if (history.Count > 20) history.RemoveAt(0);
                t.Finances = Books(league.Season + 1);
            }
        }

        /// <summary>Owners set a goal for the coming season based on where the team stands.</summary>
        internal static void SetOwnerGoals(League league)
        {
            var strength = league.Teams.Values().ToDictionary(t => t.Id, t => Negotiation.ContenderScore(league, t.Id));
            var ranked = Js.Sort(league.Teams.Values().ToList(), (a, b) => strength[b.Id] - strength[a.Id]);
            for (var i = 0; i < ranked.Count; i++)
            {
                var t = ranked[i];
                t.Owner ??= Owner();
                var last = t.FinanceHistory != null && t.FinanceHistory.Count > 0 ? t.FinanceHistory[^1] : null;
                var profit = last != null ? Revenue(last) - Expenses(last) : 0;
                t.Owner.Goal = profit < -10_000_000 && (t.Market ?? 1) < 0.9 ? "turn-profit" : i < 8 ? "win-now" : i < 20 ? "make-playoffs" : "develop-youth";
            }
        }

        /// <summary>Owners review the season when the final ends. Returns what each team's had to say.</summary>
        internal static Dictionary<string, string> OwnerReviews(League league, List<StandingsRow> table)
        {
            var reviews = new Dictionary<string, string>();
            HashSet<string> InRound(int i) =>
                new HashSet<string>(league.Playoffs != null && league.Playoffs.Rounds.Count > i ? league.Playoffs.Rounds[i].SelectMany(s => new[] { s.High, s.Low }) : Enumerable.Empty<string>());
            var playoffTeams = InRound(0);
            var deepRun = InRound(2);
            var champion = league.Playoffs?.Champion;
            foreach (var t in league.Teams.Values())
            {
                var o = t.Owner ??= Owner();
                var f = t.Finances ?? Books(league.Season);
                var profit = Revenue(f) - Expenses(f);
                var young = t.Roster.Count(id => league.Players.TryGet(id, out var p) && league.Season - p.BirthYear <= 23);
                var met = o.Goal == "win-now" ? deepRun.Contains(t.Id) || champion == t.Id
                    : o.Goal == "make-playoffs" ? playoffTeams.Contains(t.Id)
                    : o.Goal == "develop-youth" ? young >= 6
                    : profit > 0;
                double d = met ? 15 : -15;
                if (champion == t.Id) d += 20;
                else if (playoffTeams.Contains(t.Id)) d += 4;
                d += profit > 0 ? 3 : -3;
                o.Confidence = Math.Max(0, Math.Min(100, o.Confidence + d));
                var row = table.Find(r => r.TeamId == t.Id);
                var goal = GoalLabel(o.Goal).ToLowerInvariant();
                o.LastReview = met
                    ? $"Goal met ({goal}). {(o.Confidence >= 75 ? "The owner is thrilled." : "The owner is pleased.")}"
                    : $"Goal missed ({goal}{(row != null ? $", {Js.Text(row.Pts)} pts" : "")}). {(o.Confidence < 30 ? "The owner is running out of patience." : "The owner expects better.")}";
                reviews[t.Id] = o.LastReview;
            }
            return reviews;
        }
    }
}
