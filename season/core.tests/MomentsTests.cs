using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

/// <summary>When a scene comes in a pro career, and which (stage 5 of docs/pro-career-plan.md).</summary>
public sealed class MomentsTests
{
    private static CareerPage Page(string spot = "L4", double day = 40) => new()
    {
        Me = new Player { Id = "you", LastName = "Holloway", Pos = "C" }, Coach = "Marsh", Spot = spot, Year = 2026,
        Career = new Career { PlayerId = "you", TeamId = "HAL", Stage = "season", Number = 72, Trust = 50, Line = spot, Life = new CareerLife { Day = day, Names = new JsMap<string> { ["press"] = "Doyle" } } },
        Team = Team("HAL", "Halifax"), Teams = new() { ["HAL"] = Team("HAL", "Halifax"), ["POR"] = Team("POR", "Portland") },
        Mates = new() { ("Lindqvist", "LW", "p1"), ("Burr", "D", "p2") },
    };

    private static TeamInfo Team(string id, string city) => new(new Team { Id = id, City = city, Name = "Club", Abbr = id, Colors = ("#112233", "#ffffff"), Controller = new TeamController { Kind = "ai" } });

    private static MomentsSeen Settled(CareerPage d)
    {
        var s = new MomentsSeen();
        Moments.Take(d, s, null);
        return s;
    }

    private static CareerGame Game(string score, double goals = 0, bool home = false, double day = 30) => new() { Season = 2026, Day = day, Opponent = "POR", Home = home, Score = score, How = "played", Goals = goals };

    [Fact]
    public void HeWalksOutToTheNightsThatCount()
    {
        var d = Page();
        d.Career.Stage = "camp";
        var seen = Settled(d);
        Assert.Null(Moments.Walk(d, seen));
        d.Career.Stage = "season";
        Assert.Equal("The first one", Moments.Walk(d, seen)!.Title);
        d.Career.Games.Add(Game("W 3-2"));
        Assert.Null(Moments.Walk(d, seen));
        d.PlayoffNight = true;
        Assert.Equal("The playoffs", Moments.Walk(d, seen)!.Title);
        Assert.Null(Moments.Walk(d, seen));
        d.PlayoffNight = false;
        (d.Career.TeamId, d.Team) = ("POR", Team("POR", "Portland"));
        Assert.Equal("Portland", Moments.Walk(d, MomentsSeen.Read(seen.Write()))!.Title);
        // One that was going before there were any of these hasn't got a first one left.
        Assert.Null(Moments.Walk(d, new MomentsSeen()));
    }

    [Fact]
    public void DownOnABusAndUpToASweater()
    {
        var d = Page();
        d.Next = "game";
        var seen = Settled(d);
        (d.Upstairs, d.Team) = (d.Team, Team("farm:HAL", "Belleville"));
        var m = Moments.Next(d, seen)!;
        Assert.Equal(("bus", "Belleville", "farm:HAL"), (m.Kind, m.Title, m.Team));
        Moments.Take(d, seen, m);
        // His first goal there isn't his first, and nobody films him walking out.
        d.Career.Games.Add(new CareerGame { Season = 2026, Day = 41, Opponent = "farm:POR", Score = "W 1-0", How = "played", Goals = 1 });
        d.Season = new SkaterSeasonStats { Gp = 1, G = 1 };
        Assert.Null(Moments.Next(d, seen));
        Assert.Null(Moments.Walk(d, seen));
        (d.Upstairs, d.Team, d.Season) = (null, Team("HAL", "Halifax"), null);
        d.Career.Spells = new() { new CareerSpell { Season = 2026, Kind = "farm", Team = "Belleville Foxes", Gp = 1, G = 1 } };
        m = Moments.Next(d, seen)!;
        Assert.Equal(("sweater", "Back in Halifax"), (m.Kind, m.Title));
        Moments.Take(d, seen, m);
        Assert.Null(Moments.Next(d, seen));
        Assert.Equal("The first one", Moments.Walk(d, seen)!.Title);
        d.Career.Spells[0].Won = true;
        Assert.Equal("Belleville Foxes win it all", Moments.Next(d, seen)!.Title);
    }

