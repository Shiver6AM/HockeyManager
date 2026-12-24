using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // Staff: hiring them, letting them go, and what the skills coaches work on. The twins of life.ts's.
    public sealed partial class LocalLeague
    {
        public Task<StaffPage> TeamStaff(string? teamId = null) => Read(league => Memo.Within(() => StaffPage.Of(league, teamId == null ? Ours(league) : Their(league, teamId), Mine(league))));

        /// <summary>The engine's refusals are already written for the player.</summary>
        public Task<double> HireStaff(string id) => Change(league =>
        {
            var team = Ours(league);
            if (league.StaffPool?.Exists(s => s.Id == id) == true) return Staff.Hire(league, team, id);
            if (league.ScoutPool?.Exists(s => s.Id == id) == true)
            {
                Scouting.Hire(league, team, id);
                return 0;
            }
            var before = team.Finances?.Staff ?? 0;
            Skills.Hire(league, team, id);
            return (team.Finances?.Staff ?? 0) - before; // (a goalie coach takes the old one's place)
        });

        public Task<double> ReleaseStaff(string id) => Change(league =>
        {
            var team = Ours(league);
            return team.Scouts?.Exists(s => s.Id == id) == true ? Scouting.Release(league, team, id) : Skills.Release(league, team, id);
        });

        public Task<List<Pupil>> Pupils(string coachId) => Read(league => Memo.Within(() =>
        {
            var team = Ours(league);
            return Pupil.Of(league, team, Skills.CoachesOf(team).Find(c => c.Id == coachId) ?? throw No("Not one of your coaches"));
        }));

        public Task SetCoachPlan(string coachId, bool auto, IReadOnlyList<(string PlayerId, string Skill)> players) => Change(league =>
            Skills.SetPlan(league, Ours(league), coachId, auto, players.Select(p => new CoachAssignment { PlayerId = p.PlayerId, Skill = p.Skill }).ToList()));
    }
}
