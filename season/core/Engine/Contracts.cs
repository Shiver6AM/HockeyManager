using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Contract money: market value, asking prices, payroll and cap room. The twin of sim-core's contracts.ts.</summary>
    public static class Contracts
    {
        public const double MinSalary = 775_000, EntrySalary = 950_000, MaxSalary = 16_000_000;
        /// <summary>The cap the salary scale was tuned for; salaries grow with the real one.</summary>
        public const double BaseCap = 104_000_000;
        public const int RosterMax = 23, ProspectMax = 20, SummerRosterMax = 28;

        /// <summary>Salary for an overall on the league's pay scale.</summary>
        public static double SalaryScale(double overall, double cap = BaseCap)
        {
            var t = Math.Max(0, (overall - 58) / 34);
            var scale = cap / BaseCap;
            return Js.Clamp((MinSalary + 14_500_000 * JsMath.Pow(t, 1.6)) * scale, MinSalary, MaxSalary * scale);
        }

        /// <summary>What a player of this quality and age is worth per season.</summary>
        public static double MarketValue(Player p, double season, double cap = BaseCap)
        {
            var overall = Ratings.Overall(p);
            // Teams pay a little for upside on young players.
            var upside = Ratings.Age(p, season) <= 24 ? Math.Max(0, p.Hidden.Potential - overall) * 0.35 : 0;
            return SalaryScale(overall + upside, cap);
        }

        internal static double Round25K(double x) => Js.Round(x / 25_000) * 25_000;

        /// <summary>What he asks for this summer: the same every time for a player and season.</summary>
        public static ContractOffer Asking(League league, Player p, double? forSeason = null)
        {
            var season = forSeason ?? league.Season;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"ask:{Js.Text(season)}:{p.Id}"));
            var a = Ratings.Age(p, season) + 1; // next season's age
            var salary = MarketValue(p, season, league.Settings.SalaryCap) * (0.88 + 0.3 * p.Hidden.Personality.Greed) * rng.Normal(1, 0.05) * Sliders.Get(league, "asking");
            // Restricted free agents have less leverage.
            if (p.Contract?.ExpiresAs == "RFA") salary *= 0.85;
            var years = a <= 22 ? rng.Int(2, 3) : a <= 26 ? rng.Int(2, 5) : a <= 30 ? rng.Int(3, Ratings.Overall(p) >= 80 ? 7 : 5) : a <= 33 ? rng.Int(1, 3) : 1;
            return new ContractOffer { Salary = Round25K(Js.Clamp(salary, MinSalary, MaxSalary * (league.Settings.SalaryCap / BaseCap))), Years = years };
        }

        /// <summary>Two-way deals are for depth players and prospects: under $1M and not an established player.</summary>
        public static bool DefaultTwoWay(Player p, double salary) => salary < 1_000_000 && Ratings.Overall(p) < 70;

        public static bool IsTwoWay(Contract? c) => c != null && (c.TwoWay ?? (c.Kind == "ELC" || c.Salary < 1_000_000));

        /// <summary>What a two-way deal pays in the minors.</summary>
        public static double MinorSalary(Contract c)
        {
            if (c.MinorSalary is double x && x != 0) return x;
            return c.Kind == "ELC" ? 85_000 : Js.Clamp(Js.Round(c.Salary * 0.3 / 5_000) * 5_000, 75_000, 350_000);
        }

        /// <summary>Salary actually paid this season.</summary>
        public static double SalaryPaid(Player p) => p.Contract == null ? 0 : p.Farm == true && IsTwoWay(p.Contract) ? MinorSalary(p.Contract) : p.Contract.Salary;

        /// <summary>What a team pays out in a season, not its cap hit.</summary>
        public static double CashPayroll(League league, Team team)
        {
            double sum = 0;
            foreach (var id in team.Roster) sum += league.Players.TryGet(id, out var p) ? SalaryPaid(p) : 0;
            return sum + DeadCap(league, team);
        }

        /// <summary>The season the cap is being planned for: the next one once the offseason starts.</summary>
        public static double CapSeason(League league) => league.Phase == "offseason" ? league.Season + 1 : league.Season;

        public static double DeadCap(League league, Team team, double? forSeason = null)
        {
            var season = forSeason ?? CapSeason(league);
            double sum = 0;
            foreach (var d in team.DeadCap ?? new List<DeadCapHit>())
                if (d.FromSeason <= season && season <= d.UntilSeason) sum += d.Amount;
            return sum;
        }

        /// <summary>Until re-signing wraps up, the season that just ended is still counted in the years left.</summary>
        public static bool BeforeRollover(League league)
        {
            if (league.Phase != "offseason") return false;
            var os = league.Offseason;
            return os == null || os.Stage == "draft" || os.Stage == "re-sign" || os.Stage == "fantasy-draft" && league.Fantasy?.Then != "season";
        }

        /// <summary>The cap in a season: this one's, raised every summer until then.</summary>
        public static double CapFor(League league, double? forSeason = null)
        {
            var (cap, season) = (league.Settings.SalaryCap, forSeason ?? CapSeason(league));
            for (var s = league.Season; s < season; s++) cap = Js.Round(cap * CapGrowth(league) / 100_000) * 100_000;
            return cap;
        }

        /// <summary>What he's down for in a season: his contract, then the new deal he has agreed to, or the qualifying offer his team has decided to make him. Nothing once his deal is up.</summary>
        public static double SalaryIn(League league, Player p, double? forSeason = null)
        {
            var c = p.Contract;
            if (c == null) return 0;
            var before = BeforeRollover(league);
            var i = (forSeason ?? CapSeason(league)) - (league.Phase == "offseason" && !before ? league.Season + 1 : league.Season);
            var left = Math.Max(1, c.YearsLeft);
            if (i < left) return c.Salary;
            if (p.Extension != null) return i < left + p.Extension.Years ? p.Extension.Salary : 0;
            return before && i == left && (league.Offseason?.Qualified?.Or(p.Id, false) ?? false) ? Qualifying(p, league).Salary : 0;
        }

        /// <summary>What he counts against the cap in a season: on the farm, only what's above the exemption.</summary>
        public static double CapHitIn(League league, Player p, double? forSeason = null)
        {
            var s = SalaryIn(league, p, forSeason);
            return p.Farm == true ? Math.Max(0, s - Farm.BuryExempt) : s;
        }

        /// <summary>What a team has on the cap in a season. During the summer that's next season: deals that have ended are off it, and new ones are on.</summary>
        public static double Payroll(League league, Team team, double? forSeason = null)
        {
            var season = forSeason ?? CapSeason(league);
            double sum = 0;
            foreach (var id in team.Roster) sum += CapHitIn(league, league.Players[id], season);
            return sum + DeadCap(league, team, season);
        }

        /// <summary>Room under the cap in a season: this one's, or next season's from the day the summer starts. Every rule and every page goes by it.</summary>
        public static double CapRoom(League league, Team team, double? forSeason = null) => CapFor(league, forSeason) - Payroll(league, team, forSeason);

        /// <summary>A buyout: two thirds of the remaining money (one third under 26), over twice the remaining years. Null if there's nothing left to buy out.</summary>
        public static (double PerSeason, double Seasons, double Total)? Buyout(League league, Player p)
        {
            var c = p.Contract;
            if (c == null) return null;
            // Before re-signing wraps up, the season that just ended is still counted in the years left.
            var remaining = BeforeRollover(league) ? c.YearsLeft - 1 : c.YearsLeft;
            if (remaining <= 0) return null;
            var share = Ratings.Age(p, league.Season) < 26 ? 1.0 / 3 : 2.0 / 3;
            var total = c.Salary * remaining * share;
            var seasons = remaining * 2;
            return (Js.Round(total / seasons / 25_000) * 25_000, seasons, Js.Round(total));
        }

        /// <summary>Qualifying offer for a restricted free agent: always one year. Low salaries get a raise, high ones none.</summary>
        public static ContractOffer Qualifying(Player p, League? league = null)
        {
            var scale = league != null ? league.Settings.SalaryCap / BaseCap : 1;
            var prev = p.Contract?.Salary ?? MinSalary;
            double lowMax = 800_000 * scale, midMax = 1_100_000 * scale;
            var salary = prev <= lowMax ? prev * 1.1 : prev <= midMax ? Math.Min(prev * 1.05, midMax) : prev;
            return new ContractOffer { Salary = Math.Max(MinSalary, Round25K(salary)), Years = 1 };
        }

        /// <summary>What the cap is multiplied by each summer: 2.5% more, times the league's slider.</summary>
        public static double CapGrowth(League league) => 1 + 0.025 * Sliders.Get(league, "capGrowth");

        public static string ExpiresAs(double ageNextSeason, double yearsInLeague) => ageNextSeason >= 27 || yearsInLeague >= 7 ? "UFA" : "RFA";
    }
}
