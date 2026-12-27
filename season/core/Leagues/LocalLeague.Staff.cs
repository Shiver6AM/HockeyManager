using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // Staff: hiring them, letting them go, and what the skills coaches work on. The twins of life.ts's.
    public sealed partial class LocalLeague
    {

        public Task SetCoachPlan(string coachId, bool auto, IReadOnlyList<(string PlayerId, string Skill)> players) => Change(league =>
            Skills.SetPlan(league, Ours(league), coachId, auto, players.Select(p => new CoachAssignment { PlayerId = p.PlayerId, Skill = p.Skill }).ToList()));

        /// <summary>The engine's refusals are already written for the player.</summary>
        public Task<double> HireStaff(string id) => Change(league => Hire(league, id));

        public Task<double> ReleaseStaff(string id) => Change(league => LetGoOf(league, id));
    }
}