    [Fact]
    public void ItBeginsWithTheSummerNobodyReadHisNameOut()
    {
        var d = Page();
        (d.Career.Stage, d.Class) = ("camp", new() { ("Sam Reyes", "Portland", 1) });
        var seen = new MomentsSeen();
        var kinds = new List<string>();
        while (Moments.Next(d, seen) is { } m)
        {
            kinds.Add(m.Kind);
            Moments.Take(d, seen, m);
        }
        Assert.Equal(new[] { "draft", "sweater" }, kinds);
    }

    [Fact]
    public void TheSheetComesWhenHisNameMoves()
    {
        var d = Page();
        var seen = Settled(d);
        Assert.Null(Moments.Next(d, seen));
        d.Spot = "L2";
        var m = Moments.Next(d, seen)!;
        Assert.Equal(("sheet", "L4", "L2", "Up"), (m.Kind, m.From, m.To, m.Title));
        Moments.Take(d, seen, m);
        Assert.Null(Moments.Next(d, seen));
        // Too soon for another small one, and then it's still news.
        d.Spot = "scratch";
        Assert.Null(Moments.Next(d, seen));
        Moments.Take(d, seen, null);
        d.Career.Life!.Day += Moments.Apart;
        Assert.Equal(("sheet", "L2", "scratch"), (Moments.Next(d, seen)!.Kind, Moments.Next(d, seen)!.From, Moments.Next(d, seen)!.To));
        // Hurt isn't scratched.
        d.Me.Injury = new Injury { Type = "Knee", DaysLeft = 9 };
        Assert.Null(Moments.Next(d, seen));
    }

    /// <summary>A talk in the room is filmed first, once, and only when the man who's talking could be sitting there in his gear.</summary>
    [Fact]
    public void ATalkInTheRoomIsFilmed()
    {
        CareerPage Talking(Action<Player>? but = null, string id = "n-nose")
        {
            var d = Page();
            var vet = new Player { Id = "p1", LastName = "Lindqvist", Pos = "LW", TeamId = "HAL" };
            d.Me.TeamId = "HAL";
            (d.Me.Injury, d.Coach) = (null, "Dale Marsh");
            but?.Invoke(vet);
            d.Scene = new ScenePage { Id = id, Where = "He sits down.", With = vet, Lines = new() { ("Lindqvist", "Your father broke my nose."), (null, "He goes back to his tape.") } };
            return d;
        }
        var d = Talking();
        var seen = Settled(d);
        var m = Moments.Next(d, seen)!;
        Assert.Equal(("talk", "p1", "Lindqvist"), (m.Kind, m.With, m.Title));
        Assert.Equal(new[] { (true, "Your father broke my nose."), (false, "He goes back to his tape.") }, m.Said);
        Moments.Take(d, seen, m);
        d.Career.Life!.Day += Moments.Apart * 2;
        Assert.Null(Moments.Next(d, seen));
        foreach (var no in new[] { Talking(p => p.Pos = "G"), Talking(p => p.Injury = new Injury()), Talking(p => p.TeamId = "POR"), Talking(p => p.LastName = "Somebody"), Talking(id: "kid") })
            Assert.Null(Moments.Next(no, Settled(no)));
        // Every one of them is a scene there is, in the room.
        Assert.All(Moments.Seated, id => Assert.Equal("room", Scenes.Find(id)!.Kind));

        // The coach's are at his desk, and they need nobody else.
        Assert.All(Moments.Desk, id => Assert.Equal("office", Scenes.Find(id)!.Kind));
        d = Talking(id: "sat");
        d.Scene!.With = null;
        Assert.Null(Moments.Next(d, Settled(d))); // (it isn't the coach who's talking)
        d.Scene.Lines[0] = ("Marsh", "Something on your mind?");
        Assert.Equal(("office", null, "Marsh"), Moments.Next(d, Settled(d)) is { } o ? (o.Kind, o.With, o.Title) : default);
    }

    [Fact]
    public void ATradeDoesntWaitAndComesOnce()
    {
        var d = Page();
        var seen = Settled(d);
        seen.Day = 39;
        (d.Career.TeamId, d.Team, d.TradedFor) = ("POR", d.Teams["POR"], "Moss");
        var m = Moments.Next(d, seen)!;
        Assert.Equal(("phone", "POR", "HAL", "Halifax have traded you"), (m.Kind, m.Team, m.Other, m.Title));
        Assert.Contains("Moss", m.Text);
        Moments.Take(d, seen, m);
        Assert.Null(Moments.Next(d, seen));
    }

