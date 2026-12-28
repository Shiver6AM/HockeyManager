using System.Collections.Generic;
using System.Linq;
using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>His fights in a career (docs/fighting-plan.md): what they do to him, what's said the next day, and the next time they meet.</summary>
public sealed class ScrapTests
{
    /// <summary>A career, the next game his team plays, and somebody on the other side of it.</summary>
    private static (League L, ScheduledGame G, Player Foe) Meeting()
    {
        var league = LifeRulesTests.Started();
        var g = league.Schedule.First(x => x.Result == null && (x.Home == "HAL" || x.Away == "HAL"));
        var other = league.Teams[g.Home == "HAL" ? g.Away : g.Home];
        Rosters.PrepareForGame(league, other);
        return (league, g, league.Players[other.Lines.Forwards[3][0]]);
    }

    private static BoxScore Box(League league, ScheduledGame g, Player foe, bool fought)
    {
        var (me, team) = (Careers.Me(league), league.Career!.TeamId);
        var ours = PlayedGames.Dressed(league.Teams[team]).Append(me.Id).Distinct().ToList();
        var theirs = PlayedGames.Dressed(league.Teams[foe.TeamId!]);
        PenaltyEvent P(string id, string of, double at) => new() { Period = 2, Time = at, TeamId = of, PlayerId = id, Minutes = 5, Infraction = "Fighting" };
        return new BoxScore
        {
            Penalties = fought ? new List<PenaltyEvent> { P(theirs[0], foe.TeamId!, 100), P(ours[0], team, 100), P(me.Id, team, 340), P(foe.Id, foe.TeamId!, 340) } : new List<PenaltyEvent>(),
            Rosters = new BoxScoreRosters { Home = g.Home == team ? ours : theirs, Away = g.Home == team ? theirs : ours },
        };
    }

    private static string Saw(string n) => $"{{\"minutes\":5,\"n\":{{{n}}},\"m\":[]}}";

    [Fact]
    public void AFightIsRememberedAndTalkedAbout()
    {
        foreach (var (saw, how, scene) in new[] { ("\"fights\":1,\"fights-won\":1", 1, "scrap-won"), ("\"fights\":1,\"fights-lost\":1", -1, "scrap-lost"), ("\"fights\":1", 0, "") })
        {
            var (league, g, foe) = Meeting();
            var life = Life.Of(league);
            var box = Box(league, g, foe, true);
            Assert.Equal(foe.Id, Scraps.Against(box, league.Career!.PlayerId));
            var hands = Body.Of(league.Career!, "hands");
            Scraps.AfterGame(league, new CareerGame { How = "played", Season = league.Season, Opponent = foe.TeamId! }, box, Saw(saw));
            Assert.Equal((foe.Id, (double)how, 1.0), (life.Names["scrap"], life.Facts["scrap-how"], life.Facts["scraps"]));
            Assert.True(Body.Of(league.Career!, "hands") > hands);
            life.Day++;
            var cast = new Cast(league, "x");
            foreach (var s in new[] { "scrap-won", "scrap-lost" }) Assert.Equal(s == scene, Scenes.Find(s)!.Fits(cast) >= 100);
        }
    }

    [Fact]
    public void HeComesOverTheNextTimeIfItIsntSettled()
    {
        var (league, g, foe) = Meeting();
        var life = Life.Of(league);
        string Setup()
        {
            var w = new JsWriter();
            league.Write(w);
            return PlayedGames.Setup(League.Read(new JsReader(w.ToString())), g.Id, "pro", g.Home == "HAL" ? "home" : "away", null);
        }
        Assert.DoesNotContain("badBlood", Setup());
        Scraps.AfterGame(league, new CareerGame { How = "played", Season = league.Season, Opponent = foe.TeamId! }, Box(league, g, foe, true), Saw("\"fights\":1"));
        life.Facts["scrap-on"] = 1;
        Assert.Contains($"\"badBlood\":[{{\"by\":\"{foe.Id}\",\"on\":\"{league.Career!.PlayerId}\"}}]", Setup());
        life.Facts["scrap-on"] = -1;
        Assert.DoesNotContain("badBlood", Setup());
        // Nothing said: sometimes he does.
        life.Facts["scrap-on"] = 0;
        var came = Enumerable.Range(0, 200).Count(k => Scraps.Tonight(league, new ScheduledGame { Id = k, Home = g.Home, Away = g.Away }) != null);
        Assert.InRange(came, 45, 95);
        // They meet again and nothing comes of it, and that's that.
        Scraps.AfterGame(league, new CareerGame { How = "played", Season = league.Season, Opponent = foe.TeamId! }, Box(league, g, foe, false), Saw(""));
        Assert.Null(Scraps.Again(league, g));
    }

    [Fact]
    public void TheCoachMindsWhenItWas()
    {
        double Trust(string moments)
        {
            var (league, g, foe) = Meeting();
            league.Career!.Trust = 50;
            var game = new CareerGame { How = "played", Season = league.Season, Opponent = foe.TeamId!, Home = g.Home == "HAL", Id = g.Id };
            CoachBook.Judge(league, game, new SkaterGameLine { Toi = 700, Pim = 5 }, $"{{\"minutes\":20,\"n\":{{\"shifts\":15,\"fights\":1}},\"m\":[{moments}]}}");
            Assert.Contains(game.Learned!, l => l.Text == "Dropped the gloves");
            return league.Career.Trust;
        }
        var (nothing, behind, ahead, jumped) = (Trust(""), Trust("[\"fight-behind\",2,300,0]"), Trust("[\"fight-ahead\",3,300,0]"), Trust("[\"jumped\",2,300,0]"));
        Assert.True(behind > nothing && nothing > ahead && ahead > jumped);
    }
}
