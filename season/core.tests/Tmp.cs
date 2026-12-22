using HockeyGM.Season;
using Xunit;
using Xunit.Abstractions;
namespace HockeyGM.Season.Tests;
public class Tmp
{
    private readonly ITestOutputHelper _o;
    public Tmp(ITestOutputHelper o) => _o = o;
    private static League New() => LeagueMaker.Create(new NewLeague { Seed = 21, Name = "My league", Start = "season" });
    private static string Text(League l) { foreach (var g in l.Schedule) if (g.Result != null) g.Result.Box = null; return LeagueFile.ToJson(l); }
    [Fact]
    public void Which()
    {
        League a = New(), b = New(), c = New();
        for (var d = 0; d < 125; d++)
        {
            LeagueYear.Days(a, 1);
            LeagueYear.Days(b, 1); b = LeagueFile.Parse(Text(b));
            LeagueYear.Ensure(c); LeagueYear.Days(c, 1);
            string x = Text(a), y = Text(b), z = Text(c);
            if (x != y || x != z) { var w = x != y ? y : z; var i = 0; while (x[i] == w[i]) i++; _o.WriteLine($"day {d}: reopened differs {x != y}, ensured {x != z} at {x.Substring(Math.Max(0, i - 200), 400)}\n---\n{w.Substring(Math.Max(0, i - 100), 300)}"); return; }
        }
        var e = New(); LeagueYear.ToDeadline(e);
        _o.WriteLine($"one go same: {Text(e) == Text(a)}");
    }
}
