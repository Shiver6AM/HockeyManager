using System;
using HockeyGM.Match.Physics;

namespace HockeyGM.Match.Sim
{
    /// <summary>What kind of man fights, and how good he is at it. Everything that decides a fight before anybody throws one.</summary>
    public static class Fights
    {
        /// <summary>How ready he is to drop them, 0 (never) to 1, by the kind of player he is, how he hits and how cool his head is.</summary>
        public static double Willing(PlayerState p)
        {
            if (p.IsGoalie) return 0;
            var kind = p.Setup.Archetype switch
            {
                "Enforcer" => 0.95,
                "Grinder" => 0.62,
                "Power Forward" => 0.42,
                "Shutdown D" => 0.40,
                "Two-Way D" => 0.22,
                "Two-Way" => 0.18,
                "Offensive D" => 0.08,
                "Speedster" => 0.06,
                "Playmaker" => 0.03,
                "Sniper" => 0.03,
                _ => 0.15,
            };
            var hits = ActionSpec.Scale(p.Ratings?.Checking ?? 60);
            var cool = ActionSpec.Scale(p.Ratings?.Discipline ?? 60);
            return Math.Max(0, Math.Min(1, kind * (0.6 + 0.7 * hits) * (1.3 - 0.5 * cool)));
        }

        /// <summary>How strong he is with somebody by the sweater, about 0.75 to 1.3: his size, how he hits, and whether it's his job.</summary>
        public static double Strength(PlayerState p)
        {
            var size = ((p.Setup.WeightLb > 0 ? p.Setup.WeightLb : 200) - 200) / 40.0;
            var hits = ActionSpec.Scale(p.Ratings?.Checking ?? 60) - 0.4;
            var job = p.Setup.Archetype == "Enforcer" ? 0.08 : p.Setup.Archetype == "Grinder" ? 0.03 : 0;
            return Math.Max(0.75, Math.Min(1.3, 1 + 0.12 * size + 0.22 * hits + job));
        }

        /// <summary>A long pair of arms, about -0.1 to 0.1: his hold keeps the other man off, and he gets there when the other can't.</summary>
        public static double Arms(PlayerState p) => Math.Max(-0.1, Math.Min(0.1, ((p.Setup.HeightIn > 0 ? p.Setup.HeightIn : 73) - 73) * 0.025));

        /// <summary>What it's about, as somebody would say it: "the hit on Tremblay".</summary>
        public static string About(FightCause cause, string who) => cause switch
        {
            FightCause.BigHit => $"the hit on {who}",
            FightCause.Star => $"the hit on {who}",
            FightCause.FromBehind => $"hitting {who} from behind",
            FightCause.Goalie => "running the goalie",
            FightCause.AllNight => "hitting everybody all night",
            FightCause.LastTime => "the last time they met",
            _ => "",
        };
    }
}
