using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Something a coach can work on: a rating, or a situational skill (see <see cref="Role"/>).</summary>
    public sealed class Skill
    {
        /// <summary>As it's written in a league document: "shooting", "netFront".</summary>
        public readonly string Name;
        public readonly string Label;
        /// <summary>Who teaches it: "offense", "defense", "skating" or "goaltending".</summary>
        public readonly string Group;
        internal readonly SkaterRating? Skater;
        internal readonly GoalieRating? Goalie;
        public readonly Role? Role;

        internal Skill(string name, string label, string group, SkaterRating? skater = null, GoalieRating? goalie = null, Role? role = null)
        {
            (Name, Label, Group) = (name, label, group);
            (Skater, Goalie, Role) = (skater, goalie, role);
        }

        /// <summary>What a player has it at now.</summary>
        public double Of(Player p)
        {
            if (Role is Role role) return Systems.RoleSkill(p, role);
            if (Skater is SkaterRating s) return p.Skater?[s] ?? 0;
            return p.Skater == null && p.Goalie != null ? p.Goalie[Goalie!.Value] : 0;
        }
    }

    /// <summary>
    /// Skills coaches and in-season training. A team has up to three coaches, each good at one to three groups of skills and
    /// each working with up to five players on a skill apiece, and a goalie coach with up to four goalies. The twin of
    /// sim-core's skills.ts.
    /// </summary>
    public static class Skills
    {
        public const int MaxCoaches = 3, MaxPlayers = 5, MaxGoalies = 4, PoolSize = 15, GoaliePoolSize = 6;
        /// <summary>Rating points a day for an average coach, player and age, far from the ceiling.</summary>
        private const double BasePerDay = 0.025;
        /// <summary>Situational skills are narrower, so work on one moves it a bit faster...</summary>
        private const double RoleFactor = 1.2;
        /// <summary>...up to this far above its natural level.</summary>
        private const double RoleCap = 12;

        /// <summary>Groups skills coaches specialize in (goaltending is the goalie coach's).</summary>
        public static readonly IReadOnlyList<string> Groups = new[] { "offense", "defense", "skating" };

        public static readonly IReadOnlyList<Skill> ForSkaters = new[]
        {
            new Skill("skating", "Skating", "skating", SkaterRating.Skating),
            new Skill("shooting", "Shooting", "offense", SkaterRating.Shooting),
            new Skill("passing", "Passing", "offense", SkaterRating.Passing),
            new Skill("handling", "Puck handling", "offense", SkaterRating.Handling),
            new Skill("offIQ", "Offensive IQ", "offense", SkaterRating.OffIQ),
            new Skill("defIQ", "Defensive IQ", "defense", SkaterRating.DefIQ),
            new Skill("checking", "Checking", "defense", SkaterRating.Checking),
            new Skill("faceoffs", "Faceoffs", "offense", SkaterRating.Faceoffs),
            new Skill("discipline", "Discipline", "defense", SkaterRating.Discipline),
            new Skill("endurance", "Endurance", "skating", SkaterRating.Endurance),
        }.Concat(Enumerable.Range(0, Systems.RoleCount).Select(i => new Skill(Systems.RoleNames[i], Systems.RoleLabels[i],
            (Role)i is Role.PkForward or Role.PkDefense ? "defense" : (Role)i is Role.Forecheck or Role.Transition ? "skating" : "offense", role: (Role)i))).ToArray();

        public static readonly IReadOnlyList<Skill> ForGoalies = new[]
        {
            new Skill("reflexes", "Reflexes", "goaltending", goalie: GoalieRating.Reflexes),
            new Skill("positioning", "Positioning", "goaltending", goalie: GoalieRating.Positioning),
            new Skill("rebounds", "Rebound control", "goaltending", goalie: GoalieRating.Rebounds),
            new Skill("mental", "Mental", "goaltending", goalie: GoalieRating.Mental),
        };

        private static readonly Dictionary<string, Skill> ByName = ForSkaters.Concat(ForGoalies).ToDictionary(s => s.Name);

        public static Skill Named(string name) => ByName[name];

        public static IReadOnlyList<Skill> For(Player p) => p.Goalie != null ? ForGoalies : ForSkaters;

        // ---- Coaches: who they are, what they cost, hiring ----

        /// <summary>Pay for each specialty (more for a better one), and a premium for having several.</summary>
        public static double Salary(SkillsCoach c)
        {
            double per = 0;
            foreach (var g in c.Specialties)
            {
                var t = Js.Clamp((c.Ratings[g] - 55) / 40, 0, 1);
                per = per + 250_000 + 1_100_000 * t * t;
            }
            var premium = 1 + 0.2 * (c.Specialties.Count - 1);
            return Js.Round(per * premium / 25_000) * 25_000;
        }

        private static SkillsCoach Coach(Rng rng, string id, double? level = null)
        {
            var quality = level ?? rng.Normal(0, 1);
            var pool = Generator.NamePool(rng);
            var n = 1 + rng.Weighted(new[] { 0.5, 0.33, 0.17 });
            var specialties = rng.Shuffle(Groups.ToList()).Take(n).ToList();
            var ratings = new JsMap<double>();
            foreach (var g in Groups)
                ratings[g] = specialties.Contains(g) ? Js.Round(Js.Clamp(72 + 7 * quality + rng.Normal(0, 5), 58, 95)) : Js.Round(Js.Clamp(rng.Normal(47, 6), 35, 57));
            ratings["goaltending"] = Js.Round(Js.Clamp(rng.Normal(38, 5), 30, 50));
            var c = new SkillsCoach
            {
                Id = id, Name = $"{rng.Pick(pool.First)} {rng.Pick(pool.Last)}", Ratings = ratings, Specialties = Groups.Where(specialties.Contains).ToList(),
                YearsLeft = rng.Int(1, 3), Auto = true,
            };
            c.Salary = Salary(c);
            return c;
        }

        private static SkillsCoach GoalieCoach(Rng rng, string id, double? level = null)
        {
            var quality = level ?? rng.Normal(0, 1);
            var pool = Generator.NamePool(rng);
            var c = new SkillsCoach { Id = id, Name = $"{rng.Pick(pool.First)} {rng.Pick(pool.Last)}", Specialties = new List<string> { "goaltending" }, Auto = true, Kind = "goalie" };
            c.Ratings["offense"] = 35;
            c.Ratings["defense"] = 40;
            c.Ratings["skating"] = 35;
            c.Ratings["goaltending"] = Js.Round(Js.Clamp(70 + 8 * quality + rng.Normal(0, 4), 52, 96));
            c.YearsLeft = rng.Int(1, 3);
            c.Salary = Salary(c);
            return c;
        }

        /// <summary>Everyone on staff: skills coaches, then the goalie coach.</summary>
        public static List<SkillsCoach> CoachesOf(Team team)
        {
            var all = new List<SkillsCoach>(team.SkillsCoaches ?? new List<SkillsCoach>());
            if (team.GoalieCoach != null) all.Add(team.GoalieCoach);
            return all;
        }

        private static string NextId(League league, Rng rng)
        {
            var used = new HashSet<string>((league.SkillsCoachPool ?? new List<SkillsCoach>()).Concat(league.GoalieCoachPool ?? new List<SkillsCoach>()).Concat(league.Teams.Values().SelectMany(CoachesOf)).Select(c => c.Id));
            string id;
            do id = $"sc{Js.Text(league.Season)}-{Js.Text(rng.Int(0, 1e7))}";
            while (used.Contains(id));
            return id;
        }

        /// <summary>Keep the market stocked, always with a few strong candidates.</summary>
        public static void RefillPool(League league, Rng? rng = null)
        {
            rng ??= new Rng(Rng.DeriveSeed(league.Seed, $"skills-pool:{Js.Text(league.Season)}:{Js.Text(league.Day)}:{league.SkillsCoachPool?.Count ?? 0}"));
            var pool = league.SkillsCoachPool ??= new List<SkillsCoach>();
            for (var i = pool.Count(c => c.Specialties.Any(g => c.Ratings[g] >= 80)); i < 4; i++) pool.Add(Coach(rng, NextId(league, rng), rng.Normal(1.3, 0.4)));
            while (pool.Count < PoolSize) pool.Add(Coach(rng, NextId(league, rng)));
            var goalies = league.GoalieCoachPool ??= new List<SkillsCoach>();
            if (!goalies.Any(c => c.Ratings["goaltending"] >= 80)) goalies.Add(GoalieCoach(rng, NextId(league, rng), 1.4));
            while (goalies.Count < GoaliePoolSize) goalies.Add(GoalieCoach(rng, NextId(league, rng)));
        }

        /// <summary>Teams without skills coaches get one to three, and a goalie coach.</summary>
        public static void Init(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, "skills-coaches"));
            foreach (var t in league.Teams.Values())
            {
                if (t.SkillsCoaches != null) continue;
                var n = 1 + rng.Weighted(new[] { 0.3, 0.45, 0.25 });
                var coaches = new List<SkillsCoach>();
                for (var i = 0; i < n; i++) coaches.Add(Coach(rng, NextId(league, rng)));
                t.SkillsCoaches = coaches;
            }
            var other = new Rng(Rng.DeriveSeed(league.Seed, "goalie-coaches"));
            foreach (var t in league.Teams.Values()) t.GoalieCoach ??= GoalieCoach(other, NextId(league, other));
            RefillPool(league, rng);
        }

        public static double Payroll(Team team)
        {
            double sum = 0;
            foreach (var c in CoachesOf(team)) sum += c.Salary;
            return sum;
        }

        public static SkillsCoach Hire(League league, Team team, string coachId)
        {
            // A new goalie coach takes the old one's place (who's paid a settlement).
            var goalie = league.GoalieCoachPool?.Find(x => x.Id == coachId);
            if (goalie != null)
            {
                if (team.GoalieCoach != null) Release(league, team, team.GoalieCoach.Id);
                league.GoalieCoachPool = league.GoalieCoachPool!.Where(x => x.Id != coachId).ToList();
                team.GoalieCoach = Fresh(goalie, Math.Max(2, goalie.YearsLeft));
                RefillPool(league);
                return team.GoalieCoach;
            }
            var coaches = team.SkillsCoaches ??= new List<SkillsCoach>();
            if (coaches.Count >= MaxCoaches) throw new InvalidOperationException($"You already have {MaxCoaches} skills coaches. Let one go first.");
            var c = league.SkillsCoachPool?.Find(x => x.Id == coachId) ?? throw new InvalidOperationException("That coach is not available");
            league.SkillsCoachPool = league.SkillsCoachPool!.Where(x => x.Id != coachId).ToList();
            var hired = Fresh(c, Math.Max(2, c.YearsLeft));
            coaches.Add(hired);
            RefillPool(league);
            return hired;
        }

        private static SkillsCoach Fresh(SkillsCoach c, double years)
        {
            var copy = c.Copy();
            (copy.YearsLeft, copy.Auto, copy.Assignments) = (years, true, new List<CoachAssignment>());
            return copy;
        }

        /// <summary>Let a coach go. Half of what was left on his deal is paid as a settlement (the result).</summary>
        public static double Release(League league, Team team, string coachId)
        {
            var c = CoachesOf(team).Find(x => x.Id == coachId) ?? throw new InvalidOperationException("Not one of your coaches");
            if (c.Kind == "goalie") team.GoalieCoach = null;
            else team.SkillsCoaches = team.SkillsCoaches!.Where(x => x.Id != coachId).ToList();
            var settlement = Js.Round(c.Salary * Math.Max(0, c.YearsLeft - 1) / 2);
            if (team.Finances != null) team.Finances.Staff += settlement;
            (c.Kind == "goalie" ? league.GoalieCoachPool ??= new List<SkillsCoach>() : league.SkillsCoachPool ??= new List<SkillsCoach>()).Add(Fresh(c, 2));
            return settlement;
        }

        public static void SetPlan(League league, Team team, string coachId, bool auto, List<CoachAssignment> assignments)
        {
            var c = CoachesOf(team).Find(x => x.Id == coachId) ?? throw new InvalidOperationException("Not one of your coaches");
            var max = c.Kind == "goalie" ? MaxGoalies : MaxPlayers;
            if (assignments.Count > max) throw new InvalidOperationException($"A coach can work with at most {max} players");
            if (assignments.Select(a => a.PlayerId).Distinct().Count() != assignments.Count) throw new InvalidOperationException("A player is listed twice for this coach");
            foreach (var a in assignments)
            {
                if (!league.Players.TryGet(a.PlayerId, out var p) || p.TeamId != team.Id) throw new InvalidOperationException("Coaches can only work with players on your roster");
                if (c.Kind == "goalie" && p.Pos != "G") throw new InvalidOperationException("A goalie coach works with goalies");
                if (a.Skill != "auto" && !For(p).Any(s => s.Name == a.Skill)) throw new InvalidOperationException($"{p.LastName} can't work on that skill");
                var other = CoachesOf(team).Find(x => x.Id != coachId && !x.Auto && x.Assignments.Any(y => y.PlayerId == a.PlayerId));
                if (other != null) throw new InvalidOperationException($"{p.FirstName} {p.LastName} is already working with {other.Name}");
            }
            c.Auto = auto;
            c.Assignments = assignments.Select(a => a.Copy()).ToList();
        }

        /// <summary>Each summer contracts run down (and are renewed), and AI teams fill empty chairs.</summary>
        public static void Summer(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"skills-summer:{Js.Text(league.Season)}"));
            RefillPool(league, rng);
            foreach (var t in league.Teams.Values())
            {
                foreach (var c in CoachesOf(t))
                {
                    c.YearsLeft -= 1;
                    if (c.YearsLeft <= 0) c.YearsLeft = rng.Int(1, 3);
                }
                if (t.Controller.Kind != "ai" || (t.SkillsCoaches?.Count ?? 0) >= 2 || !rng.Chance(0.5)) continue;
                var byPay = Js.Sort(league.SkillsCoachPool!.ToList(), (a, b) => b.Salary - a.Salary);
                var i = (int)rng.Int(3, 8);
                if (i < byPay.Count) Hire(league, t, byPay[i].Id);
            }
        }

        // ---- Coachability and training ----

        /// <summary>
        /// How much he gets out of coaching, 1 to 99 (50 is typical). Players get more coachable as they mature; a gifted
        /// kid may think he has nothing to learn, and usually grows out of it by 28. His temperament comes from his id.
        /// </summary>
        public static double Coachability(Player p, double? season = null)
        {
            if (p.Coachability != null) return p.Coachability.Value;
            var rng = new Rng(Rng.DeriveSeed(0xc0ac4, $"coachability:{p.Id}"));
            var level = Js.Clamp(rng.Normal(57, 11), 30, 95);
            var ego = rng.Chance(0.55) ? 14 + rng.Next() * 20 : rng.Next() * 6;
            if (season == null) return Js.Round(level);
            var a = Ratings.Age(p, season.Value);
            var maturity = Js.Clamp(a - 20, 0, 8) * 0.75;
            // A star: rated well above the usual, or with a high ceiling.
            var star = Js.Clamp(Math.Max((Ratings.Overall(p) - 74) / 10, (p.Hidden.Potential - 80) / 10), 0, 1);
            var youth = Js.Clamp((28 - a) / 8, 0, 1);
            return Js.Round(Js.Clamp(level + maturity - ego * star * youth, 5, 99));
        }

        public static string CoachabilityLabel(double c) => c >= 80 ? "Very coachable" : c >= 62 ? "Coachable" : c >= 40 ? "Average" : c >= 22 ? "Stubborn" : "Hard to coach";

        /// <summary>Rating points a day this coach adds to this player's skill.</summary>
        public static double Rate(League league, SkillsCoach coach, Player p, Skill s) => Rate(league, coach, p, s, Coachability(p, league.Season));

        private static double Rate(League league, SkillsCoach coach, Player p, Skill s, double coachability)
        {
            var coachF = 0.55 + 0.9 * Js.Clamp((coach.Ratings.Or(s.Group, 35) - 35) / 60, 0, 1);
            var learnF = 0.5 + 0.9 * (coachability / 100);
            var a = Ratings.Age(p, league.Season);
            var ageF = a <= 21 ? 1.25 : a <= 24 ? 1.12 : a <= 27 ? 1 : a <= 30 ? 0.8 : a <= 33 ? 0.62 : 0.45;
            var room = Js.Clamp((97 - s.Of(p)) / 35, 0.12, 1);
            var rate = BasePerDay * coachF * learnF * ageF * room * Sliders.Get(league, "coaching");
            if (s.Role == null) return rate;
            return (p.RoleTraining?.Or(s.Name, 0) ?? 0) >= RoleCap ? 0 : rate * RoleFactor;
        }

        private static (Skill, double)[] Weigh((SkaterRating, double)[] weights) => weights.Select(w => (ForSkaters[(int)w.Item1], w.Item2)).ToArray();
        private static readonly (Skill Skill, double Weight)[] ForwardWeights = Weigh(Ratings.Forward), CenterWeights = Weigh(Ratings.Center), DefenseWeights = Weigh(Ratings.Defense),
            GoalieWeights = { (ForGoalies[0], 0.35), (ForGoalies[1], 0.35), (ForGoalies[2], 0.15), (ForGoalies[3], 0.15) };

        /// <summary>The coach's pick for a player: the skill he's weakest at that counts for his position and that this coach teaches.</summary>
        public static Skill? AutoSkill(League league, SkillsCoach coach, Player p)
        {
            var weights = p.Pos == "G" ? GoalieWeights : p.Pos == "D" ? DefenseWeights : p.Pos == "C" ? CenterWeights : ForwardWeights;
            double sum = 0, total = 0;
            foreach (var (s, w) in weights)
            {
                sum += s.Of(p) * w;
                total += w;
            }
            var average = sum / total;
            var coachability = Coachability(p, league.Season);
            Skill? best = null;
            var most = double.NegativeInfinity;
            foreach (var (s, w) in weights)
            {
                if (!coach.Specialties.Contains(s.Group)) continue;
                var weakness = average - s.Of(p) + 6;
                var v = w * Math.Max(0.5, weakness) * Rate(league, coach, p, s, coachability);
                if (!(v > most)) continue;
                (best, most) = (s, v);
            }
            return best;
        }

        /// <summary>The players a coach on auto would take: the ones who'd gain the most.</summary>
        public static List<string> AutoPlayers(League league, Team team, SkillsCoach coach, HashSet<string> taken)
        {
            var goalies = coach.Kind == "goalie";
            var scored = new List<(string Id, double Score)>();
            foreach (var id in team.Roster)
            {
                if (!league.Players.TryGet(id, out var p) || taken.Contains(id) || p.Injury != null || p.Pos == "G" != goalies) continue;
                var s = AutoSkill(league, coach, p);
                var score = s != null ? Rate(league, coach, p, s) * (1 + Math.Max(0, Ratings.Overall(p) - 60) / 40) : 0;
                if (score > 0) scored.Add((id, score));
            }
            return Js.Sort(scored, (a, b) => b.Score - a.Score).Take(goalies ? MaxGoalies : MaxPlayers).Select(x => x.Id).ToList();
        }

        /// <summary>
        /// What a plan is made for: coaches look at theirs again every week, and when the roster or their assignments change.
        /// </summary>
        private static double PlanKey(League league, Team team) => Rng.DeriveSeed(0, $"{Js.Text(league.Season)}:{Js.Text(Math.Floor(league.Day / 7))}:{string.Join(",", team.Roster)}:"
            + string.Join("|", CoachesOf(team).Select(c => $"{c.Id}{(c.Auto ? 'a' : 'm')}{string.Concat(c.Assignments.Select(a => a.PlayerId + a.Skill))}")));

        /// <summary>Who works with whom on what today. It changes nothing: <see cref="TrainingDay"/> keeps the plan in the league.</summary>
        public static IReadOnlyList<(SkillsCoach Coach, Player Player, Skill Skill)> PlanFor(League league, Team team) => PlanFor(league, team, PlanKey(league, team));

        private static List<(SkillsCoach Coach, Player Player, Skill Skill)> PlanFor(League league, Team team, double key)
        {
            var coaches = CoachesOf(team);
            if (team.Practice?.Key == key)
            {
                var kept = new List<(SkillsCoach, Player, Skill)>();
                foreach (var line in team.Practice.Work)
                {
                    var words = line.Split(' ');
                    var coach = coaches.Find(c => c.Id == words[0]);
                    if (coach == null || !league.Players.TryGet(words[1], out var player)) break;
                    kept.Add((coach, player, Named(words[2])));
                }
                if (kept.Count == team.Practice.Work.Count) return kept;
            }

            var plan = new List<(SkillsCoach, Player, Skill)>();
            var taken = new HashSet<string>();
            // Manual assignments get their players first.
            foreach (var c in coaches)
            {
                if (c.Auto) continue;
                foreach (var a in c.Assignments)
                {
                    if (!league.Players.TryGet(a.PlayerId, out var p) || p.TeamId != team.Id || taken.Contains(p.Id)) continue;
                    var skill = a.Skill == "auto" ? AutoSkill(league, c, p) : Named(a.Skill);
                    if (skill == null) continue;
                    taken.Add(p.Id);
                    plan.Add((c, p, skill));
                }
            }
            foreach (var c in coaches)
            {
                if (!c.Auto) continue;
                foreach (var id in AutoPlayers(league, team, c, taken))
                {
                    var p = league.Players[id];
                    var skill = AutoSkill(league, c, p);
                    if (skill == null) continue;
                    taken.Add(id);
                    plan.Add((c, p, skill));
                }
            }
            return plan;
        }

        private static void Raise(League league, Player p, Skill s)
        {
            var before = Ratings.Overall(p);
            if (s.Role != null)
            {
                var trained = p.RoleTraining ??= new JsMap<double>();
                trained[s.Name] = trained.Or(s.Name, 0) + 1;
            }
            else if (p.Skater != null) p.Skater[s.Skater!.Value] = Math.Min(99, p.Skater[s.Skater.Value] + 1);
            else p.Goalie![s.Goalie!.Value] = Math.Min(99, p.Goalie[s.Goalie.Value] + 1);
            var after = Ratings.Overall(p);
            // Real improvement raises his ceiling too.
            if (after > before) p.Hidden.Potential = Math.Min(99, Math.Max(after, p.Hidden.Potential + (after - before)));
            var log = p.TrainingLog ??= new PlayerTrainingLog { Season = league.Season };
            if (log.Season != league.Season) (log.Season, log.Gains) = (league.Season, new JsMap<double>());
            log.Gains[s.Name] = log.Gains.Or(s.Name, 0) + 1;
        }

        /// <summary>One day of practice for every team.</summary>
        public static void TrainingDay(League league)
        {
            foreach (var t in league.Teams.Values())
            {
                var key = PlanKey(league, t);
                var plan = PlanFor(league, t, key);
                if (t.Practice?.Key != key) t.Practice = new TeamPractice { Key = key, Work = plan.Select(x => $"{x.Coach.Id} {x.Player.Id} {x.Skill.Name}").ToList() };
                foreach (var (coach, player, skill) in plan)
                {
                    var progress = player.TrainingProgress ??= new JsMap<double>();
                    var now = progress.Or(skill.Name, 0) + Rate(league, coach, player, skill);
                    while (now >= 1)
                    {
                        now -= 1;
                        if (skill.Of(player) >= 99)
                        {
                            now = 0;
                            break;
                        }
                        Raise(league, player, skill);
                    }
                    progress[skill.Name] = now;
                }
            }
        }

        /// <summary>What he'd gain in a whole season at today's rate.</summary>
        public static double SeasonGain(League league, SkillsCoach coach, Player p, Skill s) => Js.Round(Rate(league, coach, p, s) * 190 * 10) / 10;
    }
}
