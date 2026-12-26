using System;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>What kind of play a team is in, picked by its team brain.</summary>
    public enum Situation : byte
    {
        None,
        /// <summary>We have the puck (or will) in our own zone.</summary>
        Breakout,
        /// <summary>We have it in the neutral zone.</summary>
        Regroup,
        /// <summary>We have it in their zone: cycle, shoot, crash.</summary>
        OffensiveZone,
        /// <summary>They have it in their own zone: we forecheck.</summary>
        Forecheck,
        /// <summary>They have it in the neutral zone.</summary>
        NeutralDefence,
        /// <summary>They have it in our zone.</summary>
        DefensiveZone,
    }

    /// <summary>A skater's job inside a situation. Each role is filled exactly once.</summary>
    public enum Role : byte
    {
        None,
        // With the puck
        Carrier,
        /// <summary>A loose puck this team expects to win: the one skater sent for it.</summary>
        Retrieve,
        Support,
        Far,
        Point,
        Cover,
        Wide,
        // Without it
        Pressure,
        StrongD,
        WeakD,
        High,
        Contain,
        Slot,
        // Power play, set up in their zone (stage 10): the formation's spots
        PpPoint,
        PpWeakPoint,
        PpHalfWall,
        PpFlank,
        PpBumper,
        PpLowPost,
        PpNetFront,
        // Penalty kill in our zone: the box, the diamond, the triangle
        PkHighStrong,
        PkHighWeak,
        PkLowStrong,
        PkLowWeak,
        PkTop,
        PkWideStrong,
        PkWideWeak,
        PkBottom,
    }

    public static class Roles
    {
        public static bool Attacking(Situation s) => s == Situation.Breakout || s == Situation.Regroup || s == Situation.OffensiveZone;

        /// <summary>The roles for a situation with this many skaters, most important first (3 to 6).</summary>
        /// <param name="threeOnThree">Overtime's open ice: nobody hangs back at the point, all three attack.</param>
        /// <param name="defenceHasIt">
        /// A defenceman has it, or is getting it, in our own end or up at the point of theirs: a winger goes to the wall for him, and
        /// nobody else hangs back. (One who has gone up with the rush or down low with it isn't counted: a forward stays back for him.)
        /// </param>
        public static Role[] For(Situation s, int skaters, bool loose, bool threeOnThree = false, bool defenceHasIt = false)
        {
            Role[] all = Attacking(s)
                ? new[] { loose ? Role.Retrieve : Role.Carrier, Role.Support, Role.Point, Role.Far, Role.Cover, Role.Wide }
                : new[] { Role.Pressure, Role.StrongD, Role.WeakD, Role.High, Role.Contain, Role.Slot };
            if (defenceHasIt && s == Situation.Breakout) (all[4], all[5]) = (all[5], all[4]);
            if (defenceHasIt && s == Situation.Regroup) (all[2], all[4], all[5]) = (Role.Cover, Role.Wide, Role.Point);
            if (defenceHasIt && s == Situation.OffensiveZone) (all[2], all[4], all[5]) = (Role.Cover, Role.Wide, Role.Point);
            if (threeOnThree && Attacking(s)) all = new[] { all[0], Role.Support, Role.Far };
            var n = Math.Max(1, Math.Min(all.Length, skaters));
            var r = new Role[n];
            Array.Copy(all, r, n);
            return r;
        }

        /// <summary>A puck short of this in their zone, in metres up the ice, is up at the point.</summary>
        public const double High = 15;

        /// <summary>Roles a defenceman plays naturally; forwards play the rest.</summary>
        public static bool ForDefence(Role r) => r == Role.Point || r == Role.Cover || r == Role.StrongD || r == Role.WeakD
            || r == Role.PpPoint || r == Role.PpWeakPoint || r == Role.PkLowStrong || r == Role.PkLowWeak || r == Role.PkBottom;

        /// <summary>The roles that go to the puck itself. Only one per team at a time.</summary>
        public static bool Chases(Role r) => r == Role.Carrier || r == Role.Retrieve || r == Role.Pressure;
    }

    /// <summary>
    /// Coordinates seen from the attacking team: u runs toward the net it attacks, v across. Anchor
    /// spots are written in these so one table serves both teams and both ends.
    /// </summary>
    public readonly struct AttackFrame
    {
        public readonly int Sign;
        public AttackFrame(int sign) => Sign = sign;
        public double U(Vec2 p) => p.X * Sign;
        public Vec2 At(double u, double v) => new Vec2(u * Sign, v);
        public Vec2 OwnNet => At(-RinkGeometry.GoalLineX, 0);
        public Vec2 TheirNet => At(RinkGeometry.GoalLineX, 0);
    }

    /// <summary>The spot each role holds, relative to the puck and the zone.</summary>
    public static class Anchors
    {
        private const double GL = RinkGeometry.GoalLineX;   // 27.1
        private const double BL = RinkGeometry.BlueLineX;   // 7.6
        private const double HW = RinkGeometry.HalfWidth;   // 13.0

        /// <summary>
        /// The spot for <paramref name="role"/>. <paramref name="puck"/> is the puck (or, for a team
        /// that expects to win a loose puck, where it'll be won). Tactics shape a few of them.
        /// </summary>
        public static Vec2 Spot(Role role, Situation s, AttackFrame f, Vec2 puck, Tactics t, int strongSide)
        {
            var pu = f.U(puck);
            var pv = puck.Y;
            double side = strongSide >= 0 ? 1 : -1;
            var crash = t.Offense == "crash";
            var perimeter = t.Offense == "perimeter";
            var rush = t.Offense == "rush";
            var trap = t.Forecheck == "trap"; // clogs the middle of the neutral zone
            var aggression = t.Forecheck == "aggressive" ? 1.0 : t.Forecheck == "trap" ? 0.3 : 0.65;
            if (SystemsBook.Spot(role, s, t, f, puck, strongSide) is Vec2 page) return page;
            double u, v;
            switch (role)
            {
                // ---- With the puck ----
                case Role.Carrier:
                case Role.Retrieve:
                    if (s == Situation.Breakout) { u = pu + 10; v = side * 7; }
                    else if (s == Situation.Regroup) { u = pu + 10; v = pv * (rush ? 0.4 : 0.7); }
                    else if (pu > GL - (crash ? 3 : 4)) { u = GL - 10; v = side * 9; } // low: cycle up the wall
                    else if (pu > GL - 10 && Math.Abs(pv) < 5) { u = GL - 3.5; v = pv * 0.8; } // in the slot: he keeps going at the net, he doesn't park
                    else { u = crash ? GL - 6.9 : perimeter ? GL - 7.2 : GL - 7; v = pv * (perimeter ? 0.45 : 0.4); } // crash: the carrier attacks the slot, the far man takes the net
                    break;
                case Role.Support:
                    if (s == Situation.Breakout) { u = pu + 7; v = side * 1; }
                    else if (s == Situation.Regroup) { u = pu + 6; v = side * 7; } // the strong-side lane
                    else { u = GL - 13; v = -side * 3; } // high slot
                    break;
                case Role.Far:
                    if (s == Situation.Breakout) { u = Math.Max(pu + 12, 0); v = -side * 8; }
                    else if (s == Situation.Regroup) { u = pu + 9; v = -side * 8; }
                    else if (pu < GL - 10) { u = GL - 2.0; v = pv * 0.07 - side * 0.25; } // the puck's up high: in the goalie's eyes, stick down for the tip
                    else { u = crash ? GL - 4.4 : GL - 5; v = -side * (crash ? 4.4 : 5); } // far post or weak circle
                    break;
                case Role.Wide:
                    if (s == Situation.OffensiveZone) { u = GL - 3; v = side * 5; }
                    else { u = pu + 6; v = side * 10; }
                    break;
                case Role.Point:
                    if (s == Situation.Breakout) { u = Math.Max(-GL + 1, pu - 5); v = pv - side * 7; }
                    else if (s == Situation.Regroup) { u = pu - 6; v = side * 4; }
                    else { u = BL + 2.2; v = side * 8; }
                    break;
                case Role.Cover:
                    if (s == Situation.Breakout) { u = -GL + 5; v = -side * 2; }
                    else if (s == Situation.Regroup) { u = pu - 10; v = -side * 4; }
                    else { u = BL + 2.2; v = -side * 6; }
                    break;

                // ---- Without it ----
                case Role.Pressure:
                    return puck; // steering adds the lead and the goal side
                case Role.StrongD:
                    if (s == Situation.DefensiveZone)
                    {
                        // Goal-side of the puck, halfway to it, never deeper than the crease.
                        var net = f.OwnNet + new Vec2(f.Sign * 1.5, 0);
                        var p = net + (puck - net) * 0.45;
                        return RinkGeometry.ClampInside(p, 1.0);
                    }
                    if (s == Situation.NeutralDefence) { u = Math.Max(-GL + 6, pu - (trap ? 7 : 6)); v = pv * 0.65; }
                    else { u = aggression >= 0.65 ? BL + 1 : BL - 3; v = side * (aggression >= 0.65 ? 8 : 5); }
                    break;
                case Role.WeakD:
                    if (s == Situation.DefensiveZone)
                    {
                        // The net front; with the puck in close, the back door on the far side.
                        var close = Math.Max(0, Math.Min(1, (12 - Vec2.Distance(puck, f.OwnNet)) / 6));
                        u = -GL + 3 + 0.5 * close; v = -side * (1 + 3 * close);
                    }
                    else if (s == Situation.NeutralDefence) { u = Math.Max(-GL + 5, pu - 9.5); v = -side * 3.5; }
                    else { u = aggression >= 0.65 ? BL - 3 : 0; v = -side * 4; }
                    break;
                case Role.High:
                    if (s == Situation.DefensiveZone) { u = -GL + 10.5; v = -side * 2; } // the high slot, and out to the weak point if it goes there
                    else if (s == Situation.NeutralDefence) { u = pu - (trap ? 7 : 6.5); v = -side * (trap ? 3 : 5); }
                    else { u = Math.Max(BL - 2, pu - 12 + 4 * aggression); v = -side * 2; }
                    break;
                case Role.Contain:
                    if (s == Situation.DefensiveZone) 
                    {
                        // Between the strong point and the middle; with the puck up there, in the shooting lane behind the man who goes out to it.
                        u = -GL + 14; v = side * 5.5;
                        if (pu > -GL + 12) { u = Math.Max(-GL + 9.5, pu - 6); v = pv * 0.6; }
                    }
                    else if (s == Situation.NeutralDefence) { u = pu - (trap ? 4 : 5); v = side * (trap ? 5 : 7); }
                    else { u = pu - 8 + 3 * aggression; v = side * 9; } // up the strong-side wall
                    break;
                case Role.Slot:
                    u = -GL + 7; v = 0;
                    break;
                default:
                    return puck;
            }
            u = Math.Max(-GL + 0.5, Math.Min(GL + 2, u));
            v = Math.Max(-HW + 1, Math.Min(HW - 1, v));
            return RinkGeometry.ClampInside(f.At(u, v), 1.0);
        }

        /// <summary>
        /// The offside line as a hard limit: until the puck is in the zone, nobody but the puck
        /// player goes past the attacking blue line.
        /// </summary>
        public static Vec2 Onside(Vec2 spot, AttackFrame f, Vec2 puck)
        {
            if (f.U(puck) > BL + RinkGeometry.LineWidth / 2) return spot;
            var limit = BL - 1.0;
            return f.U(spot) > limit ? new Vec2(limit * f.Sign, spot.Y) : spot;
        }
    }
}
