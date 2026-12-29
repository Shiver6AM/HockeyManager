using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // Trades: the twins of trades.ts's.
    public sealed partial class LocalLeague
    {

        public Task<DealRow> OfferDeal(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get) => Change(league =>
        {
            var mine = Ours(league);
            return DealRow.Of(league, mine, Trades.Propose(league, mine.Id, Their(league, teamId).Id, Parts(give), Parts(get)));
        });

        public Task<DealRow> AnswerDeal(string id, bool accept) => Change(league =>
        {
            var mine = Ours(league);
            return DealRow.Of(league, mine, Trades.Respond(league, id, mine.Id, accept));
        });

        public Task ReviewDeal(string id, bool approve) => Change(league => Trades.Review(league, id, approve));
        /// <summary>(There's nobody to wait for.)</summary>
        public Task SetReview(bool on) => Task.CompletedTask;
        public Task WithdrawDeal(string id) => Change(league => Trades.Withdraw(league, id, Ours(league).Id));

        public Task SetTradeBlock(IReadOnlyList<string> assets, IReadOnlyList<string> needs, string note) => Change(league => TradeBlocks.Set(league, Ours(league), new TradeBlock
        {
            Players = assets.Where(a => !a.Contains(':')).ToList(), Picks = assets.Where(a => a.Contains(':')).ToList(), Needs = needs.ToList(), Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        }));

    }
}
