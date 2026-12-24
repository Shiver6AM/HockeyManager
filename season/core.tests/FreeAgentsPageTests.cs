using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>Free agents, restricted ones, waivers and the player's own deals, through a whole summer.</summary>
public sealed class FreeAgentsPageTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-market-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public FreeAgentsPageTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague MakeLeague(string start) => _saves.Create(new NewLeague { Seed = 9, Name = "Market", Start = start }, "HAL");

    [Fact]
    public async Task TheWeekBeforeFreeAgencyIsForYourOwn()
    {
        using var league = MakeLeague("re-sign");
        var page = await league.OwnDeals();
        Assert.True(page is { Deciding: true, NextDay: true });
        Assert.NotEmpty(page.Players);
        Assert.True(page.Committed > 10e6);
        Assert.Equal(page.Committed, page.WithKept);
        Assert.All(page.Players, r => Assert.True(r.CanOffer && r.Terms.AskSalary > 0));

        // An offer he thinks over until tomorrow, and can be taken back.
        var man = page.Players[0];
        var said = await league.OfferExtension(man.Player.Id, man.Terms.AskSalary, man.Terms.AskYears);
        Assert.True(said.Waiting);
        page = await league.OwnDeals();
        Assert.Equal(man.Terms.AskSalary, page.Players[0].Pending!.Salary);
        Assert.Equal((1, man.Terms.AskSalary), (page.Room.Offers, page.Room.Offered));
        await league.WithdrawExtension(man.Player.Id);
        Assert.Null((await league.OwnDeals()).Players[0].Pending);

        // The restricted ones are qualified, all at once or one by one, but for those let go.
        var restricted = page.Players.Where(r => r.Status == "RFA").ToList();
        Assert.NotEmpty(restricted);
        Assert.All(restricted, r => Assert.True(r.MustOffer > 0 && r.WouldAnswer != ""));
        var gone = page.Players.First(r => r.Status == "UFA");
        await league.LetGo(gone.Player.Id, true);
        Assert.Equal(restricted.Count, await league.QualifyEveryone(true));
        page = await league.OwnDeals();
        Assert.Equal(restricted.Select(r => r.Player.Id).OrderBy(x => x), page.Players.Where(r => r.Qualified).Select(r => r.Player.Id).OrderBy(x => x));
        Assert.True(page.Players.Single(r => r.LettingGo).Player.Id == gone.Player.Id);
        Assert.Equal(page.Committed + restricted.Sum(r => r.MustOffer!.Value), page.WithKept);
        await league.LetGo(gone.Player.Id, false);
        Assert.DoesNotContain((await league.OwnDeals()).Players, r => r.LettingGo);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.Qualify(gone.Player.Id, true));

        // Every team's men are on the way, and none can be signed yet.
        var market = await league.FreeAgents();
        Assert.False(market.Bidding || market.Signing);
        Assert.Contains(market.Coming, r => r.Ours);
        Assert.Contains(market.Coming, r => !r.Ours && r.Player.Team != null);
        Assert.False((await league.Restricted()).Known);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.OfferFreeAgent(market.Coming[0].Player.Id, 5e6, 3));
    }

    [Fact]
    public async Task BidsAreSealedAndDecidedInDays()
    {
        using var league = MakeLeague("re-sign");
        await league.QualifyEveryone(true);
        await league.Advance(AdvanceTarget.Until(AdvanceTarget.FreeAgency));
        var market = await league.FreeAgents();
        Assert.True(market is { Bidding: true, Signing: false });
        Assert.Empty(market.Coming);
        Assert.Equal((1, 10), (market.Room.Day, market.Room.Days));
        Assert.True(market.Players.Count > 50);
        // One he'll hear out, for what he asks.
        var man = market.Players.First(r => r.Terms.AskSalary < market.Room.Room);
        var said = await league.OfferFreeAgent(man.Player.Id, man.Terms.AskSalary, man.Terms.AskYears, twoWay: true);
        Assert.True(said.Waiting);
        Assert.Contains("decides", said.Message);
        market = await league.FreeAgents();
        var row = market.Players.Single(r => r.Player.Id == man.Player.Id);
        Assert.True(row.Mine is { TwoWay: true } && row.Offers >= 1 && row.DecidesIn > 0);
        Assert.Equal(1, market.Room.Offers);
        await league.WithdrawBid(man.Player.Id);
        Assert.Null((await league.FreeAgents()).Players.Single(r => r.Player.Id == man.Player.Id).Mine);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.OfferFreeAgent(man.Player.Id, 29e6, 1));

        // Other teams' restricted men can be tendered a sheet that beats their offer, for picks.
        var rfa = await league.Restricted();
        Assert.True(rfa.Known && rfa.Open);
        Assert.Equal(7, rfa.Costs.Count);
        Assert.Equal("Nothing", rfa.Costs[0].Picks);
        Assert.Equal("Four 1sts", rfa.Costs[^1].Picks);
        Assert.All(rfa.Ours, r => Assert.Equal("HAL", r.Team.Id));
        var target = rfa.Others.First(r => !r.SignedSheet && r.Qualified < 2e6);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.OfferSheet(target.Player.Id, target.Qualified, 2));
        await league.OfferSheet(target.Player.Id, target.Qualified + 100_000, 2);
        Assert.Equal(2, (await league.Restricted()).Others.Single(r => r.Player.Id == target.Player.Id).Mine!.Years);
        await league.WithdrawSheet(target.Player.Id);
        Assert.Null((await league.Restricted()).Others.Single(r => r.Player.Id == target.Player.Id).Mine);

        // Some have signed by the end of it.
        await league.Advance(AdvanceTarget.Until(AdvanceTarget.TrainingCamp));
        market = await league.FreeAgents();
        Assert.True(market is { Bidding: false, Signing: true });
        Assert.NotEmpty(market.Signed);
        Assert.True(market.Signed[0].Day >= market.Signed[^1].Day);
        // The leftovers sign on the spot.
        var left = market.Players.First(r => r.Terms.AskSalary < market.Room.Room);
        var answer = await league.OfferFreeAgent(left.Player.Id, left.Terms.AskSalary * 1.3, left.Terms.AskYears);
        Assert.True(answer.Accepted, answer.Message);
        Assert.Equal("HAL", (await league.Player(left.Player.Id))!.Team!.Id);
    }

    [Fact]
    public async Task InSeasonAManSignsAtOnceAndWaiversAreClaimedInOrder()
    {
        using var league = MakeLeague("season");
        var market = await league.FreeAgents();
        Assert.True(market is { Bidding: false, Signing: true } && market.Room.Stage == "season");
        Assert.All(market.Players, r => Assert.InRange(r.Terms.AskYears, 1, 2));
        var own = await league.OwnDeals();
        Assert.False(own.Deciding || own.NextDay);
        Assert.All(own.Players, r => Assert.Equal(1, r.Player.YearsLeft));
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.LetGo(own.Players[0].Player.Id, true));

        var wire = await league.WaiverWire();
        Assert.True(wire.Open);
        Assert.Equal(32, wire.Order.Count);
        Assert.Equal("HAL", wire.Order[wire.Place - 1].Team.Id);
        Assert.NotEmpty(wire.Free);
        // A man of ours who isn't free to go down goes on it, and can't be claimed by us.
        var free = wire.Free.Select(f => f.Player.Id).ToHashSet();
        var team = await league.Team("HAL");
        var man = team.Players.First(p => !p.Farm && p.Injury == null && !free.Contains(p.Id));
        await league.SendDown(man.Id);
        wire = await league.WaiverWire();
        var row = wire.Players.Single(r => r.Player.Id == man.Id);
        Assert.True(row.Ours && !row.Claimed);
        Assert.Contains(wire.Lately, l => l.PlayerId == man.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.ClaimWaiver(man.Id, true));
        // Days later others have been put there; one that fits can be claimed.
        for (var n = 0; n < 25 && !wire.Players.Any(r => !r.Ours && r.FitsCap && r.FitsContracts); n++)
        {
            await league.Advance(AdvanceTarget.For(1));
            wire = await league.WaiverWire();
        }
        if (wire.Players.FirstOrDefault(r => !r.Ours && r.FitsCap && r.FitsContracts) is not { } other) return;
        await league.ClaimWaiver(other.Player.Id, true);
        Assert.True((await league.WaiverWire()).Players.Single(r => r.Player.Id == other.Player.Id).Claimed);
        await league.ClaimWaiver(other.Player.Id, false);
        Assert.False((await league.WaiverWire()).Players.Single(r => r.Player.Id == other.Player.Id).Claimed);
    }
}
