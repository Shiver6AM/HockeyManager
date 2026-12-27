using System.Threading.Tasks;

namespace HockeyGM.Season
{
    /// <summary>Playing the team's own games on the ice.</summary>
    public sealed partial class LocalLeague
    {
        // (Nothing is written down when a game is started: until its result is in, the league hasn't changed, so leaving it
        // half way costs nothing and the same game is there again.)
        public Task<string> PlayOwnGame(string level, double minutes, System.Collections.Generic.IReadOnlyList<Chair>? people = null) => Read(league =>
        {
            var team = Ours(league);
            var own = PlayedGames.Next(league, team) ?? throw No("Your team has no game to play");
            if (own.Why != null) throw No(own.Why);
            var levels = new System.Collections.Generic.List<string>(RulesPage.Levels);
            if (levels.IndexOf(level) < 0) throw No("No such level");
            if (levels.IndexOf(level) < levels.IndexOf(own.Easiest)) throw No("This league asks for a harder level than that");
            if (minutes < own.Shortest) throw No($"This league asks for periods of {Js.Text(own.Shortest)} minutes or more");
            return PlayedGames.Setup(Another(league), own.Id, level, own.Home ? "home" : "away", minutes);
        });

        public Task BookOwnGame(string result) => Change(league => PlayedGames.Book(league, Another(league), Ours(league), result, Me));

        public Task<string> WatchOnIce(double gameId, double? from) => Read(league => PlayedGames.ToWatch(Another(league), gameId, from));

        public Task BookWatched(string result) => Change(league => PlayedGames.BookWatched(league, Another(league), result));
    }
}
