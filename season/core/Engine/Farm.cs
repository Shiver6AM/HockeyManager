using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Farm teams and the 23-man roster. Every signed player is on his team's list; the ones with the farm team play in the
    /// minors, and mostly don't count against the cap. The twin of sim-core's farm.ts.
    /// </summary>
    public static class Farm
    {
        public const int ContractMax = 50, ActiveMax = 23;
        public const double BuryExempt = 1_150_000;

        /// <summary>The fewest at a position a team can dress.</summary>
        internal static int Dress(char group) => group == 'F' ? 12 : group == 'D' ? 6 : 2;

        /// <summary>How many a farm team wants at a position.</summary>
        internal static int Target(char group) => group == 'F' ? 9 : group == 'D' ? 5 : 2;

        private static IEnumerable<Player> Signed(League league, Team team)
        {
            foreach (var id in team.Roster)
                if (league.Players.TryGet(id, out var p)) yield return p;
        }

        public static List<Player> NhlRoster(League league, Team team) => Signed(league, team).Where(p => p.Farm != true && p.OnWaivers != true).ToList();
        public static List<Player> FarmRoster(League league, Team team) => Signed(league, team).Where(p => p.Farm == true).ToList();
        /// <summary>Healthy players on the big team (injured ones are on injured reserve).</summary>
        public static List<Player> ActiveRoster(League league, Team team) => Signed(league, team).Where(p => p.Farm != true && p.OnWaivers != true && p.Injury == null).ToList();

        /// <summary>What counts against the cap: farm players only above the exemption.</summary>
        public static double CapHit(Player p)
        {
            var s = p.Contract?.Salary ?? 0;
            return p.Farm == true ? Math.Max(0, s - BuryExempt) : s;
        }

        private static readonly string[] Cities =
        {
            "Moncton", "Saskatoon", "Halifax", "Fort Wayne", "Hamilton", "Laval", "Portland", "Rochester", "Syracuse", "Albany", "Providence",
            "Hartford", "Springfield", "Worcester", "Lehigh Valley", "Wilkes-Barre", "Hershey", "Charlotte", "Rockford", "Milwaukee", "Grand Rapids",
            "Des Moines", "Tucson", "San Antonio", "Bakersfield", "Stockton", "Ontario", "Abbotsford", "Manitoba", "Belleville", "Toronto", "Iowa",
            "Cleveland", "Utica", "Bridgeport", "Chicago", "Texas", "Henderson", "Coachella", "Calgary",
        };
        private static readonly string[] Names =
        {
            "Mariners", "Stallions", "Foxes", "Comets", "Pioneers", "Rivermen", "Wolverines", "Monarchs", "Barons", "Ironmen", "Admirals", "Voyageurs",
            "Grizzlies", "Lumberjacks", "Thunderbirds", "Chargers", "Sentinels", "Rapids", "Nighthawks", "Clippers", "Blizzard", "Miners", "Bandits", "Owls",
        };

        /// <summary>The farm team, the same for the life of the league.</summary>
        public static TeamAffiliate Affiliate(League league, Team team)
        {
            if (team.Affiliate != null) return team.Affiliate;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"affiliate:{team.Id}"));
            var taken = new HashSet<string>(league.Teams.Values().Where(t => t.Affiliate != null).Select(t => t.Affiliate!.City));
            var city = rng.Pick(Cities);
            for (var i = 0; i < 40 && (taken.Contains(city) || city == team.City); i++) city = rng.Pick(Cities);
            return team.Affiliate = new TeamAffiliate { City = city, Name = rng.Pick(Names) };
        }

        public static string AffiliateLabel(League league, Team team)
        {
            var a = Affiliate(league, team);
            return $"{a.City} {a.Name}";
        }

        internal static void Log(League league, string type, Team team, Player p, string note) =>
            league.Transactions.Add(new Transaction { Day = league.Day, Season = league.Season, Type = type, TeamId = team.Id, PlayerId = p.Id, Note = note });

        public static void SendDown(League league, Team team, Player p, string why = "")
        {
            if (p.TeamId != team.Id) throw new InvalidOperationException("Not your player");
            if (p.Farm == true) throw new InvalidOperationException("He is already with the farm team");
            p.Farm = true;
            p.OnWaivers = false;
            p.InjuryCallUp = null;
            Log(league, "send-down", team, p, $"{p.FirstName} {p.LastName} assigned to {AffiliateLabel(league, team)}{why}");
        }

        public static void CallUp(League league, Team team, Player p, string why = "")
        {
            if (p.TeamId != team.Id) throw new InvalidOperationException("Not your player");
            if (p.Farm != true) throw new InvalidOperationException("He is already on the NHL roster");
            if (p.Injury == null && why.Length == 0 && ActiveRoster(league, team).Count >= ActiveMax)
                throw new InvalidOperationException($"You already have {ActiveMax} healthy players. Send someone down first.");
            p.Farm = false;
            p.RecalledOn = new PlayerRecalledOn { Season = league.Season, Day = league.Day };
            Log(league, "call-up", team, p, $"{p.FirstName} {p.LastName} called up from {AffiliateLabel(league, team)}{why}");
        }

        /// <summary>The first with the highest overall.</summary>
        internal static Player? Best(IEnumerable<Player> players)
        {
            Player? best = null;
            double overall = 0;
            foreach (var p in players)
            {
                var o = Ratings.Overall(p);
                if (best != null && !(o > overall)) continue;
                (best, overall) = (p, o);
            }
            return best;
        }

        /// <summary>The first with the lowest overall.</summary>
        internal static Player? Worst(IEnumerable<Player> players)
        {
            Player? worst = null;
            double overall = 0;
            foreach (var p in players)
            {
                var o = Ratings.Overall(p);
                if (worst != null && !(o < overall)) continue;
                (worst, overall) = (p, o);
            }
            return worst;
        }

        /// <summary>Best healthy farm player at a position ('F', 'D' or 'G').</summary>
        public static Player? BestOnFarm(League league, Team team, char need) => Best(FarmRoster(league, team).Where(p => p.Injury == null && Ratings.Group(p) == need));

        /// <summary>Keep the roster at 23 healthy players or fewer: the weakest extra goes down. Returns who did.</summary>
        public static List<Player> Balance(League league, Team team)
        {
            var sent = new List<Player>();
            for (var guard = 0; guard < 20; guard++)
            {
                var active = ActiveRoster(league, team);
                if (active.Count <= ActiveMax) break;
                // Teams would rather send down someone who doesn't need waivers than risk losing a similar player for nothing.
                Player? down = null;
                double least = 0;
                foreach (var p in active)
                {
                    var g = Ratings.Group(p);
                    if (active.Count(x => Ratings.Group(x) == g) <= Dress(g) || Careers.Is(league, p.Id)) continue;
                    var cost = Ratings.Overall(p) + (Waivers.Needs(league, p) ? 1 : 0);
                    if (down != null && !(cost < least)) continue;
                    (down, least) = (p, cost);
                }
                if (down == null) break;
                Waivers.AssignToFarm(league, team, down, team.Controller.Kind == "human" ? " (roster at 23; your assistant GM made room)" : "");
                sent.Add(down);
            }
            return sent;
        }

        /// <summary>
        /// Regulars back from injury: for lineups the AI or the assistant coach runs, each sends down the weakest call-up at
        /// his position who's worse than he is.
        /// </summary>
        public static List<Player> ReturnCallUps(League league, Team team, List<Player> back)
        {
            var sent = new List<Player>();
            if (back.Count == 0 || team.Controller.Kind == "human" && team.AutoLines != true) return sent;
            foreach (var r in back)
            {
                var g = Ratings.Group(r);
                var active = ActiveRoster(league, team);
                if (active.Count(p => Ratings.Group(p) == g) <= Dress(g)) continue;
                var overall = Ratings.Overall(r);
                var cover = Worst(active.Where(p => p.InjuryCallUp == true && p.Id != r.Id && !Careers.Is(league, p.Id) && Ratings.Group(p) == g && Ratings.Overall(p) < overall));
                if (cover == null) continue;
                Waivers.AssignToFarm(league, team, cover, $" ({r.FirstName} {r.LastName} is back from injury)");
                sent.Add(cover);
            }
            return sent;
        }

        /// <summary>Release the weakest farm players until the team is within the contract limit.</summary>
        public static void TrimContracts(League league, Team team, Action<Player> release)
        {
            while (team.Roster.Count > ContractMax)
            {
                var p = Worst(FarmRoster(league, team)) ?? Worst(NhlRoster(league, team));
                if (p == null) break;
                release(p);
            }
        }
    }
}
