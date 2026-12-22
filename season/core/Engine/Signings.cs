using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Contracts being agreed and ended: extensions, offers answered the next day, free agents, prospects turning pro, releases.
    /// The twin of those parts of sim-core's offseason.ts; <see cref="Offseason"/> has the summer itself.
    /// </summary>
    public static class Signings
    {
        private static InvalidOperationException Refuse(string why) => new InvalidOperationException(why);
        internal static string Name(Player p) => $"{p.FirstName} {p.LastName}";
        /// <summary>"3 yr × $4.50M".</summary>
        internal static string Terms(ContractOffer c) => $"{Js.Text(c.Years)} yr × ${Js.Fixed(c.Salary / 1e6, 2)}M";

        /// <summary>Put an agreed contract in force.</summary>
        internal static void Apply(League league, Player p, ContractOffer offer)
        {
            var yearsIn = Prospects.ProSeasons(league, p).Count + 1;
            var twoWay = offer.TwoWay ?? Contracts.DefaultTwoWay(p, offer.Salary);
            p.Contract = new Contract { Salary = offer.Salary, YearsLeft = offer.Years, Kind = "standard", ExpiresAs = Contracts.ExpiresAs(Ratings.Age(p, league.Season) + 1 + offer.Years, yearsIn + offer.Years), TwoWay = twoWay };
            if (twoWay) p.Contract.MinorSalary = Contracts.MinorSalary(p.Contract);
            p.Extension = null;
        }

        private static Contract EntryLevel() => new Contract { Salary = Contracts.EntrySalary, YearsLeft = 3, Kind = "ELC", ExpiresAs = "RFA", TwoWay = true, MinorSalary = 85_000 };

        // ---- Extensions ----

        /// <summary>Can he be offered a new deal now? In the last year of his contract, or when it's up this summer.</summary>
        public static bool CanExtend(League league, Player p)
        {
            if (p.Contract == null || string.IsNullOrEmpty(p.TeamId)) return false;
            if (league.Phase != "offseason") return p.Contract.YearsLeft == 1;
            var stage = league.Offseason?.Stage;
            if (stage == "free-agency" && RestrictedFreeAgents.CaseOf(league, p.Id)?.TeamId == p.TeamId) return true; // still unsigned
            return league.Offseason != null && league.Offseason.Expiring.Has(p.Id) && (stage == "draft" || stage == "re-sign");
        }

        /// <summary>Would he fit under next season's cap?</summary>
        private static bool FitsNextSeason(League league, Team team, Player p, ContractOffer offer)
        {
            double sum = 0;
            foreach (var id in team.Roster)
            {
                if (id == p.Id) continue;
                var x = league.Players[id];
                if (x.Contract == null || !(x.Contract.YearsLeft > 1) && x.Extension == null) continue;
                if (x.Extension == null) sum += Farm.CapHit(x);
                else
                {
                    var next = x.Copy();
                    next.Contract = x.Contract.Copy();
                    next.Contract.Salary = x.Extension.Salary;
                    sum += Farm.CapHit(next);
                }
            }
            return sum + offer.Salary <= league.Settings.SalaryCap;
        }

        private const string OverCap = "That deal would put you over next season’s cap";

        /// <summary>Offer a new deal. If he accepts, it's kept on him until his contract runs out.</summary>
        public static OfferReply Extend(League league, Team team, Player p, ContractOffer offer)
        {
            if (p.TeamId != team.Id) throw Refuse("Not your player");
            if (!CanExtend(league, p)) throw Refuse("He is not eligible for an extension right now");
            if (p.Extension != null) throw Refuse("He has already agreed to a new deal");
            var restricted = RestrictedFreeAgents.CaseOf(league, p.Id) != null;
            // An unsigned restricted free agent's qualifying offer is already on the books.
            if (restricted)
            {
                if (offer.Salary > Contracts.CapRoom(league, team) + p.Contract!.Salary) throw Refuse("Not enough cap room for that deal");
            }
            else if (!FitsNextSeason(league, team, p, offer)) throw Refuse(OverCap);
            var ask = league.Offseason != null && league.Offseason.Expiring.TryGet(p.Id, out var asked) ? asked : Contracts.Asking(league, p);
            var r = Negotiation.Respond(league, p, team, offer, general: ask);
            if (r.Result != "accept") return r;
            if (restricted)
            {
                Apply(league, p, offer);
                RestrictedFreeAgents.Settle(league, p);
                Farm.Log(league, "re-sign", team, p, $"{Name(p)} re-signs: {Terms(offer)}");
            }
            else
            {
                p.Extension = offer;
                Farm.Log(league, "extension", team, p, $"{Name(p)} agrees to a new deal: {Terms(offer)}");
            }
            return r;
        }

        // ---- Offers answered the next day ----

        /// <summary>Offers during the draft and the re-signing week are answered the next day.</summary>
        public static bool AreDeferred(League league) => league.Phase == "offseason" && (league.Offseason?.Stage == "draft" || league.Offseason?.Stage == "re-sign");

        /// <summary>Make an offer that's answered the next day. Returns what his agent says.</summary>
        public static string Submit(League league, Team team, Player p, ContractOffer offer)
        {
            if (!AreDeferred(league)) throw Refuse("Offers are answered on the spot right now");
            if (p.TeamId != team.Id) throw Refuse("Not your player");
            if (!CanExtend(league, p)) throw Refuse("He is not eligible for a new deal right now");
            if (p.Extension != null) throw Refuse("He has already agreed to a new deal");
            if (offer.Years < 1 || offer.Years > 8) throw Refuse("Contracts run 1 to 8 years");
            if (offer.Salary < Contracts.MinSalary) throw Refuse("Offer is below the league minimum");
            if (!FitsNextSeason(league, team, p, offer)) throw Refuse(OverCap);
            if (league.Negotiations != null && league.Negotiations.TryGet(p.Id, out var talks) && talks.TeamId == team.Id && talks.Season == league.Season && talks.Attempts >= Negotiation.MaxAttempts)
                throw Refuse($"{p.LastName}'s camp has stopped taking calls. He'll see what the market says.");
            var os = league.Offseason!;
            (os.PendingOffers ??= new JsMap<PendingOffer>())[p.Id] = new PendingOffer { TeamId = team.Id, Offer = offer, MadeOn = os.ResignDay ?? 0 };
            return $"Offer sent to {Name(p)}'s agent. Expect an answer tomorrow.";
        }

        public static void WithdrawOffer(League league, Team team, string playerId)
        {
            var pending = league.Offseason?.PendingOffers;
            if (pending != null && pending.TryGet(playerId, out var x) && x.TeamId == team.Id) pending.Remove(playerId);
        }

        /// <summary>Accept what he came back with: he proposed it, so it's a deal.</summary>
        public static void AcceptCounter(League league, Team team, Player p)
        {
            var responses = league.Offseason?.Responses;
            if (responses == null || !responses.TryGet(p.Id, out var r) || r.TeamId != team.Id || r.Result != "counter" || r.Counter == null) throw Refuse("There is no counter-offer to accept");
            if (!CanExtend(league, p) || p.Extension != null) throw Refuse("He is no longer available on those terms");
            if (!FitsNextSeason(league, team, p, r.Counter)) throw Refuse(OverCap);
            p.Extension = r.Counter;
            Farm.Log(league, "extension", team, p, $"{Name(p)} agrees to a new deal: {Terms(r.Counter)}");
            responses[p.Id] = new OfferResponse { TeamId = r.TeamId, Day = r.Day, Result = "accept", Offer = r.Counter, Message = $"{p.LastName} accepts: {Terms(r.Counter)}." };
        }

        /// <summary>The morning after: everyone with an offer answers it. A close one sometimes takes another day, but not on the last.</summary>
        internal static void AnswerPending(League league, bool lastDay = false)
        {
            var os = league.Offseason!;
            var pending = os.PendingOffers;
            if (pending == null) return;
            var day = os.ResignDay ?? 0;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"answers:{Js.Text(league.Season)}:{Js.Text(day)}"));
            foreach (var id in pending.Keys().OrderBy(x => x, StringComparer.Ordinal))
            {
                var x = pending[id];
                if (!league.Players.TryGet(id, out var p) || !league.Teams.TryGet(x.TeamId, out var team) || p.TeamId != team.Id || p.Extension != null || !CanExtend(league, p))
                {
                    pending.Remove(id);
                    continue;
                }
                var responses = os.Responses ??= new JsMap<OfferResponse>();
                var u = Negotiation.Utility(league, p, team, x.Offer, os.Expiring[p.Id]);
                if (!lastDay && x.Delayed != true && u >= 0.9 && u < 1.05 && rng.Chance(0.3))
                {
                    x.Delayed = true;
                    responses[id] = new OfferResponse { TeamId = team.Id, Offer = x.Offer, Day = day, Result = "considering", Message = $"{p.LastName}'s agent says he's thinking it over. Expect an answer tomorrow." };
                    continue;
                }
                pending.Remove(id);
                OfferReply r;
                try
                {
                    r = Extend(league, team, p, x.Offer);
                }
                catch (InvalidOperationException e)
                {
                    r = new OfferReply { Result = "refuse", Message = e.Message };
                }
                responses[id] = new OfferResponse { TeamId = team.Id, Offer = x.Offer, Day = day, Result = r.Result, Counter = r.Counter, Message = r.Message };
            }
        }

        // ---- Free agents ----

        /// <summary>Sign a free agent, at his asking price unless something else was agreed.</summary>
        public static void SignFreeAgent(League league, Team team, Player p, ContractOffer? offer = null)
        {
            var os = league.Offseason;
            if (offer == null && (os == null || !os.FreeAgentAsks.TryGet(p.Id, out offer))) throw Refuse("No asking price for that player");
            Apply(league, p, offer!);
            p.TeamId = team.Id;
            p.Farm = null; // (he may have been with another team's farm team)
            team.Roster.Add(p.Id);
            if (os != null)
            {
                os.FreeAgentAsks.Remove(p.Id);
                os.FaClock?.Remove(p.Id);
                ClearBids(os, p.Id);
            }
            Farm.Log(league, "signing", team, p, $"Signs {Name(p)} ({p.Pos}, {Js.Text(Ratings.Overall(p))} OVR): {Terms(offer!)}");
        }

        internal static void ClearBids(OffseasonState os, string playerId)
        {
            if (os.Bids == null) return;
            foreach (var b in os.Bids.Values()) b.Remove(playerId);
        }

        /// <summary>Negotiate with a free agent in training camp or during the season. He signs at once if he accepts.</summary>
        /// <param name="ask">His asking price now.</param>
        public static OfferReply NegotiateWithFreeAgent(League league, Team team, Player p, ContractOffer offer, ContractOffer ask)
        {
            if (!Rosters.IsFreeAgent(league, p)) throw Refuse("That player is not a free agent");
            if (league.Phase == "offseason" && league.Offseason?.Stage != "training-camp") throw Refuse("Free agents can be signed directly in training camp or during the season");
            if (offer.Salary > Contracts.CapRoom(league, team)) throw Refuse("Not enough cap room for that offer");
            // He's running out of options, so he's a bit easier to sign.
            var r = Negotiation.Respond(league, p, team, offer, faRound: 2, general: ask);
            if (r.Result == "accept") SignFreeAgent(league, team, p, offer);
            return r;
        }

        // ---- Prospects and releases ----

        private static void NotAProspect(Team team, Player p) => team.Prospects = (team.Prospects ?? new List<string>()).Where(id => id != p.Id).ToList();

        private static void TurnPro(Team team, Player p)
        {
            if (p.ProspectOf != team.Id) throw Refuse("Not one of your prospects");
            NotAProspect(team, p);
            p.ProspectOf = null;
            p.TeamId = team.Id;
            p.Farm = null;
            p.Contract = EntryLevel();
            team.Roster.Add(p.Id);
        }

        public static void Promote(League league, Team team, Player p)
        {
            TurnPro(team, p);
            Farm.Log(league, "promotion", team, p, $"{Name(p)} ({p.Pos}, {Js.Text(Ratings.Overall(p))} OVR, age {Js.Text(Ratings.Age(p, league.Season + (league.Phase == "offseason" ? 1 : 0)))}) signs his entry-level deal and joins the roster");
        }

        /// <summary>Sign an unsigned prospect to his entry-level deal and send him to the farm team.</summary>
        public static void PromoteToFarm(League league, Team team, Player p)
        {
            if (p.ProspectOf == team.Id && team.Roster.Count >= Farm.ContractMax) throw Refuse($"You're at the {Farm.ContractMax}-contract limit");
            TurnPro(team, p);
            p.Farm = true;
            Farm.Log(league, "promotion", team, p, $"{Name(p)} signs his entry-level deal and joins {Farm.AffiliateLabel(league, team)}");
        }

        /// <summary>Send a young player on an entry-level deal back among the prospects.</summary>
        public static void Demote(League league, Team team, Player p)
        {
            if (p.TeamId != team.Id) throw Refuse("Not on your roster");
            if (p.Contract?.Kind != "ELC" && Ratings.Age(p, league.Season) > 22) throw Refuse("Only young players on entry-level deals can be sent down");
            team.Roster = team.Roster.Where(id => id != p.Id).ToList();
            (team.Prospects ??= new List<string>()).Add(p.Id);
            p.TeamId = null;
            p.ProspectOf = team.Id;
            p.Contract = null;
            Farm.Log(league, "send-down", team, p, $"{Name(p)} sent down to develop");
        }

        /// <summary>Let a player or prospect go. What's left of a contract is bought out.</summary>
        public static void Release(League league, Team team, Player p)
        {
            var onRoster = p.TeamId == team.Id;
            if (!onRoster && p.ProspectOf != team.Id) throw Refuse("Not your player");
            if (onRoster && Contracts.Buyout(league, p) is { } buyout && buyout.PerSeason > 0)
            {
                var from = Contracts.CapSeason(league);
                (team.DeadCap ??= new List<DeadCapHit>()).Add(new DeadCapHit { PlayerName = Name(p), Amount = buyout.PerSeason, FromSeason = from, UntilSeason = from + buyout.Seasons - 1 });
                Farm.Log(league, "buyout", team, p, $"{Name(p)} bought out: ${Js.Fixed(buyout.PerSeason / 1e6, 2)}M dead cap for {Js.Text(buyout.Seasons)} seasons");
            }
            p.Extension = null;
            team.Roster = team.Roster.Where(id => id != p.Id).ToList();
            NotAProspect(team, p);
            p.TeamId = null;
            p.ProspectOf = null;
            p.Contract = null;
            if (league.Offseason != null) league.Offseason.FreeAgentAsks[p.Id] = Contracts.Asking(league, p);
            Farm.Log(league, "release", team, p, $"{Name(p)} released");
        }
    }
}
