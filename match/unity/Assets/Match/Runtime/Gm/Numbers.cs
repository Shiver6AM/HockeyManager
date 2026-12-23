#nullable enable
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Season;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// The numbers on a team's sweaters. The season engine doesn't give players any, so they come from the match's own rule: the
    /// same man always wants the same one, and nobody on a team shares.
    /// </summary>
    public static class Numbers
    {
        private static PlayerSetup Man(string id, string pos, int? number = null) => new PlayerSetup { Id = id, Pos = pos, Number = number };

        public static Dictionary<string, int> Of(IEnumerable<PlayerRef> main) => KitCheck.Numbers(new TeamSetup { Players = main.Select(p => Man(p.Id, p.Pos)).ToList() });

        /// <summary>The main roster first; the farm team's men take what they leave.</summary>
        public static Dictionary<string, int> Of(IReadOnlyCollection<PlayerInfo> all)
        {
            var main = KitCheck.Numbers(new TeamSetup { Players = all.Where(p => !p.Farm).Select(p => Man(p.Id, p.Pos)).ToList() });
            return KitCheck.Numbers(new TeamSetup { Players = all.Select(p => Man(p.Id, p.Pos, main.TryGetValue(p.Id, out var n) ? n : (int?)null)).ToList() });
        }
    }
}
