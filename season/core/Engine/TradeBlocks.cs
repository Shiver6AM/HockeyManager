using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// What every team is shopping, and what it wants for it. Managers set theirs; an AI team's follows from its strategy and
    /// roster. The twin of sim-core's block.ts.
    /// </summary>
    public static class TradeBlocks
    {
        public static readonly IReadOnlyList<(string Tag, string Label)> Needs = new[]
        {
            ("C", "Center"), ("W", "Winger"), ("D", "Defenseman"), ("G", "Goalie"), ("young", "Young players"), ("prospects", "Prospects"), ("picks", "Draft picks"),
            ("veteran", "Proven veterans"), ("cap-space", "Cap relief"),
        };

        /// <summary>What an AI team multiplies assets that fit its needs by, and its own that are on the block.</summary>
        internal const double NeedBonus = 1.1, BlockDiscount = 0.9;

        private static readonly (string Slot, int Depth)[] Slots = { ("C", 4), ("W", 8), ("D", 6), ("G", 1) };

        private static string SlotOf(Player p) => p.Pos == "G" ? "G" : p.Pos == "D" ? "D" : p.Pos == "C" ? "C" : "W";

        internal static string Strategy(Team team) => team.Controller.Kind == "ai" ? team.Controller.Strategy ?? "" : "balanced";

        private static double Depth(League league, Team team, string slot, int depth)
        {
            var overalls = new List<double>();
            foreach (var id in team.Roster)
                if (league.Players.TryGet(id, out var p) && SlotOf(p) == slot) overalls.Add(Ratings.Overall(p));
            overalls.Sort();
            double sum = 0;
            for (var i = 0; i < depth; i++) sum += i < overalls.Count ? overalls[overalls.Count - 1 - i] : 50;
            return sum / depth;
        }

        /// <summary>Positions where a team is in the bottom third of the league.</summary>
        public static List<string> PositionNeeds(League league, Team team)
        {
            var teams = league.Teams.Values();
            var cut = (int)Math.Floor(teams.Count * (2.0 / 3));
            var needs = new List<string>();
            foreach (var (slot, depth) in Slots)
            {
                var scores = Js.Sort(teams.Select(t => (t.Id, Score: Depth(league, t, slot, depth))).ToList(), (a, b) => b.Score - a.Score);
                if (scores.FindIndex(x => x.Id == team.Id) >= cut) needs.Add(slot);
            }
            return needs;
        }

        private static TradeBlock OfAi(League league, Team team)
        {
            var strategy = Strategy(team);
            var season = league.Season + (league.Phase == "offseason" ? 1 : 0);
            var roster = new List<Player>();
            foreach (var id in team.Roster)
                if (league.Players.TryGet(id, out var p)) roster.Add(p);
            static bool Pending(Player p) => (p.Contract?.YearsLeft ?? 0) <= 1 && p.Contract?.ExpiresAs == "UFA" && p.Extension == null;
            bool Overpaid(Player p) => p.Contract != null && p.Contract.Salary > Contracts.MarketValue(p, league.Season, league.Settings.SalaryCap) * 1.3 && p.Contract.Salary > 2_000_000;
            bool Shopping(Player p) => strategy switch
            {
                "rebuild" => Ratings.Age(p, season) >= 29 && Ratings.Overall(p) >= 68 || Pending(p) && Ratings.Overall(p) >= 65,
                "contend" => Overpaid(p) || Ratings.Age(p, season) >= 33 && Ratings.Overall(p) < 72,
                _ => Overpaid(p) || Pending(p) && Ratings.Age(p, season) >= 28,
            };
            var block = new TradeBlock { Needs = PositionNeeds(league, team) };
            block.Players = Js.Sort(roster.Where(Shopping).ToList(), (a, b) => Ratings.Overall(b) - Ratings.Overall(a)).Take(6).Select(p => p.Id).ToList();
            if (strategy == "rebuild") block.Needs.AddRange(new[] { "picks", "prospects", "young" });
            if (strategy == "contend")
            {
                block.Needs.Add("veteran");
                var second = Trades.PickSeasons(league)[1];
                block.Picks = Trades.PicksOf(league, team.Id).Where(k => Trades.ParsePick(k) is var x && x.Round >= 2 && x.Round <= 4 && x.Season <= second).Take(6).ToList();
            }
            if (Contracts.CapRoom(league, team) < 1_500_000) block.Needs.Add("cap-space");
            return block;
        }

        /// <summary>A team's current block. A manager's drops anything the team no longer owns.</summary>
        public static TradeBlock Of(League league, Team team)
        {
            if (team.Controller.Kind == "ai") return OfAi(league, team);
            var b = team.TradeBlock ?? new TradeBlock();
            var own = new HashSet<string>(Trades.PicksOf(league, team.Id));
            return new TradeBlock
            {
                Players = b.Players.Where(id => league.Players.TryGet(id, out var p) && (p.TeamId == team.Id || p.ProspectOf == team.Id)).ToList(),
                Picks = b.Picks.Where(own.Contains).ToList(),
                Needs = b.Needs.Where(t => Needs.Any(x => x.Tag == t)).ToList(),
                Note = b.Note,
            };
        }

        public static void Set(League league, Team team, TradeBlock block)
        {
            if (team.Controller.Kind != "human") throw new InvalidOperationException("Only managers set their own trade block");
            team.TradeBlock = new TradeBlock { Players = block.Players, Picks = block.Picks, Needs = block.Needs, Note = block.Note != null && block.Note.Length > 200 ? block.Note.Substring(0, 200) : block.Note };
            team.TradeBlock = Of(league, team);
        }

        /// <summary>Whether an asset satisfies one of a team's needs.</summary>
        public static bool Fits(League league, TradeAsset a, List<string> needs) => FitsWhich(league, a, needs).Count > 0;

        /// <summary>Which of a team's needs an asset satisfies.</summary>
        public static List<string> FitsWhich(League league, TradeAsset a, List<string> needs)
        {
            var fits = new List<string>();
            if (needs.Count == 0) return fits;
            void If(string tag, bool fit)
            {
                if (fit && needs.Contains(tag)) fits.Add(tag);
            }
            if (a.Kind == "pick")
            {
                If("picks", true);
                return fits;
            }
            if (!league.Players.TryGet(a.Id!, out var p)) return fits;
            var age = Ratings.Age(p, league.Season + (league.Phase == "offseason" ? 1 : 0));
            var overall = Ratings.Overall(p);
            var onTeam = !string.IsNullOrEmpty(p.TeamId);
            // A position is only filled by someone who'd actually play there.
            If(SlotOf(p), overall >= 66);
            If("prospects", !onTeam);
            If("young", age <= 24 && onTeam);
            If("veteran", age >= 27 && overall >= 76);
            If("cap-space", p.Contract == null || p.Contract.Salary <= 1_000_000);
            return fits;
        }
    }
}
