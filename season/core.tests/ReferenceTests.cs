using HockeyGM.Season;
using Xunit;

namespace HockeyGM.Season.Tests;

public class ReferenceTests
{
    [Fact]
    public void ArithmeticAgreesWithTheTypeScriptEngine()
    {
        var wrong = Reference.Check(File.ReadAllText(RoundTripTests.Fixture("reference.txt")), out var checks);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {checks} differ:\n{string.Join("\n", wrong.Take(15))}");
        Assert.True(checks > 5000);
    }

    [Fact]
    public void EveryNumberReadsBackAsItself()
    {
        var random = new Random(5);
        for (var i = 0; i < 200_000; i++)
        {
            var x = BitConverter.Int64BitsToDouble(random.NextInt64());
            if (!double.IsFinite(x)) continue;
            var text = JsNumber.ToString(x);
            Assert.Equal(x, JsNumber.Parse(text));
            Assert.Equal(x, double.Parse(text, System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void AMapCanChangeWhileItsWalked()
    {
        var map = new JsMap<int>();
        for (var i = 0; i < 200; i++) map["k" + i] = i;
        foreach (var key in map.Keys())
            if (map[key] % 3 != 0) map.Remove(key);
        Assert.Equal(67, map.Count);
        Assert.Equal(Enumerable.Range(0, 200).Where(x => x % 3 == 0), map.Values());
        Assert.False(map.TryGet("k1", out _));
        Assert.Equal(-1, map.Or("k1", -1));
        Assert.Throws<KeyNotFoundException>(() => map["k1"]);
    }
}
