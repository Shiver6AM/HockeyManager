using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A player among all the others, with his numbers for a season or for all of them.</summary>
    public sealed class StatsRow
    {
        public PlayerRef Player = null!;
        /// <summary>The team he played for then, or is on now.</summary>
        public TeamInfo? Team;
        /// <summary>As he is now. Null once he has retired.</summary>
        public PlayerInfo? Now;
        /// <summary>His age that season. For all of them, his age now.</summary>
        public double? Age;
        /// <summary>He hadn't played a season's worth in the league before.</summary>
        public bool Rookie;
        public SkaterLine? Skater;
        public GoalieLine? Goalie;
    }

    /// <summary>A trophy and who has it.</summary>
    public sealed class AwardInfo
    {
        public string Trophy = "", Note = "";
        /// <summary>Null for one that a team wins.</summary>
        public PlayerRef? Player;
        public TeamInfo? Team;

        internal static List<AwardInfo> Of(League league, JsMap<AwardWinner> awards) => awards.Entries().Select(a => new AwardInfo
        {
            Trophy = a.Key.EndsWith(" Trophy", StringComparison.Ordinal) ? a.Key.Substring(0, a.Key.Length - 7) : a.Key, Note = a.Value.Note, Player = string.IsNullOrEmpty(a.Value.PlayerId) ? null : HomePage.Named(league, a.Value.PlayerId!),
            Team = league.Teams.TryGet(a.Value.TeamId, out var t) ? new TeamInfo(t) : null,
        }).ToList();
    }

    /// <summary>Which numbers to look at.</summary>
    public sealed class StatsAsk
    {
        /// <summary>Null for the season that's on.</summary>
        public double? Season;
        /// <summary>Every season together, retired players too.</summary>
        public bool AllTime;
        public bool Playoffs;
    }

    /// <summary>Everybody's numbers. The twin of data.leaders on the website.</summary>
    public sealed class StatsPage
    {
        public double Season;
        public bool AllTime, Playoffs;
        /// <summary>The seasons there are numbers for, the latest first.</summary>
        public List<double> Seasons = new List<double>();
        public List<StatsRow> Skaters = new List<StatsRow>(), Goalies = new List<StatsRow>();
        public List<AwardInfo> Awards = new List<AwardInfo>();

        internal static StatsPage Of(League league, StatsAsk ask, Team? viewer) => Memo.Within(() =>
        {
            var now = !ask.AllTime && (ask.Season ?? league.Season) == league.Season;
            var page = new StatsPage
            {
                Season = ask.Season ?? league.Season, AllTime = ask.AllTime, Playoffs = ask.Playoffs,
                Seasons = league.History.Select(h => h.Season).Append(league.Season).Distinct().OrderByDescending(s => s).ToList(),
                Awards = ask.AllTime ? new List<AwardInfo>() : AwardInfo.Of(league, now ? league.Awards : league.History.Find(h => h.Season == ask.Season)?.Awards ?? new JsMap<AwardWinner>()),
            };
            var teams = league.Teams.Values().ToDictionary(t => t.Id, t => new TeamInfo(t));
            TeamInfo? Info(string? id) => id != null && teams.TryGetValue(id, out var t) ? t : null;

            if (now)
            {
                var (skaters, goalies) = ask.Playoffs ? (league.PlayoffSkaterStats, league.PlayoffGoalieStats) : (league.SkaterStats, league.GoalieStats);
                // Everyone in the league and its farm teams, and whoever is free to sign: not only those who have played.
                foreach (var p in league.Players.Values())
                {
                    var (s, g) = (skaters.Or(p.Id, null!), goalies.Or(p.Id, null!));
                    if (s == null && g == null && (ask.Playoffs || p.TeamId == null && (p.ProspectOf != null || Scouting.IsDraftClass(p)))) continue;
                    var info = PlayerInfo.Seen(league, p, viewer);
                    (p.Pos == "G" ? page.Goalies : page.Skaters).Add(new StatsRow
                    {
                        Player = HomePage.Named(league, p.Id), Team = Info(p.TeamId), Now = info, Age = info.Age, Skater = s is { Gp: > 0 } ? new SkaterLine(s) : null, Goalie = g is { Gp: > 0 } ? new GoalieLine(g) : null,
                        Rookie = (s is { Gp: > 0 } || g is { Gp: > 0 }) && IsRookie(league, p.Id, p.BirthYear, league.Season),
                    });
                }
            }
            else
                foreach (var (id, name, pos, team, gone, lines) in RecordsPage.Careers(league))
                {
                    var some = ask.AllTime ? lines : lines.Where(l => l.Season == ask.Season).ToList();
                    var s = Sum(some.Select(l => ask.Playoffs ? l.PlayoffSkater : l.Skater));
                    var g = Sum(some.Select(l => ask.Playoffs ? l.PlayoffGoalie : l.Goalie));
                    if (s.Gp == 0 && g.Gp == 0) continue;
                    var p = gone ? null : league.Players[id];
                    var born = p?.BirthYear ?? league.Retired![id].BirthYear;
                    (pos == "G" ? page.Goalies : page.Skaters).Add(new StatsRow
                    {
                        Player = new PlayerRef { Id = id, Name = name, LastName = p?.LastName ?? name, Pos = pos, TeamId = team }, Team = Info(ask.AllTime ? team : some[0].TeamId),
                        Now = p == null ? null : PlayerInfo.Seen(league, p, viewer), Age = ask.AllTime ? p == null ? (double?)null : Ratings.Age(p, league.Season) : some[0].Age,
                        Rookie = !ask.AllTime && IsRookie(league, id, born, ask.Season!.Value), Skater = s.Gp > 0 ? new SkaterLine(s) : null, Goalie = g.Gp > 0 ? new GoalieLine(g) : null,
                    });
                }
            page.Skaters = page.Skaters.OrderByDescending(r => r.Skater?.P ?? -1).ThenByDescending(r => r.Skater?.G ?? 0).ThenBy(r => r.Skater?.Gp ?? 0).ThenByDescending(r => r.Now?.Overall ?? 0).ThenBy(r => r.Player.Id, StringComparer.Ordinal).ToList();
            page.Goalies = page.Goalies.OrderByDescending(r => r.Goalie?.W ?? -1).ThenByDescending(r => r.Goalie?.SavePct ?? 0).ThenByDescending(r => r.Now?.Overall ?? 0).ThenBy(r => r.Player.Id, StringComparer.Ordinal).ToList();
            return page;
        });

        /// <summary>As the Calder Trophy has it: 26 or younger, with no earlier season of 25 games (10 for a goalie).</summary>
        private static bool IsRookie(League league, string id, double born, double season)
        {
            if (season - born > 26) return false;
            var past = league.CareerStats != null && league.CareerStats.TryGet(id, out var lines) ? lines : league.Retired != null && league.Retired.TryGet(id, out var r) ? r.Career : null;
            return past == null || !past.Any(c => c.Season < season && ((c.Skater?.Gp ?? 0) >= 25 || (c.Goalie?.Gp ?? 0) >= 10));
        }

        private static SkaterSeasonStats Sum(IEnumerable<SkaterSeasonStats?> all)
        {
            var t = new SkaterSeasonStats();
            foreach (var s in all)
            {
                if (s == null) continue;
                (t.Gp, t.G, t.A, t.Pm, t.Pim, t.Sog, t.Ppg, t.Ppa) = (t.Gp + s.Gp, t.G + s.G, t.A + s.A, t.Pm + s.Pm, t.Pim + s.Pim, t.Sog + s.Sog, t.Ppg + s.Ppg, t.Ppa + s.Ppa);
                (t.Shg, t.Gwg, t.Hits, t.Blk, t.Fow, t.Fol, t.Toi) = (t.Shg + s.Shg, t.Gwg + s.Gwg, t.Hits + s.Hits, t.Blk + s.Blk, t.Fow + s.Fow, t.Fol + s.Fol, t.Toi + s.Toi);
            }
            return t;
        }

        private static GoalieSeasonStats Sum(IEnumerable<GoalieSeasonStats?> all)
        {
            var t = new GoalieSeasonStats();
            foreach (var g in all)
                if (g != null) (t.Gp, t.Gs, t.W, t.L, t.Otl, t.Sa, t.Ga, t.So, t.Toi) = (t.Gp + g.Gp, t.Gs + g.Gs, t.W + g.W, t.L + g.L, t.Otl + g.Otl, t.Sa + g.Sa, t.Ga + g.Ga, t.So + g.So, t.Toi + g.Toi);
            return t;
        }
    }

    /// <summary>A player outside the league, and his season there.</summary>
    public sealed class MinorRow
    {
        /// <summary>Of a player who can still be drafted, only what the scouts have seen.</summary>
        public PlayerInfo Player = null!;
        public string Club = "", LeagueName = "";
        public double Age, Gp, G, A, Pim, W, Sa, Ga, So;
        public double P => G + A;
        public double? SavePct => Sa > 0 ? 1 - Ga / Sa : (double?)null;
        /// <summary>Whose prospect he is or was then.</summary>
        public TeamInfo? Org;
        public (double Season, double Round, double Overall)? Draft;
        public bool CanWatch, Watched;
    }

    /// <summary>The best outside the league: prospects who have been drafted, or players who haven't yet. The twin of data.minorLeaders.</summary>
    public sealed class MinorsPage
    {
        public double Season;
        public List<double> Seasons = new List<double>();
        /// <summary>The hundred top scorers, and the thirty goalies with the most wins.</summary>
        public List<MinorRow> Skaters = new List<MinorRow>(), Goalies = new List<MinorRow>();
        /// <summary>How many are on the player's list of prospects to watch.</summary>
        public int Watching;

        internal static MinorsPage Of(League league, bool undrafted, double? season, Team? viewer) => Memo.Within(() =>
        {
            var page = new MinorsPage { Season = season ?? league.Season, Seasons = league.History.Select(h => h.Season).Append(league.Season).Distinct().OrderByDescending(s => s).ToList() };
            var rows = new List<MinorRow>();
            void Add(Player p, MinorLine s, double age, string where, string? club, string? org)
            {
                var r = new MinorRow { Player = PlayerInfo.Seen(league, p, viewer), LeagueName = where, Club = club ?? "", Age = age, Gp = s.Gp, G = s.G, A = s.A, Pim = s.Pim, W = s.W ?? 0, Sa = s.Sa ?? 0, Ga = s.Ga ?? 0, So = s.So ?? 0 };
                if (org != null && league.Teams.TryGet(org, out var t)) r.Org = new TeamInfo(t);
                if (p.Draft is { } d) r.Draft = (d.Season, d.Round, d.Overall);
                r.CanWatch = undrafted && viewer != null && p.TeamId == null && p.ProspectOf == null && p.Draft == null;
                r.Watched = r.CanWatch && viewer!.Watchlist?.Contains(p.Id) == true;
                rows.Add(r);
            }
            foreach (var p in league.Players.Values())
            {
                if (page.Season == league.Season && !(league.Phase == "offseason" && league.Offseason != null))
                {
                    if (league.ProspectStats == null || !league.ProspectStats.TryGet(p.Id, out var s) || s.Gp == 0) continue;
                    if (undrafted ? p.Draft != null || p.TeamId != null || p.ProspectOf != null : p.Draft == null || p.ProspectOf == null && p.Farm != true) continue;
                    var plays = p.Farm == true && p.TeamId != null ? (League: "AHL", Team: Farm.Affiliate(league, league.Teams[p.TeamId]).City) : (MinorLeague.Of(league, p) is var m ? (League: m.League, Team: m.Team) : default);
                    Add(p, s, Ratings.Age(p, league.Season), string.IsNullOrEmpty(s.League) ? plays.League : s.League, string.IsNullOrEmpty(s.Team) ? plays.Team : s.Team, p.ProspectOf ?? p.TeamId);
                    continue;
                }
                // A season that's over. A player picked the summer after it hadn't been drafted yet.
                if (league.CareerStats == null || !league.CareerStats.TryGet(p.Id, out var lines)) continue;
                var before = p.Draft != null && p.Draft.Season < page.Season;
                foreach (var l in lines)
                    if (l.Season == page.Season && l.Minor is { Gp: > 0 } then && (undrafted ? !before && !(l.Skater?.Gp > 0) && !(l.Goalie?.Gp > 0) : before)) Add(p, then, l.Age, then.League, then.Team, l.OrgId);
            }
            page.Skaters = rows.Where(r => !r.Player.Goalie).OrderByDescending(r => r.P).ThenByDescending(r => r.G).ThenBy(r => r.Gp).ThenBy(r => r.Player.Id, StringComparer.Ordinal).Take(100).ToList();
            page.Goalies = rows.Where(r => r.Player.Goalie && r.Gp >= 5).OrderByDescending(r => r.W).ThenByDescending(r => r.SavePct).ThenBy(r => r.Player.Id, StringComparer.Ordinal).Take(30).ToList();
            page.Watching = viewer?.Watchlist?.Count(id => league.Players.TryGet(id, out var p) && p.TeamId == null && p.ProspectOf == null) ?? 0;
            return page;
        });
    }
}
