using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    public enum Role { NetFront, Bumper, HalfWall, OneTimer, Point, Forecheck, Transition, PkForward, PkDefense, Shootout }

    /// <summary>A spot in a unit.</summary>
    public sealed class Slot
    {
        public readonly string Label;
        public readonly Role Role;
        /// <summary>How often this spot shoots, relative to 1.</summary>
        public readonly double Shoot;

        public Slot(string label, Role role, double shoot)
        {
            Label = label;
            Role = role;
            Shoot = shoot;
        }
    }

    /// <summary>What a unit's system does while it's on the ice: 1 (or 0 for the adjustments) is neutral.</summary>
    public struct SystemEffect
    {
        /// <summary>Own shot attempts, shooting percentage and rebound chance.</summary>
        public double Att, Shq, Rebound;
        /// <summary>Weight on defensemen as shooters.</summary>
        public double DShare;
        /// <summary>The opponent's attempts and shooting percentage.</summary>
        public double OppAtt, OppShq;
        /// <summary>Rating points for suiting the system.</summary>
        public double OffAdj, DefAdj;

        public static readonly SystemEffect Neutral = new SystemEffect { Att = 1, Shq = 1, Rebound = 1, DShare = 1, OppAtt = 1, OppShq = 1 };
    }

    /// <summary>
    /// Role skills (how good a player is at a specific job, from his ratings, his style and a quirk of his own) and team
    /// systems, which reward the skills they depend on. The twin of sim-core's systems.ts.
    /// </summary>
    public static class Systems
    {
        public const int RoleCount = 10;
        /// <summary>The names in league documents, by <see cref="Role"/>.</summary>
        public static readonly IReadOnlyList<string> RoleNames = new[] { "netFront", "bumper", "halfWall", "oneTimer", "point", "forecheck", "transition", "pkForward", "pkDefense", "shootout" };
        public static readonly IReadOnlyList<string> RoleLabels = new[] { "Net front", "Bumper / slot", "Half wall", "One-timer", "Point", "Forecheck", "Transition", "PK forward", "PK defense", "Shootout" };

        private const SkaterRating Skating = SkaterRating.Skating, Shooting = SkaterRating.Shooting, Passing = SkaterRating.Passing, Handling = SkaterRating.Handling,
            OffIQ = SkaterRating.OffIQ, DefIQ = SkaterRating.DefIQ, Checking = SkaterRating.Checking, Discipline = SkaterRating.Discipline, Endurance = SkaterRating.Endurance;

        private static readonly (SkaterRating, double)[][] Weights =
        {
            new[] { (Checking, 0.4), (Handling, 0.25), (Shooting, 0.25), (OffIQ, 0.1) },
            new[] { (Shooting, 0.45), (OffIQ, 0.3), (Passing, 0.15), (Handling, 0.1) },
            new[] { (Passing, 0.45), (OffIQ, 0.3), (Handling, 0.25) },
            new[] { (Shooting, 0.65), (OffIQ, 0.2), (Handling, 0.15) },
            new[] { (Passing, 0.35), (Shooting, 0.3), (OffIQ, 0.25), (Skating, 0.1) },
            new[] { (Skating, 0.35), (Checking, 0.35), (Endurance, 0.15), (DefIQ, 0.15) },
            new[] { (Skating, 0.45), (Handling, 0.3), (Passing, 0.25) },
            new[] { (DefIQ, 0.45), (Skating, 0.3), (Discipline, 0.1), (Endurance, 0.15) },
            new[] { (DefIQ, 0.5), (Checking, 0.3), (Endurance, 0.2) },
            new[] { (Shooting, 0.5), (Handling, 0.5) },
        };

        private static double[] Points(params (Role, double)[] points)
        {
            var by = new double[RoleCount];
            foreach (var (r, x) in points) by[(int)r] = x;
            return by;
        }

        /// <summary>What each playing style is built for.</summary>
        private static readonly Dictionary<string, double[]> Style = new Dictionary<string, double[]>
        {
            ["Power Forward"] = Points((Role.NetFront, 7), (Role.Forecheck, 6), (Role.Bumper, 2), (Role.Transition, -3)),
            ["Grinder"] = Points((Role.Forecheck, 6), (Role.NetFront, 4), (Role.PkForward, 4), (Role.HalfWall, -4), (Role.OneTimer, -4), (Role.Shootout, -6)),
            ["Enforcer"] = Points((Role.NetFront, 3), (Role.Forecheck, 4), (Role.HalfWall, -6), (Role.OneTimer, -6), (Role.Shootout, -8), (Role.PkForward, -3)),
            ["Sniper"] = Points((Role.OneTimer, 7), (Role.Bumper, 5), (Role.Shootout, 5), (Role.Forecheck, -3), (Role.PkForward, -3)),
            ["Playmaker"] = Points((Role.HalfWall, 7), (Role.Bumper, 2), (Role.Transition, 2), (Role.NetFront, -4), (Role.Forecheck, -2)),
            ["Two-Way"] = Points((Role.PkForward, 7), (Role.Forecheck, 3), (Role.Transition, 1)),
            ["Speedster"] = Points((Role.Transition, 7), (Role.Forecheck, 3), (Role.Shootout, 3), (Role.NetFront, -4)),
            ["Generational"] = Points((Role.HalfWall, 3), (Role.OneTimer, 3), (Role.Transition, 3), (Role.Shootout, 5)),
            ["Offensive D"] = Points((Role.Point, 7), (Role.Transition, 4), (Role.PkDefense, -5)),
            ["Shutdown D"] = Points((Role.PkDefense, 7), (Role.Point, -5), (Role.Transition, -3)),
            ["Two-Way D"] = Points((Role.Point, 2), (Role.PkDefense, 2), (Role.Transition, 1)),
        };

        /// <summary>Forwards rarely play the point well; defensemen rarely play the net front.</summary>
        private static readonly double[] ForForwards = Points((Role.Point, -6), (Role.PkDefense, -8)),
            ForDefense = Points((Role.NetFront, -8), (Role.Bumper, -5), (Role.OneTimer, -3), (Role.HalfWall, -3), (Role.Forecheck, -4), (Role.PkForward, -8), (Role.Shootout, -4));

        internal sealed class CachedRoles
        {
            /// <summary>What they were worked out from.</summary>
            public double[] From = null!;
            public string Id = "", Archetype = "", Pos = "";
            public double[]? Trained;
            public double[] Quirks = null!, Roles = null!;
        }

        private static readonly double[] NoRoles = new double[RoleCount];

        /// <summary>His skill at every role, 25 to 99 like his ratings, by <see cref="Role"/>. Goalies have none. Not to be changed.</summary>
        public static double[] RoleSkills(Player p)
        {
            var s = p.Skater;
            if (s == null) return NoRoles;
            var hit = s.Roles;
            if (hit != null && hit.Id == p.Id && hit.Archetype == p.Archetype && hit.Pos == p.Pos && Same(hit, p)) return hit.Roles;

            var now = new CachedRoles { Id = p.Id, Archetype = p.Archetype, Pos = p.Pos, From = new double[RoleCount], Roles = new double[RoleCount] };
            for (var i = 0; i < RoleCount; i++) now.From[i] = s[(SkaterRating)i];
            if (p.RoleTraining != null)
            {
                now.Trained = new double[RoleCount];
                for (var i = 0; i < RoleCount; i++) now.Trained[i] = p.RoleTraining.Or(RoleNames[i], 0);
            }
            if (hit != null && hit.Id == p.Id) now.Quirks = hit.Quirks;
            else
            {
                now.Quirks = new double[RoleCount];
                for (var i = 0; i < RoleCount; i++) now.Quirks[i] = new Rng(Rng.DeriveSeed(7, $"role:{p.Id}:{RoleNames[i]}")).Normal(0, 2.5);
            }
            Style.TryGetValue(p.Archetype, out var style);
            var position = p.Pos == "D" ? ForDefense : ForForwards;
            for (var i = 0; i < RoleCount; i++)
            {
                double v = 0;
                foreach (var (k, w) in Weights[i]) v += s[k] * w;
                v += style?[i] ?? 0;
                v += position[i];
                v += now.Quirks[i];
                v += now.Trained?[i] ?? 0;
                now.Roles[i] = Js.Round(Math.Max(25, Math.Min(99, v)));
            }
            s.Roles = now;
            return now.Roles;
        }

        private static bool Same(CachedRoles hit, Player p)
        {
            for (var i = 0; i < RoleCount; i++)
                if (hit.From[i] != p.Skater![(SkaterRating)i]) return false;
            if (hit.Trained == null || p.RoleTraining == null) return hit.Trained == null && p.RoleTraining == null;
            for (var i = 0; i < RoleCount; i++)
                if (hit.Trained[i] != p.RoleTraining.Or(RoleNames[i], 0)) return false;
            return true;
        }

        public static double RoleSkill(Player p, Role role) => RoleSkills(p)[(int)role];

        // ---- Team systems ----

        /// <summary>The choices in each group, in the order their fits are added up.</summary>
        public static readonly IReadOnlyList<string> Forechecks = new[] { "aggressive", "balanced", "trap" };
        public static readonly IReadOnlyList<string> Offenses = new[] { "cycle", "crash", "perimeter", "rush" };
        public static readonly IReadOnlyList<string> PowerPlays = new[] { "umbrella", "1-3-1", "overload" };
        public static readonly IReadOnlyList<string> PenaltyKills = new[] { "box", "diamond", "aggressive" };

        public static Tactics DefaultTactics() => new Tactics { Forecheck = "balanced", Offense = "cycle", Pp = "umbrella", Pk = "box" };

        /// <summary>Share of even-strength time for each forward line.</summary>
        public static double[] ForwardShare(Tactics t) => t.FUsage switch
        {
            "top-heavy" => new[] { 0.34, 0.28, 0.22, 0.16 },
            "top6" => new[] { 0.31, 0.3, 0.22, 0.17 },
            "top9" => new[] { 0.28, 0.27, 0.26, 0.19 },
            "roll4" => new[] { 0.255, 0.25, 0.25, 0.245 },
            _ => new[] { 0.285, 0.275, 0.245, 0.195 },
        };

        /// <summary>...and for each defense pair.</summary>
        public static double[] DefenseShare(Tactics t) => t.DUsage switch
        {
            "top2" => new[] { 0.43, 0.32, 0.25 },
            "top4" => new[] { 0.39, 0.37, 0.24 },
            "roll3" => new[] { 0.34, 0.335, 0.325 },
            _ => new[] { 0.37, 0.34, 0.29 },
        };

        private static readonly Slot[][] Formations =
        {
            new[]
            {
                new Slot("Point", Role.Point, 1.1), new Slot("Left flank", Role.OneTimer, 1.05), new Slot("Right flank", Role.HalfWall, 0.9),
                new Slot("Net front", Role.NetFront, 0.9), new Slot("Low slot", Role.Bumper, 1.0),
            },
            new[]
            {
                new Slot("Point", Role.Point, 0.7), new Slot("Half wall", Role.HalfWall, 0.8), new Slot("Bumper", Role.Bumper, 1.05),
                new Slot("Flank (one-timer)", Role.OneTimer, 1.12), new Slot("Net front", Role.NetFront, 0.9),
            },
            new[]
            {
                new Slot("Point", Role.Point, 1.0), new Slot("Weak-side point", Role.Point, 0.8), new Slot("Half wall", Role.HalfWall, 0.9),
                new Slot("Low post", Role.Bumper, 1.1), new Slot("Net front", Role.NetFront, 1.1),
            },
        };

        public static IReadOnlyList<Slot> PowerPlaySlots(string formation) => Formations[Index(PowerPlays, formation)];

        public static readonly IReadOnlyList<Slot> PkSlots = new[]
        {
            new Slot("PK forward", Role.PkForward, 1), new Slot("PK forward", Role.PkForward, 1), new Slot("PK defense", Role.PkDefense, 1), new Slot("PK defense", Role.PkDefense, 1),
        };
        public static readonly IReadOnlyList<Slot> Pk3Slots = new[] { new Slot("PK forward", Role.PkForward, 1), new Slot("PK defense", Role.PkDefense, 1), new Slot("PK defense", Role.PkDefense, 1) };
        public static readonly IReadOnlyList<Slot> Pp4Slots = new[]
        {
            new Slot("Half wall", Role.HalfWall, 0.9), new Slot("Flank (one-timer)", Role.OneTimer, 1.08), new Slot("Net front / bumper", Role.Bumper, 1.1), new Slot("Point", Role.Point, 0.9),
        };
        public static readonly IReadOnlyList<Slot> ThreeSlots = new[] { new Slot("Forward", Role.Transition, 1), new Slot("Forward", Role.Transition, 1), new Slot("Defense", Role.Transition, 0.8) };
        public static readonly IReadOnlyList<Slot> FourSlots = new[]
        {
            new Slot("Forward", Role.Transition, 1), new Slot("Forward", Role.Transition, 1), new Slot("Defense", Role.Point, 0.8), new Slot("Defense", Role.Point, 0.8),
        };
        public static readonly IReadOnlyList<Slot> ExtraAttackerSlots = new[]
        {
            new Slot("Net front", Role.NetFront, 1), new Slot("Half wall", Role.HalfWall, 1), new Slot("Flank", Role.OneTimer, 1.2),
            new Slot("Bumper", Role.Bumper, 1.1), new Slot("Point", Role.Point, 0.9), new Slot("Point", Role.Point, 0.9),
        };

        private static int Index(IReadOnlyList<string> names, string name)
        {
            for (var i = 0; i < names.Count; i++)
                if (names[i] == name) return i;
            throw new ArgumentException($"No system called \"{name}\"");
        }

        // How strongly suiting a system shows up, and the typical relative fit of a coach's pick (so that one is neutral).
        private const double ForecheckK = 0.75, OffenseK = 0.36, PpK = 2.2, PkK = 0.8;
        private const double ForecheckCenter = 1.1, OffenseCenter = 2.4, PpCenter = 0.2, PkCenter = 2.6;
        /// <summary>Typical fit of the units that play each situation.</summary>
        private const double EvFit = 73.5, PpFit = 82.5, PkFit = 80;

        /// <summary>How much better the chosen one fits than the average of its group.</summary>
        internal static double RelativeFit(double[] fits, int chosen)
        {
            double sum = 0;
            foreach (var x in fits) sum += x;
            return fits[chosen] - sum / fits.Length;
        }

        /// <summary>Roughly what each choice of a group is worth to everyone on the ice, in rating points, from <see cref="Fits"/>. 0 is a coach's usual pick.</summary>
        /// <param name="group">0 the forecheck, 1 the offense, 2 the power play, 3 the penalty kill.</param>
        public static double[] Worth(double[] fits, int group)
        {
            // (The forecheck's is split between offense and defense, about three quarters to each.)
            var (k, center) = group switch { 0 => (ForecheckK * 0.75, ForecheckCenter), 1 => (OffenseK, OffenseCenter), 2 => (PpK, PpCenter), _ => (PkK, PkCenter) };
            return Enumerable.Range(0, fits.Length).Select(i => Js.Round(k * (RelativeFit(fits, i) - center) * 10) / 10).ToArray();
        }

        /// <summary>In tens of rating points, -1.5 to 1.5.</summary>
        private static double Fit(double fit, double center) => Math.Max(-1.5, Math.Min(1.5, (fit - center) / 10));

        /// <summary>Even strength: forecheck and offensive style, given the unit's average skill at a role.</summary>
        internal static SystemEffect EvenStrength(Tactics t, Func<Role, double> avg)
        {
            var e = SystemEffect.Neutral;
            double forecheck = avg(Role.Forecheck), transition = avg(Role.Transition), pkForward = avg(Role.PkForward), halfWall = avg(Role.HalfWall), netFront = avg(Role.NetFront), point = avg(Role.Point);
            var relFc = RelativeFit(new[] { forecheck, (forecheck + transition) / 2, pkForward }, Index(Forechecks, t.Forecheck)) - ForecheckCenter;
            var relOz = RelativeFit(new[] { (forecheck + halfWall) / 2, netFront, point, transition }, Index(Offenses, t.Offense)) - OffenseCenter;
            // Suiting the forecheck helps where that system lives: pressure makes offense, the trap is a defensive structure.
            var (fo, fd) = t.Forecheck == "aggressive" ? (1.0, 0.5) : t.Forecheck == "trap" ? (0.5, 1.0) : (0.75, 0.75);
            e.OffAdj += ForecheckK * relFc * fo + OffenseK * relOz;
            e.DefAdj += ForecheckK * relFc * fd + OffenseK * relOz * 0.35;
            var fc = Fit(forecheck, EvFit);
            if (t.Forecheck == "aggressive")
            {
                e.Att *= 1.02 + 0.015 * fc;
                e.OppShq *= 1.02 - 0.012 * fc; // beaten forecheckers leave odd-man rushes
            }
            else if (t.Forecheck == "trap")
            {
                var disc = Fit(pkForward, EvFit);
                e.Att *= 0.975;
                e.OppAtt *= 0.975 - 0.012 * disc;
            }
            else e.Att *= 1 + 0.008 * fc;
            if (t.Offense == "cycle")
            {
                var x = Fit((forecheck + halfWall) / 2, EvFit);
                e.Att *= 1 + 0.012 * x;
                e.Shq *= 1 + 0.008 * x;
            }
            else if (t.Offense == "crash")
            {
                var x = Fit(netFront, EvFit);
                e.Att *= 0.975;
                e.Rebound *= 1.1 + 0.06 * x;
                e.Shq *= 1.0 + 0.015 * x;
            }
            else if (t.Offense == "perimeter")
            {
                var x = Fit(point, EvFit);
                e.Att *= 1.05 + 0.012 * x;
                e.Shq *= 0.975 + 0.015 * x;
                e.DShare *= 1.2;
            }
            else
            {
                var x = Fit(transition, EvFit);
                e.Att *= 0.975 + 0.008 * x;
                e.Shq *= 1.02 + 0.02 * x;
            }
            return e;
        }

        /// <param name="rel">Relative fit of the formation, if there's a full unit to judge.</param>
        internal static SystemEffect PowerPlay(string formation, double slotFit, double? rel)
        {
            var x = Fit(slotFit, PpFit);
            var e = SystemEffect.Neutral;
            e.OffAdj += PpK * ((rel ?? PpCenter) - PpCenter);
            if (formation == "umbrella")
            {
                e.Att *= 1.02 + 0.015 * x;
                e.Shq *= 0.985 + 0.015 * x;
                e.DShare *= 1.15;
            }
            else if (formation == "1-3-1")
            {
                e.Att *= 0.985 + 0.012 * x;
                e.Shq *= 1.02 + 0.02 * x;
            }
            else
            {
                e.Att *= 1 + 0.012 * x;
                e.Shq *= 0.99 + 0.015 * x;
                e.Rebound *= 1.12;
            }
            return e;
        }

        /// <param name="against">The other team's formation: each strategy counters one.</param>
        internal static SystemEffect PenaltyKill(string strategy, double fit, string against, double rel)
        {
            var x = Fit(fit, PkFit);
            var e = SystemEffect.Neutral;
            e.DefAdj += PkK * (rel - PkCenter);
            if (strategy == "box")
            {
                e.OppAtt *= 1.015 - 0.012 * x;
                e.OppShq *= 0.98 - 0.012 * x;
            }
            else if (strategy == "diamond")
            {
                e.OppAtt *= 1 - 0.012 * x;
                e.OppShq *= 1 - 0.012 * x;
            }
            else
            {
                e.OppAtt *= 0.96 - 0.015 * x;
                e.OppShq *= 1.04 - 0.012 * x;
                e.Att *= 1.3; // short-handed chances
            }
            if ((strategy == "box" ? "umbrella" : strategy == "diamond" ? "1-3-1" : "overload") == against) e.OppShq *= 0.98;
            return e;
        }

        internal static double PowerPlayRelativeFit(List<double[]> unit, string formation)
        {
            var fits = new double[Formations.Length];
            for (var k = 0; k < fits.Length; k++)
            {
                double sum = 0;
                foreach (var sl in Formations[k])
                {
                    var best = double.NegativeInfinity;
                    foreach (var r in unit)
                        if (r[(int)sl.Role] > best) best = r[(int)sl.Role];
                    sum += best;
                }
                fits[k] = sum / Formations[k].Length;
            }
            return RelativeFit(fits, Index(PowerPlays, formation));
        }

        internal static double PenaltyKillRelativeFit(double pkForward, double pkDefense, string strategy) =>
            RelativeFit(new[] { pkDefense, (pkForward + pkDefense) / 2, pkForward }, Index(PenaltyKills, strategy));

        // ---- Picking systems and filling slots ----

        /// <summary>Average role skill of the best few players at a role.</summary>
        private static double TopAverage(List<Player> players, Role role, int n)
        {
            var xs = Js.Sort(players.Select(p => RoleSkill(p, role)).ToList(), (a, b) => b - a);
            if (xs.Count > n) xs.RemoveRange(n, xs.Count - n);
            if (xs.Count == 0) return 60;
            double sum = 0;
            foreach (var x in xs) sum += x;
            return sum / xs.Count;
        }

        /// <summary>Fill slots one by one, most selective first, each player used once. A slot nobody is left for is null.</summary>
        public static string?[] FillSlots(IReadOnlyList<Slot> slots, List<Player> pool, Func<Slot, Player, double>? prefer = null)
        {
            var filled = new string?[slots.Count];
            var used = new HashSet<string>();
            // How much the best candidate beats the fourth best at each slot.
            var spread = slots.Select(sl =>
            {
                var xs = Js.Sort(pool.Select(p => RoleSkill(p, sl.Role)).ToList(), (m, n) => n - m);
                return xs.Count == 0 ? 0 : xs[0] - xs[Math.Min(xs.Count - 1, 3)];
            }).ToArray();
            foreach (var i in Js.Sort(Enumerable.Range(0, slots.Count).ToList(), (a, b) => spread[b] - spread[a]))
            {
                Player? best = null;
                var bestV = double.NegativeInfinity;
                foreach (var p in pool)
                {
                    if (used.Contains(p.Id)) continue;
                    var v = RoleSkill(p, slots[i].Role) + (prefer?.Invoke(slots[i], p) ?? 0);
                    if (v > bestV)
                    {
                        bestV = v;
                        best = p;
                    }
                }
                if (best == null) continue;
                used.Add(best.Id);
                filled[i] = best.Id;
            }
            return filled;
        }

        /// <summary>How well a roster's best players fit each choice (0 to 100), in the order of the lists above.</summary>
        public sealed class Fits
        {
            public double[] Forecheck = null!, Offense = null!, Pp = null!, Pk = null!;
        }

        public static Fits SystemFits(List<Player> skaters)
        {
            var fwd = skaters.Where(p => p.Pos != "D").ToList();
            var def = skaters.Where(p => p.Pos == "D").ToList();
            double Group(List<Player> pool, int n, params Role[] roles)
            {
                double sum = 0;
                foreach (var r in roles) sum += TopAverage(r == Role.Point || r == Role.PkDefense ? def : pool, r, r == Role.Point ? 6 : n);
                return Js.Round(sum / roles.Length * 10) / 10;
            }
            var byId = skaters.ToDictionary(p => p.Id);
            return new Fits
            {
                Forecheck = new[] { Group(fwd, 9, Role.Forecheck), Group(fwd, 9, Role.Forecheck, Role.Transition), Group(fwd, 9, Role.PkForward) },
                Offense = new[] { Group(fwd, 9, Role.Forecheck, Role.HalfWall), Group(fwd, 9, Role.NetFront), Group(fwd, 9, Role.Point), Group(fwd, 9, Role.Transition) },
                Pp = Formations.Select(slots =>
                {
                    double sum = 0;
                    var n = 0;
                    var who = FillSlots(slots, skaters);
                    for (var i = 0; i < slots.Length; i++)
                    {
                        if (who[i] == null) continue;
                        sum += RoleSkill(byId[who[i]!], slots[i].Role);
                        n++;
                    }
                    return Js.Round(10 * (n > 0 ? sum / n : 60)) / 10;
                }).ToArray(),
                Pk = new[] { Group(fwd, 4, Role.PkDefense), Group(fwd, 4, Role.PkForward, Role.PkDefense), Group(fwd, 4, Role.PkForward) },
            };
        }

        /// <summary>The coach's pick for a roster: in each group, what its players fit best (ties go to the more conservative).</summary>
        public static Tactics Suggest(List<Player> skaters)
        {
            var fits = SystemFits(skaters);
            static string Best(double[] xs, IReadOnlyList<string> names, params string[] order)
            {
                var best = order[0];
                foreach (var x in order)
                    if (xs[Index(names, x)] > xs[Index(names, best)]) best = x;
                return best;
            }
            return new Tactics
            {
                Forecheck = Best(fits.Forecheck, Forechecks, "balanced", "aggressive", "trap"),
                Offense = Best(fits.Offense, Offenses, "cycle", "rush", "crash", "perimeter"),
                Pp = Best(fits.Pp, PowerPlays, "umbrella", "1-3-1", "overload"),
                Pk = Best(fits.Pk, PenaltyKills, "box", "diamond", "aggressive"),
            };
        }
    }
}
