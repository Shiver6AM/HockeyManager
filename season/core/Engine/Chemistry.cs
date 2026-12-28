using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// What makes a line more than the sum of its ratings: styles that complement each other, and having played together. On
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

        /// <summary>0 (never together) to 1 (fully familiar).</summary>
        public static double Familiarity(Team team, List<string> ids) => Math.Min(1, (team.Chemistry?.Or(UnitKey(ids), 0) ?? 0) / FamiliarGames);

        public readonly struct Unit
        {
            /// <summary>Rating points for the whole unit, and where they come from.</summary>
            public readonly double Total, Style, Familiarity;
            /// <summary>0 to 1, for display.</summary>
            public readonly double Together;

            public Unit(double total, double style, double familiarity, double together) => (Total, Style, Familiarity, Together) = (total, style, familiarity, together);
        }

        public static Unit Of(Team team, List<Player> players, bool defense) => Of(players.Select(Systems.RoleSkills).ToList(), Familiarity(team, players.Select(p => p.Id).ToList()), defense);

        /// <param name="players">Each one's role skills.</param>
        /// <param name="together">0 (never together) to 1 (fully familiar).</param>
        public static Unit Of(List<double[]> players, double together, bool defense)
        {
            var style = StyleK * (StyleComplement(players, defense) - (defense ? StyleCenterD : StyleCenterF));
            static double At(double x) => FamiliarNew + (FamiliarMax - FamiliarNew) * x;
            var familiarity = At(together) - At(FamiliarCenter);
            return new Unit(Math.Max(-Cap, Math.Min(Cap, style + familiarity)), style, familiarity, together);
        }

        /// <summary>After a game: the lines and pairs that dressed together gain a game, the others fade.</summary>
        public static void Record(Team team)
        {
            var chem = team.Chemistry ??= new JsMap<double>();
            var used = new JsMap<bool>();
            foreach (var unit in team.Lines.Forwards) used[UnitKey(unit)] = true;
            foreach (var unit in team.Lines.Defense) used[UnitKey(unit)] = true;
            foreach (var k in used.Keys()) chem[k] = Math.Min(FamiliarGames * 2, chem.Or(k, 0) + 1);
            foreach (var k in chem.Keys())
            {
                if (used.Has(k)) continue;
                chem[k] -= 2;
                if (chem[k] <= 0) chem.Remove(k);
            }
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

        /// <summary>
        /// A unit's players across its spots so that each plays to his strengths: the best of every arrangement.
        /// <paramref name="prefer"/> adds to a player's edge in a slot, as in FillSlots: what keeps him in his position.
        /// </summary>
        public static List<Player> Arrange(List<Player> players, IReadOnlyList<Slot> slots, Situation situation, Func<Slot, Player, double>? prefer = null)
        {
            var n = players.Count;
            var basis = Bases[(int)situation];
            var score = players.Select(p =>
            {
                var roles = Systems.RoleSkills(p);
                double m = 0;
                foreach (var r in basis) m += roles[(int)r];
                m /= basis.Length;
                return slots.Select(sl => roles[(int)sl.Role] - m + 0.01 * roles[(int)sl.Role] + (prefer?.Invoke(sl, p) ?? 0)).ToArray();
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
