using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// The play-offs: 16 teams (the top three in each division and two wild cards a conference) in best-of-seven series, a game
    /// every other day. The twin of sim-core's playoffs.ts.
    /// </summary>
    public static class Bracket
    {
        /// <summary>Who's at home in games 1 to 7 (true is the higher seed).</summary>
        public static readonly IReadOnlyList<bool> HomePattern = new[] { true, true, false, false, true, false, true };
        public const double WinsNeeded = 4;
        public static readonly IReadOnlyList<string> RoundNames = new[] { "First Round", "Second Round", "Conference Final", "Final" };

        private static Dictionary<string, int> Ranks(List<StandingsRow> table)
        {
            var rank = new Dictionary<string, int>();
            for (var i = 0; i < table.Count; i++) rank[table[i].TeamId] = i;
            return rank;
        }

        private static PlayoffSeries Series(string id, double round, string? conference, string a, string b, Dictionary<string, int> rank)
        {
            var first = rank[a] <= rank[b];
            return new PlayoffSeries { Id = id, Round = round, Conference = conference, High = first ? a : b, Low = first ? b : a };
        }

        public static Playoffs Seed(League league, List<StandingsRow> table, double startDay)
        {
            var rank = Ranks(table);
            var round = new List<PlayoffSeries>();
            foreach (var conf in league.Teams.Values().Select(t => t.Conference).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            {
                var rows = table.Where(r => league.Teams[r.TeamId].Conference == conf).ToList();
                var top = rows.Select(r => league.Teams[r.TeamId].Division).Distinct().Select(d => rows.Where(r => league.Teams[r.TeamId].Division == d).Take(3).Select(r => r.TeamId).ToList()).ToList();
                var qualified = new HashSet<string>(top.SelectMany(x => x));
                var wild = rows.Where(r => !qualified.Contains(r.TeamId)).Take(2).Select(r => r.TeamId).ToList();
                // The better division winner plays the second wild card.
                Js.Sort(top, (a, b) => rank[a[0]] - rank[b[0]]);
                List<string> first = top[0], second = top[1];
                round.Add(Series($"R1-{conf}-1", 1, conf, first[0], wild[1], rank));
                round.Add(Series($"R1-{conf}-2", 1, conf, first[1], first[2], rank));
                round.Add(Series($"R1-{conf}-3", 1, conf, second[0], wild[0], rank));
                round.Add(Series($"R1-{conf}-4", 1, conf, second[1], second[2], rank));
            }
            var po = new Playoffs { RoundStartDay = startDay };
            po.Rounds.Add(round);
            return po;
        }

        /// <summary>The next round, in bracket order. Null when the final just ended.</summary>
        internal static List<PlayoffSeries>? NextRound(Playoffs po, List<StandingsRow> table)
        {
            var rank = Ranks(table);
            var prev = CurrentRound(po);
            var round = prev[0].Round + 1;
            if (prev.Count == 1) return null;
            var next = new List<PlayoffSeries>();
            if (prev.Count == 2) next.Add(Series($"R{Js.Text(round)}-Final", round, null, prev[0].Winner!, prev[1].Winner!, rank));
            else
                for (var i = 0; i < prev.Count; i += 2)
                    next.Add(Series($"R{Js.Text(round)}-{prev[i].Conference}-{i / 2 + 1}", round, prev[i].Conference, prev[i].Winner!, prev[i + 1].Winner!, rank));
            return next;
        }

        public static List<PlayoffSeries> CurrentRound(Playoffs po) => po.Rounds[^1];
    }
}
