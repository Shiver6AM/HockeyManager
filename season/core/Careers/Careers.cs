using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What somebody starting a career has chosen.</summary>
    public sealed class NewCareer
    {
        public string FirstName = "", LastName = "";
        /// <summary>"C", "LW", "RW" or "D", and "L" or "R".</summary>
        public string Pos = "C", Shoots = "L";
        public string Archetype = "Two-Way";
        /// <summary>The number on his back, 1 to 99.</summary>
        public double Number = 72;
        /// <summary>One of <see cref="Openings.Ways"/>, and one of <see cref="Openings.Places"/>.</summary>
        public string Way = "undrafted", Opening = "rink-rat";
        /// <summary>The team whose camp he's at, or null for whoever will have him.</summary>
        public string? TeamId;
        public string? Look;
        /// <summary>Which of <see cref="SkillWeb.StartsFor"/> he begins at. Null for the first.</summary>
        public string? Start;
        public string Level = "pro";
        public double Minutes = 5;
        public double Seed;
    }

    /// <summary>
    /// A pro career: one player in a league that runs without a manager (docs/pro-career-plan.md). Here is what makes him different from the
    /// league's other players: how he begins, his skills and levels, what the coach thinks of him and where that puts him, and his contracts.
    /// <see cref="CoachBook"/> has what a game teaches him. Nothing here does anything to a league without a career.
    /// </summary>
    public static class Careers
    {
        public const string PlayerId = "you";
        /// <summary>A camp that leaves the coach thinking less of him than this ends in the general manager's office; more than that, and he's on the team.</summary>
        private const double LastCut = 29, MadeIt = 33;
        /// <summary>An old man on a tryout has to be better than all right.</summary>
        private const double TryoutBar = 38;
        public const int CampGames = 3, StartPoints = 4, BackEach = 3;
        private const double FirstLevel = 3000, EachLevel = 120, StoriesKept = 200, GamesKept = 100;

        public static readonly string[] ForwardTypes = { "Sniper", "Playmaker", "Power Forward", "Two-Way", "Speedster", "Grinder", "Enforcer" }, DefenseTypes = { "Offensive D", "Two-Way D", "Shutdown D" };

        // ---- The beginning ----

        /// <summary>
        /// A team has him at camp. Undrafted, he's twenty, the last of everybody there, and a bit worse than the worst man they'd dress; see
        /// <see cref="Openings"/> for the others. The league must be at opening night with nothing played.
        /// </summary>
        public static void Begin(League league, NewCareer o)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, "career"));
            if (Openings.Ways.All(w => w.Id != o.Way) || Openings.Places.All(p => p.Id != o.Opening)) throw new InvalidOperationException("No career begins like that");
            var (age, better, room, most, trust) = Openings.Of(o.Way);
            // (Whoever picks near the top has earned it by losing.)
            var team = o.TeamId == null ? o.Way == "top" ? rng.Pick(league.Teams.Values().OrderBy(t => Farm.ActiveRoster(league, t).Average(Ratings.Overall)).ThenBy(t => t.Id, StringComparer.Ordinal).Take(5).ToList()) : rng.Pick(league.Teams.Values()) : league.Teams.TryGet(o.TeamId, out var t) ? t : throw new InvalidOperationException("No such team");
            var types = o.Pos == "D" ? DefenseTypes : ForwardTypes;
            if (!new[] { "C", "LW", "RW", "D" }.Contains(o.Pos)) throw new InvalidOperationException("No such position");
            if (!types.Contains(o.Archetype)) throw new InvalidOperationException("That isn't a player for this position");
            var (first, last) = (Clean(o.FirstName), Clean(o.LastName));
            if (last.Length == 0) throw new InvalidOperationException("He needs a name");
            if (!(o.Number >= 1 && o.Number <= 99)) throw new InvalidOperationException("He needs a number from 1 to 99");

            var group = o.Pos == "D" ? 'D' : 'F';
            var dressed = Farm.ActiveRoster(league, team).Where(p => Ratings.Group(p) == group).Select(Ratings.Overall).OrderByDescending(x => x).ToList();
            var bar = dressed[Math.Min(dressed.Count, Farm.Dress(group)) - 1];
            var me = Generator.Player(rng, o.Pos, bar + 1, league.Season, age, o.Archetype); // (he comes out four lower at that age, less what follows)
            Openings.Shape(me, o.Opening);
            me.Nationality = Openings.Country(o.Seed, o.Opening);
            foreach (var k in Enumerable.Range(0, 3))
            {
                var off = bar + better - Ratings.Overall(me);
                if (off == 0) break;
                for (var r = SkaterRating.Skating; r <= SkaterRating.Endurance; r++)
                    if (r != SkaterRating.Discipline) me.Skater![r] = Js.Clamp(me.Skater[r] + off, 25, 99);
            }
            (me.Id, me.FirstName, me.LastName, me.Shoots, me.Look) = (PlayerId, first, last, o.Shoots == "R" ? "R" : "L", string.IsNullOrEmpty(o.Look) ? null : o.Look);
            me.Hidden.Potential = Math.Min(o.Archetype switch { "Enforcer" => 74, "Grinder" => 80, _ => most }, Ratings.Overall(me) + room);
            me.Hidden.InjuryProneness = 0.25;
            me.Contract = new Contract { Salary = Contracts.MinSalary, YearsLeft = 1, Kind = "standard", ExpiresAs = "RFA", TwoWay = true, MinorSalary = 100_000 };
            if (o.Way != "undrafted")
            {
                me.Contract = new Contract { Salary = o.Way == "top" ? Contracts.EntrySalary : 850_000, YearsLeft = 3, Kind = "ELC", ExpiresAs = "RFA", TwoWay = true, MinorSalary = 85_000 };
                me.Draft = o.Way == "top" ? new DraftedAs { Season = league.Season, Round = 1, Overall = rng.Int(2, 4), TeamId = team.Id } : new DraftedAs { Season = league.Season - 1, Round = 6, Overall = rng.Int(162, 188), TeamId = team.Id };
            }
            (me.TeamId, me.Farm) = (team.Id, null);
            league.Players[me.Id] = me;
            team.Roster.Add(me.Id);

            var starts = SkillWeb.StartsFor(o.Archetype);
            var start = starts.Find(n => n.Id == o.Start) ?? starts[0];
            league.Career = new Career
            {
                PlayerId = me.Id, Opening = o.Opening, Way = o.Way, Number = Math.Floor(o.Number), Level = o.Level, Minutes = o.Minutes, Stage = "camp", Extra = StartPoints, Back = BackEach, Taken = new List<string> { start.Id }, Trust = trust, TeamId = team.Id,
                Line = SpotName(group == 'D', 2),
            };
            Openings.Begin(league);
            Elsewhere.Stop(league);
            Farm.Balance(league, team); // (somebody has gone down so that he can be looked at)
            Tell(league, o.Way switch
            {
                "top" => $"{team.City} took you number {Js.Text(me.Draft!.Overall)}. There were four hundred people in the airport.",
                "late" => $"{team.City} took you in the sixth round, number {Js.Text(me.Draft!.Overall)}. They've asked you to camp.",
                _ => $"{team.City} asked you to camp. You're the last name on the list.",
            });
        }

        internal static string Clean(string name)
        {
            var s = string.Join(" ", (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return s.Length > 24 ? s.Substring(0, 24).Trim() : s;
        }

        // ---- Him ----

        public static bool Is(League league, string id) => league.Career != null && league.Career.PlayerId == id;

        public static Player Me(League league) => league.Players[league.Career!.PlayerId];

        /// <summary>The team he's with, or null while he has none.</summary>
        public static Team? MyTeam(League league) => Me(league).TeamId is { Length: > 0 } id ? league.Teams[id] : null;

        internal static void Tell(League league, string text)
        {
            var c = league.Career!;
            c.Story.Add(new CareerEvent { Season = league.Season, Day = league.Day, Text = text });
            if (c.Story.Count > StoriesKept) c.Story.RemoveRange(0, c.Story.Count - (int)StoriesKept);
        }

        // ---- Levels and points ----

        /// <summary>What it takes to go from this level to the next.</summary>
        public static double Needs(int level) => FirstLevel + EachLevel * (level - 1);

        /// <summary>His level, from 1, and how far into it he is.</summary>
        public static (int Level, double Into, double Of) LevelAt(double xp)
        {
            var level = 1;
            while (xp >= Needs(level)) xp -= Needs(level++);
            return (level, xp, Needs(level));
        }

        /// <summary>Points he hasn't spent.</summary>
        public static int PointsLeft(Career c) => LevelAt(c.Xp).Level - 1 + (int)c.Extra - SkillWeb.Cost(c.Taken);

        private static int Count(Career c, string name) => c.Taken.Count(id => SkillWeb.Find(id)?.Name == name);

        public static bool Has(Career c, string name) => Count(c, name) > 0 || Marks.Lent(c, name);

        /// <summary>Take one, with the road to it. Refused if it costs more than he has, isn't in the game yet, or goes against one he has.</summary>
        public static List<WebNode> Take(League league, string id, double? spot = null)
        {
            var c = league.Career!;
            var road = Check(c, id, out var why) ?? throw new InvalidOperationException(why);
            if (road.Any(n => n.Name == "One Spot"))
            {
                if (!(spot >= 1 && spot <= 5)) throw new InvalidOperationException("Choose the spot first");
                c.Spot = Math.Floor(spot!.Value);
            }
            var me = Me(league);
            foreach (var n in road)
            {
                c.Taken.Add(n.Id);
                if (n.Rating is SkaterRating r) me.Skater![r] = Math.Min(99, me.Skater[r] + SkillWeb.RatingEach);
            }
            return road;
        }

        /// <summary>The road to one he could take now. Null if he can't, and why.</summary>
        public static List<WebNode>? Check(Career c, string id, out string why)
        {
            why = "";
            var to = SkillWeb.Find(id);
            if (to == null) why = "There's no such skill";
            else if (c.Taken.Contains(id)) why = "You have it";
            else if (to.IsKey && !to.Works) why = "This one isn't in the game yet";
            else if (to.Kind == "start") why = "That's where somebody else begins";
            if (why.Length > 0) return null;
            var road = SkillWeb.Road(c.Taken, to!);
            if (road == null) why = "There's no road to it";
            else if (SkillWeb.Rival(to!) is string rival && Has(c, rival)) why = $"It goes against {rival}";
            else
            {
                var cost = SkillWeb.Cost(c.Taken.Concat(road.Select(n => n.Id))) - SkillWeb.Cost(c.Taken);
                if (cost > PointsLeft(c)) why = $"It takes {cost} point{(cost == 1 ? "" : "s")}, and you have {PointsLeft(c)}";
            }
            return why.Length > 0 ? null : road;
        }

        /// <summary>Take a point back. There are three a year.</summary>
        public static void GiveBack(League league, string id)
        {
            var c = league.Career!;
            var n = SkillWeb.Find(id) ?? throw new InvalidOperationException("There's no such skill");
            if (c.Back < 1) throw new InvalidOperationException("You can't take any more points back before next season");
            if (!SkillWeb.CanGiveBack(c.Taken, n)) throw new InvalidOperationException("Others you have hang on it");
            c.Taken.Remove(id);
            c.Back--;
            if (n.Name == "One Spot") c.Spot = null;
            var me = Me(league);
            if (n.Rating is SkaterRating r) me.Skater![r] = Math.Max(25, me.Skater[r] - SkillWeb.RatingEach);
        }

        // ---- On the night ----

        /// <summary>The night that's being played, while it is (<see cref="AsTonight"/>).</summary>
        [ThreadStatic] private static Night _night;

        /// <summary>What the match is told of somebody's skills, or null.</summary>
        internal static SortedDictionary<string, double>? ForMatch(League league, string player) => Marks.ForMatch(league, player, _night);

        /// <summary>A man he has chosen, as the match counts them: 2 for the first in the setup, home and then away; 1 for nobody who's playing.</summary>
        internal static double Ordinal(League league, string? player, Night night)
        {
            if (player == null || night.Opponent == null) return 1;
            var c = league.Career!;
            var both = new[] { night.Home ? c.TeamId : night.Opponent, night.Home ? night.Opponent : c.TeamId }.SelectMany(id => PlayedGames.Dressed(league.Teams[id])).ToList();
            var at = both.IndexOf(player);
            return at < 0 ? 1 : at + 2;
        }

        /// <summary>Film Room: where on the net a goalie is weakest, 1 to 5 as One Spot has them. It's his all his career, like the way a defenseman turns.</summary>
        internal static int WeakSpot(Player goalie) => 1 + (int)(Rng.HashString(goalie.Id + ":spot") % 5);

        internal static bool TurnsBadlyLeft(Player p) => Rng.HashString(p.Id + ":turn") % 2 == 0;

        /// <summary>What the film says about tonight's goalie and their defensemen.</summary>
        public static List<string> Film(League league)
        {
            var c = league.Career!;
            var said = new List<string>();
            if (!((c.Stage == "camp" ? CampGame(league) : Today(league)) is { } g)) return said;
            var team = league.Teams[g.Home == c.TeamId ? g.Away : g.Home];
            var there = new[] { "high on your left", "high on your right", "low on your left", "low on your right", "between the legs" };
            foreach (var id in team.Lines.Goalies.Take(2)) said.Add($"{league.Players[id].LastName} is weakest {there[WeakSpot(league.Players[id]) - 1]}.");
            var men = team.Lines.Defense.SelectMany(u => u).Distinct().Select(id => league.Players[id]).ToList();
            foreach (var left in new[] { true, false })
                if (men.Where(p => TurnsBadlyLeft(p) == left).Select(p => p.LastName).ToList() is { Count: > 0 } those)
                    said.Add($"{string.Join(", ", those)}: {(those.Count == 1 ? "turns" : "turn")} badly to {(those.Count == 1 ? "his" : "their")} {(left ? "left" : "right")}.");
            return said;
        }

        /// <summary>The Shadow: whom he could follow tonight, their best forwards first. Nobody Touches Him: whom he could look after.</summary>
        public static List<Player> CouldChoose(League league, bool shadow)
        {
            var c = league.Career!;
            var team = shadow ? (c.Stage == "camp" ? CampGame(league) : Today(league)) is { } g ? league.Teams[g.Home == c.TeamId ? g.Away : g.Home] : null : league.Teams[c.TeamId];
            if (team == null) return new List<Player>();
            return PlayedGames.Dressed(team).Select(id => league.Players[id]).Where(p => p.Skater != null && p.Id != c.PlayerId && p.Pos != "D").OrderByDescending(Ratings.Overall).ThenBy(p => p.Id, StringComparer.Ordinal).Take(6).ToList();
        }

        /// <summary>
        /// Whoever isn't himself tonight, and what he is instead: the player with a habit, a debt to spring or a team he knows, and the young
        /// man he looks after.
        /// </summary>
        internal static Dictionary<string, SkaterRatings> Tonight(League league, string opponent, bool playoff, bool skipped = false)
        {
            var tonight = new Dictionary<string, SkaterRatings>();
            if (league.Career == null || MyTeam(league) is not { } team) return tonight;
            var (c, me) = (league.Career, Me(league));
            var by = 1.0;
            if (Has(c, "Creature of Habit")) by += 0.005 * Math.Min(10, c.Same);
            if (Has(c, "Save It for Spring") && playoff) by += 0.01 * Math.Min(10, c.Rested);
            if (Has(c, "I Know You")) by += (c.Met.TryGet(opponent, out var met) ? met : 0) is var n && n > 0 ? 0.015 * Math.Min(5, n) : -0.03;
            if (Callings.Has(c, "Feeds On It") && !_night.Home) by += 0.03;
            var old = Has(c, "Old Legs");
            if (by != 1 || old)
            {
                var r = Scaled(me.Skater!, by);
                if (old)
                {
                    r.Skating = 70;
                    var sense = Count(c, "Skating +2") * SkillWeb.RatingEach / 2;
                    (r.OffIQ, r.DefIQ) = (Math.Min(99, r.OffIQ + sense), Math.Min(99, r.DefIQ + sense));
                }
                tonight[me.Id] = r;
            }
            if (Has(c, "Rookie's Keeper"))
            {
                var line = team.Lines.Forwards.Concat(team.Lines.Defense).FirstOrDefault(u => u.Contains(me.Id));
                var kid = line?.Where(id => id != me.Id).Select(id => league.Players[id]).OrderByDescending(p => p.BirthYear).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
                var now = kid == null ? 0 : Ratings.Overall(kid);
                if (kid != null && kid.Hidden.Potential > now + 1) tonight[kid.Id] = Scaled(kid.Skater!, kid.Hidden.Potential / now);
            }
            if (skipped)
                foreach (var id in c.Taken)
                    if (SkillWeb.Find(id) is { Match: { }, Rating: null } n) Add(league, tonight, me.Id, n.Region.Skipped, n.IsKey ? 1.5 : n.Kind == "skill" ? 0.8 : 0.4);
            if (skipped)
                for (var k = 0; k < (c.Calling?.Skills.Count ?? 0); k++) Add(league, tonight, me.Id, k == 1 ? SkaterRating.DefIQ : SkaterRating.OffIQ, 1.5);
            Marks.OnRatings(league, _night, (k, more) => Add(league, tonight, me.Id, k, more));
            Different(league, team, tonight);
            return tonight;
        }

        /// <summary>What his life has done to him and to others for now, and what a man who has his back does for him.</summary>
        private static void Different(League league, Team team, Dictionary<string, SkaterRatings> tonight)
        {
            if (league.Career!.Life is not { } life) return;
            var me = Me(league);
            void Add(string id, SkaterRating k, double by) => Careers.Add(league, tonight, id, k, by);
            foreach (var e in life.Effects)
                if (e.Kind == "rating" && Enum.TryParse<SkaterRating>(e.Key, out var k)) Add(e.Who ?? me.Id, k, e.By);
            var unit = team.Lines.Forwards.Concat(team.Lines.Defense).FirstOrDefault(u => u.Contains(me.Id));
            foreach (var id in unit ?? new List<string>())
            {
                if (id == me.Id || Life.Regard(life, id) < Life.Close) continue;
                foreach (var k in new[] { SkaterRating.OffIQ, SkaterRating.DefIQ })
                {
                    Add(id, k, 2);
                    Add(me.Id, k, 1);
                }
            }
        }

        private static void Add(League league, Dictionary<string, SkaterRatings> tonight, string id, SkaterRating k, double by)
        {
            if (!league.Players.TryGet(id, out var p) || p.Skater == null) return;
            if (!tonight.TryGetValue(id, out var r)) tonight[id] = r = Scaled(p.Skater, 1);
            r[k] = Math.Max(25, Math.Min(99, r[k] + by));
        }

        private static SkaterRatings Scaled(SkaterRatings r, double by)
        {
            var o = new SkaterRatings();
            for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++) o[k] = k == SkaterRating.Discipline ? r[k] : Math.Max(25, Math.Min(99, Js.Round(r[k] * by)));
            return o;
        }

        /// <summary>Do something with everybody as he is tonight, and put them back.</summary>
        /// <param name="skipped">It's played without him at the controls, so what the match would do for his skills has to be in his ratings.</param>
        internal static T AsTonight<T>(League league, ScheduledGame g, bool playoff, Func<T> play, bool skipped = false)
        {
            if (league.Career == null || Me(league).Farm == true || Me(league).TeamId is not { Length: > 0 } team || g.Home != team && g.Away != team) return play();
            // (Who's on his line has to be known first.)
            Rosters.PrepareForGame(league, league.Teams[team]);
            var were = new List<(Player P, SkaterRatings R)>();
            _night = new Night(g.Home == team ? g.Away : g.Home, g.Home == team, playoff, Farm.NhlRoster(league, league.Teams[team]).Any(p => p.Injury != null && p.Id != league.Career.PlayerId));
            foreach (var x in Tonight(league, g.Home == team ? g.Away : g.Home, playoff, skipped))
            {
                var p = league.Players[x.Key];
                were.Add((p, p.Skater!));
                p.Skater = x.Value;
            }
            try
            {
                return play();
            }
            finally
            {
                foreach (var (p, r) in were) p.Skater = r;
                _night = default;
            }
        }

        // ---- What the coach does with him ----

        /// <summary>What trust is worth to a coach picking his lines, in points of overall, either way of 50.</summary>
        private const double TrustWorth = 0.16;
        /// <summary>However little he's trusted, he gets a night after sitting this many.</summary>
        private const int MostSat = 3;

        private static string SpotName(bool defense, int line) => $"{(defense ? "P" : "L")}{line + 1}";

        /// <summary>Where the coach has him now: "L1" to "L4", "P1" to "P3", or "scratch".</summary>
        public static string Spot(League league, Team team)
        {
            var (c, me) = (league.Career!, Me(league));
            var d = me.Pos == "D";
            if (c.Stage == "camp") return SpotName(d, 2);
            if (c.Resting == true) return "scratch";
            var mine = Ratings.Overall(me) + (c.Trust - 50) * TrustWorth + Life.Sum(c.Life, "line");
            var ahead = Farm.ActiveRoster(league, team).Count(p => p.Id != me.Id && p.Pos != "G" && p.Pos == "D" == d && Ratings.Overall(p) > mine);
            var (each, lines) = d ? (2, 3) : (3, 4);
            return ahead < each * lines ? SpotName(d, ahead / each) : c.Sat >= MostSat ? SpotName(d, lines - 1) : "scratch";
        }

        /// <summary>The coach's pins for an AI team's lines: only him, if he's theirs.</summary>
        internal static JsMap<LinePin>? Pins(League league, Team team)
        {
            if (league.Career == null || Me(league) is var him && (him.TeamId != team.Id || him.Farm == true)) return null;
            var me = Me(league);
            var pins = new JsMap<LinePin>();
            var spot = Spot(league, team);
            pins[me.Id] = new LinePin { Slot = spot, Pos = spot == "scratch" || me.Pos == "D" ? null : me.Pos };
            if (spot != "scratch" && league.Career.Life?.Effects.Find(e => e.Kind == "mate")?.Who is { } with && team.Roster.Contains(with) && league.Players[with] is { Injury: null } mate && mate.Farm != true)
                pins[with] = new LinePin { Slot = spot, Pos = mate.Pos == "D" ? null : mate.Pos };
            return pins;
        }

        /// <summary>He dresses for their next game.</summary>
        public static bool Dresses(League league) => MyTeam(league) is { } team && Me(league).Injury == null && Spot(league, team) != "scratch";

        // ---- As the league goes on ----

        /// <summary>His team's game on the day that's about to be played.</summary>
        public static ScheduledGame? Today(League league)
        {
            if (league.Career == null || league.Phase == "offseason" || MyTeam(league) is not { } team) return null;
            if (league.Career.Away != null) return Elsewhere.Due(league);
            return LeagueYear.Upcoming(league).Find(g => g.Home == team.Id || g.Away == team.Id);
        }

        /// <summary>The career has something for him to do before the league goes on: a game to play, a deal to choose, or a season to look back on.</summary>
        public static bool Waits(League league)
        {
            var c = league.Career!;
            if (c.Ended != null || c.Stage == "camp" || c.Offers != null || c.Life?.Scene != null) return true;
            if (league.Phase == "offseason") return league.Offseason == null;
            if (c.Away != null) return Elsewhere.Due(league) != null && Elsewhere.Dresses(league);
            return Today(league) is { } g && Dresses(league) && PlayedGames.Kept(league, g.Id)?.Result.Played == null;
        }

        /// <summary>After each day: what his team's game did to him.</summary>
        internal static void AfterDay(League league, List<ScheduledGame> games)
        {
            var (c, me) = (league.Career!, Me(league));
            Elsewhere.Stop(league); // (for a career that began before the league did that)
            if (c.Away != null)
            {
                Elsewhere.AfterDay(league);
                NewTeam(league);
                return;
            }
            NewTeam(league);
            var g = games.Find(x => x.Home == c.TeamId || x.Away == c.TeamId);
            if (g?.Result?.Box == null)
            {
                c.Watched = null;
                Life.AfterDay(league, null);
                return;
            }
            var home = g.Home == c.TeamId;
            var opponent = home ? g.Away : g.Home;
            var (us, them) = home ? (g.Result.HomeScore, g.Result.AwayScore) : (g.Result.AwayScore, g.Result.HomeScore);
            var game = new CareerGame
            {
                Season = league.Season, Day = g.Day, Id = g.Id, Opponent = opponent, Home = home, Before = c.Trust,
                Score = $"{(us > them ? "W" : "L")} {Js.Text(us)}-{Js.Text(them)}{(g.Result.Shootout ? " SO" : g.Result.Overtime ? " OT" : "")}",
            };
            var dressed = (home ? g.Result.Box.Rosters.Home : g.Result.Box.Rosters.Away).Contains(me.Id);
            game.How = !dressed ? me.Injury != null ? "hurt" : "scratched" : c.Watched != null && g.Result.Played != null ? "played" : "simmed";
            After(league, game, league.Teams[c.TeamId], g.Result.Box.Skaters.TryGet(me.Id, out var line) ? line : null, c.Watched);
            Scraps.AfterGame(league, game, g.Result.Box, c.Watched);
            c.Watched = null;
            c.Met[opponent] = (c.Met.TryGet(opponent, out var met) ? met : 0) + 1;
            Talks.AfterGame(league);
            Life.AfterDay(league, game);
            NewTeam(league);
        }

        /// <summary>What a game his team has played did to him, whether he was in it or not.</summary>
        internal static void After(League league, CareerGame game, Team team, SkaterGameLine? l, string? watched)
        {
            var (c, me) = (league.Career!, Me(league));
            if (game.How is "played" or "simmed")
            {
                var line = WhereHeWas(team, me.Id);
                c.Same = line == c.Line ? c.Same + 1 : 0;
                (c.Line, c.Sat, game.Line) = (line, 0, line);
                CoachBook.Judge(league, game, l, game.How == "played" ? watched : null);
                Body.AfterGame(league, l ?? new SkaterGameLine(), game.How == "played" ? CoachBook.Counted(watched, "taken") : -1);
                if (Has(c, "Paid in Blood")) Wear(c, me, game.How == "played" ? l?.Hits ?? 0 : 0);
                if (me.Injury != null && me.Injury.SinceDay == game.Day)
                {
                    var heals = Count(c, "Heals faster");
                    if (heals > 0) me.Injury.DaysLeft = Math.Max(1, Js.Round(me.Injury.DaysLeft * Math.Pow(0.9, heals)));
                    if (Callings.Has(c, "It's Nothing")) me.Injury.DaysLeft = Math.Max(1, Js.Round(me.Injury.DaysLeft / 2));
                    Tell(league, $"Hurt: {me.Injury.Type}, about {Js.Text(me.Injury.DaysLeft)} days.");
                }
            }
            else
            {
                c.Same = 0;
                if (game.How == "scratched")
                {
                    c.Sat++;
                    c.Rested++;
                    if (c.Resting != true) c.Trust = Math.Min(100, c.Trust + 1.5); // (he's the last one off the ice in practice)
                }
                c.Line = "scratch";
                game.Line = game.How == "hurt" ? "" : "scratch";
                game.After = c.Trust;
            }
            c.Resting = null;
            Keep(c, game);
        }

        internal static void Keep(Career c, CareerGame game)
        {
            c.Games.Add(game);
            if (c.Games.Count > GamesKept) c.Games.RemoveAt(0);
            // (What was learned and said is kept for the last ten.)
            if (c.Games.Count > 10) (c.Games[^11].Learned, c.Games[^11].Notes) = (null, null);
        }

        private static string WhereHeWas(Team team, string id)
        {
            var i = team.Lines.Forwards.FindIndex(u => u.Contains(id));
            if (i >= 0) return SpotName(false, i);
            i = team.Lines.Defense.FindIndex(u => u.Contains(id));
            return i >= 0 ? SpotName(true, i) : "scratch";
        }

        private const double WearEach = 80;

        /// <summary>Paid in Blood: every eighty hits take a point off his legs and his wind, for good.</summary>
        private static void Wear(Career c, Player me, double hits)
        {
            var before = Math.Floor(c.Wear / WearEach);
            c.Wear += hits;
            var off = Math.Floor(c.Wear / WearEach) - before;
            if (off <= 0) return;
            me.Skater!.Skating = Math.Max(25, me.Skater.Skating - off);
            me.Skater.Endurance = Math.Max(25, me.Skater.Endurance - off);
        }

        /// <summary>Traded, claimed or signed since he was last looked at.</summary>
        private static void NewTeam(League league)
        {
            var (c, me) = (league.Career!, Me(league));
            if (league.Teams.TryGet(c.TeamId, out var mates))
            {
                c.Mates ??= new List<string>();
                foreach (var id in mates.Roster) if (id != me.Id && !c.Mates.Contains(id)) c.Mates.Add(id);
            }
            if (me.TeamId is not { Length: > 0 } now || now == c.TeamId) return;
            var t = league.Teams[now];
            Tell(league, $"You're with {t.City} now.");
            var from = c.TeamId;
            (c.TeamId, c.Trust, c.Sat, c.Same, c.Line) = (now, 45, 0, 0, "");
            Life.NewTeam(league, from);
        }

        /// <summary>After each step of the summer.</summary>
        internal static void AfterStep(League league)
        {
            var (c, me) = (league.Career!, Me(league));
            NewTeam(league);
            if (league.Phase == "regular-season")
            {
                // A new season.
                Elsewhere.Stop(league);
                (c.Rested, c.Sat, c.Same, c.Back, c.Met) = (0, 0, 0, BackEach, new JsMap<double>());
                c.Trust = 50 + (c.Trust - 50) * 0.6;
                Life.NewSeason(league);
                // (After a year of junior it's camp again.)
                if (c.Spells?.Find(s => s.Kind is "junior" or "europe" && s.Season == league.Season - 1) is { } was) (c.Stage, c.CampGames, c.Trust) = ("camp", 0, was.Kind == "junior" ? Math.Max(c.Trust, 50) : c.Trust);
                if (Life.Of(league).Facts.Or("tryout", 0) == league.Season - 1) (c.Stage, c.CampGames, c.Trust, Life.Of(league).Facts["tryout"]) = ("camp", 0, 38, league.Season);
                if (Has(c, "Old Dog") && Ratings.Age(me, league.Season) > 30) c.Extra++;
                if (me.TeamId is not { Length: > 0 } && c.Business?.Abroad != null)
                {
                    Elsewhere.ToEurope(league);
                    Body.Opening(league);
                    return;
                }
                if (me.TeamId is not { Length: > 0 }) SignAnywhere(league, me);
                me.Farm = null;
                Body.Opening(league);
                Farm.Balance(league, league.Teams[me.TeamId!]);
                NewTeam(league);
                return;
            }
            if (league.Offseason == null) return;
            Elsewhere.FromEurope(league);
            if (c.Ended != null) return;
            Talks.Paid(league);
            if (Ending.Summer(league)) return;
            Body.Summer(league);
            Talks.Step(league);
            Wants.Look(league);
        }

        public static void Accept(League league, int offer)
        {
            Talks.Accept(league, offer);
            NewTeam(league);
            Wants.Look(league);
        }

        /// <summary>Whatever happened to him over the summer, somebody has him at camp.</summary>
        private static void SignAnywhere(League league, Player me)
        {
            var team = Js.Sort(league.Teams.Values(), (a, b) => a.Roster.Count - b.Roster.Count)[0];
            Signings.Apply(league, me, new ContractOffer { Salary = Contracts.MinSalary, Years = 1, TwoWay = true });
            me.TeamId = team.Id;
            team.Roster.Add(me.Id);
        }

        // ---- Camp ----

        /// <summary>One of camp's three games, against another team and not in the standings.</summary>
        internal static ScheduledGame CampGame(League league)
        {
            var c = league.Career!;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, Life.Of(league).Facts.Or("europe", 0) > 0 ? $"camp:{Js.Text(league.Season)}" : Life.Of(league).Facts.Or("went-back", 0) > 0 ? "camp again" : "camp"));
            var others = league.Teams.Keys().Where(id => id != c.TeamId).ToList();
            var n = (int)c.CampGames;
            var against = "";
            for (var i = 0; i <= n; i++)
            {
                against = rng.Pick(others);
                others.Remove(against);
            }
            return new ScheduledGame { Id = -1 - n, Day = league.Day, Home = n % 2 == 0 ? c.TeamId : against, Away = n % 2 == 0 ? against : c.TeamId };
        }

        /// <summary>A camp game is over: what the coach saw, and after the last, where he starts.</summary>
        internal static void AfterCamp(League league, ScheduledGame g, double homeScore, double awayScore, bool overtime, bool shootout, SkaterGameLine? line, string? watched)
        {
            var (c, me) = (league.Career!, Me(league));
            var home = g.Home == c.TeamId;
            var (us, them) = home ? (homeScore, awayScore) : (awayScore, homeScore);
            var game = new CareerGame
            {
                Season = league.Season, Day = league.Day, Opponent = home ? g.Away : g.Home, Home = home, Before = c.Trust, How = "camp", Line = SpotName(me.Pos == "D", 2),
                Score = $"{(us > them ? "W" : "L")} {Js.Text(us)}-{Js.Text(them)}{(shootout ? " SO" : overtime ? " OT" : "")}",
            };
            CoachBook.Judge(league, game, line, watched);
            Keep(c, game);
            c.CampGames++;
            if (c.CampGames < CampGames) return;
            c.Stage = "season";
            c.Line = "";
            if (c.Way == "top" && Ratings.Age(me, league.Season) <= 19 && Life.Of(league).Facts.Or("went-back", 0) == 0 && Elsewhere.CanGo(league))
            {
                Life.Of(league).Scene = new CareerMoment { Id = "go-back", Who = new JsMap<string>() };
                return;
            }
            if (Life.Of(league).Facts.Or("tryout", 0) == league.Season && c.Trust < TryoutBar)
            {
                Life.Of(league).Scene = new CareerMoment { Id = "tryout-cut", Who = new JsMap<string>() };
                return;
            }
            // (In between it's him or the other man, and it could go either way.)
            if ((c.Trust < LastCut || c.Trust < MadeIt && new Rng(Rng.DeriveSeed(league.Seed, "last-cut")).Chance(0.5)) && Elsewhere.CanGo(league))
            {
                Life.Of(league).Scene = new CareerMoment { Id = "last-cut", Who = new JsMap<string>() };
                return;
            }
            var spot = Spot(league, league.Teams[c.TeamId]);
            Tell(league, spot == "scratch" ? "You made the team. The twenty-third man: you'll watch most nights, and it's up to you how long." : $"You made the team, and you're in on opening night.");
        }
    }
}
