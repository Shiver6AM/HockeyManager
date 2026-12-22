using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Ten days of free agency. A free agent listens for three to five days from his first offer, then signs the best one that
    /// clears his bar, or turns them all down and lowers it. Offers are sealed. The twin of that part of sim-core's offseason.ts.
    /// </summary>
    public static class FreeAgency
    {
        public const double Days = 10;
        internal const double ListenMin = 3, ListenMax = 5;

        private static readonly char[] Groups = { 'G', 'D', 'F' };
        private static int Target(char g) => g == 'F' ? 14 : g == 'D' ? 8 : 2;
        private static int Dressed(char g) => g == 'F' ? 12 : g == 'D' ? 6 : 1;

        /// <summary>Today's day of free agency, from 1. (Older saves ran in three rounds.)</summary>
        public static double Today(OffseasonState os) => os.FaDay ??= ((os.FaRound ?? 1) - 1) * 3 + 1;

        private static void StartClock(League league, Player p)
        {
            var os = league.Offseason!;
            var clock = os.FaClock ??= new JsMap<double>();
            if (clock.Has(p.Id)) return;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"fa-listen:{Js.Text(league.Season)}:{p.Id}:{Js.Text(os.FaHoldouts?.Or(p.Id, 0) ?? 0)}"));
            clock[p.Id] = Math.Min(Days, Today(os) + rng.Int(ListenMin, ListenMax));
        }

        /// <summary>Days until he decides (0 is today), or null if nobody has made him an offer.</summary>
        public static double? DecidesIn(League league, string playerId)
        {
            var os = league.Offseason;
            return os?.FaClock != null && os.FaClock.TryGet(playerId, out var due) ? Math.Max(0, due - Today(os)) : (double?)null;
        }

        /// <summary>A sealed bid. It replaces the team's earlier one for him.</summary>
        public static void Bid(League league, Team team, Player p, ContractOffer offer)
        {
            var os = league.Offseason;
            if (os == null || os.Stage != "free-agency") throw new InvalidOperationException("Bids are only taken during free agency");
            if (!Rosters.IsFreeAgent(league, p)) throw new InvalidOperationException("That player is not a free agent");
            if (offer.Years < 1 || offer.Years > 8) throw new InvalidOperationException("Contracts run 1 to 8 years");
            if (offer.Salary < Contracts.MinSalary) throw new InvalidOperationException("Offer is below the league minimum");
            if (offer.Salary > Contracts.CapRoom(league, team)) throw new InvalidOperationException("Not enough cap room for that offer");
            BidsOf(os, team)[p.Id] = offer;
            StartClock(league, p);
        }

        private static JsMap<ContractOffer> BidsOf(OffseasonState os, Team team)
        {
            var bids = os.Bids ??= new JsMap<JsMap<ContractOffer>>();
            if (!bids.TryGet(team.Id, out var mine)) bids[team.Id] = mine = new JsMap<ContractOffer>();
            return mine;
        }

        public static void WithdrawBid(League league, Team team, string playerId)
        {
            if (league.Offseason?.Bids != null && league.Offseason.Bids.TryGet(team.Id, out var mine)) mine.Remove(playerId);
        }

        /// <summary>The overall of the last man who'd dress in a group (0 if there aren't enough).</summary>
        private static double Weakest(List<Player> roster, char g)
        {
            var mine = roster.Where(p => Ratings.Group(p) == g).Select(Ratings.Overall).OrderByDescending(x => x).ToList();
            return mine.Count >= Dressed(g) ? mine[Dressed(g) - 1] : 0;
        }

        /// <summary>Where a team is short of players, or has a weak link a free agent could replace.</summary>
        private static List<char> Needs(League league, Team team)
        {
            var roster = Farm.NhlRoster(league, team);
            List<Player>? pool = null;
            return Groups.Where(g =>
            {
                if (roster.Count(p => Ratings.Group(p) == g) < Target(g)) return true;
                var weakest = Weakest(roster, g);
                pool ??= Rosters.FreeAgents(league);
                return pool.Any(p => Ratings.Group(p) == g && Ratings.Overall(p) >= weakest + 4);
            }).ToList();
        }

        private static double AskOf(OffseasonState os, Player p) => os.FreeAgentAsks.TryGet(p.Id, out var a) ? a.Salary : double.PositiveInfinity;

        private static double Lowered(double salary, double by) => Math.Max(Contracts.MinSalary, Contracts.Round25K(salary * by));

        private static void AiBids(League league, Rng rng, double day)
        {
            var os = league.Offseason!;
            foreach (var team in rng.Shuffle(league.Teams.Values().Where(t => t.Controller.Kind == "ai").ToList()))
            {
                // Every front office is on the phones on day one, then checks in every few days.
                if (day > 1 && !rng.Chance(0.5)) continue;
                var size = Farm.NhlRoster(league, team).Count;
                if (size >= Contracts.SummerRosterMax - 2 || team.Roster.Count >= Farm.ContractMax - 1) continue;
                var needs = Needs(league, team);
                if (needs.Count == 0) continue;
                var mine = BidsOf(os, team);
                // Teams under the salary floor overpay to get there.
                var gap = Math.Max(0, league.Settings.SalaryFloor - Contracts.Payroll(league, team));
                var boost = 1 + Math.Min(0.6, gap / league.Settings.SalaryCap * 2.5);
                double offered = 0;
                foreach (var o in mine.Values()) offered += o.Salary;
                var room = Contracts.CapRoom(league, team) - 1_000_000 * Math.Max(0, Contracts.RosterMax - size - 2) - offered;
                // Each team looks at a slice of the affordable players it needs, favoring the better ones.
                var candidates = Rosters.FreeAgents(league).Where(p => !mine.Has(p.Id) && needs.Contains(Ratings.Group(p)) && AskOf(os, p) <= room).ToList();
                var pool = new List<Player>();
                while (pool.Count < 6 && candidates.Count > 0)
                {
                    var i = rng.Weighted(candidates.Select(p => JsMath.Exp((Ratings.Overall(p) - 65) / 6)).ToList());
                    pool.Add(candidates[i]);
                    candidates.RemoveAt(i);
                }
                var made = mine.Count;
                foreach (var p in pool)
                {
                    if (made >= (gap > 0 ? 7 : 5)) break;
                    if (!os.FreeAgentAsks.TryGet(p.Id, out var general)) continue;
                    var ask = Negotiation.AskFrom(league, p, team, general);
                    // Around what he asks of them, up to what they think he's worth (a bit more for a real need).
                    var value = Negotiation.AiValuation(league, team, p) * 1.1 * boost;
                    var offer = new ContractOffer { Salary = Contracts.Round25K(Math.Min(value, Math.Max(ask.Salary * rng.Normal(1.03, 0.06) * boost, Contracts.MinSalary))), Years = ask.Years };
                    if (offer.Salary > room || offer.Salary < Contracts.MinSalary) continue;
                    mine[p.Id] = offer;
                    StartClock(league, p);
                    room -= offer.Salary;
                    made++;
                }
            }
        }

        /// <summary>One day: AI teams make offers, then everyone who's done listening decides, stars first. On the last day they all do.</summary>
        internal static (List<FaResult> Signed, List<FaHoldout> Holdouts) Day(League league)
        {
            var os = league.Offseason!;
            var day = Today(os);
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"fa-day:{Js.Text(league.Season)}:{Js.Text(day)}"));
            AiBids(league, rng, day);
            var bids = os.Bids ??= new JsMap<JsMap<ContractOffer>>();
            var clock = os.FaClock ??= new JsMap<double>();
            var turnedDown = os.FaHoldouts ??= new JsMap<double>();
            var signed = new List<FaResult>();
            var holdouts = new List<FaHoldout>();
            foreach (var p in Js.Sort(Rosters.FreeAgents(league), (a, b) => Ratings.Overall(b) - Ratings.Overall(a)))
            {
                if (!clock.TryGet(p.Id, out var due) || due > day && day < Days) continue;
                clock.Remove(p.Id);
                var offers = new List<(Team Team, ContractOffer Offer)>();
                foreach (var b in bids.Entries())
                    if (b.Value.TryGet(p.Id, out var o)) offers.Add((league.Teams[b.Key], o));
                if (offers.Count == 0) continue;
                var ask = os.FreeAgentAsks.TryGet(p.Id, out var asked) ? asked : Contracts.Asking(league, p);
                // An AI team that has filled the hole since doesn't follow through.
                var valid = offers.Where(o => o.Offer.Salary <= Contracts.CapRoom(league, o.Team) && o.Team.Roster.Count < Farm.ContractMax
                    && (o.Team.Controller.Kind != "ai" || Needs(league, o.Team).Contains(Ratings.Group(p)))).ToList();
                if (valid.Count == 0)
                {
                    // They've all moved on: he's back on the market.
                    Signings.ClearBids(os, p.Id);
                    continue;
                }
                var best = valid[0];
                var most = double.NegativeInfinity;
                foreach (var o in valid)
                {
                    var u = Negotiation.Utility(league, p, o.Team, o.Offer, ask) + rng.Next() * 1e-6;
                    if (u > most) (best, most) = (o, u);
                }
                var n = turnedDown.Or(p.Id, 0);
                if (most >= Math.Max(0.8, 1 - 0.06 * n - 0.004 * (day - 1)))
                {
                    Signings.SignFreeAgent(league, best.Team, p, best.Offer);
                    signed.Add(new FaResult { Round = day, PlayerId = p.Id, TeamId = best.Team.Id, Offer = best.Offer, Bidders = offers.Count });
                    continue;
                }
                // Nothing good enough: every offer comes off the table and he waits for better.
                holdouts.Add(new FaHoldout { Day = day, PlayerId = p.Id, TeamIds = offers.Select(o => o.Team.Id).ToList() });
                Signings.ClearBids(os, p.Id);
                turnedDown[p.Id] = n + 1;
                if (asked != null) asked.Salary = Lowered(asked.Salary, 0.9);
            }
            (os.FaLog ??= new List<FaResult>()).AddRange(signed);
            (os.FaHoldoutLog ??= new List<FaHoldout>()).AddRange(holdouts);
            os.FaDay = day + 1;
            // Players nobody is talking to come down a little each day.
            foreach (var x in os.FreeAgentAsks.Entries())
                if (!clock.Has(x.Key)) x.Value.Salary = Lowered(x.Value.Salary, 0.97);
            return (signed, holdouts);
        }

        /// <summary>When it's over, AI teams fill the holes they have left at asking price. Returns how many signed.</summary>
        internal static int FillHoles(League league)
        {
            var os = league.Offseason!;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"fa:{Js.Text(league.Season)}"));
            var signed = 0;
            for (var round = 0; round < 4; round++)
            {
                foreach (var team in rng.Shuffle(league.Teams.Values().Where(t => t.Controller.Kind == "ai").ToList()))
                {
                    var roster = Farm.NhlRoster(league, team);
                    var need = Groups.FirstOrDefault(g => roster.Count(p => Ratings.Group(p) == g) < Target(g));
                    var isShort = need != default;
                    // Teams under the salary floor have to spend: the best upgrade there is.
                    if (!isShort && Contracts.Payroll(league, team) < league.Settings.SalaryFloor) need = Needs(league, team).FirstOrDefault();
                    if (need == default || roster.Count >= Contracts.RosterMax + 2 || team.Roster.Count >= Farm.ContractMax) continue;
                    var room = Contracts.CapRoom(league, team) - 1_500_000 * Math.Max(0, Contracts.RosterMax - roster.Count - 1);
                    var rebuild = team.Controller.Strategy == "rebuild";
                    var weakest = Weakest(roster, need);
                    Player? best = null;
                    double most = 0;
                    foreach (var p in Rosters.FreeAgents(league))
                    {
                        if (Ratings.Group(p) != need || !(AskOf(os, p) <= room) || !isShort && !(Ratings.Overall(p) > weakest)) continue;
                        var a = Ratings.Age(p, league.Season) + 1;
                        var value = Ratings.Overall(p) + (rebuild ? Math.Max(0, 27 - a) * 0.4 : 0) - (rebuild && a >= 31 ? 3 : 0);
                        if (best == null || value > most) (best, most) = (p, value);
                    }
                    if (best == null) continue;
                    Signings.SignFreeAgent(league, team, best);
                    signed++;
                }
                foreach (var ask in os.FreeAgentAsks.Values())
                {
                    ask.Salary = Lowered(ask.Salary, 0.8);
                    ask.Years = Math.Min(ask.Years, 2);
                }
            }
            return signed;
        }
    }
}
