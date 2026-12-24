using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // Trades: the twins of trades.ts's.
    public sealed partial class LocalLeague
    {
        private static List<TradeAsset> Parts(IReadOnlyList<DealPart> xs) => xs.Select(x => x.Asset).ToList();

        public Task<TradesPage> TradeCenter() => Read(league => TradesPage.Of(league, Ours(league)));

        public Task<DealTable> DealTable(string teamId) => Read(league => Memo.Within(() =>
        {
            var (mine, theirs) = (Ours(league), Their(league, teamId));
            return new DealTable { Mine = DealSide.Of(league, mine, mine, theirs), Theirs = DealSide.Of(league, theirs, mine, mine) };
        }));

        public Task<DealCheck> CheckDeal(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get) => Read(league => Memo.Within(() => DealCheck.Of(league, Ours(league), Their(league, teamId), Parts(give), Parts(get))));

        public Task<List<AssetRow>> WhatWouldDoIt(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get) => Read(league =>
        {
            var (mine, theirs) = (Ours(league), Their(league, teamId));
            if (theirs.Controller.Kind != "ai") throw No("Only teams run by the computer answer that");
            var more = Trades.Ask(league, theirs.Id, mine.Id, Parts(give), Parts(get));
            return Memo.Within(() => (more ?? new List<TradeAsset>()).Select(a => AssetRow.Of(league, mine, a)).ToList());
        });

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

        public Task WithdrawDeal(string id) => Change(league => Trades.Withdraw(league, id, Ours(league).Id));

        public Task SetTradeBlock(IReadOnlyList<string> assets, IReadOnlyList<string> needs, string note) => Change(league => TradeBlocks.Set(league, Ours(league), new TradeBlock
        {
            Players = assets.Where(a => !a.Contains(':')).ToList(), Picks = assets.Where(a => a.Contains(':')).ToList(), Needs = needs.ToList(), Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        }));

        public Task<List<AssetRow>> TradeTargets(TargetAsk ask) => Read(league => Memo.Within(() =>
        {
            var mine = Ours(league);
            var needs = TradeBlocks.Of(league, mine).Needs;
            var room = Contracts.CapRoom(league, mine);
            var found = new List<AssetRow>();
            foreach (var team in league.Teams.Values().Where(t => t.Id != mine.Id))
            {
                var block = new HashSet<string>(TradeBlocks.Of(league, team).Players);
                foreach (var id in ask.Young ? team.Roster.Concat(team.Prospects ?? new List<string>()) : team.Roster)
                {
                    if (!league.Players.TryGet(id, out var p)) continue;
                    if (ask.Pos != "" && (p.Pos is "LW" or "RW" ? "W" : p.Pos) != ask.Pos) continue;
                    var salary = p.Contract?.Salary ?? 0;
                    if (Ratings.Overall(p) < ask.LeastOverall || salary > ask.MostSalary || ask.OnBlock && !block.Contains(id) || ask.Affordable && salary > room) continue;
                    if (ask.Text != "" && $"{p.FirstName} {p.LastName}".IndexOf(ask.Text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var fits = TradeBlocks.Fits(league, Trades.PlayerAsset(id), needs);
                    if (ask.Fits && !fits) continue;
                    var row = AssetRow.Of(league, mine, Trades.PlayerAsset(id));
                    if (row.Player!.Age > ask.OldestAge) continue;
                    (row.Fits, row.OnBlock) = (fits, block.Contains(id));
                    if (row.Player.Team == null) row.Player.Team = new TeamInfo(team);
                    found.Add(row);
                }
            }
            return found.OrderByDescending(r => r.Value).Take(ask.Most).ToList();
        }));
    }
}
