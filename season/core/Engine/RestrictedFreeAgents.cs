using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Restricted free agents. When re-signing closes, each one who was qualified and has no new deal stays on his qualifying
    /// offer for now. Another team can sign him to an offer sheet, which his own can match or take draft picks for; one worth
    /// clearly more than his offer can go to arbitration, and his team can walk away from a large award. The twin of sim-core's
    /// rfa.ts.
    /// </summary>
    public static class RestrictedFreeAgents
    {
        /// <summary>The picks owed for an offer sheet, by its salary's share of the cap.</summary>
        private static readonly (double UpTo, int[] Rounds)[] Tiers =
        {
            (0.016, new int[0]), (0.025, new[] { 3 }), (0.05, new[] { 2 }), (0.075, new[] { 1, 3 }), (0.1, new[] { 1, 2, 3 }), (0.125, new[] { 1, 1, 2, 3 }), (double.PositiveInfinity, new[] { 1, 1, 1, 1 }),
        };
        /// <summary>A team can walk away from an award of this share of the cap.</summary>
        private const double WalkAwayShare = 0.043;
        public const double MaxSheetYears = 7;

        private static string Name(Player p) => $"{p.FirstName} {p.LastName}";
        private static string Money(double x) => $"${Js.Fixed(x / 1e6, 2)}M";
        private static InvalidOperationException Refuse(string why) => new InvalidOperationException(why);

        // ---- Compensation ----

        /// <summary>The rounds of the picks owed for a salary.</summary>
        public static IReadOnlyList<int> CompensationRounds(League league, double salary)
        {
            var share = salary / league.Settings.SalaryCap;
            return Tiers.First(t => share < t.UpTo).Rounds;
        }

        /// <summary>Where compensation steps up, in dollars.</summary>
        public static List<(double From, double? To, IReadOnlyList<int> Rounds)> CompensationTable(League league)
        {
            var table = new List<(double, double?, IReadOnlyList<int>)>();
            double from = 0;
            foreach (var t in Tiers)
            {
                var to = double.IsInfinity(t.UpTo) ? (double?)null : Contracts.Round25K(t.UpTo * league.Settings.SalaryCap);
                table.Add((from, to, t.Rounds));
                from = to ?? from;
            }
            return table;
        }

        /// <summary>The team's own picks that would be owed (firsts from drafts one after another), or null if it no longer has them.</summary>
        public static List<string>? CompensationPicks(League league, string teamId, double salary)
        {
            var seasons = Trades.PickSeasons(league);
            var picks = new List<string>();
            var firsts = 0;
            foreach (var round in CompensationRounds(league, salary))
            {
                var i = round == 1 ? firsts++ : 0;
                if (i >= seasons.Count) return null;
                var key = Trades.PickKey(seasons[i], round, teamId);
                if (Trades.PickOwner(league, key) != teamId) return null;
                picks.Add(key);
            }
            return picks;
        }

        // ---- His qualifying offer ----

        /// <summary>What an arbitrator would award, before the hearing.</summary>
        public static double ExpectedAward(League league, Player p) =>
            Math.Max(Contracts.Qualifying(p, league).Salary, Contracts.Round25K(Contracts.MarketValue(p, league.Season, league.Settings.SalaryCap) * 0.95));

        public static double WalkAwayThreshold(League league) => Contracts.Round25K(WalkAwayShare * league.Settings.SalaryCap);

        /// <summary>Arbitration takes some experience: 22 next season, or three seasons in the league.</summary>
        public static bool CanArbitrate(League league, Player p) => Ratings.Age(p, league.Season) + 1 >= 22 || Prospects.ProSeasons(league, p).Count >= 3;

        /// <summary>What he does with his qualifying offer: "accept", "arbitration" or "holdout".</summary>
        public static string ResponseTo(League league, Player p, ContractOffer qualifying)
        {
            var worth = Contracts.MarketValue(p, league.Season, league.Settings.SalaryCap);
            // Depth players close to their offer just sign it.
            if (worth <= qualifying.Salary * 1.15 || worth - qualifying.Salary < 250_000) return "accept";
            if (CanArbitrate(league, p) && ExpectedAward(league, p) >= Math.Max(qualifying.Salary * 1.3, qualifying.Salary + 750_000)) return "arbitration";
            return "holdout";
        }

        /// <summary>Would an AI team, or a manager's assistant, tender a qualifying offer?</summary>
        internal static bool AiWouldQualify(League league, Team team, Player p) => Contracts.Qualifying(p, league).Salary <= Negotiation.AiValuation(league, team, p) * 1.15;

        /// <summary>When re-signing closes, for a qualified player without a deal.</summary>
        internal static void Open(League league, Team team, Player p)
        {
            var cases = league.Offseason!.Rfa ??= new JsMap<RfaCase>();
            var offer = Contracts.Qualifying(p, league);
            Signings.Apply(league, p, offer); // what he plays on unless something else happens
            var response = Careers.Is(league, p.Id) ? "holdout" : ResponseTo(league, p, offer);
            cases[p.Id] = new RfaCase { TeamId = team.Id, QualifyingOffer = offer, Arbitration = response == "arbitration", Status = response == "accept" ? "signed" : "unsigned" };
            Farm.Log(league, "qualifying-offer", team, p, response switch
            {
                "accept" => $"{Name(p)} accepts his qualifying offer: 1 yr × {Money(offer.Salary)}",
                "arbitration" => $"{Name(p)} is qualified at {Money(offer.Salary)} and files for arbitration; offer sheets are open",
                _ => $"{Name(p)} is qualified at {Money(offer.Salary)} but holds out for a better deal; offer sheets are open",
            });
        }

        /// <summary>His case, while he's still unsigned.</summary>
        public static RfaCase? CaseOf(League league, string playerId) => league.Offseason?.Rfa != null && league.Offseason.Rfa.TryGet(playerId, out var c) && c.Status == "unsigned" ? c : null;

        /// <summary>His own team reached a deal with him.</summary>
        internal static void Settle(League league, Player p)
        {
            var c = CaseOf(league, p.Id);
            if (c == null) return;
            c.Status = "signed";
            c.Sheet = null;
            if (league.Offseason!.Sheets == null) return;
            foreach (var team in league.Offseason.Sheets.Values()) team.Remove(p.Id);
        }

        // ---- Offer sheets ----

        public static void Tender(League league, Team team, Player p, ContractOffer offer)
        {
            var os = league.Offseason;
            if (os == null || os.Stage != "free-agency") throw Refuse("Offer sheets can only be tendered during free agency");
            var c = CaseOf(league, p.Id) ?? throw Refuse("He is not an unsigned restricted free agent");
            if (c.TeamId == team.Id) throw Refuse("Negotiate with your own RFA directly");
            if (c.Sheet != null) throw Refuse("He has already signed an offer sheet");
            if (offer.Years < 1 || offer.Years > MaxSheetYears) throw Refuse($"Offer sheets run 1 to {Js.Text(MaxSheetYears)} years");
            if (offer.Salary <= c.QualifyingOffer.Salary) throw Refuse("An offer sheet must beat his qualifying offer");
            if (offer.Salary > Contracts.CapRoom(league, team)) throw Refuse("Not enough cap room for that offer sheet");
            if (team.Roster.Count >= Farm.ContractMax) throw Refuse($"You're at the {Farm.ContractMax}-contract limit.");
            if (CompensationPicks(league, team.Id, offer.Salary) == null) throw Refuse("You no longer own the draft picks this offer sheet would cost");
            Put(os, team, p, offer);
        }

        private static void Put(OffseasonState os, Team team, Player p, ContractOffer offer)
        {
            var sheets = os.Sheets ??= new JsMap<JsMap<ContractOffer>>();
            if (!sheets.TryGet(team.Id, out var mine)) sheets[team.Id] = mine = new JsMap<ContractOffer>();
            mine[p.Id] = offer;
        }

        public static void WithdrawSheet(League league, Team team, string playerId)
        {
            if (league.Offseason?.Sheets != null && league.Offseason.Sheets.TryGet(team.Id, out var mine)) mine.Remove(playerId);
        }

        /// <summary>Would an AI team, or a manager's assistant, match?</summary>
        internal static bool AiWouldMatch(League league, Team team, Player p, ContractOffer offer)
        {
            if (offer.Salary > Contracts.CapRoom(league, team) + Contracts.CapHitIn(league, p)) return false;
            var young = Ratings.Age(p, league.Season) + 1 <= 24;
            return offer.Salary <= Negotiation.AiValuation(league, team, p) * (TradeBlocks.Strategy(team) == "rebuild" && young ? 1.35 : 1.2);
        }

        /// <summary>A manager decides to match an offer sheet or let him go (settled the next day).</summary>
        public static void Decide(League league, Team team, string playerId, bool match)
        {
            var c = CaseOf(league, playerId);
            if (c == null || c.TeamId != team.Id || c.Sheet == null) throw Refuse("No offer sheet is waiting on your decision");
            if (match && c.Sheet.Offer.Salary > Contracts.CapRoom(league, team) + Contracts.CapHitIn(league, league.Players[playerId])) throw Refuse("Not enough cap room to match");
            c.Sheet.Decision = match ? "match" : "decline";
        }

        private static void Execute(League league, Player p, RfaCase c, bool match)
        {
            var sheet = c.Sheet!;
            Team own = league.Teams[c.TeamId], from = league.Teams[sheet.FromTeam];
            var terms = $"{Js.Text(sheet.Offer.Years)} yr × {Money(sheet.Offer.Salary)}";
            if (match)
            {
                Signings.Apply(league, p, sheet.Offer);
                c.Status = "signed";
                Farm.Log(league, "offer-sheet", own, p, $"{own.City} match {from.City}'s offer sheet for {Name(p)}: {terms}");
                return;
            }
            var picks = CompensationPicks(league, from.Id, sheet.Offer.Salary);
            // The other team must still be able to complete it.
            if (picks == null || sheet.Offer.Salary > Contracts.CapRoom(league, from) || from.Roster.Count >= Farm.ContractMax)
            {
                c.Sheet = null;
                return;
            }
            own.Roster = own.Roster.Where(id => id != p.Id).ToList();
            from.Roster.Add(p.Id);
            p.TeamId = from.Id;
            p.Farm = null;
            Signings.Apply(league, p, sheet.Offer);
            foreach (var key in picks) (league.PickOwners ??= new JsMap<string>())[key] = own.Id;
            c.Status = "departed";
            league.Negotiations?.Remove(p.Id);
            var owed = picks.Count > 0 ? $"{own.City} receive {picks.Count} pick{(picks.Count > 1 ? "s" : "")} as compensation" : "no compensation owed";
            Farm.Log(league, "offer-sheet", from, p, $"{from.City} sign {Name(p)} to an offer sheet ({terms}); {own.City} decline to match, {owed}");
        }

        /// <summary>He signs a rival's sheet, and his own team, run by the game, decides there and then. True if they matched it.</summary>
        internal static bool SignSheet(League league, Player p, Team from, ContractOffer offer)
        {
            var c = CaseOf(league, p.Id) ?? throw Refuse("He is not an unsigned restricted free agent");
            c.Sheet = new OfferSheet { FromTeam = from.Id, Offer = offer, Compensation = CompensationPicks(league, from.Id, offer.Salary) ?? throw Refuse("They no longer have the picks for it") };
            var match = AiWouldMatch(league, league.Teams[c.TeamId], p, offer);
            Execute(league, p, c, match);
            if (p.TeamId != from.Id && !match) throw Refuse("They can no longer pay for it");
            return match;
        }

        /// <summary>Settle the sheets that were waiting for a decision.</summary>
        internal static void SettlePending(League league)
        {
            foreach (var x in league.Offseason?.Rfa?.Entries() ?? new List<KeyValuePair<string, RfaCase>>())
            {
                var c = x.Value;
                if (c.Status != "unsigned" || c.Sheet == null) continue;
                var p = league.Players[x.Key];
                Execute(league, p, c, !string.IsNullOrEmpty(c.Sheet.Decision) ? c.Sheet.Decision == "match" : AiWouldMatch(league, league.Teams[c.TeamId], p, c.Sheet.Offer));
            }
        }

        /// <summary>Now and then an AI team chases a good young player with an offer sheet.</summary>
        private static void AiSheets(League league, Rng rng)
        {
            var os = league.Offseason!;
            if (league.Transactions.Count(t => t.Season == league.Season && t.Type == "offer-sheet") >= 2) return;
            var targets = new List<(Player Player, RfaCase Case)>();
            foreach (var x in os.Rfa?.Entries() ?? new List<KeyValuePair<string, RfaCase>>())
                if (x.Value.Status == "unsigned" && x.Value.Sheet == null && league.Players.TryGet(x.Key, out var p) && Ratings.Overall(p) >= 72 && Ratings.Age(p, league.Season) + 1 <= 26) targets.Add((p, x.Value));
            if (targets.Count == 0) return;
            foreach (var team in rng.Shuffle(league.Teams.Values().Where(t => t.Controller.Kind == "ai" && t.Controller.Strategy != "rebuild").ToList()))
            {
                if (!rng.Chance(0.08)) continue;
                var (p, c) = rng.Pick(targets);
                if (c.TeamId == team.Id) continue;
                var salary = Contracts.Round25K(Negotiation.AiValuation(league, team, p) * 1.12);
                var picks = CompensationPicks(league, team.Id, salary);
                if (picks == null || salary > Contracts.CapRoom(league, team) - 3_000_000) continue;
                // Only if he's worth more than the picks.
                double cost = 0;
                foreach (var k in picks) cost += Trades.PickValue(league, team, k);
                if (Trades.PlayerValue(league, team, p) < cost * 1.1) continue;
                Put(os, team, p, new ContractOffer { Salary = salary, Years = rng.Int(3, 5) });
                return;
            }
        }

        /// <summary>
        /// A round of offer sheets, every few days of free agency: last round's are settled, then each player signs the best one
        /// that's good enough. AI teams decide on the spot; managers before the next day.
        /// </summary>
        internal static void ResolveSheets(League league, double round)
        {
            var os = league.Offseason!;
            SettlePending(league);
            AiSheets(league, new Rng(Rng.DeriveSeed(league.Seed, $"offer-sheets:{Js.Text(league.Season)}:{Js.Text(round)}")));
            var sheets = os.Sheets?.Entries() ?? new List<KeyValuePair<string, JsMap<ContractOffer>>>();
            foreach (var x in os.Rfa?.Entries() ?? new List<KeyValuePair<string, RfaCase>>())
            {
                var c = x.Value;
                if (c.Status != "unsigned" || c.Sheet != null) continue;
                var p = league.Players[x.Key];
                var general = Contracts.Asking(league, p);
                Team? best = null;
                ContractOffer? terms = null;
                double most = 0;
                foreach (var sheet in sheets)
                {
                    if (!sheet.Value.TryGet(x.Key, out var offer)) continue;
                    var team = league.Teams[sheet.Key];
                    if (CompensationPicks(league, team.Id, offer.Salary) == null || offer.Salary > Contracts.CapRoom(league, team)) continue;
                    var u = Negotiation.Utility(league, p, team, offer, general);
                    if (best == null || u > most) (best, terms, most) = (team, offer, u);
                }
                // He has little leverage: a sheet that's close to his ask gets signed.
                if (best == null || most < 0.92 - (round - 1) * 0.04) continue;
                c.Sheet = new OfferSheet { FromTeam = best.Id, Offer = terms!, Compensation = CompensationPicks(league, best.Id, terms!.Salary)!, Round = round };
                var own = league.Teams[c.TeamId];
                if (own.Controller.Kind == "ai") Execute(league, p, c, AiWouldMatch(league, own, p, terms));
            }
            os.Sheets = new JsMap<JsMap<ContractOffer>>();
        }

        // ---- Arbitration ----

        /// <summary>At the end of free agency: the hearings, and everyone else signs his qualifying offer.</summary>
        internal static void HoldArbitration(League league)
        {
            SettlePending(league);
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"arbitration:{Js.Text(league.Season)}"));
            foreach (var x in league.Offseason!.Rfa?.Entries() ?? new List<KeyValuePair<string, RfaCase>>())
            {
                var c = x.Value;
                if (c.Status != "unsigned") continue;
                var p = league.Players[x.Key];
                var team = league.Teams[c.TeamId];
                if (!c.Arbitration)
                {
                    c.Status = "signed";
                    Farm.Log(league, "qualifying-offer", team, p, $"{Name(p)} signs his qualifying offer: 1 yr × {Money(c.QualifyingOffer.Salary)}");
                    continue;
                }
                var salary = Math.Max(c.QualifyingOffer.Salary, Math.Max(Contracts.MinSalary, Contracts.Round25K(ExpectedAward(league, p) * rng.Normal(1, 0.05))));
                var award = new ContractOffer { Salary = Math.Min(salary, 16_000_000 * (league.Settings.SalaryCap / Contracts.BaseCap)), Years = rng.Chance(0.4) ? 2 : 1 };
                c.Award = award;
                c.Status = "awarded";
                Signings.Apply(league, p, award);
                Farm.Log(league, "arbitration", team, p, $"Arbitrator awards {Name(p)} {Js.Text(award.Years)} yr × {Money(award.Salary)}");
                if (team.Controller.Kind == "ai" && award.Salary >= WalkAwayThreshold(league) && award.Salary > Negotiation.AiValuation(league, team, p) * 1.3) WalkAway(league, team, p, c);
            }
        }

        private static void WalkAway(League league, Team team, Player p, RfaCase c)
        {
            team.Roster = team.Roster.Where(id => id != p.Id).ToList();
            if (team.Lines.Skaters().Concat(team.Lines.Goalies).Contains(p.Id)) team.AutoLines = true;
            p.TeamId = null;
            p.Contract = null;
            c.Status = "walked";
            league.Offseason!.FreeAgentAsks[p.Id] = Contracts.Asking(league, p);
            Farm.Log(league, "departure", team, p, $"{team.City} walk away from {Name(p)}'s arbitration award; he becomes an unrestricted free agent");
        }

        /// <summary>In training camp a team can walk away from a large award.</summary>
        public static void DeclineAward(League league, Team team, string playerId)
        {
            var os = league.Offseason;
            if (os == null || os.Stage != "training-camp") throw Refuse("Awards can be declined during training camp");
            if (os.Rfa == null || !os.Rfa.TryGet(playerId, out var c) || c.TeamId != team.Id || c.Status != "awarded" || c.Award == null) throw Refuse("No arbitration award to walk away from");
            if (c.Award.Salary < WalkAwayThreshold(league)) throw Refuse($"Only awards of {Money(WalkAwayThreshold(league))} or more can be declined");
            WalkAway(league, team, league.Players[playerId], c);
        }
    }
}
