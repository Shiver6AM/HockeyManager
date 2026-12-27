using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A team in the standings, and what the list of teams says about it.</summary>
    public sealed class StandingRow
    {
        public RecordInfo Record = null!;
        /// <summary>Wins in regulation, and in regulation or overtime.</summary>
        public double Rw, Row;
        public double? PointsPct;
        /// <summary>Where it would come in if the season ended now: "M1", "WC2", or nothing for a team that would miss out.</summary>
        public string Seed = "";
        /// <summary>Its place in its conference's race for the two wild cards. Null for the top three of a division.</summary>
        public int? WildCard;
        /// <summary>In that race: how many points it is ahead of the last one in, or of the first one out for the last one in.</summary>
        public double? FromSpot;
        /// <summary>Its last ten games, the latest last: 'W', 'L' or 'O'.</summary>
        public List<char> Ten = new List<char>();
        public double Rating;
        public bool Mine;
        /// <summary>The man who has scored the most for it, ever.</summary>
        public PlayerRef? Best;
        public double BestPoints, BestGames;
        /// <summary>He has retired, and has no page.</summary>
        public bool BestGone;
        public bool In => Seed != "";
    }

    /// <summary>The standings. The twin of data.standings (and data.teams) on the website.</summary>
    public sealed class StandingsPage
    {
        /// <summary>Best first.</summary>
        public List<StandingRow> Rows = new List<StandingRow>();

        internal static StandingsPage Of(League league, Team? viewer) => Memo.Within(() =>
        {
            var table = Standings.Of(league).ToDictionary(r => r.TeamId);
            var ten = league.Teams.Keys().ToDictionary(id => id, _ => new List<char>());
            foreach (var g in league.Schedule.Where(g => g.Result != null).OrderBy(g => g.Day).ThenBy(g => g.Id))
            {
                var (r, home) = (g.Result!, g.Result!.HomeScore > g.Result.AwayScore);
                ten[home ? g.Home : g.Away].Add('W');
                ten[home ? g.Away : g.Home].Add(r.Overtime || r.Shootout ? 'O' : 'L');
            }
            var best = Best(league);
            var page = new StandingsPage();
            foreach (var r in RecordInfo.Table(league))
            {
                var id = r.Team.Id;
                var row = new StandingRow
                {
                    Record = r, Rw = table[id].Rw, Row = table[id].Row, PointsPct = r.Gp > 0 ? table[id].PointsPct : (double?)null, Ten = ten[id].Skip(ten[id].Count - 10).ToList(),
                    Rating = TeamListing.Rate(league, league.Teams[id]), Mine = viewer?.Id == id,
                };
                if (best.TryGetValue(id, out var b)) (row.Best, row.BestPoints, row.BestGames, row.BestGone) = b;
                page.Rows.Add(row);
            }
            // The top three of each division are in, and the next two of each conference.
            foreach (var conference in page.Rows.GroupBy(r => r.Record.Team.Conference))
            {
                foreach (var r in conference.Where(r => r.Record.DivisionRank <= 3)) r.Seed = $"{r.Record.Team.Division[0]}{r.Record.DivisionRank}";
                var race = conference.Where(r => r.Record.DivisionRank > 3).ToList();
                for (var i = 0; i < race.Count; i++)
                {
                    race[i].WildCard = i + 1;
                    if (i < 2) race[i].Seed = $"WC{i + 1}";
                    if (race.Count > 2) race[i].FromSpot = race[i].Record.Pts - race[i < 2 ? 2 : 1].Record.Pts;
                }
            }
            return page;
        });

        /// <summary>Every team's best scorer of all time.</summary>
        private static Dictionary<string, (PlayerRef, double, double, bool)> Best(League league)
        {
            var best = new Dictionary<string, (PlayerRef Who, double P, double Gp, bool Gone)>();
            foreach (var (id, name, pos, now, gone, lines) in RecordsPage.Careers(league))
                foreach (var team in lines.Where(l => l.TeamId != null && l.Skater is { Gp: > 0 }).GroupBy(l => l.TeamId!))
                {
                    var (p, gp) = (team.Sum(l => l.Skater!.G + l.Skater.A), team.Sum(l => l.Skater!.Gp));
                    if (p > 0 && (!best.TryGetValue(team.Key, out var b) || p > b.P)) best[team.Key] = (new PlayerRef { Id = id, Name = name, LastName = name, Pos = pos, TeamId = now }, p, gp, gone);
                }
            return best;
        }
    }
}
