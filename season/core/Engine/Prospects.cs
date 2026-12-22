using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Players' seasons away from the NHL. Their games aren't simulated: on a day he plays, his line is drawn from how he
    /// compares with his league's usual player. The twin of sim-core's prospects.ts.
    /// </summary>
    public static class Prospects
    {
        /// <summary>His NHL seasons (time in the minors doesn't count as service or toward career totals).</summary>
        public static List<CareerLine> ProSeasons(IEnumerable<CareerLine> lines) => lines.Where(c => c.Skater != null || c.Goalie != null || !string.IsNullOrEmpty(c.TeamId)).ToList();

        internal static List<CareerLine> ProSeasons(League league, Player p) =>
            league.CareerStats != null && league.CareerStats.TryGet(p.Id, out var lines) ? ProSeasons(lines) : new List<CareerLine>();

        private static double Poisson(Rng rng, double mean)
        {
            var limit = JsMath.Exp(-mean);
            var k = 0;
            for (var product = rng.Next(); product > limit && k < 12; product *= rng.Next()) k++;
            return k;
        }

        /// <summary>Everyone playing outside the NHL today: prospects, farm players and next summer's draft class.</summary>
        private static List<(Player Player, string? Farm)> Everyone(League league)
        {
            var all = new List<(Player, string?)>();
            foreach (var t in league.Teams.Values())
            {
                foreach (var id in t.Prospects ?? new List<string>())
                    if (league.Players.TryGet(id, out var p)) all.Add((p, null));
                var label = Farm.AffiliateLabel(league, t);
                foreach (var p in Farm.FarmRoster(league, t)) all.Add((p, label));
            }
            foreach (var id in league.DraftClass?.Ids ?? new List<string>())
                if (league.Players.TryGet(id, out var p)) all.Add((p, null));
            return all;
        }

        /// <summary>One day of minor-league games (regular season only).</summary>
        public static void GameDay(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"minors:{Js.Text(league.Season)}:{Js.Text(league.Day)}"));
            var stats = league.ProspectStats ??= new JsMap<MinorLine>();
            foreach (var (p, farm) in Everyone(league))
            {
                if (p.Injury != null) continue;
                var where = MinorLeague.Of(league, p, farm);
                var minor = MinorLeague.Find(where.League)!;
                if (!rng.Chance(minor.Games / 185)) continue;
                if (!stats.TryGet(p.Id, out var line)) stats[p.Id] = line = p.Pos == "G" ? new MinorLine { W = 0, L = 0, Sa = 0, Ga = 0, So = 0 } : new MinorLine();
                line.League = minor.Name;
                line.Team = where.Team;
                var rel = Ratings.Overall(p) - minor.Level;
                if (p.Goalie != null)
                {
                    if (!rng.Chance(0.72)) continue; // the backup's night
                    line.Gp++;
                    var sa = Js.Round(Js.Clamp(rng.Normal(30, 5), 15, 48));
                    var sv = Js.Clamp(0.897 + (Ratings.GoalieQuality(p.Goalie) - minor.Level - 4) * 0.0022 + rng.Normal(0, 0.035), 0.8, 1);
                    var ga = Math.Max(0, Js.Round(sa * (1 - sv)));
                    line.Sa += sa;
                    line.Ga += ga;
                    if (ga == 0) line.So++;
                    if (rng.Chance(Js.Clamp(0.52 + rel * 0.012 - (ga - 2.8) * 0.1, 0.1, 0.9))) line.W++;
                    else line.L++;
                    continue;
                }
                line.Gp++;
                var s = p.Skater!;
                var defense = p.Pos == "D";
                // The best juniors put up 1.5 to 1.9 points a game; depth players a fraction of that.
                var ppg = Js.Clamp(0.55 * JsMath.Exp(rel / 11) * (defense ? 0.5 : 1), 0.04, defense ? 1.1 : 1.9);
                var goals = Js.Clamp(0.4 + (s.Shooting - s.Passing) / 150 + (defense ? -0.12 : 0), 0.22, 0.6);
                line.G += Poisson(rng, ppg * goals);
                line.A += Poisson(rng, ppg * (1 - goals));
                line.Pim += rng.Chance(0.18 + s.Checking / 400) ? 2 : 0;
                line.Pm += Js.Round(Js.Clamp(rng.Normal(rel * 0.02, 1.1), -3, 3));
            }
        }
    }
}
