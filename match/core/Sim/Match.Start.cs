using System;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// Taking up a game that is under way (<see cref="MatchSetup.Start"/>): the score, the clock, who is in the box and everybody's numbers
    /// so far come from a simmed game, and this plays the rest of it, from a faceoff.
    /// </summary>
    public sealed partial class Match
    {
        private void TakeUp(GameStart from)
        {
            var rules = Setup.Rules;
            var overtimes = Math.Max(0, from.Period - 1 - rules.Periods);
            ElapsedBeforePeriod = (Math.Min(from.Period - 1, rules.Periods) * rules.PeriodSeconds + overtimes * rules.Overtime.PeriodSeconds) * CoreInfo.TickRate;
            Period = from.Period;
            PeriodLengthTicks = (IsOvertime ? rules.Overtime.PeriodSeconds : rules.PeriodSeconds) * CoreInfo.TickRate;
            PeriodTicks = from.Clock * CoreInfo.TickRate;
            if (PeriodTicks < 0 || PeriodTicks >= PeriodLengthTicks) throw new ArgumentException($"There is no {from.Clock} seconds into period {from.Period}");

            var box = from.Box;
            _goals.AddRange(box.Goals);
            _penaltyEvents.AddRange(box.Penalties);
            _injuries.AddRange(box.Injuries);
            _events.AddRange(from.Events);
            foreach (var (t, line, side) in new[] { (Home, box.Home, from.Home), (Away, box.Away, from.Away) })
            {
                (t.Score, t.Shots, t.ShotAttempts, t.FaceoffWins) = (line.Goals, line.Shots, line.Attempts, line.Fow);
                (t.Pim, t.PpGoals, t.PpOpps) = (line.Pim, line.PpGoals, line.PpOpps);
                for (var i = 0; i < t.PeriodGoals.Length && i < line.PeriodGoals.Count; i++) t.PeriodGoals[i] = line.PeriodGoals[i];
                t.Penalties = box.Penalties.Count(p => p.TeamId == t.Setup.Id);
                foreach (var served in side.Penalties)
                {
                    var p = _players[IndexOf(served.PlayerId)];
                    var called = box.Penalties.LastOrDefault(e => e.PlayerId == served.PlayerId && e.Minutes == served.Minutes)?.Infraction;
                    t.Box.Add(new Penalty
                    {
                        Player = p.Index, Minutes = served.Minutes, TicksLeft = served.Left * CoreInfo.TickRate, Counts = true,
                        Infraction = (byte)Math.Max(0, Array.IndexOf(InfractionNames, called)),
                    });
                    PutInBox(p);
                }
                t.ForwardShiftLength = ShiftLength(false);
                t.DefenceShiftLength = ShiftLength(true);
            }
            foreach (var p in _players)
            {
                if (box.Skaters.TryGetValue(p.Id, out var s))
                {
                    (p.Goals, p.Assists, p.PlusMinus, p.Pim, p.Ppg, p.Ppa, p.Shg) = (s.G, s.A, s.Pm, s.Pim, s.Ppg, s.Ppa, s.Shg);
                    (p.ShotsOnGoal, p.Attempts, p.FaceoffsWon, p.FaceoffsLost, p.Hits, p.Blocks) = (s.Sog, s.Att, s.Fow, s.Fol, s.Hits, s.Blk);
                    p.IceTicks = (int)(s.Toi * CoreInfo.TickRate);
                }
                else if (box.Goalies.TryGetValue(p.Id, out var g))
                {
                    (p.ShotsAgainst, p.GoalsAgainst) = (g.Sa, g.Ga);
                    p.IceTicks = (int)(g.Toi * CoreInfo.TickRate);
                }
            }

            // Where the last thing that happened would have the puck dropped.
            var last = from.Events.LastOrDefault();
            Side? mine = last?.Side == "home" ? Side.Home : last?.Side == "away" ? Side.Away : (Side?)null;
            _faceoffSpot = mine is Side by && last!.Type == "penalty" ? EndDot(by, last.Y ?? 1)
                : mine is Side shot && last!.Type == "shot" ? EndDot(shot == Side.Home ? Side.Away : Side.Home, last.Y ?? 1)
                : RinkGeometry.CentreDot;
            StartFaceoff();
        }
    }
}
