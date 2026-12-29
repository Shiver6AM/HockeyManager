using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // The league's own pages: standings, schedule, games, numbers and news.
    public sealed partial class LocalLeague
    {

        public Task<WatchedGame> Watch(double gameId) => Change(league => WatchedGame.Of(league, gameId));
        public Task WatchOn(WatchedGame game) => Task.CompletedTask;
        public Task RunWatch(string what, double speed = 0) => Task.CompletedTask;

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
