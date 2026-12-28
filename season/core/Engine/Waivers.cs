using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Waivers: in the season, a player who isn't exempt can be claimed by another team for a day before he can go to the
    /// farm. The claimant with the worst record gets him. The twin of sim-core's waivers.ts.
    /// </summary>
    public static class Waivers
    {
        public const double RecallExemptDays = 30;

        /// <summary>Games in the big league in his career, this season's included.</summary>
        private static double CareerGames(League league, Player p)
        {
            var lines = league.CareerStats != null && league.CareerStats.TryGet(p.Id, out var found) ? found : new List<CareerLine>();
            // Veterans who were already pros before the league began have no career record here: estimate.
            var seasons = lines.Count(c => (c.Skater?.Gp ?? 0) != 0 || (c.Goalie?.Gp ?? 0) != 0);
            double past = 0;
            foreach (var c in lines) past += (c.Skater?.Gp ?? 0) + (c.Goalie?.Gp ?? 0);
            if (seasons == 0 && p.Draft == null) past += Math.Max(0, Ratings.Age(p, league.Season) - 20) * 50;
            // (In the summer, last season is already in his career record.)
            if (league.Phase == "offseason") return past;
            return past + (league.SkaterStats.Or(p.Id, null!)?.Gp ?? 0) + (league.GoalieStats.Or(p.Id, null!)?.Gp ?? 0);
        }

        /// <summary>Why he can go to the farm without waivers, or null if he can't.</summary>
        public static string? Exemption(League league, Player p)
        {
            // Waivers run from training camp through the regular season.
            var camp = league.Phase == "offseason" && league.Offseason?.Stage == "training-camp";
            if (league.Phase != "regular-season" && !camp) return "outside the regular season";
            var a = Ratings.Age(p, league.Season + (camp ? 1 : 0));
            var gp = CareerGames(league, p);
            if (a <= 22) return "age 22 or younger";
            if (gp < 80) return $"only {Js.Text(gp)} NHL games";
            if (gp < 160 && a <= 24) return $"{Js.Text(gp)} NHL games at {Js.Text(a)}";
            if (p.RecalledOn != null && p.RecalledOn.Season == league.Season && league.Day - p.RecalledOn.Day <= RecallExemptDays) return "recalled in the last 30 days";
            return null;
        }

        public static bool Needs(League league, Player p) => Exemption(league, p) == null;

        public static bool IsOn(League league, string id) => league.Waivers != null && league.Waivers.Any(w => w.PlayerId == id);

        /// <summary>To the farm, or onto waivers first if he has to clear them. Returns "farm" or "waivers".</summary>
        public static string AssignToFarm(League league, Team team, Player p, string why = "")
        {
            if (p.TeamId != team.Id) throw new InvalidOperationException("Not your player");
            if (p.Farm == true) throw new InvalidOperationException("He is already with the farm team");
            if (p.OnWaivers == true) throw new InvalidOperationException("He is already on waivers");
            if (!Needs(league, p))
            {
                Farm.SendDown(league, team, p, why);
                return "farm";
            }
            p.OnWaivers = true;
            (league.Waivers ??= new List<WaiverEntry>()).Add(new WaiverEntry { PlayerId = p.Id, FromTeam = team.Id, Season = league.Season, Day = league.Day });
            Farm.Log(league, "waivers", team, p, $"{p.FirstName} {p.LastName} placed on waivers{why}");
            return "waivers";
        }

        /// <summary>A manager claims a player on waivers (settled when the next day is played).</summary>
        public static void Claim(League league, Team team, string playerId)
        {
            var w = league.Waivers?.Find(x => x.PlayerId == playerId) ?? throw new InvalidOperationException("He is not on waivers");
            if (w.FromTeam == team.Id) throw new InvalidOperationException("You put him on waivers");
            var p = league.Players[playerId];
            if (team.Roster.Count >= Farm.ContractMax) throw new InvalidOperationException($"You're at the {Farm.ContractMax}-contract limit");
            if ((p.Contract?.Salary ?? 0) > Contracts.CapRoom(league, team)) throw new InvalidOperationException("Not enough cap room for his contract");
            if (!w.Claims.Contains(team.Id)) w.Claims.Add(team.Id);
        }

        public static void WithdrawClaim(League league, Team team, string playerId) => league.Waivers?.Find(x => x.PlayerId == playerId)?.Claims.RemoveAll(t => t == team.Id);

        /// <summary>Would an AI team claim him? Only for a clear upgrade it can afford.</summary>
        private static bool AiWants(League league, Team team, Player p)
        {
            var keen = Sliders.Get(league, "waiverClaims");
            if (keen == 0) return false;
            if (team.Controller.Kind != "ai" || team.Roster.Count >= Farm.ContractMax - 1) return false;
            if ((p.Contract?.Salary ?? 0) > Contracts.CapRoom(league, team) - 500_000) return false;
            var g = Ratings.Group(p);
            var mine = Js.Sort(Farm.ActiveRoster(league, team).Where(x => Ratings.Group(x) == g).Select(Ratings.Overall).ToList(), (a, b) => b - a);
            var weakestDressed = mine.Count >= Farm.Dress(g) ? mine[Farm.Dress(g) - 1] : 0;
            var strategy = team.Controller.Strategy;
            // Rebuilding teams want youth, not expensive veterans.
            if (strategy == "rebuild" && Ratings.Age(p, league.Season) >= 30) return false;
            return Ratings.Overall(p) >= weakestDressed + (strategy == "contend" ? 1 : 3) - 3 * (keen - 1);
        }

        /// <summary>Settle waivers from before today, or <paramref name="all"/> of them (the end of the regular season).</summary>
        public static void Process(League league, bool all = false)
        {
            var list = league.Waivers;
            if (list == null || list.Count == 0) return;
            var due = list.Where(w => all || w.Season != league.Season || w.Day <= league.Day).ToList();
            if (due.Count == 0) return;
            league.Waivers = list.Where(w => !due.Contains(w)).ToList();
            // Lowest points percentage first.
            var rank = new Dictionary<string, double>();
            var table = Standings.Of(league);
            for (var i = 0; i < table.Count; i++) rank[table[i].TeamId] = table[i].Gp != 0 ? table[i].Pts / (2 * table[i].Gp) : 0.5 + i / 1000.0;
            var byPriority = Js.Sort(league.Teams.Values(), (a, b) => rank[a.Id] - rank[b.Id]);
            var aiClaimed = new HashSet<string>();
            foreach (var w in due)
            {
                if (!league.Players.TryGet(w.PlayerId, out var p) || !league.Teams.TryGet(w.FromTeam, out var from) || p.TeamId != from.Id) continue;
                p.OnWaivers = false;
                Team? winner = null;
                foreach (var t in byPriority)
                {
                    if (t.Id == from.Id) continue;
                    if (t.Controller.Kind == "human" ? !w.Claims.Contains(t.Id) : aiClaimed.Contains(t.Id) || !AiWants(league, t, p)) continue;
                    // Still able to take him on?
                    if (t.Roster.Count >= Farm.ContractMax || (p.Contract?.Salary ?? 0) > Contracts.CapRoom(league, t)) continue;
                    winner = t;
                    break;
                }
                if (winner == null)
                {
                    Farm.SendDown(league, from, p, " (cleared waivers)");
                    continue;
                }
                from.Roster = from.Roster.Where(id => id != p.Id).ToList();
                p.TeamId = winner.Id;
                p.Farm = false;
                p.RecalledOn = new PlayerRecalledOn { Season = league.Season, Day = league.Day };
                winner.Roster.Add(p.Id);
                if (winner.Controller.Kind == "ai") aiClaimed.Add(winner.Id);
                Farm.Log(league, "waiver-claim", winner, p, $"{p.FirstName} {p.LastName} claimed off waivers from the {from.City} {from.Name}");
            }
        }
    }
}
