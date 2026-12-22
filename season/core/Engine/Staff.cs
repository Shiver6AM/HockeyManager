using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// The head coach, head scout and head trainer, rated 40 to 95 (65 is average and changes nothing). They're paid from the
    /// team's budget, not under the cap. The twin of sim-core's staff.ts.
    /// </summary>
    public static class Staff
    {
        public static readonly IReadOnlyList<string> Roles = new[] { "coach", "scout", "trainer" };

        public static string Label(string role) => role == "coach" ? "Head coach" : role == "scout" ? "Head scout" : "Head trainer";

        /// <summary>Candidates for each job, and how many of them are strong.</summary>
        public const int PoolPerRole = 12, PoolStrong = 3;
        public const double StrongMin = 72;

        public static double Salary(double rating)
        {
            var t = Js.Clamp((rating - 40) / 55, 0, 1);
            return Js.Round((500_000 + 4_500_000 * t * t) / 25_000) * 25_000;
        }

        private static StaffMember Someone(Rng rng, string role, double rating, string id)
        {
            var pool = Generator.NamePool(rng);
            var r = Js.Round(Js.Clamp(rating, 40, 95));
            return new StaffMember { Id = id, Name = $"{rng.Pick(pool.First)} {rng.Pick(pool.Last)}", Role = role, Rating = r, Salary = Salary(r), YearsLeft = rng.Int(1, 4) };
        }

        /// <summary>Give every team a staff and fill the job market.</summary>
        public static void Init(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, "staff"));
            var n = 0;
            foreach (var t in league.Teams.Values())
            {
                var staff = new JsMap<StaffMember>();
                foreach (var role in Roles) staff[role] = Someone(rng, role, rng.Normal(65, 10), $"s{++n}");
                t.Staff = staff;
            }
            RefillPool(league, rng);
        }

        /// <summary>Keep the job market stocked, always with a few strong candidates (who cost more).</summary>
        public static void RefillPool(League league, Rng? rng = null)
        {
            rng ??= new Rng(Rng.DeriveSeed(league.Seed, $"staff-pool:{Js.Text(league.Season)}:{Js.Text(league.Day)}:{league.StaffPool?.Count ?? 0}"));
            var pool = league.StaffPool ??= new List<StaffMember>();
            HashSet<string>? used = null;
            var n = 0;
            string NextId()
            {
                used ??= new HashSet<string>(pool.Select(s => s.Id).Concat(league.Teams.Values().SelectMany(t => Roles.Select(r => t.Staff?.Or(r, null!)?.Id ?? ""))));
                string id;
                do id = $"s{Js.Text(league.Season)}-{Js.Text(league.Day)}-{++n}-{Js.Text(rng.Int(0, 1e6))}";
                while (!used.Add(id));
                return id;
            }
            foreach (var role in Roles)
            {
                for (var i = pool.Count(s => s.Role == role && s.Rating >= StrongMin); i < PoolStrong; i++) pool.Add(Someone(rng, role, rng.Int(StrongMin, 90), NextId()));
                while (pool.Count(s => s.Role == role) < PoolPerRole) pool.Add(Someone(rng, role, rng.Normal(62, 11), NextId()));
            }
        }

        private static double Rating(League league, string? teamId, string role)
        {
            if (string.IsNullOrEmpty(teamId) || !league.Teams.TryGet(teamId!, out var team) || team.Staff == null || !team.Staff.TryGet(role, out var s) || s == null || s.Rating == 0) return 65;
            return s.Rating;
        }

        /// <summary>How fast young players grow: 0.92 to 1.1 times.</summary>
        public static double Development(League league, string? teamId) => 1 + (Rating(league, teamId, "coach") - 65) / 30 * 0.1;

        /// <summary>How long injuries last: 1.17 to 0.8 times as long.</summary>
        public static double InjuryLength(League league, string? teamId) => 1 - (Rating(league, teamId, "trainer") - 65) / 30 * 0.2;

        /// <summary>The spread of a team's error in judging players: 6 down to 2 rating points for young ones, half that for the rest.</summary>
        public static double ScoutingError(League league, string teamId, bool young)
        {
            if (teamId == "league") return young ? 4 : 2;
            var error = 6 - (Rating(league, teamId, "scout") - 40) / 55 * 4;
            return young ? error : error / 2;
        }

        public static double Payroll(Team team)
        {
            double sum = 0;
            foreach (var r in Roles) sum += team.Staff?.Or(r, null!)?.Salary ?? 0;
            return sum;
        }

        /// <summary>Hire someone from the market. Whoever had the job is paid half of what was left on his deal (the result) and goes back to it.</summary>
        public static double Hire(League league, Team team, string staffId)
        {
            var hire = league.StaffPool?.Find(s => s.Id == staffId) ?? throw new InvalidOperationException("That person is not available");
            var old = team.Staff?.Or(hire.Role, null!);
            var settlement = old != null ? Js.Round(old.Salary * Math.Max(0, old.YearsLeft - 1) / 2) : 0;
            league.StaffPool = league.StaffPool!.Where(s => s.Id != staffId).ToList();
            if (old != null)
            {
                var back = old.Copy();
                back.YearsLeft = 2;
                league.StaffPool.Add(back);
            }
            var hired = hire.Copy();
            hired.YearsLeft = Math.Max(2, hire.YearsLeft);
            (team.Staff ??= new JsMap<StaffMember>())[hire.Role] = hired;
            if (team.Finances != null) team.Finances.Staff += settlement;
            RefillPool(league);
            return settlement;
        }

        /// <summary>Each summer contracts run down (and are renewed), and AI teams replace weak staff.</summary>
        public static void Summer(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"staff-summer:{Js.Text(league.Season)}"));
            RefillPool(league, rng);
            foreach (var t in league.Teams.Values())
                foreach (var role in Roles)
                {
                    var s = t.Staff?.Or(role, null!);
                    if (s == null) continue;
                    s.YearsLeft -= 1;
                    if (s.YearsLeft <= 0) s.YearsLeft = rng.Int(2, 4);
                    if (t.Controller.Kind != "ai" || !(s.Rating < 58)) continue;
                    var best = Js.Sort(league.StaffPool!.Where(x => x.Role == role).ToList(), (a, b) => b.Rating - a.Rating).FirstOrDefault();
                    if (best != null && best.Rating > s.Rating + 5 && rng.Chance(0.6)) Hire(league, t, best.Id);
                }
        }
    }
}
