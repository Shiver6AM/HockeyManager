using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Amateur scouting. Scouts are sent to regions (or after particular prospects), and every day there adds to what the team
    /// knows of next summer's draft class. One scout's read of a region only goes so far, so knowing one well takes two.
    /// The twin of sim-core's scouting.ts.
    /// </summary>
    public static class Scouting
    {
        public const int MaxScouts = 8, PoolSize = 12, MaxTargets = 10, MaxLegs = 12;
        /// <summary>Points for about 63% of the way to a scout's own ceiling.</summary>
        private const double K = 190;
        /// <summary>The most one scout can learn of a region, from the worst to the best, and of prospects he follows.</summary>
        private const double CeilingLow = 0.45, CeilingHigh = 0.8, TargetCeiling = 0.8;
        /// <summary>Error in a projection with no knowledge and with full knowledge.</summary>
        private const double MaxError = 13, MinError = 2;
        /// <summary>Below this confidence no projection is shown.</summary>
        public const double ShowAt = 0.08;
        private const double TargetFocus = 15;

        private static InvalidOperationException Refuse(string why) => new InvalidOperationException(why);

        public static double Salary(double skill)
        {
            var t = Js.Clamp((skill - 40) / 55, 0, 1);
            return Js.Round((150_000 + 1_050_000 * t * t) / 25_000) * 25_000;
        }

        private static string GroupOf(string region) => region switch
        {
            "west" or "ontario" or "quebec" => "chl",
            "usa" => "usa",
            "sweden" or "finland" => "nordic",
            _ => "east",
        };

        /// <summary>How close two regions are for a scout who knows one of them.</summary>
        public static double Affinity(string a, string b)
        {
            if (a == b) return 0;
            string ga = GroupOf(a), gb = GroupOf(b);
            if (ga == gb) return 1;
            bool Pair(string x, string y) => ga == x && gb == y || ga == y && gb == x;
            // Neighbours: North America, or Europe.
            return Pair("chl", "usa") || Pair("east", "nordic") ? 0.4 : 0.06;
        }

        private static string[]? HomeOf(string nationality) => nationality switch
        {
            "CAN" => new[] { "ontario", "west", "quebec" },
            "USA" => new[] { "usa" },
            "SWE" => new[] { "sweden" },
            "FIN" => new[] { "finland" },
            "RUS" => new[] { "russia" },
            "CZE" or "SVK" or "GER" => new[] { "central" },
            _ => null,
        };

        private static readonly string[] RegionIds = MinorLeague.Regions.Select(r => r.Id).ToArray();

        private static Scout Someone(Rng rng, string id)
        {
            var pool = Generator.NamePool(rng);
            // He knows no region well (a generalist), or one, two or three.
            var n = rng.Weighted(new[] { 0.22, 0.43, 0.25, 0.1 });
            var expert = new List<string>();
            double Near(string r) => expert.Max(e => Affinity(e, r));
            if (n > 0)
            {
                var home = HomeOf(pool.Nationality);
                expert.Add(home != null && rng.Chance(0.75) ? rng.Pick(home) : rng.Pick(RegionIds));
                while (expert.Count < n)
                {
                    var left = RegionIds.Where(r => !expert.Contains(r)).ToList();
                    expert.Add(left[rng.Weighted(left.Select(Near).ToList())]);
                }
            }
            var familiarity = new JsMap<double>();
            foreach (var r in RegionIds)
                familiarity[r] = expert.Contains(r) ? rng.Int(72, 95) : Js.Round(Js.Clamp(rng.Normal(expert.Count > 0 ? 26 + 22 * Near(r) : 44, 10), 5, 68));
            var skill = Js.Round(Js.Clamp(rng.Normal(64, 11), 40, 95));
            return new Scout { Id = id, Name = $"{rng.Pick(pool.First)} {rng.Pick(pool.Last)}", Skill = skill, Familiarity = familiarity, Salary = Salary(skill), YearsLeft = rng.Int(1, 4), Assignment = "auto" };
        }

        private static string NextId(League league, Rng rng)
        {
            var used = new HashSet<string>((league.ScoutPool ?? new List<Scout>()).Concat(league.Teams.Values().SelectMany(t => t.Scouts ?? new List<Scout>())).Select(s => s.Id));
            string id;
            do id = $"sc-{Js.Text(league.Season)}-{Js.Text(rng.Int(0, 1e7))}";
            while (used.Contains(id));
            return id;
        }

        public static void RefillPool(League league, Rng? rng = null)
        {
            rng ??= new Rng(Rng.DeriveSeed(league.Seed, $"scout-pool:{Js.Text(league.Season)}:{Js.Text(league.Day)}:{league.ScoutPool?.Count ?? 0}"));
            var pool = league.ScoutPool ??= new List<Scout>();
            while (pool.Count < PoolSize) pool.Add(Someone(rng, NextId(league, rng)));
        }

        /// <summary>Every team starts with two or three scouts.</summary>
        public static void Init(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, "scouts"));
            foreach (var t in league.Teams.Values())
            {
                if (t.Scouts != null) continue;
                var n = rng.Int(2, 3);
                var scouts = new List<Scout>();
                for (var i = 0; i < n; i++) scouts.Add(Someone(rng, NextId(league, rng)));
                t.Scouts = scouts;
            }
            RefillPool(league, rng);
        }

        public static double Payroll(Team t)
        {
            double sum = 0;
            foreach (var s in t.Scouts ?? new List<Scout>()) sum += s.Salary;
            return sum;
        }

        private static Scout Find(Team team, string scoutId) => team.Scouts?.Find(x => x.Id == scoutId) ?? throw Refuse("Not one of your scouts");

        public static Scout Hire(League league, Team team, string scoutId)
        {
            var scouts = team.Scouts ??= new List<Scout>();
            if (scouts.Count >= MaxScouts) throw Refuse($"You already have {MaxScouts} scouts. Let one go first.");
            var s = league.ScoutPool?.Find(x => x.Id == scoutId) ?? throw Refuse("That scout is not available");
            league.ScoutPool = league.ScoutPool!.Where(x => x.Id != scoutId).ToList();
            var hired = s.Copy();
            (hired.Assignment, hired.YearsLeft) = ("auto", Math.Max(2, s.YearsLeft));
            scouts.Add(hired);
            RefillPool(league);
            return hired;
        }

        /// <summary>Let a scout go. Half of what was left on his deal is paid as a settlement (the result).</summary>
        public static double Release(League league, Team team, string scoutId)
        {
            var s = Find(team, scoutId);
            team.Scouts = team.Scouts!.Where(x => x.Id != scoutId).ToList();
            var settlement = Js.Round(s.Salary * Math.Max(0, s.YearsLeft - 1) / 2);
            if (team.Finances != null) team.Finances.Staff += settlement;
            var back = s.Copy();
            (back.Assignment, back.YearsLeft) = ("auto", 2);
            (league.ScoutPool ??= new List<Scout>()).Add(back);
            return settlement;
        }

        /// <summary>Send a scout to a region, or "auto" to let the head scout decide.</summary>
        public static void Assign(Team team, string scoutId, string region)
        {
            var s = Find(team, scoutId);
            (s.Assignment, s.Targets, s.Plan) = (region, null, null);
        }

        private static ScoutTargets CheckTargets(League league, string leagueName, List<string> ids)
        {
            var unique = ids.Distinct().ToList();
            if (unique.Count == 0) throw Refuse("Pick at least one prospect");
            if (unique.Count > MaxTargets) throw Refuse($"A scout can follow at most {MaxTargets} prospects");
            foreach (var id in unique)
            {
                if (!league.Players.TryGet(id, out var p) || !IsDraftClass(p)) throw Refuse("Scouts can only follow draft-eligible prospects");
                var lg = MinorLeague.Of(league, p).League;
                if (lg != leagueName && MinorLeague.Find(lg)?.Name != leagueName) throw Refuse($"All of them have to play in the {leagueName}");
            }
            return new ScoutTargets { League = leagueName, Ids = unique };
        }

        /// <summary>Send a scout to follow particular draft-eligible prospects, all in one league.</summary>
        public static void AssignTargets(League league, Team team, string scoutId, string leagueName, List<string> ids)
        {
            var s = Find(team, scoutId);
            (s.Targets, s.Assignment, s.Plan) = (CheckTargets(league, leagueName, ids), "players", null);
        }

        // ---- Schedules ----

        /// <summary>
        /// What a new schedule covers: from today to the end of the regular season, or all of next season when it's made in
        /// the summer. Null during the play-offs.
        /// </summary>
        public static (double Season, double StartDay, double Weeks, bool NextSeason)? PlanWindow(League league)
        {
            var last = HockeyGM.Season.GameDay.LastDay(league);
            if (last == 0) last = 181;
            if (league.Phase == "regular-season") return (league.Season, league.Day, Math.Max(1, Math.Ceiling((last + 1 - league.Day) / 7)), false);
            if (league.Phase == "offseason") return (league.Season + 1, 0, Math.Ceiling((last + 1) / 7), true);
            return null;
        }

        /// <summary>Give a scout a list of assignments to do one after another, each some weeks long.</summary>
        public static void SetPlan(League league, Team team, string scoutId, List<ScoutLeg> legs)
        {
            var s = Find(team, scoutId);
            if (!(PlanWindow(league) is { } w)) throw Refuse("The regular season is over. Scouts keep their current assignment until the draft.");
            if (legs.Count == 0) throw Refuse("Add at least one assignment");
            if (legs.Count > MaxLegs) throw Refuse($"At most {MaxLegs} assignments");
            double total = 0;
            foreach (var l in legs) total += l.Weeks;
            foreach (var l in legs)
                if (Math.Floor(l.Weeks) != l.Weeks || l.Weeks < 1) throw Refuse("Each assignment lasts at least a week");
            if (total > w.Weeks) throw Refuse($"That's {Js.Text(total)} weeks; there {(w.Weeks == 1 ? "is 1 week" : $"are {Js.Text(w.Weeks)} weeks")} left in the {(w.NextSeason ? "next " : "")}season");
            var clean = new List<ScoutLeg>();
            foreach (var l in legs)
            {
                if (l.Assignment == "players")
                {
                    if (w.NextSeason) throw Refuse("Next season's draft class isn't known yet: plan regions for now");
                    if (l.Targets == null) throw Refuse("Choose the prospects to follow");
                    clean.Add(new ScoutLeg { Weeks = l.Weeks, Assignment = "players", Targets = CheckTargets(league, l.Targets.League, l.Targets.Ids) });
                    continue;
                }
                if (l.Assignment != "auto" && !RegionIds.Contains(l.Assignment)) throw Refuse("Unknown region");
                clean.Add(new ScoutLeg { Weeks = l.Weeks, Assignment = l.Assignment });
            }
            s.Plan = new ScoutPlan { Season = w.Season, StartDay = w.StartDay, Legs = clean };
            if (!w.NextSeason) ApplyPlan(league, s);
        }

        /// <summary>Clear a scout's schedule. He carries on with what he's doing.</summary>
        public static void ClearPlan(Team team, string scoutId) => Find(team, scoutId).Plan = null;

        /// <summary>Which part of his schedule a scout is on. The last one carries on after it runs out.</summary>
        public static (int Index, ScoutLeg Leg)? CurrentLeg(League league, Scout s)
        {
            var plan = s.Plan;
            if (plan == null || plan.Season != league.Season || league.Phase == "offseason") return null;
            var day = plan.StartDay;
            for (var i = 0; i < plan.Legs.Count; i++)
            {
                day += plan.Legs[i].Weeks * 7;
                if (league.Day < day) return (i, plan.Legs[i]);
            }
            return (plan.Legs.Count - 1, plan.Legs[^1]);
        }

        private static void ApplyPlan(League league, Scout s)
        {
            if (!(CurrentLeg(league, s) is { } now)) return;
            s.Assignment = now.Leg.Assignment;
            s.Targets = now.Leg.Assignment == "players" ? now.Leg.Targets : null;
        }

        /// <summary>Move every scout with a schedule on to today's part of it.</summary>
        public static void ApplyPlans(League league)
        {
            foreach (var t in league.Teams.Values())
                foreach (var s in t.Scouts ?? new List<Scout>()) ApplyPlan(league, s);
        }

        // ---- On the road ----

        /// <summary>The prospects a scout is following who can still be drafted.</summary>
        public static List<Player> Targets(League league, Scout s)
        {
            var found = new List<Player>();
            if (s.Assignment != "players" || s.Targets == null) return found;
            foreach (var id in s.Targets.Ids)
                if (league.Players.TryGet(id, out var p) && IsDraftClass(p)) found.Add(p);
            return found;
        }

        /// <summary>
        /// Where each scout is today. The ones left to the head scout go where they know best among regions nobody else on
        /// staff covers, and move on once a region is well known.
        /// </summary>
        public static List<(Scout Scout, string Region)> Regions(League league, Team team)
        {
            var where = new List<(Scout, string)>();
            var scouts = team.Scouts ?? new List<Scout>();
            var covered = new HashSet<string>(scouts.Where(s => s.Assignment != "auto" && s.Assignment != "players").Select(s => s.Assignment));
            foreach (var s in scouts)
            {
                if (s.Assignment == "players") continue;
                if (s.Assignment != "auto")
                {
                    where.Add((s, s.Assignment));
                    continue;
                }
                string? region = null;
                var most = double.NegativeInfinity;
                foreach (var r in RegionIds)
                {
                    if (covered.Contains(r)) continue;
                    var score = s.Familiarity[r] - 120 * RegionConfidence(league, team.Id, r);
                    if (!(score > most)) continue;
                    (region, most) = (r, score);
                }
                region ??= RegionIds[0];
                covered.Add(region);
                where.Add((s, region));
            }
            return where;
        }

        /// <summary>Knowledge a scout adds in a day in a region.</summary>
        public static double Rate(Team team, Scout s, string region) =>
            (0.6 + s.Skill / 100) * (0.45 + s.Familiarity[region] / 100) * (0.9 + ((team.Staff?.Or("scout", null!)?.Rating ?? 65) - 65) / 300);

        /// <summary>One day on the road for every team's scouts (regular season and play-offs).</summary>
        public static void Day(League league)
        {
            foreach (var t in league.Teams.Values())
            {
                var scouts = t.Scouts ?? new List<Scout>();
                foreach (var s in scouts) ApplyPlan(league, s);
                var all = league.Scouting ??= new JsMap<TeamScouting>();
                if (!all.TryGet(t.Id, out var st) || st.Season != league.Season) all[t.Id] = st = new TeamScouting { Season = league.Season };
                foreach (var (scout, region) in Regions(league, t))
                {
                    var rate = Rate(t, scout, region);
                    st.Points[region] = st.Points.Or(region, 0) + rate;
                    var byScout = st.ByScout ??= new JsMap<TeamScoutingByScoutItem>();
                    if (!byScout.TryGet(scout.Id, out var mine)) byScout[scout.Id] = mine = new TeamScoutingByScoutItem();
                    mine.Skill = scout.Skill;
                    mine.Points[region] = mine.Points.Or(region, 0) + rate;
                }
                foreach (var scout in scouts)
                {
                    var targets = Targets(league, scout);
                    if (targets.Count == 0) continue;
                    var pp = st.PlayerPoints ??= new JsMap<double>();
                    foreach (var p in targets) pp[p.Id] = pp.Or(p.Id, 0) + Rate(t, scout, RegionOf(league, p)) * TargetFocus / targets.Count;
                }
            }
        }

        // ---- What it's worth ----

        /// <summary>The most one scout of this skill can learn about a region.</summary>
        public static double Ceiling(double skill) => CeilingLow + (CeilingHigh - CeilingLow) * Js.Clamp((skill - 40) / 55, 0, 1);

        /// <summary>One scout's read of a region: how far he's got toward his own ceiling.</summary>
        public static double Read(double skill, double points) => Ceiling(skill) * (1 - JsMath.Exp(-points / K));

        /// <summary>What the reads leave unknown together: each catches some of what the others miss.</summary>
        private static double Missed(TeamScouting st, string region)
        {
            double missed = 1;
            if (st.ByScout == null)
            {
                var points = st.Points.Or(region, 0);
                return points != 0 ? missed * (1 - Read(70, points)) : missed;
            }
            foreach (var x in st.ByScout.Values())
            {
                var points = x.Points.Or(region, 0);
                if (points != 0) missed *= 1 - Read(x.Skill, points);
            }
            return missed;
        }

        /// <summary>0 to 1: how well a team knows this season's players in a region.</summary>
        public static double RegionConfidence(League league, string teamId, string region)
        {
            if (league.Scouting == null || !league.Scouting.TryGet(teamId, out var st) || st.Season != league.Season) return 0;
            return 1 - Missed(st, region);
        }

        /// <summary>Each scout who's been to a region this season, and how much he knows of it, best first.</summary>
        public static List<(string ScoutId, double Read)> RegionReads(League league, string teamId, string region)
        {
            if (league.Scouting == null || !league.Scouting.TryGet(teamId, out var st) || st.Season != league.Season || st.ByScout == null) return new List<(string, double)>();
            return Js.Sort(st.ByScout.Entries().Where(x => x.Value.Points.Or(region, 0) != 0).Select(x => (x.Key, Read(x.Value.Skill, x.Value.Points[region]))).ToList(), (a, b) => b.Item2 - a.Item2);
        }

        public static bool IsDraftClass(Player p) => p.DraftClass != null && string.IsNullOrEmpty(p.ProspectOf) && string.IsNullOrEmpty(p.TeamId);

        /// <summary>Which region's scouts see him (professional leagues count as the United States).</summary>
        public static string RegionOf(League league, Player p)
        {
            var r = MinorLeague.RegionOf(MinorLeague.Of(league, p).League);
            return r == "pro" ? "usa" : r;
        }

        /// <summary>0 to 1: a team's confidence in its read of a draft-eligible player (1 for everyone else).</summary>
        public static double Confidence(League league, string teamId, Player p)
        {
            if (!IsDraftClass(p)) return 1;
            if (teamId == "league") return 0.5;
            // (In the summer the class is judged on what was seen of it.)
            if (league.Scouting == null || !league.Scouting.TryGet(teamId, out var st)) return 0;
            var points = st.PlayerPoints?.Or(p.Id, 0) ?? 0;
            var focused = points != 0 ? TargetCeiling * (1 - JsMath.Exp(-points / K)) : 0;
            return 1 - Missed(st, RegionOf(league, p)) * (1 - focused);
        }

        /// <summary>The spread of a team's error on a draft-eligible player.</summary>
        public static double DraftError(League league, string teamId, Player p) => MinError + (MaxError - MinError) * (1 - Confidence(league, teamId, p));

        /// <summary>Each summer a few of the scouts looking for work are replaced, contracts run down (and are renewed), and AI teams keep at least three.</summary>
        public static void Summer(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"scouts-summer:{Js.Text(league.Season)}"));
            var pool = league.ScoutPool ??= new List<Scout>();
            var leaving = Math.Min(pool.Count, rng.Int(3, 5));
            for (var i = 0; i < leaving; i++) pool.RemoveAt((int)rng.Int(0, pool.Count - 1));
            RefillPool(league, rng);
            foreach (var t in league.Teams.Values())
            {
                foreach (var s in t.Scouts ?? new List<Scout>())
                {
                    s.YearsLeft -= 1;
                    if (s.YearsLeft <= 0) s.YearsLeft = rng.Int(1, 3);
                    // Last year's prospects have been drafted: back on the road.
                    if (s.Assignment == "players") (s.Assignment, s.Targets) = ("auto", null);
                    // Last season's schedule is done. One made in the summer for the new season stands.
                    if (s.Plan != null && s.Plan.Season <= league.Season) s.Plan = null;
                    else if (s.Plan != null) s.Assignment = s.Plan.Legs[0].Assignment;
                }
                if (t.Controller.Kind != "ai" || (t.Scouts?.Count ?? 0) >= 3) continue;
                var best = Js.Sort(league.ScoutPool!.ToList(), (a, b) => b.Skill - a.Skill);
                var pick = (int)rng.Int(0, 5);
                if (pick < best.Count) Hire(league, t, best[pick].Id);
            }
        }
    }
}
