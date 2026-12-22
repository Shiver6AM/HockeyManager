using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

public class RoundTripTests
{
    internal static string Fixture(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "fixtures"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "fixtures", name);
    }

    private static string Text(string name) => LeagueFile.Unpack(File.ReadAllBytes(Fixture(name))).TrimEnd('\n', '\r');

    [Theory]
    [InlineData("everything.json")]
    [InlineData("bare.json")]
    [InlineData("league.json.gz")]
    public void ADocumentComesBackUnchanged(string name)
    {
        var json = Text(name);
        var league = LeagueFile.Parse(json, out var notes);
        Assert.Empty(notes);
        Assert.Equal(json, LeagueFile.ToJson(league));
        Assert.Equal(json, LeagueFile.ToJson(LeagueFile.Load(LeagueFile.Save(league))));
    }

    [Fact]
    public void ALeagueCanBeUsed()
    {
        var L = LeagueFile.Parse(Text("league.json.gz"));
        Assert.Equal(32, L.Teams.Count);
        Assert.Equal("human", L.Teams.Values().Single(t => t.Abbr == "HAL").Controller.Kind);
        Assert.Equal("offseason", L.Phase);
        Assert.All(L.Teams.Values().SelectMany(t => t.Roster), id => Assert.True(L.Players.Has(id)));
        Assert.All(L.Schedule, g => Assert.Null(g.Result!.Box));
    }

    [Fact]
    public void AFieldFromALaterVersionIsKeptAndMentioned()
    {
        var json = Text("bare.json");
        var later = json.Insert(json.Length - 1, ",\"zebra\":{\"a\":[1,null,\"}\"],\"b\":-2.5e-9}");
        var league = LeagueFile.Parse(later, out var notes);
        Assert.Contains("zebra", Assert.Single(notes));
        Assert.Equal(later, LeagueFile.ToJson(league));
    }

    [Fact]
    public void SpacesAndFieldOrderDontMatter()
    {
        var json = Text("bare.json");
        var spaced = System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonDocument.Parse(json), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        Assert.Equal(json, LeagueFile.ToJson(LeagueFile.Parse(spaced)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"season\":}")]
    [InlineData("{\"season\":2026,}")]
    [InlineData("{\"season\" 2026}")]
    [InlineData("{\"season\":\"2026\"}")]
    [InlineData("{\"season\":02}")]
    [InlineData("{\"name\":\"a\\x\"}")]
    [InlineData("{\"name\":\"a")]
    public void AnythingElseIsRefused(string json) => Assert.Throws<JsFormatException>(() => LeagueFile.Parse(json));

    [Fact]
    public void ACutOffDocumentIsRefused()
    {
        var json = Text("everything.json");
        for (var n = 0; n < json.Length; n += 997) Assert.Throws<JsFormatException>(() => LeagueFile.Parse(json.Substring(0, n)));
        Assert.Throws<JsFormatException>(() => LeagueFile.Parse(json + "}"));
    }
}
