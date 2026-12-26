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
        private const int SmallestRoster = 20;

        private static InvalidOperationException No(string why) => new InvalidOperationException(why);

        private static Team Their(League league, string teamId) => league.Teams.TryGet(teamId, out var team) ? team : throw No("No such team");

        private static Team Ours(League league) => Mine(league) ?? throw No("You don't manage a team");

        private static Player Man(League league, string playerId) => league.Players.TryGet(playerId, out var p) ? p : throw No("He isn't in the league any more");

        public Task<ContractsPage> TeamContracts(string teamId) => Read(league => ContractsPage.Of(league, Their(league, teamId), Mine(league)));

        public Task<List<ProspectRow>> TeamProspects(string teamId) => Read(league => ProspectRow.Of(league, Their(league, teamId), Mine(league)));

        public Task<TrendsPage> TeamTrends(string teamId) => Read(league => TrendsPage.Of(league, Their(league, teamId)));

        public Task<RecordsPage> TeamRecords(string teamId) => Read(league => RecordsPage.Of(league, Their(league, teamId)));

        public Task<PlayerPage?> PlayerPage(string playerId) => Read(league =>
            league.Players.TryGet(playerId, out var p) ? HockeyGM.Season.PlayerPage.Of(league, p, Mine(league), g => Box(league.Season, g.Id))
            : league.Retired != null && league.Retired.TryGet(playerId, out var gone) ? HockeyGM.Season.PlayerPage.Of(league, gone) : null);

        // ---- Deals ----

        /// <summary>What he asks for: what he has told the league this summer, or what he'd ask anyone.</summary>
        private static ContractOffer Asked(League league, Player p) =>
            league.Offseason != null && league.Offseason.Expiring.TryGet(p.Id, out var asked) ? asked : Contracts.Asking(league, p);

        public Task<DealTerms> ExtensionTerms(string playerId) => Read(league => Memo.Within(() =>
        {
            var p = Man(league, playerId);
            return DealTerms.Of(league, p, Ours(league), Asked(league, p));
        }));

        public Task<OfferAnswer> OfferExtension(string playerId, double salary, double years, bool twoWay = false) => Change(league =>
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            var offer = new ContractOffer { Salary = Contracts.Round25K(salary), Years = years, TwoWay = twoWay ? true : (bool?)null };
            // During the draft and the re-signing week, his agent answers the next day.
            if (Signings.AreDeferred(league) && league.Offseason!.Expiring.Has(p.Id)) return new OfferAnswer { Message = Signings.Submit(league, team, p, offer), Waiting = true };
            return OfferAnswer.Of(Signings.Extend(league, team, p, offer));
        });

        // ---- Up, down and out ----

        /// <summary>Without him, the assistant coach takes over the lines until the manager sees to them.</summary>
        private static void FixLines(League league, Team team, string playerId)
        {
            var lines = team.Lines;
            if (team.AutoLines != true && !lines.Skaters().Contains(playerId) && !lines.Goalies.Contains(playerId)) return;
            team.AutoLines = true;
            try
            {
                team.Lines = Rosters.CoachLines(league, team);
            }
            catch (NotEnoughPlayers)
            {
                // (Short of men until somebody is called up on game day.)
            }
        }

        public Task<string> SendDown(string playerId) => Change(league =>
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            if (Farm.NhlRoster(league, team).Count(x => x.Id != p.Id) < SmallestRoster) throw No($"You need at least {SmallestRoster} players on the main roster");
            var to = Waivers.AssignToFarm(league, team, p);
            FixLines(league, team, p.Id);
            return to == "waivers" ? $"{Signings.Name(p)} is on waivers. He goes down if nobody claims him by the next day." : $"{Signings.Name(p)} goes to {Farm.AffiliateLabel(league, team)}.";
        });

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
    }
}
