using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What an AI team thinks of a trade.</summary>
    public readonly struct TradeVerdict
    {
        public readonly bool Accept;
        /// <summary>Value received over value given, as it sees it.</summary>
        public readonly double Ratio;
        public readonly string Reason;

        internal TradeVerdict(bool accept, double ratio, string reason) => (Accept, Ratio, Reason) = (accept, ratio, reason);
    }

    /// <summary>
    /// Trades of players, prospects and picks up to four years out. An AI team values each asset from its own point of view:
    /// a player by rating (stars far more than depth), upside, age and contract; a pick by where it's likely to land. What it
    /// receives counts for less and less, so depth players never add up to a star. The twin of sim-core's trades.ts.
    /// </summary>
    public static class Trades
    {
        /// <summary>An AI team wants to come out ahead by this much.</summary>
        internal const double AiMargin = 1.05, AiFlatMargin = 10;

        /// <summary>How much more than it gives an AI team wants back: from a manager, times the league's slider.</summary>
        internal static double Margin(League league, string? otherId) =>
            AiMargin * (!string.IsNullOrEmpty(otherId) && league.Teams.TryGet(otherId, out var other) && other.Controller.Kind == "human" ? Sliders.Get(league, "tradePrice") : 1);

        /// <summary>Whose asset it is now.</summary>
        private static string? Holder(League league, TradeAsset a)
        {
            if (a.Kind == "pick") return PickOwner(league, a.Key!);
            return !league.Players.TryGet(a.Id!, out var p) ? null : !string.IsNullOrEmpty(p.TeamId) ? p.TeamId : p.ProspectOf;
        }

        private static readonly double[] Consolidation = { 1, 0.7, 0.5, 0.35, 0.25, 0.2 };
        private const double FutureDiscount = 0.85;
        private const int PickSeasonsAhead = 4;
        /// <summary>The most of a salary a team can retain, and how many such contracts it can carry.</summary>
        public const double RetentionMax = 0.5, RetentionContracts = 3;

        private static readonly (char Group, int Min, string Name)[] Groups = { ('F', 12, "forward"), ('D', 6, "defense"), ('G', 2, "goalie") };

        public static TradeAsset PlayerAsset(string id) => new TradeAsset { Kind = "player", Id = id };
        public static TradeAsset PickAsset(string key) => new TradeAsset { Kind = "pick", Key = key };

        private static string IdOf(TradeAsset a) => a.Kind == "pick" ? a.Key! : a.Id!;
        private static bool Retains(TradeAsset a) => a.Retain is double r && r != 0;
        private static double Millions(double x) => x / 1e6;

        // ---- Picks ----

        public static string PickKey(double season, double round, string originalTeam) => $"{Js.Text(season)}:{Js.Text(round)}:{originalTeam}";

        public static (double Season, double Round, string Team) ParsePick(string key)
        {
            var parts = key.Split(':');
            return (int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), parts[2]);
        }

        /// <summary>The draft in progress (picks can be traded while it runs).</summary>
        private static DraftState? ActiveDraft(League league) => league.Phase == "offseason" && league.Offseason?.Stage == "draft" ? league.Offseason.Draft : null;

        /// <summary>During the draft, a pick in it.</summary>
        public static DraftPick? DraftSlot(League league, string key)
        {
            var d = ActiveDraft(league);
            if (d == null) return null;
            var (season, round, team) = ParsePick(key);
            return season != d.Season ? null : d.Picks.Find(p => p.Round == round && p.OriginalTeamId == team);
        }

        public static string PickOwner(League league, string key)
        {
            var slot = DraftSlot(league, key);
            if (slot != null) return slot.TeamId;
            return league.PickOwners != null && league.PickOwners.TryGet(key, out var owner) ? owner : ParsePick(key).Team;
        }

        /// <summary>Draft years whose picks can still be traded (during the draft, this year's unused ones too).</summary>
        public static List<double> PickSeasons(League league)
        {
            var drafted = league.Phase == "offseason" && league.Offseason != null && league.Offseason.Draft.Season == league.Season;
            var first = drafted ? league.Season + 1 : league.Season;
            var years = Enumerable.Range(0, PickSeasonsAhead + 1).Select(i => first + i).ToList();
            var d = ActiveDraft(league);
            if (d != null) years.Insert(0, d.Season);
            return years;
        }

        public static List<string> PicksOf(League league, string teamId)
        {
            var picks = new List<string>();
            var teams = league.Teams.Keys();
            foreach (var season in PickSeasons(league))
                for (var round = 1; round <= Drafts.Rounds; round++)
                    foreach (var original in teams)
                    {
                        var key = PickKey(season, round, original);
                        if (PickOwner(league, key) == teamId && string.IsNullOrEmpty(DraftSlot(league, key)?.PlayerId)) picks.Add(key);
                    }
            return picks;
        }

        public static string PickLabel(string key, League? league = null)
        {
            var (season, round, team) = ParsePick(key);
            var nth = new[] { "", "1st", "2nd", "3rd", "4th", "5th", "6th", "7th" }[(int)round];
            var slot = league != null ? DraftSlot(league, key) : null;
            return slot != null ? $"{Js.Text(season)} {nth} round, #{Js.Text(slot.Overall)} overall ({team})" : $"{Js.Text(season)} {nth} round ({team})";
        }

        /// <summary>Where a team's pick is likely to land (1 is first overall), from its points percentage now.</summary>
        public static double ProjectedSlot(League league, string teamId)
        {
            var slots = Memo.Get("projected-slots", () =>
            {
                var ids = league.Teams.Keys();
                var records = ids.ToDictionary(id => id, _ => new double[3]); // wins, games, overtime losses
                void Count(string team, bool won, bool overtime)
                {
                    if (!records.TryGetValue(team, out var r)) return;
                    r[1]++;
                    if (won) r[0]++;
                    else if (overtime) r[2]++;
                }
                foreach (var g in league.Schedule)
                {
                    if (g.Result == null) continue;
                    var homeWon = g.Result.HomeScore > g.Result.AwayScore;
                    Count(g.Home, homeWon, g.Result.Overtime);
                    Count(g.Away, !homeWon, g.Result.Overtime);
                }
                var rows = Js.Sort(ids.Select(id => (Id: id, Pct: records[id][1] != 0 ? (2 * records[id][0] + records[id][2]) / (2 * records[id][1]) : 0.5)).ToList(), (x, y) => x.Pct - y.Pct);
                var slot = new Dictionary<string, double>();
                for (var i = 0; i < rows.Count; i++) slot[rows[i].Id] = i + 1;
                return slot;
            });
            return slots.TryGetValue(teamId, out var found) ? found : 0;
        }

        public static double PickValue(League league, Team forTeam, string key)
        {
            var (season, round, team) = ParsePick(key);
            var yearsOut = Math.Max(0, season - league.Season);
            // During the draft the slot is known; next year's is uncertain, so it's drawn toward the middle.
            var live = DraftSlot(league, key);
            var slot = live != null ? live.Overall - (round - 1) * league.Teams.Count : ProjectedSlot(league, team);
            var expected = yearsOut == 0 || live != null ? slot : 16.5 + (slot - 16.5) * 0.4;
            var v = round == 1 ? 110 + 340 * JsMath.Pow((33 - expected) / 32, 2.2) : round == 2 ? 55 : round == 3 ? 28 : 10;
            v *= JsMath.Pow(FutureDiscount, yearsOut);
            var strategy = TradeBlocks.Strategy(forTeam);
            if (strategy == "rebuild") v *= 1.3;
            if (strategy == "contend") v *= 0.8;
            return v;
        }

        // ---- Players ----

        public static double PlayerValue(League league, Team forTeam, Player p)
        {
            var strategy = TradeBlocks.Strategy(forTeam);
            var a = Ratings.Age(p, league.Season + (league.Phase == "offseason" ? 1 : 0));
            var overall = Ratings.Overall(p);
            var effective = overall;
            if (a <= 24)
            {
                var upside = Math.Max(0, Drafts.ScoutedPotential(league, forTeam.Id, p) - overall);
                effective += upside * (a <= 21 ? 0.6 : 0.4) * (strategy == "contend" ? 0.5 : strategy == "rebuild" ? 1.2 : 1);
            }
            var v = JsMath.Pow(Math.Max(0, effective - 55), 1.8);
            if (a >= 34) v *= strategy == "contend" ? 0.8 : 0.55;
            else if (a >= 31) v *= strategy == "contend" ? 0.95 : strategy == "rebuild" ? 0.65 : 0.85;
            // Cheap good players are gold; overpaid ones cost value.
            if (p.Contract != null)
            {
                var surplus = Millions(Contracts.MarketValue(p, league.Season, league.Settings.SalaryCap) - p.Contract.Salary);
                v += surplus * Math.Min(p.Contract.YearsLeft, 4) * 8;
                // About to be a free agent: a rental.
                if (p.Contract.YearsLeft <= 1 && p.Contract.ExpiresAs == "UFA" && p.Extension == null) v *= strategy == "contend" ? 0.85 : 0.5;
            }
            if (p.Injury != null && p.Injury.DaysLeft > 60) v *= 0.7;
            if (p.Pos == "G")
            {
                double starter = 0;
                foreach (var id in forTeam.Roster)
                {
                    var x = league.Players[id];
                    if (x.Pos == "G" && x.Id != p.Id) starter = Math.Max(starter, Ratings.Overall(x));
                }
                if (starter >= overall) v *= 0.6;
            }
            return Math.Max(-200, v);
        }

        public static double AssetValue(League league, Team forTeam, TradeAsset a)
        {
            if (a.Kind == "pick") return PickValue(league, forTeam, a.Key!);
            var p = league.Players[a.Id!];
            if (!Retains(a) || p.Contract == null) return PlayerValue(league, forTeam, p);
            // The team getting him values the cheaper contract; the one keeping part of his salary pays for that.
            var kept = RetainedAmount(p, a.Retain!.Value);
            if ((p.TeamId ?? p.ProspectOf) == forTeam.Id) return PlayerValue(league, forTeam, p) + Millions(kept) * RetainedSeasons(league, p) * 6;
            var cheaper = p.Copy();
            cheaper.Contract = p.Contract.Copy();
            cheaper.Contract.Salary = p.Contract.Salary - kept;
            return PlayerValue(league, forTeam, cheaper);
        }

        // ---- Retained salary ----

        public static double RetainedAmount(Player p, double share) => Js.Round((p.Contract?.Salary ?? 0) * Math.Min(RetentionMax, Math.Max(0, share)) / 1000) * 1000;

        /// <summary>Seasons of his contract still to count against the cap, this one included.</summary>
        public static double RetainedSeasons(League league, Player p) => p.Contract == null ? 0 : Math.Max(0, league.Season + p.Contract.YearsLeft - 1 - Contracts.CapSeason(league) + 1);

        /// <summary>Retained contracts a team is carrying now.</summary>
        public static int RetainedCount(League league, Team team)
        {
            var now = Contracts.CapSeason(league);
            return team.DeadCap?.Count(d => d.Retained == true && d.UntilSeason >= now) ?? 0;
        }

        /// <summary>What a package received is worth, with diminishing returns for quantity.</summary>
        internal static double Package(double[] values)
        {
            Array.Sort(values);
            double sum = 0;
            for (var i = 0; i < values.Length; i++)
            {
                var v = values[values.Length - 1 - i];
                sum += v > 0 ? v * (i < Consolidation.Length ? Consolidation[i] : 0.15) : v;
            }
            return sum;
        }

        // ---- The rules ----

        public static double Deadline(League league) => league.Settings.TradeDeadlineDay ?? Js.Round(GameDay.LastDay(league) * 0.78);

        /// <summary>Days until the deadline (0 is the day itself, negative after it). Null outside the regular season.</summary>
        public static double? DaysToDeadline(League league) => league.Phase == "regular-season" ? Deadline(league) - league.Day : (double?)null;

        /// <summary>Why trades aren't allowed now, or null if they are.</summary>
        public static string? WindowClosed(League league)
        {
            if (league.Phase == "playoffs") return "Trades are frozen during the playoffs.";
            if (league.Phase == "regular-season" && league.Day > Deadline(league)) return "The trade deadline has passed.";
            return null;
        }

        private static bool Owns(League league, string teamId, TradeAsset a)
        {
            if (a.Kind == "pick")
            {
                if (!string.IsNullOrEmpty(DraftSlot(league, a.Key!)?.PlayerId)) return false; // already used
                return PickSeasons(league).Contains(ParsePick(a.Key!).Season) && PickOwner(league, a.Key!) == teamId;
            }
            return league.Players.TryGet(a.Id!, out var p) && (p.TeamId == teamId || p.ProspectOf == teamId);
        }

        /// <summary>What a trade does to the cap payroll of the team getting these and sending those. On the farm only what's above the exemption counts, and what a team retains stays with it.</summary>
        public static double CapChange(League league, List<TradeAsset> coming, List<TradeAsset> leaving, double? forSeason = null)
        {
            var season = forSeason ?? Contracts.CapSeason(league);
            double Hit(TradeAsset a, bool arriving)
            {
                if (a.Kind != "player" || !league.Players.TryGet(a.Id!, out var p)) return 0;
                var salary = Contracts.SalaryIn(league, p, season);
                var kept = Retains(a) && salary > 0 && !string.IsNullOrEmpty(p.TeamId) && season < Contracts.CapSeason(league) + RetainedSeasons(league, p) ? RetainedAmount(p, a.Retain!.Value) : 0;
                var off = p.Farm == true ? Farm.BuryExempt : 0;
                return arriving ? Math.Max(0, salary - kept - off) : Math.Max(0, salary - off) - kept;
            }
            double change = 0;
            foreach (var a in coming) change += Hit(a, true);
            foreach (var a in leaving) change -= Hit(a, false);
            return change;
        }

        private static bool OnRoster(League league, TradeAsset a) => a.Kind == "player" && league.Players.TryGet(a.Id!, out var p) && !string.IsNullOrEmpty(p.TeamId);

        /// <summary>Why the trade can't happen, or null if it's legal.</summary>
        public static string? Validate(League league, string fromId, string toId, List<TradeAsset> give, List<TradeAsset> get)
        {
            var closed = WindowClosed(league);
            if (closed != null) return closed;
            if (fromId == toId) return "A team cannot trade with itself.";
            if (give.Count == 0 && get.Count == 0) return "The trade is empty.";
            if (give.Concat(get).Select(IdOf).Distinct().Count() != give.Count + get.Count) return "An asset is listed twice.";
            foreach (var a in give)
                if (!Owns(league, fromId, a)) return $"{fromId} doesn't own {Describe(league, a)}.";
            foreach (var a in get)
                if (!Owns(league, toId, a)) return $"{toId} doesn't own {Describe(league, a)}.";
            var sides = new[] { (fromId, give, get), (toId, get, give) };
            foreach (var (teamId, leaving, _) in sides)
            {
                var kept = leaving.Where(a => a.Kind == "player" && Retains(a)).ToList();
                foreach (var a in kept)
                {
                    var p = league.Players[a.Id!];
                    if (a.Retain > RetentionMax) return $"A team can retain at most {Js.Text(RetentionMax * 100)}% of a salary.";
                    if (p.Contract == null || string.IsNullOrEmpty(p.TeamId)) return $"{p.FirstName} {p.LastName} has no NHL contract to retain part of.";
                    if (RetainedSeasons(league, p) < 1) return $"{p.FirstName} {p.LastName}'s contract is expiring: there's nothing to retain.";
                }
                if (kept.Count > 0 && RetainedCount(league, league.Teams[teamId]) + kept.Count > RetentionContracts)
                    return $"{league.Teams[teamId].City} can carry at most {Js.Text(RetentionContracts)} retained contracts.";
            }
            foreach (var (teamId, leaving, coming) in sides)
            {
                var team = league.Teams[teamId];
                var delta = CapChange(league, coming, leaving);
                if (delta > 0)
                {
                    var room = Contracts.CapRoom(league, team);
                    if (room - delta < 0) return $"{team.City} would be over the salary cap by ${Js.Fixed((delta - room) / 1e6, 2)}M.";
                }
                var after = team.Roster.Count - leaving.Count(a => OnRoster(league, a)) + coming.Count(a => OnRoster(league, a));
                // Only a trade that adds contracts past the limit is blocked.
                if (after > Farm.ContractMax && after > team.Roster.Count) return $"{team.City} would be over the {Farm.ContractMax}-contract limit ({after}).";
            }
            return null;
        }

        public static string Describe(League league, TradeAsset a)
        {
            if (a.Kind == "pick") return PickLabel(a.Key!, league);
            if (!league.Players.TryGet(a.Id!, out var p)) return a.Id!;
            return $"{p.FirstName} {p.LastName} ({p.Pos}, {Js.Text(Ratings.Overall(p))}{(Retains(a) ? $", {Js.Text(Js.Round(a.Retain!.Value * 100))}% retained" : "")})";
        }

        // ---- Making a trade ----

        private static void Move(League league, TradeAsset a, Team from, Team to)
        {
            if (a.Kind == "pick")
            {
                var slot = DraftSlot(league, a.Key!);
                if (slot != null) slot.TeamId = to.Id;
                else (league.PickOwners ??= new JsMap<string>())[a.Key!] = to.Id;
                return;
            }
            var p = league.Players[a.Id!];
            if (Retains(a) && p.Contract != null && p.TeamId == from.Id)
            {
                // The old team keeps part of his salary on its cap for the rest of the contract.
                var kept = RetainedAmount(p, a.Retain!.Value);
                var seasons = RetainedSeasons(league, p);
                if (kept > 0 && seasons > 0)
                {
                    var now = Contracts.CapSeason(league);
                    (from.DeadCap ??= new List<DeadCapHit>()).Add(new DeadCapHit { PlayerName = $"{p.FirstName} {p.LastName} (retained)", Amount = kept, FromSeason = now, UntilSeason = now + seasons - 1, Retained = true });
                    p.Contract.Salary -= kept;
                }
            }
            if (p.TeamId == from.Id)
            {
                from.Roster = from.Roster.Where(id => id != p.Id).ToList();
                to.Roster.Add(p.Id);
                p.TeamId = to.Id;
            }
            else
            {
                from.Prospects = (from.Prospects ?? new List<string>()).Where(id => id != p.Id).ToList();
                (to.Prospects ??= new List<string>()).Add(p.Id);
                p.ProspectOf = to.Id;
            }
            league.Negotiations?.Remove(p.Id);
        }

        private static void RefreshLines(League league, Team team, List<TradeAsset> gone)
        {
            var removed = new HashSet<string>(gone.Where(a => a.Kind == "player").Select(a => a.Id!));
            var affected = team.Lines.Skaters().Concat(team.Lines.Goalies).Any(removed.Contains);
            if (team.Controller.Kind != "ai" && team.AutoLines != true && !affected) return;
            if (team.Controller.Kind == "human" && affected) team.AutoLines = true;
            try
            {
                team.Lines = Rosters.CoachLines(league, team);
            }
            catch (NotEnoughPlayers)
            {
                // Short-handed: call-ups on the day of the game will fix it.
            }
        }

        internal static void Execute(League league, string fromId, string toId, List<TradeAsset> give, List<TradeAsset> get)
        {
            Team from = league.Teams[fromId], to = league.Teams[toId];
            foreach (var a in give) Move(league, a, from, to);
            foreach (var a in get) Move(league, a, to, from);
            RefreshLines(league, from, give);
            RefreshLines(league, to, get);
            string List(List<TradeAsset> xs) => xs.Count > 0 ? string.Join(", ", xs.Select(a => Describe(league, a))) : "nothing";
            var note = $"{from.City} trade {List(give)} to {to.City} for {List(get)}";
            var players = give.Concat(get).Where(a => a.Kind == "player").Select(a => a.Id!).ToList();
            foreach (var t in new[] { fromId, toId })
                league.Transactions.Add(new Transaction
                {
                    Day = league.Day, Season = league.Season, Type = "trade", TeamId = t, PlayerId = players.Count > 0 ? players[0] : "", Note = note,
                    PlayerIds = players.ToList(), TeamIds = new List<string> { fromId, toId },
                });
        }

        // ---- What AI teams think ----

        /// <summary>What an AI team is looking for and shopping.</summary>
        internal readonly struct Context
        {
            public readonly List<string> Needs;
            public readonly HashSet<string> OnBlock;

            public Context(League league, string aiId)
            {
                var b = TradeBlocks.Of(league, league.Teams[aiId]);
                Needs = b.Needs;
                OnBlock = new HashSet<string>(b.Players.Concat(b.Picks));
            }
        }

        /// <summary>What an asset is worth to it coming in (a bit more if it fits a need).</summary>
        private static double Coming(League league, Team team, TradeAsset a, in Context ctx) => AssetValue(league, team, a) * (TradeBlocks.Fits(league, a, ctx.Needs) ? TradeBlocks.NeedBonus : 1);

        /// <summary>What it's giving up (a bit less for what's on the block).</summary>
        private static double Going(League league, Team team, List<TradeAsset> assets, in Context ctx)
        {
            double sum = 0;
            foreach (var a in assets) sum += Math.Max(0, AssetValue(league, team, a)) * (ctx.OnBlock.Contains(IdOf(a)) ? TradeBlocks.BlockDiscount : 1);
            return sum;
        }

        /// <summary>How an AI team feels about receiving <paramref name="incoming"/> for <paramref name="outgoing"/>.</summary>
        public static TradeVerdict Evaluate(League league, string aiId, List<TradeAsset> incoming, List<TradeAsset> outgoing) => Evaluate(league, aiId, incoming, outgoing, new Context(league, aiId));

        internal static TradeVerdict Evaluate(League league, string aiId, List<TradeAsset> incoming, List<TradeAsset> outgoing, in Context ctx)
        {
            var team = league.Teams[aiId];
            var values = new double[incoming.Count];
            for (var i = 0; i < values.Length; i++) values[i] = Coming(league, team, incoming[i], ctx);
            var received = Package(values);
            var given = Going(league, team, outgoing, ctx);
            var ratio = received / Math.Max(1, given);
            // Not if it leaves the roster short at a position.
            foreach (var (g, min, name) in Groups)
            {
                var lose = outgoing.Count(a => a.Kind == "player" && league.Players[a.Id!].TeamId == aiId && Ratings.Group(league.Players[a.Id!]) == g);
                var gain = incoming.Count(a => a.Kind == "player" && !string.IsNullOrEmpty(league.Players[a.Id!].TeamId) && Ratings.Group(league.Players[a.Id!]) == g);
                var have = team.Roster.Count(id => Ratings.Group(league.Players[id]) == g);
                if (have - lose + gain < min) return new TradeVerdict(false, ratio, $"We'd be short at {name}.");
            }
            var accept = received >= given * Margin(league, incoming.Count > 0 ? Holder(league, incoming[0]) : null) + AiFlatMargin;
            return new TradeVerdict(accept, ratio, accept ? "Deal." : ratio >= 0.85 ? "Close, but we'd need a little more." : ratio >= 0.6 ? "We'd need quite a bit more." : "Not interested.");
        }

        /// <summary>
        /// The least (up to three assets) from the other team that gets the AI team to yes, or null if nothing does. The least is
        /// by its own valuation, so it asks for what it would take and not the best thing you own.
        /// </summary>
        /// <param name="allow">Limits what it may ask for.</param>
        public static List<TradeAsset>? Ask(League league, string aiId, string otherId, List<TradeAsset> incoming, List<TradeAsset> outgoing, Func<TradeAsset, bool>? allow = null)
        {
            // (A list in a list: the cache's scope can't return null.)
            var found = Memo.Within(() => new[] { FindAsk(league, aiId, otherId, incoming, outgoing, allow) });
            return found[0];
        }

        private readonly struct Candidate
        {
            public readonly TradeAsset Asset;
            /// <summary>What it's worth to the AI team, and inside a package.</summary>
            public readonly double Value, InPackage;

            public Candidate(TradeAsset asset, double value, double inPackage) => (Asset, Value, InPackage) = (asset, value, inPackage);
        }

        private static List<TradeAsset>? FindAsk(League league, string aiId, string otherId, List<TradeAsset> incoming, List<TradeAsset> outgoing, Func<TradeAsset, bool>? allow)
        {
            var already = new HashSet<string>(incoming.Select(IdOf));
            var other = league.Teams[otherId];
            var team = league.Teams[aiId];
            var ctx = new Context(league, aiId);
            // (Late-round picks are nearly worthless and would crowd out real options.)
            var candidates = other.Roster.Concat(other.Prospects ?? new List<string>()).Select(PlayerAsset).Concat(PicksOf(league, otherId).Where(k => ParsePick(k).Round <= 3).Select(PickAsset));
            var scored = new List<Candidate>();
            foreach (var a in candidates)
            {
                if (already.Contains(IdOf(a)) || allow != null && !allow(a)) continue;
                var v = AssetValue(league, team, a);
                if (v > 0) scored.Add(new Candidate(a, v, v * (TradeBlocks.Fits(league, a, ctx.Needs) ? TradeBlocks.NeedBonus : 1)));
            }
            Js.Sort(scored, (x, y) => x.Value - y.Value);
            if (scored.Count > 40) scored.RemoveRange(40, scored.Count - 40);

            // The bar the package has to clear. Thousands of combinations are weeded out with arithmetic; only the ones that
            // clear it get the full check of the cap, contract limits and roster.
            var have = new double[incoming.Count];
            for (var i = 0; i < have.Length; i++) have[i] = Coming(league, team, incoming[i], ctx);
            var bar = Going(league, team, outgoing, ctx) * Margin(league, otherId) + AiFlatMargin;
            bool Clears(params Candidate[] xs)
            {
                var all = new double[have.Length + xs.Length];
                have.CopyTo(all, 0);
                for (var i = 0; i < xs.Length; i++) all[have.Length + i] = xs[i].InPackage;
                return Package(all) >= bar;
            }
            // Nothing the other team owns gets there: don't bother searching.
            var top = Js.Sort(scored.ToList(), (x, y) => y.InPackage - x.InPackage).Take(3).ToArray();
            if (!Clears(top) && !Clears(top.Take(2).ToArray()) && !Clears(top.Take(1).ToArray())) return null;

            List<TradeAsset>? best = null;
            double least = 0;
            var context = ctx;
            void Consider(params Candidate[] xs)
            {
                double cost = 0;
                foreach (var x in xs) cost += x.Value;
                if (best != null && cost >= least || !Clears(xs)) return;
                var extra = xs.Select(x => x.Asset).ToList();
                var next = incoming.Concat(extra).ToList();
                if (Validate(league, otherId, aiId, next, outgoing) == null && Evaluate(league, aiId, next, outgoing, context).Accept) (best, least) = (extra, cost);
            }
            for (var i = 0; i < scored.Count; i++)
            {
                Consider(scored[i]);
                for (var j = i + 1; j < scored.Count; j++)
                {
                    Consider(scored[i], scored[j]);
                    for (var k = j + 1; k < Math.Min(scored.Count, j + 12); k++) Consider(scored[i], scored[j], scored[k]);
                }
            }
            return best;
        }

        // ---- Proposals ----

        private static TradeProposal NewProposal(League league, string fromId, string toId, List<TradeAsset> give, List<TradeAsset> get)
        {
            var trades = league.Trades ??= new List<TradeProposal>();
            var t = new TradeProposal { Id = $"t{Js.Text(league.Season)}-{trades.Count + 1}", Season = league.Season, Day = league.Day, FromTeam = fromId, ToTeam = toId, Give = give, Get = get, Status = "pending" };
            trades.Add(t);
            return t;
        }

        public static TradeProposal Propose(League league, string fromId, string toId, List<TradeAsset> give, List<TradeAsset> get)
        {
            var why = Validate(league, fromId, toId, give, get);
            if (why != null) throw new InvalidOperationException(why);
            var t = NewProposal(league, fromId, toId, give, get);
            if (league.Teams[toId].Controller.Kind != "ai") return t;
            var v = Evaluate(league, toId, give, get);
            if (v.Accept) Accepted(league, t);
            else (t.Status, t.Note) = ("rejected", v.Reason);
            return t;
        }

        private static void Accepted(League league, TradeProposal t)
        {
            if (league.Settings.TradeReview == "commissioner" && (league.Teams[t.FromTeam].Controller.Kind == "human" || league.Teams[t.ToTeam].Controller.Kind == "human"))
            {
                (t.Status, t.Note) = ("awaiting-approval", "Waiting for the commissioner to approve.");
                return;
            }
            Complete(league, t);
        }

        private static void Complete(League league, TradeProposal t)
        {
            var why = Validate(league, t.FromTeam, t.ToTeam, t.Give, t.Get);
            if (why != null)
            {
                (t.Status, t.Note) = ("invalid", why);
                return;
            }
            Execute(league, t.FromTeam, t.ToTeam, t.Give, t.Get);
            t.Status = "completed";
            t.ResolvedDay = league.Day;
            InvalidateStale(league);
        }

        public static TradeProposal Respond(League league, string tradeId, string teamId, bool accept)
        {
            var t = league.Trades?.Find(x => x.Id == tradeId);
            if (t == null || t.Status != "pending") throw new InvalidOperationException("That trade is no longer pending");
            if (t.ToTeam != teamId) throw new InvalidOperationException("Only the receiving team can respond");
            t.ResolvedDay = league.Day;
            if (!accept)
            {
                t.Status = "rejected";
                return t;
            }
            // An AI team's own offer: it has to still want the deal.
            if (t.Ai != null && league.Teams[t.FromTeam].Controller.Kind == "ai" && !StillWanted(league, t))
            {
                (t.Status, t.Note) = ("withdrawn", $"{league.Teams[t.FromTeam].City} backed out: the deal no longer works for them.");
                return t;
            }
            Accepted(league, t);
            return t;
        }

        /// <summary>Would the AI team that made this offer still take it? (With a little slack.)</summary>
        internal static bool StillWanted(League league, TradeProposal t)
        {
            if (Validate(league, t.FromTeam, t.ToTeam, t.Give, t.Get) != null) return true; // (not its call: the trade is void anyway)
            var v = Evaluate(league, t.FromTeam, t.Get, t.Give);
            return v.Accept || v.Ratio >= 1 && !v.Reason.StartsWith("We'd be short", StringComparison.Ordinal);
        }

        public static void Withdraw(League league, string tradeId, string teamId)
        {
            var t = league.Trades?.Find(x => x.Id == tradeId);
            if (t == null || t.Status != "pending" && t.Status != "awaiting-approval") throw new InvalidOperationException("That trade is no longer pending");
            if (t.FromTeam != teamId) throw new InvalidOperationException("Only the proposing team can withdraw");
            t.Status = "withdrawn";
            t.ResolvedDay = league.Day;
        }

        /// <summary>The commissioner's decision on a trade that's waiting for it.</summary>
        public static void Review(League league, string tradeId, bool approve)
        {
            var t = league.Trades?.Find(x => x.Id == tradeId);
            if (t == null || t.Status != "awaiting-approval") throw new InvalidOperationException("That trade is not awaiting approval");
            if (approve)
            {
                Complete(league, t);
                return;
            }
            (t.Status, t.Note) = ("vetoed", "Vetoed by the commissioner.");
            t.ResolvedDay = league.Day;
        }

        /// <summary>Pending trades whose assets have moved, or that no longer fit the rules, are void.</summary>
        public static void InvalidateStale(League league)
        {
            foreach (var t in league.Trades ?? new List<TradeProposal>())
            {
                if (t.Status != "pending" && t.Status != "awaiting-approval") continue;
                var why = Validate(league, t.FromTeam, t.ToTeam, t.Give, t.Get);
                if (why == null) continue;
                (t.Status, t.Note) = ("invalid", why);
                t.ResolvedDay = league.Day;
            }
        }

        // ---- AI teams among themselves ----

        /// <summary>Now and then a contender buys a veteran from a rebuilding team, more often in the days before the deadline.</summary>
        internal static void AiDay(League league)
        {
            if (league.Phase != "regular-season" || WindowClosed(league) != null) return;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"ai-trade:{Js.Text(league.Season)}:{Js.Text(league.Day)}"));
            if (!rng.Chance(Math.Min(1, (Deadline(league) - league.Day <= 7 ? 0.7 : 0.18) * Sliders.Get(league, "trades")))) return;
            bool IsAi(string id) => league.Teams[id].Controller.Kind == "ai";
            var ai = league.Teams.Values().Where(t => t.Controller.Kind == "ai").ToList();
            var buyers = ai.Where(t => t.Controller.Strategy == "contend").ToList();
            var sellers = ai.Where(t => t.Controller.Strategy == "rebuild").ToList();
            if (buyers.Count == 0 || sellers.Count == 0) return;
            // Nobody guts a roster in a season: at most two sales or purchases a team.
            int Deals(Func<TradeProposal, bool> side) => league.Trades?.Count(t => t.Season == league.Season && t.Status == "completed" && side(t) && IsAi(t.FromTeam) && IsAi(t.ToTeam)) ?? 0;
            var buyer = rng.Pick(buyers);
            var seller = rng.Pick(sellers);
            if (Deals(t => t.FromTeam == buyer.Id) >= 2 || Deals(t => t.ToTeam == seller.Id) >= 2) return;
            // Sellers move what's on their block, not their young core.
            var veterans = new List<Player>();
            foreach (var id in TradeBlocks.Of(league, seller).Players)
                if (league.Players.TryGet(id, out var p) && p.TeamId == seller.Id && Ratings.Overall(p) >= 70 && p.Injury == null && !(Careers.Is(league, id) && league.Career!.Business?.NoTrade == true)) veterans.Add(p);
            if (veterans.Count == 0) return;
            Js.Sort(veterans, (a, b) => Ratings.Overall(b) - Ratings.Overall(a));
            var target = veterans[(int)rng.Int(0, Math.Min(2, veterans.Count - 1))];
            var get = new List<TradeAsset> { PlayerAsset(target.Id) };
            // The buyer offers prospects and picks, one after another, until the seller says yes.
            var pieces = (buyer.Prospects ?? new List<string>()).Select(PlayerAsset).Concat(PicksOf(league, buyer.Id).Where(k => ParsePick(k).Round <= 3).Select(PickAsset));
            var scored = Js.Sort(pieces.Select(a => (Asset: a, Value: AssetValue(league, seller, a))).Where(x => x.Value > 0).ToList(), (a, b) => b.Value - a.Value);
            var give = new List<TradeAsset>();
            var sellerContext = new Context(league, seller.Id);
            var buyerContext = new Context(league, buyer.Id);
            foreach (var (asset, _) in scored)
            {
                if (give.Count >= 3) break;
                give.Add(asset);
                if (Validate(league, buyer.Id, seller.Id, give, get) != null)
                {
                    give.RemoveAt(give.Count - 1);
                    continue;
                }
                if (!Evaluate(league, seller.Id, give, get, sellerContext).Accept) continue;
                // The buyer has to like it too.
                var b = Evaluate(league, buyer.Id, get, give, buyerContext);
                if (b.Accept || b.Ratio >= 0.9) Complete(league, NewProposal(league, buyer.Id, seller.Id, give, get));
                return;
            }
        }
    }
}
