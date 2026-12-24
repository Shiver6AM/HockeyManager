using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A move somewhere in the league: a trade, a signing, an injury, a man sent down.</summary>
    public sealed class MoveInfo
    {
        public double Season, Day;
        /// <summary>"trade", "signing", "injury", "call-up"...</summary>
        public string Kind = "", Note = "";
        public TeamInfo? Team;
        public PlayerRef? Player;
    }

    /// <summary>What has happened. The twin of life.news and data.transactions on the website.</summary>
    public sealed class NewsPage
    {
        /// <summary>Newest first.</summary>
        public List<NewsInfo> Stories = new List<NewsInfo>();
        public List<MoveInfo> Moves = new List<MoveInfo>();
        /// <summary>Who the first story is about, for a face to put to it.</summary>
        public PlayerInfo? Lead;

        internal static NewsPage Of(League league, string? teamId, Team? viewer) => Memo.Within(() =>
        {
            var page = new NewsPage
            {
                Stories = Enumerable.Reverse(league.News ?? new List<NewsItem>()).Where(n => teamId == null || n.TeamIds.Contains(teamId)).Take(150).Select(n => NewsInfo.Of(league, n)).ToList(),
                Moves = Enumerable.Reverse(league.Transactions).Where(t => teamId == null || t.TeamId == teamId || t.TeamIds?.Contains(teamId) == true).Take(200).Select(t => new MoveInfo
                {
                    Season = t.Season, Day = t.Day, Kind = t.Type, Note = t.Note, Team = league.Teams.TryGet(t.TeamId, out var team) ? new TeamInfo(team) : null, Player = string.IsNullOrEmpty(t.PlayerId) ? null : HomePage.Named(league, t.PlayerId),
                }).ToList(),
            };
            // The story to lead with: the latest that isn't an injury, or whatever there is.
            var first = page.Stories.FindIndex(s => s.Kind != "injury");
            if (first > 0)
            {
                page.Stories.Insert(0, page.Stories[first]);
                page.Stories.RemoveAt(first + 1);
            }
            if (page.Stories.Count > 0 && page.Stories[0].Players.FirstOrDefault() is { } about && league.Players.TryGet(about.Id, out var p)) page.Lead = PlayerInfo.Seen(league, p, viewer);
            return page;
        });
    }

    /// <summary>A season that's over.</summary>
    public sealed class PastSeason
    {
        public double Season;
        public TeamInfo? Champion, RunnerUp;
        public List<AwardInfo> Awards = new List<AwardInfo>();
    }

    /// <summary>The league's past. The twin of life.history on the website.</summary>
    public sealed class HistoryPage
    {
        /// <summary>The latest first.</summary>
        public List<PastSeason> Seasons = new List<PastSeason>();
        public List<(TeamInfo Team, int Won)> Titles = new List<(TeamInfo, int)>();
        public List<(PlayerRef Player, double Inducted, string Summary, TeamInfo? Team)> HallOfFame = new List<(PlayerRef, double, string, TeamInfo?)>();
        /// <summary>The ten best of all time, retired men too.</summary>
        public List<LeaderInfo> Points = new List<LeaderInfo>(), Goals = new List<LeaderInfo>(), Wins = new List<LeaderInfo>();
        /// <summary>Those of them who have retired, and have no page.</summary>
        public HashSet<string> Gone = new HashSet<string>();

        internal static HistoryPage Of(League league)
        {
            TeamInfo? Info(string? id) => !string.IsNullOrEmpty(id) && league.Teams.TryGet(id!, out var t) ? new TeamInfo(t) : null;
            var page = new HistoryPage
            {
                Seasons = Enumerable.Reverse(league.History).Select(h => new PastSeason { Season = h.Season, Champion = Info(h.Champion), RunnerUp = Info(h.RunnerUp), Awards = AwardInfo.Of(league, h.Awards) }).ToList(),
                Titles = league.History.Where(h => Info(h.Champion) != null).GroupBy(h => h.Champion!).Select(g => (Info(g.Key)!, g.Count())).OrderByDescending(t => t.Item2).ToList(),
                HallOfFame = Enumerable.Reverse(league.HallOfFame ?? new List<HallOfFamer>()).Select(h => (new PlayerRef { Id = h.PlayerId, Name = h.Name, LastName = h.Name, Pos = h.Pos }, h.Inducted, h.Summary, Info(h.LastTeamId))).ToList(),
            };
            var all = RecordsPage.Careers(league).Select(c => (Who: new PlayerRef { Id = c.Id, Name = c.Name, LastName = c.Name, Pos = c.Pos, TeamId = c.Team }, c.Gone,
                Gp: c.Lines.Sum(l => (l.Skater?.Gp ?? 0) + (l.Goalie?.Gp ?? 0)), G: c.Lines.Sum(l => l.Skater?.G ?? 0), A: c.Lines.Sum(l => l.Skater?.A ?? 0), W: c.Lines.Sum(l => l.Goalie?.W ?? 0))).ToList();
            List<LeaderInfo> Top(Func<(PlayerRef Who, bool Gone, double Gp, double G, double A, double W), double> by) =>
                all.Where(x => by(x) > 0).OrderByDescending(by).ThenBy(x => x.Gp).Take(10).Select(x => new LeaderInfo { Player = x.Who, Gp = x.Gp, Value = by(x) }).ToList();
            (page.Points, page.Goals, page.Wins) = (Top(x => x.G + x.A), Top(x => x.G), Top(x => x.W));
            foreach (var x in all)
                if (x.Gone) page.Gone.Add(x.Who.Id);
            foreach (var h in page.HallOfFame)
                if (!league.Players.Has(h.Player.Id)) page.Gone.Add(h.Player.Id);
            return page;
        }
    }

    /// <summary>A part of the summer, in the order they come.</summary>
    public sealed class SummerStep
    {
        public string Name = "", Note = "";
        /// <summary>It's what's on now, or it's over.</summary>
        public bool Now, Done;
    }

    /// <summary>The summer: what's on, who got better and worse, who retired, the lottery. The twin of offseason.overview on the website.</summary>
    public sealed class SummerPage
    {
        /// <summary>It's on. If not, only the steps are there, for what's to come.</summary>
        public bool On;
        /// <summary>The season that has just ended.</summary>
        public double Season;
        public List<SummerStep> Steps = new List<SummerStep>();
        /// <summary>Who changed the most over the summer: what he was, what he is, and what they said of his season.</summary>
        public List<(PlayerInfo Player, double Was, double Is, string? Season)> Up = new List<(PlayerInfo, double, double, string?)>(), Down = new List<(PlayerInfo, double, double, string?)>();
        public List<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)> Retired = new List<(PlayerRef, TeamInfo?, double, double, double)>();
        /// <summary>The teams in the lottery, the worst first: their chance of a draw, where they pick once it's drawn, and who has the pick if they traded it.</summary>
        public List<(TeamInfo Team, double Odds, int? Pick, TeamInfo? Owner)> Lottery = new List<(TeamInfo, double, int?, TeamInfo?)>();
        public bool Drawn;
        /// <summary>The player's own men whose deals are up, and how many of them nothing has been decided about.</summary>
        public int Expiring, Undecided;

        internal static SummerPage Of(League league, Team? mine) => Memo.Within(() =>
        {
            var os = league.Phase == "offseason" ? league.Offseason : null;
            var page = new SummerPage { On = os != null, Season = os?.Season ?? league.Season };
            var stage = os?.Stage;
            var order = new List<string> { "lottery", "draft", "re-sign", "free-agency", "training-camp" };
            if (league.Fantasy != null && league.Fantasy.Done != true || stage == "fantasy-draft") order = new List<string> { "fantasy-draft", "free-agency", "training-camp" };
            var drawn = os == null || os.Draft.LotteryHeld != false;
            var at = stage == null ? -1 : stage == "draft" && !drawn ? order.IndexOf("lottery") : order.IndexOf(stage);
            if (os != null)
            {
                page.Expiring = mine == null ? 0 : os.Expiring.Keys().Count(id => league.Players.TryGet(id, out var p) && p.TeamId == mine.Id);
                page.Undecided = mine == null ? 0 : os.Expiring.Keys().Count(id => league.Players.TryGet(id, out var p) && p.TeamId == mine.Id && p.Extension == null && !os.Resign.Has(id));
            }
            for (var i = 0; i < order.Count; i++)
                page.Steps.Add(new SummerStep
                {
                    Now = i == at, Done = i < at,
                    Name = order[i] switch { "fantasy-draft" => "Fantasy draft", "lottery" => "Lottery", "draft" => "Draft", "re-sign" => "Keeping your own", "free-agency" => "Free agency", _ => "Training camp" },
                    Note = order[i] switch
                    {
                        "fantasy-draft" => "Every team picks its men from scratch", "lottery" => "Right after the Final", "draft" => $"{Js.Text(Drafts.Rounds)} rounds",
                        "re-sign" => i == at && os!.ResignDay is double d ? $"Day {Js.Text(d)} of {Js.Text(Offseason.ResignDays)}" : $"{Js.Text(Offseason.ResignDays)} days",
                        "free-agency" => i == at ? $"Day {Js.Text(Calendar.FreeDay(os!))} of {Js.Text(FreeAgency.Days)}" : $"{Js.Text(FreeAgency.Days)} days", _ => $"Down to {Farm.ActiveMax} men",
                    },
                });
            page.Steps.Add(new SummerStep { Name = "Opening night", Note = $"{Js.Text(page.Season + 1)}-{(int)(page.Season + 2) % 100:00}" });
            if (os == null) return page;

            var changed = os.Development.Entries().Where(d => league.Players.TryGet(d.Key, out var p) && (p.TeamId ?? p.ProspectOf) != null).Select(d => (d.Key, Was: d.Value.Item1, Is: d.Value.Item2)).ToList();
            (PlayerInfo, double, double, string?) Row((string Key, double Was, double Is) d) =>
                (PlayerInfo.Of(league, league.Players[d.Key], mine), d.Was, d.Is, os.Performance != null && os.Performance.TryGet(d.Key, out var how) ? Performance.Label(how.Item1) : null);
            page.Up = changed.Where(d => d.Is > d.Was).OrderByDescending(d => d.Is - d.Was).ThenByDescending(d => d.Is).Take(10).Select(Row).ToList();
            page.Down = changed.Where(d => d.Is < d.Was).OrderBy(d => d.Is - d.Was).ThenByDescending(d => d.Was).Take(8).Select(Row).ToList();
            TeamInfo? Info(string? id) => !string.IsNullOrEmpty(id) && league.Teams.TryGet(id!, out var t) ? new TeamInfo(t) : null;
            page.Retired = (league.Retired?.Values() ?? new List<RetiredPlayer>()).Where(r => r.RetiredAfter == os.Season).OrderByDescending(r => r.PeakOverall).ThenBy(r => r.Id, StringComparer.Ordinal).Take(16)
                .Select(r => (new PlayerRef { Id = r.Id, Name = r.Name, LastName = r.Name, Pos = r.Pos }, Info(r.LastTeamId), r.PeakOverall, (double)Prospects.ProSeasons(r.Career).Count, r.Career.Sum(c => c.Skater == null ? 0 : c.Skater.G + c.Skater.A))).ToList();
            page.Drawn = drawn;
            foreach (var (id, odds) in os.Draft.LotteryOdds ?? new List<(string, double)>())
            {
                var pick = os.Draft.Picks.FindIndex(p => p.Round == 1 && p.OriginalTeamId == id);
                page.Lottery.Add((new TeamInfo(league.Teams[id]), odds, drawn && pick >= 0 ? pick + 1 : (int?)null, pick >= 0 && os.Draft.Picks[pick].TeamId != id ? Info(os.Draft.Picks[pick].TeamId) : null));
            }
            return page;
        });
    }
}
