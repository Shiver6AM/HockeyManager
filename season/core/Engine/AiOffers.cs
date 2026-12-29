using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// AI teams calling managers with trades: a contender after one of their veterans, a team that saw a name on their block, a
    /// seller with a player who'd help. Each is one the AI team would take itself, near fair by the values the manager sees, and
    /// stands for a limited time. The twin of sim-core's offers.ts.
    /// </summary>
    public static class AiOffers
    {
        /// <summary>The chance a day that somebody calls: in the season, and in the re-signing week and free agency.</summary>
        private const double PerDay = 0.035, OffseasonPerDay = 0.08;
        /// <summary>More in the last week before the deadline, and for a manager who's put players on the block or listed needs.</summary>
        private const double DeadlineBoost = 3, ActiveBoost = 1.8;
        /// <summary>How long an offer stands, in days, and how many a manager can have at once.</summary>
        private const double Days = 10, OffseasonDays = 4, MaxOpen = 2;
        /// <summary>How long before the same team calls again, and before anybody asks about the same player.</summary>
        private const double PairCooldown = 10, PlayerCooldown = 30;
        /// <summary>What the manager gets as a share of what they give, by their own values.</summary>
        private const double FairLow = 0.9, FairHigh = 1.12;
        /// <summary>Days of the off-season are counted from here, so they're never taken for days of the season.</summary>
        private const double OffseasonClock = 10_000, ResignWeek = 7;

        /// <summary>
        /// The day offers are timed against: the season's, or a count through the re-signing week and free agency. Null when AI
        /// teams aren't calling.
        /// </summary>
        public static double? Clock(League league)
        {
            if (Trades.WindowClosed(league) != null) return null;
            if (league.Phase == "regular-season") return league.Day;
            var os = league.Offseason;
            if (league.Phase != "offseason" || os == null) return null;
            if (os.Stage == "re-sign") return OffseasonClock + (os.ResignDay ?? 1);
            if (os.Stage == "free-agency") return OffseasonClock + ResignWeek + (os.FaDay ?? ((os.FaRound ?? 1) - 1) * 3 + 1);
            return null;
        }

        /// <summary>Days an offer still stands (1: today is the last), or null if it isn't an open one of these.</summary>
        public static double? DaysLeft(League league, TradeProposal t) =>
            t.Ai == null || t.Status != "pending" || !(Clock(league) is double clock) ? (double?)null : Math.Max(1, t.Ai.Expires - clock + 1);

        private static bool IsAi(Team t) => t.Controller.Kind == "ai";
        private static string Name(Player p) => $"{p.FirstName} {p.LastName}";
        private static string? Position(string need) => need switch { "C" => "center", "W" => "the wing", "D" => "defense", "G" => "goal", _ => null };
        private static string? PositionIn(List<string> fits) => fits.Select(Position).FirstOrDefault(x => x != null);
        private static double Fair(Rng rng) => FairLow + rng.Next() * (FairHigh - FairLow);

        /// <summary>Can he be dealt right now?</summary>
        private static bool Movable(League league, string id) => league.Players.TryGet(id, out var p) && Movable(league, p);

        private static bool Movable(League league, Player p)
        {
            if (p.Injury != null && p.Injury.DaysLeft > 10) return false;
            if (league.Phase != "offseason") return true;
            var os = league.Offseason;
            if (!string.IsNullOrEmpty(p.TeamId) && p.Contract == null) return false;
            // In the re-signing week, a contract that's up and hasn't been renewed is about to end.
            if (os?.Stage == "re-sign" && os.Expiring.Has(p.Id) && p.Extension == null) return false;
            return os?.Rfa?.Has(p.Id) != true;
        }

        /// <summary>Offers are closed when their time is up, when they can no longer be made, or when the team no longer wants them.</summary>
        private static void CloseStale(League league, double? clock)
        {
            foreach (var t in league.Trades ?? new List<TradeProposal>())
            {
                if (t.Ai == null || t.Status != "pending") continue;
                var broken = clock == null ? null : Trades.Validate(league, t.FromTeam, t.ToTeam, t.Give, t.Get);
                if (clock == null || clock > t.Ai.Expires || clock < t.Ai.Clock) (t.Status, t.Note) = ("withdrawn", "The offer expired.");
                else if (broken != null) (t.Status, t.Note) = ("invalid", broken);
                else if (!Trades.StillWanted(league, t)) (t.Status, t.Note) = ("withdrawn", $"{league.Teams[t.FromTeam].City} pulled the offer: the deal no longer works for them.");
                else continue;
                t.ResolvedDay = league.Day;
            }
        }

        /// <summary>One day of AI teams working the phones.</summary>
        internal static void Day(League league)
        {
            var clock = Clock(league);
            if ((league.Trades == null || league.Trades.Count == 0) && clock == null) return;
            Memo.Within(() =>
            {
                CloseStale(league, clock);
                // (Nobody calls on the first day of the re-signing week: the draft has only just ended.)
                if (clock is double now && now != OffseasonClock + 1) Calls(league, now);
                return true;
            });
        }

        private static void Calls(League league, double clock)
        {
            var managers = league.Teams.Values().Where(t => !IsAi(t)).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            if (managers.Count == 0 || !league.Teams.Values().Any(IsAi)) return;
            var offseason = league.Phase == "offseason";
            foreach (var manager in managers)
            {
                var rng = new Rng(Rng.DeriveSeed(league.Seed, $"ai-offer:{Js.Text(league.Season)}:{Js.Text(clock)}:{manager.Id}"));
                if ((league.Trades?.Count(t => t.Ai != null && t.Status == "pending" && t.ToTeam == manager.Id) ?? 0) >= MaxOpen) continue;
                var block = TradeBlocks.Of(league, manager);
                var chance = offseason ? OffseasonPerDay : PerDay;
                if (!offseason && Trades.Deadline(league) - league.Day <= 7) chance *= DeadlineBoost;
                if (block.Players.Count > 0 || block.Needs.Count > 0) chance *= ActiveBoost;
                if (rng.Chance(Math.Min(1, chance * Sliders.Get(league, "trades") * Sliders.Get(league, "tradeCalls")))) Call(league, manager, clock, rng);
            }
        }

        private sealed class Idea
        {
            public List<TradeAsset> Give = null!, Get = null!;
            public Player Headline = null!;
            public string Pitch = "";
        }

        private static void Call(League league, Team manager, double clock, Rng rng)
        {
            var trades = league.Trades ??= new List<TradeProposal>();
            // Who called lately, and about whom. (A player the manager said no about isn't raised again this season.)
            var recent = trades.Where(t => t.Ai != null && t.ToTeam == manager.Id && t.Season == league.Season && clock >= t.Ai.Clock).ToList();
            var calledLately = new HashSet<string>(recent.Where(t => clock - t.Ai!.Clock < PairCooldown).Select(t => t.FromTeam));
            var askedAbout = new HashSet<string>(recent.Where(t => t.Status == "rejected" || clock - t.Ai!.Clock < PlayerCooldown).Select(t => t.Ai!.Headline));
            var callers = rng.Shuffle(league.Teams.Values().Where(IsAi).OrderBy(t => t.Id, StringComparer.Ordinal).ToList()).Where(t => !calledLately.Contains(t.Id)).Take(10).ToList();
            if (callers.Count == 0) return;

            // Is the manager's team buying or selling? (Only once the standings mean something.)
            double n = league.Teams.Count;
            var played = league.Phase == "regular-season" ? league.Schedule.Count(g => g.Result != null && (g.Home == manager.Id || g.Away == manager.Id)) : 0;
            var slot = played >= 15 ? Trades.ProjectedSlot(league, manager.Id) : 0; // 1 is last place
            var block = TradeBlocks.Of(league, manager);
            var buy = 1 + (block.Players.Count > 0 ? 2 : 0) + (slot > 0 && slot <= n / 3 ? 1 : 0);
            var sell = 1 + (block.Needs.Any(ForNow) ? 2 : 0) + (slot > n / 2 ? 1 : 0);
            var buyFirst = rng.Next() * (buy + sell) < buy;

            foreach (var buying in new[] { buyFirst, !buyFirst })
                foreach (var caller in callers)
                {
                    var idea = buying ? Buy(league, caller, manager, askedAbout, rng) : Sell(league, caller, manager, askedAbout, rng);
                    if (idea == null) continue;
                    trades.Add(new TradeProposal
                    {
                        Id = $"t{Js.Text(league.Season)}-{trades.Count + 1}", Season = league.Season, Day = league.Day, FromTeam = caller.Id, ToTeam = manager.Id, Give = idea.Give, Get = idea.Get, Status = "pending",
                        Ai = new AiPitch
                        {
                            Clock = clock, Expires = league.Phase == "offseason" ? clock + OffseasonDays - 1 : Math.Min(clock + Days - 1, Trades.Deadline(league)),
                            Headline = idea.Headline.Id, Pitch = idea.Pitch,
                        },
                    });
                    return;
                }
        }

        /// <summary>A need a player fills right away.</summary>
        private static bool ForNow(string need) => need != "picks" && need != "prospects" && need != "cap-space";

        private readonly struct Piece
        {
            public readonly TradeAsset Asset;
            /// <summary>What it's worth to the manager, and what giving it up costs the AI team.</summary>
            public readonly double Mine, Cost;

            public Piece(TradeAsset asset, double mine, double cost) => (Asset, Mine, Cost) = (asset, mine, cost);
        }

        private sealed class Target
        {
            public Player Player = null!;
            public TradeAsset Asset = null!;
            public List<string> Fits = null!, WeakFits = null!;
            public bool OnBlock;
            public double Worth;
        }

        /// <summary>An AI team wants one of the manager's players, and pays in picks, prospects and players it's shopping.</summary>
        private static Idea? Buy(League league, Team ai, Team manager, HashSet<string> askedAbout, Rng rng)
        {
            var ctx = new Trades.Context(league, ai.Id);
            var onHisBlock = new HashSet<string>(TradeBlocks.Of(league, manager).Players);
            var strategy = ai.Controller.Strategy ?? "";
            var wants = ctx.Needs.Where(ForNow).ToList();
            var roster = new List<Player>();
            foreach (var id in manager.Roster)
                if (league.Players.TryGet(id, out var p)) roster.Add(p);
            double ToManager(TradeAsset a) => Trades.AssetValue(league, manager, a);
            // Nobody calls about a franchise player unless he's been made available.
            var core = new HashSet<string>(Js.Sort(roster.Select(p => (p.Id, Value: ToManager(Trades.PlayerAsset(p.Id)))).ToList(), (a, b) => b.Value - a.Value).Take(4).Select(x => x.Id));
            var season = league.Season + (league.Phase == "offseason" ? 1 : 0);
            var targets = new List<Target>();
            foreach (var p in roster.Concat((manager.Prospects ?? new List<string>()).Where(onHisBlock.Contains).Select(id => league.Players[id])))
            {
                if (!Movable(league, p) || askedAbout.Contains(p.Id)) continue;
                var a = Trades.PlayerAsset(p.Id);
                var x = new Target { Player = p, Asset = a, Fits = TradeBlocks.FitsWhich(league, a, wants), OnBlock = onHisBlock.Contains(p.Id) };
                x.Worth = Trades.AssetValue(league, ai, a) * (TradeBlocks.Fits(league, a, ctx.Needs) ? TradeBlocks.NeedBonus : 1);
                if (!(x.Worth > 20)) continue;
                // A rebuilding team isn't trading for a 31-year-old, nor a contender for a project.
                if (!x.OnBlock && !(x.Fits.Count > 0 && !core.Contains(p.Id) && Ratings.Overall(p) >= 66 && (strategy == "rebuild" ? Ratings.Age(p, season) <= 26 : strategy != "contend" || Ratings.Overall(p) >= 70))) continue;
                targets.Add(x);
            }
            if (targets.Count == 0) return null;
            Js.Sort(targets, (x, y) => x.OnBlock != y.OnBlock ? y.OnBlock ? 1 : -1 : y.Worth - x.Worth);

            // What it can pay with.
            var shopping = new HashSet<string>(TradeBlocks.Of(league, ai).Players);
            var pieces = Trades.PicksOf(league, ai.Id).Where(k => Trades.ParsePick(k).Round <= 4).Select(Trades.PickAsset)
                .Concat((ai.Prospects ?? new List<string>()).Where(id => Movable(league, id)).Select(Trades.PlayerAsset))
                .Concat(ai.Roster.Where(id => shopping.Contains(id) && Movable(league, id)).Select(Trades.PlayerAsset));
            var scored = new List<Piece>();
            foreach (var a in pieces)
            {
                var mine = ToManager(a);
                if (mine > 3) scored.Add(new Piece(a, mine, Math.Max(0, Trades.AssetValue(league, ai, a)) * (ctx.OnBlock.Contains(a.Key ?? a.Id!) ? TradeBlocks.BlockDiscount : 1)));
            }
            Js.Sort(scored, (x, y) => y.Mine - x.Mine);
            if (scored.Count > 16) scored.RemoveRange(16, scored.Count - 16);
            var fair = Fair(rng);

            foreach (var target in targets.Take(4))
            {
                var need = Math.Max(8, ToManager(target.Asset)) * fair;
                var budget = (target.Worth - Trades.AiFlatMargin) / Trades.Margin(league, manager.Id); // the most it can give and still say yes
                var get = new List<TradeAsset> { target.Asset };
                List<TradeAsset>? best = null;
                double least = 0;
                void Consider(params Piece[] xs)
                {
                    double cost = 0;
                    foreach (var x in xs) cost += x.Cost;
                    if (cost > budget || best != null && cost >= least) return;
                    if (Trades.Package(xs.Select(x => x.Mine).ToArray()) < need) return;
                    var give = xs.Select(x => x.Asset).ToList();
                    if (Trades.Validate(league, ai.Id, manager.Id, give, get) != null || !Trades.Evaluate(league, ai.Id, get, give, ctx).Accept) return;
                    (best, least) = (give, cost);
                }
                for (var i = 0; i < scored.Count; i++)
                {
                    Consider(scored[i]);
                    for (var j = i + 1; j < scored.Count; j++)
                    {
                        Consider(scored[i], scored[j]);
                        for (var k = j + 1; k < scored.Count; k++) Consider(scored[i], scored[j], scored[k]);
                    }
                }
                if (best == null) continue;
                var name = Name(target.Player);
                var at = PositionIn(target.Fits);
                var pitch = target.OnBlock ? $"We saw {name} on your trade block. Here's what we can do."
                    : strategy == "contend" ? at != null ? $"We're going for it this year and need help at {at}. {name} is the player we want." : $"We're going for it this year, and {name} would put us over the top."
                    : strategy == "rebuild" ? $"We're building for the future, and {name} fits our timeline."
                    : at != null ? $"We need help at {at}, and we like {name}."
                    : $"We like {name}. Here's our offer.";
                return new Idea { Give = best, Get = get, Headline = target.Player, Pitch = pitch };
            }
            return null;
        }

        /// <summary>An AI team offers a player it's shopping, for picks, prospects or what's on the manager's block.</summary>
        private static Idea? Sell(League league, Team ai, Team manager, HashSet<string> askedAbout, Rng rng)
        {
            var block = TradeBlocks.Of(league, manager);
            var stated = block.Needs.Where(ForNow).ToList();
            var weak = TradeBlocks.PositionNeeds(league, manager);
            double Nth(char g, int i)
            {
                var overalls = new List<double>();
                foreach (var id in manager.Roster)
                    if (league.Players.TryGet(id, out var p) && Ratings.Group(p) == g) overalls.Add(Ratings.Overall(p));
                overalls.Sort();
                return i < overalls.Count ? overalls[overalls.Count - 1 - i] : 0;
            }
            // Someone who would play a real role: top nine up front, top four on defense, or the starter in goal.
            double forward = Nth('F', 8), defense = Nth('D', 3), goalie = Nth('G', 0);
            double ToManager(TradeAsset a) => Trades.AssetValue(league, manager, a);
            var candidates = new List<Target>();
            foreach (var id in TradeBlocks.Of(league, ai).Players)
            {
                if (!league.Players.TryGet(id, out var p) || !Movable(league, p) || p.TeamId != ai.Id || askedAbout.Contains(id) || Ratings.Overall(p) < 68) continue;
                var a = Trades.PlayerAsset(id);
                var x = new Target { Player = p, Asset = a, Fits = TradeBlocks.FitsWhich(league, a, stated), WeakFits = TradeBlocks.FitsWhich(league, a, weak), Worth = ToManager(a) };
                var g = Ratings.Group(p);
                if (x.Worth > 20 && Ratings.Overall(p) > (g == 'F' ? forward : g == 'D' ? defense : goalie) && (x.Fits.Count > 0 || x.WeakFits.Count > 0 || Ratings.Overall(p) >= 74)) candidates.Add(x);
            }
            if (candidates.Count == 0) return null;
            Js.Sort(candidates, (x, y) => x.Fits.Count > 0 != y.Fits.Count > 0 ? y.Fits.Count > 0 ? 1 : -1 : y.Worth - x.Worth);

            // It asks for futures and what they're shopping, never for players who aren't available.
            var shopping = new HashSet<string>(block.Players.Concat(block.Picks));
            bool Allow(TradeAsset a) => a.Kind == "pick" || league.Players.TryGet(a.Id!, out var p) && (shopping.Contains(p.Id) || string.IsNullOrEmpty(p.TeamId)) && Movable(league, p);
            var fair = Fair(rng);
            foreach (var c in candidates.Take(3))
            {
                // If the manager can't fit his salary, it offers to keep half of it.
                var canRetain = c.Player.Contract != null && Trades.RetainedSeasons(league, c.Player) >= 1 && Trades.RetainedCount(league, ai) < Trades.RetentionContracts;
                var fits = Contracts.CapRoom(league, manager) >= Contracts.CapHitIn(league, c.Player);
                foreach (var retain in fits || !canRetain ? new[] { 0.0 } : new[] { 0.0, Trades.RetentionMax })
                {
                    var offered = new TradeAsset { Kind = "player", Id = c.Player.Id, Retain = retain != 0 ? retain : (double?)null };
                    var ask = Trades.Ask(league, ai.Id, manager.Id, new List<TradeAsset>(), new List<TradeAsset> { offered }, Allow);
                    if (ask == null || ask.Count == 0) continue;
                    double cost = 0;
                    foreach (var a in ask) cost += Math.Max(0, ToManager(a));
                    if (ToManager(offered) < cost * fair) continue;
                    var name = Name(c.Player);
                    var at = PositionIn(c.Fits) ?? PositionIn(c.WeakFits);
                    var pitch = c.Fits.Count > 0 ? at != null ? $"You're looking for help at {at}. {name} is available." : $"You're looking for a proven veteran. {name} is available."
                        : ai.Controller.Strategy == "rebuild" ? $"We're moving veterans, and {name} could help you right now."
                        : at != null ? $"{name} is available, and you could use help at {at}."
                        : $"{name} is available. We think he'd help you.";
                    if (retain != 0) pitch += $" We'd keep {Js.Text(Js.Round(retain * 100))}% of his salary.";
                    return new Idea { Give = new List<TradeAsset> { offered }, Get = ask, Headline = c.Player, Pitch = pitch };
                }
            }
            return null;
        }
    }
}
