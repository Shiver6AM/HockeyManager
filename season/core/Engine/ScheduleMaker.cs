using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// The 82-game schedule: 26 games in the division, 24 in the rest of the conference, 32 against the other one, 41 at
    /// home. The twin of sim-core's schedule.ts.
    /// </summary>
    public static class ScheduleMaker
    {
        private sealed class Matchup
        {
            public readonly string Home, Away;

            public Matchup(string home, string away)
            {
                Home = home;
                Away = away;
            }
        }

        private static string Pair(string a, string b) => Js.Compare(a, b) <= 0 ? a + "-" + b : b + "-" + a;

        private static List<Matchup> Matchups(List<Team> teams, Rng rng)
        {
            var games = new List<Matchup>();
            void Push(string home, string away, int n)
            {
                for (var i = 0; i < n; i++) games.Add(new Matchup(home, away));
            }

            var divisions = new JsMap<List<Team>>();
            foreach (var t in teams)
            {
                var key = $"{t.Conference}|{t.Division}";
                if (!divisions.Has(key)) divisions[key] = new List<Team>();
                divisions[key].Add(t);
            }
            var all = divisions.Values();
            if (all.Any(d => d.Count != 8)) throw new InvalidOperationException("Schedule builder expects divisions of 8 teams");

            // Division games. A random ring of eight picks each team's two 3-game opponents.
            foreach (var div in all)
            {
                var ring = rng.Shuffle(new List<Team>(div));
                var three = new HashSet<string>();
                for (var i = 0; i < 8; i++)
                {
                    var (a, b) = (ring[i], ring[(i + 1) % 8]);
                    Push(a.Id, b.Id, 2);
                    Push(b.Id, a.Id, 1);
                    three.Add(Pair(a.Id, b.Id));
                }
                for (var i = 0; i < 8; i++)
                    for (var j = i + 1; j < 8; j++)
                    {
                        var (a, b) = (div[i], div[j]);
                        if (three.Contains(Pair(a.Id, b.Id))) continue;
                        Push(a.Id, b.Id, 2);
                        Push(b.Id, a.Id, 2);
                    }
            }

            for (var x = 0; x < all.Count; x++)
                for (var y = x + 1; y < all.Count; y++)
                {
                    var (A, B) = (all[x], all[y]);
                    var sameConference = A[0].Conference == B[0].Conference;
                    for (var a = 0; a < 8; a++)
                        for (var b = 0; b < 8; b++)
                        {
                            var twice = (a + b) % 2 == 0;
                            Push(A[a].Id, B[b].Id, sameConference && twice ? 2 : 1);
                            Push(B[b].Id, A[a].Id, sameConference && !twice ? 2 : 1);
                        }
                }
            return games;
        }

        /// <summary>The games spread over the calendar, without too many back-to-backs.</summary>
        public static List<ScheduledGame> Build(List<Team> teams, Rng rng)
        {
            var remaining = rng.Shuffle(Matchups(teams, rng));
            var left = new Dictionary<string, double>();
            foreach (var g in remaining)
            {
                left[g.Home] = (left.TryGetValue(g.Home, out var h) ? h : 0) + 1;
                left[g.Away] = (left.TryGetValue(g.Away, out var a) ? a : 0) + 1;
            }

            var scheduled = new List<ScheduledGame>();
            var yesterday = new HashSet<string>();
            for (var day = 0; remaining.Count > 0; day++)
            {
                var target = rng.Int(4, 12);
                var today = new HashSet<string>();
                var keys = remaining.Select(g => (Game: g, Key: left[g.Home] + left[g.Away] + rng.Next() * 6)).ToList();
                Js.Sort(keys, (a, b) => b.Key - a.Key);
                var used = new HashSet<Matchup>();
                foreach (var (g, _) in keys)
                {
                    if (today.Count >= target * 2) break;
                    if (today.Contains(g.Home) || today.Contains(g.Away)) continue;
                    if ((yesterday.Contains(g.Home) || yesterday.Contains(g.Away)) && rng.Chance(0.85)) continue;
                    today.Add(g.Home);
                    today.Add(g.Away);
                    used.Add(g);
                    left[g.Home]--;
                    left[g.Away]--;
                    scheduled.Add(new ScheduledGame { Id = scheduled.Count, Day = day, Home = g.Home, Away = g.Away });
                }
                remaining = remaining.Where(g => !used.Contains(g)).ToList();
                yesterday = today;
            }
            return scheduled;
        }
    }
}
