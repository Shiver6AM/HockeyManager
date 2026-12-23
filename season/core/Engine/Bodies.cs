using System;

namespace HockeyGM.Season
{
    /// <summary>
    /// Height and weight. Each player's frame is fixed (worked out from his id and name) and fits his style. The twin of
    /// sim-core's body.ts.
    /// </summary>
    public static class Bodies
    {
        /// <summary>Mean height (inches), and weight (pounds) at that height.</summary>
        private static (double Height, double Weight) Frame(Player p) => p.Archetype switch
        {
            "Sniper" => (72.5, 190),
            "Playmaker" => (71.5, 185),
            "Power Forward" => (74, 214),
            "Two-Way" => (72.5, 196),
            "Speedster" => (70.5, 179),
            "Grinder" => (73, 205),
            "Enforcer" => (75, 228),
            "Generational" => (73, 200),
            "Offensive D" => (72.5, 192),
            "Shutdown D" => (75, 217),
            "Two-Way D" => (74, 205),
            "Butterfly" => (76, 205),
            "Hybrid" => (74.5, 198),
            "Athletic" => (73.5, 190),
            _ => p.Pos == "G" ? (74.5, 198) : p.Pos == "D" ? (73.5, 202) : (72.5, 195),
        };

        /// <summary>Inches and pounds, as he is in a season (teenagers are still filling out).</summary>
        public static (double Height, double Weight) Of(Player p, double season)
        {
            var (meanHeight, meanWeight) = Frame(p);
            var rng = new Rng(Rng.DeriveSeed(0xb0d7, $"body:{p.Id}:{p.FirstName}:{p.LastName}"));
            // (The draw is only made when his height isn't on record, as in the TypeScript.)
            var height = p.Height ?? Js.Round(Js.Clamp(meanHeight + rng.Normal(0, 1.6), 67, 80));
            var frame = rng.Normal(0, 7);
            var physical = p.Skater != null ? Js.Clamp((p.Skater.Checking - 70) * 0.35, -5, 8) : 0;
            var youth = Math.Max(0, 23 - Ratings.Age(p, season)) * 2;
            return (height, Js.Round(Js.Clamp(meanWeight + (height - meanHeight) * 5.5 + frame + physical - youth, 155, 260)));
        }
    }
}
