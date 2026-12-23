using System;
using System.Linq;
using HockeyGM.Match.Design;
using Xunit;

namespace HockeyGM.Match.Tests;

/// <summary>What a player looks like, worked out from who he is.</summary>
public class LookTests
{
    private static Look[] Crowd(int age, int n = 3000) => Enumerable.Range(0, n).Select(i => Look.Of("player " + i, age)).ToArray();

    [Fact]
    public void AManAlwaysLooksTheSame()
    {
        var (a, b) = (Look.Of("Coleford", 27), Look.Of("Coleford", 27));
        Assert.Equal((a.Skin, a.Hair, a.HairColour, a.Beard, a.Eyes), (b.Skin, b.Hair, b.HairColour, b.Beard, b.Eyes));
        Assert.Equal(a.Face, b.Face);
    }

    [Fact]
    public void ThereIsSomebodyOfEveryKind()
    {
        var men = Crowd(30);
        Assert.Equal(Look.Skins.Length, men.Select(m => m.Skin).Distinct().Count());
        Assert.Equal(Look.Hairs.Length, men.Select(m => m.Hair).Distinct().Count());
        Assert.Equal(Look.Beards.Length, men.Select(m => m.Beard).Distinct().Count());
        Assert.Equal(Look.EyeColours.Length, men.Select(m => m.Eyes).Distinct().Count());
    }

    [Fact]
    public void NumbersStayWhereTheyBelong()
    {
        foreach (var m in Crowd(19).Concat(Crowd(38)))
        {
            Assert.InRange(m.Grey, 0, 1);
            Assert.Equal(Look.Shapes.Length, m.Face.Length);
            Assert.All(m.Face, f => Assert.InRange(f, -1, 1));
        }
    }

    [Fact]
    public void BoysHaveNoGreatBeardsAndOnlyOlderMenGoGrey()
    {
        var mountain = Look.Find(Look.Beards, "Mountain man");
        Assert.DoesNotContain(Crowd(18), m => m.Beard == mountain || m.Grey > 0);
        Assert.InRange(Crowd(30).Count(m => m.Beard == mountain), 20, 200);
        Assert.Contains(Crowd(40), m => m.Grey > 0.4);
    }

    [Fact]
    public void ANameThatIsntThereIsAnError() => Assert.Throws<ArgumentException>(() => Look.Find(Look.Hairs, "Mohawk"));
}
