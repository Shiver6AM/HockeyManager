using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What a team can still take on, as every page about signing somebody needs it.</summary>
    public sealed class RoomInfo
    {
        /// <summary>"season", or the summer's stage: "draft", "re-sign", "free-agency", "training-camp", "fantasy-draft".</summary>
        public string Stage = "season";
        /// <summary>The day of the re-signing week or of free agency, and how many there are.</summary>
        public double Day, Days;
        /// <summary>The cap this season (next season's, during the summer), and next season's while this one is on.</summary>
        public CapYear Cap = null!;
        public CapYear? NextCap;
        /// <summary>Dollars under it, what's in offers nobody has answered, and how many of those there are.</summary>
        public double Room => Cap.Room;
        public double Offered;
        public int Offers;
        /// <summary>Healthy men on the main roster, and everybody under contract.</summary>
        public int Healthy, HealthyMost = Farm.ActiveMax, Contracts, ContractsMost = Farm.ContractMax;
        public string FarmTeam = "";

        internal static RoomInfo Of(League league, Team mine)
        {
            var os = league.Phase == "offseason" ? league.Offseason : null;
            var room = new RoomInfo
            {
                Stage = os?.Stage ?? "season", Cap = CapYear.Of(league, mine, Season.Contracts.CapSeason(league), true), NextCap = os != null || league.Phase == "offseason" ? null : CapYear.Of(league, mine, league.Season + 1, true),
                Healthy = Farm.ActiveRoster(league, mine).Count, Contracts = mine.Roster.Count, FarmTeam = Farm.AffiliateLabel(league, mine),
            };
            if (os == null) return room;
            (room.Day, room.Days) = os.Stage == "re-sign" ? (os.ResignDay ?? Offseason.ResignDays, Offseason.ResignDays) : os.Stage == "free-agency" ? (Calendar.FreeDay(os), FreeAgency.Days) : (0, 0);
            var out_ = new List<ContractOffer>();
            if (os.Bids != null && os.Bids.TryGet(mine.Id, out var bids)) out_.AddRange(bids.Values());
            if (os.Sheets != null && os.Sheets.TryGet(mine.Id, out var sheets)) out_.AddRange(sheets.Values());
            if (os.PendingOffers != null) out_.AddRange(os.PendingOffers.Values().Where(o => o.TeamId == mine.Id).Select(o => o.Offer));
            (room.Offers, room.Offered) = (out_.Count, out_.Sum(o => o.Salary));
            return room;
        }
    }

    /// <summary>So much a year, for so long.</summary>
    public sealed class DealInfo
    {
        public double Salary, Years;
        public bool TwoWay;

        internal static DealInfo? Of(ContractOffer? o) => o == null ? null : new DealInfo { Salary = o.Salary, Years = o.Years, TwoWay = o.TwoWay == true };
    }

    /// <summary>A man on the market, or about to be.</summary>
    public sealed class FreeAgentRow
    {
        /// <summary>His numbers are his last season's, if he hasn't played this one.</summary>
        public PlayerInfo Player = null!;
        /// <summary>The season they're from. Null if he has never played one.</summary>
        public double? StatsSeason;
        public double CareerGames;
        public DealTerms Terms = null!;
        /// <summary>Teams with an offer in, and the days until he decides (0 is today; null if nobody has made him one).</summary>
        public int Offers;
        public double? DecidesIn;
        /// <summary>Times he has turned everybody down.</summary>
        public double Holdouts;
        public DealInfo? Mine;

        /// <summary>Still somebody's, with his deal running out: "UFA" or "RFA", whether his team is letting him go or has qualified him, and whether it's the player's own.</summary>
        public string Status = "";
        public bool LettingGo, Qualified, Ours;

        internal static FreeAgentRow Of(League league, Player p, Team mine, ContractOffer ask, double round)
        {
            var row = new FreeAgentRow { Player = PlayerInfo.Of(league, p, mine), Terms = DealTerms.Of(league, p, mine, ask, round) };
            row.StatsSeason = LastPlayed(league, p, row.Player);
            row.CareerGames = Career(league, p);
            return row;
        }

        /// <summary>Give him his last season's numbers if he has none this season. Returns the season they're from.</summary>
        internal static double? LastPlayed(League league, Player p, PlayerInfo info)
        {
            if ((info.Skater?.Gp ?? info.GoalieStats?.Gp ?? 0) > 0) return league.Season;
            (info.Skater, info.GoalieStats) = (null, null);
            var last = Lines(league, p).FindLast(c => (c.Skater?.Gp ?? c.Goalie?.Gp ?? 0) > 0);
            if (last == null) return null;
            if (last.Skater != null) info.Skater = new SkaterLine(last.Skater);
            if (last.Goalie != null) info.GoalieStats = new GoalieLine(last.Goalie);
            return last.Season;
        }

        private static List<CareerLine> Lines(League league, Player p) => league.CareerStats != null && league.CareerStats.TryGet(p.Id, out var lines) ? lines : new List<CareerLine>();

        private static double Career(League league, Player p)
        {
            var past = Lines(league, p).Where(c => c.Season != league.Season).Sum(c => c.Skater?.Gp ?? c.Goalie?.Gp ?? 0);
            var now = Lines(league, p).Where(c => c.Season == league.Season).Sum(c => c.Skater?.Gp ?? c.Goalie?.Gp ?? 0);
            var live = p.Pos == "G" ? league.GoalieStats.TryGet(p.Id, out var g) ? g.Gp : 0 : league.SkaterStats.TryGet(p.Id, out var s) ? s.Gp : 0;
            return past + Math.Max(now, live);
        }
    }

    /// <summary>Everybody without a team, who's about to be, and who has signed.</summary>
    public sealed class FreeAgentsPage
    {
        public RoomInfo Room = null!;
        /// <summary>Offers are sealed and answered in days, or answered there and then. Neither: nobody can be signed yet.</summary>
        public bool Bidding, Signing;
        public List<FreeAgentRow> Players = new List<FreeAgentRow>();
        /// <summary>Before free agency opens: every team's men whose deals are up.</summary>
        public List<FreeAgentRow> Coming = new List<FreeAgentRow>();
        /// <summary>The latest first: the day, who, where, for what, and how many wanted him.</summary>
        public List<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)> Signed = new List<(double, PlayerRef, TeamInfo, DealInfo, double)>();
        /// <summary>Who turned down every offer he had: how many, whether one was the player's, and whether he has signed since.</summary>
        public List<(double Day, PlayerRef Player, int Bidders, bool Mine, bool Since)> Refused = new List<(double, PlayerRef, int, bool, bool)>();

        private const int Most = 400;

        /// <summary>What he asks once the season is on: a year, for less.</summary>
        internal static ContractOffer InSeason(League league, Player p) => new ContractOffer { Salary = Math.Max(Contracts.MinSalary, Contracts.Round25K(Contracts.Asking(league, p).Salary * 0.6)), Years = 1 };

        internal static ContractOffer Asks(League league, Player p) => league.Offseason != null && league.Offseason.FreeAgentAsks.TryGet(p.Id, out var ask) ? ask : InSeason(league, p);

        internal static FreeAgentsPage Of(League league, Team mine) => Memo.Within(() =>
        {
            var page = new FreeAgentsPage { Room = RoomInfo.Of(league, mine) };
            var (os, stage) = (league.Phase == "offseason" ? league.Offseason : null, page.Room.Stage);
            page.Bidding = stage == "free-agency";
            page.Signing = stage is "season" or "training-camp";
            foreach (var p in Rosters.FreeAgents(league).OrderByDescending(Ratings.Overall).Take(Most))
            {
                var holdouts = os?.FaHoldouts?.Or(p.Id, 0) ?? 0;
                var row = FreeAgentRow.Of(league, p, mine, Asks(league, p), page.Bidding ? holdouts * 1.2 : 2);
                (row.Holdouts, row.DecidesIn) = (holdouts, os?.FaClock != null && os.FaClock.TryGet(p.Id, out var due) ? Math.Max(0, due - page.Room.Day) : (double?)null);
                if (os?.Bids != null)
                {
                    row.Offers = os.Bids.Values().Count(b => b.Has(p.Id));
                    row.Mine = os.Bids.TryGet(mine.Id, out var bids) && bids.TryGet(p.Id, out var bid) ? DealInfo.Of(bid) : null;
                }
                page.Players.Add(row);
            }
            if (os == null) return page;
            if (stage is "draft" or "re-sign" or "fantasy-draft")
                foreach (var (id, ask) in os.Expiring.Entries())
                {
                    if (!league.Players.TryGet(id, out var p) || p.TeamId == null || p.Extension != null) continue;
                    var team = league.Teams[p.TeamId];
                    var row = FreeAgentRow.Of(league, p, mine, ask, 0);
                    row.Status = p.Contract?.ExpiresAs ?? "UFA";
                    row.LettingGo = os.Resign.TryGet(id, out var keep) && !keep || team.Controller.Kind == "ai" && os.AiDecided != null && os.AiDecided.Or(id, false);
                    row.Qualified = os.Qualified != null && os.Qualified.Or(id, false);
                    row.Ours = team == mine;
                    page.Coming.Add(row);
                }
            page.Coming = page.Coming.OrderByDescending(r => r.Player.Overall).ToList();
            PlayerRef? Who(string id) => league.Players.TryGet(id, out _) ? HomePage.Named(league, id) : null;
            foreach (var r in (os.FaLog ?? new List<FaResult>()).AsEnumerable().Reverse())
                if (Who(r.PlayerId) is { } who) page.Signed.Add((r.Round, who, new TeamInfo(league.Teams[r.TeamId]), DealInfo.Of(r.Offer)!, r.Bidders));
            foreach (var h in (os.FaHoldoutLog ?? new List<FaHoldout>()).AsEnumerable().Reverse())
                if (Who(h.PlayerId) is { } who) page.Refused.Add((h.Day, who, h.TeamIds.Count, h.TeamIds.Contains(mine.Id), league.Players[h.PlayerId].TeamId != null));
            return page;
        });
    }

    /// <summary>One of the player's own whose deal is running out.</summary>
    public sealed class OwnDealRow
    {
        public PlayerInfo Player = null!;
        public double? StatsSeason;
        /// <summary>What he is if nothing is done: "UFA" or "RFA".</summary>
        public string Status = "";
        public DealTerms Terms = null!;
        /// <summary>Can he be offered a deal today?</summary>
        public bool CanOffer;
        /// <summary>What he has agreed to; what he's thinking over until tomorrow.</summary>
        public DealInfo? Agreed, Pending;
        /// <summary>His last answer, and what he'd take instead: "accept", "counter", "reject", "refuse" or "considering".</summary>
        public string Answer = "", Said = "";
        public DealInfo? Counter;
        public bool LettingGo, Qualified;
        /// <summary>A restricted man's: what he must be offered to be kept, how he'd answer it ("accept", "arbitration" or "holdout"), and what a hearing would award him.</summary>
        public double? MustOffer, Award;
        public string WouldAnswer = "";
        public bool CanArbitrate;
        /// <summary>What he's down for next season already: a deal he has agreed to, or his qualifying offer. An offer takes its place.</summary>
        public double CapHit;
    }

    public sealed class OwnDealsPage
    {
        public RoomInfo Room = null!;
        /// <summary>He can be let go or qualified: it's the draft or the week after it. Offers are then answered the next day.</summary>
        public bool Deciding, NextDay;
        /// <summary>Next season's payroll: what's signed for already, and with those kept.</summary>
        public double Committed, WithKept;
        /// <summary>The cap in the season new deals start: next season's.</summary>
        public CapYear Next => Room.NextCap ?? Room.Cap;
        public List<OwnDealRow> Players = new List<OwnDealRow>();

        internal static OwnDealsPage Of(League league, Team mine) => Memo.Within(() =>
        {
            var page = new OwnDealsPage { Room = RoomInfo.Of(league, mine), NextDay = Signings.AreDeferred(league) };
            var os = league.Phase == "offseason" ? league.Offseason : null;
            var before = os == null || os.Stage is "draft" or "re-sign" or "fantasy-draft";
            page.Deciding = os?.Stage is "draft" or "re-sign";
            var men = mine.Roster.Where(id => league.Players.TryGet(id, out _)).Select(id => league.Players[id]).ToList();
            bool Ends(Player p) => os == null ? p.Contract?.YearsLeft == 1 : before && os.Expiring.Has(p.Id);
            (page.Committed, page.WithKept) = (page.Next.Payroll, page.Next.Payroll);
            foreach (var p in men)
            {
                if (!Ends(p)) continue;
                var status = p.Contract?.ExpiresAs ?? "UFA";
                var row = new OwnDealRow
                {
                    Player = PlayerInfo.Of(league, p, mine), Status = status, Terms = DealTerms.Of(league, p, mine, os != null && os.Expiring.TryGet(p.Id, out var ask) ? ask : Contracts.Asking(league, p)),
                    CanOffer = Signings.CanExtend(league, p) && p.Extension == null, Agreed = DealInfo.Of(p.Extension),
                };
                row.StatsSeason = FreeAgentRow.LastPlayed(league, p, row.Player);
                if (os != null)
                {
                    if (os.PendingOffers != null && os.PendingOffers.TryGet(p.Id, out var pending) && pending.TeamId == mine.Id) row.Pending = DealInfo.Of(pending.Offer);
                    if (os.Responses != null && os.Responses.TryGet(p.Id, out var r) && r.TeamId == mine.Id) (row.Answer, row.Said, row.Counter) = (r.Result, r.Message, DealInfo.Of(r.Counter));
                    row.LettingGo = os.Resign.TryGet(p.Id, out var keep) && !keep;
                    row.Qualified = os.Qualified != null && os.Qualified.Or(p.Id, false);
                }
                if (status == "RFA")
                {
                    var must = Contracts.Qualifying(p, league);
                    (row.MustOffer, row.WouldAnswer, row.CanArbitrate) = (must.Salary, RestrictedFreeAgents.ResponseTo(league, p, must), RestrictedFreeAgents.CanArbitrate(league, p));
                    row.Award = Js.Round(RestrictedFreeAgents.ExpectedAward(league, p) / 250_000) * 250_000;
                }
                page.Committed -= row.CapHit = Contracts.CapHitIn(league, p, page.Next.Season);
                page.Players.Add(row);
            }
            page.Players = page.Players.OrderByDescending(r => r.Player.Overall).ToList();
            return page;
        });
    }

    /// <summary>A restricted free agent whose team has made him his qualifying offer.</summary>
    public sealed class RestrictedRow
    {
        public PlayerInfo Player = null!;
        public double? StatsSeason;
        /// <summary>Who has the right to match.</summary>
        public TeamInfo Team = null!;
        /// <summary>"unsigned", "signed", "awarded", "matched" and so on.</summary>
        public string Status = "";
        public bool Arbitration;
        public double Qualified;
        /// <summary>What he counts against his team's cap until he signs.</summary>
        public double CapHit;
        public DealInfo? Award;
        /// <summary>The arbitrator gave him so much that the team may walk away.</summary>
        public bool CanWalkAway;
        /// <summary>An offer sheet he has signed: whose, for what, the picks they'd owe, and what his team has decided ("match", "decline" or nothing yet). What's in it is only told to his own team.</summary>
        public bool SignedSheet;
        public TeamInfo? SheetFrom;
        public DealInfo? Sheet, Mine;
        public List<string> Owed = new List<string>();
        public string? Decision;
        /// <summary>What he'd want. Null once it's settled.</summary>
        public DealTerms? Terms;
    }

    public sealed class RestrictedPage
    {
        public RoomInfo Room = null!;
        /// <summary>There are any: they're known once the re-signing week is over.</summary>
        public bool Known;
        /// <summary>Offer sheets are being taken.</summary>
        public bool Open;
        public List<RestrictedRow> Ours = new List<RestrictedRow>(), Others = new List<RestrictedRow>();
        /// <summary>What a sheet costs from one salary up to the next: the picks in words, and whether the player's team still has them.</summary>
        public List<(double From, double? To, string Picks, bool Have)> Costs = new List<(double, double?, string, bool)>();
        /// <summary>An award from here up can be walked away from.</summary>
        public double WalkAway;

        public (double From, double? To, string Picks, bool Have) CostOf(double salary) => Costs.Last(c => salary >= c.From);

        private static string Picks(IReadOnlyList<int> rounds) => rounds.Count == 0 ? "Nothing"
            : string.Join(", ", rounds.GroupBy(r => r).Select(g => (g.Count() switch { 1 => "a ", 2 => "two ", 3 => "three ", _ => "four " }) + (g.Key switch { 1 => "1st", 2 => "2nd", _ => "3rd" }) + (g.Count() > 1 ? "s" : "")));

        internal static RestrictedPage Of(League league, Team mine) => Memo.Within(() =>
        {
            var os = league.Phase == "offseason" ? league.Offseason : null;
            var page = new RestrictedPage { Room = RoomInfo.Of(league, mine), Known = os?.Rfa != null, Open = os?.Stage == "free-agency", WalkAway = RestrictedFreeAgents.WalkAwayThreshold(league) };
            foreach (var (from, to, rounds) in RestrictedFreeAgents.CompensationTable(league))
            {
                var words = Picks(rounds);
                page.Costs.Add((from, to, char.ToUpperInvariant(words[0]) + words.Substring(1), RestrictedFreeAgents.CompensationPicks(league, mine.Id, from + 1) != null));
            }
            if (os?.Rfa == null) return page;
            foreach (var (id, c) in os.Rfa.Entries())
            {
                if (!league.Players.TryGet(id, out var p)) continue;
                var ours = c.TeamId == mine.Id;
                if (!ours && c.Status != "unsigned") continue;
                var row = new RestrictedRow
                {
                    Player = PlayerInfo.Of(league, p, mine), Team = new TeamInfo(league.Teams[c.TeamId]), Status = c.Status, Arbitration = c.Arbitration, Qualified = c.QualifyingOffer.Salary, CapHit = Contracts.CapHitIn(league, p),
                    SignedSheet = c.Sheet != null, Mine = os.Sheets != null && os.Sheets.TryGet(mine.Id, out var sheets) && sheets.TryGet(id, out var sheet) ? DealInfo.Of(sheet) : null,
                };
                row.StatsSeason = FreeAgentRow.LastPlayed(league, p, row.Player);
                if (ours)
                {
                    row.Award = DealInfo.Of(c.Award);
                    row.CanWalkAway = os.Stage == "training-camp" && c.Status == "awarded" && (c.Award?.Salary ?? 0) >= page.WalkAway;
                    if (c.Sheet != null)
                        (row.SheetFrom, row.Sheet, row.Owed, row.Decision) = (new TeamInfo(league.Teams[c.Sheet.FromTeam]), DealInfo.Of(c.Sheet.Offer), c.Sheet.Compensation.Select(k => Trades.PickLabel(k, league)).ToList(), c.Sheet.Decision);
                    if (c.Status == "unsigned") row.Terms = DealTerms.Of(league, p, mine, os.Expiring.TryGet(id, out var ask) ? ask : Contracts.Asking(league, p));
                }
                else if (page.Open && c.Sheet == null) row.Terms = DealTerms.Of(league, p, mine, Contracts.Asking(league, p));
                (ours ? page.Ours : page.Others).Add(row);
            }
            page.Ours = page.Ours.OrderByDescending(r => r.Player.Overall).ToList();
            page.Others = page.Others.OrderByDescending(r => r.Player.Overall).ToList();
            return page;
        });
    }

    /// <summary>A man on waivers.</summary>
    public sealed class WaiverRow
    {
        public PlayerInfo Player = null!;
        public double? StatsSeason;
        public TeamInfo From = null!;
        public double Season, Day;
        /// <summary>The player's team has claimed him; or put him there.</summary>
        public bool Claimed, Ours;
        /// <summary>Healthy men on the main roster with him, and whether the claim would go through.</summary>
        public int Healthy;
        public bool FitsCap, FitsContracts;
    }

    public sealed class WaiversPage
    {
        public RoomInfo Room = null!;
        /// <summary>Waivers are only used from training camp to the end of the regular season.</summary>
        public bool Open;
        public List<WaiverRow> Players = new List<WaiverRow>();
        /// <summary>Who's first in line for a man, and where the player's team is in it (from 1).</summary>
        public List<RecordInfo> Order = new List<RecordInfo>();
        public int Place;
        /// <summary>What has happened there this season, the latest first.</summary>
        public List<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)> Lately = new List<(double, double, TeamInfo, string, string)>();
        /// <summary>The player's own men who can go down without it, and why.</summary>
        public List<(PlayerInfo Player, string Why)> Free = new List<(PlayerInfo, string)>();

        internal static WaiversPage Of(League league, Team mine) => Memo.Within(() =>
        {
            var page = new WaiversPage { Room = RoomInfo.Of(league, mine) };
            page.Open = page.Room.Stage == "training-camp" || league.Phase == "regular-season";
            // (The worst first, as Waivers.Process has it; before anybody has played, last season's order.)
            page.Order = RecordInfo.Table(league).OrderBy(r => r.Gp > 0 ? r.Pts / (2 * r.Gp) : 0.5 + r.Rank / 1000.0).ToList();
            page.Place = page.Order.FindIndex(r => r.Team.Id == mine.Id) + 1;
            foreach (var w in league.Waivers ?? new List<WaiverEntry>())
            {
                if (!league.Players.TryGet(w.PlayerId, out var p)) continue;
                var row = new WaiverRow
                {
                    Player = PlayerInfo.Of(league, p, mine), From = new TeamInfo(league.Teams[w.FromTeam]), Season = w.Season, Day = w.Day, Claimed = w.Claims.Contains(mine.Id), Ours = w.FromTeam == mine.Id,
                    Healthy = page.Room.Healthy + 1, FitsCap = (p.Contract?.Salary ?? 0) <= page.Room.Room, FitsContracts = mine.Roster.Count < Farm.ContractMax,
                };
                row.StatsSeason = FreeAgentRow.LastPlayed(league, p, row.Player);
                page.Players.Add(row);
            }
            page.Lately = league.Transactions.Where(t => t.Season == league.Season && (t.Type is "waiver-claim" or "waivers" || t.Note.Contains("cleared waivers")))
                .Reverse().Take(25).Select(t => (t.Season, t.Day, new TeamInfo(league.Teams[t.TeamId]), t.PlayerId, t.Note)).ToList();
            if (page.Open)
                foreach (var p in Farm.NhlRoster(league, mine).OrderByDescending(Ratings.Overall))
                    if (Waivers.Exemption(league, p) is { } why) page.Free.Add((PlayerInfo.Of(league, p, mine), why));
            return page;
        });
    }
}
