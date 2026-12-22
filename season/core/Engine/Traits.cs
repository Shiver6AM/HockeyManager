using System;
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>
    /// Rare badges that make a player better at one thing, in four tiers. He earns one when the ratings behind it are elite
    /// and he has a knack for it. The twin of sim-core's traits.ts.
    /// </summary>
    public static class Traits
    {
        public static readonly IReadOnlyList<string> TierNames = new[] { "", "Bronze", "Silver", "Gold", "Hall of Fame" };

        public sealed class Def
        {
            public readonly string Id, Label, Kind, Help;
            public readonly bool Goalie;
            /// <summary>The rating score that qualifies him (0 to 99).</summary>
            public readonly Func<Player, double> Score;

            public Def(string id, string label, bool goalie, string kind, string help, Func<Player, double> score)
            {
                (Id, Label, Goalie, Kind, Help, Score) = (id, label, goalie, kind, help, score);
            }
        }

        private static SkaterRatings S(Player p) => p.Skater!;
        private static GoalieRatings G(Player p) => p.Goalie!;

        public static readonly IReadOnlyList<Def> All = new[]
        {
            new Def("sniper", "Sniper", false, "offense", "Picks corners: his shots on goal go in more often.", p => S(p).Shooting * 0.8 + S(p).OffIQ * 0.2),
            new Def("playmaker", "Playmaker", false, "offense", "Sets up teammates: better chances for linemates and more assists.", p => S(p).Passing * 0.7 + S(p).OffIQ * 0.3),
            new Def("clutch", "Clutch", false, "mental", "Rises to the moment: shoots better late in close games and in overtime.", p => S(p).Shooting * 0.4 + S(p).OffIQ * 0.4 + p.Hidden.Consistency * 20),
            new Def("netFront", "Net-Front Presence", false, "offense", "Lives at the crease: first to rebounds and buries more of them.", p => S(p).Checking * 0.4 + S(p).Handling * 0.3 + S(p).Shooting * 0.3),
            new Def("ppSpecialist", "Power-Play Quarterback", false, "offense", "Dangerous with the extra man: bigger boost to shooting and setups on the power play.", p => S(p).Passing * 0.4 + S(p).OffIQ * 0.4 + S(p).Shooting * 0.2),
            new Def("dangler", "Dangler", false, "offense", "Silky hands: fewer of his shots are blocked or miss the net.", p => S(p).Handling * 0.8 + S(p).Skating * 0.2),
            new Def("speedster", "Speedster", false, "offense", "Breakaway speed: his line generates more chances.", p => S(p).Skating),
            new Def("faceoffAce", "Faceoff Ace", false, "mental", "Wins the draw more often.", p => p.Pos == "C" ? S(p).Faceoffs : 0),
            new Def("shotBlocker", "Shot Blocker", false, "defense", "Throws himself in front of pucks: more shots blocked when he is out there.", p => S(p).DefIQ * 0.5 + S(p).Checking * 0.5),
            new Def("shutdown", "Shutdown", false, "defense", "Smothers top lines: his unit allows fewer chances.", p => S(p).DefIQ * 0.8 + S(p).Skating * 0.2),
            new Def("pkSpecialist", "Penalty Killer", false, "defense", "Reads the power play: much stronger defensively when short-handed.", p => S(p).DefIQ * 0.6 + S(p).Skating * 0.2 + S(p).Discipline * 0.2),
            new Def("enforcer", "Enforcer", false, "physical", "Punishing hitter who answers the bell: more hits, and he is the one who drops the gloves.", p => S(p).Checking),
            new Def("ironMan", "Iron Man", false, "physical", "Never tires, rarely hurt: tires more slowly and is less likely to be injured.", p => S(p).Endurance * 0.8 + (1 - p.Hidden.InjuryProneness) * 20),
            new Def("leader", "Leader", false, "mental", "Lifts everyone on the ice with him.", p => S(p).OffIQ * 0.35 + S(p).DefIQ * 0.35 + p.Hidden.Consistency * 30),
            new Def("shootoutArtist", "Shootout Artist", false, "offense", "Deadly one-on-one: scores more in the shootout.", p => S(p).Handling * 0.5 + S(p).Shooting * 0.5),
            new Def("brickWall", "Brick Wall", true, "goaltending", "Simply stops more pucks.", p => G(p).Reflexes * 0.5 + G(p).Positioning * 0.5),
            new Def("bigGame", "Big-Game Goalie", true, "goaltending", "Best when it matters most: stops more late in close playoff games.", p => G(p).Mental * 0.7 + p.Hidden.Consistency * 30),
            new Def("reboundControl", "Rebound Control", true, "goaltending", "Swallows pucks: gives up far fewer rebounds (and shootout goals).", p => G(p).Rebounds * 0.8 + G(p).Positioning * 0.2),
        };

        /// <summary>Score needed for each tier (after his knack for the trait). Goalie ratings run lower.</summary>
        private static readonly double[] SkaterTiers = { 85, 89.5, 93, 96.5 }, GoalieTiers = { 81, 85, 88.5, 92 };

        /// <summary>A hidden knack for a trait, fixed at birth: about ±5 points, most players near none.</summary>
        private static double Knack(Player p, string id)
        {
            var h = Rng.HashString($"{p.Id}:{id}");
            var u = ((h & 0xffff) / 65535.0 + (h >> 16) / 65535.0) / 2;
            return (u - 0.5) * 16;
        }

        /// <summary>The traits his ratings earn him now: his best three (two for a goalie).</summary>
        public static JsMap<double> Compute(Player p)
        {
            var goalie = p.Pos == "G";
            var at = goalie ? GoalieTiers : SkaterTiers;
            var earned = new List<(string Id, double Tier, double Margin)>();
            foreach (var t in All)
            {
                if (t.Goalie != goalie || (goalie ? p.Goalie == null : p.Skater == null)) continue;
                var v = t.Score(p) + Knack(p, t.Id);
                var tier = 0;
                for (var i = 0; i < at.Length; i++)
                    if (v >= at[i]) tier = i + 1;
                if (tier > 0) earned.Add((t.Id, tier, v - at[0]));
            }
            Js.Sort(earned, (a, b) => b.Margin - a.Margin);
            var map = new JsMap<double>();
            for (var i = 0; i < earned.Count && i < (goalie ? 2 : 3); i++) map[earned[i].Id] = earned[i].Tier;
            return map;
        }

        /// <summary>At creation, and each summer after development.</summary>
        public static void Refresh(Player p)
        {
            var t = Compute(p);
            p.Traits = t.Count > 0 ? t : null;
        }

        /// <summary>1 to 4, or 0 if he doesn't have it.</summary>
        public static double Tier(Player p, string id) => p.Traits?.Or(id, 0) ?? 0;
    }
}
