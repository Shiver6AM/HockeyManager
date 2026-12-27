using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// Stage 7: the bench. Strength from the penalty box, the unit each strength wants (even lines,
    /// 4-on-4, 3-on-3, power play, penalty kill, extra attacker), shift lengths from fatigue and the
    /// usage tactics, changes on the fly through the bench door only when it's safe, changes at
    /// stoppages, pulling the goalie late, and lining up for a faceoff at any dot.
    /// </summary>
    public sealed partial class Match
    {
        /// <summary>A man heading to the bench who hasn't got there in this long stays on.</summary>
        public const int ChangeTimeoutTicks = 12 * CoreInfo.TickRate;
        /// <summary>Power-play and penalty-kill units change about this often.</summary>
        public const int SpecialShiftTicks = 65 * CoreInfo.TickRate;
        /// <summary>Pull the goalie with this many seconds left, down one or down two (the stat sim's figures).</summary>
        public const int PullDownOneSeconds = 85, PullDownTwoSeconds = 120;

        /// <summary>Skaters a side has at even strength this period.</summary>
        private int BaseSkaters
        {
            get
            {
                if (!IsOvertime) return 5;
                var s = Setup.Rules.Overtime.Skaters;
                return s >= 3 && s <= 5 ? s : 5;
            }
        }

        /// <summary>Skaters this side plays with now, not counting an extra attacker for the goalie.</summary>
        public int SkatersFor(Side side)
        {
            var t = Team(side);
            var o = Opponent(side);
            // 3-on-3 overtime: a penalty gives the other side an extra skater rather than taking one away.
            if (BaseSkaters == 3) return Math.Min(5, 3 + Math.Max(0, o.ShortBy - t.ShortBy));
            return Math.Max(3, BaseSkaters - t.ShortBy);
        }

        /// <summary>Skaters this side may have on the ice now: one more once its goalie is off.</summary>
        public int SkatersAllowed(Side side)
        {
            var t = Team(side);
            return SkatersFor(side) + (t.GoaliePulled && !_players[t.Goalie].OnIce ? 1 : 0);
        }

        /// <summary>EV, PP, SH or EN for a goal by <paramref name="side"/>.</summary>
        /// <summary>For tests: jump the clock to a point in a period.</summary>
        internal void SetClock(int period, int periodTicks)
        {
            Period = period;
            PeriodTicks = periodTicks;
        }

        internal string StrengthFor(Side side)
        {
            var mine = SkatersFor(side);
            var theirs = SkatersFor(Opponent(side).Side);
            // A power-play goal into an empty net is still a power-play goal: it ends the minor.
            if (mine > theirs) return "PP";
            if (GoalieFacing(side) == null) return "EN";
            return mine < theirs ? "SH" : "EV";
        }

        private static bool IsDefence(PlayerState p) => p.Setup.Pos == "D";

        /// <summary>The skaters the bench wants on now, in faceoff slot order.</summary>
        public int[] TargetUnit(TeamState t)
        {
            var n = SkatersFor(t.Side);
            var opp = SkatersFor(Opponent(t.Side).Side);
            int[] unit;
            if (n == opp)
            {
                if (n == 5) unit = t.ForwardLines[t.ForwardUnit % t.ForwardLines.Length].Concat(t.DefencePairs[t.DefenceUnit % t.DefencePairs.Length]).ToArray();
                else if (n == 4) unit = t.FourOnFour[t.ForwardUnit % t.FourOnFour.Length];
                else unit = t.ThreeOnThree[t.ForwardUnit % t.ThreeOnThree.Length];
            }
            else if (n > opp) unit = n == 5 ? t.PowerPlay[t.SpecialUnit % t.PowerPlay.Length] : n == 4 ? t.PowerPlay4 : t.ThreeOnThree[0];
            else unit = n == 4 ? t.PenaltyKill[t.SpecialUnit % t.PenaltyKill.Length] : t.PenaltyKill3;
            if (n == opp && n == 5 && LastFive(t) is { } five) unit = five.Concat(unit).ToArray();
            var list = Fill(t, unit, n);
            if (_skilled.Length > 0 && n == opp) Staying(t, list);
            if (t.GoaliePulled)
                foreach (var e in t.ExtraAttacker)
                    if (!list.Contains(e) && t.CanPlay(e) && !Sits(e))
                    {
                        list.Add(e);
                        break;
                    }
            return list.ToArray();
        }

        /// <summary>The unit, with anyone in the box replaced by the next man of the same position.</summary>
        private List<int> Fill(TeamState t, int[] unit, int n)
        {
            var list = new List<int>(n + 1);
            foreach (var i in unit)
            {
                if (list.Count >= n) break;
                var pick = !t.CanPlay(i) || Sits(i) || list.Contains(i) ? Spare(t, list, unit, IsDefence(_players[i]), t.IsHurt(i) ? t.SlotOf(_players[i]) : (LineSlot?)null) : i;
                if (pick >= 0) list.Add(pick);
            }
            while (list.Count < n)
            {
                var s = Spare(t, list, unit, null);
                if (s < 0) break;
                list.Add(s);
            }
            return list;
        }

        /// <param name="slot">For a man who won't be back, somebody who plays where he did, if there is one.</param>
        private int Spare(TeamState t, List<int> taken, int[] unit, bool? defence, LineSlot? slot = null)
        {
            if (slot.HasValue)
                foreach (var i in t.Depth)
                    if (!taken.Contains(i) && t.CanPlay(i) && !Sits(i) && !unit.Contains(i) && t.SlotOf(_players[i]) == slot.Value) return i;
            for (var pass = 0; pass < 2; pass++)
                foreach (var i in t.Depth)
                {
                    if (taken.Contains(i) || !t.CanPlay(i) || Sits(i) || (pass == 0 && unit.Contains(i))) continue;
                    if (defence.HasValue && pass == 0 && IsDefence(_players[i]) != defence.Value) continue;
                    return i;
                }
            return -1;
        }

        // ------------------------------------------------------------------ shift clocks

        /// <summary>A rough normal deviate from the match generator.</summary>
        private double Gauss() => (_rng.Next() + _rng.Next() + _rng.Next() + _rng.Next() - 2) * 1.732;

        private int ShiftLength(bool defence)
        {
            var single = BaseSkaters < 5;
            var (mean, sd, lo, hi) = defence ? (50.0, 9.0, 25.0, 85.0) : single ? (38.0, 8.0, 22.0, 75.0) : (44.0, 8.0, 22.0, 75.0);
            return (int)(Math.Max(lo, Math.Min(hi, mean + sd * Gauss())) * CoreInfo.TickRate);
        }

        /// <summary>The next line by the usage shares: the one furthest behind its share of even-strength time.</summary>
        private static int NextLine(int[] time, double[] share, int current, int total)
        {
            var best = -1;
            var bestDeficit = double.NegativeInfinity;
            for (var i = 0; i < time.Length; i++)
            {
                if (i == current) continue;
                var deficit = share[i] * (total + 60 * CoreInfo.TickRate) - time[i];
                if (deficit > bestDeficit)
                {
                    bestDeficit = deficit;
                    best = i;
                }
            }
            return best < 0 ? current : best;
        }

        private void NextForwards(TeamState t)
        {
            var single = BaseSkaters < 5;
            var wanted = single ? -1 : Wanted(t, false);
            t.ForwardUnit = single ? t.ForwardUnit + 1 : wanted >= 0 ? wanted : NextLine(t.ForwardTime, t.ForwardShare, t.ForwardUnit % t.ForwardLines.Length, t.EvenTicks);
            t.ForwardShiftTicks = 0;
            t.ForwardShiftLength = ShiftLength(false);
            if (!single) TurnOf(t.ForwardLines[t.ForwardUnit % t.ForwardLines.Length]);
        }

        private void NextDefence(TeamState t)
        {
            var wanted = Wanted(t, true);
            t.DefenceUnit = wanted >= 0 ? wanted : NextLine(t.DefenceTime, t.DefenceShare, t.DefenceUnit % t.DefencePairs.Length, t.EvenTicks);
            t.DefenceShiftTicks = 0;
            t.DefenceShiftLength = ShiftLength(true);
            TurnOf(t.DefencePairs[t.DefenceUnit % t.DefencePairs.Length]);
        }

        /// <summary>How much a unit has left. (Not counting its hurt men, who are resting for good.)</summary>
        private double Energy(TeamState t, int[] unit)
        {
            var (sum, n) = (0.0, 0);
            foreach (var i in unit)
                if (!t.IsHurt(i)) (sum, n) = (sum + _players[i].Energy, n + 1);
            return n == 0 ? 100 : sum / n;
        }

        /// <summary>Is the whole unit on, but for those who are hurt and won't be again?</summary>
        private bool AllOn(TeamState t, int[] unit)
        {
            foreach (var i in unit) if (!_players[i].OnIce && !t.IsHurt(i)) return false;
            return true;
        }

        /// <summary>Each tick of play: run the shift clocks and decide who's due off.</summary>
        private void ShiftClocks(TeamState t)
        {
            var n = SkatersFor(t.Side);
            if (n != SkatersFor(Opponent(t.Side).Side))
            {
                if (++t.SpecialTicks >= SpecialShiftTicks)
                {
                    t.SpecialUnit++;
                    t.SpecialTicks = 0;
                }
                return;
            }
            if (n < 5)
            {
                var unit = (n == 4 ? t.FourOnFour : t.ThreeOnThree)[t.ForwardUnit % (n == 4 ? t.FourOnFour : t.ThreeOnThree).Length];
                if (AllOn(t, unit)) t.ForwardShiftTicks++;
                if (t.ForwardShiftTicks >= t.ForwardShiftLength) NextForwards(t);
                return;
            }
            var f = t.ForwardLines[t.ForwardUnit % t.ForwardLines.Length];
            var d = t.DefencePairs[t.DefenceUnit % t.DefencePairs.Length];
            t.EvenTicks++;
            Matching(t);
            t.ForwardTime[t.ForwardUnit % t.ForwardLines.Length]++;
            t.DefenceTime[t.DefenceUnit % t.DefencePairs.Length]++;
            if (AllOn(t, f)) t.ForwardShiftTicks++;
            if (AllOn(t, d)) t.DefenceShiftTicks++;
            var tired = 25 * CoreInfo.TickRate;
            if (t.ForwardShiftTicks >= t.ForwardShiftLength || (t.ForwardShiftTicks > tired && Energy(t, f) < 50)) NextForwards(t);
            if (t.DefenceShiftTicks >= t.DefenceShiftLength || (t.DefenceShiftTicks > tired && Energy(t, d) < 50)) NextDefence(t);
        }

        /// <summary>At a stoppage a line well into its shift changes.</summary>
        private void ChangeAtStoppage(TeamState t)
        {
            var n = SkatersFor(t.Side);
            if (n != SkatersFor(Opponent(t.Side).Side))
            {
                if (t.SpecialTicks > 40 * CoreInfo.TickRate)
                {
                    t.SpecialUnit++;
                    t.SpecialTicks = 0;
                }
                return;
            }
            if (n == 5) Matching(t);
            if (t.ForwardShiftTicks >= t.ForwardShiftLength * 0.55) NextForwards(t);
            if (n == 5 && t.DefenceShiftTicks >= t.DefenceShiftLength * 0.55) NextDefence(t);
        }

        // ------------------------------------------------------------------ changes on the fly

        /// <summary>Where a team's skaters come on and go off.</summary>
        public static Vec2 BenchDoor(Side side)
        {
            var (from, to) = side == Side.Home ? RinkGeometry.HomeBench : RinkGeometry.AwayBench;
            return new Vec2((from + to) / 2, RinkGeometry.HalfWidth - 0.9);
        }

        /// <summary>Close enough to the bench to step off.</summary>
        public static bool AtBench(PlayerState p)
        {
            var (from, to) = p.Side == Side.Home ? RinkGeometry.HomeBench : RinkGeometry.AwayBench;
            return p.Position.X > from - 1 && p.Position.X < to + 1 && p.Position.Y > RinkGeometry.HalfWidth - 2.2;
        }

        /// <summary>
        /// Is it safe to send men off? Not with the puck in our end, nor while the other team is on its way: they have it and aren't
        /// still sitting deep in their own end with it, or it's loose and coming at us.
        /// </summary>
        public bool SafeToChange(Side side)
        {
            var sign = AttackSign(side);
            var u = Puck.Position.X * sign;
            if (u < -RinkGeometry.BlueLineX) return false;
            var carrier = Puck.Carrier >= 0 ? _players[Puck.Carrier] : null;
            if (carrier != null && carrier.Side != side) return u > RinkGeometry.BlueLineX + SettledDeep && carrier.Velocity.X * sign > -RushSpeed;
            // Not in the middle of an attack either: change after a dump-in or through the neutral zone.
            if (carrier != null) return u <= RinkGeometry.BlueLineX;
            // Loose: not one coming back at us, nor one they're about to have on this side of their line.
            if (Puck.Velocity.X * sign < -RushSpeed) return false;
            // Not with our pass in flight in our own half: the man it's for might be the one leaving.
            if (Puck.LastTouch >= 0 && _players[Puck.LastTouch].Side == side && u < 0 && Puck.Velocity.XY.Length > 4) return false;
            return u > RinkGeometry.BlueLineX || Nearest(side) < Nearest(Opponent(side).Side);
        }

        /// <summary>The other team is no danger yet this far inside its own line (metres), unless the carrier is coming out faster than this (m/s).</summary>
        private const double SettledDeep = 6, RushSpeed = 3;

        /// <summary>How far this side's nearest skater is from the puck.</summary>
        private double Nearest(Side side)
        {
            var best = double.MaxValue;
            foreach (var p in _players)
                if (p.OnIce && !p.IsGoalie && p.Side == side && p.DownTicks == 0) best = Math.Min(best, Vec2.Distance(p.Position, Puck.Position.XY));
            return best;
        }

        /// <summary>
        /// The man who stays on the puck while the rest of his line changes, or -1 if nobody has to: the forward nearest it, unless it's
        /// ours or somebody fresh is up there already.
        /// </summary>
        private int Forechecker(Side side, List<PlayerState> onIce, int[] target)
        {
            if (Puck.Carrier >= 0 && _players[Puck.Carrier].Side == side || Puck.Position.X * AttackSign(side) < 0) return -1;
            PlayerState? first = null;
            foreach (var p in onIce)
            {
                if (IsDefence(p) || p.Changing) continue;
                var d = Vec2.Distance(p.Position, Puck.Position.XY);
                if (Array.IndexOf(target, p.Index) >= 0 && d < Relief) return -1;
                if (first == null || d < Vec2.Distance(first.Position, Puck.Position.XY)) first = p;
            }
            return first != null && Array.IndexOf(target, first.Index) < 0 ? first.Index : -1;
        }

        /// <summary>A fresh forward this near the puck (metres) lets the last tired one go.</summary>
        private const double Relief = 14;

        /// <summary>The men at the back go only with the puck ours, or deep in the other end.</summary>
        private bool SafeForDefence(Side side)
        {
            var u = Puck.Position.X * AttackSign(side);
            return Puck.Carrier >= 0 && _players[Puck.Carrier].Side == side || u > RinkGeometry.GoalLineX - 10;
        }

        /// <summary>With the other team on its way, men still this far from the bench (metres) turn back and defend.</summary>
        private const double TurnBack = 7;
        private bool ComingBack(Side side) =>
            Puck.Carrier >= 0 && _players[Puck.Carrier].Side != side
            && (Puck.Position.X * AttackSign(side) < RinkGeometry.BlueLineX + 4 || _players[Puck.Carrier].Velocity.X * AttackSign(side) < -1.5 * RushSpeed);

        private void ComeOn(PlayerState p, Vec2 at, Vec2 velocity)
        {
            p.OnIce = true;
            p.Position = RinkGeometry.ClampInside(at, p.Radius);
            p.Velocity = velocity;
            p.Facing = velocity.LengthSquared > 1e-6 ? velocity.Angle : -Math.PI / 2;
            ResetBody(p);
            p.Blade = Stick.Target(p);
            p.Changing = false;
            p.ChangeTicks = 0;
            p.Shifts++;
        }

        /// <summary>Each tick of play: men due off head for the bench when it's safe, and are swapped at the door.</summary>
        private void Bench(TeamState t)
        {
            var allowed = SkatersAllowed(t.Side);
            var target = TargetUnit(t);
            var door = BenchDoor(t.Side);
            var onIce = new List<PlayerState>();
            foreach (var p in _players) if (p.OnIce && !p.IsGoalie && p.Side == t.Side) onIce.Add(p);
            // Both or neither: a pair with one of them changed is two men on the same side.
            var off = onIce.Where(p => p.Changing && IsDefence(p)).ToList();
            var back = ComingBack(t.Side);
            var turn = back && off.Count > 1 && off.All(p => Vec2.Distance(p.Position, door) > TurnBack);
            foreach (var p in onIce)
            {
                if (t.IsHurt(p.Index))
                {
                    // (Off as soon as he's on his feet, whatever is going on.)
                    // The puck he gives up first.
                    p.Changing = p.DownTicks == 0 && Puck.Carrier != p.Index;
                    continue;
                }
                if (!p.Changing) continue;
                if (Puck.Carrier == p.Index || (IsDefence(p) ? turn : back && onIce.Count <= allowed && Vec2.Distance(p.Position, door) > TurnBack) || ++p.ChangeTicks > ChangeTimeoutTicks || (onIce.Count <= allowed && Array.IndexOf(target, p.Index) >= 0))
                {
                    p.Changing = false;
                    p.ChangeTicks = 0;
                }
            }
            var coming = new List<int>();
            foreach (var i in target) if (!_players[i].OnIce && !t.InBox(i)) coming.Add(i);
            var k = 0;
            // Swaps at the door: the new man only steps on as the old one steps off.
            for (var j = 0; j < onIce.Count; j++)
            {
                var p = onIce[j];
                if (!p.Changing || !AtBench(p)) continue;
                PutOnBench(p);
                onIce.RemoveAt(j--);
                var c = coming.FindIndex(i => IsDefence(_players[i]) == IsDefence(p));
                if (c < 0) c = coming.Count > 0 ? 0 : -1;
                if (c >= 0 && onIce.Count < allowed)
                {
                    var q = _players[coming[c]];
                    coming.RemoveAt(c);
                    ComeOn(q, door + new Vec2(1.2 * k++, 0), new Vec2(AttackSign(t.Side) * 1.5, -1.0));
                    onIce.Add(q);
                }
            }
            // A man short for no reason (the goalie just came off for an extra attacker): send one on.
            while (onIce.Count < allowed && coming.Count > 0)
            {
                var q = _players[coming[0]];
                coming.RemoveAt(0);
                ComeOn(q, door + new Vec2(1.2 * k++, 0), new Vec2(AttackSign(t.Side) * 1.5, -1.0));
                onIce.Add(q);
            }
            // One too many (a penalty ran out in 3-on-3, the goalie came back): the extra man goes off now, safe or not.
            // If the only one not wanted has the puck, one of the others goes instead.
            var surplus = onIce.Count - allowed - onIce.Count(p => p.Changing);
            foreach (var p in onIce.Where(p => !p.Changing && Puck.Carrier != p.Index)
                         .OrderBy(p => Array.IndexOf(target, p.Index) >= 0).ThenBy(p => Vec2.Distance(p.Position, door)).ThenBy(p => p.Index).ToList())
            {
                if (surplus-- <= 0) break;
                p.Changing = true;
                p.ChangeTicks = 0;
            }
            if (coming.Count == 0 || !SafeToChange(t.Side)) return;
            foreach (var p in onIce) if (p.Changing) return; // one wave at a time
            var leaving = onIce.Where(p => Array.IndexOf(target, p.Index) < 0 && Puck.Carrier != p.Index && !t.IsHurt(p.Index)).ToList();
            if (leaving.Count == 0) return;
            // Forwards and defence change separately; somebody always stays back, and one forward stays on their puck.
            var stays = Forechecker(t.Side, onIce, target);
            var wave = leaving.Where(p => !IsDefence(p) && p.Index != stays).ToList();
            if (wave.Count == 0)
            {
                leaving = leaving.Where(IsDefence).ToList();
                if (leaving.Count == 0) return;
                if (!SafeForDefence(t.Side)) return;
                wave = leaving;
            }
            wave = wave.OrderBy(p => Vec2.Distance(p.Position, door)).ThenBy(p => p.Index).Take(Math.Min(coming.Count, onIce.Count - 1)).ToList();
            foreach (var p in wave)
            {
                p.Changing = true;
                p.ChangeTicks = 0;
            }
        }

        // ------------------------------------------------------------------ the goalie

        /// <summary>Down one or two late in the last regulation period, with no penalty to serve: pull him.</summary>
        private bool WantsGoalieOff(TeamState t)
        {
            if (Options.EmptyNets || IsOvertime || Period != Setup.Rules.Periods || t.ShortBy > 0) return false;
            var deficit = Opponent(t.Side).Score - t.Score;
            // The same share of the period when periods are short.
            var left = (PeriodLengthTicks - PeriodTicks) / CoreInfo.TickRate * (1200.0 / Setup.Rules.PeriodSeconds);
            return (deficit == 1 && left <= PullDownOneSeconds) || (deficit == 2 && left <= PullDownTwoSeconds);
        }

        /// <summary>Each tick of play: pull the goalie late once the team has the puck going the right way.</summary>
        private void LateGoaliePull(TeamState t)
        {
            if (t.GoaliePulled || !WantsGoalieOff(t)) return;
            var ours = Puck.Carrier >= 0 && _players[Puck.Carrier].Side == t.Side;
            if (!ours || Puck.Position.X * AttackSign(t.Side) < 0) return;
            t.GoaliePulled = true;
            Emit("goalie-pulled", t.Side, _players[t.Goalie].Id);
        }

        /// <summary>A pulled goalie skates to the bench door and steps off; the extra attacker comes on.</summary>
        private void GoalieToBench(PlayerState g)
        {
            var door = BenchDoor(g.Side);
            var to = door - g.Position;
            g.Velocity = (to / CoreInfo.Dt).ClampLength(7.0);
            g.Position += g.Velocity * CoreInfo.Dt;
            g.Facing = to.Angle;
            if (Puck.Carrier == g.Index) KnockLoose(g.Velocity * 0.3, g.Index);
            if (to.Length < 1.5) PutOnBench(g);
        }

        // ------------------------------------------------------------------ faceoffs

        /// <summary>Who's on for the faceoff: changes at the stoppage (not for a team that iced it), the goalie in or out.</summary>
        private void LineUp(TeamState t)
        {
            RelieveGoalie(t);
            var g = _players[t.Goalie];
            var wasPulled = t.GoaliePulled;
            // Late in a game the goalie stays off unless the faceoff is in his own end.
            t.GoaliePulled = WantsGoalieOff(t) && _faceoffSpot.X * AttackSign(t.Side) > -RinkGeometry.BlueLineX;
            if (wasPulled && !t.GoaliePulled) Emit("goalie-back", t.Side, g.Id);
            else if (!wasPulled && t.GoaliePulled) Emit("goalie-pulled", t.Side, g.Id);
            if (Options.EmptyNets || t.GoaliePulled) PutOnBench(g);
            else g.OnIce = true;

            if (!t.NoChange && !Options.NoShiftChanges) ChangeAtStoppage(t);
            var want = TargetUnit(t).ToList();
            if (t.NoChange || Options.NoShiftChanges)
            {
                // The same men stay on (an icing), as far as the strength allows.
                var allowed = want.Count;
                var stay = new List<int>();
                foreach (var p in _players) if (p.OnIce && !p.IsGoalie && p.Side == t.Side && t.CanPlay(p.Index) && stay.Count < allowed) stay.Add(p.Index);
                foreach (var i in want) if (stay.Count < allowed && !stay.Contains(i)) stay.Add(i);
                // Keep the wanted order for those who are in it, so faceoff slots stay sensible.
                want = want.Where(stay.Contains).Concat(stay.Where(i => !want.Contains(i))).ToList();
            }
            t.NoChange = false;
            foreach (var i in t.Players)
            {
                var p = _players[i];
                if (p.IsGoalie) continue;
                p.Changing = false;
                p.ChangeTicks = 0;
                if (t.InBox(i))
                {
                    if (p.OnIce || !InPenaltyBox(p)) PutInBox(p);
                }
                else if (!want.Contains(i))
                {
                    if (p.OnIce || InPenaltyBox(p)) PutOnBench(p);
                }
                else if (!p.OnIce)
                {
                    p.OnIce = true;
                    p.Shifts++;
                }
            }
        }

        /// <summary>The faceoff man: a centre if one is on, else the best at faceoffs among the forwards.</summary>
        private PlayerState FaceoffTaker(TeamState t)
        {
            PlayerState? best = null;
            double Score(PlayerState p) => (p.Setup.Pos == "C" ? 1000 : IsDefence(p) ? -1000 : 0) + (p.Ratings?.Faceoffs ?? 50);
            foreach (var p in _players)
                if (p.OnIce && !p.IsGoalie && p.Side == t.Side && (best == null || Score(p) > Score(best))) best = p;
            return best ?? _players[t.Players[0]];
        }

        /// <summary>Line up at the faceoff dot: the faceoff man on it, wingers on the circle, defence back, goalies in their creases.</summary>
        private void HoldFaceoffPositions()
        {
            var dot = _faceoffSpot;
            foreach (var t in new[] { Home, Away })
            {
                double d = AttackSign(t.Side);
                var taker = FaceoffTaker(t);
                var others = _players.Where(p => p.OnIce && !p.IsGoalie && p.Side == t.Side && p != taker).ToList();
                var wings = others.Where(p => !IsDefence(p)).Take(2).ToList();
                var backs = others.Where(p => IsDefence(p)).Take(2).ToList();
                foreach (var p in others.Where(p => !wings.Contains(p) && !backs.Contains(p)).ToList())
                {
                    if (wings.Count < 2) wings.Add(p);
                    else if (backs.Count < 2) backs.Add(p);
                }
                var extras = others.Where(p => !wings.Contains(p) && !backs.Contains(p)).ToList();
                Place(taker, new Vec2(dot.X - d * 0.9, dot.Y), d);
                for (var k = 0; k < wings.Count; k++) Place(wings[k], new Vec2(dot.X - d * 1.8, dot.Y + (k == 0 ? d : -d) * 5.0), d);
                var limit = RinkGeometry.GoalLineX - 2.0;
                for (var k = 0; k < backs.Count; k++)
                {
                    var x = Math.Max(-limit, Math.Min(limit, dot.X - d * 9.5));
                    Place(backs[k], new Vec2(x, dot.Y * 0.5 + (k == 0 ? d : -d) * 5.5), d);
                }
                for (var k = 0; k < extras.Count; k++) Place(extras[k], new Vec2(dot.X - d * 5.0, dot.Y * 0.5 + (k - 0.5) * 3.0), d);
                var g = _players[t.Goalie];
                if (!g.OnIce) continue;
                g.Position = new Vec2(-d * (RinkGeometry.GoalLineX - 1.0), 0);
                g.Velocity = Vec2.Zero;
                g.Facing = d > 0 ? 0 : Math.PI;
                g.Blade = Stick.Target(g);
            }
        }

        private static void Place(PlayerState p, Vec2 spot, double d)
        {
            p.Position = RinkGeometry.ClampInside(spot, p.Radius + 0.3);
            p.Velocity = Vec2.Zero;
            p.Facing = d > 0 ? 0 : Math.PI;
            p.Blade = Stick.Target(p);
        }
    }
}
