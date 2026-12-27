using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>What he wants, on tape in his stall, and what he does before every game.</summary>
public class WantsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wants-" + Guid.NewGuid().ToString("n"));
    private readonly SaveFolder _saves;

    public WantsTests() => _saves = new SaveFolder(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private LocalLeague Begin() => _saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Pos = "C", Archetype = Careers.ForwardTypes[0], Seed = 4242, Way = "top" });

    [Fact]
    public async Task ThreeStripsOfTape()
    {
        using var league = Begin();
        var p = await league.MyCareer();
        Assert.True(p.CouldWant.Count >= 5);
        Assert.Contains(p.CouldWant, w => w.Id == "win:" + p.Team.Id);
        Assert.Contains(p.CouldWant, w => w.Id.StartsWith("never:") && w.Id != "never:" + p.Team.Id);
        for (var i = 0; i < 3; i++) await league.WriteDown((await league.MyCareer()).CouldWant[0].Id);
        p = await league.MyCareer();
        Assert.Equal(3, Wants.On(p.Career.Life).Count());
        Assert.Empty(p.CouldWant);
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.WriteDown("terms"));

        // (Taking one down costs nerve, and it can't go up again.)
        var gone = Wants.On(p.Career.Life).First().Id;
        var nerve = p.Career.Life!.Nerve;
        await league.TakeDown(gone);
        p = await league.MyCareer();
        Assert.True(p.Career.Life!.Nerve < nerve);
        Assert.DoesNotContain(p.CouldWant, w => w.Id == gone);
        Assert.NotEmpty(p.CouldWant);
    }

    [Fact]
    public async Task OneComesTrueAndOneCannot()
    {
        using var league = Begin();
        var p = await league.MyCareer();
        var (win, never) = ("win:" + p.Team.Id, p.CouldWant.First(w => w.Id.StartsWith("never:")).Id);
        await league.WriteDown(win);
        await league.WriteDown(never);
        var other = never.Split(':')[1];
        await league.Change(l =>
        {
            // The deal that's better in every way is the one he swore he'd never take.
            // (On the farm he plays for somebody else and still belongs to them.)
            l.Career!.Away = new CareerAway { Kind = "farm", Team = p.Team.Id, Season = l.Season };
            Careers.Me(l).TeamId = "farm:" + p.Team.Id;
            Wants.Look(l);
            Assert.Equal(2, Wants.On(l.Career.Life).Count());
            Assert.Contains(Wants.Could(l), w => w.Id == "years:" + p.Team.Id);
            l.Career.Away = null;
            Assert.Equal(2, Wants.Against(l, other).Count);
            Assert.Empty(Wants.Against(l, p.Team.Id));
            var extra = l.Career.Extra;
            l.History.Add(new SeasonRecord { Season = l.Season, Champion = p.Team.Id });
            Careers.Me(l).TeamId = p.Team.Id;
            Wants.Look(l);
            Assert.Equal(extra + 1, l.Career.Extra);
            Assert.Equal("done", l.Career.Life!.Wants!.Find(w => w.Id == win)!.State);
            Careers.Me(l).TeamId = "";
            Wants.Look(l);
            Assert.Equal("open", l.Career.Life.Wants.Find(w => w.Id == never)!.State);
            Careers.Me(l).TeamId = other;
            Wants.Look(l);
            Assert.Equal("gone", l.Career.Life.Wants.Find(w => w.Id == never)!.State);
            return false;
        });
    }

    [Fact]
    public async Task ARoutineGrowsAndGoesWrong()
    {
        using var league = Begin();
        await Assert.ThrowsAsync<InvalidOperationException>(() => league.AddToRoutine());
        await league.Change(l =>
        {
            var life = Life.Of(l);
            var good = new CareerGame { How = "played", Goals = 2, Score = "W 4-1", Home = false };
            for (var day = 1; day < 400 && (life.Routine?.Count ?? 0) < Routines.Most; day++)
            {
                life.Day = day;
                Routines.AfterGame(l, good, true);
                if (life.NextStep != null) Routines.Add(l);
            }
            Assert.Equal(Routines.Most, life.Routine!.Count);
            Assert.Equal(Routines.Most, life.Routine.Distinct().Count());
            // (On a dull night it calms him; now and then a piece of it goes wrong, and that costs more.)
            var (calm, wrong) = (0, 0);
            for (var day = 401; day < 601; day++)
            {
                (life.Day, life.Nerve) = (day, 50);
                Routines.AfterGame(l, new CareerGame { How = "played", Score = "L 1-2", Home = true }, false);
                if (life.Nerve > 50) calm++;
                else wrong++;
            }
            Assert.InRange(wrong, 10, 50);
            Assert.True(calm > 100);
            Assert.True(life.Facts.Or("bus", 0) > 0);
            Routines.Forget(l);
            Assert.Null(life.Routine);
            return false;
        });
    }
}
