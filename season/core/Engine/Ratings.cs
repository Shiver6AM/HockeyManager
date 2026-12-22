using System;

namespace HockeyGM.Season
{
    public enum SkaterRating { Skating, Shooting, Passing, Handling, OffIQ, DefIQ, Checking, Faceoffs, Discipline, Endurance }
    public enum GoalieRating { Reflexes, Positioning, Rebounds, Mental }

    public sealed partial class SkaterRatings
    {
        /// <summary>Role skills worked out from these ratings: see <see cref="Systems.RoleSkills"/>.</summary>
        internal Systems.CachedRoles? Roles;

        public double this[SkaterRating k]
        {
            get => k switch
            {
                SkaterRating.Skating => Skating,
                SkaterRating.Shooting => Shooting,
                SkaterRating.Passing => Passing,
                SkaterRating.Handling => Handling,
                SkaterRating.OffIQ => OffIQ,
                SkaterRating.DefIQ => DefIQ,
                SkaterRating.Checking => Checking,
                SkaterRating.Faceoffs => Faceoffs,
                SkaterRating.Discipline => Discipline,
                _ => Endurance,
            };
            set
            {
                switch (k)
                {
                    case SkaterRating.Skating: Skating = value; break;
                    case SkaterRating.Shooting: Shooting = value; break;
                    case SkaterRating.Passing: Passing = value; break;
                    case SkaterRating.Handling: Handling = value; break;
                    case SkaterRating.OffIQ: OffIQ = value; break;
                    case SkaterRating.DefIQ: DefIQ = value; break;
                    case SkaterRating.Checking: Checking = value; break;
                    case SkaterRating.Faceoffs: Faceoffs = value; break;
                    case SkaterRating.Discipline: Discipline = value; break;
                    default: Endurance = value; break;
                }
            }
        }
    }

    public sealed partial class GoalieRatings
    {
        public double this[GoalieRating k]
        {
            get => k switch
            {
                GoalieRating.Reflexes => Reflexes,
                GoalieRating.Positioning => Positioning,
                GoalieRating.Rebounds => Rebounds,
                _ => Mental,
            };
            set
            {
                switch (k)
                {
                    case GoalieRating.Reflexes: Reflexes = value; break;
                    case GoalieRating.Positioning: Positioning = value; break;
                    case GoalieRating.Rebounds: Rebounds = value; break;
                    default: Mental = value; break;
                }
            }
        }
    }

    /// <summary>From ratings to one number: the twin of sim-core's ratings.ts. (Sums are in the same order: it can change the last digit.)</summary>
    public static class Ratings
    {
        internal static readonly (SkaterRating, double)[] Forward =
        {
            (SkaterRating.Skating, 0.17), (SkaterRating.Shooting, 0.18), (SkaterRating.Passing, 0.15), (SkaterRating.Handling, 0.14),
            (SkaterRating.OffIQ, 0.18), (SkaterRating.DefIQ, 0.08), (SkaterRating.Checking, 0.04), (SkaterRating.Endurance, 0.06),
        };
        internal static readonly (SkaterRating, double)[] Center =
        {
            (SkaterRating.Skating, 0.17), (SkaterRating.Shooting, 0.15), (SkaterRating.Passing, 0.15), (SkaterRating.Handling, 0.14),
            (SkaterRating.OffIQ, 0.18), (SkaterRating.DefIQ, 0.08), (SkaterRating.Checking, 0.04), (SkaterRating.Endurance, 0.06),
            (SkaterRating.Faceoffs, 0.05),
        };
        internal static readonly (SkaterRating, double)[] Defense =
        {
            (SkaterRating.Skating, 0.17), (SkaterRating.Shooting, 0.06), (SkaterRating.Passing, 0.14), (SkaterRating.Handling, 0.08),
            (SkaterRating.OffIQ, 0.1), (SkaterRating.DefIQ, 0.26), (SkaterRating.Checking, 0.13), (SkaterRating.Endurance, 0.06),
        };

        /// <summary>His rating if he played there.</summary>
        public static double SkaterOverall(SkaterRatings r, string pos)
        {
            double sum = 0, total = 0;
            foreach (var (k, w) in pos == "D" ? Defense : pos == "C" ? Center : Forward)
            {
                sum += r[k] * w;
                total += w;
            }
            return sum / total;
        }

        public static double GoalieQuality(GoalieRatings g)
        {
            double sum = 0, total = 0;
            sum += g.Reflexes * 0.35; total += 0.35;
            sum += g.Positioning * 0.35; total += 0.35;
            sum += g.Rebounds * 0.15; total += 0.15;
            sum += g.Mental * 0.15; total += 0.15;
            return sum / total;
        }

        public static double Overall(Player p) => Js.Round(p.Pos == "G" ? GoalieQuality(p.Goalie!) : SkaterOverall(p.Skater!, p.Pos));

        /// <summary>Offensive threat of a skater: drives attempt rate and chance creation.</summary>
        public static double OffensiveDrive(SkaterRatings r) => 0.3 * r.Skating + 0.25 * r.Handling + 0.2 * r.Passing + 0.25 * r.OffIQ;

        /// <summary>Ability to suppress the other team's attempts.</summary>
        public static double DefensiveDrive(SkaterRatings r) => 0.45 * r.DefIQ + 0.3 * r.Skating + 0.25 * r.Checking;

        public static double Age(Player p, double season) => season - p.BirthYear;

        /// <summary>Highest ceiling a playing style can realistically reach (callers add a little noise).</summary>
        public static double? ArchetypeCeiling(string archetype) => archetype switch { "Enforcer" => 74, "Grinder" => 82, "Shutdown D" => 90, _ => (double?)null };

        internal static bool IsForward(string pos) => pos == "C" || pos == "LW" || pos == "RW";

        /// <summary>'F', 'D' or 'G'.</summary>
        internal static char Group(Player p) => p.Pos == "G" ? 'G' : p.Pos == "D" ? 'D' : 'F';
    }
}
