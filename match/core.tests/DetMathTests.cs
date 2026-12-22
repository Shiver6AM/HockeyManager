using System;
using HockeyGM.Match.Maths;
using Xunit;

namespace HockeyGM.Match.Tests
{
    public class DetMathTests
    {
        /// <summary>
        /// The core's own maths is right, and the same to the bit on every runtime: a Unity test checks
        /// the same fingerprint, so a game recorded in one replays in the other.
        /// </summary>
        [Fact]
        public void TheCoresMathsIsAccurateAndPortable()
        {
            for (var i = -40000; i <= 40000; i++)
            {
                var x = i * 0.0127;
                Assert.InRange(DetMath.Sin(x) - Math.Sin(x), -1e-13, 1e-13);
                Assert.InRange(DetMath.Cos(x) - Math.Cos(x), -1e-13, 1e-13);
                Assert.InRange(DetMath.Atan2(x, 3.1) - Math.Atan2(x, 3.1), -1e-13, 1e-13);
                Assert.InRange(DetMath.Atan2(-1.3, x) - Math.Atan2(-1.3, x), -1e-13, 1e-13);
                var e = i * 0.0005;
                Assert.InRange(DetMath.Exp(e) / Math.Exp(e), 1 - 1e-13, 1 + 1e-13);
                if (i > 0) Assert.InRange(DetMath.Pow(x, 0.7) / Math.Pow(x, 0.7), 1 - 1e-13, 1 + 1e-13);
                if (Math.Abs(e) <= 1) Assert.InRange(DetMath.Asin(e) - Math.Asin(e), -1e-13, 1e-13);
            }
            Assert.Equal("ca4814ac0bac205c", DetMath.Fingerprint().ToString("x"));
        }
    }
}
