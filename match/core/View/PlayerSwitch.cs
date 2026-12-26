using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>Which player a person controls: whoever on his team gets the puck, the goalie too for as long as he has it, or on a switch press the one nearest it.
    /// When his man is called off for a change, he moves to the next man and the AI skates that one to the bench.</summary>
    public static class PlayerSwitch
    {
        public static int Pick(Sim.Match m, Side side, int current, bool switchNow)
        {
            var carrier = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
            if (carrier != null && carrier.Side == side && (!carrier.IsGoalie || Keeps(m, carrier))) return carrier.Index;
            if (!switchNow && current >= 0 && m.Players[current].OnIce && !m.Players[current].Changing && !m.Players[current].IsGoalie) return current;
            var best = Nearest(m, side, switchNow ? current : -1, null);
            return best >= 0 ? best : current;
        }

        /// <summary>This goalie has the puck in play: somebody can have him.</summary>
        public static bool Keeps(Sim.Match m, PlayerState p) => p.IsGoalie && m.Puck.Carrier == p.Index && m.Phase == MatchPhase.Play;

        /// <summary>The skater on this side nearest the puck who can be had, leaving out one man and anyone <paramref name="free"/> says no to; -1 if there's none.</summary>
        public static int Nearest(Sim.Match m, Side side, int except, Func<PlayerState, bool>? free)
        {
            var best = -1;
            var least = double.MaxValue;
            foreach (var p in m.Players)
            {
                if (!p.OnIce || p.Side != side || p.IsGoalie || p.Changing || p.Index == except || (free != null && !free(p))) continue;
                var d = Vec2.Distance(p.Position, m.Puck.Position.XY);
                if (d >= least) continue;
                least = d;
                best = p.Index;
            }
            return best;
        }
    }
}
