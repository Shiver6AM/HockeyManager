using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Sim
{
    /// <summary>Turns a finished match into the MatchResult the server records, with the same box score a simmed game has.</summary>
    public static class ResultBuilder
    {
        public static MatchResult Build(Match m, string? inputHash = null)
        {
            if (!m.IsOver) throw new InvalidOperationException("The game isn't over");
            var s = m.Setup;
            var overtime = m.Period > s.Rules.Periods || m.ShootoutWinner.HasValue;
            var shootout = m.ShootoutWinner.HasValue;
            // Ice time counts the tick each whistle blew on, which the clock doesn't: nobody played longer than the game.
            var over = Math.Max(0, m.Period - 1 - s.Rules.Periods);
            var played = Math.Min(m.Period - 1, s.Rules.Periods) * s.Rules.PeriodSeconds + over * s.Rules.Overtime.PeriodSeconds + m.PeriodTicks / CoreInfo.TickRate;
            var box = new BoxScore
            {
                Home = TeamLine(m, m.Home),
                Away = TeamLine(m, m.Away),
                Overtime = overtime,
                Shootout = shootout,
                Goals = m.GoalEvents.ToList(),
                Penalties = m.PenaltyEvents.ToList(),
                Injuries = m.InjuryEvents.ToList(),
                Rosters = new Rosters
                {
                    Home = s.Home.Players.Select(p => p.Id).ToList(),
                    Away = s.Away.Players.Select(p => p.Id).ToList(),
                },
            };
            foreach (var p in m.Players.Where(p => !p.IsGoalie))
            {
                box.Skaters[p.Id] = new SkaterGameLine
                {
                    G = p.Goals,
                    A = p.Assists,
                    Pm = p.PlusMinus,
                    Pim = p.Pim,
                    Ppg = p.Ppg,
                    Ppa = p.Ppa,
                    Shg = p.Shg,
                    Sog = p.ShotsOnGoal,
                    Att = p.Attempts,
                    Fow = p.FaceoffsWon,
                    Fol = p.FaceoffsLost,
                    Hits = p.Hits,
                    Blk = p.Blocks,
                    Toi = Math.Min(played, p.IceTicks / CoreInfo.TickRate),
                };
            }
            var homeWon = m.Home.Score > m.Away.Score;
            foreach (var t in new[] { m.Home, m.Away })
            {
                var won = (t.Side == Side.Home) == homeWon;
                // One goalie all game, unless it was taken up from the sim, which may have changed him. The one who played the most has the decision.
                var main = m.Players[t.Goalie];
                foreach (var g in m.Players)
                    if (g.IsGoalie && g.Side == t.Side && g.IceTicks > main.IceTicks) main = g;
                foreach (var g in m.Players)
                {
                    if (!g.IsGoalie || g.Side != t.Side || (g.Index != t.Goalie && g.IceTicks == 0)) continue;
                    box.Goalies[g.Id] = new GoalieGameLine
                    {
                        Sa = g.ShotsAgainst,
                        Ga = g.GoalsAgainst,
                        Toi = Math.Min(played, g.IceTicks / CoreInfo.TickRate),
                        Decision = g != main ? null : won ? "W" : overtime && !s.Game.Playoff ? "OTL" : "L",
                    };
                }
            }
            box.Gwg = GameWinner(m, homeWon);
            box.Stars = Stars(m);
            return new MatchResult
            {
                MatchId = s.MatchId,
                Seed = s.Seed,
                Producer = new Producer { Name = "match-core", Version = CoreInfo.Version, InputHash = inputHash },
                Difficulty = s.Difficulty,
                ControlledSide = s.ControlledSide,
                People = s.People,
                HomeScore = m.Home.Score,
                AwayScore = m.Away.Score,
                Overtime = overtime,
                Shootout = shootout,
                Box = box,
                Events = Told(m),
            };
        }

        /// <summary>
        /// What happened, as a league keeps it. How a fight came out goes with the fight: leagues made before 0.45 know of no event for it,
        /// and turn down a result with something in it that they don't know.
        /// </summary>
        internal static List<PlayEvent> Told(Match m)
        {
            var all = new List<PlayEvent>();
            foreach (var e in m.Events)
            {
                var at = e.Type == "fight-over" ? all.FindLastIndex(x => x.Type == "fight") : -1;
                if (at < 0)
                {
                    if (e.Type != "fight-over") all.Add(e);
                    continue;
                }
                var name = m.Players.FirstOrDefault(p => p.Id == e.Player)?.Setup.LastName ?? "";
                var how = e.Side == null ? "even" : e.Text?.StartsWith("Wins", StringComparison.Ordinal) == true ? $"{name} puts him down" : $"{name} gets the better of it";
                var f = all[at];
                all[at] = new PlayEvent
                {
                    T = f.T, Period = f.Period, Clock = f.Clock, Type = f.Type, Side = f.Side, Player = f.Player, Other = f.Other, X = f.X, Y = f.Y, Text = $"{f.Text}; {how}",
                    HomeScore = f.HomeScore, AwayScore = f.AwayScore, HomeShots = f.HomeShots, AwayShots = f.AwayShots, Box = f.Box, Pulled = f.Pulled,
                };
            }
            return all;
        }

        private static TeamGameLine TeamLine(Match m, TeamState t) => new TeamGameLine
        {
            Goals = t.Score,
            Shots = t.Shots,
            Attempts = t.ShotAttempts,
            Hits = m.Players.Where(p => p.Side == t.Side).Sum(p => p.Hits),
            Blocks = m.Players.Where(p => p.Side == t.Side).Sum(p => p.Blocks),
            Fow = t.FaceoffWins,
            Pim = t.Pim,
            PpGoals = t.PpGoals,
            PpOpps = t.PpOpps,
            PeriodGoals = t.PeriodGoals.ToList(),
        };

        /// <summary>The winners' goal that put them one ahead of the losers' final total (none after a shootout).</summary>
        private static string? GameWinner(Match m, bool homeWon)
        {
            if (m.ShootoutWinner.HasValue) return null;
            var winner = homeWon ? m.Home : m.Away;
            var loserGoals = (homeWon ? m.Away : m.Home).Score;
            var theirs = m.GoalEvents.Where(g => g.TeamId == winner.Setup.Id).ToList();
            return theirs.Count > loserGoals ? theirs[loserGoals].Scorer : null;
        }

        /// <summary>Three stars: points first for skaters, saves and the win for goalies.</summary>
        private static List<string> Stars(Match m)
        {
            var homeWon = m.Home.Score > m.Away.Score;
            double Score(PlayerState p)
            {
                if (p.IsGoalie)
                {
                    if (p.IceTicks == 0) return -1;
                    var won = (p.Side == Side.Home) == homeWon;
                    return (p.ShotsAgainst - p.GoalsAgainst) * 0.12 - p.GoalsAgainst * 0.8 + (won ? 1.0 : 0);
                }
                return p.Goals * 3 + p.Assists * 2 + p.ShotsOnGoal * 0.15 + p.PlusMinus * 0.3;
            }
            return m.Players.Select(p => (p, score: Score(p))).OrderByDescending(x => x.score).ThenBy(x => x.p.Index)
                .Take(3).Select(x => x.p.Id).ToList();
        }
    }
}
