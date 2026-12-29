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
        public bool Fits => FitsWhich.Count > 0;
        /// <summary>Which of their needs, by its tag.</summary>
        public List<string> FitsWhich = new List<string>();
        /// <summary>What it's worth around the league.</summary>
        public double Value;
        /// <summary>In an offer: the share of his salary the team sending him goes on paying.</summary>
        public double Kept;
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
            return new AssetRow { Id = p.Id, Player = PlayerInfo.Of(league, p, viewer), Prospect = string.IsNullOrEmpty(p.TeamId), Value = Js.Round(Trades.PlayerValue(league, Market, p)), Label = $"{p.FirstName} {p.LastName}", Kept = a.Retain ?? 0 };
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
                (row.OnBlock, row.FitsWhich) = (on.Contains(row.Id), TradeBlocks.FitsWhich(league, a, needs));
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
        /// <summary>The season the cap room is for: this one's, or next season's during the summer.</summary>
        public double Season;
        /// <summary>Yours next season, while this one is on.</summary>
        public (double Now, double After)? NextRoom;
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
            (double, double) After(Team team, List<TradeAsset> coming, List<TradeAsset> leaving, double season)
            {
                var room = Contracts.CapRoom(league, team, season);
                return (room, room - Trades.CapChange(league, coming, leaving, season));
            }
            check.Season = Contracts.CapSeason(league);
            (check.Room, check.TheirRoom) = (After(mine, get, give, check.Season), After(theirs, give, get, check.Season));
            if (league.Phase != "offseason") check.NextRoom = After(mine, get, give, league.Season + 1);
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
        /// <summary>Room under the cap, and in which season: this one, or next season during the summer. And next season's while this one is on.</summary>
        public double Room, Season;
        public double? NextRoom;
        public int Shared;
        public static double SharedMost => Trades.RetentionContracts;
        public static double KeptMost => Trades.RetentionMax;
        /// <summary>Why no deals can be made now. Null if they can.</summary>
        public string? Closed;
        public double? DaysToDeadline;
        /// <summary>For us to answer; ours that are waiting; and what became of the others, the latest first.</summary>
        public List<DealRow> Offers = new List<DealRow>(), Sent = new List<DealRow>(), Before = new List<DealRow>();
        /// <summary>Accepted, and waiting for the commissioner. (Only he is told of those between others.)</summary>
        public List<DealRow> ToApprove = new List<DealRow>();
        /// <summary>Deals done anywhere, the latest first.</summary>
        public List<DealRow> League = new List<DealRow>();
        public List<PartnerRow> Teams = new List<PartnerRow>();
        /// <summary>What we've told the others: who and what is up, and what we want for it, by its tag.</summary>
        public List<AssetRow> Block = new List<AssetRow>();
        public List<string> Needs = new List<string>();
        public string Note = "";
        public static IReadOnlyList<(string Tag, string Label)> AllNeeds => TradeBlocks.Needs;
        /// <summary>What can be looked for: kinds of player with who they are ("F", "D" or "G"), and traits, a goalie's marked.</summary>
        public List<(string Name, string Of)> Types = new List<(string, string)>();
        public static IReadOnlyList<(string Id, string Label, bool Goalie)> AllTraits { get; } = Traits.All.Select(t => (t.Id, t.Label, t.Goalie)).ToList();

        internal static List<string> Labels(List<string> needs) => needs.Select(n => TradeBlocks.Needs.First(x => x.Tag == n).Label).ToList();
        internal static string Way(Team t) => t.Controller.Kind != "ai" ? "" : t.Controller.Strategy switch { "contend" => "Buying", "rebuild" => "Selling", _ => "Either" };

        internal static TradesPage Of(League league, Team team) => Memo.Within(() =>
        {
            var page = new TradesPage { Team = new TeamInfo(team), Room = Contracts.CapRoom(league, team), Season = Contracts.CapSeason(league), NextRoom = league.Phase == "offseason" ? (double?)null : Contracts.CapRoom(league, team, league.Season + 1), Shared = Trades.RetainedCount(league, team), Closed = Trades.WindowClosed(league), DaysToDeadline = Trades.DaysToDeadline(league) };
            foreach (var t in ((IEnumerable<TradeProposal>?)league.Trades ?? Array.Empty<TradeProposal>()).Reverse())
            {
                var ours = t.FromTeam == team.Id || t.ToTeam == team.Id;
                var waiting = t.Status == "pending" || t.Status == "awaiting-approval";
                if (t.Status == "pending" && t.ToTeam == team.Id) page.Offers.Add(DealRow.Of(league, team, t));
                else if (waiting && t.FromTeam == team.Id) page.Sent.Add(DealRow.Of(league, team, t));
                else if (ours && !waiting && page.Before.Count < 20) page.Before.Add(DealRow.Of(league, team, t));
                if (t.Status == "awaiting-approval") page.ToApprove.Add(DealRow.Of(league, team, t));
                if (t.Status == "completed" && page.League.Count < 30) page.League.Add(DealRow.Of(league, team, t));
            }
            page.Types = league.Players.Values().Select(p => (p.Archetype, Of: p.Pos is "G" or "D" ? p.Pos : "F")).Distinct().OrderBy(x => x.Archetype, StringComparer.Ordinal).ToList();
            var ourNeeds = TradeBlocks.Of(league, team).Needs;
            foreach (var r in RecordInfo.Table(league))
            {
                var t = league.Teams[r.Team.Id];
                var block = TradeBlocks.Of(league, t);
                var row = new PartnerRow { Record = r, Mine = t.Id == team.Id, Goal = t.Owner == null ? "" : Finances.GoalLabel(t.Owner.Goal), Way = t.Id == team.Id ? "You" : Way(t), Needs = Labels(block.Needs), Note = block.Note ?? "" };
                foreach (var a in block.Players.Select(Trades.PlayerAsset).Concat(block.Picks.Select(Trades.PickAsset))) row.Block.Add(Up(a));
                AssetRow Up(TradeAsset a)
                {
                    var up = AssetRow.Of(league, team, a);
                    (up.OnBlock, up.FitsWhich) = (true, TradeBlocks.FitsWhich(league, a, ourNeeds));
                    return up;
                }
                page.Teams.Add(row);
                if (row.Mine) (page.Block, page.Needs, page.Note) = (row.Block, block.Needs, row.Note);
            }
            return page;
        });
    }

    /// <summary>From one number to another, either of which may be left open.</summary>
    public sealed class Span
    {
        public double? Least, Most;
        public bool Any => Least == null && Most == null;
        /// <summary>Somebody without the number isn't in any span but an open one.</summary>
        public bool Has(double? v) => Any || v is double x && (Least == null || x >= Least) && (Most == null || x <= Most);
        internal Span Copy() => new Span { Least = Least, Most = Most };
    }

    /// <summary>What to look for on the other teams. Nothing set is everybody signed. The twin of the website's trade search (tradesearch.ts).</summary>
    public sealed class TargetAsk
    {
        /// <summary>Where he is: on the main roster, the farm, or not signed yet. None of them is everybody signed.</summary>
        public bool Main = true, Farm = true, Unsigned;
        /// <summary>Any of these: "C", "LW", "RW", "D", "G"; and those who can play there too.</summary>
        public List<string> Pos = new List<string>();
        public bool CanPlay;
        /// <summary>Any of these, if there are any: kinds of player, teams, traits, and what their front offices are doing ("contend", "balanced", "rebuild").</summary>
        public List<string> Types = new List<string>(), Teams = new List<string>(), Traits = new List<string>(), Ways = new List<string>();
        /// <summary>"L" or "R"; part of his name.</summary>
        public string Shoots = "", Text = "";
        /// <summary>The ceiling is a place in <see cref="Grades"/>; the salary is in dollars.</summary>
        public Span Age = new Span(), Overall = new Span(), Ceiling = new Span(), Value = new Span(), Salary = new Span(), Years = new Span(), Change = new Span(), Height = new Span(), Weight = new Span(), Coaching = new Span();
        /// <summary>By the rating's place (a goalie's after the skaters' ten), and by the stat's name in <see cref="SkaterStats"/> or <see cref="GoalieStats"/>.</summary>
        public Dictionary<int, Span> Ratings = new Dictionary<int, Span>();
        public Dictionary<string, Span> Stats = new Dictionary<string, Span>();
        /// <summary>"recent": this season's, or the last one's until he has played; "current" or "last".</summary>
        public string Season = "recent";
        /// <summary>"UFA", "RFA", "ELC" or "unsigned"; and "healthy" or "injured".</summary>
        public string Contract = "", Health = "";
        /// <summary>Only those on the block, those we need, those whose salary we've room for.</summary>
        public bool OnBlock, Fits, Affordable;

        public static readonly IReadOnlyList<string> Grades = new[] { "F", "D", "C-", "C", "C+", "B-", "B", "B+", "A-", "A", "A+" };
        public static readonly IReadOnlyList<string> SkaterStats = new[] { "gp", "g", "a", "p", "ppg", "gpg", "pm", "pim", "sog", "shPct", "ppp", "shp", "gwg", "hits", "blk", "toi", "foPct" };
        public static readonly IReadOnlyList<string> GoalieStats = new[] { "gp", "gs", "w", "svPct", "gaa", "so" };

        /// <summary>As it is now, to look with while the player goes on changing it.</summary>
        public TargetAsk Copy()
        {
            var c = (TargetAsk)MemberwiseClone();
            (c.Pos, c.Types, c.Teams, c.Traits, c.Ways) = (Pos.ToList(), Types.ToList(), Teams.ToList(), Traits.ToList(), Ways.ToList());
            (c.Age, c.Overall, c.Ceiling, c.Value, c.Salary) = (Age.Copy(), Overall.Copy(), Ceiling.Copy(), Value.Copy(), Salary.Copy());
            (c.Years, c.Change, c.Height, c.Weight, c.Coaching) = (Years.Copy(), Change.Copy(), Height.Copy(), Weight.Copy(), Coaching.Copy());
            (c.Ratings, c.Stats) = (Ratings.ToDictionary(r => r.Key, r => r.Value.Copy()), Stats.ToDictionary(r => r.Key, r => r.Value.Copy()));
            return c;
        }

        /// <summary>His numbers in the season asked about. (Traded in the middle of one, he has a line for each team: they're added up.)</summary>
        private (SkaterSeasonStats? Skater, GoalieSeasonStats? Goalie) Numbers(League league, Player p)
        {
            var (s, g) = (league.SkaterStats.TryGet(p.Id, out var sk) && sk.Gp > 0 ? sk : null, league.GoalieStats.TryGet(p.Id, out var gl) && gl.Gp > 0 ? gl : null);
            if (Season == "current" || Season == "recent" && (s != null || g != null)) return (s, g);
            (s, g) = (null, null);
            if (league.CareerStats == null || !league.CareerStats.TryGet(p.Id, out var lines)) return (null, null);
            foreach (var line in lines.Where(l => l.Season == league.Season - 1))
            {
                if (line.Skater is { Gp: > 0 } a) s = s == null ? a : new SkaterSeasonStats
                {
                    Gp = s.Gp + a.Gp, G = s.G + a.G, A = s.A + a.A, Pm = s.Pm + a.Pm, Pim = s.Pim + a.Pim, Sog = s.Sog + a.Sog, Ppg = s.Ppg + a.Ppg, Ppa = s.Ppa + a.Ppa, Shg = s.Shg + a.Shg, Gwg = s.Gwg + a.Gwg,
                    Hits = s.Hits + a.Hits, Blk = s.Blk + a.Blk, Fow = s.Fow + a.Fow, Fol = s.Fol + a.Fol, Toi = s.Toi + a.Toi,
                };
                if (line.Goalie is { Gp: > 0 } b) g = g == null ? b : new GoalieSeasonStats { Gp = g.Gp + b.Gp, Gs = g.Gs + b.Gs, W = g.W + b.W, L = g.L + b.L, Otl = g.Otl + b.Otl, Sa = g.Sa + b.Sa, Ga = g.Ga + b.Ga, So = g.So + b.So, Toi = g.Toi + b.Toi };
            }
            return (s, g);
        }

        private static double? Stat(string name, SkaterSeasonStats? s, GoalieSeasonStats? g)
        {
            static double Round(double v, double to) => Js.Round(v * to) / to;
            if (g != null)
                return name switch
                {
                    "gp" => g.Gp, "gs" => g.Gs, "w" => g.W, "so" => g.So, "svPct" => g.Sa > 0 ? Round(1 - g.Ga / g.Sa, 1000) : (double?)null, "gaa" => g.Toi > 0 ? Round(g.Ga * 3600 / g.Toi, 100) : (double?)null, _ => null,
                };
            if (s == null) return null;
            return name switch
            {
                "gp" => s.Gp, "g" => s.G, "a" => s.A, "p" => s.G + s.A, "ppg" => Round((s.G + s.A) / s.Gp, 100), "gpg" => Round(s.G / s.Gp, 100), "pm" => s.Pm, "pim" => s.Pim, "sog" => s.Sog,
                "shPct" => s.Sog > 0 ? Round(s.G / s.Sog * 100, 10) : (double?)null, "ppp" => s.Ppg + s.Ppa, "shp" => s.Shg, "gwg" => s.Gwg, "hits" => s.Hits, "blk" => s.Blk, "toi" => Round(s.Toi / 60 / s.Gp, 10),
                "foPct" => s.Fow + s.Fol >= 20 ? Round(s.Fow / (s.Fow + s.Fol) * 100, 10) : (double?)null, _ => null,
            };
        }

        /// <summary>Everybody on another team who's like that, the most valuable first.</summary>
        internal List<AssetRow> Find(League league, Team mine)
        {
            var needs = TradeBlocks.Of(league, mine).Needs;
            var room = Contracts.CapRoom(league, mine);
            var season = league.Season + (league.Phase == "offseason" ? 1 : 0);
            // (Forwards' stats don't rule goalies out, nor the reverse, unless only the others are looked for.)
            var goaliesOnly = Pos.Count > 0 && Pos.All(x => x == "G");
            var stats = Stats.Where(x => !x.Value.Any && (goaliesOnly ? GoalieStats.Contains(x.Key) : SkaterStats.Contains(x.Key) || Pos.Contains("G"))).ToList();
            var ratings = Ratings.Where(x => !x.Value.Any).ToList();
            var found = new List<AssetRow>();
            foreach (var team in league.Teams.Values().Where(t => t.Id != mine.Id))
            {
                if (Teams.Count > 0 && !Teams.Contains(team.Id) || Ways.Count > 0 && !Ways.Contains(team.Controller.Kind == "ai" ? team.Controller.Strategy ?? "" : "human")) continue;
                var block = new HashSet<string>(TradeBlocks.Of(league, team).Players);
                foreach (var id in team.Roster.Concat(Unsigned ? team.Prospects ?? new List<string>() : new List<string>()))
                {
                    if (!league.Players.TryGet(id, out var p)) continue;
                    var signed = !string.IsNullOrEmpty(p.TeamId);
                    if (signed && (Main || Farm || Unsigned) && !(p.Farm == true ? Farm : Main)) continue;
                    if (Pos.Count > 0 && !Pos.Any(x => p.Pos == x || CanPlay && p.AltPos?.Contains(x) == true)) continue;
                    if (Types.Count > 0 && !Types.Contains(p.Archetype) || Shoots != "" && p.Shoots != Shoots) continue;
                    if (Text != "" && $"{p.FirstName} {p.LastName}".IndexOf(Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var c = p.Contract;
                    if (!Age.Has(HockeyGM.Season.Ratings.Age(p, season)) || !Overall.Has(HockeyGM.Season.Ratings.Overall(p)) || !Salary.Has(c?.Salary) || !Years.Has(c?.YearsLeft)) continue;
                    if (Contract switch { "unsigned" => c != null, "ELC" => c?.Kind != "ELC", "" => false, _ => c?.ExpiresAs != Contract }) continue;
                    if (Health == "healthy" && p.Injury != null || Health == "injured" && p.Injury == null || Affordable && Contracts.CapHitIn(league, p) > room || OnBlock && !block.Contains(id)) continue;
                    var fits = TradeBlocks.FitsWhich(league, Trades.PlayerAsset(id), needs);
                    if (Fits && fits.Count == 0) continue;
                    // (A rating he hasn't got rules him out: a goalie's reflexes, a goalie's shot.)
                    if (ratings.Any(x => !x.Value.Has(x.Key < 10 ? p.Skater?[(SkaterRating)x.Key] : p.Goalie?[(GoalieRating)(x.Key - 10)]))) continue;
                    if (!Coaching.Any && !Coaching.Has(Skills.Coachability(p, league.Season))) continue;
                    if (Traits.Count > 0 && (p.TraitsSeason == null ? HockeyGM.Season.Traits.Compute(p) : p.Traits)?.Entries().Any(t => Traits.Contains(t.Key)) != true) continue;
                    var (s, g) = Numbers(league, p);
                    if (stats.Any(x => !x.Value.Has(Stat(x.Key, s, g)))) continue;
                    var row = AssetRow.Of(league, mine, Trades.PlayerAsset(id));
                    var him = row.Player!;
                    if (!Height.Has(him.Height) || !Weight.Has(him.Weight) || !Change.Has(him.Change) || !Ceiling.Has(((IList<string>)Grades).IndexOf(him.Grade)) || !Value.Has(row.Value)) continue;
                    (row.FitsWhich, row.OnBlock, him.Skater, him.GoalieStats) = (fits, block.Contains(id), s == null ? null : new SkaterLine(s), g == null ? null : new GoalieLine(g));
                    him.Team ??= new TeamInfo(team);
                    found.Add(row);
                }
            }
            return found.OrderByDescending(r => r.Value).ToList();
        }
    }
}
