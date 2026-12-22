using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// A calendar day's games and what they do to the players: the twin of that part of sim-core's league.ts. (The rest of a
    /// day, from trades to news, comes with stage S3.)
    /// </summary>
    public static class GameDay
    {
        /// <summary>A game's seed depends only on the league's, the season and the game.</summary>
        public static double Seed(League league, double gameId) => Rng.DeriveSeed(league.Seed, $"{Js.Text(league.Season)}:game:{Js.Text(gameId)}");

        public static double LastDay(League league)
        {
            double last = 0;
            foreach (var g in league.Schedule) last = Math.Max(last, g.Day);
            return last;
        }

        public static HashSet<string> TeamsPlayingOn(League league, double day)
        {
            var teams = new HashSet<string>();
            var games = league.Schedule.AsEnumerable();
            if (league.Playoffs != null) games = games.Concat(league.Playoffs.Rounds.SelectMany(r => r).SelectMany(s => s.Games));
            foreach (var g in games)
            {
                if (g.Day != day) continue;
                teams.Add(g.Home);
                teams.Add(g.Away);
            }
            return teams;
        }

        /// <summary>Heal a day. Returns who's back.</summary>
        public static List<Player> HealInjuries(League league)
        {
            var back = new List<Player>();
            foreach (var p in league.Players.Values())
            {
                if (p.Injury == null) continue;
                p.Injury.DaysLeft--;
                if (p.Injury.DaysLeft > 0) continue;
                if (!string.IsNullOrEmpty(p.TeamId)) Log(league, "return", p.TeamId!, p.Id, $"{p.FirstName} {p.LastName} returns from injury ({p.Injury.Type})");
                p.Injury = null;
                back.Add(p);
            }
            return back;
        }

        private static void Log(League league, string type, string teamId, string playerId, string note) =>
            league.Transactions.Add(new Transaction { Day = league.Day, Season = league.Season, Type = type, TeamId = teamId, PlayerId = playerId, Note = note });

        private static void ApplyInjuries(League league, GameSummary res)
        {
            foreach (var inj in res.Box!.Injuries)
            {
                var p = league.Players[inj.PlayerId];
                // A good training staff gets players back sooner.
                inj.Days = Math.Max(1, Js.Round(inj.Days * StaffEffects.InjuryLength(league, inj.TeamId)));
                p.Injury = new Injury { Type = inj.Type, Severity = inj.Severity, DaysLeft = inj.Days, SinceDay = league.Day };
                var log = p.InjuryLog ??= new List<PastInjury>();
                log.Add(new PastInjury { Season = league.Season, Day = league.Day, Type = inj.Type, Severity = inj.Severity, Days = inj.Days });
                if (log.Count > 60) log.RemoveRange(0, log.Count - 60);
                Log(league, "injury", inj.TeamId, p.Id, $"{p.FirstName} {p.LastName}: {inj.Type} ({inj.Severity}, ~{Js.Text(inj.Days)} days)");
            }
        }

        /// <summary>The part of a team's box-score line kept with the result.</summary>
        public static TeamGameTotals Totals(TeamGameLine t) => new TeamGameTotals { Sog = t.Shots, Ppg = t.PpGoals, Ppo = t.PpOpps, Pim = t.Pim, Fow = t.Fow };

        /// <summary>Lineups, the game itself and everything it does to the players: chemistry, stats, injuries. The result is kept with the game.</summary>
        public static GameSummary Play(League league, ScheduledGame g, bool playoff, HashSet<string> playedYesterday)
        {
            var home = league.Teams[g.Home];
            var away = league.Teams[g.Away];
            Rosters.PrepareForGame(league, home);
            Rosters.PrepareForGame(league, away);
            // A game that was watched already happened: use that result.
            var pre = league.Presimmed?.Find(x => x.GameId == g.Id && x.Season == league.Season && x.Day == league.Day);
            var res = pre?.Result ?? GameSim.Play(league, home, away, Seed(league, g.Id), playoff, playedYesterday.Contains(g.Home), playedYesterday.Contains(g.Away));
            if (pre != null) league.Presimmed!.Remove(pre);
            res.Teams = new GameSummaryTeams { Home = Totals(res.Box!.Home), Away = Totals(res.Box.Away) };
            g.Result = res;
            Chemistry.Record(home);
            Chemistry.Record(away);
            if (playoff) RecordStats(league, res.Box, league.PlayoffSkaterStats, league.PlayoffGoalieStats);
            else RecordStats(league, res.Box, league.SkaterStats, league.GoalieStats);
            ApplyInjuries(league, res);
            return res;
        }

        private static void RecordStats(League league, BoxScore b, JsMap<SkaterSeasonStats> skaters, JsMap<GoalieSeasonStats> goalies)
        {
            foreach (var x in b.Skaters.Entries())
            {
                var l = x.Value;
                if (!skaters.TryGet(x.Key, out var s)) skaters[x.Key] = s = new SkaterSeasonStats();
                s.Gp++;
                s.G += l.G;
                s.A += l.A;
                s.Pm += l.Pm;
                s.Pim += l.Pim;
                s.Sog += l.Sog;
                s.Att += l.Att;
                s.Ppg += l.Ppg;
                s.Ppa += l.Ppa;
                s.Shg += l.Shg;
                s.Hits += l.Hits;
                s.Blk += l.Blk;
                s.Fow += l.Fow;
                s.Fol += l.Fol;
                s.Toi += l.Toi;
                if (b.Gwg == x.Key) s.Gwg++;
            }
            var lines = b.Goalies.Entries();
            foreach (var x in lines)
            {
                var l = x.Value;
                if (l.Toi == 0 && l.Sa == 0) continue;
                if (!goalies.TryGet(x.Key, out var s)) goalies[x.Key] = s = new GoalieSeasonStats();
                s.Gp++;
                s.Sa += l.Sa;
                s.Ga += l.Ga;
                s.Toi += l.Toi;
                if (l.Decision == "W") s.W++;
                if (l.Decision == "L") s.L++;
                if (l.Decision == "OTL") s.Otl++;
            }
            string TeamOf(string id) => league.Players[id].TeamId!;
            // A shutout: one goalie played the whole game and allowed nothing.
            foreach (var x in lines)
            {
                if (!goalies.TryGet(x.Key, out var s)) continue;
                var alone = !lines.Any(y => y.Key != x.Key && TeamOf(y.Key) == TeamOf(x.Key));
                if (x.Value.Ga == 0 && x.Value.Decision == "W" && alone && !b.Shootout) s.So++;
            }
            // The starter is the one who went in first: a reliever is added later.
            var seen = new HashSet<string>();
            foreach (var x in lines)
                if (seen.Add(TeamOf(x.Key)) && goalies.TryGet(x.Key, out var s)) s.Gs++;
        }
    }

    /// <summary>What a team's staff is worth. Part of sim-core's staff.ts; the rest comes with stage S3.</summary>
    public static class StaffEffects
    {
        /// <summary>40 to 95; 65, which is neutral, for nobody.</summary>
        private static double Rating(League league, string? teamId, string role)
        {
            if (string.IsNullOrEmpty(teamId) || !league.Teams.TryGet(teamId!, out var team) || team.Staff == null || !team.Staff.TryGet(role, out var s) || s == null || s.Rating == 0) return 65;
            return s.Rating;
        }

        /// <summary>How long injuries last: 1.17 to 0.8 times as long.</summary>
        public static double InjuryLength(League league, string? teamId) => 1 - (Rating(league, teamId, "trainer") - 65) / 30 * 0.2;

        /// <summary>How fast young players grow: 0.92 to 1.1 times.</summary>
        public static double Development(League league, string? teamId) => 1 + (Rating(league, teamId, "coach") - 65) / 30 * 0.1;
    }
}
