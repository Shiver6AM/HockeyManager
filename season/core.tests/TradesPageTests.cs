using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>The trade center: weighing a deal, asking what would do it, offering it, the block and the search.</summary>
public sealed class TradesPageTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-trades-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public TradesPageTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague MakeLeague() => _saves.Create(new NewLeague { Seed = 9, Name = "Trades", Start = "season" }, "HAL");

    private static readonly DealPart[] Nothing = new DealPart[0];

    [Fact]
    public async Task ADealIsWeighedAskedAboutOfferedAndDone()
    {
        using var league = MakeLeague();
        var table = await league.DealTable("QUE");
        Assert.Contains(table.Mine.Assets, a => a.Player != null && !a.Prospect);
        Assert.Contains(table.Theirs.Assets, a => a.Player == null && a.Label.EndsWith("round"));
        // Something for nothing: they won't, and say what would do it.
        var man = table.Theirs.Assets.Where(a => a.Player is { Goalie: false } && !a.Prospect && a.Player.Salary < 2e6).OrderByDescending(a => a.Value).Skip(6).First();
        var get = new[] { new DealPart(man.Id) };
        var check = await league.CheckDeal("QUE", Nothing, get);
        Assert.Null(check.Problem);
        Assert.False(check.Yes);
        Assert.True(check.Room.After < check.Room.Now);
        Assert.Equal(check.Healthy.Now + 1, check.Healthy.After);
        Assert.Equal("rejected", (await league.OfferDeal("QUE", Nothing, get)).Status);
        var more = await league.WhatWouldDoIt("QUE", Nothing, get);
        Assert.NotEmpty(more);
        var give = more.Select(a => new DealPart(a.Id)).ToList();
        Assert.True((await league.CheckDeal("QUE", give, get)).Yes);
        Assert.Equal("completed", (await league.OfferDeal("QUE", give, get)).Status);
        Assert.Equal("HAL", (await league.Player(man.Id))!.Team!.Id);
        var page = await league.TradeCenter();
        Assert.Equal(new[] { "completed", "rejected" }, page.Before.Select(t => t.Status));
        Assert.Contains(page.League, t => t.Get.Any(a => a.Id == man.Id));
    }

    [Fact]
    public async Task HalfAManCanBePaidFor()
    {
        using var league = MakeLeague();
        var table = await league.DealTable("QUE");
        var man = table.Theirs.Assets.First(a => a.Player is { YearsLeft: > 1 } && !a.Prospect);
        var whole = await league.CheckDeal("QUE", Nothing, new[] { new DealPart(man.Id) });
        var half = await league.CheckDeal("QUE", Nothing, new[] { new DealPart(man.Id, 0.5) });
        Assert.InRange(half.Room.After - whole.Room.After, man.Player!.Salary!.Value / 2 - 1000, man.Player.Salary.Value / 2 + 1000);
    }

    [Fact]
    public async Task TheBlockIsSetAndTheOthersAreSearched()
    {
        using var league = MakeLeague();
        var mine = (await league.DealTable("QUE")).Mine.Assets;
        var up = new[] { mine.First(a => a.Player != null).Id, mine.First(a => a.Player == null).Id };
        await league.SetTradeBlock(up, new[] { "D" }, " Listening ");
        var page = await league.TradeCenter();
        Assert.Equal(up, page.Block.Select(a => a.Id));
        Assert.Equal("Listening", page.Note);
        Assert.Equal(new[] { "D" }, page.Needs);
        Assert.Equal(32, page.Teams.Count);
        var found = await league.TradeTargets(new TargetAsk { Fits = true, Unsigned = true, Overall = new Span { Least = 70 }, Age = new Span { Most = 30 } });
        Assert.NotEmpty(found);
        Assert.All(found, a => Assert.True(a.Player!.Pos == "D" && a.Player.Overall >= 70 && a.Player.Age <= 30 && a.Player.Team!.Id != "HAL"));
    }
}
