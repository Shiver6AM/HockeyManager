using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// What makes a line more than the sum of its ratings: styles that complement each other, and having played together:
    /// every two players keep the games they've been linemates or partners for as long as they play, whoever else was there. On
    /// special teams, how well each player suits his spot. Every effect is in rating points, and a typical line gets none.
    /// The twin of sim-core's chemistry.ts.
    /// </summary>
    public static class Chemistry
    {
        /// <summary>Games together until they know each other as well as they ever will.</summary>
        public const double FamiliarGames = 15;
        private const double StyleK = 0.25, StyleCenterF = 19.8, StyleCenterD = 12.3, FamiliarMax = 1.2, FamiliarNew = -1.2, FamiliarCenter = 0.6, Cap = 3.5, SlotK = 0.75, SlotCap = 6;

        public enum Situation { Pp, Pk, Ev }

        /// <summary>Typical edge of a well-placed player, and typical spread of a player's skills, by situation.</summary>
        private static readonly double[] SlotCenter = { 6.4, 4.5, 6.1 }, SlotSpread = { 5.17, 4.83, 5.52 };

        /// <summary>Roles a slot competes against when judging a player's fit for it, by situation.</summary>
        private static readonly Role[][] Bases =
        {
            new[] { Role.Point, Role.HalfWall, Role.OneTimer, Role.Bumper, Role.NetFront },
            new[] { Role.PkForward, Role.PkDefense },
            new[] { Role.NetFront, Role.Bumper, Role.HalfWall, Role.OneTimer, Role.Point, Role.Transition },
        };

        private static readonly Role[][] ForwardJobs = { new[] { Role.HalfWall }, new[] { Role.OneTimer, Role.Bumper }, new[] { Role.NetFront, Role.Forecheck } };
        private static readonly Role[][] DefenseJobs = { new[] { Role.Point, Role.Transition }, new[] { Role.PkDefense } };
        private static readonly Role[] ForwardStyle = { Role.NetFront, Role.Bumper, Role.HalfWall, Role.OneTimer, Role.Forecheck, Role.Transition };
        private static readonly Role[] DefenseStyle = { Role.Point, Role.Transition, Role.PkDefense };

        /// <summary>For each job on the unit, the best edge anyone has at it over his own average. Three identical players score low.</summary>
        public static double StyleComplement(List<Player> players, bool defense) => StyleComplement(players.Select(Systems.RoleSkills).ToList(), defense);

        /// <param name="players">Each one's role skills.</param>
        public static double StyleComplement(List<double[]> players, bool defense)
        {
            var over = defense ? DefenseStyle : ForwardStyle;
            double total = 0;
            foreach (var job in defense ? DefenseJobs : ForwardJobs)
            {
                var best = double.NegativeInfinity;
                foreach (var skills in players)
                {
                    double m = 0;
                    foreach (var r in over) m += skills[(int)r];
                    foreach (var r in job) best = Math.Max(best, skills[(int)r] - m / over.Length);
                }
                total += best;
            }
            return total;
        }

        public static string UnitKey(List<string> ids)
        {
            var sorted = ids.ToArray();
            Array.Sort(sorted, StringComparer.Ordinal);
            return string.Join("|", sorted);
        }

        private static string PairKey(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;

        /// <summary>Every two of them.</summary>
        public static IEnumerable<(string A, string B)> PairsOf(IReadOnlyList<string> ids)
        {
            for (var i = 0; i < ids.Count; i++)
                for (var j = i + 1; j < ids.Count; j++) yield return (ids[i], ids[j]);
        }

        /// <summary>Games two players have been linemates or partners, in their whole careers. (Each team keeps the games played for it.)</summary>
        public static double GamesTogether(League league, string a, string b)
        {
            var key = PairKey(a, b);
            double games = 0;
            foreach (var t in league.Teams.Values()) games += t.Chemistry?.Or(key, 0) ?? 0;
            return games;
        }

        /// <summary>The same for every two of these players who have any, by <see cref="UnitKey"/>.</summary>
        public static Dictionary<string, double> PairGames(League league, IEnumerable<string> ids)
        {
            var of = new HashSet<string>(ids);
            var all = new Dictionary<string, double>();
            foreach (var t in league.Teams.Values())
                foreach (var e in t.Chemistry?.Entries() ?? Enumerable.Empty<KeyValuePair<string, double>>())
                    foreach (var (a, b) in PairsOf(e.Key.Split('|')))
                        if (of.Contains(a) && of.Contains(b)) all[PairKey(a, b)] = (all.TryGetValue(PairKey(a, b), out var n) ? n : 0) + e.Value;
            return all;
        }

        /// <summary>0 (never together) to 1 (fully familiar): how well every two of them know each other, on average.</summary>
        public static double Familiarity(IReadOnlyList<string> ids, Func<string, string, double> games)
        {
            double sum = 0;
            var pairs = 0;
            foreach (var (a, b) in PairsOf(ids))
            {
                sum += Math.Min(1, games(a, b) / FamiliarGames);
                pairs++;
            }
            return pairs > 0 ? sum / pairs : 0;
        }

        public static double Familiarity(League league, IReadOnlyList<string> ids) => Familiarity(ids, (a, b) => GamesTogether(league, a, b));

        public readonly struct Unit
        {
            /// <summary>Rating points for the whole unit, and where they come from.</summary>
            public readonly double Total, Style, Familiarity;
            /// <summary>0 to 1, for display.</summary>
            public readonly double Together;

            public Unit(double total, double style, double familiarity, double together) => (Total, Style, Familiarity, Together) = (total, style, familiarity, together);
        }

        public static Unit Of(League league, List<Player> players, bool defense) => Of(players.Select(Systems.RoleSkills).ToList(), Familiarity(league, players.Select(p => p.Id).ToList()), defense);

        /// <param name="players">Each one's role skills.</param>
        /// <param name="together">0 (never together) to 1 (fully familiar).</param>
        public static Unit Of(List<double[]> players, double together, bool defense)
        {
            var style = StyleK * (StyleComplement(players, defense) - (defense ? StyleCenterD : StyleCenterF));
            static double At(double x) => FamiliarNew + (FamiliarMax - FamiliarNew) * x;
            var familiarity = At(together) - At(FamiliarCenter);
            return new Unit(Math.Max(-Cap, Math.Min(Cap, style + familiarity)), style, familiarity, together);
        }

        /// <summary>Leagues from before counted whole lines, and forgot them: what's there goes to every two on the line.</summary>
        public static void SplitLines(Team team)
        {
            if (!(team.Chemistry is { } chem)) return;
            foreach (var key in chem.Keys())
            {
                var ids = key.Split('|');
                if (ids.Length < 3) continue;
                var games = chem[key];
                chem.Remove(key);
                foreach (var (a, b) in PairsOf(ids)) chem[PairKey(a, b)] = chem.Or(PairKey(a, b), 0) + games;
            }
        }

        /// <summary>After a game: every two who dressed on the same forward line or as a pair have a game more together.</summary>
        public static void Record(Team team)
        {
            var chem = team.Chemistry ??= new JsMap<double>();
            var used = new HashSet<string>();
            foreach (var unit in team.Lines.Forwards.Concat(team.Lines.Defense))
                foreach (var (a, b) in PairsOf(unit))
                    if (used.Add(PairKey(a, b))) chem[PairKey(a, b)] = chem.Or(PairKey(a, b), 0) + 1;
        }

        /// <summary>Before a new season: pairs with somebody who's gone for good are forgotten.</summary>
        public static void ForgetGone(League league)
        {
            foreach (var t in league.Teams.Values())
                foreach (var key in t.Chemistry?.Keys() ?? new List<string>())
                    if (key.Split('|').Any(id => !league.Players.Has(id))) t.Chemistry!.Remove(key);
        }

        /// <summary>His edge at a spot over his own average at that situation's roles, less what a well-placed player typically has.</summary>
        public static double SlotBonus(double[] roles, Slot slot, Situation situation)
        {
            var basis = Bases[(int)situation];
            double m = 0;
            foreach (var r in basis) m += roles[(int)r];
            m /= basis.Length;
            double v2 = 0;
            foreach (var r in basis)
            {
                var d = roles[(int)r] - m;
                v2 += d * d;
            }
            var spread = Math.Max(0.3, Math.Min(2, Math.Sqrt(v2 / basis.Length) / SlotSpread[(int)situation]));
            var v = SlotK * (roles[(int)slot.Role] - m - SlotCenter[(int)situation] * spread);
            return Math.Max(-SlotCap, Math.Min(SlotCap, v));
        }

        /// <summary>A unit's players across its spots so that each plays to his strengths: the best of every arrangement.</summary>
        public static List<Player> Arrange(List<Player> players, IReadOnlyList<Slot> slots, Situation situation)
        {
            var n = players.Count;
            var basis = Bases[(int)situation];
            var score = players.Select(p =>
            {
                var roles = Systems.RoleSkills(p);
                double m = 0;
                foreach (var r in basis) m += roles[(int)r];
                m /= basis.Length;
                return slots.Select(sl => roles[(int)sl.Role] - m + 0.01 * roles[(int)sl.Role]).ToArray();
            }).ToArray();
            var idx = Enumerable.Range(0, n).ToArray();
            var best = (int[])idx.Clone();
            var bestScore = double.NegativeInfinity;
            void Permute(int k, double acc)
            {
                if (k == n)
                {
                    if (!(acc > bestScore)) return;
                    bestScore = acc;
                    Array.Copy(idx, best, n);
                    return;
                }
                for (var i = k; i < n; i++)
                {
                    (idx[k], idx[i]) = (idx[i], idx[k]);
                    Permute(k + 1, acc + (k < slots.Count ? score[idx[k]][k] : 0));
                    (idx[k], idx[i]) = (idx[i], idx[k]);
                }
            }
            Permute(0, 0);
            return best.Select(i => players[i]).ToList();
        }
    }
}
