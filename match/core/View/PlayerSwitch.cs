using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>Which skater a person controls: whoever on his team gets the puck, or on a switch press the one nearest it.
    /// When his man is called off for a change, he moves to the next man and the AI skates that one to the bench.</summary>
    public static class PlayerSwitch
    {
        public static int Pick(Sim.Match m, Side side, int current, bool switchNow)
        {
            var carrier = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
            if (carrier != null && carrier.Side == side && !carrier.IsGoalie) return carrier.Index;
            if (!switchNow && current >= 0 && m.Players[current].OnIce && !m.Players[current].Changing) return current;
            var best = -1;
            var least = double.MaxValue;
            foreach (var p in m.Players)
            {
                if (!p.OnIce || p.Side != side || p.IsGoalie || p.Changing || (switchNow && p.Index == current)) continue;
                var d = Vec2.Distance(p.Position, m.Puck.Position.XY);
                if (d >= least) continue;
                least = d;
                best = p.Index;
            }
            return best >= 0 ? best : current;
        }
    }
}
