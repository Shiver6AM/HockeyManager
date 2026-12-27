using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What the player's team did in one of its games.</summary>
    public sealed class GameNote
    {
        /// <summary>Who scored, by last name, and how many.</summary>
        public List<(string Name, int Goals)> Scorers = new List<(string, int)>();
        /// <summary>Who was in goal, and how many he stopped. (Whoever played the most.)</summary>
        public string Goalie = "";
        public double Saves;

        internal static GameNote Of(League league, BoxScore box, string teamId, bool home)
        {
            string Last(string id) => league.Players.TryGet(id, out var p) ? p.LastName : HomePage.Named(league, id).Name;
            var note = new GameNote { Scorers = box.Goals.Where(g => g.TeamId == teamId).GroupBy(g => g.Scorer).Select(g => (Last(g.Key), g.Count())).OrderByDescending(g => g.Item2).ToList() };
            var ours = new HashSet<string>(home ? box.Rosters.Home : box.Rosters.Away);
            foreach (var g in box.Goalies.Entries().Where(g => ours.Contains(g.Key)).OrderByDescending(g => g.Value.Toi).Take(1)) (note.Goalie, note.Saves) = (Last(g.Key), g.Value.Sa - g.Value.Ga);
            return note;
        }
    }

    /// <summary>A series of the play-offs.</summary>
    public sealed class SeriesRow
    {
        public string Id = "";
        /// <summary>Null for the Final.</summary>
        public string? Conference;
        public double Round, HighWins, LowWins;
        public TeamInfo High = null!, Low = null!;
        /// <summary>Null while it's being played.</summary>
        public string? Winner;
        /// <summary>Those that have been played.</summary>
        public List<GameInfo> Games = new List<GameInfo>();
        public bool Has(string? teamId) => teamId != null && (High.Id == teamId || Low.Id == teamId);
    }

    /// <summary>The play-offs, round by round, each in bracket order.</summary>
    public sealed class BracketPage
    {
        public List<List<SeriesRow>> Rounds = new List<List<SeriesRow>>();
        public TeamInfo? Champion;
        /// <summary>They haven't begun: this is who would meet if the season ended now.</summary>
        public bool Expected;

        internal static BracketPage? Of(League league)
        {
            var po = league.Playoffs;
            if (po == null && (league.Phase != "regular-season" || league.Schedule.All(g => g.Result == null))) return null;
            var of = po ?? Bracket.Seed(league, Standings.Of(league), 0);
            TeamInfo Info(string id) => new TeamInfo(league.Teams[id]);
            return new BracketPage
            {
                Expected = po == null,
                Champion = string.IsNullOrEmpty(of.Champion) ? null : Info(of.Champion!),
                Rounds = of.Rounds.Select(round => round.Select(s => new SeriesRow
                {
                    Id = s.Id, Conference = s.Conference, Round = s.Round, High = Info(s.High), Low = Info(s.Low), HighWins = s.HighWins, LowWins = s.LowWins, Winner = string.IsNullOrEmpty(s.Winner) ? null : s.Winner,
                    Games = s.Games.Where(g => g.Result != null).Select(g => GameInfo.Of(league, g)).ToList(),
                }).ToList()).ToList(),
            };
        }
    }

    /// <summary>The season's games and dates. The twin of data.calendar and data.playoffs on the website.</summary>
    public sealed class SchedulePage
    {
        public double Season, Today, LastDay;
        /// <summary>Every game of the season, and those of the play-offs that have been played or are on today, in order.</summary>
        public List<GameInfo> Games = new List<GameInfo>();
        public List<RecordInfo> Table = new List<RecordInfo>();
        /// <summary>What's still to come this season.</summary>
        public List<(double Day, string What)> Dates = new List<(double, string)>();
        /// <summary>Every date that matters, those that have been as well: the day, what it is, and "season", "deadline" or "playoffs".</summary>
        public List<(double Day, string What, string Kind)> KeyDates = new List<(double, string, string)>();
        /// <summary>And what comes after the Final, in order.</summary>
        public List<SummerStep> Summer = new List<SummerStep>();
        public BracketPage? Playoffs;
        /// <summary>The games that can be watched: today's.</summary>
        public List<double> Watchable = new List<double>();
        /// <summary>Those of them that have a result already, from a simcast or the ice.</summary>
        public List<double> Simmed = new List<double>();
        /// <summary>By game, what the player's team did in it.</summary>
        public Dictionary<double, GameNote> Notes = new Dictionary<double, GameNote>();
        /// <summary>Who's likely to be in goal for it next.</summary>
        public string? Starter;

        internal static SchedulePage Of(League league, Team? viewer, Func<ScheduledGame, GameNote?> note) => Memo.Within(() =>
        {
            var on = league.Phase == "offseason" ? new List<ScheduledGame>() : LeagueYear.Upcoming(league);
            var all = GameInfo.All(league).Concat(on.Where(g => g.SeriesId != null)).OrderBy(g => g.Day).ThenBy(g => g.Id).ToList();
            var page = new SchedulePage
            {
                Season = league.Season, Today = league.Day, LastDay = GameDay.LastDay(league), Games = all.Select(g => GameInfo.Of(league, g)).ToList(), Table = RecordInfo.Table(league),
                Dates = Calendar.Ahead(league), Playoffs = BracketPage.Of(league), Watchable = on.Select(g => g.Id).ToList(), Simmed = on.Where(g => PlayedGames.Kept(league, g.Id) != null).Select(g => g.Id).ToList(),
                KeyDates = Key(league), Summer = SummerPage.Of(league, null).Steps,
            };
            if (viewer == null) return page;
            foreach (var g in all.Where(g => g.Result != null && (g.Home == viewer.Id || g.Away == viewer.Id)))
                if (note(g) is { } said) page.Notes[g.Id] = said;
            page.Starter = viewer.Lines.Goalies.Where(league.Players.Has).Select(id => league.Players[id]).FirstOrDefault(p => p.Injury == null)?.LastName;
            return page;
        });

        private static List<(double, string, string)> Key(League league)
        {
            var (last, deadline) = (GameDay.LastDay(league), Trades.Deadline(league));
            var all = new List<(double Day, string, string)> { (0, "Opening night", "season"), (deadline - 7, "A week to the trade deadline", "deadline"), (deadline, "Trade deadline", "deadline"), (last, "Regular season ends", "season") };
            if (!(league.Playoffs is { } po)) all.Add((last + 2, "Playoffs begin", "playoffs"));
            else
                for (var i = 0; i < po.Rounds.Count; i++)
                {
                    var days = po.Rounds[i].SelectMany(s => s.Games).Select(g => g.Day).ToList();
                    if (i == po.Rounds.Count - 1) days.Add(po.RoundStartDay);
                    if (days.Count > 0) all.Add((days.Min(), i < 3 ? $"{new[] { "First round", "Second round", "Conference finals" }[i]} begin{(i == 2 ? "" : "s")}" : "The Final begins", "playoffs"));
                }
            return all.Where(d => d.Day >= 0).OrderBy(d => d.Day).ToList();
        }
    }
}
