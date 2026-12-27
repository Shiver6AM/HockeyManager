using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Made-up players. The twin of the player half of sim-core's generate.ts; <see cref="LeagueMaker"/> has the other.
    /// </summary>
    public static class Generator
    {
        private static double[] Offsets(params (SkaterRating, double)[] offsets)
        {
            var by = new double[10];
            foreach (var (k, x) in offsets) by[(int)k] = x;
            return by;
        }

        private const SkaterRating Skating = SkaterRating.Skating, Shooting = SkaterRating.Shooting, Passing = SkaterRating.Passing, Handling = SkaterRating.Handling, OffIQ = SkaterRating.OffIQ,
            DefIQ = SkaterRating.DefIQ, Checking = SkaterRating.Checking, Faceoffs = SkaterRating.Faceoffs, Discipline = SkaterRating.Discipline, Endurance = SkaterRating.Endurance;

        /// <summary>What each playing style is better and worse at, and how common it is at a level (under 62, 70, 78, 84, 88 and above).</summary>
        private static readonly (string Name, double[] Offsets, double[] Common)[] ForwardStyles =
        {
            ("Sniper", Offsets((Shooting, 9), (OffIQ, 3), (Handling, 2), (DefIQ, -6), (Checking, -4)), new[] { 0.8, 1, 1, 1.1, 1.3, 1.5 }),
            ("Playmaker", Offsets((Passing, 9), (OffIQ, 5), (Handling, 3), (Shooting, -3), (DefIQ, -3), (Checking, -5)), new[] { 0.8, 1, 1, 1.1, 1.3, 1.5 }),
            ("Power Forward", Offsets((Checking, 10), (Shooting, 3), (Skating, -2), (Handling, -2)), new[] { 1, 1, 1, 0.9, 0.7, 0.5 }),
            ("Two-Way", Offsets((DefIQ, 8), (Faceoffs, 3), (Shooting, -3), (OffIQ, -1)), new[] { 1, 1, 1, 1, 0.8, 0.6 }),
            ("Speedster", Offsets((Skating, 10), (Handling, 3), (Checking, -6), (DefIQ, -3), (Passing, -1)), new double[] { 1, 1, 1, 1, 1, 1 }),
            ("Grinder", Offsets((Checking, 9), (DefIQ, 4), (Endurance, 3), (Shooting, -6), (Handling, -6), (Passing, -5), (OffIQ, -5), (Discipline, -6)), new[] { 3, 1.2, 0.3, 0.06, 0.01, 0 }),
            ("Enforcer", Offsets((Checking, 13), (Endurance, 2), (Skating, -4), (Shooting, -9), (Handling, -9), (Passing, -8), (OffIQ, -8), (DefIQ, -2), (Discipline, -14)), new[] { 1.6, 0.35, 0.05, 0.005, 0, 0 }),
        };
        private static readonly (string Name, double[] Offsets, double[] Common)[] DefenseStyles =
        {
            ("Offensive D", Offsets((Passing, 7), (OffIQ, 7), (Skating, 4), (Shooting, 5), (DefIQ, -5), (Checking, -5)), new[] { 0.8, 1, 1, 1.1, 1.3, 1.5 }),
            ("Shutdown D", Offsets((DefIQ, 7), (Checking, 8), (OffIQ, -7), (Passing, -4), (Shooting, -3)), new[] { 1.4, 1.2, 1, 0.7, 0.4, 0.25 }),
            ("Two-Way D", Offsets((Skating, 2), (DefIQ, 2), (Passing, 1)), new[] { 1, 1, 1, 1, 1, 1.1 }),
        };
        /// <summary>Once-a-generation talent: elite everywhere, no real weakness. Never picked at random.</summary>
        private static readonly double[] Generational = Offsets((Skating, 4), (Shooting, 3), (Passing, 4), (Handling, 4), (OffIQ, 5), (DefIQ, -2), (Checking, -4), (Endurance, 3));

        private static readonly double[] NationalityWeights = Names.Pools.Select(p => p.Weight).ToArray();
        private static readonly double[] Ages = { 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37 };
        private static readonly double[] AgeWeights = { 1, 3, 5, 7, 9, 10, 10, 10, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0.5 };

        /// <summary>Where someone's name is from.</summary>
        internal static Names.Pool NamePool(Rng rng) => Names.Pools[rng.Weighted(NationalityWeights)];

        /// <summary>A playing style for a level: role players dominate the bottom of the league and are almost never stars. Null for goalies.</summary>
        public static string? ArchetypeFor(Rng rng, string pos, double level)
        {
            if (pos == "G") return null;
            var band = level < 62 ? 0 : level < 70 ? 1 : level < 78 ? 2 : level < 84 ? 3 : level < 88 ? 4 : 5;
            var styles = pos == "D" ? DefenseStyles : ForwardStyles;
            return styles[rng.Weighted(styles.Select(s => s.Common[band]).ToArray())].Name;
        }

        /// <summary>Players before and after their prime are a bit weaker at a given depth.</summary>
        private static double AgeAdjustment(double age) => age <= 20 ? -4 : age <= 22 ? -2 : age >= 35 ? -3 : age >= 33 ? -1 : 0;

        private static double Potential(Rng rng, double overall, double age)
        {
            if (age >= 27) return overall;
            var years = 27 - age;
            var growth = Math.Max(0, rng.Normal(years * 1.8, 3 + years * 0.6));
            return Js.Round(Js.Clamp(overall + growth, overall, 97));
        }

        private static Contract ContractFor(Rng rng, double overall, double age)
        {
            if (age <= 21) return new Contract { Salary = 950_000, YearsLeft = rng.Int(1, 3), Kind = "ELC", ExpiresAs = "RFA" };
            var salary = Js.Round(Js.Clamp(Contracts.SalaryScale(overall) * rng.Normal(1, 0.15), 775_000, 15_500_000) / 25_000) * 25_000;
            return new Contract { Salary = salary, YearsLeft = rng.Int(1, age >= 34 ? 1 : age >= 31 ? 3 : 6), Kind = "standard", ExpiresAs = age + 1 >= 27 ? "UFA" : "RFA" };
        }

        private static SkaterRatings SkaterRatingsFor(Rng rng, string pos, double target, string archetype)
        {
            var offsets = Generational;
            if (archetype != "Generational")
            {
                offsets = new double[10];
                foreach (var s in pos == "D" ? DefenseStyles : ForwardStyles)
                    if (s.Name == archetype) offsets = s.Offsets;
            }
            var r = new SkaterRatings();
            for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++)
            {
                var v = target + offsets[(int)k] + rng.Normal(0, 4);
                if (k == Faceoffs) v += pos == "C" ? 4 : -14;
                if (k == Discipline) v = 72 + offsets[(int)k] + rng.Normal(0, 9);
                if (pos == "D" && k == Shooting) v -= 4;
                r[k] = Js.Round(Js.Clamp(v, 25, 99));
            }
            return r;
        }

        /// <summary>What a style of player is better and worse at than another, rating by rating.</summary>
        internal static double[] Between(string pos, string from, string to)
        {
            var styles = pos == "D" ? DefenseStyles : ForwardStyles;
            double[] Of(string name) => styles.Where(s => s.Name == name).Select(s => s.Offsets).FirstOrDefault() ?? new double[10];
            var (a, b) = (Of(from), Of(to));
            return a.Select((x, i) => b[i] - x).ToArray();
        }

        /// <summary>Nudge every rating so that his overall lands on the target.</summary>
        internal static void FitToTarget(Player p, double target)
        {
            for (var i = 0; i < 3; i++)
            {
                var diff = target - Ratings.Overall(p);
                if (diff == 0) return;
                if (p.Skater != null)
                {
                    for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++)
                        if (k != Discipline) p.Skater[k] = Js.Round(Js.Clamp(p.Skater[k] + diff, 25, 99));
                }
                else
                    for (var k = GoalieRating.Reflexes; k <= GoalieRating.Mental; k++) p.Goalie![k] = Js.Round(Js.Clamp(p.Goalie[k] + diff, 25, 99));
            }
        }

        /// <summary>A new player around a level. The caller gives him his id.</summary>
        public static Player Player(Rng rng, string pos, double target, double season, double? forcedAge = null, string? forcedArchetype = null)
        {
            var age = forcedAge ?? Ages[rng.Weighted(AgeWeights)];
            var overall = Js.Round(Js.Clamp(target + AgeAdjustment(age), 40, 97));
            var names = NamePool(rng);
            var p = new Player { FirstName = rng.Pick(names.First), LastName = rng.Pick(names.Last), Nationality = names.Nationality, Pos = pos, BirthYear = season - age };
            if (pos == "G")
            {
                p.Archetype = rng.Pick(new[] { "Butterfly", "Hybrid", "Athletic" });
                double G(double bias) => Js.Round(Js.Clamp(overall + bias + rng.Normal(0, 3), 25, 99));
                p.Goalie = new GoalieRatings();
                p.Goalie.Reflexes = G(p.Archetype == "Athletic" ? 4 : 0);
                p.Goalie.Positioning = G(p.Archetype == "Butterfly" ? 4 : 0);
                p.Goalie.Rebounds = G(p.Archetype == "Hybrid" ? 3 : -1);
                p.Goalie.Mental = G(0);
            }
            else
            {
                p.Archetype = forcedArchetype ?? ArchetypeFor(rng, pos, overall)!;
                p.Skater = SkaterRatingsFor(rng, pos, overall, p.Archetype);
            }
            p.Shoots = rng.Chance(pos == "RW" ? 0.35 : 0.62) ? "L" : "R";
            p.Hidden = new HiddenTraits
            {
                Consistency = Js.Clamp(rng.Normal(0.65, 0.15), 0.2, 1),
                InjuryProneness = Js.Clamp(rng.Normal(0.3, 0.15), 0.02, 0.95),
                Personality = new HiddenTraitsPersonality { Greed = rng.Next(), Loyalty = rng.Next(), Ambition = rng.Next() },
            };
            FitToTarget(p, overall);
            var now = Ratings.Overall(p);
            p.Hidden.Potential = Potential(rng, now, age);
            if (Ratings.ArchetypeCeiling(p.Archetype) is double cap) p.Hidden.Potential = Math.Max(now, Math.Min(p.Hidden.Potential, Js.Round(cap + rng.Normal(0, 1.5))));
            p.Contract = ContractFor(rng, now, age);
            return p;
        }

        /// <summary>The average overall, and its spread, of the players an NHL-sized league would use: 21 skaters and 2 goalies a team.</summary>
        public static (double Mean, double Spread) Talent(League league, bool skaters = true, bool goalies = true)
        {
            var teams = league.Teams.Count;
            var active = league.Players.Values().Where(p => !(league.Retired?.Has(p.Id) ?? false) && p.DraftClass == null).ToList();
            IEnumerable<double> Best(bool goalie, int n) => Js.Sort(active.Where(p => p.Pos == "G" == goalie).Select(Ratings.Overall).ToList(), (a, b) => b - a).Take(n);
            var all = new List<double>();
            if (skaters) all.AddRange(Best(false, teams * 21));
            if (goalies) all.AddRange(Best(true, teams * 2));
            double sum = 0, squares = 0;
            foreach (var x in all) sum += x;
            var mean = sum / all.Count;
            foreach (var x in all) squares += (x - mean) * (x - mean);
            return (mean, Math.Sqrt(squares / all.Count));
        }
    }
}
