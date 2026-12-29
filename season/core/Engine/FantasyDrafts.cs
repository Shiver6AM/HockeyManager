using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// The fantasy draft a new league can start with: every signed player goes into one pool and the teams draft full rosters,
    /// 23 rounds back and forth, keeping each player's contract. The twin of that part of sim-core's start.ts.
    /// </summary>
    public static class FantasyDrafts
    {
        public const int Rounds = 23;

        // Forwards, defensemen, goalies: what it takes to dress a lineup, and the most a team can have (AI teams stay leaner).
        private static readonly int[] Need = { 12, 6, 2 }, Max = { 16, 9, 3 }, AiMax = { 15, 8, 2 };
        private static readonly string[] Plural = { "forwards", "defensemen", "goalies" };

        private static int Group(Player p) => Ratings.Group(p) switch { 'F' => 0, 'D' => 1, _ => 2 };

        internal static void Setup(League league, string then)
        {
            var pool = new List<string>();
            foreach (var t in league.Teams.Values())
            {
                foreach (var id in t.Roster)
                {
                    var p = league.Players[id];
                    p.TeamId = null;
                    p.Farm = false;
                    p.InFantasyPool = true;
                    pool.Add(id);
                }
                t.Roster = new List<string>();
                t.Lines = new Lines();
            }
            var order = new Rng(Rng.DeriveSeed(league.Seed, "fantasy-order")).Shuffle(league.Teams.Keys());
            var f = new FantasyDraft { Order = order, Pool = pool, Then = then };
            for (var round = 1; round <= Rounds; round++)
                foreach (var teamId in round % 2 == 1 ? order : Enumerable.Reverse(order)) f.Picks.Add(new FantasyPick { Round = round, Overall = f.Picks.Count + 1, TeamId = teamId });
            league.Fantasy = f;
            league.Schedule = new List<ScheduledGame>();
            league.Playoffs = null;
            league.Phase = "offseason";
            league.Offseason = new OffseasonState { Season = league.Season, Stage = "fantasy-draft", Draft = new DraftState { Season = league.Season } };
        }

        public static FantasyPick? OnTheClock(League league)
        {
            var f = league.Fantasy;
            return f == null || f.Current >= f.Picks.Count ? null : f.Picks[(int)f.Current];
        }

        public static List<Player> Available(League league)
        {
            var available = new List<Player>();
            foreach (var id in league.Fantasy?.Pool ?? new List<string>())
                if (league.Players.TryGet(id, out var p) && p.InFantasyPool == true) available.Add(p);
            return available;
        }

        private static int[] Counts(League league, Team team)
        {
            var c = new int[3];
            foreach (var id in team.Roster) c[Group(league.Players[id])]++;
            return c;
        }

        /// <summary>What's left at each position, and what teams still need there to dress a lineup.</summary>
        private sealed class Supply
        {
            public readonly int[] Left = new int[3], Total = new int[3];
            public readonly Dictionary<string, int[]> Short = new Dictionary<string, int[]>();
            public readonly Dictionary<string, int> Picks = new Dictionary<string, int>();
        }

        private static Supply SupplyOf(League league)
        {
            var f = league.Fantasy!;
            return Memo.Get($"fantasy-supply:{Js.Text(f.Current)}", () =>
            {
                var s = new Supply();
                foreach (var p in Available(league)) s.Left[Group(p)]++;
                for (var i = (int)f.Current; i < f.Picks.Count; i++)
                {
                    s.Picks.TryGetValue(f.Picks[i].TeamId, out var n);
                    s.Picks[f.Picks[i].TeamId] = n + 1;
                }
                foreach (var t in league.Teams.Values())
                {
                    var c = Counts(league, t);
                    var missing = s.Short[t.Id] = new int[3];
                    for (var g = 0; g < 3; g++) s.Total[g] += missing[g] = Math.Max(0, Need[g] - c[g]);
                }
                return s;
            });
        }

        /// <summary>The rules as written: the roster's shape, leaving enough for everyone else, and the cap.</summary>
        private static string? StrictProblem(League league, string teamId, Player p)
        {
            var f = league.Fantasy!;
            var team = league.Teams[teamId];
            var c = Counts(league, team);
            var g = Group(p);
            var max = team.Controller.Kind == "ai" || f.Auto.Or(teamId, false) ? AiMax : Max;
            if (c[g] >= max[g]) return $"You already have {max[g]} {Plural[g]}";
            var supply = SupplyOf(league);
            // The pool is exactly as big as the draft, so a spare goalie here is one another team never gets.
            if (c[g] >= Need[g] && supply.Left[g] - 1 < supply.Total[g] - supply.Short[teamId][g]) return $"The {Plural[g]} left are needed by teams that don't have {Need[g]} yet";
            var left = (supply.Picks.TryGetValue(teamId, out var n) ? n : 0) - 1; // after this pick
            c[g]++;
            // (Only positions the pool can still fill count.)
            int ShortOf(int k) => Math.Min(Math.Max(0, Need[k] - c[k]), supply.Left[k] - (k == g ? 1 : 0));
            if (ShortOf(0) + ShortOf(1) + ShortOf(2) > left) return $"You need to fill your lineup first (still short of {string.Join(" and ", new[] { 2, 1, 0 }.Where(k => ShortOf(k) > 0).Select(k => Plural[k]))})";
            if (Contracts.CapRoom(league, team) - (p.Contract == null ? Contracts.MinSalary : Contracts.SalaryIn(league, p)) < left * Contracts.MinSalary) return "He would leave you without cap room to fill the rest of your roster";
            return null;
        }

        /// <summary>Why this team can't take this player now, or null if it can.</summary>
        public static string? Problem(League league, string teamId, Player p)
        {
            if (p.InFantasyPool != true) return "He has already been drafted";
            var problem = StrictProblem(league, teamId, p);
            if (problem == null) return null;
            // If the rules leave the team nobody at all, they give way: whoever's on the clock can always pick.
            var someone = Memo.Get($"fantasy-open:{teamId}:{Js.Text(league.Fantasy!.Current)}", () => Available(league).Any(x => StrictProblem(league, teamId, x) == null));
            return someone ? problem : null;
        }

        /// <summary>How much a team wants a player.</summary>
        public static double Value(League league, string teamId, Player p)
        {
            var a = Ratings.Age(p, league.Season + 1);
            var overall = Ratings.Overall(p);
            var v = overall;
            if (a <= 24) v += Math.Max(0, Drafts.ScoutedPotential(league, teamId, p) - overall) * 0.3;
            v -= Math.Max(0, a - 31) * 0.8;
            v -= (p.Contract?.Salary ?? Contracts.MinSalary) / 1_000_000 * 0.15;
            return v;
        }

        public static void Pick(League league, string teamId, string playerId)
        {
            var pick = OnTheClock(league) ?? throw new InvalidOperationException("The fantasy draft is over");
            if (!league.Fantasy!.Started) throw new InvalidOperationException("The fantasy draft hasn't started yet");
            if (pick.TeamId != teamId) throw new InvalidOperationException("You're not on the clock");
            if (!league.Players.TryGet(playerId, out var p)) throw new InvalidOperationException("No such player");
            var problem = Problem(league, teamId, p);
            if (problem != null) throw new InvalidOperationException(problem);
            Take(league, pick, p);
        }

        private static void Take(League league, FantasyPick pick, Player p)
        {
            p.InFantasyPool = null;
            p.TeamId = pick.TeamId;
            league.Teams[pick.TeamId].Roster.Add(p.Id);
            pick.PlayerId = p.Id;
            league.Fantasy!.Current++;
        }

        private static Player Choose(League league, string teamId)
        {
            var pool = Available(league);
            bool Allowed(Player p) => StrictProblem(league, teamId, p) == null;
            if (league.Fantasy!.Lists != null && league.Fantasy.Lists.TryGet(teamId, out var list))
                foreach (var id in list)
                    if (league.Players.TryGet(id, out var p) && p.InFantasyPool == true && Allowed(p)) return p;
            var best = Js.Sort(pool.Select(p => (Player: p, Value: Value(league, teamId, p))).ToList(), (a, b) => b.Value - a.Value).Select(x => x.Player).FirstOrDefault(Allowed);
            if (best != null) return best;
            // Nothing fits under the cap: the cheapest player at a position still needed.
            var c = Counts(league, league.Teams[teamId]);
            var need = Array.FindIndex(new[] { 2, 1, 0 }, k => c[k] < Need[k] && pool.Any(p => Group(p) == k));
            var candidates = pool.Where(p => need >= 0 ? Group(p) == 2 - need : c[Group(p)] < Max[Group(p)]).ToList();
            return Js.Sort(candidates, (a, b) => (a.Contract?.Salary ?? 0) - (b.Contract?.Salary ?? 0)).FirstOrDefault() ?? pool[0];
        }

        /// <summary>Make picks until a manager is on the clock, or all of them when forced. Returns how many were made.</summary>
        public static int Run(League league, bool force)
        {
            var f = league.Fantasy;
            if (f == null) return 0;
            f.Started = true;
            var made = 0;
            while (OnTheClock(league) is FantasyPick pick && (force || league.Teams[pick.TeamId].Controller.Kind != "human" || f.Auto.Or(pick.TeamId, false)))
            {
                // (Choosing only reads the league: the pool is counted once a pick.)
                Take(league, pick, Memo.Within(() => Choose(league, pick.TeamId)));
                made++;
            }
            return made;
        }

        /// <summary>After the last pick: farm teams, lines, free agents, and on to where the league starts. Returns the stage.</summary>
        internal static string Finish(League league)
        {
            var f = league.Fantasy!;
            foreach (var p in Available(league))
            {
                p.InFantasyPool = null;
                p.TeamId = null;
                p.Contract = null;
            }
            LeagueMaker.StockFarms(league);
            foreach (var t in league.Teams.Values())
            {
                Rosters.EnsureBodies(league, t);
                t.Tactics = Systems.Suggest(Farm.ActiveRoster(league, t).Where(p => p.Pos != "G").ToList());
                t.Lines = Rosters.CoachLines(league, t);
            }
            f.Done = true;
            if (f.Then == "season") return league.Offseason!.Stage = "training-camp";
            LeagueMaker.OpenFreshOffseason(league, f.Then);
            return f.Then;
        }
    }
}
