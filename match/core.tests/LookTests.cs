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
    public void ALookIsKeptAsText()
    {
        foreach (var m in Crowd(33, 200))
        {
            var back = Look.Read(m.Write());
            Assert.NotNull(back);
            Assert.Equal(m.Write(), back!.Write());
            Assert.True(m.Write().Length < 200);
        }
        foreach (var wrong in new[] { null, "", "1:", "2:1,2,3,4,5,6,7", "3:1,2,3,4,5,6,7", "1:1,2,x,4,5,6,7", new string('1', 500) }) Assert.Null(Look.Read(wrong));
        var far = Look.Read("2:99,-4,99,99,99,99,900,-5,300,50,99,-1,40,-900")!;
        Assert.Equal((Look.Skins.Length - 1, 0, 1.0, 0.0, 1.0, Look.Faces - 1, 0, -1.0), (far.Skin, far.Hair, far.Grey, far.Age, far.Recede, far.From, far.Toward, far.Face[0]));
        // The longest there can be is still short enough to keep.
        var most = new Look { Skin = 9, Hair = 10, HairColour = 10, Beard = 12, BeardColour = 10, Eyes = 6, Grey = 1, Age = 1, Recede = 1, Brows = 1, From = 31, Toward = 31, Blend = 1 };
        Array.Fill(most.Face, -1);
        Assert.InRange(most.Write().Length, 100, 200);
        Assert.Equal(most.Write(), Look.Read(most.Write())!.Write());
    }

    /// <summary>His stick is the team's until he chooses something about it, and looks without one are written as they always were.</summary>
    [Fact]
    public void AStickIsKeptWithTheLook()
    {
        var look = Look.Of("Coleford", 27);
        var plain = look.Write();
        Assert.DoesNotContain(";", plain);
        Assert.All(Enum.GetValues<Look.StickPart>(), p => Assert.Equal(0, look[p]));
        Assert.Null(look.StickColour(Look.StickPart.Shaft));
        (look[Look.StickPart.Blade], look[Look.StickPart.Taped], look[Look.StickPart.Printed]) = (Look.Find(Look.StickColours, "White"), Look.Find(Look.Tapes, "Just the toe"), 3);
        var back = Look.Read(look.Write())!;
        Assert.Equal(look.Write(), back.Write());
        Assert.Equal(look.Stick, back.Stick);
        Assert.Equal(("#ECECE8", (false, false, true, true)), (back.StickColour(Look.StickPart.Blade), back.Taping));
        // A copy's stick is its own.
        var copy = back.Copy();
        copy[Look.StickPart.Blade] = 0;
        Assert.NotEqual(copy.Write(), back.Write());
        // More than there are of something is the last of it; what isn't numbers isn't a look.
        Assert.Equal(Look.Tapes.Length - 1, Look.Read(plain + ";0,0,0,0,0,99")![Look.StickPart.Taped]);
        foreach (var wrong in new[] { ";", ";x", ";1;1" }) Assert.Null(Look.Read(plain + wrong));
        var most = new Look { Skin = 9, Hair = 10, HairColour = 10, Beard = 12, BeardColour = 10, Eyes = 6, Grey = 1, Age = 1, Recede = 1, Brows = 1, From = 31, Toward = 31, Blend = 1 };
        Array.Fill(most.Face, -1);
        foreach (var p in Enum.GetValues<Look.StickPart>()) most[p] = 99;
        Assert.InRange(most.Write().Length, 100, Look.MostText);
        Assert.Equal(most.Write(), Look.Read(most.Write())!.Write());
    }

    /// <summary>Looks chosen before faces came from scans still give a man the hair, beard and skin somebody picked.</summary>
    [Fact]
    public void AnOldLookIsStillRead()
    {
        const string old = "1:4,5,3,6,8,2,25,50,-100";
        var a = Look.Read(old)!;
        Assert.Equal((4, 5, 3, 6, 8, 2, 0.25), (a.Skin, a.Hair, a.HairColour, a.Beard, a.BeardColour, a.Eyes, a.Grey));
        Assert.Equal((0.3, -0.6), (a.Face[Array.IndexOf(Look.Shapes, "Wide")], a.Face[Array.IndexOf(Look.Shapes, "Jaw")]));
        Assert.Equal(a.Write(), Look.Read(old)!.Write());
        Assert.StartsWith("2:", a.Write());
    }

    [Fact]
    public void APlayerWearsTheLookSomebodyChose()
    {
        var p = new HockeyGM.Match.Contract.PlayerSetup { Id = "p1", Age = 30 };
        Assert.Equal(Look.Of("p1", 30).Write(), Look.Of(p).Write());
        var chosen = Look.Of("somebody else");
        p.Look = chosen.Write();
        Assert.Equal(chosen.Write(), Look.Of(p).Write());
        p.Look = "nonsense";
        Assert.Equal(Look.Of("p1", 30).Write(), Look.Of(p).Write());
    }

    [Fact]
    public void ThereIsSomebodyOfEveryKind()
    {
        var men = Crowd(30);
        Assert.Equal(Look.Skins.Length, men.Select(m => m.Skin).Distinct().Count());
        Assert.Equal(Look.Hairs.Length, men.Select(m => m.Hair).Distinct().Count());
        Assert.Equal(Look.Faces, men.Select(m => m.From).Distinct().Count());
        Assert.Equal(Look.Beards.Length, men.Select(m => m.Beard).Distinct().Count());
        Assert.Equal(Look.EyeColours.Length, men.Select(m => m.Eyes).Distinct().Count());
    }

    [Fact]
    public void NumbersStayWhereTheyBelong()
    {
        foreach (var m in Crowd(19).Concat(Crowd(38)))
        {
            foreach (var part in new[] { m.Grey, m.Age, m.Recede, m.Brows, m.Blend }) Assert.InRange(part, 0, 1);
            Assert.InRange(m.From, 0, Look.Faces - 1);
            Assert.InRange(m.Toward, 0, Look.Faces - 1);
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
        Assert.True(Crowd(38).Average(m => m.Age) > Crowd(20).Average(m => m.Age) + 0.4, "the years show");
        Assert.DoesNotContain(Crowd(21), m => m.Recede > 0);
    }

    [Fact]
    public void ANameThatIsntThereIsAnError() => Assert.Throws<ArgumentException>(() => Look.Find(Look.Hairs, "Mohawk"));

    [Fact]
    public void OneThingGoesAllTheWayAndEverythingAtOnceDoesNot()
    {
        foreach (var shape in Look.Shapes)
        {
            var one = new Look();
            one.Face[Array.IndexOf(Look.Shapes, shape)] = -1;
            Assert.Equal(one.Face, one.Drawn());
        }
        var all = new Look { Face = Look.Shapes.Select((_, i) => i % 2 == 0 ? 1.0 : -1).ToArray() };
        Assert.InRange(Math.Sqrt(all.Drawn().Sum(x => x * x)), 1.5, 1.76);
        // Nobody the game makes up is held back by much.
        var held = Enumerable.Range(0, 400).Select(i => Look.Of("man " + i)).Average(l => Math.Sqrt(l.Drawn().Sum(x => x * x) / l.Face.Sum(x => x * x)));
        Assert.InRange(held, 0.93, 1.0);
    }
}
