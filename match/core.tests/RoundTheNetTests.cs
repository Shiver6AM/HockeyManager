using System;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>
    /// A puck dead against the back of the net was left there for 25 seconds while the men after it rocked to and fro at the
    /// sides of the frame. From anywhere near the net there's a way to anywhere else that gets there.
    /// </summary>
    public class RoundTheNetTests
    {
        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void AManGetsToAPuckAgainstTheNetFromAnywhereRoundIt(int sign)
        {
            var net = RinkGeometry.Net(sign);
            var goals = new[] { new Vec2(1.15, 0), new Vec2(1.15, 0.7), new Vec2(0.6, 1.4), new Vec2(0.6, -1.4), new Vec2(-0.5, 0), new Vec2(2, -1) };
            foreach (var g in goals)
            {
                var to = net.GoalCentre + new Vec2(g.X * sign, g.Y);
                for (var x = -2.0; x <= 2.6; x += 0.23)
                    for (var y = -2.6; y <= 2.6; y += 0.23)
                    {
                        var start = net.GoalCentre + new Vec2(x * sign, y);
                        var at = net.KeepOut(start, Sim.Match.NetRoom, out _);
                        if (Vec2.Distance(at, start) > 1e-9) continue; // inside the frame
                        var steps = 0;
                        for (; Vec2.Distance(at, to) > 0.6 && steps < 400; steps++)
                        {
                            var next = net.Way(at, to, Steering.NetBerth);
                            var d = next - at;
                            at = net.KeepOut(at + d.Normalized() * Math.Min(0.05, d.Length), Sim.Match.NetRoom, out _);
                        }
                        Assert.True(steps < 400, $"from ({x:0.0}, {y:0.0}) he never got to {g}: he's at {(at - net.GoalCentre)}");
                    }
            }
        }
    }
}
