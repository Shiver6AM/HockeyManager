using System;
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>
    /// Young players grow toward their hidden potential, veterans decline (speed first, hockey sense last), and some surprise.
    /// Half of a year's change trickles in during the season, a rating point at a time (<see cref="Day"/>); the summer brings
    /// the rest, along with all that depends on how the season went (<see cref="Summer"/>). The twin of sim-core's development.ts.
    /// </summary>
    public static class Development
    {
        /// <summary>Share of the gap to his potential closed in a year, from 18 to 27.</summary>
        private static readonly double[] Growth = { 0.3, 0.3, 0.28, 0.26, 0.24, 0.21, 0.17, 0.13, 0.1, 0.06 };
        private const double DeclineStart = 30, DeclineBase = 0.6, DeclinePerYear = 0.55, Noise = 1.25, BreakoutChance = 0.04, BustChance = 0.04, InSeasonShare = 0.5;
        /// <summary>Goalies develop and decline later.</summary>
        private const double GoalieAgeShift = 2;

        // How much each rating moves, in the order of SkaterRating and GoalieRating.
        private static readonly double[] SkaterGrowth = { 1.0, 1.0, 1.0, 1.0, 1.0, 1.05, 1.0, 0.8, 0, 0.9 };
        private static readonly double[] SkaterDecline = { 1.5, 1.0, 0.7, 1.1, 0.5, 0.5, 0.9, 0.3, 0, 1.4 };
        private static readonly double[] GoalieGrowth = { 1.0, 1.1, 1.0, 1.0 };
        private static readonly double[] GoalieDecline = { 1.5, 0.6, 0.9, 0.5 };
        private const int DisciplineIndex = (int)SkaterRating.Discipline;

        private static double[] Weights(Player p, bool growing) => p.Skater != null ? growing ? SkaterGrowth : SkaterDecline : growing ? GoalieGrowth : GoalieDecline;

        private static double Get(Player p, int i) => p.Skater != null ? p.Skater[(SkaterRating)i] : p.Goalie![(GoalieRating)i];

        private static void Set(Player p, int i, double value)
        {
            if (p.Skater != null) p.Skater[(SkaterRating)i] = value;
            else p.Goalie![(GoalieRating)i] = value;
        }

        /// <summary>What a season was like for a player.</summary>
        public struct Usage
        {
            /// <summary>Regular-season games (0 for juniors), and average minutes for a skater.</summary>
            public double Gp, Toi;
            public bool OnRoster;
            /// <summary>How his season went against expectations, in overall points (see <see cref="Performance"/>).</summary>
            public double Performance;
        }

        private static double UsageFactor(Player p, in Usage u)
        {
            if (!u.OnRoster) return 1.0; // big minutes at a lower level
            if (p.Pos == "G") return u.Gp >= 30 ? 1.15 : u.Gp >= 12 ? 1.0 : 0.85;
            if (u.Gp >= 40 && u.Toi >= 15) return 1.15;
            if (u.Gp >= 20) return 1.0;
            return 0.85;
        }

        /// <summary>What a year should bring a player whose overall was <paramref name="start"/> when it began.</summary>
        private static (double Growth, double Decline, double NewAge, double EffAge) YearPlan(League league, Player p, double start)
        {
            var newAge = Ratings.Age(p, league.Season) + 1;
            var effAge = newAge - (p.Pos == "G" ? GoalieAgeShift : 0);
            var rate = effAge <= 18 ? Growth[0] : effAge <= 27 ? Growth[(int)effAge - 18] : 0;
            var growth = Math.Max(0, p.Hidden.Potential - start) * rate * Staff.Development(league, p.TeamId ?? p.ProspectOf) * Sliders.Get(league, "development");
            // Late bloomers grow fast once they get going.
            if ((p.Hidden.Sleeper ?? 0) != 0 && newAge <= 23) growth *= 1.8;
            var decline = effAge >= DeclineStart ? (DeclineBase + (effAge - DeclineStart) * DeclinePerYear) * Sliders.Get(league, "aging") : 0;
            return (growth, decline, newAge, effAge);
        }

        private static double Round4(double x) => Js.Round(x * 10_000) / 10_000;

        private static double Exact(Player p) => p.Skater != null ? Ratings.SkaterOverall(p.Skater, p.Pos) : Ratings.GoalieQuality(p.Goalie!);

        /// <summary>
        /// One regular-season day for everyone still playing. Each is owed a share of his year's growth or decline, and when a
        /// whole rating point has built up, one of his ratings moves by one.
        /// </summary>
        public static void Day(League league, double seasonDays)
        {
            if (seasonDays <= 0) return;
            foreach (var p in league.Players.Values())
            {
                if (league.Retired != null && league.Retired.Has(p.Id) || p.DraftClass != null) continue;
                var ds = p.DevSeason != null && p.DevSeason.Season == league.Season ? p.DevSeason : null;
                var plan = YearPlan(league, p, ds?.Start ?? Exact(p));
                var perDay = (plan.Growth - plan.Decline) * InSeasonShare / seasonDays;
                if (perDay == 0) continue; // (mid-career: nothing to track)
                ds ??= p.DevSeason = new PlayerDevSeason { Season = league.Season, Start = Round4(Exact(p)) };
                var weights = Weights(p, perDay > 0);
                // The summer moves every rating by about the same amount; here that amount arrives one rating at a time.
                double total = 0;
                foreach (var w in weights) total += w;
                var carry = ds.Carry + perDay * total;
                if (Math.Abs(carry) >= 1)
                {
                    var rng = new Rng(Rng.DeriveSeed(league.Seed, $"dev-day:{Js.Text(league.Season)}:{Js.Text(league.Day)}:{p.Id}"));
                    while (Math.Abs(carry) >= 1)
                    {
                        var up = carry > 0;
                        var keys = new List<int>();
                        var odds = new List<double>();
                        for (var i = 0; i < weights.Length; i++)
                        {
                            if (!(weights[i] > 0) || !(up ? Get(p, i) < 99 : Get(p, i) > 20)) continue;
                            keys.Add(i);
                            odds.Add(weights[i]);
                        }
                        if (keys.Count == 0)
                        {
                            carry = 0;
                            break;
                        }
                        var k = keys[rng.Weighted(odds)];
                        var was = Exact(p);
                        Set(p, k, Get(p, k) + (up ? 1 : -1));
                        ds.Applied = Round4(ds.Applied + Exact(p) - was);
                        carry -= up ? 1 : -1;
                    }
                }
                ds.Carry = Round4(carry);
            }
        }

        /// <summary>
        /// Change a player's ratings for a summer: what's left of the year's development after what came during the season.
        /// Returns his overall when the season began, and now.
        /// </summary>
        public static (double Before, double After) Summer(League league, Player p, in Usage u)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"dev:{Js.Text(league.Season)}:{p.Id}"));
            var before = Ratings.Overall(p);
            // What already arrived during the season (nothing for someone who didn't play one).
            var ds = p.DevSeason != null && p.DevSeason.Season == league.Season ? p.DevSeason : null;
            var applied = ds?.Applied ?? 0;
            var yearStart = ds != null ? Js.Round(ds.Start) : before;
            p.DevSeason = null;
            var (growth, decline, newAge, effAge) = YearPlan(league, p, before - applied);

            // The whole year's, with the ice-time factor now that the season is known, less what he already has.
            var delta = growth * UsageFactor(p, u) - decline - applied;
            // A strong season adds to it and a poor one takes away. It bends the path he was on: it can't carry a young player
            // past his potential or make a veteran better than he was, by more than half a point.
            var perf = u.Performance;
            if (perf > 0)
            {
                var room = effAge >= 28 ? decline : Math.Max(0, p.Hidden.Potential - (before + delta));
                perf = Math.Min(perf, room + 0.5);
            }
            delta += perf;
            delta += rng.Normal(0, Noise);
            if (effAge <= 24 && rng.Chance(BreakoutChance * Sliders.Get(league, "surprises")))
            {
                delta += rng.Int(3, 6);
                p.Hidden.Potential += rng.Int(2, 5);
                if (Ratings.ArchetypeCeiling(p.Archetype) is double cap) p.Hidden.Potential = Math.Min(p.Hidden.Potential, Math.Max(before, cap + 3));
            }
            else if (effAge <= 24 && rng.Chance(BustChance * Sliders.Get(league, "surprises")))
            {
                delta -= rng.Int(2, 5);
                p.Hidden.Potential -= rng.Int(3, 6);
            }

            var weights = Weights(p, delta >= 0);
            var skater = p.Skater != null;
            for (var i = 0; i < weights.Length; i++)
            {
                if (skater && i == DisciplineIndex)
                {
                    // Players settle down with age.
                    if (newAge <= 30) Set(p, i, Js.Round(Js.Clamp(Get(p, i) + rng.Normal(0.4, 1), 25, 99)));
                    continue;
                }
                Set(p, i, Js.Clamp(Get(p, i) + delta * weights[i] + rng.Normal(0, 0.8), 20, 99));
            }
            // Correct so the overall moves by (about) delta, then round.
            var target = before + delta;
            for (var pass = 0; pass < 3; pass++)
            {
                var diff = target - Exact(p);
                for (var i = 0; i < weights.Length; i++)
                    if (!skater || i != DisciplineIndex) Set(p, i, Js.Clamp(Get(p, i) + diff, 20, 99));
            }
            for (var i = 0; i < weights.Length; i++) Set(p, i, Js.Round(Get(p, i)));

            var after = Ratings.Overall(p);
            if (effAge >= 27) p.Hidden.Potential = Math.Max(after, Math.Min(p.Hidden.Potential, after + 1));
            else p.Hidden.Potential = Js.Round(Math.Max(after, p.Hidden.Potential + rng.Normal(0, 1.2)));
            p.Hidden.Potential = Math.Min(99, p.Hidden.Potential);
            return (yearStart, after);
        }

        /// <summary>
        /// The chance he retires this summer. Age drives it, but so does whether he can still play: a serviceable veteran keeps
        /// going, a fading one stops early, and now and then someone walks away young for his own reasons.
        /// </summary>
        public static double RetirementChance(Player p, double newAge, bool signed)
        {
            var effAge = newAge - (p.Pos == "G" ? 1 : 0);
            var ovr = Ratings.Overall(p);
            if (!signed && newAge >= 28 && ovr < 56) return 0.6; // his career ends in the minors
            if (effAge >= 44) return 1;
            var start = effAge < 29 ? 0.002 : effAge < 32 ? 0.006 : effAge == 32 ? 0.03 : 0.05 + (effAge - 33) * 0.11 + (effAge >= 40 ? 0.15 : 0);
            // How far above a replacement-level player he is, in tens of rating points.
            var serviceable = (ovr - 66) / 10;
            var chance = start * JsMath.Exp(-0.9 * serviceable);
            if (!signed && effAge >= 30) chance += 0.25;
            if (effAge >= 41) chance = Math.Max(chance, 0.3);
            return Js.Clamp(chance, 0, 0.97);
        }
    }
}
