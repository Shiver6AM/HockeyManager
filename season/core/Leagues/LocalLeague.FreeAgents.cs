using System;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // Free agents, restricted ones, waivers and the player's own deals: the twins of routers/offseason.ts's.
    public sealed partial class LocalLeague
    {
        private static ContractOffer Deal(double salary, double years, bool twoWay) => new ContractOffer { Salary = Contracts.Round25K(salary), Years = years, TwoWay = twoWay ? true : (bool?)null };

        private static void RoomForOneMore(Team team)
        {
            if (team.Roster.Count >= Farm.ContractMax) throw No($"You're at the {Farm.ContractMax}-contract limit. Release a player first.");
        }

        public Task<FreeAgentsPage> FreeAgents() => Read(league => FreeAgentsPage.Of(league, Ours(league)));
        public Task<OwnDealsPage> OwnDeals() => Read(league => OwnDealsPage.Of(league, Ours(league)));
        public Task<RestrictedPage> Restricted() => Read(league => RestrictedPage.Of(league, Ours(league)));
        public Task<WaiversPage> WaiverWire() => Read(league => WaiversPage.Of(league, Ours(league)));

        public Task<OfferAnswer> OfferFreeAgent(string playerId, double salary, double years, bool twoWay = false) => Change(league =>
        {
            var (team, p, offer) = (Ours(league), Man(league, playerId), Deal(salary, years, twoWay));
            RoomForOneMore(team);
            if (league.Phase == "offseason" && league.Offseason?.Stage == "free-agency")
            {
                FreeAgency.Bid(league, team, p, offer);
                var due = FreeAgency.DecidesIn(league, p.Id) ?? 0;
                return new OfferAnswer { Waiting = true, Message = $"Your offer to {Signings.Name(p)} is in. He decides {(due <= 0 ? "today" : due == 1 ? "tomorrow" : $"in {Js.Text(due)} days")}." };
            }
            var reply = Signings.NegotiateWithFreeAgent(league, team, p, offer, FreeAgentsPage.Asks(league, p));
            var answer = OfferAnswer.Of(reply);
            // In season, one too many for the main roster reports to the farm team until he's called up.
            if (answer.Accepted && league.Phase != "offseason" && Farm.ActiveRoster(league, team).Count > Farm.ActiveMax)
            {
                Farm.SendDown(league, team, p, "signed with the NHL roster full");
                answer.Message = $"{answer.Message} Your main roster is full, so he reports to {Farm.AffiliateLabel(league, team)} until you call him up.".Trim();
            }
            return answer;
        });

        public Task WithdrawBid(string playerId) => Change(league => FreeAgency.WithdrawBid(league, Ours(league), playerId));

        // ---- Restricted free agents ----

        public Task OfferSheet(string playerId, double salary, double years) => Change(league => RestrictedFreeAgents.Tender(league, Ours(league), Man(league, playerId), Deal(salary, years, false)));
        public Task WithdrawSheet(string playerId) => Change(league => RestrictedFreeAgents.WithdrawSheet(league, Ours(league), playerId));
        public Task DecideSheet(string playerId, bool match) => Change(league => RestrictedFreeAgents.Decide(league, Ours(league), playerId, match));
        public Task DeclineAward(string playerId) => Change(league => RestrictedFreeAgents.DeclineAward(league, Ours(league), playerId));

        // ---- Waivers ----

        public Task ClaimWaiver(string playerId, bool on) => Change(league =>
        {
            if (on) Waivers.Claim(league, Ours(league), playerId);
            else Waivers.WithdrawClaim(league, Ours(league), playerId);
        });

        // ---- The player's own, before they're free ----

        /// <summary>One of ours whose deal is up, while something can still be done about it.</summary>
        private static (OffseasonState Summer, Player Man) Expiring(League league, string playerId)
        {
            var os = Deciding(league);
            var p = Man(league, playerId);
            return os.Expiring.Has(playerId) && p.TeamId == Ours(league).Id ? (os, p) : throw No("Not one of your expiring players");
        }

        private static OffseasonState Deciding(League league) =>
            league.Phase == "offseason" && league.Offseason is { Stage: "draft" or "re-sign" } os ? os : throw No("That's decided at the draft and in the week after it");

        public Task LetGo(string playerId, bool on) => Change(league =>
        {
            var (os, p) = Expiring(league, playerId);
            if (on) os.Resign[p.Id] = false;
            else os.Resign.Remove(p.Id);
        });

        public Task Qualify(string playerId, bool on) => Change(league =>
        {
            var (os, p) = Expiring(league, playerId);
            if (p.Contract?.ExpiresAs != "RFA") throw No("Only restricted free agents can be qualified");
            (os.Qualified ??= new JsMap<bool>())[p.Id] = on;
        });

        public Task<int> QualifyEveryone(bool on) => Change(league =>
        {
            var (os, mine, n) = (Deciding(league), Ours(league), 0);
            foreach (var id in os.Expiring.Keys().ToList())
            {
                if (!league.Players.TryGet(id, out var p) || p.TeamId != mine.Id || p.Contract?.ExpiresAs != "RFA" || p.Extension != null || os.Resign.TryGet(id, out var keep) && !keep) continue;
                (os.Qualified ??= new JsMap<bool>())[id] = on;
                n++;
            }
            return n;
        });

        public Task WithdrawExtension(string playerId) => Change(league => Signings.WithdrawOffer(league, Ours(league), playerId));
        public Task AcceptCounter(string playerId) => Change(league => Signings.AcceptCounter(league, Ours(league), Man(league, playerId)));
    }
}
