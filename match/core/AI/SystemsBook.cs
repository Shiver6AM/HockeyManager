using System;
using System.Collections.Generic;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// The team's systems, player by player: where everybody goes for each place the puck can be, and what his job is there. The AI
    /// skates to these spots and the lineup's Systems page draws them, so what's shown is what's played. Where the assignments come from
    /// is in docs/team-systems.md.
    /// <para>A page is written for the puck on one side, the strong side (+v), and is turned over for the other. Between the places
    /// it's written for, everybody is in between.</para>
    /// </summary>
    public static class SystemsBook
    {
        private const double GL = RinkGeometry.GoalLineX, BL = RinkGeometry.BlueLineX;

        /// <summary>One place the puck can be, and where five men are then. In metres: u toward the net the team attacks, v to the strong side.</summary>
        private sealed class Page
        {
            public readonly string Puck;
            public readonly double U, V;
            public readonly (Role Role, double U, double V)[] Men;

            public Page(string puck, double u, double v, params (Role, double, double)[] men) => (Puck, U, V, Men) = (puck, u, v, men);
        }

        private const Role F2 = Role.Contain, F3 = Role.High, Sd = Role.StrongD, Wd = Role.WeakD;
        private const Role Net = Role.Far, Hi = Role.Support, Sp = Role.Point, Wp = Role.Cover, Wall = Role.Wide;

        // ---- They have it in their end: the forecheck. The first man in (F1) is on the puck. ----

        private static readonly Page[] Hunt =
        {
            new Page("Behind the net", 28.5, 1, (F2, 24.8, -6.5), (F3, 18, 0), (Sd, 10, 8.5), (Wd, 10, -8.5)),
            new Page("In the corner", 25.5, 9.5, (F2, 27, 3.5), (F3, 18, 1), (Sd, 11.5, 10.8), (Wd, 9, -2)),
            // Up the wall: the defenseman comes down on it, F3 takes his point and F2 takes F3's slot.
            new Page("Up the wall", 18.5, 12, (F2, 18, 2), (F3, 9, 7.5), (Sd, 15.2, 11.6), (Wd, 8.6, -2)),
            new Page("On its way out", 10, 11, (F2, 13, 5), (F3, 7, 3), (Sd, 5, 9), (Wd, 3, -2.5)),
            new Page("Out in front", 19, 0, (F2, 21, 4.5), (F3, 14.5, 0), (Sd, 8.8, 5.5), (Wd, 8.4, -5.5)),
        };

        private static readonly Page[] Steady =
        {
            new Page("Behind the net", 28.5, 1, (F2, 18, 6.7), (F3, 18, -6.7), (Sd, 8.8, 6), (Wd, 8.8, -6)),
            new Page("In the corner", 25.5, 9.5, (F2, 18, 9.5), (F3, 16.5, -0.5), (Sd, 9, 8.5), (Wd, 8.8, -3.5)),
            new Page("Up the wall", 18.5, 12, (F2, 14.8, 10.8), (F3, 14.5, 2), (Sd, 9, 9.5), (Wd, 8.4, -2.5)),
            new Page("On its way out", 10, 11, (F2, 8.5, 7.5), (F3, 7.5, 0), (Sd, 4, 8.5), (Wd, 2, -3)),
            new Page("Out in front", 19, 0, (F2, 15.5, 5.5), (F3, 15.5, -5.5), (Sd, 8, 5), (Wd, 8, -5)),
        };

        private static readonly Page[] Trap =
        {
            new Page("Behind the net", 28.5, 1, (F2, 4, 8.3), (F3, 4, -8.3), (Sd, 2.5, 0), (Wd, -6, 0)),
            new Page("In the corner", 25.5, 9.5, (F2, 4, 9), (F3, 3, -8), (Sd, 2.5, 0.8), (Wd, -6, -0.5)),
            new Page("Up the wall", 18.5, 12, (F2, 5, 10), (F3, 2, -5.5), (Sd, 2.5, 3), (Wd, -6, 0.5)),
            new Page("On its way out", 10, 11, (F2, 3, 10), (F3, 1, -3.5), (Sd, 1, 4), (Wd, -7.5, 1)),
            new Page("Out in front", 19, 0, (F2, 3, 7.5), (F3, 3, -7.5), (Sd, 1.5, 0), (Wd, -7, 0)),
        };

        // ---- They bring it through the middle of the ice. ----

        private static readonly Page[] HuntMiddle =
        {
            new Page("At their blue line", 7, 9, (F2, 3.5, 3.5), (F3, 0, -1), (Sd, -1.5, 8), (Wd, -3.5, -3)),
            new Page("At the red line", 0, 10, (F2, -2.5, 4.5), (F3, -5, -1.5), (Sd, -5.5, 8), (Wd, -8.5, -2)),
            new Page("At our blue line", -6.5, 10, (F2, -9.5, 5), (F3, -10.5, -3), (Sd, -11.5, 8), (Wd, -14, -1.5)),
            new Page("Up the middle", 3, 0, (F2, -0.5, 5), (F3, -1, -5), (Sd, -4, 3), (Wd, -5, -3)),
        };

        private static readonly Page[] SteadyMiddle =
        {
            new Page("At their blue line", 7, 9, (F2, 2.5, 9), (F3, 1.5, -3.5), (Sd, -2, 6), (Wd, -4.5, -1.5)),
            new Page("At the red line", 0, 10, (F2, -4, 9), (F3, -5.5, -4), (Sd, -8, 6), (Wd, -10.5, -1.5)),
            new Page("At our blue line", -6.5, 10, (F2, -10.5, 9), (F3, -11.5, -3.5), (Sd, -13.5, 6), (Wd, -16, -1)),
            new Page("Up the middle", 3, 0, (F2, -2, 5.5), (F3, -2.5, -5.5), (Sd, -4, 3), (Wd, -6, -3)),
        };

        private static readonly Page[] TrapMiddle =
        {
            new Page("At their blue line", 7, 9, (F2, 2, 9), (F3, 0, -4), (Sd, 0, 3), (Wd, -5, 0)),
            new Page("At the red line", 0, 10, (F2, -4, 8.5), (F3, -6.5, -3), (Sd, -7, 4.5), (Wd, -10.5, -0.5)),
            new Page("At our blue line", -6.5, 10, (F2, -10.5, 8), (F3, -12.5, -2.5), (Sd, -13, 5.5), (Wd, -16.5, -0.5)),
            new Page("Up the middle", 3, 0, (F2, -1, 6), (F3, -1, -6), (Sd, -3.5, 0.5), (Wd, -7.5, -0.5)),
        };

        // ---- We have it in their end. F1 has the puck; F2 is low, F3 high. When it's a defenseman's up at the line, F1 is on the wall below him. ----

        private static readonly Page[] Cycle =
        {
            // F2 is ready for the puck sent back down the wall behind F1.
            new Page("In the corner", 25.5, 9.5, (Net, 24, 3.2), (Hi, 17, 3.5), (Sp, 9.8, 8.5), (Wp, 9.8, -4.5), (Wall, 22, 5)),
            // He has brought it up the wall: F2 takes the corner he left, F3 goes to the net, and F1 will be the high man.
            new Page("Up the wall", 18.5, 11.5, (Net, 25, 8), (Hi, 21, -2), (Sp, 9.8, 6.5), (Wp, 10.2, -5), (Wall, 24, 5.5)),
            new Page("At the point", 9.8, 8, (Net, 25, 0.3), (Hi, 18, -4), (Sp, 9.8, 7), (Wp, 9.8, -6), (Wall, 20, 11)),
            new Page("In the slot", 20, 1, (Net, 25, 0.6), (Hi, 17.5, -5), (Sp, 9.8, 6.5), (Wp, 9.8, -6), (Wall, 21, 8.5)),
            new Page("Behind the net", 28.5, 1.5, (Net, 23.5, 4), (Hi, 18.5, -2.5), (Sp, 10, 7), (Wp, 11, -5.5), (Wall, 22.5, 7)),
        };

        private static readonly Page[] Crash =
        {
            new Page("In the corner", 25.5, 9.5, (Net, 24.8, 0.8), (Hi, 21, -1.5), (Sp, 10.8, 8), (Wp, 9.8, -4), (Wall, 22, 5)),
            new Page("Up the wall", 18.5, 11.5, (Net, 24.9, 0.6), (Hi, 21.8, -2.8), (Sp, 9.8, 6.5), (Wp, 9.8, -5), (Wall, 23, 5)),
            new Page("At the point", 9.8, 8, (Net, 25.1, 0.4), (Hi, 21.3, -2), (Sp, 9.8, 7), (Wp, 9.8, -5.5), (Wall, 21, 8)),
            new Page("In the slot", 20, 1, (Net, 24.8, -0.8), (Hi, 21.5, 4), (Sp, 9.8, 6.5), (Wp, 9.8, -5.5), (Wall, 22, 8)),
            new Page("Behind the net", 28.5, 1.5, (Net, 24, 1.8), (Hi, 20.8, -2.5), (Sp, 10.5, 6.5), (Wp, 9.8, -5), (Wall, 22.5, 6.5)),
        };

        private static readonly Page[] Perimeter =
        {
            new Page("In the corner", 25.5, 9.5, (Net, 24.8, 1), (Hi, 17.5, 6.5), (Sp, 9.8, 7.5), (Wp, 10, -4.5), (Wall, 20, 5)),
            new Page("Up the wall", 18.5, 11.5, (Net, 24.9, 0.5), (Hi, 18.5, -4.5), (Sp, 9.8, 6), (Wp, 10, -5), (Wall, 21, 5)),
            new Page("At the point", 9.8, 8, (Net, 25.1, 0.3), (Hi, 17.5, -5.5), (Sp, 9.8, 7), (Wp, 10, -5), (Wall, 18.5, 11)),
            new Page("In the slot", 20, 1, (Net, 25, 0.5), (Hi, 17.5, -6), (Sp, 9.8, 6.5), (Wp, 9.8, -6), (Wall, 19, 9.5)),
            new Page("Behind the net", 28.5, 1.5, (Net, 24.5, 1), (Hi, 18.5, 4), (Sp, 10, 7), (Wp, 10, -7), (Wall, 21, 8)),
        };

        private static readonly Page[] Rush =
        {
            // The middle man drives the far post and takes a defender with him; F3 trails into the room he leaves, and the weak D joins.
            new Page("In the corner", 25.5, 9.5, (Net, 24.2, -1.2), (Hi, 18, 0.5), (Sp, 9.8, 7), (Wp, 13, -6.5), (Wall, 22, 4.5)),
            new Page("Up the wall", 18.5, 11.5, (Net, 24.5, -0.9), (Hi, 17.5, -0.5), (Sp, 9.5, 6), (Wp, 13.5, -7), (Wall, 22.5, 5)),
            new Page("At the point", 9.8, 8, (Net, 25, 0.3), (Hi, 18, -5), (Sp, 9.8, 7), (Wp, 11, -6), (Wall, 19.5, 10.5)),
            new Page("In the slot", 20, 1, (Net, 24.6, -1.2), (Hi, 18, -5.5), (Sp, 9.8, 6), (Wp, 11, -6), (Wall, 20.5, 9)),
            new Page("Behind the net", 28.5, 1.5, (Net, 23.8, -1.8), (Hi, 19, 3), (Sp, 9.8, 6), (Wp, 12.5, -6), (Wall, 22, 7)),
        };

        // ---- We have it in our own end. ----

        private static readonly Page[] Out =
        {
            new Page("Behind our net", -28.5, 0.5, (Hi, -20, 2), (Wall, -18, 11.3), (Net, -16, -11), (Sp, -24.5, -6), (Wp, -21, -2)),
            new Page("In our corner", -25.5, 9.5, (Hi, -19, 4), (Wall, -17, 11.3), (Net, -10, -5), (Sp, -26, -4.5), (Wp, -22, -2)),
            new Page("On our half wall", -18.5, 11.5, (Hi, -13.5, 4), (Wall, -9, 10.5), (Net, -5, -5), (Sp, -23, 2), (Wp, -20, -3)),
            new Page("In front of us", -20, 0, (Hi, -13, 3), (Wall, -12, 10.5), (Net, -9, -8.5), (Sp, -23.5, -5), (Wp, -20, -4)),
        };

        // ---- We bring it up the ice. F1 wide with it, F2 drives the middle, F3 trails; D1 follows well behind the puck, and D2 is the last man back. ----

        private static readonly Page[] Up =
        {
            new Page("At our blue line", -6.5, 9, (Net, 1, -8), (Hi, -3, 1.5), (Sp, -15, 4), (Wp, -18.5, -3), (Wall, 1.5, 11)),
            new Page("At the red line", 0, 10, (Net, 4.5, -5), (Hi, -1, 0.5), (Sp, -9.5, 4), (Wp, -14, -2.5), (Wall, 5, 6)),
            new Page("At their blue line", 6.5, 10, (Net, 6, 0.5), (Hi, 0.5, -6.5), (Sp, -3.5, 4.5), (Wp, -9.5, -2), (Wall, 5.5, -8)),
            new Page("Up the middle", 0, 0, (Net, 4, -8.5), (Hi, 3, 8.5), (Sp, -10, 3), (Wp, -14, -3), (Wall, 5, 10)),
        };

        private static readonly Page[] UpFast =
        {
            new Page("At our blue line", -6.5, 9, (Net, 4.5, -6), (Hi, -1.5, 1.5), (Sp, -14.5, 4), (Wp, -18.5, -2), (Wall, 4, 11)),
            new Page("At the red line", 0, 10, (Net, 6, -2), (Hi, 0.5, -5), (Sp, -9, 3), (Wp, -14, -1.5), (Wall, 6, 6)),
            new Page("At their blue line", 6.5, 10, (Net, 6.2, 0), (Hi, 2.5, -6.5), (Sp, -2, 2.5), (Wp, -9.5, -1), (Wall, 6, -8)),
            new Page("Up the middle", 0, 0, (Net, 6, -8.5), (Hi, 5, 8.5), (Sp, -9, 3), (Wp, -14, -2), (Wall, 6, 10)),
        };

        private static Page[]? Pages(Situation s, Tactics t) => s switch
        {
            Situation.Forecheck => t.Forecheck switch { "aggressive" => Hunt, "trap" => Trap, _ => Steady },
            Situation.NeutralDefence => t.Forecheck switch { "aggressive" => HuntMiddle, "trap" => TrapMiddle, _ => SteadyMiddle },
            Situation.OffensiveZone => t.Offense switch { "crash" => Crash, "perimeter" => Perimeter, "rush" => Rush, _ => Cycle },
            Situation.Breakout => Out,
            Situation.Regroup => t.Offense == "rush" ? UpFast : Up,
            _ => null,
        };

        /// <summary>
        /// Where this role goes with the puck here, or null if there's no page for it (the puck carrier, and what's worked out from the man he's on).
        /// </summary>
        public static Vec2? Spot(Role role, Situation s, Tactics t, AttackFrame f, Vec2 puck, int strongSide)
        {
            if (Pages(s, t) is not { } pages) return null;
            double side = strongSide >= 0 ? 1 : -1;
            var (pu, pv) = (f.U(puck), puck.Y * side);
            // How far he goes with the puck between one page and the next: all the way up the ice through the middle, a little in a zone (the defence at the line stays on it).
            var follow = s == Situation.NeutralDefence || s == Situation.Regroup ? 1.0 : s != Situation.Breakout && Roles.ForDefence(role) ? 0 : 0.25;
            double total = 0, u = 0, v = 0;
            foreach (var page in pages)
            {
                var at = -1;
                for (var i = 0; i < page.Men.Length; i++) if (page.Men[i].Role == role) at = i;
                if (at < 0) return null;
                var (du, dv) = (pu - page.U, pv - page.V);
                var d2 = du * du + dv * dv + 1;
                var w = 1 / (d2 * d2);
                total += w;
                u += w * (page.Men[at].U + follow * du);
                v += w * (page.Men[at].V + 0.15 * dv);
            }
            (u, v) = (u / total, v / total);
            if (s == Situation.Breakout && role == Role.Far && t.Offense == "rush") u += 5; // he's looking for the long pass
            u = Math.Max(-GL + 1, Math.Min(GL + 1.5, u));
            return RinkGeometry.ClampInside(f.At(u, v * side), 1.0);
        }

        // ------------------------------------------------------------------ for the lineup's page

        /// <summary>One man on the board.</summary>
        public sealed class Man
        {
            /// <summary>"F1", "D2"; on special teams what the spot is called: "Bumper".</summary>
            public string Tag = "";
            public Role Role;
            /// <summary>Metres from center ice: x toward the net the team attacks, y to the left of that.</summary>
            public Vec2 At;
            /// <summary>What he does there, in a sentence.</summary>
            public string Job = "";
            /// <summary>He's on the puck, with it or after it.</summary>
            public bool OnPuck;
            public bool Defence;
        }

        /// <summary>The whole five for one place of the puck.</summary>
        public sealed class Board
        {
            public string Puck = "";
            /// <summary>We have it.</summary>
            public bool Ours;
            /// <summary>It stands by itself: the puck doesn't come here from the board before.</summary>
            public bool Apart;
            public Vec2 PuckAt;
            public List<Man> Men = new List<Man>();
        }

        /// <summary>A part of the game the system says something about: "In their end", and its boards in the order the puck usually goes through them.</summary>
        public sealed class Phase
        {
            public string Name = "";
            /// <summary>Which part of the ice to show: from and to, in metres toward the net attacked.</summary>
            public double From, To;
            public List<Board> Boards = new List<Board>();
        }

        /// <summary>What a system asks of everybody.</summary>
        /// <param name="group">forecheck, offense, pp or pk, with one of its options as in <see cref="Tactics"/>.</param>
        /// <param name="forecheck">How the team forechecks, for what an offense does when it loses the puck.</param>
        public static List<Phase> Show(string group, string option, string forecheck = "balanced")
        {
            var t = new Tactics();
            var frame = new AttackFrame(1);
            var phases = new List<Phase>();
            Phase Of(string name, Situation s, bool ours, double from, double to)
            {
                var phase = new Phase { Name = name, From = from, To = to };
                foreach (var page in Pages(s, t)!)
                {
                    var puck = new Vec2(page.U, page.V);
                    var board = new Board { Puck = page.Puck, PuckAt = puck, Ours = ours, Apart = page.Puck == "Up the middle" || page.Puck == "Out in front" };
                    var first = ours ? Role.Carrier : Role.Pressure;
                    var point = s == Situation.OffensiveZone && page.U < Roles.High;
                    var defence = s == Situation.Breakout && page.U < -22 || point;
                    board.Men.Add(new Man { Tag = defence ? "D1" : s == Situation.Breakout && page.U > -19 ? "F2" : "F1", Role = first, At = First(s, option, ours, puck), Job = point ? Job(Role.Point, s, group, option, page.Puck) : Job(first, s, group, option, page.Puck), OnPuck = ours || !Waits(s, option, puck), Defence = defence });
                    foreach (var (role, _, _) in page.Men)
                    {
                        // (When a defenseman has it the winger is on the wall; when a forward has, both defensemen are behind him.)
                        if (s == Situation.Breakout && role == (defence ? Role.Cover : Role.Wide) || s == Situation.OffensiveZone && role == (point ? Role.Point : Role.Wide) || s == Situation.Regroup && role == Role.Wide) continue;
                        board.Men.Add(new Man { Tag = point && role == Role.Wide || s == Situation.Breakout && page.U > -19 && role == Role.Support ? "F1" : Tag(role, s, defence), Role = role, At = Spot(role, s, t, frame, puck, 1)!.Value, Job = Job(role, s, group, option, page.Puck), Defence = Roles.ForDefence(role) });
                    }
                    phase.Boards.Add(board);
                }
                return phase;
            }
            switch (group)
            {
                case "forecheck":
                    t.Forecheck = option;
                    phases.Add(Of("In their end", Situation.Forecheck, false, option == "trap" ? -9 : 0, GL + 3.4));
                    phases.Add(Of("Through the middle", Situation.NeutralDefence, false, -19, 11));
                    phases.Add(OwnEnd(t, frame));
                    break;
                case "offense":
                    t.Offense = option;
                    phases.Add(Of("In their end", Situation.OffensiveZone, true, 5, GL + 3.4));
                    phases.Add(Of("Up the ice", Situation.Regroup, true, -20, 9));
                    phases.Add(Of("Out of our end", Situation.Breakout, true, -GL - 3.4, 3));
                    // What everybody does the moment it's lost: from where he is with it to where he has to be without it.
                    Phase Lost(string name, double from, params (Phase Of, string Puck, string Name)[] steps)
                    {
                        var phase = new Phase { Name = name, From = from, To = GL + 3.4 };
                        foreach (var (of, at, called) in steps)
                        {
                            var b = of.Boards.Find(x => x.Puck == at)!;
                            var board = new Board { Puck = called, PuckAt = b.PuckAt, Ours = b.Ours, Men = b.Men.ConvertAll(m => new Man { Tag = m.Tag, Role = m.Role, At = m.At, Job = m.Job, OnPuck = m.OnPuck, Defence = m.Defence }) };
                            if (phase.Boards.Count > 0) Trade(phase.Boards[^1], board, true);
                            phase.Boards.Add(board);
                        }
                        return phase;
                    }
                    group = "forecheck";
                    option = t.Forecheck = forecheck;
                    var theirs = Of("", Situation.Forecheck, false, 0, 0);
                    var middle = Of("", Situation.NeutralDefence, false, 0, 0);
                    phases.Add(Lost("Lost in their end", -13, (phases[0], "In the corner", "We have it"), (theirs, "In the corner", "Lost"), (theirs, "On its way out", "They bring it out"), (middle, "At the red line", "Up the ice")));
                    phases.Add(Lost("Lost on the rush", -20, (phases[1], "At their blue line", "We have it"), (middle, "At their blue line", "Lost"), (middle, "At the red line", "They come back"), (middle, "At our blue line", "At our line")));
                    break;
                case "pp":
                case "pk":
                    phases.Add(Special(group, option, frame));
                    break;
            }
            return phases;
        }

        /// <summary>In a trap the first man doesn't go in after it.</summary>
        private static bool Waits(Situation s, string option, Vec2 puck) => s == Situation.Forecheck && option == "trap" && puck.X > Playbook.TrapDepth;

        /// <summary>Where the man on the puck is: with it; or beside whoever of theirs has it, and behind him once it's on its way out.</summary>
        private static Vec2 First(Situation s, string option, bool ours, Vec2 puck) =>
            ours ? puck : Waits(s, option, puck) ? new Vec2(Playbook.TrapDepth, puck.Y * 0.6)
                : puck + (s == Situation.Forecheck && Math.Abs(puck.Y) > 10.5 ? new Vec2(1.7, -1) : new Vec2(-1.4, -0.7));

        /// <summary>
        /// Our own end is played the same way whatever the forecheck: the man on the puck, a box of four behind him, and everybody
        /// between his man and the net.
        /// </summary>
        private static Phase OwnEnd(Tactics t, AttackFrame f)
        {
            var phase = new Phase { Name = "In our end", From = -GL - 3.4, To = -5 };
            foreach (var (name, u, v) in new[] { ("In the corner", -25.5, 9.5), ("Behind our net", -28.5, 1), ("Up the wall", -18.5, 11.5), ("At the point", -10, 8) })
            {
                var puck = new Vec2(u, v);
                var low = u < -22;
                var board = new Board { Puck = name, PuckAt = puck };
                void Put(string tag, Role r, string job) => board.Men.Add(new Man
                {
                    Tag = tag, Role = r, Job = job, OnPuck = r == Role.Pressure, Defence = tag[0] == 'D',
                    At = r == Role.Pressure ? u < -GL ? puck + new Vec2(0.4, 2.2) : puck + (f.OwnNet - puck).Normalized() * 1.6 : Anchors.Spot(r, Situation.DefensiveZone, f, puck, t, 1),
                });
                Put(low ? "D1" : "F2", Role.Pressure, low ? "On the man with it, from the net side: into him, and the puck loose." : "Out to him, in the shooting lane the whole way.");
                Put(low ? "F1" : "D1", Role.StrongD, low ? "The center, just behind him: first to the loose puck, and takes the man who comes off the wall." : "Between him and the net, on whoever is low on that side.");
                Put("D2", Role.WeakD, "The front of the net, and the back door. Doesn't leave it.");
                Put(low ? "F2" : "F1", Role.Contain, low ? "The wall and the point on that side: no easy pass back up." : "The slot on that side, and the pass down low.");
                Put("F3", Role.High, "The high slot, and out to the far point if it goes there.");
                phase.Boards.Add(board);
            }
            return phase;
        }

        private static Phase Special(string group, string option, AttackFrame f)
        {
            var ours = group == "pp";
            var phase = new Phase { Name = ours ? "Set up in their end" : "They're set up in our end", From = ours ? 5 : -GL - 3.4, To = ours ? GL + 3.4 : -5 };
            double s = ours ? 1 : -1;
            foreach (var (name, u, v) in new[] { ("At the point", BL + 2.5, 0.5), ("On the strong side", GL - 9, 10), ("Down low", GL - 1.5, 7), ("On the weak side", GL - 8.5, -9) })
            {
                var puck = new Vec2(u * s, v);
                var board = new Board { Puck = name, PuckAt = puck, Ours = ours };
                if (ours)
                {
                    // The man nearest the puck has it.
                    var roles = Playbook.PowerPlayRoles(option, 5);
                    var near = roles[0];
                    foreach (var r in roles) if (Vec2.Distance(Playbook.PowerPlaySpot(r, option, 5, f, puck, 1), puck) < Vec2.Distance(Playbook.PowerPlaySpot(near, option, 5, f, puck, 1), puck)) near = r;
                    foreach (var r in roles) board.Men.Add(new Man { Tag = Tag(r, Situation.OffensiveZone, false), Role = r, At = r == near ? puck : Playbook.PowerPlaySpot(r, option, 5, f, puck, 1), OnPuck = r == near, Job = Job(r, Situation.OffensiveZone, group, option, name), Defence = Roles.ForDefence(r) });
                }
                else
                {
                    var side = v >= 0 ? 1 : -1;
                    var (forwards, defence) = (0, 0);
                    foreach (var r in Playbook.PenaltyKillRoles(option, 4))
                    {
                        var d = Roles.ForDefence(r) || r == Role.PkWideWeak;
                        var at = r == Role.Pressure ? puck + new Vec2(-1.6, puck.Y > 0 ? -1 : 1) : Playbook.PenaltyKillSpot(r, option, f, puck, side);
                        board.Men.Add(new Man { Tag = d ? $"D{++defence}" : $"F{++forwards}", Role = r, At = at, OnPuck = r == Role.Pressure, Job = Job(r, Situation.DefensiveZone, group, option, name), Defence = d });
                    }
                    if (phase.Boards.Count > 0) Trade(phase.Boards[^1], board);
                }
                phase.Boards.Add(board);
            }
            return phase;
        }

        /// <summary>When the puck goes over to the other side two men trade jobs, they don't trade places: whoever is nearer takes it.</summary>
        /// <param name="presses">The man on the puck stays on it: he's the one who lost it.</param>
        private static void Trade(Board before, Board now, bool presses = false)
        {
            double Far(Man m, string tag) => before.Men.Find(x => x.Tag == tag) is { } was ? Vec2.Distance(was.At, m.At) : 0;
            for (var again = true; again;)
            {
                again = false;
                foreach (var a in now.Men)
                foreach (var b in now.Men)
                {
                    if (a == b || presses && (a.OnPuck || b.OnPuck) || a.Defence != b.Defence || a.Tag.Length != 2 || Math.Max(Far(a, b.Tag), Far(b, a.Tag)) >= Math.Max(Far(a, a.Tag), Far(b, b.Tag)) - 0.1) continue;
                    (a.Tag, b.Tag, again) = (b.Tag, a.Tag, true);
                }
            }
            now.Men.Sort((x, y) => (x.Defence, x.Tag).CompareTo((y.Defence, y.Tag)));
        }

        private static string Tag(Role r, Situation s, bool defenceHasIt) => r switch
        {
            Role.Contain => "F2", Role.High => "F3", Role.StrongD => "D1", Role.WeakD => "D2",
            Role.Far => s == Situation.Breakout ? "F3" : "F2", Role.Support => s == Situation.Breakout ? defenceHasIt ? "F1" : "F2" : "F3", Role.Wide => "F2",
            Role.Point => s == Situation.Breakout && defenceHasIt ? "D2" : "D1", Role.Cover => "D2",
            Role.PpPoint => "Point", Role.PpWeakPoint => "Weak point", Role.PpHalfWall => "Half wall", Role.PpFlank => "Flank", Role.PpBumper => "Bumper", Role.PpLowPost => "Low post", Role.PpNetFront => "Net front",
            _ => "",
        };

        private static string Job(Role r, Situation s, string group, string option, string puck)
        {
            var wall = puck == "Up the wall";
            if (group == "pp")
                return r switch
                {
                    Role.PpPoint => "Runs it from the top: moves it side to side and shoots when the lane opens.",
                    Role.PpWeakPoint => "Keeps the other side honest and takes the shot when the kill leans over.",
                    Role.PpHalfWall => "The playmaker: draws a killer to him, then finds the seam, the low man or the point.",
                    Role.PpFlank => "Ready for the pass across, to hit it first time.",
                    Role.PpBumper => option == "umbrella" ? "Works between the crease and the circle: tips, rebounds and the short pass." : "Sits in the middle of the kill: a touch to either side, or a quick shot.",
                    Role.PpLowPost => "Off the post on the strong side: walks out, or goes back to the wall.",
                    _ => "In the goalie's eyes. Tips, screens and rebounds, and first to a puck in the corner.",
                };
            if (group == "pk")
                return r switch
                {
                    Role.Pressure => "Goes at whoever has it and gives him no time.",
                    Role.PkTop => "Alone up high: takes away the point, and the pass through the middle.",
                    Role.PkHighStrong => "Stands in the shooting lane on the puck's side, without chasing it out to the wall.",
                    Role.PkHighWeak => "Covers the middle and the pass across, and goes out when the puck comes over.",
                    Role.PkWideStrong => "Out on the puck's side to take away the shot from the circle.",
                    Role.PkWideWeak => "Takes away the pass across to the one-timer.",
                    Role.PkBottom => "Stays home: the front of the net and every rebound.",
                    Role.PkLowStrong => "The post on the puck's side: out to the low man, no farther.",
                    _ => "The front of the net and the back door.",
                };
            if (s == Situation.Forecheck)
                return r switch
                {
                    Role.Pressure => option == "trap" ? "Doesn't chase. Waits up ice and turns him to one side, into the three behind." : option == "aggressive" ? "In hard and finishes the check: gets him off the puck." : "Angles him to one side and takes away the pass back.",
                    Role.Contain => option == "trap" ? "The wall on the puck's side: closes it off when he gets there." : option == "aggressive" ? wall ? "Takes F3's place in the slot while the defenseman is down." : "Second man in: takes away the pass behind the net and picks up the loose puck." : "The wall on the puck's side: whatever comes up it is his.",
                    Role.High => option == "trap" ? "The far wall, and in to the middle as the puck comes up the other side." : option == "aggressive" ? wall ? "Drops to the blue line to cover for the defenseman who has gone down the wall." : "Stays high in the slot, above the puck: ready for a pass out, or to get back." : "Holds the middle: no pass through it, and first one back.",
                    Role.StrongD => option == "trap" ? "The middle of the three across the ice: nothing goes through him." : option == "aggressive" ? wall ? "Comes down the wall to keep it in." : "Up close to the wall, ready to go down it." : "Holds the blue line on the puck's side. Goes down only if he's sure to get it.",
                    _ => option == "trap" ? "Alone at the back: gets the pucks shot in, and stops whoever gets through." : "The middle of the blue line, behind his partner.",
                };
            if (s == Situation.NeutralDefence)
                return r switch
                {
                    Role.Pressure => "Comes at him from the middle and steers him up the wall.",
                    Role.Contain => option == "aggressive" ? "Goes too: takes away the short pass." : "Closes the wall in front of him.",
                    Role.High => "Takes the middle, and any pass across.",
                    Role.StrongD => option == "trap" ? "The middle of the line, over toward the puck." : option == "aggressive" ? "Stands up to him early, at the line if he can." : "Keeps close in front of him, and meets him at our blue line.",
                    _ => option == "trap" ? "Deep in the middle, for whatever gets past or gets shot in." : "Holds the middle behind his partner.",
                };
            if (s == Situation.Regroup)
                return r switch
                {
                    Role.Carrier => "Wide with speed, so the defenseman has to come over to him.",
                    Role.Far => puck == "At their blue line" ? "Drives the middle for the far post, and takes a defender with him." : "Up the far side, level with the puck, then in to the middle.",
                    Role.Support => option == "rush" ? "The late man, close behind: first pass if they back in." : "Trails the play. If it's lost he's the first forward back.",
                    Role.Point => "Follows well behind the puck: there for a pass back, and in front of them if it's lost.",
                    _ => "The last man back, in the middle. Nobody gets behind him.",
                };
            if (s == Situation.Breakout)
                return r switch
                {
                    Role.Carrier => puck.Contains("wall") || puck.Contains("front") ? "Takes it out, or finds the center." : "Head up before he gets there, then the first good pass.",
                    Role.Support => "Low and slow through the middle, always open for the short pass.",
                    Role.Wide => "On the wall by the hash marks, back to the boards, for the pass up his side.",
                    Role.Far => option == "rush" ? "Leaves early, across the middle, for the long pass." : "Down his own wall, then across the middle once it's coming out the other side.",
                    Role.Point => "Behind or beside the net for the pass across, then last man out.",
                    _ => "The front of our net until it's out.",
                };
            return r switch
            {
                Role.Carrier => option switch { "crash" => "Gets it to the net, by himself or with a shot for the rebound.", "perimeter" => "Works it back up to the point.", "rush" => "Takes it wide with speed and makes the first defender choose.", _ => wall ? "Has come up the wall: sends it back down behind him, and is the high man next." : "Protects it on the wall, then up and off it." },
                Role.Far => option switch { "crash" => "On top of the goalie.", "perimeter" => "In the goalie's eyes for the shot from the point.", "rush" => "Straight to the far post, taking a defender with him.", _ => wall ? "Goes to the corner for the puck sent back down." : puck == "At the point" ? "In front of the goalie." : "Off the near post, ready to go and get it in the corner." },
                Role.Support => option switch { "crash" => "The other side of the net, for the rebound.", "perimeter" => puck == "In the corner" ? "Halfway up the wall, to pass it on to the point." : "The weak circle, for the pass across.", "rush" => "The trailer: into the room the middle drive leaves.", _ => wall ? "Down into the slot while F1 is up high." : "High in the slot: open for the pass out, and first man back." },
                Role.Point => option == "perimeter" ? "Shoots, or moves it across to his partner." : "Keeps it in on the puck's side, and is there for the pass back.",
                _ => option == "rush" ? "Joins in on the weak side as the fourth man." : "The middle of the line: safety first, then the shot from the weak side.",
            };
        }
    }
}
