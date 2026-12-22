using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>
    /// Players who can play more than one position: plenty of centers can play the wing, most wingers can switch sides, a
    /// few take faceoffs, and the odd defenseman can move up. The twin of sim-core's positions.ts.
    /// </summary>
    public static class Positions
    {
        public static List<string> Alternatives(League league, Player p)
        {
            var also = new List<string>();
            if (p.Pos == "G" || p.Skater == null) return also;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"pos:{p.Id}"));
            var s = p.Skater;
            void Add(string x)
            {
                if (!also.Contains(x) && x != p.Pos) also.Add(x);
            }
            if (p.Pos == "C")
            {
                if (rng.Chance(0.42)) Add(rng.Chance(0.5) ? "LW" : "RW");
                if (rng.Chance(0.12))
                {
                    Add("LW");
                    Add("RW");
                }
            }
            else if (p.Pos == "LW" || p.Pos == "RW")
            {
                if (rng.Chance(0.5)) Add(p.Pos == "LW" ? "RW" : "LW");
                if (s.Faceoffs >= 66 && rng.Chance(0.35)) Add("C");
                if (s.DefIQ >= 76 && rng.Chance(0.05)) Add("D");
            }
            else if (p.Pos == "D")
            {
                if (s.OffIQ >= 76 && rng.Chance(0.06)) Add(rng.Chance(0.5) ? "LW" : "RW");
            }
            return also;
        }

        /// <summary>Every position he plays, his main one first ("C/RW").</summary>
        public static string Label(Player p) => p.AltPos == null || p.AltPos.Count == 0 ? p.Pos : p.Pos + "/" + string.Join("/", p.AltPos);

        /// <summary>Can he play there (his own position or one of his others)?</summary>
        public static bool Plays(Player p, string pos) => p.Pos == pos || p.AltPos != null && p.AltPos.Contains(pos);

        /// <summary>What playing there costs him, in rating points: nothing where he plays, a little on the wrong wing, a lot out of his group.</summary>
        public static double Cost(Player p, string slot)
        {
            if (Plays(p, slot)) return 0;
            if (Ratings.IsForward(p.Pos) != Ratings.IsForward(slot)) return 4;
            return slot == "C" ? 1 : 0.3;
        }
    }
}
