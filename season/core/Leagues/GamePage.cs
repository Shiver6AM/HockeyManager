using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A goal, as the score sheet has it.</summary>
    public sealed class GoalInfo
    {
        /// <summary>The period, and how many seconds into it.</summary>
        public double Period, Time;
        public string TeamId = "";
        public PlayerRef Scorer = null!;
        public List<PlayerRef> Assists = new List<PlayerRef>();
        /// <summary>"EV", "PP", "SH" or "EN" (into an empty net).</summary>
        public string Strength = "";
        /// <summary>The one that won it.</summary>
        public bool Winner;
    }

    public sealed class PenaltyInfo
    {
        public double Period, Time, Minutes;
        public string TeamId = "", What = "";
        public PlayerRef Player = null!;
    }

    /// <summary>A man's game.</summary>
    public sealed class GameRow
    {
        public PlayerRef Player = null!;
        public double G, A, Pm, Pim, Sog, Hits, Blk, Fow, Fol, Toi;
        /// <summary>A goalie's: shots against, and goals.</summary>
        public double Sa, Ga;
        /// <summary>"W", "L" or "OTL", for the goalie who has it.</summary>
        public string Decision = "";
        public double P => G + A;
        public double? SavePct => Sa > 0 ? 1 - Ga / Sa : (double?)null;
        public double? Average => Toi > 0 ? Ga * 3600 / Toi : (double?)null;
    }

    public sealed class GameTeam
    {
        public TeamInfo Team = null!;
        public RecordInfo Record = null!;
        public double Goals, Shots, Attempts, Hits, Blocks, Pim, PpGoals, PpChances, Faceoffs;
        /// <summary>Forwards first, then the defense, each by ice time.</summary>
        public List<GameRow> Skaters = new List<GameRow>(), Goalies = new List<GameRow>();
        /// <summary>For a game still to come: who to look out for.</summary>
        public SideInfo? Side;
        /// <summary>For a game still to come: its last ones, the latest last.</summary>
        public List<GameInfo> Recent = new List<GameInfo>();
        /// <summary>And how its season has gone.</summary>
        public TeamStatsRow? Season;
    }

    /// <summary>A game: how it went, or who's playing. The twin of data.boxScore on the website.</summary>
    public sealed class GamePage
    {
        public GameInfo Game = null!;
        public double Season;
        public GameTeam Home = null!, Away = null!;
        /// <summary>Whether what follows is on record. (It isn't for a game played before the league came to this computer.)</summary>
        public bool Kept;
        public List<GoalInfo> Goals = new List<GoalInfo>();
        public List<PenaltyInfo> Penalties = new List<PenaltyInfo>();
        public List<(PlayerRef Player, string TeamId, string What, double Days)> Hurt = new List<(PlayerRef, string, string, double)>();
        /// <summary>The three stars, and what each of them did.</summary>
        public List<(PlayerInfo Player, string Did)> Stars = new List<(PlayerInfo, string)>();
        /// <summary>The other games these two have this season.</summary>
        public List<GameInfo> Meetings = new List<GameInfo>();
        /// <summary>In the play-offs: the series it's in.</summary>
        public SeriesRow? Series;
        /// <summary>It's on today and can be watched.</summary>
        public bool CanWatch;
        /// <summary>It has a result already, which its simcast shows.</summary>
        public bool Simmed;
        /// <summary>The game before and after it: of the player's team if it's one of theirs, or else that day's.</summary>
        public double? Before, After;

        internal static GamePage? Of(League league, double id, Team? viewer, Func<ScheduledGame, BoxScore?> read) => Memo.Within<GamePage?>(() =>
        {
            var on = league.Phase == "offseason" ? new List<ScheduledGame>() : LeagueYear.Upcoming(league);
            var all = GameInfo.All(league).Concat(on.Where(g => g.SeriesId != null)).OrderBy(g => g.Day).ThenBy(g => g.Id).ToList();
            if (all.Find(g => g.Id == id) is not ScheduledGame of) return null;
            var table = RecordInfo.Table(league);
            var page = new GamePage
            {
                Game = GameInfo.Of(league, of), Season = league.Season, CanWatch = on.Any(g => g.Id == id), Simmed = PlayedGames.Kept(league, id) != null,
                Meetings = all.Where(g => g.Id != id && (g.Home == of.Home && g.Away == of.Away || g.Home == of.Away && g.Away == of.Home)).Select(g => GameInfo.Of(league, g)).ToList(),
                Series = BracketPage.Of(league) is { Expected: false } b ? b.Rounds.SelectMany(r => r).FirstOrDefault(s => s.Id == of.SeriesId) : null,
            };
            bool Ours(ScheduledGame g) => viewer != null && (g.Home == viewer.Id || g.Away == viewer.Id);
            var beside = Ours(of) ? all.Where(Ours).ToList() : all.Where(g => g.Day == of.Day).ToList();
            var at = beside.FindIndex(g => g.Id == id);
            if (at > 0) page.Before = beside[at - 1].Id;
            if (at + 1 < beside.Count) page.After = beside[at + 1].Id;

            var box = of.Result == null ? null : of.Result.Box ?? read(of);
            page.Kept = box != null;
            GameTeam Team(string teamId, bool home)
            {
                var t = new GameTeam { Team = new TeamInfo(league.Teams[teamId]), Record = table.Find(r => r.Team.Id == teamId)! };
                if (of.Result == null)
                {
                    t.Side = SideInfo.Of(league, league.Teams[teamId], viewer);
                    t.Season = TeamStatsRow.All(league).Find(s => s.Record.Team.Id == teamId);
                    t.Recent = all.Where(g => g.Result != null && (g.Home == teamId || g.Away == teamId)).Reverse().Take(5).Reverse().Select(g => GameInfo.Of(league, g)).ToList();
                    return t;
                }
                t.Goals = home ? of.Result.HomeScore : of.Result.AwayScore;
                if (box == null) return t;
                var l = home ? box.Home : box.Away;
                (t.Shots, t.Attempts, t.Hits, t.Blocks, t.Pim, t.PpGoals, t.PpChances, t.Faceoffs) = (l.Shots, l.Attempts, l.Hits, l.Blocks, l.Pim, l.PpGoals, l.PpOpps, l.Fow);
                var dressed = new HashSet<string>(home ? box.Rosters.Home : box.Rosters.Away);
                t.Skaters = box.Skaters.Entries().Where(x => dressed.Contains(x.Key)).Select(x => new GameRow
                {
                    Player = HomePage.Named(league, x.Key), G = x.Value.G, A = x.Value.A, Pm = x.Value.Pm, Pim = x.Value.Pim, Sog = x.Value.Sog, Hits = x.Value.Hits, Blk = x.Value.Blk, Fow = x.Value.Fow, Fol = x.Value.Fol, Toi = x.Value.Toi,
                }).OrderBy(x => x.Player.Pos == "D").ThenByDescending(x => x.Toi).ToList();
                t.Goalies = box.Goalies.Entries().Where(x => dressed.Contains(x.Key) && x.Value.Toi > 0).Select(x => new GameRow { Player = HomePage.Named(league, x.Key), Sa = x.Value.Sa, Ga = x.Value.Ga, Toi = x.Value.Toi, Decision = x.Value.Decision ?? "" }).OrderByDescending(x => x.Toi).ToList();
                return t;
            }
            (page.Home, page.Away) = (Team(of.Home, true), Team(of.Away, false));
            if (box == null) return page;

            var won = of.Result!.HomeScore > of.Result.AwayScore ? of.Home : of.Away;
            page.Goals = box.Goals.Select(g => new GoalInfo { Period = g.Period, Time = g.Time, TeamId = g.TeamId, Scorer = HomePage.Named(league, g.Scorer), Assists = g.Assists.Select(a => HomePage.Named(league, a)).ToList(), Strength = g.Strength }).ToList();
            // (He may have had more than one: it's the goal that put them one past what the others ended with.)
            if (!of.Result.Shootout && page.Goals.Where(g => g.TeamId == won).Skip((int)Math.Min(of.Result.HomeScore, of.Result.AwayScore)).FirstOrDefault() is { } winner) winner.Winner = true;
            page.Penalties = box.Penalties.Select(p => new PenaltyInfo { Period = p.Period, Time = p.Time, Minutes = p.Minutes, TeamId = p.TeamId, What = p.Infraction, Player = HomePage.Named(league, p.PlayerId) }).ToList();
            page.Hurt = box.Injuries.Select(x => (HomePage.Named(league, x.PlayerId), x.TeamId, x.Type, x.Days)).ToList();
            foreach (var star in box.Stars.Where(league.Players.Has)) page.Stars.Add((PlayerInfo.Of(league, league.Players[star], viewer), Did(box, star)));
            return page;
        });

        /// <summary>"2 goals, 1 assist", "31 saves".</summary>
        private static string Did(BoxScore box, string id)
        {
            static string N(double n, string what) => $"{Js.Text(n)} {what}{(n == 1 ? "" : "s")}";
            if (box.Goalies.TryGet(id, out var g) && g.Toi > 0) return g.Ga == 0 ? $"{N(g.Sa, "save")}, shutout" : N(g.Sa - g.Ga, "save");
            if (!box.Skaters.TryGet(id, out var s)) return "";
            var did = new List<string>();
            if (s.G > 0) did.Add(N(s.G, "goal"));
            if (s.A > 0) did.Add(N(s.A, "assist"));
            if (did.Count == 0) did.Add(s.Blk > s.Hits ? N(s.Blk, "block") : N(s.Hits, "hit"));
            return string.Join(", ", did);
        }
    }

    /// <summary>A play of a game being watched.</summary>
    public sealed class PlayRow
    {
        /// <summary>The period, seconds into it, and seconds since the opening faceoff.</summary>
        public double Period, Clock, T;
        /// <summary>"goal", "shot", "miss", "block", "penalty", "hit", "fight", "period-start", "period-end", "final"...</summary>
        public string Kind = "", Text = "";
        /// <summary>Whose play it is. Null for the start of a period, and such.</summary>
        public bool? Home;
        /// <summary>Who did it, who it was done to (or who stopped it), and who helped.</summary>
        public string? By, To;
        public List<string> Helped = new List<string>();
        public double Minutes;
        /// <summary>Where a shot was taken, in feet from center ice: x toward the far goal, y across.</summary>
        public double? X, Y;
        public double HomeScore, AwayScore, HomeShots, AwayShots;
        /// <summary>Seconds each man in the box has left.</summary>
        public List<double> HomeBox = new List<double>(), AwayBox = new List<double>();
        /// <summary>The side playing without its goalie.</summary>
        public bool? HomePulled;
    }

    /// <summary>
    /// A simcast on the website, the same for everybody who's watching: where it is and how fast it goes is up to whoever started it
    /// (or the commissioner). <see cref="WatchedGame.Plays"/> has only what has been shown so far (<see cref="ILeague.WatchOn"/>).
    /// </summary>
    public sealed class SharedWatch
    {
        internal string Sid = "";
        public string Host = "";
        /// <summary>Everybody who's watching, the player too.</summary>
        public List<string> Watching = new List<string>();
        /// <summary>Seconds into it, intermissions among them; seconds of it in one of ours; and how much of it has been shown, 0 to 1.</summary>
        public double At, Pace, Shown;
        /// <summary>1, 2, 4, 10 or 30.</summary>
        public double Speed;
        public bool Paused, Done;
        /// <summary>It has been ended, or everybody left.</summary>
        public bool Gone;
        /// <summary>The player may pause it and skip.</summary>
        public bool Runs;
    }

    /// <summary>A game to be watched as it happens. It has been played, and the day will use its result.</summary>
    public sealed class WatchedGame
    {
        public GameInfo Game = null!;
        public RecordInfo Home = null!, Away = null!;
        /// <summary>"First round, game 3, San Diego lead 2-0". Null in the season.</summary>
        public string? Series;
        public bool Playoffs;
        public List<PlayRow> Plays = new List<PlayRow>();
        /// <summary>Who's dressed, by id.</summary>
        public Dictionary<string, PlayerRef> Men = new Dictionary<string, PlayerRef>();
        public List<string> HomeMen = new List<string>(), AwayMen = new List<string>();
        /// <summary>For when it's over: each skater's plus-minus and ice time.</summary>
        public Dictionary<string, (double Pm, double Toi)> Ended = new Dictionary<string, (double, double)>();
        /// <summary>Several people are watching it, in a friends' league. Null when it's one's own.</summary>
        public SharedWatch? Shared;

        internal static WatchedGame Of(League league, double gameId)
        {
            var (game, result, events) = LeagueYear.Presim(league, gameId);
            var box = result.Box ?? throw new InvalidOperationException("That game can't be watched");
            if (events.Count == 0) throw new InvalidOperationException("That game can't be watched");
            var table = RecordInfo.Table(league);
            var g = GameInfo.Of(league, game);
            var w = new WatchedGame { Game = g, Home = table.Find(r => r.Team.Id == game.Home)!, Away = table.Find(r => r.Team.Id == game.Away)!, Playoffs = league.Phase == "playoffs", HomeMen = box.Rosters.Home.ToList(), AwayMen = box.Rosters.Away.ToList() };
            foreach (var id in w.HomeMen.Concat(w.AwayMen)) w.Men[id] = HomePage.Named(league, id);
            foreach (var (id, s) in box.Skaters.Entries().Select(x => (x.Key, x.Value))) w.Ended[id] = (s.Pm, s.Toi);
            foreach (var e in events)
            {
                var minutes = e.Type == "fight" ? 5 : 0.0;
                if (e.Type == "penalty") minutes = e.Text != null && System.Text.RegularExpressions.Regex.Match(e.Text, @"(\d+) minutes") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 2;
                w.Plays.Add(new PlayRow
                {
                    Period = e.Period, Clock = e.Clock, T = e.T, Kind = e.Type, Text = Told(league, e, w), Home = e.Side == null ? (bool?)null : e.Side == "home", By = e.Player, To = e.Other, Helped = e.Assists?.ToList() ?? new List<string>(), Minutes = minutes,
                    X = e.X, Y = e.Y, HomeScore = e.HomeScore, AwayScore = e.AwayScore, HomeShots = e.HomeShots, AwayShots = e.AwayShots, HomeBox = e.Box?.Home.ToList() ?? new List<double>(), AwayBox = e.Box?.Away.ToList() ?? new List<double>(),
                    HomePulled = e.Pulled == null ? (bool?)null : e.Pulled == "home",
                });
            }
            // (A shootout adds the goal that decided it.)
            var last = w.Plays[^1];
            (last.HomeScore, last.AwayScore) = (result.HomeScore, result.AwayScore);
            if (game.SeriesId != null && league.Playoffs?.Rounds.SelectMany(r => r).FirstOrDefault(s => s.Id == game.SeriesId) is { } series)
                w.Series = $"{Bracket.RoundNames[(int)series.Round - 1]}, game {Js.Text(game.GameNumber ?? 1)}, " + (series.HighWins == series.LowWins ? $"tied {Js.Text(series.HighWins)}-{Js.Text(series.LowWins)}"
                    : $"{league.Teams[series.HighWins > series.LowWins ? series.High : series.Low].City} lead {Js.Text(Math.Max(series.HighWins, series.LowWins))}-{Js.Text(Math.Min(series.HighWins, series.LowWins))}");
            return w;
        }

        /// <summary>"2nd period", "overtime".</summary>
        public static string Named(double period, bool playoffs) => period <= 3 ? $"{Js.Text(period)}{new[] { "st", "nd", "rd" }[(int)period - 1]} period" : !playoffs || period == 4 ? "overtime" : $"{Js.Text(period - 3)}{(period == 5 ? "nd" : period == 6 ? "rd" : "th")} overtime";

        /// <summary>The play in words. The twin of describe in the server's simcast.ts.</summary>
        private static string Told(League league, PlayEvent e, WatchedGame w)
        {
            string N(string? id) => id != null && league.Players.TryGet(id, out var p) ? $"{p.FirstName[0]}. {p.LastName}" : "someone";
            var city = e.Side == "home" ? w.Game.Home.City : e.Side == "away" ? w.Game.Away.City : "";
            var rebound = e.Rebound == true;
            switch (e.Type)
            {
                case "period-start": return $"Start of the {Named(e.Period, w.Playoffs)}";
                case "period-end": return $"End of the {Named(e.Period, w.Playoffs)}";
                case "goal":
                    var from = e.Assists is { Count: > 0 } a ? $" from {string.Join(" and ", a.Select(N))}" : ", unassisted";
                    return $"Goal! {N(e.Player)}{from}{(rebound ? ", on the rebound" : "")}{(e.Strength switch { "PP" => ", on the power play", "SH" => ", short-handed", "EN" => ", into the empty net", _ => "" })}";
                case "shot":
                    if (e.Text == "wide of the empty net") return $"{N(e.Player)} fires at the empty net, but it's cleared";
                    return $"{N(e.Player)} shoots{(rebound ? " the rebound" : "")}, saved by {N(e.Other)}{(e.Text == "rebound" ? ", rebound!" : e.Text == "covered" ? ", who covers it" : "")}";
                case "miss": return $"{N(e.Player)} misses {(rebound ? "on the rebound" : "the net")}";
                case "block": return $"{N(e.Player)}'s shot is blocked by {N(e.Other)}";
                case "penalty": return $"Penalty: {N(e.Player)}, {e.Text}";
                case "penalty-over": return $"Penalty over: {city} back to {((e.Side == "home" ? e.Box?.Home.Count : e.Box?.Away.Count) > 0 ? "fewer men short" : "full strength")}";
                case "fight": return $"Fight! {N(e.Player)} and {N(e.Other)}, 5 minutes each{(e.Text != null && e.Text.IndexOf("; ", StringComparison.Ordinal) is var x && x >= 0 ? $": {e.Text.Substring(x + 2)}" : "")}";
                case "hit": return $"{N(e.Player)} lays a hit on {N(e.Other)}";
                case "injury": return $"{N(e.Player)} is hurt and leaves the game ({e.Text?.ToLowerInvariant()})";
                case "goalie-pulled": return $"{N(e.Player)} heads to the bench for an extra attacker";
                case "goalie-back": return $"{N(e.Player)} returns to the net";
                case "goalie-change": return $"{N(e.Other)} replaces {N(e.Player)} in goal";
                case "shootout": return $"{city} win the shootout";
                case "final": return "Final";
                default: return e.Type;
            }
        }
    }
}
