using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A player of the coming draft: what anyone can look up, and what the player's scouts make of him. The twin of routers/offseason.ts's classView.</summary>
    public sealed class ClassRow
    {
        /// <summary>No ratings, traits or ceiling until the scouts have seen him.</summary>
        public PlayerInfo Player = null!;
        /// <summary>His age for the draft.</summary>
        public double Age;
        public string LeagueName = "", Club = "", RegionId = "", Region = "";
        public double Gp, G, A, Pm, W;
        public double P => G + A;
        public double? SavePct, Average;
        /// <summary>How sure the scouts are of him, 0 to 1.</summary>
        public double Sure;
        /// <summary>On the player's list of prospects to watch.</summary>
        public bool Watched;
        /// <summary>Central Scouting's: in the whole class, in the update before, and in his own list ("NA skaters").</summary>
        public double? Rank, Before, InList;
        public string List = "";
        /// <summary>Places gained since the update before.</summary>
        public double Climbed => Rank is double r && Before is double b ? b - r : 0;
        /// <summary>For the order: the scouts' read, or a guess from his points for somebody nobody has seen.</summary>
        public double Worth;
        /// <summary>The player's scouts who are following him.</summary>
        public List<string> FollowedBy = new List<string>();

        internal static ClassRow Of(League league, Player p, Team? viewer, double season, Dictionary<string, DraftRankings.Rank> ranks)
        {
            var id = viewer?.Id ?? "league";
            var plays = MinorLeague.Of(league, p);
            var region = Scouting.RegionOf(league, p);
            var r = new ClassRow
            {
                Player = PlayerInfo.Seen(league, p, viewer), Age = Ratings.Age(p, season), Sure = Scouting.Confidence(league, id, p),
                LeagueName = MinorLeague.Find(plays.League)?.Name ?? plays.League, Club = plays.Team, RegionId = region,
                Region = MinorLeague.Regions.FirstOrDefault(x => x.Id == region).Label ?? "",
                Watched = viewer?.Watchlist?.Contains(p.Id) == true,
                FollowedBy = (viewer?.Scouts ?? new List<Scout>()).Where(s => s.Assignment == "players" && s.Targets?.Ids.Contains(p.Id) == true).Select(s => s.Name).ToList(),
            };
            if (ranks.TryGetValue(p.Id, out var rank)) (r.Rank, r.Before, r.InList, r.List) = (rank.Overall, rank.Previous, rank.InList, rank.List);
            double guess = 0;
            if (league.ProspectStats != null && league.ProspectStats.TryGet(p.Id, out var m))
            {
                (r.Gp, r.G, r.A, r.Pm, r.W) = (m.Gp, m.G, m.A, m.Pm, m.W ?? 0);
                if (m.Sa > 0) r.SavePct = 1 - (m.Ga ?? 0) / m.Sa;
                if (m.Gp > 0 && p.Pos == "G") r.Average = (m.Ga ?? 0) / m.Gp;
                guess = Math.Min(25, (m.G + m.A) / Math.Max(1, m.Gp) * 12);
            }
            r.Worth = r.Player.Scouted ? Drafts.ScoutedPotential(league, id, p) : 40 + guess;
            return r;
        }
    }

    public sealed class PickRow
    {
        public double Round, Overall;
        /// <summary>What a trade calls it: "2027:1:HAL".</summary>
        public string Key = "";
        public TeamInfo Team = null!;
        /// <summary>Whose pick it was, if it was traded.</summary>
        public TeamInfo? From;
        public bool Mine;
        /// <summary>Who was taken with it. Null until it's made.</summary>
        public PlayerInfo? Player;
        public string LeagueName = "", Club = "";
        /// <summary>Central Scouting's rank isn't kept after the draft, so this is only how the scouts see him now.</summary>
        public double? Age;
    }

    public enum DraftMove { Lottery, Start, ToMe, Finish, Pause, Resume }

    /// <summary>The entry draft and the class it's about, all season. The twin of routers/offseason.ts's draftBoard and life.ts's draftClass.</summary>
    public sealed class DraftPage
    {
        public double Season;
        /// <summary>It's being held now.</summary>
        public bool On;
        /// <summary>It's over, and next season's class isn't known yet.</summary>
        public bool Over;
        public bool LotteryHeld, Started;
        /// <summary>Everybody still to be had, the best first.</summary>
        public List<ClassRow> Class = new List<ClassRow>();
        public List<PickRow> Picks = new List<PickRow>();
        /// <summary>How many have been made.</summary>
        public int Current;
        public PickRow? Now => Current < Picks.Count ? Picks[Current] : null;
        public bool MyTurn => On && LotteryHeld && Now?.Mine == true;
        public PickRow? MyNext => Picks.Skip(Current).FirstOrDefault(p => p.Mine);
        /// <summary>When the pick is due, in milliseconds since 1970, and what's left if the clock has been stopped. Null when it isn't running.</summary>
        public double? Deadline, Paused;
        /// <summary>Whom the player would take, in order: the computer picks from it if they don't.</summary>
        public List<string> MyList = new List<string>();
        /// <summary>The teams in the lottery, the worst first.</summary>
        public List<(TeamInfo Team, double Odds, int? Pick, TeamInfo? Owner)> Lottery = new List<(TeamInfo, double, int?, TeamInfo?)>();
        /// <summary>Central Scouting's list: "Preliminary", "Update 3" or "Final".</summary>
        public string Rankings = "";
        /// <summary>The day that list came out. Null for the last one.</summary>
        public double? RankedOn;
        /// <summary>The player's picks in this draft before the order is known: the round, and whose it was.</summary>
        public List<(double Round, TeamInfo? From)> MyPicks = new List<(double, TeamInfo?)>();
        /// <summary>The player's own men, for what they have already where a prospect plays.</summary>
        public List<PlayerInfo> Own = new List<PlayerInfo>();
        public int Watching, MostWatched;

        internal static DraftPage Of(League league, Team? mine, int mostWatched) => Memo.Within(() =>
        {
            var os = league.Phase == "offseason" ? league.Offseason : null;
            var draft = os?.Draft is { ClassIds: { Count: > 0 } } or { Picks: { Count: > 0 } } ? os!.Draft : null;
            var page = new DraftPage { MostWatched = mostWatched, On = os?.Stage == "draft", Season = draft?.Season ?? league.DraftClass?.Season ?? league.Season };
            var taken = new HashSet<string>();
            if (draft != null)
            {
                page.Current = (int)draft.Current;
                page.LotteryHeld = draft.LotteryHeld != false;
                page.Started = draft.Clock != null || draft.Current > 0;
                page.Over = page.LotteryHeld && page.Current >= draft.Picks.Count;
                foreach (var p in draft.Picks) page.Picks.Add(Pick(league, p, mine, draft.Season));
                foreach (var p in draft.Picks)
                    if (!string.IsNullOrEmpty(p.PlayerId)) taken.Add(p.PlayerId!);
                if (page.On && draft.Clock is { } clock) (page.Deadline, page.Paused) = (clock.Deadline, clock.Paused?.Left);
                foreach (var (id, odds) in draft.LotteryOdds ?? new List<(string, double)>())
                {
                    var at = page.LotteryHeld ? draft.Picks.FindIndex(p => p.Round == 1 && p.OriginalTeamId == id) : -1;
                    var owner = draft.Picks.Find(p => p.Round == 1 && p.OriginalTeamId == id && p.TeamId != id);
                    page.Lottery.Add((new TeamInfo(league.Teams[id]), odds, at < 0 ? (int?)null : at + 1, owner == null ? null : new TeamInfo(league.Teams[owner.TeamId])));
                }
            }
            var ids = draft?.ClassIds ?? league.DraftClass?.Ids ?? new List<string>();
            var ranks = DraftRankings.Of(league, page.Season);
            var update = DraftRankings.Current(league);
            (page.Rankings, page.RankedOn) = (update.Label, update.Day);
            page.Class = ids.Where(id => !taken.Contains(id) && league.Players.TryGet(id, out var p) && Scouting.IsDraftClass(p))
                .Select(id => ClassRow.Of(league, league.Players[id], mine, page.Season, ranks))
                .OrderByDescending(r => r.Worth).ThenBy(r => r.Player.Id, StringComparer.Ordinal).ToList();
            if (mine == null) return page;
            page.Watching = page.Class.Count(r => r.Watched);
            var open = new HashSet<string>(page.Class.Select(r => r.Player.Id));
            if (page.On && os!.DraftLists != null && os.DraftLists.TryGet(mine.Id, out var list)) page.MyList = list.Where(open.Contains).ToList();
            if (draft == null) page.MyPicks = Trades.PicksOf(league, mine.Id).Select(Trades.ParsePick).Where(k => k.Season == page.Season).Select(k => (k.Round, k.Team == mine.Id ? null : new TeamInfo(league.Teams[k.Team]))).ToList();
            page.Own = mine.Roster.Concat(mine.Prospects ?? new List<string>()).Where(league.Players.Has).Select(id => PlayerInfo.Of(league, league.Players[id], mine))
                .OrderByDescending(p => p.Overall).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
            return page;
        });

        private static PickRow Pick(League league, DraftPick p, Team? mine, double season)
        {
            var r = new PickRow { Key = Trades.PickKey(season, p.Round, p.OriginalTeamId), Round = p.Round, Overall = p.Overall, Team = new TeamInfo(league.Teams[p.TeamId]), Mine = p.TeamId == mine?.Id };
            if (p.OriginalTeamId != p.TeamId && league.Teams.TryGet(p.OriginalTeamId, out var from)) r.From = new TeamInfo(from);
            if (string.IsNullOrEmpty(p.PlayerId) || !league.Players.TryGet(p.PlayerId!, out var man)) return r;
            var plays = MinorLeague.Of(league, man);
            r.Player = PlayerInfo.Seen(league, man, mine);
            (r.Age, r.LeagueName, r.Club) = (Ratings.Age(man, season), MinorLeague.Find(plays.League)?.Name ?? plays.League, plays.Team);
            return r;
        }
    }

    /// <summary>One stop of a scout's trips.</summary>
    public sealed class TripRow
    {
        public double Weeks;
        /// <summary>The days it covers.</summary>
        public double From, To;
        /// <summary>A region, "auto" for wherever the head scout sends him, or "players".</summary>
        public string Where = "auto";
        public string LeagueName = "";
        public List<PlayerRef> Players = new List<PlayerRef>();
        public bool Now, Done;
    }

    public sealed class ScoutRow
    {
        public string Id = "", Name = "";
        public double Skill, Salary, YearsLeft;
        /// <summary>The most he can learn about a region on his own, 0 to 1.</summary>
        public double Best;
        /// <summary>What letting him go would cost: half of what's left on his deal after this season.</summary>
        public double Settlement;
        /// <summary>What he adds in a day to what's known of the region he's in. Null while he isn't in one.</summary>
        public double? PerDay;
        /// <summary>How well he knows each region, 0 to 100, in the order of <see cref="ScoutsPage.Regions"/>.</summary>
        public double[] Knows = Array.Empty<double>();
        /// <summary>What he's been told to do: a region, "auto" or "players".</summary>
        public string Assignment = "auto";
        /// <summary>The region he's in. Null while he follows players, or if he hasn't been hired.</summary>
        public string? RegionId;
        public string FollowsIn = "";
        public List<(PlayerRef Player, double Sure)> Following = new List<(PlayerRef, double)>();
        /// <summary>His trips, one after another. Empty if he has none planned.</summary>
        public List<TripRow> Trips = new List<TripRow>();
        public bool TripsNextSeason;
    }

    public sealed class RegionRow
    {
        public string Id = "", Name = "", Leagues = "";
        /// <summary>How sure the player's scouts are of it together, 0 to 1.</summary>
        public double Sure;
        public int Prospects;
        /// <summary>The scouts who are there now.</summary>
        public List<string> Here = new List<string>();
        /// <summary>Each scout's own read of it this season.</summary>
        public List<(string Scout, double Read)> Reads = new List<(string, double)>();
    }

    /// <summary>The player's scouts: what they know and where they go. The twin of routers/life.ts's scouting.</summary>
    public sealed class ScoutsPage
    {
        public List<ScoutRow> Scouts = new List<ScoutRow>(), Pool = new List<ScoutRow>();
        public List<RegionRow> Regions = new List<RegionRow>();
        public double Payroll, Season, Day;
        /// <summary>His name and skill, or null without one.</summary>
        public (string Name, double Skill)? Head;
        /// <summary>They can be sent after particular prospects: the season is on.</summary>
        public bool CanFollow;
        /// <summary>Why they can't be. Null if they can.</summary>
        public string? FollowNote;
        /// <summary>What new trips would cover. Null in the play-offs.</summary>
        public (double Weeks, bool NextSeason)? Window;
        public int MostScouts => Scouting.MaxScouts;
        public int MostFollowed => Scouting.MaxTargets;
        public int MostTrips => Scouting.MaxLegs;

        internal static ScoutsPage Of(League league, Team team) => Memo.Within(() =>
        {
            var where = Scouting.Regions(league, team).ToDictionary(x => x.Scout.Id, x => x.Region);
            var ids = league.DraftClass?.Ids ?? league.Offseason?.Draft?.ClassIds ?? new List<string>();
            var counts = ids.Where(id => league.Players.TryGet(id, out var p) && p.DraftClass != null).GroupBy(id => Scouting.RegionOf(league, league.Players[id])).ToDictionary(g => g.Key, g => g.Count());
            var page = new ScoutsPage { Payroll = Scouting.Payroll(team), Season = league.Season, Day = league.Day, CanFollow = league.Phase != "offseason" };
            page.FollowNote = page.CanFollow ? null
                : league.Offseason?.Stage is "draft" or "fantasy-draft" ? "This class has stopped playing: the draft is on. Next season's class takes the ice on opening night."
                : "Next season's draft class takes the ice on opening night. Until then you can plan regions; prospects can be followed once the season starts.";
            if (team.Staff != null && team.Staff.TryGet("scout", out var head) && head != null) page.Head = (head.Name, head.Rating);
            if (Scouting.PlanWindow(league) is { } w) page.Window = (w.Weeks, w.NextSeason);
            foreach (var (id, name, leagues) in MinorLeague.Regions)
                page.Regions.Add(new RegionRow
                {
                    Id = id, Name = name, Leagues = leagues, Sure = Scouting.RegionConfidence(league, team.Id, id), Prospects = counts.TryGetValue(id, out var n) ? n : 0,
                    Here = (team.Scouts ?? new List<Scout>()).Where(s => where.TryGetValue(s.Id, out var at) && at == id).Select(s => s.Name).ToList(),
                    Reads = Scouting.RegionReads(league, team.Id, id).Select(x => (team.Scouts?.Find(s => s.Id == x.ScoutId)?.Name ?? "A former scout", x.Read)).ToList(),
                });
            foreach (var s in team.Scouts ?? new List<Scout>())
            {
                var r = Row(s);
                r.RegionId = where.TryGetValue(s.Id, out var region) ? region : null;
                if (r.RegionId != null) r.PerDay = Scouting.Rate(team, s, r.RegionId);
                r.Settlement = Js.Round(s.Salary * Math.Max(0, s.YearsLeft - 1) / 2);
                r.Assignment = s.Assignment;
                if (s.Assignment == "players" && s.Targets != null)
                {
                    r.FollowsIn = s.Targets.League;
                    r.Following = Scouting.Targets(league, s).Select(p => (HomePage.Named(league, p.Id)!, Scouting.Confidence(league, team.Id, p))).ToList();
                }
                Trips(league, s, r);
                page.Scouts.Add(r);
            }
            page.Pool = (league.ScoutPool ?? new List<Scout>()).Select(Row).OrderByDescending(s => s.Skill).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
            return page;
        });

        private static ScoutRow Row(Scout s) => new ScoutRow
        {
            Id = s.Id, Name = s.Name, Skill = s.Skill, Salary = s.Salary, YearsLeft = s.YearsLeft, Best = Scouting.Ceiling(s.Skill),
            Knows = MinorLeague.Regions.Select(x => s.Familiarity.Or(x.Id, 0)).ToArray(),
        };

        private static void Trips(League league, Scout s, ScoutRow r)
        {
            if (s.Plan == null) return;
            var now = Scouting.CurrentLeg(league, s);
            var day = s.Plan.StartDay;
            r.TripsNextSeason = s.Plan.Season > league.Season;
            for (var i = 0; i < s.Plan.Legs.Count; i++)
            {
                var l = s.Plan.Legs[i];
                r.Trips.Add(new TripRow
                {
                    Weeks = l.Weeks, From = day, To = day + l.Weeks * 7 - 1, Where = l.Assignment, LeagueName = l.Targets?.League ?? "", Now = now?.Index == i, Done = i < now?.Index,
                    Players = (l.Targets?.Ids ?? new List<string>()).Where(league.Players.Has).Select(id => HomePage.Named(league, id)!).ToList(),
                });
                day += l.Weeks * 7;
            }
        }
    }

    public sealed class FantasyRow
    {
        public PlayerInfo Player = null!;
        /// <summary>What the player's scouts think he could be, and what he's worth to the team, for the order.</summary>
        public double Ceiling, Worth;
        /// <summary>Why the player can't take him now. Null if they can.</summary>
        public string? Problem;
    }

    /// <summary>Every team picking its men from one pool before a new league begins. The twin of routers/offseason.ts's fantasyBoard.</summary>
    public sealed class FantasyPage
    {
        public bool Started, Done;
        public int Current, Rounds;
        /// <summary>Where the league goes from there: "season", "re-sign" or "draft".</summary>
        public string Then = "";
        public List<PickRow> Picks = new List<PickRow>();
        public PickRow? Now => Current < Picks.Count ? Picks[Current] : null;
        public bool MyTurn => Started && !Done && Now?.Mine == true;
        public PickRow? MyNext => Picks.Skip(Current).FirstOrDefault(p => p.Mine);
        public int MyPicksLeft => Picks.Skip(Current).Count(p => p.Mine);
        public List<FantasyRow> Players = new List<FantasyRow>();
        public List<PlayerInfo> Mine = new List<PlayerInfo>();
        /// <summary>The cap in the season the picks are for.</summary>
        public double Payroll, Cap, Room, Season;
        public int Forwards, Defense, Goalies;
        /// <summary>The computer picks for the player.</summary>
        public bool Auto;
        public List<string> MyList = new List<string>();

        internal static FantasyPage? Of(League league, Team? mine) => league.Fantasy == null ? null : Memo.Within(() =>
        {
            var f = league.Fantasy!;
            var page = new FantasyPage { Started = f.Started, Done = f.Done == true, Current = (int)f.Current, Rounds = FantasyDrafts.Rounds, Then = f.Then, Cap = Contracts.CapFor(league), Season = Contracts.CapSeason(league) };
            foreach (var p in f.Picks)
                page.Picks.Add(new PickRow
                {
                    Round = p.Round, Overall = p.Overall, Team = new TeamInfo(league.Teams[p.TeamId]), Mine = p.TeamId == mine?.Id,
                    Player = string.IsNullOrEmpty(p.PlayerId) || !league.Players.TryGet(p.PlayerId!, out var man) ? null : PlayerInfo.Of(league, man, mine),
                });
            var viewer = mine?.Id ?? league.Teams.Keys()[0];
            if (!page.Done)
                page.Players = FantasyDrafts.Available(league).Select(p => new FantasyRow
                {
                    Player = PlayerInfo.Of(league, p, mine), Ceiling = Drafts.ScoutedPotential(league, mine?.Id ?? "league", p), Worth = FantasyDrafts.Value(league, viewer, p),
                    Problem = mine == null ? null : FantasyDrafts.Problem(league, mine.Id, p),
                }).OrderByDescending(r => r.Worth).ThenBy(r => r.Player.Id, StringComparer.Ordinal).ToList();
            if (mine == null) return page;
            page.Mine = mine.Roster.Where(league.Players.Has).Select(id => PlayerInfo.Of(league, league.Players[id], mine)).OrderByDescending(p => p.Overall).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
            (page.Goalies, page.Defense) = (page.Mine.Count(p => p.Goalie), page.Mine.Count(p => p.Pos == "D"));
            page.Forwards = page.Mine.Count - page.Goalies - page.Defense;
            (page.Payroll, page.Room) = (Contracts.Payroll(league, mine), Contracts.CapRoom(league, mine));
            page.Auto = f.Auto.Or(mine.Id, false);
            if (f.Lists != null && f.Lists.TryGet(mine.Id, out var list)) page.MyList = list.Where(id => league.Players.TryGet(id, out var p) && p.InFantasyPool == true).ToList();
            return page;
        });
    }

    /// <summary>A league's own rules, but for the sliders.</summary>
    public sealed class RulesPage
    {
        /// <summary>The day trades stop, and the last day of the regular season.</summary>
        public double DeadlineDay, LastDay;
        /// <summary>The one it would be if nobody had chosen.</summary>
        public double UsualDeadline;
        /// <summary>Games can be played by hand: on or off, the easiest level that counts, and the shortest periods in minutes.</summary>
        public bool Play;
        public string Easiest = "";
        public double Shortest;
        /// <summary>In a friends' league: how many hours it waits for somebody's game, whether games between managers can be played, and whether trades need the commissioner's word.</summary>
        public double Hours;
        public bool Versus, Review;
        /// <summary>The trades waiting for that word. (On the trades page too, for a commissioner with a team.)</summary>
        public List<DealRow> ToApprove = new List<DealRow>();
        public static readonly IReadOnlyList<double> Waits = new double[] { 1, 2, 3, 6, 12, 24 };
        public static readonly IReadOnlyList<string> Levels = new[] { "rookie", "pro", "allstar", "superstar" };
        public static readonly IReadOnlyList<double> Minutes = new double[] { 3, 5, 10, 20 };

        internal static RulesPage Of(League league)
        {
            var last = GameDay.LastDay(league);
            var p = league.Settings.Playable;
            return new RulesPage
            {
                ToApprove = ((IEnumerable<TradeProposal>?)league.Trades ?? Array.Empty<TradeProposal>()).Where(t => t.Status == "awaiting-approval").Select(t => DealRow.Of(league, null, t)).ToList(),
                LastDay = last == 0 ? 181 : last, DeadlineDay = Trades.Deadline(league), UsualDeadline = Js.Round(last * 0.78),
                Play = p?.On ?? true, Easiest = p?.MinDifficulty ?? "rookie", Shortest = p?.MinMinutes ?? 5,
                Hours = p?.Hours ?? 3, Versus = p?.VersusManagers ?? false, Review = league.Settings.TradeReview == "commissioner",
            };
        }
    }
}
