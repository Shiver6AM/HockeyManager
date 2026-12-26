using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // The player's lines and how the team plays. The twins of data.ts's setLines, setLinePins and setTactics.
    public sealed partial class LocalLeague
    {
        public Task<LineupPage> Lineup() => Read(league => Memo.Within(() => LineupPage.Of(league, Ours(league))));

        public Task SetLines(Lines lines) => Change(league =>
        {
            var team = Ours(league);
            var next = lines.Copy();
            // (The lines as they are only take over from the coach: whoever is hurt can be seen to after.)
            if (!LineupPage.Same(next, team.Lines) && LineupPage.Wrong(league, team, next) is { } why) throw No(why);
            team.Lines = next;
            team.AutoLines = false;
        });

        public Task FillInLines() => Change(league =>
        {
            var team = Ours(league);
            team.Lines = Rosters.RebuildLines(league, team).Lines;
            team.AutoLines = false;
        });

        public Task FillInUnits() => Change(league =>
        {
            var team = Ours(league);
            team.Lines = Lineups.Complete(team.Lines, Farm.ActiveRoster(league, team), team.Tactics, true);
        });

        /// <summary>The coach sets the lines again after a change, if they're his to set.</summary>
        private static string Rebuilt(League league, Team team, string said)
        {
            if (team.AutoLines != true) return said;
            try
            {
                var (lines, up) = Rosters.RebuildLines(league, team);
                team.Lines = lines;
                return up.Count == 0 ? said : $"{said} Short of players, he called up {string.Join(" and ", up.Select(id => Signings.Name(league.Players[id])))}.";
            }
            catch (NotEnoughPlayers)
            {
                return $"{said} He'll set the lines on game day.";
            }
        }

        private static readonly Dictionary<string, string> Places = new Dictionary<string, string>
        {
            ["L1"] = "F", ["L2"] = "F", ["L3"] = "F", ["L4"] = "F", ["top6"] = "F", ["top9"] = "F", ["bottom6"] = "F", ["P1"] = "D", ["P2"] = "D", ["P3"] = "D", ["top4"] = "D", ["G1"] = "G", ["G2"] = "G", ["scratch"] = "FDG",
        };

        public Task<string> Place(string playerId, string? where, string? position) => Change(league =>
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            if (p.TeamId != team.Id) throw No("He doesn't play for you");
            var forward = new[] { "C", "LW", "RW" };
            if (where != null)
            {
                if (!Places.TryGetValue(where, out var of)) throw No("There's no such place");
                var ok = where == "scratch" || (p.Pos == "G" ? of == "G" : of == "D" ? Positions.Plays(p, "D") : of == "F" && forward.Any(x => Positions.Plays(p, x)));
                if (!ok) throw No($"{Signings.Name(p)} can't be placed there");
            }
            if (position != null && (p.Pos == "G" || Array.IndexOf(forward, position) < 0)) throw No("That isn't a position to place him at");
            var pins = team.LinePins ??= new JsMap<LinePin>();
            if (where == null && position == null) pins.Remove(playerId);
            else pins[playerId] = new LinePin { Slot = where, Pos = position };
            return Rebuilt(league, team, where == null && position == null ? $"The coach decides about {p.LastName}." : $"The coach has been told about {p.LastName}.");
        });

        public Task PlaceNobody() => Change(league =>
        {
            var team = Ours(league);
            team.LinePins = new JsMap<LinePin>();
            Rebuilt(league, team, "");
        });

        public Task CoachPicksSystems() => Change(league =>
        {
            var team = Ours(league);
            var best = Systems.Suggest(Farm.ActiveRoster(league, team).Where(p => p.Pos != "G").ToList());
            foreach (var (group, choice) in new[] { ("forecheck", best.Forecheck), ("offense", best.Offense), ("pp", best.Pp), ("pk", best.Pk) }) SetSystem(league, team, group, choice);
        });

        public Task SetSystem(string group, string choice) => Change(league => SetSystem(league, Ours(league), group, choice));

        private static void SetSystem(League league, Team team, string group, string choice)
        {
            var now = team.Tactics ??= Systems.DefaultTactics();
            var to = new Tactics { Forecheck = now.Forecheck, Offense = now.Offense, Pp = now.Pp, Pk = now.Pk, FUsage = now.FUsage, DUsage = now.DUsage };
            bool In(IReadOnlyList<string> all) => all.Contains(choice) ? true : throw No("There's no such way to play");
            switch (group)
            {
                case "forecheck" when In(Systems.Forechecks): to.Forecheck = choice; break;
                case "offense" when In(Systems.Offenses): to.Offense = choice; break;
                case "pp" when In(Systems.PowerPlays): to.Pp = choice; break;
                case "pk" when In(Systems.PenaltyKills): to.Pk = choice; break;
                case "forwards" when In(new[] { "balanced", "top-heavy", "top6", "top9", "roll4" }): to.FUsage = choice; break;
                case "defense" when In(new[] { "balanced", "top2", "top4", "roll3" }): to.DUsage = choice; break;
                default: throw No("There's no such way to play");
            }
            team.Tactics = to;
            if (team.AutoLines == true) Rebuilt(league, team, "");
            // A new formation has other spots on the power play. The rest of the manager's lines stay.
            else if (now.Pp != to.Pp)
            {
                var lines = team.Lines.Copy();
                lines.Pp = new List<List<string>>();
                team.Lines = Lineups.Complete(lines, Farm.ActiveRoster(league, team), to);
            }
        }
    }
}
