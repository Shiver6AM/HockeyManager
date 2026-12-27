using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A player's answer to an offer.</summary>
    public sealed class OfferReply
    {
        /// <summary>"accept", "counter", "reject" or "refuse" (he won't discuss it).</summary>
        public string Result = "";
        public string Message = "";
        public ContractOffer? Counter;
        public double AttemptsLeft;
    }

    /// <summary>
    /// Contract talks. A player judges an offer by its money, its term against what he wants, whether the team can win, the role
    /// he'd have and loyalty. He takes it at or above his bar, counters when it's close and is annoyed by lowballs, and stops
    /// talking after three. Managers and AI teams go through the same thing. The twin of sim-core's negotiation.ts.
    /// </summary>
    public static class Negotiation
    {
        public const double MaxAttempts = 3;
        private const double CounterWindow = 0.2, LowballPenalty = 0.03, FaRoundDrop = 0.05, MaxSecurityYears = 3;

        /// <summary>What matters to him, as far as anyone can tell.</summary>
        public static List<string> Priorities(Player p)
        {
            var x = p.Hidden.Personality;
            var list = new List<string>();
            if (x.Greed > 0.66) list.Add("Wants to get paid");
            if (x.Ambition > 0.66) list.Add("Wants to win now");
            if (x.Loyalty > 0.66) list.Add("Loyal to his team");
            if (x.Greed < 0.25) list.Add("Money isn’t everything");
            if (list.Count == 0) list.Add("Open to offers");
            return list;
        }

        /// <summary>0 (worst) to 1 (best): where a team's talent ranks in the league.</summary>
        public static double ContenderScore(League league, string teamId)
        {
            var ranks = Memo.Get("contender-ranks", () =>
            {
                double Strength(Team t)
                {
                    var overalls = new List<double>();
                    foreach (var id in t.Roster)
                        if (league.Players.TryGet(id, out var p)) overalls.Add(Ratings.Overall(p));
                    overalls.Sort();
                    var n = Math.Min(20, overalls.Count);
                    double sum = 0;
                    for (var i = 0; i < n; i++) sum += overalls[overalls.Count - 1 - i];
                    return sum / Math.Max(1, n);
                }
                var all = Js.Sort(league.Teams.Values().Select(t => (t.Id, Score: Strength(t))).ToList(), (a, b) => b.Score - a.Score);
                var index = new Dictionary<string, int>();
                for (var i = 0; i < all.Count; i++) index[all[i].Id] = i;
                return index;
            });
            double rank = ranks.TryGetValue(teamId, out var found) ? found : -1;
            return 1 - rank / Math.Max(1, ranks.Count - 1);
        }

        /// <summary>Would he be a top player at his position on that team?</summary>
        private static double RoleScore(League league, Team team, Player p)
        {
            var g = Ratings.Group(p);
            var overall = Ratings.Overall(p);
            var better = team.Roster.Count(id => id != p.Id && league.Players.TryGet(id, out var x) && Ratings.Group(x) == g && Ratings.Overall(x) > overall);
            var (top, mid) = g == 'G' ? (0, 1) : g == 'D' ? (3, 5) : (5, 8);
            return better <= top ? 0.05 : better <= mid ? 0 : -0.06;
        }

        // ---- What he wants ----

        /// <summary>How much he values long-term security, 0 to 1: the same for his whole career.</summary>
        private static double Security(League league, Player p) => new Rng(Rng.DeriveSeed(league.Seed, $"security:{p.Id}")).Next();

        public readonly struct TermProfile
        {
            /// <summary>How much money moves him; what a year less than he wants costs, and a year more (negative: he'd take less for it).</summary>
            public readonly double MoneyWeight, ShortPenalty, LongEffect;
            public readonly string Label;

            internal TermProfile(double money, double shorter, double longer, string label) => (MoneyWeight, ShortPenalty, LongEffect, Label) = (money, shorter, longer, label);

            internal double Penalty(double years, double wanted)
            {
                var d = years - wanted;
                if (d < 0) return -d * ShortPenalty;
                return LongEffect < 0 ? Math.Min(d, MaxSecurityYears) * LongEffect : d * LongEffect;
            }
        }

        public static TermProfile Term(League league, Player p)
        {
            var a = Ratings.Age(p, league.Season) + 1;
            var security = Security(league, p);
            var money = 0.7 + 0.6 * p.Hidden.Personality.Greed;
            var start = a >= 33 ? 0.09 : a >= 30 ? 0.07 : a >= 27 ? 0.045 : 0.035;
            var shorter = start * (0.6 + 0.8 * security);
            // Veterans trade salary for years, players in mid-career if they value security, and young ones don't want to be
            // locked in cheap.
            var longer = a >= 30 ? -shorter * 0.5 : a >= 27 ? (0.5 - security) * 0.05 : 0.04 * (1.4 - security);
            var label = longer < -0.02 ? "Will take less for more years"
                : longer > 0.03 ? "Wants a short deal"
                : security > 0.7 ? "Values security"
                : money > 1.1 ? "Money over term"
                : "Flexible on term";
            return new TermProfile(money, shorter, longer, label);
        }

        public sealed class Interest
        {
            /// <summary>0 to 100.</summary>
            public double Score;
            public string Label = "";
            /// <summary>All the effects together (0.1 is about 10% of salary).</summary>
            public double Utility;
            public List<(string Label, double Effect)> Factors = new List<(string, double)>();
        }

        /// <summary>How interested he is in signing with a team, and why.</summary>
        public static Interest InterestIn(League league, Player p, Team team)
        {
            var x = p.Hidden.Personality;
            var a = Ratings.Age(p, league.Season) + 1;
            var interest = new Interest();
            void Add(string label, double effect)
            {
                if (Math.Abs(effect) >= 0.01) interest.Factors.Add((label, Js.Round(effect * 1000) / 1000));
            }
            var c = ContenderScore(league, team.Id);
            Add(c >= 0.7 ? "Wants to win: you’re a contender" : c <= 0.3 ? "Wants to win: you’re rebuilding" : "Mid-pack team", (c - 0.5) * 0.3 * (0.3 + x.Ambition));
            var role = RoleScore(league, team, p);
            Add(role > 0 ? "Would be a top player here" : role < 0 ? "Would be buried on the depth chart" : "Regular role", role * (0.6 + x.Ambition));
            if (p.TeamId == team.Id) Add("Loyal to his current team", 0.12 * x.Loyalty);
            else if (p.Draft?.TeamId == team.Id || p.ProspectOf == team.Id) Add("Drafted by your team", 0.05 * x.Loyalty);
            var m = team.Market ?? 1;
            Add(m >= 1.15 ? "Big market, bigger spotlight" : m <= 0.85 ? "Small market" : "Average market", (m - 1) * 0.12 * (0.4 + x.Greed));
            if (a <= 25)
            {
                var coach = team.Staff?.Or("coach", null!)?.Rating ?? 65;
                Add(coach >= 75 ? "Rates your coach for development" : coach <= 55 ? "Unsure about your coach" : "Neutral on your coach", (coach - 65) / 30 * 0.05);
            }
            if (league.History.Count > 0 && league.History[^1].Champion == team.Id) Add("Defending champions", 0.03 * (0.5 + x.Ambition));
            if (league.Before != null && Succession.Feels(league, team, p) is { } feels) Add(feels.Why, feels.Effect); // (the manager was somebody he played with)
            foreach (var f in interest.Factors) interest.Utility += f.Effect;
            interest.Score = Js.Round(Math.Max(0, Math.Min(100, 50 + interest.Utility * 250)));
            interest.Label = interest.Score >= 75 ? "Very interested" : interest.Score >= 60 ? "Interested" : interest.Score >= 40 ? "Open" : interest.Score >= 25 ? "Lukewarm" : "Not interested";
            Js.Sort(interest.Factors, (y, z) => Math.Abs(z.Effect) - Math.Abs(y.Effect));
            return interest;
        }

        private static double MaxSalary(League league) => Contracts.MaxSalary * (league.Settings.SalaryCap / Contracts.BaseCap);

        /// <summary>What he asks a team for. An interested player gives a discount and commits longer.</summary>
        public static ContractOffer AskFrom(League league, Player p, Team team, ContractOffer? general = null)
        {
            general ??= Contracts.Asking(league, p);
            var interest = InterestIn(league, p, team);
            var factor = Math.Max(0.78, Math.Min(1.25, 1 - interest.Utility / Term(league, p).MoneyWeight));
            var salary = Math.Min(MaxSalary(league), Math.Max(Contracts.MinSalary, Contracts.Round25K(general.Salary * factor)));
            var a = Ratings.Age(p, league.Season) + 1;
            var years = general.Years;
            if (interest.Score >= 70 && a >= 25 && a <= 31) years = Math.Min(8, years + 1);
            if (interest.Score < 35 && years > 1) years -= 1;
            return new ContractOffer { Salary = salary, Years = years };
        }

        /// <summary>How good an offer looks to him: 1 is exactly his ask from this team.</summary>
        public static double Utility(League league, Player p, Team team, ContractOffer offer, ContractOffer? general = null)
        {
            var ask = AskFrom(league, p, team, general);
            var term = Term(league, p);
            return 1 + (offer.Salary / ask.Salary - 1) * term.MoneyWeight - term.Penalty(offer.Years, ask.Years) - TwoWayPenalty(p, offer);
        }

        /// <summary>An established player takes a two-way offer as a slight; a depth player barely minds.</summary>
        private static double TwoWayPenalty(Player p, ContractOffer offer)
        {
            if (offer.TwoWay != true) return 0;
            var o = Ratings.Overall(p);
            return o >= 72 ? 0.15 : o >= 66 ? 0.07 : 0.02;
        }

        private static double Bar(NegotiationState? talks, double faRound = 0) => 1 - faRound * FaRoundDrop + (talks?.Annoyance ?? 0);

        /// <summary>The salary that would get him to yes at a given term.</summary>
        public static double SalaryNeeded(League league, Player p, Team team, double years, double bar, ContractOffer? general = null)
        {
            var ask = AskFrom(league, p, team, general);
            var term = Term(league, p);
            var ratio = 1 + (bar - 1 + term.Penalty(years, ask.Years)) / term.MoneyWeight;
            return Math.Min(MaxSalary(league), Math.Max(Contracts.MinSalary, Contracts.Round25K(ratio * ask.Salary + 12_500)));
        }

        /// <summary>What each length of deal would take right now, from one year to eight.</summary>
        public static List<(double Years, double Salary)> PriceByTerm(League league, Player p, Team team, ContractOffer? general = null, double faRound = 0)
        {
            general ??= Contracts.Asking(league, p);
            var talks = league.Negotiations != null && league.Negotiations.TryGet(p.Id, out var n) && n.TeamId == team.Id ? n : null;
            var bar = Bar(talks, faRound);
            return Enumerable.Range(1, 8).Select(y => ((double)y, SalaryNeeded(league, p, team, y, bar, general))).ToList();
        }

        /// <summary>His answer to an offer. The talks are kept on the league.</summary>
        /// <param name="faRound">Free agents lower their bar a little each round of bidding.</param>
        public static OfferReply Respond(League league, Player p, Team team, ContractOffer offer, double faRound = 0, ContractOffer? general = null)
        {
            static string Money(double x, int digits) => Js.Fixed(x / 1e6, digits);
            static OfferReply Refuse(string why) => new OfferReply { Result = "refuse", Message = why };
            if (offer.Years < 1 || offer.Years > 8) return Refuse("Contracts run 1 to 8 years.");
            var max = MaxSalary(league);
            if (offer.Salary < Contracts.MinSalary || offer.Salary > max) return Refuse($"Salary must be between ${Js.Text(Contracts.MinSalary / 1e6)}M and ${Money(max, 1)}M.");
            var all = league.Negotiations ??= new JsMap<NegotiationState>();
            if (!all.TryGet(p.Id, out var talks) || talks.Season != league.Season || talks.TeamId != team.Id) all[p.Id] = talks = new NegotiationState { Season = league.Season, TeamId = team.Id };
            if (talks.Attempts >= MaxAttempts) return Refuse($"{p.LastName}'s camp has stopped taking calls. He'll see what the market says.");
            talks.Attempts++;
            general ??= Contracts.Asking(league, p);
            var bar = Bar(talks, faRound);
            var utility = Utility(league, p, team, offer, general);
            var left = MaxAttempts - talks.Attempts;
            if (utility >= bar) return new OfferReply { Result = "accept", Message = $"{p.LastName} accepts: {Js.Text(offer.Years)} yr × ${Money(offer.Salary, 2)}M." };
            if (utility >= bar - CounterWindow)
            {
                // At the term he'd like, unless the one offered costs him little.
                var preferred = AskFrom(league, p, team, general).Years;
                var years = SalaryNeeded(league, p, team, offer.Years, bar, general) <= SalaryNeeded(league, p, team, preferred, bar, general) * 1.03 ? offer.Years : preferred;
                // An established player who was offered a two-way deal asks for a one-way one.
                var twoWay = offer.TwoWay == true;
                var oneWay = twoWay && TwoWayPenalty(p, offer) >= 0.05;
                var counter = new ContractOffer { Salary = SalaryNeeded(league, p, team, years, bar, general), Years = years, TwoWay = twoWay ? !oneWay : (bool?)null };
                return new OfferReply { Result = "counter", Counter = counter, AttemptsLeft = left, Message = $"{p.LastName} counters at {Js.Text(years)} yr × ${Money(counter.Salary, 2)}M{(oneWay ? ", one-way" : "")}." };
            }
            talks.Annoyance += LowballPenalty;
            return new OfferReply { Result = "reject", AttemptsLeft = left, Message = $"{p.LastName}'s agent calls that offer insulting. His price just went up." };
        }

        /// <summary>What an AI team is willing to pay a player a season.</summary>
        internal static double AiValuation(League league, Team team, Player p)
        {
            var strategy = TradeBlocks.Strategy(team);
            var a = Ratings.Age(p, league.Season) + 1;
            var v = Contracts.MarketValue(p, league.Season, league.Settings.SalaryCap);
            if (strategy == "contend") v *= a >= 30 ? 1.1 : 1.05;
            if (strategy == "rebuild") v *= a >= 30 ? 0.75 : a <= 24 ? 1.05 : 0.9;
            return Contracts.Round25K(v);
        }
    }
}
