using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Somebody on a team's staff, or who could be, or a job nobody has.</summary>
    public sealed class StaffRow
    {
        /// <summary>Empty for a job nobody has.</summary>
        public string Id = "";
        /// <summary>"coach", "trainer", "skills", "goalie", "head-scout" or "scout".</summary>
        public string Kind = "";
        public string Name = "", Job = "", Note = "";
        public double Rating, Salary, Years;
        /// <summary>What letting him go costs: half of what's left on his deal after this season.</summary>
        public double Settlement;

        private static double Owed(double salary, double years) => Js.Round(salary * Math.Max(0, years - 1) / 2);
        private static string Signed(double x) => $"{Js.Text(Js.Round(Math.Abs(x) * 100))}% {(x >= 0 ? "faster" : "slower")}";

        internal static StaffRow Of(StaffMember s) => new StaffRow
        {
            Id = s.Id, Kind = KindOf(s.Role), Name = s.Name, Job = Staff.Label(s.Role), Rating = s.Rating, Salary = s.Salary, Years = s.YearsLeft, Settlement = Owed(s.Salary, s.YearsLeft),
            // (What Staff.Development, InjuryLength and ScoutingError make of a rating.)
            Note = s.Role switch
            {
                "coach" => $"Young players develop {Signed((s.Rating - 65) / 30 * 0.1)} than average",
                "trainer" => (s.Rating - 65) / 30 * 0.2 is var cut && cut >= 0 ? $"Injuries are {Js.Text(Js.Round(cut * 100))}% shorter" : $"Injuries are {Js.Text(Js.Round(-cut * 100))}% longer",
                _ => $"Reads potential to within {(6 - (s.Rating - 40) / 55 * 4).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} points",
            },
        };

        internal static string KindOf(string role) => role == "scout" ? "head-scout" : role;

        internal static StaffRow Of(SkillsCoach c, int players = -1) => new StaffRow
        {
            Id = c.Id, Kind = c.Kind == "goalie" ? "goalie" : "skills", Name = c.Name, Job = c.Kind == "goalie" ? "Goalie coach" : "Skills coach", Rating = c.Specialties.Max(g => c.Ratings[g]), Salary = c.Salary, Years = c.YearsLeft,
            Settlement = Owed(c.Salary, c.YearsLeft),
            Note = c.Kind == "goalie" ? players < 0 ? "Goaltending" : $"Works with {players} goalies" : $"{(players < 0 ? "Good at" : "Works on")} {And(c.Specialties)}{(players < 0 ? "" : $" with {players} player{(players == 1 ? "" : "s")}")}",
        };

        internal static StaffRow Of(Scout s, bool ours)
        {
            var best = s.Familiarity.Entries().OrderByDescending(e => e.Value).Take(2).Select(e => Region(e.Key)).ToList();
            var doing = s.Plan != null ? "On a schedule" : s.Assignment == "auto" ? "Picks his trips" : s.Assignment == "players" ? "Following prospects" : $"In {Region(s.Assignment)}";
            return new StaffRow { Id = s.Id, Kind = "scout", Name = s.Name, Job = "Scout", Rating = s.Skill, Salary = s.Salary, Years = s.YearsLeft, Settlement = Owed(s.Salary, s.YearsLeft), Note = $"Knows {And(best)}{(ours ? $". {doing}" : "")}" };
        }

        internal static string Region(string id) => MinorLeague.Regions.FirstOrDefault(r => r.Id == id).Label ?? id;

        private static string And(IReadOnlyList<string> xs) => xs.Count < 2 ? string.Concat(xs) : string.Join(", ", xs.Take(xs.Count - 1)) + " and " + xs[^1];
    }

    /// <summary>A player and the skill a coach works on with him.</summary>
    public sealed class Trainee
    {
        public PlayerInfo Player = null!;
        public string Skill = "", Label = "";
        /// <summary>The skill now, how far along he is to the next point (0 to 1), and the points a whole season would add at this pace.</summary>
        public double Value, Progress, Pace;
    }

    public sealed class CoachRow
    {
        public StaffRow Him = null!;
        /// <summary>At offense, defense, skating and goaltending; and whether it's a specialty.</summary>
        public double[] Ratings = Array.Empty<double>();
        public bool[] Special = Array.Empty<bool>();
        /// <summary>He chooses who to work with, and on what.</summary>
        public bool Auto;
        /// <summary>The most players he can work with.</summary>
        public int Most;
        public List<Trainee> Working = new List<Trainee>();
        /// <summary>What he's been told to do: players, each with a skill or "auto".</summary>
        public List<(string PlayerId, string Skill)> Told = new List<(string, string)>();

        public static readonly IReadOnlyList<string> Groups = new[] { "offense", "defense", "skating", "goaltending" };

        internal static CoachRow Of(League league, SkillsCoach c, IReadOnlyList<(SkillsCoach Coach, Player Player, Skill Skill)>? plan, Team? viewer)
        {
            var row = new CoachRow
            {
                Ratings = Groups.Select(g => c.Ratings.Or(g, 0)).ToArray(), Special = Groups.Select(c.Specialties.Contains).ToArray(), Auto = c.Auto, Most = c.Kind == "goalie" ? Skills.MaxGoalies : Skills.MaxPlayers,
                Told = c.Assignments.Select(a => (a.PlayerId, a.Skill)).ToList(),
            };
            if (plan != null)
                foreach (var (_, p, skill) in plan.Where(x => x.Coach.Id == c.Id))
                    row.Working.Add(new Trainee
                    {
                        Player = PlayerInfo.Of(league, p, viewer), Skill = skill.Name, Label = skill.Label, Value = skill.Of(p), Progress = (p.TrainingProgress?.Or(skill.Name, 0) ?? 0) % 1, Pace = Skills.SeasonGain(league, c, p, skill),
                    });
            row.Him = StaffRow.Of(c, plan == null ? -1 : row.Working.Count);
            return row;
        }
    }

    /// <summary>A skill somebody could work on: what it's at, and what a season with the coach would add.</summary>
    public sealed class SkillChoice
    {
        public string Id = "", Label = "", Group = "";
        public double Value, Pace;
    }

    /// <summary>A player a coach could work with.</summary>
    public sealed class Pupil
    {
        public PlayerInfo Player = null!;
        public List<SkillChoice> Skills = new List<SkillChoice>();
        /// <summary>The other coach who works with him already.</summary>
        public string? With;
        /// <summary>What he has gained this season, over all his skills.</summary>
        public double Gained;

        internal static List<Pupil> Of(League league, Team team, SkillsCoach coach)
        {
            var plan = Season.Skills.PlanFor(league, team);
            return team.Roster.Where(league.Players.Has).Select(id => league.Players[id]).Where(p => coach.Kind != "goalie" || p.Pos == "G").Select(p => new Pupil
            {
                Player = PlayerInfo.Of(league, p, team),
                Skills = Season.Skills.For(p).Select(s => new SkillChoice { Id = s.Name, Label = s.Label, Group = s.Group, Value = s.Of(p), Pace = Season.Skills.SeasonGain(league, coach, p, s) }).ToList(),
                With = plan.Where(x => x.Player.Id == p.Id && x.Coach.Id != coach.Id).Select(x => x.Coach.Name).FirstOrDefault(),
                Gained = p.TrainingLog?.Season == league.Season ? p.TrainingLog.Gains.Values().Sum() : 0,
            }).OrderByDescending(p => p.Player.Overall).ThenBy(p => p.Player.Id, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>A season's money.</summary>
    public sealed class BooksRow
    {
        public readonly double Season, Gate, PlayoffGate, Media, Sponsorship, Salaries, Staff, Operations, HomeGames, Crowd;
        public double In => Gate + PlayoffGate + Media + Sponsorship;
        public double Out => Salaries + Staff + Operations;
        public double Made => In - Out;

        internal BooksRow(TeamFinances f) => (Season, Gate, PlayoffGate, Media, Sponsorship, Salaries, Staff, Operations, HomeGames, Crowd) =
            (f.Season, f.Gate, f.PlayoffGate, f.Media, f.Sponsorship, f.Salaries, f.Staff, f.Operations, f.HomeGames, f.HomeGames > 0 ? Js.Round(f.Attendance / f.HomeGames) : 0);
    }

    /// <summary>Who works for a team, what the coaches are doing, and the owner and his money. The twin of life.ts's frontOffice and skillsCoaching.</summary>
    public sealed class StaffPage
    {
        public TeamInfo Team = null!;
        public bool Mine;
        /// <summary>Everybody, and the jobs going: the bench, the skills coaches, the scouts.</summary>
        public List<StaffRow> Bench = new List<StaffRow>(), Teachers = new List<StaffRow>(), Scouts = new List<StaffRow>();
        public double Payroll;
        /// <summary>Those who could be hired, the best first. Only for the player's own team.</summary>
        public List<StaffRow> Pool = new List<StaffRow>();
        public List<CoachRow> Coaches = new List<CoachRow>(), CoachPool = new List<CoachRow>();
        /// <summary>How the team plays, for the coach: "Forecheck", "Aggressive (2-1-2)".</summary>
        public List<(string What, string How)> Plays = new List<(string, string)>();

        public string Goal = "", Review = "";
        public double Confidence, Market, Cash;
        public BooksRow? Books;
        public List<BooksRow> Before = new List<BooksRow>();
        public const double Capacity = Finances.ArenaCapacity;

        internal static StaffPage Of(League league, Team team, Team? mine)
        {
            var page = new StaffPage
            {
                Team = new TeamInfo(team), Mine = team == mine, Payroll = Staff.Payroll(team) + Skills.Payroll(team) + Scouting.Payroll(team),
                Goal = team.Owner == null ? "" : Finances.GoalLabel(team.Owner.Goal), Review = team.Owner?.LastReview ?? "", Confidence = team.Owner?.Confidence ?? 0, Market = team.Market ?? 1, Cash = team.Cash ?? 0,
                Books = team.Finances == null ? null : new BooksRow(team.Finances), Before = (team.FinanceHistory ?? new List<TeamFinances>()).Select(f => new BooksRow(f)).Reverse().ToList(),
            };
            StaffRow Head(string role) => team.Staff?.Or(role, null!) is { } s ? StaffRow.Of(s) : new StaffRow { Kind = StaffRow.KindOf(role), Job = Staff.Label(role) };
            page.Bench.AddRange(new[] { Head("coach"), Head("trainer") });
            var plan = Skills.PlanFor(league, team);
            page.Coaches = Skills.CoachesOf(team).Select(c => CoachRow.Of(league, c, plan, mine)).ToList();
            page.Teachers = page.Coaches.Select(c => c.Him).ToList();
            page.Scouts.Add(Head("scout"));
            page.Scouts.AddRange((team.Scouts ?? new List<Scout>()).Select(s => StaffRow.Of(s, page.Mine)));
            page.Plays = LineupPage.Playing(team.Tactics ?? Systems.DefaultTactics());
            if (!page.Mine) return page;
            if (page.Coaches.Count(c => c.Him.Kind == "skills") < Skills.MaxCoaches) page.Teachers.Insert(page.Coaches.Count(c => c.Him.Kind == "skills"), new StaffRow { Kind = "skills", Job = "Skills coach" });
            if (team.GoalieCoach == null) page.Teachers.Add(new StaffRow { Kind = "goalie", Job = "Goalie coach" });
            if ((team.Scouts?.Count ?? 0) < Scouting.MaxScouts) page.Scouts.Add(new StaffRow { Kind = "scout", Job = "Scout" });
            page.CoachPool = (league.SkillsCoachPool ?? new List<SkillsCoach>()).Concat(league.GoalieCoachPool ?? new List<SkillsCoach>()).OrderByDescending(c => c.Salary).Select(c => CoachRow.Of(league, c, null, mine)).ToList();
            page.Pool = (league.StaffPool ?? new List<StaffMember>()).Select(StaffRow.Of).Concat(page.CoachPool.Select(c => c.Him)).Concat((league.ScoutPool ?? new List<Scout>()).Select(s => StaffRow.Of(s, false)))
                .OrderByDescending(s => s.Rating).ToList();
            return page;
        }
    }
}