    [Fact]
    public void OnlySomebodyHeKnewLeavesAStall()
    {
        var d = Page();
        d.Career.Life!.People["p1"] = 60;
        var seen = Settled(d);
        d.Mates = new();
        Assert.Null(Moments.Next(d, seen)); // sent down, or hurt
        d.Gone = new() { ["p1"] = "POR", ["p2"] = "POR" };
        var m = Moments.Next(d, seen)!;
        Assert.Equal(("stall", "Lindqvist", "POR"), (m.Kind, m.Name, m.Other));
        Moments.Take(d, seen, m);
        d.Career.Life.Day += Moments.Apart;
        Assert.Null(Moments.Next(d, seen));
    }

    [Theory]
    [InlineData(40, "Holloway gets his first, and it won't be his last")]
    [InlineData(0, "First of his career for Holloway")]
    [InlineData(-40, "Holloway finally on the board")]
    public void ThePaperWritesAsHeHasTreatedIt(double press, string says)
    {
        var d = Page();
        d.Career.Life!.People["press"] = press;
        d.Season = new SkaterSeasonStats { G = 1 };
        d.Career.Games.Add(Game("W 3-2", 1));
        var m = Moments.Next(d, Settled(d))!;
        Assert.Equal(("paper", says, "Halifax beat Portland 3-2. Number 72 kept the puck."), (m.Kind, m.Title, m.Text));
    }

    [Fact]
    public void TheQuietOnesAreForABadStretch()
    {
        var d = Page();
        for (var i = 0; i < 3; i++) d.Career.Games.Add(Game("L 1-4", day: 28 + i));
        Assert.Equal("bus", Moments.Next(d, Settled(d))!.Kind);
        for (var i = 0; i < 8; i++) d.Career.Games.Add(Game("W 2-1", home: true, day: 31 + i));
        Assert.Equal(("net", "Eleven games without one. There's nobody in the net, and nobody in the building."), (Moments.Next(d, Settled(d))!.Kind, Moments.Next(d, Settled(d))!.Text));
    }

    [Fact]
    public void WhatHeHasSeenIsKept()
    {
        var d = Page();
        var seen = Settled(d);
        seen.Keys.Add("first-goal");
        seen.Day = 12.5;
        var back = MomentsSeen.Read(seen.Write());
        Assert.Equal((seen.Team, seen.Line, 12.5), (back.Team, back.Line, back.Day));
        Assert.Equal(seen.Keys, back.Keys);
        Assert.Equal(seen.Mates, back.Mates);
        Assert.Empty(MomentsSeen.Read("nonsense\nat\t1").Keys);
    }

    /// <summary>In a league that's really played: they come, the big ones first, and they aren't one a week.</summary>
    [Fact]
    public void ASeasonHasAHandful()
    {
        var folder = System.IO.Directory.CreateTempSubdirectory("hgm-moments").FullName;
        try
        {
            var kinds = new List<string>();
            using var save = new SaveFolder(folder).Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 11, TeamId = "HAL" });
            var seen = new MomentsSeen();
            for (var k = 0; k < 60; k++)
            {
                var d = save.MyCareer().Result;
                if (d.Next is "review" or "offers") break;
                if (Moments.Next(d, seen) is { } m)
                {
                    kinds.Add(m.Kind);
                    Assert.False(string.IsNullOrWhiteSpace(m.Title), m.Kind);
                    Moments.Take(d, seen, m);
                }
                else Moments.Take(d, seen, null);
                if (d.Sheet.Count > 0) Assert.Equal(7, d.Sheet.Count);
                if (d.Next == "scene") save.AnswerScene(d.Scene!.Answers.FindIndex(a => !a.Cannot && a.Text != "")).Wait();
                else save.CareerOn(3).Wait();
            }
            Assert.InRange(kinds.Count, 2, 20);
        }
        finally
        {
            System.IO.Directory.Delete(folder, true);
        }
    }
}
