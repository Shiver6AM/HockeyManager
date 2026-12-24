using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A player, a prospect or a pick a team could put in a deal.</summary>
    public sealed class AssetRow
    {
        /// <summary>The player's id, or the pick's key.</summary>
        public string Id = "";
        /// <summary>Null for a pick.</summary>
        public PlayerInfo? Player;
        public bool Prospect, OnBlock;
        /// <summary>It would fill something the other team needs.</summary>
        public bool Fits;
        /// <summary>What it's worth around the league.</summary>
        public double Value;
        /// <summary>A pick: "2027 1st round", and whose it was, "their own" or a city.</summary>
        public string Label = "", From = "";
        public double Season, Round;

        /// <summary>A front office like any other, for what something is worth to the whole league.</summary>
        internal static readonly Team Market = new Team { Id = "league", Controller = new TeamController { Kind = "human" } };

        internal static AssetRow Of(League league, Team? viewer, TradeAsset a)
        {
            if (a.Kind == "pick")
            {
                var (season, round, from) = Trades.ParsePick(a.Key!);
                var label = Trades.PickLabel(a.Key!, league);
                return new AssetRow
                {
                    Id = a.Key!, Label = label.Substring(0, label.LastIndexOf(" (", StringComparison.Ordinal)), Season = season, Round = round, Value = Js.Round(Trades.PickValue(league, Market, a.Key!)),
                    From = league.Teams.TryGet(from, out var t) ? t.City : from,
                };
            }
            if (!league.Players.TryGet(a.Id!, out var p)) return new AssetRow { Id = a.Id!, Label = "A retired player" };
            return new AssetRow { Id = p.Id, Player = PlayerInfo.Of(league, p, viewer), Prospect = string.IsNullOrEmpty(p.TeamId), Value = Js.Round(Trades.PlayerValue(league, Market, p)), Label = $"{p.FirstName} {p.LastName}" };
        }
    }

    /// <summary>One team's half of the table a deal is made at.</summary>
    public sealed class DealSide
    {
        public RecordInfo Record = null!;
        public double Room;
        public int Shared;
        /// <summary>"Contending", "building", or nothing for a team a person runs.</summary>
        public string Way = "";
        public List<string> Needs = new List<string>();
        /// <summary>Players, then prospects, then picks.</summary>
        public List<AssetRow> Assets = new List<AssetRow>();

        internal static DealSide Of(League league, Team team, Team? viewer, Team? other)
        {
            var block = TradeBlocks.Of(league, team);
            var on = new HashSet<string>(block.Players.Concat(block.Picks));
            var needs = other == null ? new List<string>() : TradeBlocks.Of(league, other).Needs;
            var side = new DealSide { Record = RecordInfo.Table(league).First(r => r.Team.Id == team.Id), Room = Contracts.CapRoom(league, team), Shared = Trades.RetainedCount(league, team), Way = TradesPage.Way(team), Needs = TradesPage.Labels(block.Needs) };
            foreach (var a in team.Roster.Concat((team.Prospects ?? new List<string>()).Where(id => league.Players.TryGet(id, out _))).Select(Trades.PlayerAsset).Concat(Trades.PicksOf(league, team.Id).Select(Trades.PickAsset)))
            {
                var row = AssetRow.Of(league, viewer, a);
                (row.OnBlock, row.Fits) = (on.Contains(row.Id), TradeBlocks.Fits(league, a, needs));
                side.Assets.Add(row);
            }
            return side;
        }
    }

    public sealed class DealTable
    {
        public DealSide Mine = null!, Theirs = null!;
    }

    /// <summary>Something put in a deal, and how much of his salary the team sending him keeps paying.</summary>
    public readonly struct DealPart
    {
        public readonly string Id;
        public readonly double Kept;
        public DealPart(string id, double kept = 0) => (Id, Kept) = (id, kept);
        internal TradeAsset Asset => Id.Contains(':') ? Trades.PickAsset(Id) : new TradeAsset { Kind = "player", Id = Id, Retain = Kept > 0 ? Kept : (double?)null };
    }

    /// <summary>How a deal looks before it's sent.</summary>
    public sealed class DealCheck
    {
        /// <summary>Why it can't be done. Null if it can.</summary>
        public string? Problem;
        /// <summary>What they'd say. Null if it can't be done, or it's up to a person.</summary>
        public bool? Yes;
        public string Reason = "";
        /// <summary>How close they are: 1 is a deal.</summary>
        public double Near;
        /// <summary>Now, and after it.</summary>
        public (double Now, double After) Room, TheirRoom, Forwards, Defense, Healthy;

        internal static DealCheck Of(League league, Team mine, Team theirs, List<TradeAsset> give, List<TradeAsset> get)
        {
            var check = new DealCheck { Problem = Trades.Validate(league, mine.Id, theirs.Id, give, get) };
            if (check.Problem == null && theirs.Controller.Kind == "ai")
            {
                var v = Trades.Evaluate(league, theirs.Id, give, get);
                (check.Yes, check.Reason, check.Near) = (v.Accept, v.Reason, v.Accept ? 1 : Math.Max(0, Math.Min(0.95, Js.Round(v.Ratio * 20) / 20)));
            }
            // What each is paid, less what's kept by the team sending him.
            double Pay(List<TradeAsset> xs) => xs.Sum(a => a.Kind == "player" && league.Players.TryGet(a.Id!, out var p) ? (p.Contract?.Salary ?? 0) - (a.Retain is double r ? Trades.RetainedAmount(p, r) : 0) : 0);
            var more = Pay(get) - Pay(give);
            check.Room = (Contracts.CapRoom(league, mine), Contracts.CapRoom(league, mine) - more);
            check.TheirRoom = (Contracts.CapRoom(league, theirs), Contracts.CapRoom(league, theirs) + more);
            var now = mine.Roster.Where(id => league.Players.TryGet(id, out _)).Select(id => league.Players[id]).ToList();
            var leaving = new HashSet<string>(give.Where(a => a.Kind == "player").Select(a => a.Id!));
            var after = now.Where(p => !leaving.Contains(p.Id)).Concat(get.Where(a => a.Kind == "player").Select(a => league.Players[a.Id!]).Where(p => !string.IsNullOrEmpty(p.TeamId))).ToList();
            static double Best(List<Player> from, bool defense, int most)
            {
                var all = from.Where(p => p.Pos != "G" && p.Pos == "D" == defense).Select(p => Ratings.Overall(p)).OrderByDescending(x => x).Take(most).ToList();
                return all.Count == 0 ? 0 : all.Average();
            }
            check.Forwards = (Best(now, false, 12), Best(after, false, 12));
            check.Defense = (Best(now, true, 6), Best(after, true, 6));
            check.Healthy = (now.Count(p => p.Injury == null), after.Count(p => p.Injury == null));
            return check;
        }
    }

    /// <summary>A deal somebody has offered, or that's done.</summary>
    public sealed class DealRow
    {
        public string Id = "", Status = "", Note = "", Pitch = "";
        public TeamInfo From = null!, To = null!;
        public double Season, Day;
        public string Date = "";
        /// <summary>1: today is the last day. Null: it stands until it's answered.</summary>
        public double? DaysLeft;
        /// <summary>What the one who offered it gives, and gets.</summary>
        public List<AssetRow> Give = new List<AssetRow>(), Get = new List<AssetRow>();

        internal static DealRow Of(League league, Team? viewer, TradeProposal t) => new DealRow
        {
            Id = t.Id, Status = t.Status, Note = t.Note ?? "", Pitch = t.Ai?.Pitch ?? "", From = new TeamInfo(league.Teams[t.FromTeam]), To = new TeamInfo(league.Teams[t.ToTeam]), Season = t.Season, Day = t.Day,
            DaysLeft = AiOffers.DaysLeft(league, t), Give = t.Give.Select(a => AssetRow.Of(league, viewer, a)).ToList(), Get = t.Get.Select(a => AssetRow.Of(league, viewer, a)).ToList(),
        };
    }

    /// <summary>A team as somebody to deal with.</summary>
    public sealed class PartnerRow
    {
        public RecordInfo Record = null!;
        public bool Mine;
        /// <summary>"The Cup"; "Buying", "Selling" or "Either", or "You".</summary>
        public string Goal = "", Way = "", Note = "";
        public List<string> Needs = new List<string>();
        public List<AssetRow> Block = new List<AssetRow>();
    }

    /// <summary>Offers, deals done and who wants what. The twin of the website's trade center.</summary>
    public sealed class TradesPage
    {
        public TeamInfo Team = null!;
        public double Room;
        public int Shared;
        public static double SharedMost => Trades.RetentionContracts;
        public static double KeptMost => Trades.RetentionMax;
        /// <summary>Why no deals can be made now. Null if they can.</summary>
        public string? Closed;
        public double? DaysToDeadline;
        /// <summary>For us to answer; ours that are waiting; and what became of the others, the latest first.</summary>
        public List<DealRow> Offers = new List<DealRow>(), Sent = new List<DealRow>(), Before = new List<DealRow>();
        /// <summary>Deals done anywhere, the latest first.</summary>
        public List<DealRow> League = new List<DealRow>();
        public List<PartnerRow> Teams = new List<PartnerRow>();
        /// <summary>What we've told the others: who and what is up, and what we want for it, by its tag.</summary>
        public List<AssetRow> Block = new List<AssetRow>();
        public List<string> Needs = new List<string>();
        public string Note = "";
        public static IReadOnlyList<(string Tag, string Label)> AllNeeds => TradeBlocks.Needs;

        internal static List<string> Labels(List<string> needs) => needs.Select(n => TradeBlocks.Needs.First(x => x.Tag == n).Label).ToList();
        internal static string Way(Team t) => t.Controller.Kind != "ai" ? "" : t.Controller.Strategy switch { "contend" => "Buying", "rebuild" => "Selling", _ => "Either" };

        internal static TradesPage Of(League league, Team team) => Memo.Within(() =>
        {
            var page = new TradesPage { Team = new TeamInfo(team), Room = Contracts.CapRoom(league, team), Shared = Trades.RetainedCount(league, team), Closed = Trades.WindowClosed(league), DaysToDeadline = Trades.DaysToDeadline(league) };
            foreach (var t in ((IEnumerable<TradeProposal>?)league.Trades ?? Array.Empty<TradeProposal>()).Reverse())
            {
                var ours = t.FromTeam == team.Id || t.ToTeam == team.Id;
                var waiting = t.Status == "pending" || t.Status == "awaiting-approval";
                if (t.Status == "pending" && t.ToTeam == team.Id) page.Offers.Add(DealRow.Of(league, team, t));
                else if (waiting && t.FromTeam == team.Id) page.Sent.Add(DealRow.Of(league, team, t));
                else if (ours && !waiting && page.Before.Count < 20) page.Before.Add(DealRow.Of(league, team, t));
                if (t.Status == "completed" && page.League.Count < 30) page.League.Add(DealRow.Of(league, team, t));
            }
            foreach (var r in RecordInfo.Table(league))
            {
                var t = league.Teams[r.Team.Id];
                var block = TradeBlocks.Of(league, t);
                var row = new PartnerRow { Record = r, Mine = t.Id == team.Id, Goal = t.Owner == null ? "" : Finances.GoalLabel(t.Owner.Goal), Way = t.Id == team.Id ? "You" : Way(t), Needs = Labels(block.Needs), Note = block.Note ?? "" };
                foreach (var a in block.Players.Select(Trades.PlayerAsset).Concat(block.Picks.Select(Trades.PickAsset))) row.Block.Add(AssetRow.Of(league, team, a));
                page.Teams.Add(row);
                if (row.Mine) (page.Block, page.Needs, page.Note) = (row.Block, block.Needs, row.Note);
            }
            return page;
        });
    }

    /// <summary>What to look for on the other teams. Nothing set is everybody.</summary>
    public sealed class TargetAsk
    {
        /// <summary>"C", "W", "D" or "G"; "" for any.</summary>
        public string Pos = "", Text = "";
        public double OldestAge = 99, LeastOverall, MostSalary = 1e9;
        /// <summary>Only those on the block, those we need, those on the farm and unsigned prospects too.</summary>
        public bool OnBlock, Fits, Affordable, Young = true;
        public int Most = 150;
    }
}
