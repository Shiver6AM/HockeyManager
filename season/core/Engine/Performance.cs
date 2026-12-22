using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>How a player's season went against what his ratings predict.</summary>
    public sealed class SeasonPerformance
    {
        /// <summary>Standard deviations above or below expectations.</summary>
        public double Z;
        /// <summary>What it adds to this summer's development, in overall points.</summary>
        public double Bonus;
        public string Label = "";
        public double Gp;
        /// <summary>What it was judged on.</summary>
        public List<Performance.Part> Parts = new List<Performance.Part>();
    }

    /// <summary>
    /// What players usually produce with given ratings and minutes is fitted from everyone's season, position by position, and
    /// each player is placed above or below it, on the parts of the game that count for his type. It's measured against the
    /// league's own curve, so it moves players relative to each other and leaves the league's talent alone. The twin of
    /// sim-core's performance.ts.
    /// </summary>
    public static class Performance
    {
        private const double PointsPerSd = 0.6, Cap = 2.5;
        private const double MinSkaterGames = 25, MinGoalieGames = 15, MinToi = 8 * 60, FullSkaterGames = 60, FullGoalieGames = 40;
        /// <summary>A power-play point counts this much of an even-strength one.</summary>
        private const double PpWeight = 0.6;
        private const double MinFaceoffs = 150;
        /// <summary>Centers are judged on faceoffs too (this share, taken evenly from the rest).</summary>
        private const double CenterFaceoffs = 0.12;

        private const int Scoring = 0, Goals = 1, Assists = 2, Defense = 3, Physical = 4, Faceoffs = 5, Discipline = 6, PartCount = 7;
        public static readonly IReadOnlyList<string> PartKeys = new[] { "scoring", "goals", "assists", "defense", "physical", "faceoffs", "discipline" };
        private static readonly string[] PartLabels = { "Scoring", "Goal scoring", "Playmaking", "Two-way play (+/- vs team)", "Hits and blocks", "Faceoffs", "Discipline" };

        public readonly struct Part
        {
            public readonly string Key, Label;
            /// <summary>Standard deviations above or below what's expected, and its share of the verdict.</summary>
            public readonly double Z, Weight;

            internal Part(string key, string label, double z, double weight) => (Key, Label, Z, Weight) = (key, label, z, weight);
        }

        private static double[] Role(double scoring = 0, double goals = 0, double assists = 0, double defense = 0, double physical = 0, double discipline = 0) =>
            new[] { scoring, goals, assists, defense, physical, 0, discipline };

        private static readonly double[] AnyForward = Role(scoring: 0.55, goals: 0.1, assists: 0.05, defense: 0.2, physical: 0.05, discipline: 0.05);
        private static readonly double[] AnyDefense = Role(scoring: 0.35, assists: 0.05, defense: 0.45, physical: 0.1, discipline: 0.05);

        /// <summary>What a season is judged on, by player type.</summary>
        private static readonly Dictionary<string, double[]> Roles = new Dictionary<string, double[]>
        {
            ["Sniper"] = Role(scoring: 0.35, goals: 0.3, assists: 0.05, defense: 0.2, physical: 0.05, discipline: 0.05),
            ["Playmaker"] = Role(scoring: 0.35, goals: 0.05, assists: 0.3, defense: 0.2, physical: 0.05, discipline: 0.05),
            ["Power Forward"] = Role(scoring: 0.4, goals: 0.1, defense: 0.2, physical: 0.25, discipline: 0.05),
            ["Two-Way"] = Role(scoring: 0.3, goals: 0.05, assists: 0.05, defense: 0.45, physical: 0.1, discipline: 0.05),
            ["Speedster"] = AnyForward,
            ["Grinder"] = Role(scoring: 0.15, defense: 0.4, physical: 0.35, discipline: 0.1),
            ["Enforcer"] = Role(scoring: 0.1, defense: 0.3, physical: 0.4, discipline: 0.2),
            ["Generational"] = Role(scoring: 0.6, goals: 0.1, assists: 0.1, defense: 0.15, discipline: 0.05),
            ["Offensive D"] = Role(scoring: 0.55, goals: 0.05, assists: 0.1, defense: 0.25, discipline: 0.05),
            ["Shutdown D"] = Role(scoring: 0.1, defense: 0.55, physical: 0.3, discipline: 0.05),
            ["Two-Way D"] = AnyDefense,
        };

        /// <summary>The weights his season is judged on: his type's, by position, with faceoffs for centers. In the order of <see cref="PartKeys"/>; 0 doesn't count.</summary>
        public static double[] RoleWeights(Player p)
        {
            var defense = p.Pos == "D";
            var any = defense ? AnyDefense : AnyForward;
            double[] w;
            if (p.Archetype == "Generational") w = defense ? Roles["Offensive D"] : Roles["Generational"];
            // (A defenseman's weights for a forward type, or the reverse, after a position change.)
            else if (defense != p.Archetype is "Offensive D" or "Shutdown D" or "Two-Way D") w = any;
            else w = Roles.TryGetValue(p.Archetype, out var own) ? own : any;
            if (p.Pos != "C") return w;
            w = w.Select(x => x * (1 - CenterFaceoffs)).ToArray();
            w[Faceoffs] = CenterFaceoffs;
            return w;
        }

        /// <summary>A season's parts as they're kept with the summer's report: each one's standing, in the order of <see cref="PartKeys"/>.</summary>
        internal static List<double?>? Pack(List<Part> parts)
        {
            if (parts.Any(x => x.Key == "saves")) return null;
            return PartKeys.Select(k =>
            {
                var i = parts.FindIndex(x => x.Key == k);
                return i < 0 ? (double?)null : Js.Round(parts[i].Z * 10) / 10;
            }).ToList();
        }

        /// <summary>And back, with his type's weights.</summary>
        public static List<Part> Unpack(Player p, double z, List<double?>? packed)
        {
            if (p.Pos == "G") return new List<Part> { new Part("saves", "Save %", z, 1) };
            if (packed == null) return new List<Part>();
            return Shown(RoleWeights(p), i => i < packed.Count ? packed[i] : null, x => x);
        }

        private static List<Part> Shown(double[] w, Func<int, double?> value, Func<double, double> round)
        {
            var shown = Enumerable.Range(0, PartCount).Where(k => w[k] != 0 && value(k) != null).ToList();
            double total = 0;
            foreach (var k in shown) total += w[k];
            return shown.Select(k => new Part(PartKeys[k], PartLabels[k], round(value(k)!.Value), Js.Round(w[k] / total * 100) / 100)).ToList();
        }

        public static string Label(double z) =>
            z >= 1.5 ? "Far above expectations" : z >= 0.5 ? "Above expectations" : z > -0.5 ? "As expected" : z > -1.5 ? "Below expectations" : "Far below expectations";

        private static double Mean(double[] xs)
        {
            double sum = 0;
            foreach (var x in xs) sum += x;
            return sum / Math.Max(1, xs.Length);
        }

        private static double[] Standardize(double[] xs)
        {
            var m = Mean(xs);
            var sd = Math.Sqrt(Mean(xs.Select(x => (x - m) * (x - m)).ToArray()));
            return xs.Select(x => sd > 1e-9 ? (x - m) / sd : 0).ToArray();
        }

        /// <summary>
        /// What's left of <paramref name="y"/> after fitting it on the columns (least squares, with a constant): how far each
        /// is from what its ratings predict, in standard deviations.
        /// </summary>
        private static double[] Residual(double[] y, params double[][] columns)
        {
            var n = y.Length;
            if (n < 12) return new double[n];
            // Centre and scale each column so the equations are well behaved.
            var x = new[] { y.Select(_ => 1.0).ToArray() }.Concat(columns.Select(Standardize)).ToArray();
            var k = x.Length;
            double Dot(double[] a, double[] b)
            {
                double s = 0;
                for (var r = 0; r < n; r++) s += a[r] * b[r];
                return s;
            }
            var A = x.Select(xi => x.Select(xj => Dot(xi, xj)).ToArray()).ToArray();
            var b = x.Select(xi => Dot(xi, y)).ToArray();
            // Gaussian elimination with pivoting.
            for (var c = 0; c < k; c++)
            {
                var pivot = c;
                for (var r = c + 1; r < k; r++)
                    if (Math.Abs(A[r][c]) > Math.Abs(A[pivot][c])) pivot = r;
                (A[c], A[pivot]) = (A[pivot], A[c]);
                (b[c], b[pivot]) = (b[pivot], b[c]);
                if (Math.Abs(A[c][c]) < 1e-9) return Standardize(y);
                for (var r = c + 1; r < k; r++)
                {
                    var f = A[r][c] / A[c][c];
                    for (var j = c; j < k; j++) A[r][j] -= f * A[c][j];
                    b[r] -= f * b[c];
                }
            }
            var w = new double[k];
            for (var r = k - 1; r >= 0; r--)
            {
                var v = b[r];
                for (var j = r + 1; j < k; j++) v -= A[r][j] * w[j];
                w[r] = v / A[r][r];
            }
            var left = new double[n];
            for (var r = 0; r < n; r++)
            {
                double fit = 0;
                for (var j = 0; j < k; j++) fit += w[j] * x[j][r];
                left[r] = y[r] - fit;
            }
            return Standardize(left);
        }

        /// <summary>
        /// Everyone's standing for the season in progress, or the one just finished until the new one begins. Players who
        /// haven't played enough aren't in it.
        /// </summary>
        public static JsMap<SeasonPerformance> OfSeason(League league) =>
            Memo.Get($"season-performance:{Js.Text(league.Season)}:{Js.Text(league.Day)}:{league.Phase}", () => Compute(league));

        private static JsMap<SeasonPerformance> Compute(League league)
        {
            var result = new JsMap<SeasonPerformance>();
            var scale = PointsPerSd * Sliders.Get(league, "performance");
            void Put(Player p, double z, double gp, double full, List<Part> parts)
            {
                var rounded = Js.Round(z * 100) / 100;
                var capped = Math.Max(-Cap, Math.Min(Cap, rounded));
                result[p.Id] = new SeasonPerformance { Z = rounded, Bonus = Js.Round(capped * scale * Math.Min(1, gp / full) * 100) / 100, Label = Label(rounded), Gp = gp, Parts = parts };
            }
            bool Playing(Player p) => !string.IsNullOrEmpty(p.TeamId) && !(league.Retired?.Has(p.Id) ?? false);

            // ---- Skaters
            var skaters = league.Players.Values().Where(p => p.Skater != null && Playing(p) && league.SkaterStats.TryGet(p.Id, out var s) && s.Gp >= MinSkaterGames && s.Toi / s.Gp >= MinToi).ToList();
            // Plus-minus for each team as a whole, to judge its players against.
            var team = new Dictionary<string, (double Pm, double Toi)>();
            foreach (var p in skaters)
            {
                var s = league.SkaterStats[p.Id];
                team.TryGetValue(p.TeamId!, out var t);
                team[p.TeamId!] = (t.Pm + s.Pm, t.Toi + s.Toi);
            }
            foreach (var position in new[] { 'C', 'W', 'D' })
            {
                var group = skaters.Where(p => (p.Pos == "D" ? 'D' : p.Pos == "C" ? 'C' : 'W') == position).ToArray();
                if (group.Length < 12) continue;
                var st = group.Select(p => league.SkaterStats[p.Id]).ToArray();
                double[] Per60(Func<SkaterSeasonStats, double> f) => st.Select(s => f(s) / s.Toi * 3600).ToArray();
                double[] R(SkaterRating k) => group.Select(p => p.Skater![k]).ToArray();
                // Top-line players get better linemates and power-play time, so more is expected of them per 60: every part is
                // judged with his minutes in the picture.
                var toi = st.Select(s => s.Toi / s.Gp / 60).ToArray();
                var off = group.Select(p => Ratings.OffensiveDrive(p.Skater!)).ToArray();
                var def = group.Select(p => Ratings.DefensiveDrive(p.Skater!)).ToArray();
                var support = group.Select(p => (p.Skater!.Passing + p.Skater.OffIQ) / 2).ToArray();
                double[] shooting = R(SkaterRating.Shooting), offIQ = R(SkaterRating.OffIQ), handling = R(SkaterRating.Handling), checking = R(SkaterRating.Checking);
                var blend = Standardize(off.Select((v, i) => (v + shooting[i] + support[i]) / 3).ToArray());
                var parts = new double[PartCount][];
                // (With a curve, since stars' production runs ahead of a straight line.)
                parts[Scoring] = Residual(Per60(s => s.G + s.A - (1 - PpWeight) * (s.Ppg + s.Ppa)), off, shooting, support, blend.Select(v => v * v).ToArray(), toi);
                parts[Goals] = Residual(Per60(s => s.G - (1 - PpWeight) * s.Ppg), shooting, offIQ, handling, toi);
                parts[Assists] = Residual(Per60(s => s.A - (1 - PpWeight) * s.Ppa), R(SkaterRating.Passing), offIQ, handling, toi);
                parts[Defense] = Residual(group.Select((p, i) =>
                {
                    var t = team[p.TeamId!];
                    return (st[i].Pm / st[i].Toi - (t.Toi != 0 ? t.Pm / t.Toi : 0)) * 3600;
                }).ToArray(), def, off, toi);
                parts[Physical] = Residual(Per60(s => s.Hits + 1.5 * s.Blk), checking, R(SkaterRating.DefIQ), toi);
                // (Taking few penalties is the good direction.)
                parts[Discipline] = Residual(Per60(s => -s.Pim), R(SkaterRating.Discipline), checking, toi);
                var takers = Enumerable.Range(0, st.Length).Where(i => st[i].Fow + st[i].Fol >= MinFaceoffs).ToArray();
                var won = Residual(takers.Select(i => st[i].Fow / (st[i].Fow + st[i].Fol)).ToArray(), takers.Select(i => group[i].Skater!.Faceoffs).ToArray(), takers.Select(i => toi[i]).ToArray());
                parts[Faceoffs] = st.Select(_ => double.NaN).ToArray();
                for (var k = 0; k < takers.Length; k++) parts[Faceoffs][takers[k]] = won[k];

                var weights = group.Select(RoleWeights).ToArray();
                double? Value(int player, int part) => double.IsNaN(parts[part][player]) || double.IsInfinity(parts[part][player]) ? (double?)null : parts[part][player];
                var together = group.Select((p, i) =>
                {
                    double sum = 0, total = 0;
                    for (var k = 0; k < PartCount; k++)
                    {
                        if (weights[i][k] == 0 || !(Value(i, k) is double v)) continue;
                        sum += weights[i][k] * v;
                        total += weights[i][k];
                    }
                    return total != 0 ? sum / total : 0;
                }).ToArray();
                // (And whatever is left that still tracks overall rating is taken out too.)
                var z = Residual(together, group.Select(p => Ratings.SkaterOverall(p.Skater!, p.Pos)).ToArray());
                for (var i = 0; i < group.Length; i++)
                {
                    var player = i;
                    Put(group[i], z[i], st[i].Gp, FullSkaterGames, Shown(weights[i], k => Value(player, k), x => Js.Round(x * 100) / 100));
                }
            }

            // ---- Goalies
            var goalies = league.Players.Values().Where(p => p.Goalie != null && Playing(p) && league.GoalieStats.TryGet(p.Id, out var s) && s.Gp >= MinGoalieGames && s.Sa > 0).ToArray();
            if (goalies.Length >= 12)
            {
                var z = Residual(goalies.Select(p => 1 - league.GoalieStats[p.Id].Ga / league.GoalieStats[p.Id].Sa).ToArray(), goalies.Select(p => Ratings.GoalieQuality(p.Goalie!)).ToArray());
                for (var i = 0; i < goalies.Length; i++)
                    Put(goalies[i], z[i], league.GoalieStats[goalies[i].Id].Gp, FullGoalieGames, new List<Part> { new Part("saves", "Save %", z[i], 1) });
            }
            return result;
        }
    }
}
