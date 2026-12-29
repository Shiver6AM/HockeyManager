using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    // What the pages show. As in Views.cs: copies, so nothing a screen holds changes under it while the league moves on, and
    // nothing hidden. A ceiling is always what the player's own scouts make of it.

    /// <summary>A person named somewhere, to go to.</summary>
    public sealed class PlayerRef
    {
        public string Id = "", Name = "", LastName = "", Pos = "";
        public string? TeamId;
        /// <summary>He has retired, so there's no page about him.</summary>
        public bool Gone;
    }

    /// <summary>A skater's numbers for a season.</summary>
    public sealed class SkaterLine
    {
        public readonly double Gp, G, A, Pm, Pim, Sog, Ppg, Ppa, Shg, Gwg, Hits, Blk, Fow, Fol, Toi;
        public double P => G + A;
        public double PerGame => Gp > 0 ? Toi / Gp : 0;

        internal SkaterLine(SkaterSeasonStats s) =>
            (Gp, G, A, Pm, Pim, Sog, Ppg, Ppa, Shg, Gwg, Hits, Blk, Fow, Fol, Toi) = (s.Gp, s.G, s.A, s.Pm, s.Pim, s.Sog, s.Ppg, s.Ppa, s.Shg, s.Gwg, s.Hits, s.Blk, s.Fow, s.Fol, s.Toi);
    }

    /// <summary>A goalie's numbers for a season.</summary>
    public sealed class GoalieLine
    {
        public readonly double Gp, Gs, W, L, Otl, Sa, Ga, So, Toi;
        /// <summary>Null before he's faced a shot.</summary>
        public double? SavePct => Sa > 0 ? 1 - Ga / Sa : (double?)null;
        public double? Average => Toi > 0 ? Ga * 3600 / Toi : (double?)null;

        internal GoalieLine(GoalieSeasonStats s) => (Gp, Gs, W, L, Otl, Sa, Ga, So, Toi) = (s.Gp, s.Gs, s.W, s.L, s.Otl, s.Sa, s.Ga, s.So, s.Toi);
    }

    public sealed class TraitInfo
    {
        public string Label = "", TierName = "", Help = "";
        /// <summary>1 (bronze) to 4 (hall of fame).</summary>
        public double Tier;
    }

    /// <summary>A player as anyone may see him.</summary>
    public sealed class PlayerInfo
    {
        public string Id = "", FirstName = "", LastName = "", Pos = "", Shoots = "", Nationality = "", Archetype = "";
        /// <summary>Every position he plays, his own first: "C/RW".</summary>
        public string Positions = "";
        public TeamInfo? Team;
        /// <summary>What he looks like, if somebody chose it.</summary>
        public string? Look;
        public bool Goalie => Pos == "G";
        public string Name => $"{FirstName} {LastName}";
        /// <summary>In the summer, his age next season.</summary>
        public double Age;
        /// <summary>Inches and pounds.</summary>
        public double Height, Weight;
        /// <summary>False for a player of the next draft his team's scouts haven't seen: no overall, ratings, traits or ceiling.</summary>
        public bool Scouted = true;
        public double Overall;
        /// <summary>Since the end of last season. Null if he has no season on record.</summary>
        public double? Change;
        /// <summary>The scouts' read of his ceiling: "B+", "Top-six winger".</summary>
        public string Grade = "", Projection = "";
        /// <summary>0 to 100, to the player's own front office.</summary>
        public double TradeValue;
        /// <summary>In the order of <see cref="SkaterRating"/> or <see cref="GoalieRating"/>.</summary>
        public double[] Ratings = Array.Empty<double>();
        /// <summary>In the order of <see cref="Role"/>; none for a goalie.</summary>
        public double[] Roles = Array.Empty<double>();
        public string Coachability = "";
        public List<TraitInfo> Traits = new List<TraitInfo>();
        /// <summary>This season's, null if he hasn't played.</summary>
        public SkaterLine? Skater;
        public GoalieLine? GoalieStats;
        /// <summary>With the farm team this season.</summary>
        public double MinorGames, MinorGoals, MinorAssists;

        /// <summary>A year, in dollars. Null without a contract.</summary>
        public double? Salary;
        public double YearsLeft;
        /// <summary>"UFA" or "RFA", when it ends.</summary>
        public string ExpiresAs = "";
        public bool EntryLevel, TwoWay;
        /// <summary>A new deal already agreed.</summary>
        public double? NextSalary;
        public double NextYears;

        /// <summary>"Knee sprain", or null if he's healthy.</summary>
        public string? Injury;
        public bool DayToDay;
        public double DaysOut;
        public bool Farm, OnWaivers;
        /// <summary>Waiting for the next draft.</summary>
        public bool Prospect;

        /// <summary>A grade for a scouted ceiling. The twin of the site's (routers/offseason.ts).</summary>
        public static string GradeOf(double scouted) =>
            scouted >= 88 ? "A+" : scouted >= 84 ? "A" : scouted >= 80 ? "A-" : scouted >= 77 ? "B+" : scouted >= 74 ? "B" : scouted >= 71 ? "B-"
            : scouted >= 68 ? "C+" : scouted >= 65 ? "C" : scouted >= 62 ? "C-" : scouted >= 58 ? "D" : "F";

        /// <summary>A player who may be in the next draft: until the team's scouts have watched him, only what anyone could look up.</summary>
        internal static PlayerInfo Seen(League league, Player p, Team? viewer)
        {
            var i = Of(league, p, viewer);
            i.Scouted = Scouting.Confidence(league, viewer?.Id ?? "league", p) >= Scouting.ShowAt;
            if (i.Scouted) return i;
            (i.Overall, i.Change, i.Grade, i.Projection, i.TradeValue, i.Coachability) = (0, null, "", "", 0, "");
            (i.Ratings, i.Roles, i.Traits) = (Array.Empty<double>(), Array.Empty<double>(), new List<TraitInfo>());
            return i;
        }

        /// <param name="viewer">The team looking: its scouts and its front office. Null for the league at large.</param>
        internal static PlayerInfo Of(League league, Player p, Team? viewer)
        {
            var season = league.Season + (league.Phase == "offseason" ? 1 : 0);
            var team = p.TeamId ?? p.ProspectOf;
            var (height, weight) = Bodies.Of(p, season);
            var overall = Season.Ratings.Overall(p);
            var scouted = Drafts.ScoutedPotential(league, viewer?.Id ?? "league", p);
            var i = new PlayerInfo
            {
                Id = p.Id,
                FirstName = p.FirstName,
                LastName = p.LastName,
                Pos = p.Pos,
                Positions = string.Join("/", new[] { p.Pos }.Concat(p.AltPos ?? new List<string>())),
                Shoots = p.Shoots,
                Nationality = p.Nationality,
                Archetype = p.Archetype,
                Team = team != null && league.Teams.TryGet(team, out var t) ? new TeamInfo(t) : null,
                Look = p.Look,
                Age = Season.Ratings.Age(p, season),
                Height = height,
                Weight = weight,
                Overall = overall,
                Change = Since(league, p, overall),
                Grade = GradeOf(scouted),
                Projection = Drafts.ProjectionLabel(scouted, p.Pos),
                Ratings = p.Skater != null ? Enumerable.Range(0, 10).Select(k => p.Skater[(SkaterRating)k]).ToArray() : Enumerable.Range(0, 4).Select(k => p.Goalie![(GoalieRating)k]).ToArray(),
                Roles = p.Skater != null ? Systems.RoleSkills(p).ToArray() : Array.Empty<double>(),
                Coachability = Skills.CoachabilityLabel(Skills.Coachability(p, league.Season)),
                Skater = league.SkaterStats.TryGet(p.Id, out var s) ? new SkaterLine(s) : null,
                GoalieStats = league.GoalieStats.TryGet(p.Id, out var g) ? new GoalieLine(g) : null,
                Injury = p.Injury?.Type,
                DayToDay = p.Injury?.Severity == "day-to-day",
                DaysOut = p.Injury?.DaysLeft ?? 0,
                Farm = p.Farm == true,
                OnWaivers = p.OnWaivers == true,
                Prospect = Scouting.IsDraftClass(p),
            };
            var worth = viewer ?? (p.TeamId != null && league.Teams.TryGet(p.TeamId, out var own) ? own : null);
            if (worth != null) i.TradeValue = Js.Round(Math.Min(1, Math.Sqrt(Math.Max(0, Trades.PlayerValue(league, worth, p))) / 30) * 100);
            if (p.Contract is Contract c)
                (i.Salary, i.YearsLeft, i.ExpiresAs, i.EntryLevel, i.TwoWay) = (c.Salary, c.YearsLeft, c.ExpiresAs, c.Kind == "ELC", Contracts.IsTwoWay(c));
            if (p.Extension is ContractOffer x) (i.NextSalary, i.NextYears) = (x.Salary, x.Years);
            if (league.ProspectStats != null && league.ProspectStats.TryGet(p.Id, out var m)) (i.MinorGames, i.MinorGoals, i.MinorAssists) = (m.Gp, m.G, m.A);
            // (Worked out now for a player the sim hasn't got to yet.)
            var traits = p.TraitsSeason == null ? Season.Traits.Compute(p) : p.Traits;
            if (traits != null)
                foreach (var e in traits.Entries())
                {
                    var def = Season.Traits.All.First(d => d.Id == e.Key);
                    i.Traits.Add(new TraitInfo { Label = def.Label, Help = def.Help, Tier = e.Value, TierName = Season.Traits.TierNames[(int)e.Value] });
                }
            i.Traits = i.Traits.OrderByDescending(d => d.Tier).ThenBy(d => d.Label, StringComparer.Ordinal).ToList();
            return i;
        }

        private static double? Since(League league, Player p, double overall)
        {
            if (league.CareerStats == null || !league.CareerStats.TryGet(p.Id, out var lines) || lines.Count == 0) return null;
            var last = lines[0];
            foreach (var l in lines)
                if (l.Season >= last.Season) last = l;
            return last.Season < league.Season - 1 ? (double?)null : overall - last.Overall;
        }
    }

    /// <summary>A game on the schedule, or its result.</summary>
    public sealed class GameInfo
    {
        public double Id, Day;
        public TeamInfo Home = null!, Away = null!;
        public bool Played, Overtime, Shootout;
        public double HomeScore, AwayScore;
        /// <summary>In the play-offs: which series, and which game of it.</summary>
        public string? Series;
        public double? Number;
        /// <summary>The player played it on the ice, for this team and on this level. Null if it was simmed.</summary>
        public (string TeamId, string Level)? PlayedFor;
        public bool Has(string? teamId) => teamId != null && (Home.Id == teamId || Away.Id == teamId);

        internal static GameInfo Of(League league, ScheduledGame g) => new GameInfo
        {
            Id = g.Id,
            Day = g.Day,
            Home = new TeamInfo(league.Teams[g.Home]),
            Away = new TeamInfo(league.Teams[g.Away]),
            Played = g.Result != null,
            HomeScore = g.Result?.HomeScore ?? 0,
            AwayScore = g.Result?.AwayScore ?? 0,
            Overtime = g.Result?.Overtime ?? false,
            Shootout = g.Result?.Shootout ?? false,
            Series = g.SeriesId,
            Number = g.GameNumber,
            PlayedFor = g.Result?.Played is { } by ? (by.Side == "home" ? g.Home : g.Away, by.Difficulty) : ((string, string)?)null,
        };

        /// <summary>The season's games and the play-offs'.</summary>
        internal static IEnumerable<ScheduledGame> All(League league) =>
            league.Schedule.Concat(league.Playoffs?.Rounds.SelectMany(r => r).SelectMany(s => s.Games) ?? Enumerable.Empty<ScheduledGame>());
    }

    /// <summary>A team's season so far.</summary>
    public sealed class RecordInfo
    {
        public TeamInfo Team = null!;
        public double Gp, W, L, Otl, Pts, Gf, Ga;
        public string Streak = "", Last10 = "";
        /// <summary>Overall, and in its division: 1 is first.</summary>
        public int Rank, DivisionRank;

        /// <summary>Every team, best first.</summary>
        internal static List<RecordInfo> Table(League league)
        {
            var places = new Dictionary<string, int>();
            return Standings.Of(league).Select((r, i) =>
            {
                var team = new TeamInfo(league.Teams[r.TeamId]);
                var division = $"{team.Conference} {team.Division}";
                places[division] = places.TryGetValue(division, out var n) ? n + 1 : 1;
                return new RecordInfo
                {
                    Team = team, Gp = r.Gp, W = r.W, L = r.L, Otl = r.Otl, Pts = r.Pts, Gf = r.Gf, Ga = r.Ga,
                    Streak = r.Streak, Last10 = r.Last10, Rank = i + 1, DivisionRank = places[division],
                };
            }).ToList();
        }
    }

    public sealed class NewsInfo
    {
        public double Season, Day;
        /// <summary>"game", "milestone", "streak", "trade", "signing", "injury"...</summary>
        public string Kind = "", Headline = "";
        public List<TeamInfo> Teams = new List<TeamInfo>();
        /// <summary>The players its headline names.</summary>
        public List<PlayerRef> Players = new List<PlayerRef>();

        internal static NewsInfo Of(League league, NewsItem n) => new NewsInfo
        {
            Season = n.Season,
            Day = n.Day,
            Kind = n.Kind,
            Headline = n.Headline,
            Teams = n.TeamIds.Where(id => league.Teams.Has(id)).Select(id => new TeamInfo(league.Teams[id])).ToList(),
            Players = n.PlayerIds.Where(id => league.Players.Has(id)).Select(id => HomePage.Named(league, id)).Where(p => n.Headline.Contains(p.Name)).ToList(),
        };
    }

    /// <summary>A place on a leader board.</summary>
    public sealed class LeaderInfo
    {
        public PlayerRef Player = null!;
        public double Gp, Value;
    }

    /// <summary>A team's latest series of the play-offs.</summary>
    public sealed class SeriesInfo
    {
        public double Round, Wins, Losses;
        /// <summary>Null while it's being played.</summary>
        public bool? Won;
    }

    /// <summary>One side of the next game: who it leans on, and everyone with the team.</summary>
    public sealed class SideInfo
    {
        /// <summary>Its top scorer, or before anyone has scored, its best skater. Hurt players don't count.</summary>
        public PlayerInfo? Star;
        /// <summary>Its starter.</summary>
        public PlayerInfo? Goalie;
        /// <summary>The main roster: forwards, defencemen, goalies, the best of each first.</summary>
        public List<PlayerRef> Men = new List<PlayerRef>();

        internal static SideInfo Of(League league, Team team, Team? viewer)
        {
            var men = team.Roster.Select(id => league.Players[id]).Where(p => p.Farm != true).ToList();
            var fit = men.Where(p => p.Injury == null).ToList();
            double Points(Player p) => league.SkaterStats.TryGet(p.Id, out var s) ? s.G + s.A : 0;
            var star = fit.Where(p => p.Pos != "G").OrderByDescending(Points).ThenByDescending(p => Ratings.Overall(p)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
            var goalie = team.Lines.Goalies.Select(id => fit.Find(p => p.Id == id)).FirstOrDefault(p => p != null) ?? fit.Where(p => p.Pos == "G").OrderByDescending(p => Ratings.Overall(p)).FirstOrDefault();
            return new SideInfo
            {
                Star = star == null ? null : PlayerInfo.Of(league, star, viewer),
                Goalie = goalie == null ? null : PlayerInfo.Of(league, goalie, viewer),
                Men = men.OrderBy(p => p.Pos == "G" ? 2 : p.Pos == "D" ? 1 : 0).ThenByDescending(p => Ratings.Overall(p)).ThenBy(p => p.Id, StringComparer.Ordinal).Select(p => HomePage.Named(league, p.Id)).ToList(),
            };
        }
    }

    /// <summary>The first page of a league.</summary>
    public sealed class HomePage
    {
        /// <summary>The player's team this season. Null without one.</summary>
        public RecordInfo? Mine;
        /// <summary>Its next game, and how the other team is doing.</summary>
        public GameInfo? Next;
        public RecordInfo? Opponent;
        /// <summary>The same game, or the next of a series, for playing it on the ice. Null when there's none to come.</summary>
        public OwnGame? Own;
        /// <summary>In the summer, what there is to do now.</summary>
        public SummerNext? Summer;
        /// <summary>The player's team, and the other one if there's a next game or a series.</summary>
        public SideInfo? Us, Them;
        /// <summary>In the play-offs, its latest series. Null for a team that missed them.</summary>
        public SeriesInfo? Series;
        /// <summary>Its last games, the latest last.</summary>
        public List<GameInfo> Recent = new List<GameInfo>();
        public List<PlayerInfo> Injured = new List<PlayerInfo>();
        /// <summary>Those of them who are still in the lines, and what they play there: "Line 1".</summary>
        public List<(PlayerInfo Player, string Where)> HurtInLines = new List<(PlayerInfo, string)>();
        /// <summary>Healthy men sitting out while somebody clearly worse plays. (The coach never does that.)</summary>
        public List<BenchedMan> Benched = new List<BenchedMan>();
        public double CapRoom, SalaryCap;
        /// <summary>What's ahead this season: the day, and what happens. The soonest first.</summary>
        public List<(double Day, string What)> Dates = new List<(double, string)>();

        /// <summary>Its division, or the best one's for a player without a team.</summary>
        public List<RecordInfo> Division = new List<RecordInfo>();
        public List<GameInfo> Today = new List<GameInfo>();
        /// <summary>The latest day with results.</summary>
        public double? ResultsDay;
        public List<GameInfo> Results = new List<GameInfo>();
        /// <summary>The top scorers, of the play-offs while they're on.</summary>
        public List<LeaderInfo> Scorers = new List<LeaderInfo>();
        public List<NewsInfo> News = new List<NewsInfo>();

        internal static HomePage Of(League league, Team? mine) => Memo.Within(() =>
        {
            var table = RecordInfo.Table(league);
            var games = GameInfo.All(league).ToList();
            var page = new HomePage { Mine = table.Find(r => r.Team.Id == mine?.Id) };
            var of = page.Mine ?? table[0];
            page.Division = table.Where(r => r.Team.Conference == of.Team.Conference && r.Team.Division == of.Team.Division).ToList();
            // The player's own game comes first.
            List<GameInfo> On(double day, bool played) => games.Where(g => g.Day == day && g.Result != null == played).Select(g => GameInfo.Of(league, g)).OrderBy(g => g.Has(mine?.Id) ? 0 : 1).ToList();
            if (league.Phase != "offseason") page.Today = On(league.Day, false);
            page.Summer = SummerNext.Of(league, mine);
            var done = games.Where(g => g.Result != null).Select(g => g.Day).ToList();
            if (done.Count > 0) page.Results = On((page.ResultsDay = done.Max()).Value, true);
            if (mine != null)
            {
                var ours = games.Where(g => g.Home == mine.Id || g.Away == mine.Id).OrderBy(g => g.Day).ToList();
                page.Recent = ours.Where(g => g.Result != null).Reverse().Take(5).Reverse().Select(g => GameInfo.Of(league, g)).ToList();
                if (league.Phase != "offseason" && ours.Find(g => g.Result == null) is ScheduledGame next)
                {
                    page.Next = GameInfo.Of(league, next);
                    page.Opponent = table.Find(r => r.Team.Id == (next.Home == mine.Id ? next.Away : next.Home));
                }
                // (A series' games are only put on the schedule as they're played.)
                if (league.Phase == "playoffs" && league.Playoffs?.Rounds.SelectMany(r => r).LastOrDefault(s => s.High == mine.Id || s.Low == mine.Id) is PlayoffSeries series)
                {
                    var high = series.High == mine.Id;
                    page.Series = new SeriesInfo { Round = series.Round, Wins = high ? series.HighWins : series.LowWins, Losses = high ? series.LowWins : series.HighWins, Won = series.Winner == null ? (bool?)null : series.Winner == mine.Id };
                    page.Opponent = table.Find(r => r.Team.Id == (high ? series.Low : series.High));
                }
                page.Own = PlayedGames.Next(league, mine);
                page.Us = SideInfo.Of(league, mine, mine);
                if (page.Opponent != null) page.Them = SideInfo.Of(league, league.Teams[page.Opponent.Team.Id], mine);
                page.Injured = mine.Roster.Select(id => league.Players[id]).Where(p => p.Injury != null).Select(p => PlayerInfo.Of(league, p, mine)).OrderByDescending(p => p.Overall).ToList();
                page.CapRoom = Contracts.CapRoom(league, mine);
                page.SalaryCap = Contracts.CapFor(league);
                // (With the coach in charge of them, they're made again before a game.)
                if (mine.AutoLines != true)
                    foreach (var p in page.Injured)
                    {
                        var plays = new List<string>();
                        PlayerPage.Use(mine.Lines, p.Id, plays);
                        if (plays.Count > 0) page.HurtInLines.Add((p, plays[0]));
                    }
                page.Benched = BenchedMan.Of(league, mine);
            }
            page.Dates = Calendar.Ahead(league);
            var stats = league.Phase == "playoffs" ? league.PlayoffSkaterStats : league.SkaterStats;
            page.Scorers = stats.Entries().Where(e => e.Value.Gp > 0).OrderByDescending(e => e.Value.G + e.Value.A).ThenByDescending(e => e.Value.G).ThenBy(e => e.Value.Gp).Take(7)
                .Select(e => new LeaderInfo { Player = Named(league, e.Key), Gp = e.Value.Gp, Value = e.Value.G + e.Value.A }).ToList();
            page.News = Enumerable.Reverse(league.News ?? new List<NewsItem>()).Take(40).Select(n => NewsInfo.Of(league, n)).ToList();
            return page;
        });

        internal static PlayerRef Named(League league, string id)
        {
            if (league.Players.TryGet(id, out var p)) return new PlayerRef { Id = id, Name = $"{p.FirstName} {p.LastName}", LastName = p.LastName, Pos = p.Pos, TeamId = p.TeamId ?? p.ProspectOf };
            return new PlayerRef { Id = id, Gone = true, Name = league.Retired != null && league.Retired.TryGet(id, out var r) ? r.Name : id };
        }
    }

    /// <summary>A team and everyone on it.</summary>
    public sealed class TeamPage
    {
        public TeamInfo Team = null!;
        public bool Mine;
        public RecordInfo Record = null!;
        /// <summary>The average overall of its lineup, and where that puts it in the league.</summary>
        public double Rating;
        public int RatingRank;
        /// <summary>The cap this season (next season's, during the summer), and next season's while this one is on.</summary>
        public CapYear Cap = null!;
        public CapYear? NextCap;
        public double Payroll => Cap.Payroll;
        public double SalaryCap => Cap.Cap;
        /// <summary>Healthy players with the team, and everyone under contract, out of how many are allowed.</summary>
        public int Active, ActiveMax, Signed, SignedMax;
        /// <summary>"Rochester Lakers", its farm team.</summary>
        public string Affiliate = "";
        public List<PlayerInfo> Players = new List<PlayerInfo>();
        public List<GameInfo> Recent = new List<GameInfo>(), Upcoming = new List<GameInfo>();
        /// <summary>What its manager needs to know to move each man, by his id.</summary>
        public Dictionary<string, RosterNote> Notes = new Dictionary<string, RosterNote>();
        /// <summary>Of the payroll, what goes to men who've left: in all, and who, how much and until when.</summary>
        public double DeadNow;
        public List<(string Name, double Amount, double Until)> Dead = new List<(string, double, double)>();
        /// <summary>What its men did in other seasons, for the seasons any of them played, the latest first; and in all of them, with this one.</summary>
        public List<(double Season, Dictionary<string, (SkaterLine? Skater, GoalieLine? Goalie)> Men)> Past = new List<(double, Dictionary<string, (SkaterLine?, GoalieLine?)>)>();
        public Dictionary<string, (SkaterLine? Skater, GoalieLine? Goalie)> AllTime = new Dictionary<string, (SkaterLine?, GoalieLine?)>();
        /// <summary>Its forecheck, how it plays with the puck, its power play and its penalty kill, each with the one way it uses.</summary>
        public List<SystemGroup> Systems = new List<SystemGroup>();
        /// <summary>Its lines, pairs, goalies and special units: "Line 1", and who.</summary>
        public List<(string Unit, List<PlayerRef> Men)> Units = new List<(string, List<PlayerRef>)>();

        internal static TeamPage Of(League league, Team team, Team? viewer) => Memo.Within(() =>
        {
            var games = GameInfo.All(league).Where(g => g.Home == team.Id || g.Away == team.Id).OrderBy(g => g.Day).ToList();
            var page = new TeamPage
            {
                Team = new TeamInfo(team),
                Mine = viewer?.Id == team.Id,
                Record = RecordInfo.Table(league).Find(r => r.Team.Id == team.Id)!,
                Rating = TeamListing.Rate(league, team),
                RatingRank = 1 + league.Teams.Values().Count(t => TeamListing.Rate(league, t) > TeamListing.Rate(league, team)),
                Cap = CapYear.Of(league, team, Contracts.CapSeason(league), viewer?.Id == team.Id),
                NextCap = league.Phase == "offseason" ? null : CapYear.Of(league, team, league.Season + 1, viewer?.Id == team.Id),
                Active = Farm.ActiveRoster(league, team).Count,
                ActiveMax = Farm.ActiveMax,
                Signed = team.Roster.Count,
                SignedMax = Farm.ContractMax,
                Affiliate = Farm.AffiliateLabel(league, team),
                Players = team.Roster.Select(id => PlayerInfo.Of(league, league.Players[id], viewer ?? team)).ToList(),
                Recent = games.Where(g => g.Result != null).Reverse().Take(5).Reverse().Select(g => GameInfo.Of(league, g)).ToList(),
                Upcoming = games.Where(g => g.Result == null).Take(5).Select(g => GameInfo.Of(league, g)).ToList(),
                DeadNow = Contracts.DeadCap(league, team),
                Dead = ContractsPage.StillPaid(league, team),
            };
            foreach (var id in team.Roster) page.Notes[id] = RosterNote.Of(league, team, league.Players[id], page.Mine);
            RosterNote.Seasons(league, team, page);
            List<PlayerRef> Named(IEnumerable<string> ids) => ids.Where(league.Players.Has).Select(id => HomePage.Named(league, id)).ToList();
            for (var i = 0; i < team.Lines.Forwards.Count; i++) page.Units.Add(($"Line {i + 1}", Named(team.Lines.Forwards[i])));
            for (var i = 0; i < team.Lines.Defense.Count; i++) page.Units.Add(($"Pair {i + 1}", Named(team.Lines.Defense[i])));
            if (page.Units.Count > 0) page.Units.Add(("Goalies", Named(team.Lines.Goalies)));
            for (var i = 0; page.Units.Count > 0 && i < (team.Lines.Pp?.Count ?? 0); i++) page.Units.Add(($"Power play {i + 1}", Named(team.Lines.Pp![i])));
            for (var i = 0; page.Units.Count > 0 && i < (team.Lines.Pk?.Count ?? 0); i++) page.Units.Add(($"Penalty kill {i + 1}", Named(team.Lines.Pk![i])));
            page.Systems = LineupPage.Used(team.Tactics ?? Season.Systems.DefaultTactics());
            return page;
        });
    }

    /// <summary>What a search found.</summary>
    public sealed class SearchResults
    {
        public List<TeamInfo> Teams = new List<TeamInfo>();
        public List<PlayerInfo> Players = new List<PlayerInfo>();

        /// <summary>
        /// Teams and players with every word of it at the start of one of their names: "ma st" finds Marcus Stone. Accents don't
        /// matter. Players who are known by it (by last name) and the best ones come first.
        /// </summary>
        internal static SearchResults Of(League league, string text, Team? viewer, int most)
        {
            var words = Plain(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var found = new SearchResults();
            if (words.Length == 0) return found;
            bool Fits(string name)
            {
                var parts = Plain(name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return words.All(w => parts.Any(p => p.StartsWith(w, StringComparison.Ordinal)));
            }
            found.Teams = league.Teams.Values().Where(t => Fits($"{t.City} {t.Name} {t.Abbr}")).Take(4).Select(t => new TeamInfo(t)).ToList();
            found.Players = Memo.Within(() => league.Players.Values().Where(p => Fits($"{p.FirstName} {p.LastName}"))
                .OrderBy(p => Plain(p.LastName).StartsWith(words[^1], StringComparison.Ordinal) ? 0 : 1).ThenByDescending(p => Scouting.Confidence(league, viewer?.Id ?? "league", p) >= Scouting.ShowAt ? Ratings.Overall(p) : 0).ThenBy(p => p.Id, StringComparer.Ordinal)
                .Take(most).Select(p => PlayerInfo.Seen(league, p, viewer)).ToList());
            return found;
        }

        private static string Plain(string s)
        {
            var kept = new System.Text.StringBuilder();
            foreach (var c in s.Normalize(System.Text.NormalizationForm.FormD))
                if (char.IsLetterOrDigit(c)) kept.Append(char.ToLowerInvariant(c));
                else if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && c != '\'' && c != '’') kept.Append(' ');
            return kept.ToString();
        }
    }
}
