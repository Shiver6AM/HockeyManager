using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// The entry draft: a new class of teenagers every summer, a lottery for the teams that missed the play-offs, each team's
    /// own read of the players, and picks made one at a time, waiting whenever a manager is on the clock. Times are in
    /// milliseconds since 1970, and always passed in. The twin of sim-core's draft.ts.
    /// </summary>
    public static class Drafts
    {
        public const int Rounds = 7;
        /// <summary>How often each tier of ceiling appears in a class: future stars, solid regulars, long shots.</summary>
        private static readonly double[] TierWeights = { 0.05, 0.11, 0.84 };
        private static readonly (double Mean, double Sd)[] Tiers = { (85, 4), (74, 3.5), (58, 7) };
        private static readonly string[] Positions = { "C", "LW", "RW", "D", "G" };
        private static readonly double[] PositionWeights = { 22, 19, 19, 31, 9 };

        /// <summary>The lottery's odds in percent, worst team first, and how far a winner can jump.</summary>
        private static readonly double[] LotteryOdds = { 18.5, 13.5, 11.5, 9.5, 8.5, 7.5, 6.5, 6.0, 5.0, 3.5, 3.0, 2.5, 2.0, 1.5, 0.5, 0.5 };
        private const int LotteryMaxJump = 10;

        private static double Odds(int i) => i >= 0 && i < LotteryOdds.Length ? LotteryOdds[i] : 0.5;

        // ---- The class ----

        public static List<Player> MakeClass(League league, double season, int size = 32 * Rounds + 40)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"draft-class:{Js.Text(season)}"));
            var cls = new List<Player>();
            // More or fewer of the good ones; the long shots stay as they are.
            var depth = Sliders.Get(league, "draftDepth");
            var weights = TierWeights.Select((w, i) => i < 2 ? w * depth : w).ToArray();
            for (var i = 0; i < size; i++)
            {
                var pos = Positions[rng.Weighted(PositionWeights)];
                double a = rng.Chance(0.2) ? 19 : 18;
                var (mean, sd) = Tiers[rng.Weighted(weights)];
                var potential = Js.Clamp(rng.Normal(mean, sd), 45, 97);
                var archetype = Generator.ArchetypeFor(rng, pos, potential);
                // Some styles top out: a grinder can become a great grinder, not a franchise player.
                if (archetype != null && Ratings.ArchetypeCeiling(archetype) is double cap) potential = Math.Min(potential, cap + rng.Normal(0, 1.5));
                var now = Js.Clamp(potential - rng.Normal(19, 3.5) + (a - 18) * 2, 36, potential);
                var p = Generator.Player(rng, pos, now + 4, season + 1, a + 1, archetype); // ages as of next season
                p.Id = $"d{Js.Text(season)}-{i}";
                p.Hidden.Potential = Js.Round(Math.Max(Ratings.Overall(p), potential));
                p.Contract = null;
                p.TeamId = null;
                p.DraftClass = season;
                cls.Add(p);
            }
            AddSleepers(league, season, cls);
            return cls;
        }

        /// <summary>A few late bloomers in every class: modest now, with modest reports, but a real ceiling that shows as they develop.</summary>
        private static void AddSleepers(League league, double season, List<Player> cls)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"sleepers:{Js.Text(season)}"));
            var n = (int)rng.Int(3, 7);
            var candidates = rng.Shuffle(cls.Where(p => p.Hidden.Potential <= 68 && p.Pos != "G" && Ratings.ArchetypeCeiling(p.Archetype) == null).ToList());
            foreach (var p in candidates.Take(n))
            {
                var was = p.Hidden.Potential;
                var ceiling = Js.Round(Js.Clamp(rng.Normal(81, 4), 74, 90));
                p.Hidden.Potential = ceiling;
                // Scouts see roughly what they'd have seen before.
                p.Hidden.Sleeper = ceiling - was;
            }
        }

        /// <summary>Make sure this season's class exists (it plays all season so scouts can watch it).</summary>
        internal static void EnsureClass(League league)
        {
            if (league.Phase == "offseason" || league.DraftClass != null && league.DraftClass.Season == league.Season) return;
            var cls = MakeClass(league, league.Season);
            foreach (var p in cls) league.Players[p.Id] = p;
            league.DraftClass = new LeagueDraftClass { Season = league.Season, Ids = cls.Select(p => p.Id).ToList() };
        }

        // ---- What scouts see ----

        /// <summary>How much of a sleeper's ceiling scouts still miss: all of it at 19, none at 22.</summary>
        private static double SleeperMask(League league, Player p)
        {
            if (!(p.Hidden.Sleeper is double s) || s <= 0) return 0; // (negative: already revealed)
            var a = Ratings.Age(p, league.Season);
            return a <= 19 ? s : a >= 22 ? 0 : s * ((22 - a) / 3);
        }

        /// <summary>The ceiling a scout can see.</summary>
        public static double ApparentPotential(League league, Player p) => p.Hidden.Potential - SleeperMask(league, p);

        /// <summary>A team's read of a player's ceiling. Each team's error is different, but always the same.</summary>
        public static double ScoutedPotential(League league, string teamId, Player p)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"scout:{teamId}:{p.Id}"));
            // Draft-eligible players: the error shrinks as the team's scouts get to know his region.
            if (Scouting.IsDraftClass(p)) return Js.Round(ApparentPotential(league, p) + rng.Normal(0, 1) * Scouting.DraftError(league, teamId, p) * Sliders.Get(league, "scoutErrors"));
            return Js.Round(ApparentPotential(league, p) + rng.Normal(0, Staff.ScoutingError(league, teamId, Ratings.Age(p, league.Season) <= 21)) * Sliders.Get(league, "scoutErrors"));
        }

        /// <summary>A projection as the role he'd fill at his position.</summary>
        public static string ProjectionLabel(double scouted, string? pos = null)
        {
            var tier = scouted >= 86 ? 0 : scouted >= 80 ? 1 : scouted >= 74 ? 2 : scouted >= 68 ? 3 : scouted >= 62 ? 4 : 5;
            var labels = pos switch
            {
                "C" => new[] { "Franchise center", "First-line center", "Top-six center", "Third-line center", "Fourth-line center", "Long shot" },
                "LW" or "RW" => new[] { "Franchise winger", "First-line winger", "Top-six winger", "Middle-six winger", "Fourth-line winger", "Long shot" },
                "D" => new[] { "Franchise defenseman", "Top-pair defenseman", "Top-four defenseman", "Third-pair defenseman", "Depth defenseman", "Long shot" },
                "G" => new[] { "Franchise goalie", "Starting goalie", "Starter / 1B", "Backup goalie", "Depth goalie", "Long shot" },
                _ => new[] { "Franchise talent", "Top-line / top-pair", "Top-six / top-four", "Middle-six / third pair", "Depth player", "Long shot" },
            };
            return labels[tier];
        }

        // ---- The order ----

        private sealed class DraftOrder
        {
            public List<string> Order = new List<string>(), Before = new List<string>();
            public List<(string, double, double)> Lottery = new List<(string, double, double)>();
            public List<(string, double)> Odds = new List<(string, double)>();
        }

        /// <summary>
        /// Teams that missed the play-offs go through the lottery (two draws). The others follow by the round they went out in,
        /// then points.
        /// </summary>
        private static DraftOrder BuildOrder(League league, List<StandingsRow> table, double season)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"lottery:{Js.Text(season)}"));
            var rounds = league.Playoffs?.Rounds ?? new List<List<PlayoffSeries>>();
            var playoffTeams = rounds.Count > 0 ? rounds[0].SelectMany(s => new[] { s.High, s.Low }).Distinct().ToList() : new List<string>();
            var missed = Enumerable.Reverse(table).Select(r => r.TeamId).Where(t => !playoffTeams.Contains(t)).ToList();

            var result = new DraftOrder();
            var order = missed.ToList();
            var winners = new HashSet<string>();
            for (var draw = 0; draw < 2 && order.Count > draw; draw++)
            {
                var candidates = missed.Where(t => !winners.Contains(t)).ToList();
                var winner = candidates[rng.Weighted(candidates.Select(t => Odds(missed.IndexOf(t))).ToList())];
                winners.Add(winner);
                var from = order.IndexOf(winner);
                var to = Math.Max(draw, from - LotteryMaxJump);
                if (to >= from) continue;
                order.RemoveAt(from);
                order.Insert(to, winner);
                result.Lottery.Add((winner, from + 1, to + 1));
            }

            // Play-off teams: earlier exits pick earlier.
            var exit = new Dictionary<string, double>();
            foreach (var s in rounds.SelectMany(r => r))
            {
                if (string.IsNullOrEmpty(s.Winner)) continue;
                exit[s.Winner == s.High ? s.Low : s.High] = s.Round;
                if (s.Round == 4) exit[s.Winner!] = 5;
            }
            var pts = table.ToDictionary(r => r.TeamId, r => r.Pts);
            double Exit(string t) => exit.TryGetValue(t, out var x) ? x : 0;
            Js.Sort(playoffTeams, (a, b) => Exit(a) != Exit(b) ? Exit(a) - Exit(b) : pts[a] - pts[b]);
            result.Order = order.Concat(playoffTeams).ToList();
            result.Before = missed.Concat(playoffTeams).ToList();
            result.Odds = missed.Select((t, i) => (t, Odds(i))).ToList();
            return result;
        }

        /// <summary>
        /// Set up the draft. With a lottery to be drawn later (<see cref="HoldLottery"/>), the picks start in the order before it,
        /// worst record first; its result is decided now, from the final standings.
        /// </summary>
        internal static (DraftState State, List<Player> Prospects) Create(League league, List<StandingsRow> table, double season, bool lotteryPending)
        {
            var prospects = new List<Player>();
            if (league.DraftClass != null && league.DraftClass.Season == season)
                foreach (var id in league.DraftClass.Ids)
                    if (league.Players.TryGet(id, out var p)) prospects.Add(p);
            if (prospects.Count == 0) prospects = MakeClass(league, season);
            var built = BuildOrder(league, table, season);
            var pending = lotteryPending && built.Lottery.Count > 0;
            var picks = PicksInOrder(league, season, pending ? built.Before : built.Order);
            // These picks are now real: who owns them lives in the draft itself.
            if (league.PickOwners != null)
                foreach (var key in league.PickOwners.Keys())
                    if (key.StartsWith($"{Js.Text(season)}:", StringComparison.Ordinal)) league.PickOwners.Remove(key);
            var state = new DraftState { Season = season, ClassIds = prospects.Select(p => p.Id).ToList(), Picks = picks, Lottery = pending ? new List<(string, double, double)>() : built.Lottery, LotteryOdds = built.Odds };
            if (lotteryPending)
            {
                state.LotteryHeld = false;
                state.LotteryPlan = new DraftStateLotteryPlan { Order = built.Order, Lottery = built.Lottery };
            }
            return (state, prospects);
        }

        private static List<DraftPick> PicksInOrder(League league, double season, List<string> order, Dictionary<string, string>? owners = null)
        {
            var picks = new List<DraftPick>();
            for (var round = 1; round <= Rounds; round++)
                foreach (var teamId in order)
                {
                    if (owners == null || !owners.TryGetValue($"{round}:{teamId}", out var owner)) owner = league.PickOwners?.Or($"{Js.Text(season)}:{round}:{teamId}", teamId) ?? teamId;
                    picks.Add(new DraftPick { Round = round, Overall = picks.Count + 1, TeamId = owner, OriginalTeamId = teamId });
                }
            return picks;
        }

        /// <summary>Draw the lottery: the order moves to its result (traded picks stay with whoever owns them).</summary>
        /// <param name="shownAt">When managers are watching it live: the time it starts.</param>
        public static void HoldLottery(League league, double? shownAt = null)
        {
            var d = league.Offseason?.Draft;
            if (d == null || d.LotteryHeld != false) throw new InvalidOperationException("The lottery has already been drawn");
            if (d.Current > 0) throw new InvalidOperationException("The draft has started");
            var plan = d.LotteryPlan!;
            var owners = new Dictionary<string, string>();
            foreach (var p in d.Picks) owners[$"{Js.Text(p.Round)}:{p.OriginalTeamId}"] = p.TeamId;
            d.Picks = PicksInOrder(league, d.Season, plan.Order, owners);
            d.Lottery = plan.Lottery;
            d.LotteryHeld = true;
            d.LotteryPlan = null;
            if (shownAt != null) d.LotteryShow = shownAt;
            var winners = plan.Lottery.Select(x => $"{league.Teams[x.Item1].City} {league.Teams[x.Item1].Name} (#{Js.Text(x.Item2)} to #{Js.Text(x.Item3)})").ToList();
            News.Add(league, "draft", winners.Count > 0 ? $"Draft lottery: {string.Join("; ", winners)}." : "Draft lottery: the order holds; no team moved up.", plan.Lottery.Select(x => x.Item1).ToList());
        }

        /// <summary>How long the live reveal lasts, so the draft waits for it.</summary>
        public static double LotteryShowLength(League league)
        {
            var n = league.Offseason?.Draft.LotteryOdds?.Count ?? 16;
            return 3000 + Math.Max(0, n - 2) * 1800 + 2 * 5000;
        }

        // ---- The clock ----

        /// <summary>Time a pick, and the least an AI team takes.</summary>
        public const double PerPick = 180_000, AiMin = 90_000;

        private static double AiDelay(League league, DraftState d, double min = AiMin, double max = PerPick)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"pick-time:{Js.Text(d.Season)}:{Js.Text(d.Current)}"));
            return Js.Round(min + rng.Next() * (max - min));
        }

        private static bool IsAi(League league, string teamId) => !league.Teams.TryGet(teamId, out var t) || t.Controller.Kind != "human";

        /// <summary>Start the clock for the pick that's up (or clear it when the draft is over).</summary>
        public static void ResetClock(League league, double now)
        {
            var d = league.Offseason?.Draft;
            if (d == null) return;
            var pick = OnTheClock(league);
            if (pick == null)
            {
                d.Clock = null;
                return;
            }
            var perPick = d.Clock?.PerPick ?? PerPick;
            d.Clock = new DraftClock
            {
                PerPick = perPick, Pick = d.Current, TeamId = pick.TeamId, Deadline = now + perPick,
                AiAt = IsAi(league, pick.TeamId) ? now + AiDelay(league, d, Math.Min(AiMin, perPick / 2), perPick) : (double?)null,
            };
        }

        /// <summary>Start the timed draft, once the lottery has been drawn.</summary>
        public static void StartClock(League league, double now)
        {
            var d = league.Offseason?.Draft ?? throw new InvalidOperationException("There is no draft");
            if (d.LotteryHeld == false) throw new InvalidOperationException("The lottery has not been drawn yet");
            if (d.Clock != null) return;
            // A live lottery draw finishes first.
            ResetClock(league, d.LotteryShow is double shown && shown != 0 ? Math.Max(now, shown + LotteryShowLength(league)) : now);
        }

        /// <summary>
        /// Keep the clock in step after anything else changed the draft. A pick traded to an AI team is made within a minute; one
        /// traded to a manager gives them at least a minute.
        /// </summary>
        public static void SyncClock(League league, double now)
        {
            var d = league.Offseason?.Draft;
            var c = d?.Clock;
            if (d == null || c == null) return;
            var pick = OnTheClock(league);
            if (pick == null)
            {
                d.Clock = null;
                return;
            }
            if (c.Pick != d.Current)
            {
                ResetClock(league, now);
                return;
            }
            if (c.TeamId == pick.TeamId) return;
            c.TeamId = pick.TeamId;
            var ai = IsAi(league, pick.TeamId);
            if (c.Paused != null)
            {
                c.Paused.AiLeft = ai ? Math.Min(c.Paused.Left, AiDelay(league, d, 20_000, 60_000)) : (double?)null;
                c.Paused.Left = Math.Max(c.Paused.Left, 60_000);
            }
            else if (ai) c.AiAt = Math.Min(Math.Max(c.Deadline, now + 20_000), now + AiDelay(league, d, 20_000, 60_000));
            else
            {
                c.AiAt = null;
                c.Deadline = Math.Max(c.Deadline, now + 60_000);
            }
        }

        /// <summary>When the clock next needs attention, if it's running.</summary>
        public static double? ClockDue(League league)
        {
            var c = league.Offseason?.Stage == "draft" ? league.Offseason.Draft.Clock : null;
            return c == null || c.Paused != null ? null : c.AiAt ?? c.Deadline;
        }

        /// <summary>
        /// Run the clock: an AI team whose time has come picks, and a manager who ran out of time gets the top choice of their
        /// list or their scouts. Returns how many picks were made.
        /// </summary>
        public static int Tick(League league, double now)
        {
            var d = league.Offseason?.Draft;
            if (d?.Clock == null) return 0;
            SyncClock(league, now);
            var made = 0;
            while (d.Clock != null && d.Clock.Paused == null && now >= (d.Clock.AiAt ?? d.Clock.Deadline))
            {
                AutoPick(league);
                made++;
                ResetClock(league, now);
            }
            return made;
        }

        public static void PauseClock(League league, double now, bool paused)
        {
            var c = league.Offseason?.Draft.Clock ?? throw new InvalidOperationException("The draft clock is not running");
            if (paused && c.Paused == null) c.Paused = new DraftClockPaused { Left = Math.Max(0, c.Deadline - now), AiLeft = c.AiAt is double at ? Math.Max(0, at - now) : (double?)null };
            if (paused || c.Paused == null) return;
            c.Deadline = now + c.Paused.Left;
            c.AiAt = c.Paused.AiLeft is double left ? now + left : (double?)null;
            c.Paused = null;
        }

        // ---- Picks ----

        public static List<Player> Available(League league)
        {
            var available = new List<Player>();
            var d = league.Offseason?.Draft;
            if (d == null) return available;
            var taken = new HashSet<string>(d.Picks.Where(p => p.PlayerId != null).Select(p => p.PlayerId!));
            foreach (var id in d.ClassIds)
                if (!taken.Contains(id) && league.Players.TryGet(id, out var p)) available.Add(p);
            return available;
        }

        /// <summary>How much a team wants a prospect: mostly the ceiling its scouts see, with a bit of readiness and need.</summary>
        public static Func<Player, double> ValueTo(League league, string teamId)
        {
            var team = league.Teams[teamId];
            int goalies = 0, defense = 0;
            foreach (var id in team.Roster.Concat(team.Prospects ?? new List<string>()))
            {
                if (!league.Players.TryGet(id, out var x)) continue;
                if (x.Pos == "G") goalies++;
                if (x.Pos == "D") defense++;
            }
            return p =>
            {
                var v = ScoutedPotential(league, teamId, p) + 0.15 * Ratings.Overall(p);
                if (p.Pos == "G") v -= goalies >= 4 ? 4 : 1.5; // notoriously hard to project
                if (p.Pos == "D" && defense < 9) v += 0.8;
                return v;
            };
        }

        public static DraftPick? OnTheClock(League league)
        {
            var d = league.Offseason?.Draft;
            return d == null || d.Current >= d.Picks.Count ? null : d.Picks[(int)d.Current];
        }

        public static void MakePick(League league, string teamId, string playerId)
        {
            var pick = OnTheClock(league) ?? throw new InvalidOperationException("The draft is over");
            if (league.Offseason!.Draft.LotteryHeld == false) throw new InvalidOperationException("The lottery has not been drawn yet");
            if (pick.TeamId != teamId) throw new InvalidOperationException($"{pick.TeamId} is on the clock, not {teamId}");
            var p = Available(league).Find(x => x.Id == playerId) ?? throw new InvalidOperationException("That player is not available");
            var draft = league.Offseason!.Draft;
            pick.PlayerId = playerId;
            p.ProspectOf = teamId;
            p.DraftClass = null;
            p.Draft = new DraftedAs { Season = draft.Season, Round = pick.Round, Overall = pick.Overall, TeamId = teamId };
            (league.Teams[teamId].Prospects ??= new List<string>()).Add(playerId);
            draft.Current++;
            league.Transactions.Add(new Transaction
            {
                Day = league.Day, Season = league.Season, Type = "draft", TeamId = teamId, PlayerId = playerId,
                Note = $"Round {Js.Text(pick.Round)}, #{Js.Text(pick.Overall)}: {p.FirstName} {p.LastName} ({p.Pos}, {Js.Text(Ratings.Age(p, league.Season + 1))})",
            });
        }

        /// <summary>The top choice of the team's own list, or of its scouts.</summary>
        public static void AutoPick(League league)
        {
            var pick = OnTheClock(league)!;
            var pool = Available(league);
            if (league.Offseason!.DraftLists != null && league.Offseason.DraftLists.TryGet(pick.TeamId, out var list))
            {
                var listed = list.Find(id => pool.Any(p => p.Id == id));
                if (!string.IsNullOrEmpty(listed))
                {
                    MakePick(league, pick.TeamId, listed!);
                    return;
                }
            }
            var value = ValueTo(league, pick.TeamId);
            var best = pool[0];
            var most = double.NegativeInfinity;
            foreach (var p in pool)
            {
                var v = value(p);
                if (!(v > most)) continue;
                (best, most) = (p, v);
            }
            MakePick(league, pick.TeamId, best.Id);
        }

        /// <summary>
        /// Make picks until a manager is on the clock or the draft ends. With <paramref name="force"/>, managers get their scouts'
        /// top choice too. Returns how many were made.
        /// </summary>
        public static int Run(League league, bool force, int maxPicks = int.MaxValue)
        {
            var made = 0;
            while (made < maxPicks && OnTheClock(league) is DraftPick pick && (force || league.Teams[pick.TeamId].Controller.Kind != "human"))
            {
                AutoPick(league);
                made++;
            }
            return made;
        }
    }
}
