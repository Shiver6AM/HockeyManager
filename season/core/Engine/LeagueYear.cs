using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What happened while days were played.</summary>
    public sealed class Advance
    {
        public double FromDay, ToDay;
        public List<ScheduledGame> Games = new List<ScheduledGame>();
        /// <summary>Phases that began: "playoffs", "offseason".</summary>
        public List<string> PhaseChanges = new List<string>();
    }

    /// <summary>
    /// The calendar, from opening night to the last game of the final. The twin of sim-core's league.ts; <see cref="GameDay"/>
    /// has the games themselves and <see cref="Offseason"/> the summer.
    /// </summary>
    public static class LeagueYear
    {
        /// <summary>Play the next days, or as many as there are before the off-season. The same however many are played at a time.</summary>
        public static Advance Days(League league, double days)
        {
            var result = new Advance { FromDay = league.Day };
            for (var i = 0; i < days && league.Phase != "offseason"; i++)
            {
                var before = league.Phase;
                result.Games.AddRange(Day(league));
                if (league.Phase != before) result.PhaseChanges.Add(league.Phase);
            }
            result.ToDay = league.Day;
            return result;
        }

        /// <summary>The rest of the regular season.</summary>
        public static Advance ToPlayoffs(League league)
        {
            var result = new Advance { FromDay = league.Day };
            while (league.Phase == "regular-season")
            {
                var day = Days(league, 1);
                result.Games.AddRange(day.Games);
                result.PhaseChanges.AddRange(day.PhaseChanges);
            }
            result.ToDay = league.Day;
            return result;
        }

        /// <summary>Up to the day of the trade deadline (trades are still allowed on it).</summary>
        public static Advance ToDeadline(League league)
        {
            if (league.Phase != "regular-season") throw new InvalidOperationException("The trade deadline is during the regular season");
            var deadline = Trades.Deadline(league);
            if (league.Day >= deadline) throw new InvalidOperationException(league.Day == deadline ? "It is already deadline day" : "The trade deadline has passed");
            return Days(league, deadline - league.Day);
        }

        /// <summary>The rest of the season, play-offs included.</summary>
        public static Advance ToEndOfSeason(League league) => Days(league, 10_000);

        // ---- What a league needs before a day can be played ----

        /// <summary>Whatever a league is missing: staff, finances, coaches, farm teams, scouts, the draft class, traits.</summary>
        public static void Ensure(League league, bool farm = true)
        {
            var teams = league.Teams.Values();
            if (teams.Any(t => t.Staff == null)) Staff.Init(league);
            if (teams.Any(t => t.Finances == null)) Finances.Init(league);
            if (teams.Any(t => t.SkillsCoaches == null || t.GoalieCoach == null)) Skills.Init(league);
            // (Not while a fantasy draft is still filling rosters: farms are stocked after it.)
            if (farm && !(league.Fantasy != null && league.Fantasy.Done != true) && teams.Any(t => t.FarmStocked != true)) LeagueMaker.StockFarms(league);
            if (teams.Any(t => t.Scouts == null)) Scouting.Init(league);
            Drafts.EnsureClass(league);
            // Traits are worked out for new players, and for everyone once a season.
            foreach (var p in league.Players.Values())
            {
                p.AltPos ??= Positions.Alternatives(league, p);
                if (p.TraitsSeason == league.Season) continue;
                Traits.Refresh(p);
                p.TraitsSeason = league.Season;
            }
            Staff.RefillPool(league);
            league.NewsState ??= new LeagueNewsState { TxCursor = league.Transactions.Count, NextId = 1 };
        }

        // ---- One day ----

        private static List<ScheduledGame> Day(League league)
        {
            Ensure(league);
            var played = Play(league);
            // (A game that was watched ahead is used on its own day, or not at all.)
            league.Presimmed?.RemoveAll(x => x.Season != league.Season || x.Day < league.Day);
            if (league.Presimmed?.Count == 0) league.Presimmed = null;
            News.FromTransactions(league);
            return played;
        }

        private static List<ScheduledGame> Play(League league)
        {
            if (league.Day > 0)
            {
                var back = GameDay.HealInjuries(league);
                // Yesterday's waiver placements are claimed or clear.
                Waivers.Process(league);
                // Players back from injury take their spots, and the call-ups who covered for them go back down.
                foreach (var t in league.Teams.Values())
                {
                    Farm.ReturnCallUps(league, t, back.Where(p => p.TeamId == t.Id && p.Farm != true).ToList());
                    Farm.Balance(league, t);
                }
            }
            var yesterday = GameDay.TeamsPlayingOn(league, league.Day - 1);
            var played = new List<ScheduledGame>();
            if (league.Phase == "regular-season")
            {
                Trades.AiDay(league);
                foreach (var g in league.Schedule)
                {
                    if (g.Day != league.Day || g.Result != null) continue;
                    PlayGame(league, g, false, yesterday);
                    played.Add(g);
                }
                Skills.TrainingDay(league);
                Development.Day(league, GameDay.LastDay(league) + 1);
                Prospects.GameDay(league);
                Scouting.Day(league);
                if (league.Day % 7 == 6)
                    foreach (var t in league.Teams.Values()) Rosters.AiMoves(league, t);
                league.Day++;
                Scouting.ApplyPlans(league);
                var deadline = Trades.Deadline(league);
                if (league.Day == deadline) News.Add(league, "trade", "It’s trade deadline day: deals must be done before the next game day.");
                else if (league.Day == deadline - 7) News.Add(league, "trade", "One week to the trade deadline. Contenders are shopping.");
                else if (league.Day == deadline + 1) News.Add(league, "trade", "The trade deadline has passed. Rosters are set for the stretch run.");
                AiOffers.Day(league); // AI teams call managers, and offers that ran out of time are withdrawn
                if (league.Day > GameDay.LastDay(league)) StartPlayoffs(league);
                else if (league.Trades != null) Trades.InvalidateStale(league);
                DraftRankings.Publish(league);
            }
            else if (league.Phase == "playoffs" && league.Playoffs != null)
            {
                played.AddRange(PlayoffDay(league, yesterday));
                Skills.TrainingDay(league);
                Scouting.Day(league);
                league.Day++;
                Scouting.ApplyPlans(league);
            }
            return played;
        }

        private static void PlayGame(League league, ScheduledGame g, bool playoff, HashSet<string> yesterday)
        {
            var before = new Dictionary<string, (double, double)>();
            var r = Careers.AsTonight(league, g, playoff, () => GameDay.Play(league, g, playoff, yesterday, before), true);
            var homeWon = r.HomeScore > r.AwayScore;
            Finances.BookGame(league, league.Teams[g.Home], league.Teams[g.Away], homeWon ? 2 : r.Overtime ? 1 : 0, homeWon ? r.Overtime ? 1 : 0 : 2, playoff);
            News.OfGame(league, g, r.Box!, playoff, before);
        }

        // ---- Play-offs ----

        private static void StartPlayoffs(League league)
        {
            Waivers.Process(league, true);
            var table = Standings.Of(league);
            league.Awards = SeasonAwards.RegularSeason(league, table);
            foreach (var x in league.Awards.Entries())
            {
                var w = x.Value;
                var player = !string.IsNullOrEmpty(w.PlayerId) ? w.PlayerId : null;
                var who = player != null && league.Players.TryGet(player, out var p) ? Signings.Name(p) : league.Teams[w.TeamId].City;
                News.Add(league, "award", $"{who} wins the {x.Key} ({w.Note})", new List<string> { w.TeamId }, player != null ? new List<string> { player } : null);
            }
            // A rest day after the regular season.
            league.Playoffs = Bracket.Seed(league, table, league.Day + 1);
            league.Phase = "playoffs";
        }

        private static ScheduledGame NextGame(PlayoffSeries s, int index, double day)
        {
            var k = s.Games.Count + 1;
            var highHome = Bracket.HomePattern[k - 1];
            return new ScheduledGame { Id = 100_000 + s.Round * 1000 + index * 10 + k, Day = day, Home = highHome ? s.High : s.Low, Away = highHome ? s.Low : s.High, SeriesId = s.Id, GameNumber = k };
        }

        /// <summary>Is there a round of play-off games today? They're every other day.</summary>
        private static bool PlayoffGamesToday(League league)
        {
            var offset = league.Day - league.Playoffs!.RoundStartDay;
            return offset >= 0 && offset % 2 == 0;
        }

        /// <summary>The games the next day will play, which can be watched.</summary>
        public static List<ScheduledGame> Upcoming(League league)
        {
            if (league.Phase == "regular-season") return league.Schedule.Where(g => g.Day == league.Day && g.Result == null).ToList();
            var games = new List<ScheduledGame>();
            if (league.Phase != "playoffs" || league.Playoffs == null || !PlayoffGamesToday(league)) return games;
            var round = Bracket.CurrentRound(league.Playoffs);
            for (var i = 0; i < round.Count; i++)
                if (string.IsNullOrEmpty(round[i].Winner)) games.Add(NextGame(round[i], i, league.Day));
            return games;
        }

        /// <summary>
        /// Play one of the next day's games now, with its play-by-play, and keep the result so the day uses it. Watched once, it
        /// stays played.
        /// </summary>
        public static (ScheduledGame Game, GameSummary Result, List<PlayEvent> Events) Presim(League league, double gameId)
        {
            var g = Upcoming(league).Find(x => x.Id == gameId) ?? throw new InvalidOperationException("That game is not on the next game day");
            bool Today(PresimmedGame x) => x.Season == league.Season && x.Day == league.Day;
            var done = league.Presimmed?.Find(x => x.GameId == g.Id && Today(x));
            if (done != null) return (g, done.Result, done.Events ?? new List<PlayEvent>());
            var yesterday = GameDay.TeamsPlayingOn(league, league.Day - 1);
            Team home = league.Teams[g.Home], away = league.Teams[g.Away];
            var events = new List<PlayEvent>();
            Rosters.PrepareForGame(league, home);
            Rosters.PrepareForGame(league, away);
            var result = GameSim.Play(league, home, away, GameDay.Seed(league, g.Id), league.Phase == "playoffs", yesterday.Contains(g.Home), yesterday.Contains(g.Away), events);
            var kept = league.Presimmed?.Where(Today).ToList() ?? new List<PresimmedGame>();
            kept.Add(new PresimmedGame { Season = league.Season, Day = league.Day, GameId = g.Id, Result = result, Events = events });
            league.Presimmed = kept;
            return (g, result, events);
        }

        private static List<ScheduledGame> PlayoffDay(League league, HashSet<string> yesterday)
        {
            var played = new List<ScheduledGame>();
            if (!PlayoffGamesToday(league)) return played;
            var po = league.Playoffs!;
            var round = Bracket.CurrentRound(po);
            for (var i = 0; i < round.Count; i++)
            {
                var s = round[i];
                if (!string.IsNullOrEmpty(s.Winner)) continue;
                var g = NextGame(s, i, league.Day);
                PlayGame(league, g, true, yesterday);
                s.Games.Add(g);
                if ((g.Result!.HomeScore > g.Result.AwayScore ? g.Home : g.Away) == s.High) s.HighWins++;
                else s.LowWins++;
                if (s.HighWins == Bracket.WinsNeeded) s.Winner = s.High;
                if (s.LowWins == Bracket.WinsNeeded) s.Winner = s.Low;
                if (!string.IsNullOrEmpty(s.Winner) && s.Round < 4)
                {
                    var loser = s.Winner == s.High ? s.Low : s.High;
                    News.Add(league, "playoffs", $"{league.Teams[s.Winner!].City} eliminate {league.Teams[loser].City} in {s.Games.Count}{(s.Winner == s.Low ? " (upset!)" : "")}", new List<string> { s.Winner!, loser });
                }
                played.Add(g);
            }
            if (round.Any(s => string.IsNullOrEmpty(s.Winner))) return played;
            var next = Bracket.NextRound(po, Standings.Of(league));
            if (next != null)
            {
                po.Rounds.Add(next);
                po.RoundStartDay = league.Day + 2; // a rest day between rounds
            }
            else Finish(league, po);
            return played;
        }

        private static void Finish(League league, Playoffs po)
        {
            var final = Bracket.CurrentRound(po)[0];
            var champion = po.Champion = final.Winner!;
            var runnerUp = champion == final.High ? final.Low : final.High;
            var mvp = SeasonAwards.PlayoffMvp(league, champion, runnerUp);
            if (mvp != null) league.Awards["Conn Smythe Trophy"] = mvp;
            var record = new SeasonRecord { Season = league.Season, Champion = champion, RunnerUp = runnerUp };
            foreach (var x in league.Awards.Entries()) record.Awards[x.Key] = x.Value;
            league.History.Add(record);
            var team = league.Teams[champion];
            News.Add(league, "playoffs", $"{team.City} {team.Name} win the championship, beating {league.Teams[runnerUp].City} {(final.HighWins == 4 && final.LowWins == 0 ? "in a sweep" : $"in {final.Games.Count} games")}", new List<string> { champion, runnerUp });
            if (mvp != null) News.Add(league, "award", $"Conn Smythe Trophy: {Signings.Name(league.Players[mvp.PlayerId!])} ({mvp.Note})", new List<string> { mvp.TeamId }, new List<string> { mvp.PlayerId! });
            var reviews = Finances.OwnerReviews(league, Standings.Of(league));
            foreach (var t in league.Teams.Values())
                if (t.Controller.Kind == "human") News.Add(league, "owner", $"{t.City} owner: {reviews[t.Id]}", new List<string> { t.Id });
            // The season can be looked over until the league moves on (see Offseason.Step).
            league.Phase = "offseason";
            league.Offseason = null;
        }
    }
}
