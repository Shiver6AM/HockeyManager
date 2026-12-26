using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A game stopped part of the way through, for the 3D match to take up from there.</summary>
    public sealed class GameSoFar
    {
        public sealed class Served
        {
            public string Id = "";
            public double Minutes, Left;
        }

        public sealed class Side
        {
            /// <summary>The goalie who's in now.</summary>
            public string Goalie = "";
            public List<Served> Box = new List<Served>();
            /// <summary>Hurt, and out of the game.</summary>
            public List<string> Out = new List<string>();
        }

        /// <summary>The period, and seconds into it.</summary>
        public double Period, Clock;
        public BoxScore Box = null!;
        public Side Home = null!, Away = null!;
        public List<PlayEvent> Events = null!;
    }

    // (Only here, not in the website's engine: there the 3D match can't take over a simcast.)
    public sealed partial class GameSim
    {
        /// <summary>Stop once this many seconds have been played. A game that isn't stopped goes exactly as it would without it.</summary>
        private int _until = int.MaxValue;
        private bool _stopped;

        /// <summary>The same game as <see cref="Play"/>, up to a second of it. Null if it's over by then, or at the shootout.</summary>
        public static GameSoFar? Upto(League league, Team home, Team away, double seed, bool playoff, bool homeBackToBack, bool awayBackToBack, int seconds)
        {
            var events = new List<PlayEvent>();
            var sim = new GameSim(league, home, away, seed, playoff, homeBackToBack, awayBackToBack, events) { _until = seconds };
            sim.Run();
            if (!sim._stopped) return null;
            GameSoFar.Side Of(Side s) => new GameSoFar.Side
            {
                Goalie = s.Goalie, Out = s.Out.ToList(),
                Box = s.Box.Where(b => b.Left > 0).Select(b => new GameSoFar.Served { Id = b.Id, Minutes = b.Double ? 4 : 2, Left = b.Left }).ToList(),
            };
            static List<string> Roster(Lines l) => l.Skaters().Concat(l.Goalies).ToList();
            return new GameSoFar
            {
                Period = sim._period, Clock = sim._clock, Events = events, Home = Of(sim._home), Away = Of(sim._away),
                Box = new BoxScore
                {
                    Home = sim._home.Line, Away = sim._away.Line, Overtime = sim._overtime, Goals = sim._goals, Penalties = sim._penaltyLog, Injuries = sim._injuryLog,
                    Rosters = new BoxScoreRosters { Home = Roster(home.Lines), Away = Roster(away.Lines) }, Skaters = sim._skaters, Goalies = sim._goalies,
                    Stars = new List<string>(),
                },
            };
        }
    }
}
