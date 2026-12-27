using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // A team's pages and what its manager does there: deals, moves to and from the farm. The twins of data.ts and of the roster
    // half of routers/offseason.ts.
    public sealed partial class LocalLeague
    {
        private const double EntryRoom = 950_000;

        // ---- Deals ----

        public Task<OfferAnswer> OfferExtension(string playerId, double salary, double years, bool twoWay = false) => Change(league =>
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            var offer = new ContractOffer { Salary = Contracts.Round25K(salary), Years = years, TwoWay = twoWay ? true : (bool?)null };
            // During the draft and the re-signing week, his agent answers the next day.
            if (Signings.AreDeferred(league) && league.Offseason!.Expiring.Has(p.Id)) return new OfferAnswer { Message = Signings.Submit(league, team, p, offer), Waiting = true };
            return OfferAnswer.Of(Signings.Extend(league, team, p, offer));
        });

        // ---- Up, down and out ----

        public Task CallUp(string playerId, string? sendDownId = null) => Change(league =>
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            if (sendDownId != null) Waivers.AssignToFarm(league, team, Man(league, sendDownId));
            Farm.CallUp(league, team, p);
            if (league.Phase != "offseason" && Contracts.CapRoom(league, team) < 0) throw No("That would put you over the cap");
            FixLines(league, team, sendDownId ?? p.Id);
        });

        public Task CoachSetsLines() => Change(league =>
        {
            var team = Ours(league);
            team.AutoLines = true;
            team.Lines = Rosters.RebuildLines(league, team).Lines;
        });

        public Task SignProspect(string playerId, bool toFarm) => Change(league =>
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            if (p.ProspectOf != team.Id) throw No("Not one of your prospects");
            if (toFarm)
            {
                Signings.PromoteToFarm(league, team, p);
                return;
            }
            if (team.Roster.Count >= Farm.ContractMax) throw No($"You're at the {Farm.ContractMax}-contract limit. Release a player first.");
            if (Contracts.CapRoom(league, team) < EntryRoom) throw No("Not enough cap room for an entry-level deal");
            Signings.Promote(league, team, p);
            Farm.Balance(league, team);
            FixLines(league, team, p.Id);
        });

        public Task Release(string playerId) => Change(league =>
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            Signings.Release(league, team, p);
            FixLines(league, team, p.Id);
        });

        public Task<string> SendDown(string playerId) => Change(league => Down(league, playerId));
    }
}
