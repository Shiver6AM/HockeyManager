using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // The league's own pages: standings, schedule, games, numbers and news.
    public sealed partial class LocalLeague
    {
        private const int MostWatched = 100;

        /// <summary>What the player's team did in games that have been read already. (They don't change, and there are 82 a season.)</summary>
        private readonly Dictionary<(double Season, double Game, string Team), GameNote> _notes = new Dictionary<(double, double, string), GameNote>();

        public Task<StandingsPage> Standings() => Read(league => StandingsPage.Of(league, Mine(league)));

        public Task<SchedulePage> Schedule() => Read(league =>
        {
            var mine = Mine(league);
            return SchedulePage.Of(league, mine, g =>
            {
                var key = (league.Season, g.Id, mine!.Id);
                if (_notes.TryGetValue(key, out var note)) return note;
                return (g.Result!.Box ?? Box(league.Season, g.Id)) is { } box ? _notes[key] = GameNote.Of(league, box, mine.Id, g.Home == mine.Id) : null;
            });
        });

        public Task<GamePage?> Game(double gameId) => Read(league => GamePage.Of(league, gameId, Mine(league), g => Box(league.Season, g.Id)));

        public Task<WatchedGame> Watch(double gameId) => Change(league => WatchedGame.Of(league, gameId));

        public Task<StatsPage> Stats(StatsAsk ask) => Read(league => StatsPage.Of(league, ask, Mine(league)));

        public Task<MinorsPage> Minors(bool undrafted, double? season = null) => Read(league => MinorsPage.Of(league, undrafted, season, Mine(league)));

        public Task<List<TeamStatsRow>> TeamStats() => Read(league => Memo.Within(() => TeamStatsRow.All(league)));

        public Task<NewsPage> News(string? teamId = null) => Read(league => NewsPage.Of(league, teamId, Mine(league)));

        public Task<HistoryPage> History() => Read(HistoryPage.Of);

        public Task<SummerPage> Summer() => Read(league => SummerPage.Of(league, Mine(league)));

        public Task WatchProspect(string playerId, bool on) => Change(league =>
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            if (p.TeamId != null || p.ProspectOf != null) throw No("Only prospects who haven't been drafted go on that list");
            // (Whoever has been drafted or has left comes off it.)
            var list = (team.Watchlist ?? new List<string>()).Where(id => id != playerId && league.Players.TryGet(id, out var x) && x.TeamId == null && x.ProspectOf == null).ToList();
            if (on)
            {
                if (list.Count >= MostWatched) throw No($"Your list is full ({MostWatched} players)");
                list.Add(playerId);
            }
            team.Watchlist = list;
        });
    }
}
