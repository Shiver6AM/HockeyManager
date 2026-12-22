using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>What the heads-up display says about the state of play (stage 8).</summary>
    public static class Hud
    {
        /// <summary>
        /// The strength from <paramref name="side"/>'s point of view: "5 on 5", "Power play 5 on 4",
        /// "Short-handed 4 on 5", with "empty net" or "goalie pulled" when a net is empty.
        /// </summary>
        public static string Strength(Sim.Match m, Side side)
        {
            var other = side == Side.Home ? Side.Away : Side.Home;
            var mine = m.SkatersAllowed(side);
            var theirs = m.SkatersAllowed(other);
            var text = $"{mine} on {theirs}";
            if (m.SkatersFor(side) > m.SkatersFor(other)) text = "Power play " + text;
            else if (m.SkatersFor(side) < m.SkatersFor(other)) text = "Short-handed " + text;
            if (m.Team(side).GoaliePulled) text += ", goalie pulled";
            else if (m.Team(other).GoaliePulled) text += ", empty net";
            if (m.DelayedPenalty is Side pending) text += pending == side ? ", delayed penalty against" : ", delayed penalty";
            return text;
        }

        /// <summary>The clock as m:ss.</summary>
        public static string Clock(int secondsLeft) => $"{secondsLeft / 60}:{secondsLeft % 60:00}";

        /// <summary>The period's name: 1st, 2nd, 3rd, OT, SO.</summary>
        public static string Period(int period, bool shootout) =>
            shootout ? "SO" : period switch { 1 => "1st", 2 => "2nd", 3 => "3rd", 4 => "OT", _ => $"OT{period - 3}" };
    }
}
