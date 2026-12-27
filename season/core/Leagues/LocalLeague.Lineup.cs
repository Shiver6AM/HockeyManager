using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // The player's lines and how the team plays. The twins of data.ts's setLines, setLinePins and setTactics.
    public sealed partial class LocalLeague
    {

        public Task SetLines(Lines lines) => Change(league =>
        {
            var team = Ours(league);
            var next = lines.Copy();
            // (The lines as they are only take over from the coach: whoever is hurt can be seen to after.)
            if (!LineupPage.Same(next, team.Lines) && LineupPage.Wrong(league, team, next) is { } why) throw No(why);
            team.Lines = next;
            team.AutoLines = false;
        });

        public Task PlaceNobody() => Change(league =>
        {
            var team = Ours(league);
            team.LinePins = new JsMap<LinePin>();
            Rebuilt(league, team, "");
        });

        public Task SetSystem(string group, string choice) => Change(league => SetSystem(league, Ours(league), group, choice));

        public Task FillInLines() => Change(league => CoachesLines(league));

        public Task FillInUnits() => Change(league => BestUnits(league));

        public Task<string> Place(string playerId, string? where, string? position) => Change(league => PlaceHim(league, playerId, where, position));

        public Task CoachPicksSystems() => Change(league => CoachesSystems(league));
    }
}
