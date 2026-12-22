using System;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>A team's special-teams state for its brain (stage 10).</summary>
    public enum SpecialPlay : byte
    {
        None,
        /// <summary>On the power play with the puck set up in their zone: the formation's spots.</summary>
        PowerPlay,
        /// <summary>Killing a penalty in our zone: the kill's shape.</summary>
        PenaltyKill,
    }

    /// <summary>
    /// Stage 10's playbooks: the team's <see cref="Tactics"/> turned into spots on the ice. Power-play
    /// formations and penalty-kill shapes are fixed spots (the PP and PK slots of the stat sim's
    /// <c>systems.ts</c>: point, half wall, bumper, flank, net front), forechecks are shapes, and
    /// archetypes and traits move a player's spot and weight his choices.
    /// </summary>
    public static class Playbook
    {
        private const double GL = RinkGeometry.GoalLineX;
        private const double BL = RinkGeometry.BlueLineX;
        private const double HW = RinkGeometry.HalfWidth;

        // ------------------------------------------------------------------ special teams

        /// <summary>
        /// The power play's roles in the order of the formation's slots in <c>systems.ts</c>, which is
        /// also the order of a unit in <c>Lines.pp</c> (so slot k is the k-th man's).
        /// </summary>
        public static Role[] PowerPlayRoles(string formation, int skaters)
        {
            if (skaters <= 4) return Take(new[] { Role.PpHalfWall, Role.PpFlank, Role.PpBumper, Role.PpPoint }, skaters); // PP4_SLOTS
            var five = formation switch
            {
                "1-3-1" => new[] { Role.PpPoint, Role.PpHalfWall, Role.PpBumper, Role.PpFlank, Role.PpNetFront },
                "overload" => new[] { Role.PpPoint, Role.PpWeakPoint, Role.PpHalfWall, Role.PpLowPost, Role.PpNetFront },
                _ => new[] { Role.PpPoint, Role.PpFlank, Role.PpHalfWall, Role.PpNetFront, Role.PpBumper }, // umbrella
            };
            if (skaters == 5) return five;
            // Six (an extra attacker on the power play): one more man low.
            var extra = five.Contains(Role.PpLowPost) ? Role.PpBumper : Role.PpLowPost;
            return five.Concat(new[] { extra }).ToArray();
        }

        /// <summary>The kill's roles, forwards first then defence, as a <c>Lines.pk</c> unit is ordered.</summary>
        public static Role[] PenaltyKillRoles(string strategy, int skaters)
        {
            if (skaters <= 3) return Take(new[] { Role.PkTop, Role.PkLowStrong, Role.PkLowWeak }, skaters);
            var four = strategy switch
            {
                "diamond" => new[] { Role.PkTop, Role.PkWideStrong, Role.PkWideWeak, Role.PkBottom },
                "aggressive" => new[] { Role.Pressure, Role.PkHighWeak, Role.PkLowStrong, Role.PkLowWeak },
                _ => new[] { Role.PkHighStrong, Role.PkHighWeak, Role.PkLowStrong, Role.PkLowWeak }, // box
            };
            return skaters == 4 ? four : four.Concat(new[] { Role.Slot }).Take(skaters).ToArray();
        }

        private static Role[] Take(Role[] roles, int n) => roles.Take(Math.Max(1, Math.Min(roles.Length, n))).ToArray();

        public static bool IsPowerPlay(Role r) => r >= Role.PpPoint && r <= Role.PpNetFront;
        public static bool IsPenaltyKill(Role r) => r >= Role.PkHighStrong && r <= Role.PkBottom;

        /// <summary>
        /// A power-play spot. <paramref name="side"/> is the side the unit set up on (+1 or -1 across):
        /// the half wall and the overload are there, the flank across from it. The spots lean a little
        /// toward the puck; the net-front man stays on the goalie.
        /// </summary>
        public static Vec2 PowerPlaySpot(Role r, string formation, int skaters, AttackFrame f, Vec2 puck, int side)
        {
            double s = side >= 0 ? 1 : -1;
            var four = skaters <= 4;
            double u, v;
            switch (r)
            {
                case Role.PpPoint:
                    u = BL + 2.5; v = formation == "overload" && !four ? s * 5 : four ? s * 2 : 0;
                    break;
                case Role.PpWeakPoint:
                    u = BL + 2.5; v = -s * 4;
                    break;
                case Role.PpHalfWall:
                    if (formation == "umbrella" && !four) { u = GL - 11; v = s * 9.5; }
                    else { u = GL - 9; v = s * 10.5; }
                    break;
                case Role.PpFlank:
                    if (formation == "umbrella" && !four) { u = GL - 11; v = -s * 9.5; }
                    else { u = GL - 8.5; v = -s * 9; } // the one-timer spot, the far circle
                    break;
                case Role.PpBumper:
                    if (formation == "umbrella" && !four) { u = GL - 4.5; v = s * 4; } // low on the strong side
                    else { u = GL - 8; v = 0; } // the middle
                    break;
                case Role.PpLowPost:
                    u = GL - 1.5; v = s * 4;
                    break;
                case Role.PpNetFront:
                    return RinkGeometry.ClampInside(f.At(GL - 1.8, -s * 0.5), 1.0);
                default:
                    return puck;
            }
            var spot = f.At(u, v);
            spot += (puck - spot) * 0.1;
            return RinkGeometry.ClampInside(spot, 1.0);
        }

        /// <summary>
        /// A penalty-kill spot in our own zone. The shape slides toward the puck, the man nearest it
        /// most: a box gives up the outside and keeps the middle.
        /// </summary>
        public static Vec2 PenaltyKillSpot(Role r, string strategy, AttackFrame f, Vec2 puck, int strongSide)
        {
            double s = strongSide >= 0 ? 1 : -1;
            var pv = puck.Y;
            double u, v, slide;
            switch (r)
            {
                case Role.PkHighStrong: u = -(GL - 10); v = s * 4.5; slide = 0.4; break;
                case Role.PkHighWeak: u = -(GL - (strategy == "aggressive" ? 9 : 10)); v = -s * (strategy == "aggressive" ? 3 : 4.5); slide = 0.25; break;
                case Role.PkLowStrong: u = -(GL - 4); v = s * 3.2; slide = 0.3; break;
                case Role.PkLowWeak: u = -(GL - 3); v = -s * 1.8; slide = 0.15; break; // the net-front man is his
                case Role.PkTop: u = -(GL - (strategy == "diamond" ? 12 : 8.5)); v = pv * 0.3; slide = 0.25; break;
                case Role.PkWideStrong: u = -(GL - 7); v = s * 7; slide = 0.35; break;
                case Role.PkWideWeak: u = -(GL - 7); v = -s * 5; slide = 0.2; break;
                case Role.PkBottom: u = -(GL - 3); v = 0; slide = 0.2; break;
                default: return puck;
            }
            var spot = f.At(u, v);
            spot += (puck - spot) * slide;
            return RinkGeometry.ClampInside(spot, 1.0);
        }

        /// <summary>How close to the puck a role's spot may be: a killer may close in, everyone else gives the puck player room.</summary>
        public static double Berth(Role r) => IsPenaltyKill(r) ? 2.8 : TeamBrain.PuckBerth;

        // ------------------------------------------------------------------ forechecks

        /// <summary>
        /// The forecheck's shape, for the roles without the puck while they have it in their zone.
        /// Aggressive (2-1-2): two in deep, one high, a D pinching. Balanced (1-2-2): one in, two at the
        /// top of the circles, the D at the line. Trap (1-3-1): one steers him wide, three across the
        /// middle of the ice, one back. Null for a role the shape doesn't move.
        /// </summary>
        public static Vec2? ForecheckSpot(Role r, string forecheck, AttackFrame f, Vec2 puck, int strongSide)
        {
            double s = strongSide >= 0 ? 1 : -1;
            var pu = f.U(puck);
            double u, v;
            switch (forecheck)
            {
                case "aggressive":
                    switch (r)
                    {
                        case Role.Contain: u = Math.Min(GL + 1, pu + 1); v = s * (HW - 2.5); break; // the second man in, on the wall
                        case Role.High: u = GL - 11; v = -s * 2; break;
                        case Role.StrongD: u = BL + 2.5; v = s * 8.5; break; // pinch
                        case Role.WeakD: u = BL + 1; v = -s * 3; break;
                        default: return null;
                    }
                    break;
                case "trap":
                    switch (r)
                    {
                        case Role.Contain: u = 3; v = s * 8; break;
                        case Role.High: u = 3; v = -s * 7; break;
                        case Role.StrongD: u = 0; v = s * 1; break;
                        case Role.WeakD: u = -5; v = -s * 1; break;
                        default: return null;
                    }
                    break;
                default: // balanced
                    switch (r)
                    {
                        case Role.Contain: u = BL + 4; v = s * 7; break;
                        case Role.High: u = BL + 4; v = -s * 6; break;
                        case Role.StrongD: u = BL + 1.2; v = s * 7.5; break; // on the line, to keep it in
                        case Role.WeakD: u = BL + 0.8; v = -s * 4; break;
                        default: return null;
                    }
                    break;
            }
            return RinkGeometry.ClampInside(f.At(u, v), 1.0);
        }

        /// <summary>In a trap the first forechecker stays high enough to turn the carrier, not chase him behind the net.</summary>
        public const double TrapDepth = BL + 10;

        // ------------------------------------------------------------------ archetypes and traits

        public static bool Has(PlayerSetup p, string trait) => p.Traits != null && p.Traits.ContainsKey(trait);
        public static bool IsSniper(PlayerSetup p) => p.Archetype == "Sniper" || Has(p, "sniper");
        public static bool IsNetFront(PlayerSetup p) => p.Archetype == "Power Forward" || Has(p, "netFront");
        public static bool IsOffensiveD(PlayerSetup p) => p.Archetype == "Offensive D";
        public static bool IsShutdown(PlayerSetup p) => p.Archetype == "Shutdown D" || Has(p, "shutdown");
        public static bool IsSpeedster(PlayerSetup p) => p.Archetype == "Speedster" || Has(p, "speedster");
        public static bool IsHitter(PlayerSetup p) => p.Archetype == "Enforcer" || p.Archetype == "Grinder" || p.Archetype == "Power Forward" || Has(p, "enforcer");
        public static bool IsBlocker(PlayerSetup p) => p.Archetype == "Shutdown D" || Has(p, "shotBlocker") || Has(p, "pkSpecialist");

        /// <summary>The scoring spots a sniper drifts to: the tops of the circles and the high slot.</summary>
        private static readonly (double U, double V)[] ShootingSpots = { (GL - 8, 5.5), (GL - 8, -5.5), (GL - 9, 0) };

        /// <summary>
        /// A role's spot moved for the man playing it: a sniper drifts to a shooting spot, a net-front
        /// man to the crease, an offensive D up from the point, a shutdown D back to the line and never
        /// in on a pinch, a speedster further up the ice for a stretch pass.
        /// </summary>
        public static Vec2 ForPlayer(Vec2 spot, Role r, Situation s, AttackFrame f, PlayerSetup who, int strongSide)
        {
            var u = f.U(spot);
            if (s == Situation.OffensiveZone)
            {
                if ((r == Role.Support || r == Role.Far || r == Role.Wide) && IsSniper(who))
                {
                    var best = ShootingSpots.Select(x => f.At(x.U, x.V)).OrderBy(x => Vec2.Distance(x, spot)).First();
                    spot += (best - spot) * 0.4;
                }
                if (r == Role.Far && IsNetFront(who)) spot += (f.At(GL - 2.2, -strongSide * 1.0) - spot) * 0.5;
                if (r == Role.Point || r == Role.Cover)
                {
                    if (IsOffensiveD(who)) spot = f.At(u + 1.8, spot.Y * 0.8);
                    else if (IsShutdown(who)) spot = f.At(Math.Max(BL + 0.6, u - 1.0), spot.Y);
                }
            }
            else if (s == Situation.Forecheck && r == Role.StrongD && IsShutdown(who) && u > BL + 0.6) spot = f.At(BL + 0.6, spot.Y);
            else if ((s == Situation.Breakout || s == Situation.Regroup) && r == Role.Far && IsSpeedster(who)) spot = f.At(Math.Min(GL - 8, u + 4), spot.Y);
            return RinkGeometry.ClampInside(spot, 1.0);
        }

        /// <summary>Seconds off the cost of a role the man is built for: the brain hands it to him first.</summary>
        public static double Fit(Role r, Situation s, PlayerSetup who)
        {
            var bonus = 0.0;
            if ((r == Role.PpNetFront || r == Role.PpLowPost || (r == Role.Far && s == Situation.OffensiveZone)) && IsNetFront(who)) bonus += 0.4;
            if ((r == Role.PpPoint || r == Role.PpHalfWall) && Has(who, "ppSpecialist")) bonus += 0.4;
            if ((r == Role.PpFlank || r == Role.PpBumper) && IsSniper(who)) bonus += 0.3;
            if (IsPenaltyKill(r) && Has(who, "pkSpecialist")) bonus += 0.3;
            return bonus;
        }
    }
}
