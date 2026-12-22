using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>How a new league is made.</summary>
    public sealed class NewLeague
    {
        public double Seed;
        public string Name = "Continental Hockey League";
        /// <summary>The first regular season played.</summary>
        public double Season = 2026;
        /// <summary>Who runs which team (the AI has the rest).</summary>
        public JsMap<string> Managers = new JsMap<string>();
        public AdvanceMode Advance = new AdvanceMode { Mode = "commissioner" };
        /// <summary>
        /// Where it begins: "re-sign" (the week before free agency, with the draft just over), "draft" (the entry draft) or
        /// "season" (opening night).
        /// </summary>
        public string Start = "re-sign";
        /// <summary>Teams draft their rosters from one pool first.</summary>
        public bool Fantasy;
    }

    /// <summary>Makes leagues: the twin of the league half of sim-core's generate.ts, start.ts and farmInit.ts.</summary>
    public static class LeagueMaker
    {
        // The overall wanted at each spot of a typical roster.
        private static readonly double[] ForwardTiers = { 81, 74, 68, 63 }, DefenseTiers = { 80, 77, 73, 70, 66, 63, 60 }, GoalieTiers = { 77, 68 };
        private const int GenerationalPlayers = 2;
        private static readonly string[] Forwards = { "LW", "C", "RW" }, Centers = { "C", "LW", "RW" };

        /// <summary>Make a league at the start that was chosen.</summary>
        public static League Create(NewLeague o)
        {
            if (o.Start == "season" && !o.Fantasy)
            {
                var ready = Generate(o, o.Season);
                // Scouts and this season's draft class are there from opening night, so managers can plan before the first game.
                Scouting.Init(ready);
                Drafts.EnsureClass(ready);
                return ready;
            }
            // The summer before: the league is as it was at the end of the previous season.
            var league = Generate(o, o.Season - 1);
            league.FreshStart = true;
            LeagueYear.Ensure(league, farm: !o.Fantasy);
            // The coming draft class plays a junior season, with every team's scouts watching.
            var day = league.Day;
            for (var d = 0; d < 160; d++)
            {
                league.Day = d;
                Prospects.GameDay(league);
                Scouting.Day(league);
            }
            league.Day = day;
            if (o.Fantasy) FantasyDrafts.Setup(league, o.Start);
            else OpenFreshOffseason(league, o.Start);
            return league;
        }

        /// <summary>Open the off-season of a league that hasn't played a season: nobody ages, and the weakest rosters pick first.</summary>
        internal static void OpenFreshOffseason(League league, string stage)
        {
            var strength = league.Teams.Keys().ToDictionary(id => id, id => Negotiation.ContenderScore(league, id));
            var table = Js.Sort(Standings.Of(league), (a, b) => strength[b.TeamId] - strength[a.TeamId]);
            Offseason.SetStrategies(league, table.Select(r => r.TeamId).ToList());
            var expiring = Offseason.Expiring(league);
            var (draft, prospects) = Drafts.Create(league, table, league.Season, false);
            foreach (var p in prospects) league.Players[p.Id] = p;
            league.Schedule = new List<ScheduledGame>();
            league.Playoffs = null;
            league.Negotiations = new JsMap<NegotiationState>();
            league.Phase = "offseason";
            league.Offseason = new OffseasonState { Season = league.Season, Stage = "draft", Draft = draft, Expiring = expiring };
            if (stage != "re-sign") return;
            // The draft happens now; the re-signing week opens with nothing decided.
            Drafts.Run(league, true);
            Offseason.FinishDraft(league);
            league.Offseason.Stage = "re-sign";
            league.Offseason.ResignDay = 1;
        }

        /// <summary>Stock every farm team that hasn't been.</summary>
        internal static void StockFarms(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"farm-init:{Js.Text(league.Season)}"));
            var n = 0;
            foreach (var team in league.Teams.Values())
            {
                Farm.Affiliate(league, team);
                if (team.FarmStocked == true) continue;
                team.FarmStocked = true;
                foreach (var (positions, count) in new[] { (Centers, Farm.Target('F')), (new[] { "D" }, Farm.Target('D')), (new[] { "G" }, Farm.Target('G')) })
                    for (var i = 0; i < count; i++)
                    {
                        var pos = rng.Pick(positions);
                        var a = rng.Int(20, 29);
                        // A few points below NHL depth players, the younger ones with some upside.
                        var p = Generator.Player(rng, pos, pos == "G" ? rng.Normal(64, 3) : rng.Normal(58, 3.5), league.Season, a);
                        p.Id = $"farm{Js.Text(league.Season)}-{team.Id}-{n++}";
                        p.TeamId = team.Id;
                        p.Farm = true;
                        var years = a <= 23 ? rng.Int(1, 3) : rng.Int(1, 2);
                        p.Contract = new Contract { Salary = Contracts.MinSalary, YearsLeft = years, Kind = a <= 22 ? "ELC" : "standard", ExpiresAs = a + years >= 27 ? "UFA" : "RFA" };
                        league.Players[p.Id] = p;
                        team.Roster.Add(p.Id);
                    }
            }
        }

        /// <summary>A league at opening night, before anything a season needs is added.</summary>
        public static League Generate(NewLeague o, double season)
        {
            var rng = new Rng(Rng.DeriveSeed(o.Seed, "generate"));
            var made = 0;
            Player Make(Rng from, string pos, double target, double? age = null, string? archetype = null)
            {
                var p = Generator.Player(from, pos, target, season, age, archetype);
                p.Id = $"p{++made}";
                return p;
            }
            var players = new JsMap<Player>();
            var teams = new JsMap<Team>();
            var withStar = new HashSet<string>(rng.Shuffle(Names.Franchises.Select(f => f.Abbr).ToList()).Take(GenerationalPlayers));
            foreach (var f in Names.Franchises)
            {
                var teamRng = rng.Child(f.Abbr);
                var strength = teamRng.Normal(0, 1.6); // some teams are just better
                var roster = new List<Player>();
                void Add(string pos, double target)
                {
                    // Now and then a star on a top line.
                    double star = target >= 80 && teamRng.Chance(0.1) ? teamRng.Int(3, 6) : 0;
                    var p = Make(teamRng, pos, target + strength + star + teamRng.Normal(0, 2.5));
                    p.TeamId = f.Abbr;
                    roster.Add(p);
                }
                foreach (var tier in ForwardTiers)
                    foreach (var pos in Forwards) Add(pos, tier);
                // A couple of teams start with a once-a-generation player on the top line.
                if (withStar.Contains(f.Abbr))
                {
                    var slot = (int)teamRng.Int(0, 2);
                    var level = teamRng.Normal(94.5, 1.2);
                    var star = Make(teamRng, roster[slot].Pos, level, teamRng.Int(21, 28), "Generational");
                    star.TeamId = f.Abbr;
                    roster[slot] = star;
                }
                Add(teamRng.Pick(Forwards), 60);
                Add(teamRng.Pick(Forwards), 59);
                foreach (var tier in DefenseTiers) Add("D", tier);
                foreach (var tier in GoalieTiers) Add("G", tier);

                // Under the cap, by trimming everyone's contract a little.
                const double cap = 104_000_000;
                double payroll = 0;
                foreach (var p in roster) payroll += p.Contract?.Salary ?? 0;
                if (payroll > cap * 0.97)
                {
                    var scale = cap * 0.95 / payroll;
                    foreach (var p in roster)
                        if (p.Contract != null && p.Contract.Kind == "standard") p.Contract.Salary = Math.Max(775_000, Contracts.Round25K(p.Contract.Salary * scale));
                }
                foreach (var p in roster) players[p.Id] = p;
                var tactics = Systems.Suggest(roster.Where(p => p.Pos != "G").ToList());
                teams[f.Abbr] = new Team
                {
                    Id = f.Abbr, City = f.City, Name = f.Name, Abbr = f.Abbr, Colors = (f.Color1, f.Color2), Conference = f.Conference, Division = f.Division,
                    Controller = o.Managers.TryGet(f.Abbr, out var user) && user.Length > 0 ? new TeamController { Kind = "human", UserId = user } : new TeamController { Kind = "ai", Strategy = strength > 1.5 ? "contend" : strength < -1.5 ? "rebuild" : "balanced" },
                    Roster = roster.Select(p => p.Id).ToList(), Tactics = tactics, Lines = Lineups.Auto(roster, tactics),
                };
            }

            // Depth players looking for work.
            var faRng = rng.Child("free-agents");
            for (var i = 0; i < 70; i++)
            {
                var pos = i < 6 ? "G" : faRng.Pick(new[] { "C", "LW", "RW", "D", "D" });
                var p = Make(faRng, pos, faRng.Normal(60, 3));
                p.Contract = null;
                players[p.Id] = p;
            }

            // Each team has a few prospects in junior and the minors.
            var prRng = rng.Child("prospects");
            var prospects = 0;
            foreach (var t in teams.Values())
            {
                t.Prospects = new List<string>();
                for (var i = 0; i < 4; i++)
                {
                    var pos = prRng.Pick(new[] { "C", "LW", "RW", "D", "D", "G" });
                    var a = prRng.Int(18, 21);
                    var potential = Math.Min(95, Math.Max(55, prRng.Normal(69, 6)));
                    var archetype = Generator.ArchetypeFor(prRng, pos, potential);
                    if (archetype != null && Ratings.ArchetypeCeiling(archetype) is double ceiling) potential = Math.Min(potential, ceiling);
                    var p = Make(prRng, pos, potential - (24 - a) * 3.2 + 4, a, archetype);
                    p.Id = $"pr{++prospects}";
                    var round = potential >= 76 ? 1 : potential >= 71 ? 2 : potential >= 66 ? prRng.Int(3, 4) : prRng.Int(5, 7);
                    p.Draft = new DraftedAs { Season = season - Math.Max(1, a - 17), Round = round, Overall = (round - 1) * 32 + prRng.Int(1, 32), TeamId = t.Id };
                    p.Hidden.Potential = Js.Round(Math.Max(Ratings.Overall(p), potential));
                    p.Contract = null;
                    p.ProspectOf = t.Id;
                    players[p.Id] = p;
                    t.Prospects.Add(p.Id);
                }
            }

            var league = new League
            {
                Id = $"league-{Js.Text(o.Seed)}", Name = o.Name, Seed = o.Seed, Season = season, Phase = "regular-season",
                Settings = new LeagueSettings { GamesPerTeam = 82, SalaryCap = 104_000_000, SalaryFloor = 76_900_000, Advance = o.Advance, HomeIce = 1.04 },
                Teams = teams, Players = players, Offseason = null, CareerStats = new JsMap<List<CareerLine>>(), Retired = new JsMap<RetiredPlayer>(),
            };
            Staff.Init(league);
            Finances.Init(league);
            RatingAnchor Anchor(bool skaters, bool goalies)
            {
                var (mean, sd) = Generator.Talent(league, skaters, goalies);
                return new RatingAnchor { Mean = mean, Sd = sd };
            }
            var all = Anchor(true, true);
            (league.Settings.TalentAnchor, league.Settings.TalentSpread) = (all.Mean, all.Sd);
            league.Settings.SkaterAnchor = Anchor(true, false);
            league.Settings.GoalieAnchor = Anchor(false, true);
            league.Schedule = ScheduleMaker.Build(teams.Values(), new Rng(Rng.DeriveSeed(o.Seed, $"schedule:{Js.Text(season)}")));
            return league;
        }
    }
}
