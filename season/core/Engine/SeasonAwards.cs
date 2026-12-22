using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Season awards, decided from results and never from hidden ratings. The twin of sim-core's awards.ts.
    /// </summary>
    public static class SeasonAwards
    {
        private static string SavePct(GoalieSeasonStats g)
        {
            var x = Js.Fixed(1 - g.Ga / g.Sa, 3);
            return x.StartsWith("0", StringComparison.Ordinal) ? x.Substring(1) : x;
        }

        private static double LeagueSavePct(JsMap<GoalieSeasonStats> stats)
        {
            double sa = 0, ga = 0;
            foreach (var g in stats.Values())
            {
                sa += g.Sa;
                ga += g.Ga;
            }
            return sa != 0 ? 1 - ga / sa : 0.9;
        }

        /// <summary>Goals saved above an average goalie facing the same shots.</summary>
        private static double Gsaa(GoalieSeasonStats g, double average) => g.Sa - g.Ga - g.Sa * average;

        private static double Points(SkaterSeasonStats s) => s.G + s.A;

        private static string Signed(double x) => (x >= 0 ? "+" : "") + Js.Text(x);

        /// <summary>The first with the highest score, and what it was. Nobody scores less than anybody.</summary>
        private static (string? Id, T Stats, double Score) Best<T>(IEnumerable<KeyValuePair<string, T>> all, Func<string, T, double> score)
        {
            (string? Id, T Stats, double Score) top = (null, default!, double.NegativeInfinity);
            foreach (var x in all)
            {
                var s = score(x.Key, x.Value);
                if (s > top.Score) top = (x.Key, x.Value, s);
            }
            return top;
        }

        public static JsMap<AwardWinner> RegularSeason(League league, List<StandingsRow> table)
        {
            var awards = new JsMap<AwardWinner>();
            var skaters = league.SkaterStats.Entries();
            var goalies = league.GoalieStats.Entries();
            var average = LeagueSavePct(league.GoalieStats);
            var pct = table.ToDictionary(r => r.TeamId, r => r.PointsPct);
            string Team(string id) => league.Players[id].TeamId ?? "";
            void Give(string trophy, string id, string note) => awards[trophy] = new AwardWinner { PlayerId = id, TeamId = Team(id), Note = note };

            var top = table[0];
            awards["Presidents' Trophy"] = new AwardWinner { TeamId = top.TeamId, Note = $"{Js.Text(top.Pts)} PTS ({Js.Text(top.W)}-{Js.Text(top.L)}-{Js.Text(top.Otl)})" };

            var artRoss = Best(skaters, (_, s) => Points(s) + s.G / 1000);
            if (artRoss.Id != null) Give("Art Ross Trophy", artRoss.Id, $"{Js.Text(Points(artRoss.Stats))} PTS ({Js.Text(artRoss.Stats.G)} G, {Js.Text(artRoss.Stats.A)} A)");

            var richard = Best(skaters, (_, s) => s.G + Points(s) / 1000);
            if (richard.Id != null) Give("Rocket Richard Trophy", richard.Id, $"{Js.Text(richard.Stats.G)} G");

            // Hart: production plus impact, weighted by how good the team was.
            double ByTeam(string id) => 0.8 + 0.4 * (pct.TryGetValue(Team(id), out var x) ? x : 0.5);
            var hart = Best(skaters.Where(x => x.Value.Gp >= 60), (id, s) => (Points(s) + 0.3 * s.Pm) * ByTeam(id));
            var hartGoalie = Best(goalies.Where(x => x.Value.Gp >= 45), (id, g) => (Gsaa(g, average) * 3.2 + g.W) * ByTeam(id));
            if (hart.Id != null)
            {
                if (hartGoalie.Id != null && hartGoalie.Score > hart.Score) Give("Hart Trophy", hartGoalie.Id, $"{Js.Text(hartGoalie.Stats.W)} W, {SavePct(hartGoalie.Stats)} SV%");
                else Give("Hart Trophy", hart.Id, $"{Js.Text(Points(hart.Stats))} PTS, {Signed(hart.Stats.Pm)}");
            }

            var vezina = Best(goalies.Where(x => x.Value.Gp >= 40), (_, g) => Gsaa(g, average));
            if (vezina.Id != null) Give("Vezina Trophy", vezina.Id, $"{SavePct(vezina.Stats)} SV%, {Js.Fixed(vezina.Stats.Ga * 3600 / vezina.Stats.Toi, 2)} GAA, {Js.Text(vezina.Stats.So)} SO");

            var norris = Best(skaters.Where(x => league.Players[x.Key].Pos == "D" && x.Value.Gp >= 60), (_, s) => Points(s) + 0.4 * s.Pm + 2 * (s.Toi / s.Gp / 60 - 20) + 0.05 * s.Blk);
            if (norris.Id != null) Give("Norris Trophy", norris.Id, $"{Js.Text(Points(norris.Stats))} PTS, {Js.Fixed(norris.Stats.Toi / norris.Stats.Gp / 60, 1)} TOI/GP");

            var selke = Best(skaters.Where(x => league.Players[x.Key].Pos != "D" && x.Value.Gp >= 60), (_, s) => s.Pm + 0.06 * s.Blk + 0.03 * (s.Fow - s.Fol) + 3 * s.Shg + 0.15 * Points(s));
            if (selke.Id != null) Give("Selke Trophy", selke.Id, $"{Signed(selke.Stats.Pm)}, {Js.Text(selke.Stats.Blk)} BLK");

            // A rookie: 26 or younger, with no earlier season of 25 games (10 for a goalie).
            bool Rookie(string id) => league.Season - league.Players[id].BirthYear <= 26
                && !(league.CareerStats != null && league.CareerStats.TryGet(id, out var lines) && lines.Any(c => c.Season < league.Season && ((c.Skater?.Gp ?? 0) >= 25 || (c.Goalie?.Gp ?? 0) >= 10)));
            var calder = Best(skaters.Where(x => Rookie(x.Key) && x.Value.Gp >= 40), (_, s) => Points(s) + 0.2 * s.Pm);
            var calderGoalie = Best(goalies.Where(x => Rookie(x.Key) && x.Value.Gp >= 25), (_, g) => Gsaa(g, average) * 3 + g.W);
            if (calderGoalie.Id != null && calderGoalie.Score > calder.Score) Give("Calder Trophy", calderGoalie.Id, $"{Js.Text(calderGoalie.Stats.W)} W, {SavePct(calderGoalie.Stats)} SV%");
            else if (calder.Id != null) Give("Calder Trophy", calder.Id, $"{Js.Text(Points(calder.Stats))} PTS");
            return awards;
        }

        public static AwardWinner? PlayoffMvp(League league, string champion, string runnerUp)
        {
            var average = LeagueSavePct(league.PlayoffGoalieStats);
            string? Team(string id) => league.Players[id].TeamId;
            bool Finalist(string id) => Team(id) == champion || Team(id) == runnerUp;
            double Bonus(string id) => Team(id) == champion ? 1.3 : 1;
            var skater = Best(league.PlayoffSkaterStats.Entries().Where(x => Finalist(x.Key)), (id, s) => (s.G + s.A + 0.3 * s.Pm) * Bonus(id));
            var goalie = Best(league.PlayoffGoalieStats.Entries().Where(x => Finalist(x.Key)), (id, g) => (Gsaa(g, average) * 3 + g.W) * Bonus(id));
            if (goalie.Id != null && goalie.Score > skater.Score) return new AwardWinner { PlayerId = goalie.Id, TeamId = Team(goalie.Id)!, Note = $"{Js.Text(goalie.Stats.W)} W, {SavePct(goalie.Stats)} SV%" };
            if (skater.Id == null) return null;
            var best = skater.Stats;
            return new AwardWinner { PlayerId = skater.Id, TeamId = Team(skater.Id)!, Note = $"{Js.Text(best.G + best.A)} PTS ({Js.Text(best.G)} G, {Js.Text(best.A)} A)" };
        }
    }
}
