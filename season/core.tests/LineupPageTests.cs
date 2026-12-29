using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>The player's lines: who goes where, what it's worth, and what the coach has been told.</summary>
public sealed class LineupPageTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hockeygm-lineup-{Guid.NewGuid():N}");
    private readonly SaveFolder _saves;

    public LineupPageTests() => _saves = new SaveFolder(_path);

    public void Dispose()
    {
        if (Directory.Exists(_path)) Directory.Delete(_path, true);
    }

    private LocalLeague Opening() => _saves.Create(new NewLeague { Seed = 9, Name = "Lines", Start = "season" }, "HAL");

    private static Spot Center(int line) => new Spot(UnitKind.Line, line, 1);

    [Fact]
    public async Task ChemistryIsWhatTheGamesUse()
    {
        using var league = Opening();
        await league.Advance(AdvanceTarget.For(20));
        var page = await league.Lineup();
        await league.Change(L =>
        {
            var team = L.Teams["HAL"];
            for (var i = 0; i < 4; i++) Same(team.Lines.Forwards[i], UnitKind.Line, i);
            for (var i = 0; i < 3; i++) Same(team.Lines.Defense[i], UnitKind.Pair, i);
            void Same(List<string> ids, UnitKind kind, int unit)
            {
                var real = Chemistry.Of(L, ids.Select(id => L.Players[id]).ToList(), kind == UnitKind.Pair);
                Assert.Equal(real.Total, page.Together(page.Lines, kind, unit)!.Value.Total, 9);
            }
            return 0;
        });
        // (Lines that stay together have games together.)
        Assert.Contains(Enumerable.Range(0, 4), i => page.GamesTogether(page.Lines, UnitKind.Line, i) > 0);
        Assert.True(page.Men.Count >= 20);
        Assert.Equal(20, page.Men.Count(m => LineupPage.Where(page.Lines, m.Player.Id, UnitKind.Line) != null));
    }

    [Fact]
    public async Task GamesTogetherAddUpWhoeverElseIsThere()
    {
        using var league = Opening();
        var (line, mate) = await league.Change(L =>
        {
            var (team, other) = (L.Teams["HAL"], L.Teams.Values().First(t => t.Id != "HAL"));
            var ids = team.Lines.Forwards[0].ToList();
            // A league from before: whole lines, two of the men on both of them.
            team.Chemistry = new JsMap<double> { [Chemistry.UnitKey(ids)] = 20, [Chemistry.UnitKey(new List<string> { ids[0], ids[1], team.Lines.Forwards[1][2] })] = 5 };
            other.Chemistry = new JsMap<double> { [Chemistry.UnitKey(new List<string> { ids[0], ids[1] })] = 100 }; // and years on another team
            return (ids, team.Lines.Forwards[1][2]);
        });
        var page = await league.Lineup();
        Assert.Equal(125, page.GamesTogether(line[1], line[0]));
        Assert.Equal(20, page.GamesTogether(line[0], line[2]));
        Assert.Equal(5, page.GamesTogether(mate, line[0]));
        await league.Change(L =>
        {
            var team = L.Teams["HAL"];
            Chemistry.SplitLines(team);
            Assert.All(team.Chemistry!.Keys(), k => Assert.Equal(2, k.Split('|').Length));
            team.Lines.Forwards[0][2] = mate; // the third man changes, and the two who stay lose nothing
            team.Lines.Forwards[1][2] = line[2];
            Chemistry.Record(team);
            Assert.Equal(126, Chemistry.GamesTogether(L, line[0], line[1]));
            Assert.Equal(20, Chemistry.GamesTogether(L, line[0], line[2]));
            Assert.Equal(6, Chemistry.GamesTogether(L, line[0], mate));
            L.Players.Remove(line[1]);
            Chemistry.ForgetGone(L);
            Assert.Equal(0, Chemistry.GamesTogether(L, line[0], line[1]));
            return 0;
        });
    }

    [Fact]
    public async Task TwoMenSwapAndTheCoachStepsBack()
    {
        using var league = Opening();
        await league.CoachSetsLines();
        var page = await league.Lineup();
        Assert.True(page.Coach);
        Assert.Empty(page.Better);
        Assert.Null(page.Trouble);
        var (first, second) = (LineupPage.At(page.Lines, Center(0))!, LineupPage.At(page.Lines, Center(1))!);
        var next = LineupPage.Put(page.Lines, Center(1), first);
        Assert.Equal(second, LineupPage.At(next, Center(0)));
        Assert.Equal(first, LineupPage.At(next, Center(1)));
        Assert.Equal(first, LineupPage.At(page.Lines, Center(0))); // (the page's own lines aren't touched)
        await league.SetLines(next);
        page = await league.Lineup();
        Assert.False(page.Coach);
        Assert.Equal(first, LineupPage.At(page.Lines, Center(1)));
        await league.CoachSetsLines();
        Assert.Equal(first, LineupPage.At((await league.Lineup()).Lines, Center(0)));
    }

    [Fact]
    public async Task AScratchTakesOverWhatTheOtherManDid()
    {
        using var league = Opening();
        var page = await league.Lineup();
        var star = LineupPage.At(page.Lines, new Spot(UnitKind.PowerPlay, 0, 1))!;
        var spot = LineupPage.Where(page.Lines, star, UnitKind.Line)!.Value;
        var scratch = page.For(page.Lines, spot).First(m => m.Ready && LineupPage.Where(page.Lines, m.Player.Id, UnitKind.Line) == null).Player.Id;
        var next = LineupPage.Put(page.Lines, spot, scratch);
        Assert.Equal(scratch, LineupPage.At(next, new Spot(UnitKind.PowerPlay, 0, 1)));
        Assert.Null(LineupPage.Where(next, star, UnitKind.Line));
        await league.SetLines(next);
        page = await league.Lineup();
        // (The coach would have the star back.)
        Assert.Contains(page.Better, p => p.Id == star);
    }

    [Fact]
    public async Task ASpecialUnitSwapsWithinAndAcrossUnits()
    {
        using var league = Opening();
        var page = await league.Lineup();
        var net = new Spot(UnitKind.PowerPlay, 0, 3);
        var (before, other) = (LineupPage.At(page.Lines, net)!, LineupPage.At(page.Lines, new Spot(UnitKind.PowerPlay, 1, 0))!);
        var next = LineupPage.Put(page.Lines, net, other);
        Assert.Equal(before, LineupPage.At(next, new Spot(UnitKind.PowerPlay, 1, 0)));
        next = LineupPage.Put(next, net, LineupPage.At(next, new Spot(UnitKind.PowerPlay, 0, 0))!);
        Assert.Equal(other, LineupPage.At(next, new Spot(UnitKind.PowerPlay, 0, 0)));
        Assert.All(next.Pp, u => Assert.Equal(5, u.Distinct().Count()));
        await league.SetLines(next);
        // Those who aren't dressed aren't offered.
        Assert.Equal(18, page.For(page.Lines, net).Count);
        Assert.All(page.For(page.Lines, net), m => Assert.InRange(page.Fit(m, net)!.Value, -6, 6));
    }

    [Fact]
    public async Task AMoveGoesAsOnTheWebsite()
    {
        using var league = Opening();
        var page = await league.Lineup();
        var (one, two) = (new Spot(UnitKind.PowerPlay, 0, 0), new Spot(UnitKind.PowerPlay, 1, 0));
        var (first, second) = (LineupPage.At(page.Lines, one)!, LineupPage.At(page.Lines, two)!);
        // From one unit to the other they swap; from the lines he's on both.
        var next = LineupPage.Move(page.Lines, one, two, first);
        Assert.Equal(second, LineupPage.At(next, one));
        var from = LineupPage.Where(page.Lines, first, UnitKind.Line);
        next = LineupPage.Move(page.Lines, from, two, first);
        Assert.Equal(first, LineupPage.At(next, one));
        Assert.Equal(first, LineupPage.At(next, two));
        await league.SetLines(next);
        page = await league.Lineup();
        var goalie = page.Lines.Goalies[0];
        Assert.False(page.Can(new Spot(UnitKind.Goalie, 0, 0), goalie, Center(0)));
        Assert.True(page.Can(new Spot(UnitKind.Goalie, 0, 0), goalie, new Spot(UnitKind.Goalie, 0, 1)));
        var scratch = page.Men.First(m => !m.Player.Goalie && LineupPage.Where(page.Lines, m.Player.Id, UnitKind.Line) == null);
        Assert.False(page.Can(null, scratch.Player.Id, one));
        Assert.True(page.Can(null, scratch.Player.Id, Center(0)));
        // The best man sitting out is pointed out, with who's dressed instead.
        var star = page.Men.Where(m => m.Ready && m.Player.Pos != "G" && m.Player.Pos != "D").First();
        var group = scratch.Player.Pos == "D" ? page.Men.First(m => m.Ready && m.Player.Pos == "D") : star;
        await league.SetLines(LineupPage.Put(page.Lines, LineupPage.Where(page.Lines, group.Player.Id, UnitKind.Line)!.Value, scratch.Player.Id));
        page = await league.Lineup();
        Assert.Contains(page.SittingOut, x => x.Out.Player.Id == group.Player.Id && x.In.Player.Overall <= group.Player.Overall - 5);
    }

    [Fact]
    public async Task LinesThatCantBePlayedAreRefused()
    {
        using var league = Opening();
        var lines = (await league.Lineup()).Lines;
        var twice = lines.Copy();
        twice.Forwards[1][1] = twice.Forwards[0][1];
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetLines(twice));
        var goalie = lines.Copy();
        goalie.Forwards[0][0] = goalie.Goalies[1];
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetLines(goalie));
        var stranger = lines.Copy();
        stranger.Defense[0][0] = (await league.Team("QUE")).Players[0].Id;
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetLines(stranger));
    }

    [Fact]
    public async Task TheCoachDoesWhatHeIsTold()
    {
        using var league = Opening();
        await league.CoachSetsLines();
        var page = await league.Lineup();
        var first = page.Man(LineupPage.At(page.Lines, new Spot(UnitKind.Line, 0, 0)))!.Player;
        Assert.Contains(first.LastName, await league.Place(first.Id, "L4", null));
        page = await league.Lineup();
        Assert.Equal(3, LineupPage.Where(page.Lines, first.Id, UnitKind.Line)!.Value.Unit);
        Assert.Equal("L4", page.Man(first.Id)!.Placed);
        await league.Place(first.Id, "scratch", null);
        page = await league.Lineup();
        Assert.Null(LineupPage.Where(page.Lines, first.Id, UnitKind.Line));
        Assert.Empty(page.Better); // (he was told to)
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.Place(first.Id, "G1", null));
        await league.PlaceNobody();
        page = await league.Lineup();
        Assert.Equal(0, LineupPage.Where(page.Lines, first.Id, UnitKind.Line)!.Value.Unit);
        Assert.DoesNotContain(page.Men, m => m.Placed != null);
    }

    [Fact]
    public async Task ANewFormationHasOtherSpots()
    {
        using var league = Opening();
        var page = await league.Lineup();
        Assert.Equal(new[] { 3, 4, 3, 3 }, page.Systems.Select(g => g.Choices.Count));
        Assert.All(page.Systems, g => Assert.Single(g.Choices, c => c.On));
        Assert.All(page.Systems, g => Assert.Single(g.Choices, c => c.Best));
        // The better it suits them, the more it's worth.
        Assert.All(page.Systems, g => Assert.Equal(g.Choices.OrderBy(c => c.Fit).Select(c => c.Id), g.Choices.OrderBy(c => c.Worth).ThenBy(c => c.Fit).Select(c => c.Id)));
        await league.SetLines(page.Lines);
        var to = page.Systems[2].Choices.First(c => !c.On).Id;
        await league.SetSystem("pp", to);
        await league.SetSystem("forwards", "roll4");
        page = await league.Lineup();
        Assert.Equal(to, page.Formation);
        Assert.All(page.Lines.Pp, u => Assert.Equal(5, u.Count));
        Assert.Equal("roll4", page.IceTime[0].Choices.Single(c => c.On).Id);
        Assert.Equal(48, page.IceTime[0].Choices[0].Minutes.Sum(), 6);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.SetSystem("pp", "box"));
        await league.CoachPicksSystems();
        await league.FillInUnits();
        page = await league.Lineup();
        Assert.All(page.Systems, g => Assert.True(g.Choices.Single(c => c.On).Best));
        Assert.Null(page.Trouble);
        // It's still there when the league is opened again, and it plays.
        await league.Advance(AdvanceTarget.For(3));
        Assert.False((await league.Lineup()).Coach);
    }
}
