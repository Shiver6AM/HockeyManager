[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("HockeyGM.Match.Tests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("HockeyGM.Game.Tests")]

namespace HockeyGM.Match
{
    public static class CoreInfo
    {
        /// <summary>The match core's version, written into every MatchResult and recording. Bump it when gameplay changes.</summary>
        public const string Version = "0.51.0";

        /// <summary>Simulation steps per second. Gameplay never depends on the frame rate.</summary>
        public const int TickRate = 60;

        /// <summary>Seconds per tick.</summary>
        public const double Dt = 1.0 / TickRate;
    }
}
