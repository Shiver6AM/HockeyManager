using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// A career off the ice: nerve and nature, who's on his side, what he has promised and what's coming. What's said and chosen is in
    /// <see cref="Scenes"/>; here is what it does. The rule for all of it: within ten games it changes who he plays with, what he's asked to
    /// do, what his body can do, where he plays, or who's on his side.
    /// </summary>
    public static class Life
    {
        public const double Most = 100;
        public const int MostClocks = 4, MostPromises = 3, Week = 7;
        /// <summary>From here on he has a teammate's back, and the teammate has his.</summary>
        public const double Close = 45;
        private const double ChoicesKept = 120;

        public static readonly (string Id, string Low, string High)[] Natures =
        {
            ("hot", "Cool", "Hot"), ("open", "Keeps it in", "Says it"), ("team", "Your own game", "The team's game"), ("reckless", "Careful", "Reckless"),
        };

        /// <summary>His evenings, and what each is good for.</summary>
        public static readonly (string Id, string Name, string Text)[] Plans =
        {
            ("rest", "Rest", "Nerve comes back, and a sore body gets worse more slowly."),
            ("extra", "Stay after practice", "You learn a quarter more from every game. It takes a little nerve."),
            ("video", "Do their homework", "An evening with one opponent's video. You read the first game after it better."),
            ("mate", "Give it to somebody", "He'll think more of you. Close enough, and you play better together."),
            ("clock", "Deal with it", "Work on one thing that's coming, and it goes back."),
            ("home", "Stay in", "Somebody at home doesn't care how you played. It's the only rest that works when nothing goes in."),
        };

        /// <summary>His life, begun if the career is older than this part of the game.</summary>
        public static CareerLife Of(League league)
        {
            var c = league.Career!;
            if (c.Life != null) return c.Life;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, "career-people"));
            var last = Names.Pools.SelectMany(p => p.Last.Take(40)).Distinct().Where(n => n != Careers.Me(league).LastName).ToList();
            var life = new CareerLife { Nerve = 60, Plan = "extra", Nature = new JsMap<double>(), People = new JsMap<double>(), Names = new JsMap<string>(), Seen = new JsMap<double>(), Facts = new JsMap<double>() };
            foreach (var n in Natures) life.Nature[n.Id] = 0;
            foreach (var who in new[] { "gm", "press", "trainer", "agent" })
            {
                var name = rng.Pick(last);
                last.Remove(name);
                life.Names[who] = name;
            }
            return c.Life = life;
        }

        // ---- What moves ----

        internal static void Trust(Career c, double by)
        {
            by *= by > 0 ? Math.Min(1, (102 - c.Trust) / 65) : Math.Min(1, (c.Trust + 5) / 45);
            c.Trust = Tenth(Clamp(c.Trust + by, 0, 100));
        }

        internal static void Nerve(League league, double by)
        {
            var life = Of(league);
            var had = life.Nerve;
            life.Nerve = Tenth(Clamp(had + by, 0, Most));
            if (had <= 0 || life.Nerve > 0) return;
            // Nothing left. Mostly that shows; now and then a man with nothing left plays free.
            var free = new Rng(Rng.DeriveSeed(league.Seed, $"career-nerve:{Js.Text(life.Day)}")).Chance(0.2);
            foreach (var k in new[] { "Handling", "Passing", "OffIQ" }) Effect(league, "rating", free ? 4 : -5, 4, free ? "Nothing left to lose" : "Gripping the stick", key: k);
            Careers.Tell(league, free ? "You ran out of nerve, and it didn't matter. You played like a kid." : "You ran out of nerve. Everybody could see it.");
        }

        internal static void Lean(CareerLife life, string nature, double by) => life.Nature[nature] = Clamp(life.Nature.Or(nature, 0) + by, -100, 100);

        public static double Regard(CareerLife life, string who) => life.People.Or(who, 0);

        internal static void Regard(CareerLife life, string who, double by) => life.People[who] = Clamp(Regard(life, who) + by, -100, 100);

        /// <summary>For some games from the next: see <see cref="CareerEffect.Kind"/>. One of the same sort takes the place of the last.</summary>
        internal static void Effect(League league, string kind, double by, int games, string text, string? who = null, string? key = null)
        {
            var life = Of(league);
            life.Effects.RemoveAll(e => e.Kind == kind && e.Who == who && e.Key == key && (kind != "rating" || e.Text == text));
            life.Effects.Add(new CareerEffect { Kind = kind, By = by, Games = games, Text = text, Who = who, Key = key });
        }

        internal static double Sum(CareerLife? life, string kind, string? key = null) => life?.Effects.Where(e => e.Kind == kind && (key == null || e.Key == key)).Sum(e => e.By) ?? 0;

        internal static void Clock(League league, string id, string name, string text, double at, double of, string? who = null)
        {
            var life = Of(league);
            if (life.Clocks.Find(c => c.Id == id) is { } has)
            {
                has.At = Clamp(has.At + at, 0, has.Of);
                return;
            }
            if (life.Clocks.Count >= MostClocks) return;
            life.Clocks.Add(new CareerClock { Id = id, Name = name, Text = text, At = at, Of = of, Who = who });
        }

        internal static void Wind(CareerLife life, string id, double by)
        {
            if (life.Clocks.Find(c => c.Id == id) is not { } clock) return;
            clock.At = Clamp(clock.At + by, 0, clock.Of);
            if (clock.At <= 0) life.Clocks.Remove(clock);
        }

        private static double Clamp(double x, double least, double most) => Math.Max(least, Math.Min(most, x));
        private static double Tenth(double x) => Math.Round(x * 10) / 10;

        // ---- His evenings ----

        /// <summary>What his evenings go to from now on.</summary>
        public static void Plan(League league, string plan, string? who)
        {
            var life = Of(league);
            if (!Plans.Any(p => p.Id == plan)) throw new InvalidOperationException("There's no such evening");
            if (plan == "mate" && (who == null || Careers.MyTeam(league)?.Roster.Contains(who) != true || who == league.Career!.PlayerId)) throw new InvalidOperationException("Choose a teammate");
            if (plan == "clock" && !life.Clocks.Any(c => c.Id == who)) throw new InvalidOperationException("Choose what to deal with");
            if (plan == "home" && life.Facts.Or("home", 0) <= 0) throw new InvalidOperationException("There's nobody at home");
            (life.Plan, life.PlanWho) = (plan, plan is "mate" or "clock" ? who : null);
        }

        private static void Evening(League league)
        {
            var (c, life) = (league.Career!, Of(league));
            switch (life.Plan)
            {
                case "rest":
                    Nerve(league, 12);
                    Wind(life, "hip", -0.5);
                    break;
                case "extra":
                    Nerve(league, -2);
                    Trust(c, 0.6);
                    break;
                case "home":
                    Nerve(league, 10 + Math.Min(8, life.Facts.Or("dry", 0)));
                    Regard(life, "home", 7);
                    break;
                case "video":
                    foreach (var k in new[] { "OffIQ", "DefIQ" }) Effect(league, "rating", 3, 1, "You did their homework", key: k);
                    break;
                case "mate":
                    if (life.PlanWho is { } who && Careers.MyTeam(league)?.Roster.Contains(who) == true)
                    {
                        Regard(life, who, 9);
                        Nerve(league, 3);
                    }
                    else (life.Plan, life.PlanWho) = ("extra", null);
                    break;
                case "clock":
                    if (life.Clocks.Find(x => x.Id == life.PlanWho) is { } clock)
                    {
                        Wind(life, clock.Id, clock.Id == "secret" ? 0 : -2);
                        if (clock.Id == "trade") Trust(c, 1);
                        if (!life.Clocks.Contains(clock)) Careers.Tell(league, $"{clock.Name}: that's behind you.");
                    }
                    if (!life.Clocks.Any(x => x.Id == life.PlanWho)) (life.Plan, life.PlanWho) = ("extra", null);
                    break;
            }
        }

        // ---- Day by day ----

        /// <summary>After each day of the season. <paramref name="game"/> is his team's, or null for a day without one.</summary>
        internal static void AfterDay(League league, CareerGame? game)
        {
            var (c, life) = (league.Career!, Of(league));
            life.Day++;
            Openings.AfterDay(life);
            life.Nerve = Tenth(life.Nerve + (70 - life.Nerve) * 0.011); // (days do something by themselves)
            // Whoever has gone isn't his business any more.
            var team = Careers.MyTeam(league);
            if (team == null) return;
            life.Clocks.RemoveAll(x => x.Who != null && !team.Roster.Contains(x.Who));
            life.Effects.RemoveAll(x => x.Who != null && !team.Roster.Contains(x.Who));
            FindRival(league, team);
            People.AfterDay(league, team);
            if (game != null)
            {
                AfterGame(league, team, game);
                if (c.Games.Count > 0) Ticking(league, team, game);
                Marks.AfterGame(league, game);
                Callings.AfterGame(league, game);
                People.AfterGame(league, game);
            }
            Wants.Look(league);
            if ((int)life.Day % Week == 0) Evening(league);
            if (life.Scene == null) life.Scene = Scenes.Next(league);
        }

        /// <summary>Who wants the same job: the nearest to him at his position, and better if there's a choice.</summary>
        private static void FindRival(League league, Team team)
        {
            var life = Of(league);
            var me = Careers.Me(league);
            if (life.Rival is { } has && team.Roster.Contains(has) && league.Players[has].Farm != true) return;
            var mine = Ratings.Overall(me);
            life.Rival = Farm.NhlRoster(league, team).Where(p => p.Id != me.Id && !Elsewhere.Extra(p.Id) && p.Pos == me.Pos).OrderBy(p => Math.Abs(Ratings.Overall(p) - mine - 1)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault()?.Id;
        }

        /// <summary>After a game of his in another league.</summary>
        internal static void AfterGameThere(League league, CareerGame game)
        {
            var (c, life) = (league.Career!, Of(league));
            var there = game.How is "played" or "simmed";
            AfterGame(league, league.Teams[c.TeamId], game);
            Wind(life, "again", there ? 0.3 : -0.1);
            if (there) Wind(life, "hip", life.Effects.Any(e => e.Text is "Playing on it" or "You can't feel it" or "Nobody knows") ? 0.45 : -0.06);
            foreach (var clock in life.Clocks.Where(x => x.At >= x.Of && x.Id is "again" or "hip").ToList())
            {
                life.Clocks.Remove(clock);
                Full(league, league.Teams[c.TeamId], clock);
            }
            Marks.AfterGame(league, game);
            Callings.AfterGame(league, game);
            People.AfterGame(league, game);
            Wants.Look(league);
        }

        private static void AfterGame(League league, Team team, CareerGame game)
        {
            var (c, life) = (league.Career!, Of(league));
            var won = game.Score.StartsWith("W", StringComparison.Ordinal);
            if (game.How is "scratched") Nerve(league, -3);
            else if (game.How is "played" or "simmed")
            {
                Nerve(league, (won ? 1.2 : -1.6) + game.Goals * 2.5 + game.Assists - (game.Goals + game.Assists == 0 ? 0.6 : 0));
                // A shift together is worth something, and a goal together more.
                var unit = team.Lines.Forwards.Concat(team.Lines.Defense).FirstOrDefault(u => u.Contains(c.PlayerId));
                foreach (var id in unit ?? new List<string>())
                    if (id != c.PlayerId && !Elsewhere.Extra(id)) Regard(life, id, 0.5 + (game.Goals + game.Assists) * 0.5);
                foreach (var e in life.Effects) e.Games--;
                life.Effects.RemoveAll(e => e.Games <= 0);
            }
            Routines.AfterGame(league, game, won);
            life.Facts["dry"] = game.Goals + game.Assists > 0 ? 0 : life.Facts.Or("dry", 0) + (game.How is "played" or "simmed" ? 1 : 0);
        }

        // ---- What's coming ----

        private static void Ticking(League league, Team team, CareerGame game)
        {
            var (c, life, me) = (league.Career!, Of(league), Careers.Me(league));
            var won = game.Score.StartsWith("W", StringComparison.Ordinal);
            var season = c.Games.Where(g => g.Season == league.Season && g.How != "camp").ToList();
            // The coach's job is on the line when nobody wins for him.
            var last = season.Skip(Math.Max(0, season.Count - 8)).ToList();
            var lost = last.Count(g => g.Score.StartsWith("L", StringComparison.Ordinal));
            if (last.Count == 8 && lost >= 6 && !life.Clocks.Any(x => x.Id == "coach") && life.Day - life.Facts.Or("fired", -200) > 120)
                Clock(league, "coach", "The coach's job", $"{Coach(team)} is fired, and somebody who has never seen you play takes over.", 2, 8);
            else Wind(life, "coach", won ? -0.9 : 0.6);
            Wind(life, "again", game.How is "played" or "simmed" ? 0.3 : -0.1);
            Wind(life, "trade", game.How == "scratched" ? 0.35 : 0.08);
            if (game.How is "played" or "simmed")
            {
                // (It only gets worse while he plays on it. Left alone it mends, slowly.)
                Wind(life, "hip", life.Effects.Any(e => e.Text is "Playing on it" or "You can't feel it" or "Nobody knows") ? 0.45 : -0.06);
                Wind(life, "secret", 0.3);
            }
            foreach (var clock in life.Clocks.Where(x => x.At >= x.Of).ToList())
            {
                life.Clocks.Remove(clock);
                Full(league, team, clock);
            }
        }

        public static string Coach(Team team) => team.Staff != null && team.Staff.TryGet("coach", out var s) ? s.Name.Split(' ').Last() : "The coach";

        private static void Full(League league, Team team, CareerClock clock)
        {
            var (c, life, me) = (league.Career!, Of(league), Careers.Me(league));
            switch (clock.Id)
            {
                case "coach":
                    Fire(league, team);
                    break;
                case "trade" when Trades.WindowClosed(league) == null:
                    // (He's asked, if his contract says so or if he can afford to say no.)
                    if (c.Business?.NoTrade == true || c.Business?.Saved >= (me.Contract?.Salary ?? double.MaxValue)) life.Scene = new CareerMoment { Id = "waive", Who = new JsMap<string>() };
                    else Trade(league, team);
                    break;
                case "again":
                    me.Injury = new Injury { Type = "Concussion", Severity = "long-term", DaysLeft = 90, SinceDay = league.Day };
                    Body.Wear(league, "head", 22);
                    Careers.Tell(league, "It wasn't even a hard one. You don't remember it. You don't remember the drive home either, and there wasn't one.");
                    break;
                case "hip":
                    me.Injury = new Injury { Type = "Hip", Severity = "serious", DaysLeft = 30, SinceDay = league.Day };
                    me.Skater!.Skating = Math.Max(25, me.Skater.Skating - 2);
                    Careers.Tell(league, "The hip went. A month, and you won't get all of it back.");
                    break;
                case "secret" when clock.Who is { } id && league.Players.TryGet(id, out var p):
                    p.Injury = new Injury { Type = "Concussion", Severity = "major", DaysLeft = 70, SinceDay = league.Day };
                    life.Facts["collapsed"] = 1;
                    life.Facts["knew"] = 1;
                    Nerve(league, -15);
                    Careers.Tell(league, $"{p.LastName} went down in the corner and didn't get up for a long time. You knew.");
                    break;
            }
        }

        /// <summary>The coach goes, the best man who's free comes, and everybody starts again.</summary>
        internal static void Fire(League league, Team team)
        {
            var (c, life) = (league.Career!, Of(league));
            var old = Coach(team);
            var best = league.StaffPool?.Where(s => s.Role == "coach").OrderByDescending(s => s.Rating).FirstOrDefault();
            if (best == null) return;
            Staff.Hire(league, team, best.Id);
            c.Trust = Tenth(50 + (c.Trust - 50) * 0.15);
            life.Promises.RemoveAll(p => p.To == "coach");
            life.Effects.RemoveAll(e => e.Kind is "line" or "job" or "mate");
            life.Facts["fired"] = life.Day;
            life.Facts["newcoach"] = 1;
            News.Add(league, "team", $"{team.City} fire {old}. {best.Name} takes over", new List<string> { team.Id });
            Careers.Tell(league, $"{old} was fired. {best.Name} is the coach now, and knows nothing about you.");
        }

        /// <summary>He's traded, for somebody as good at the same job.</summary>
        internal static void Trade(League league, Team team, Team? to = null)
        {
            var (life, me) = (Of(league), Careers.Me(league));
            if (league.Phase != "regular-season" || Trades.WindowClosed(league) != null) return;
            var (mine, pay) = (Ratings.Overall(me), me.Contract?.Salary ?? 0);
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-trade:{Js.Text(league.Season)}:{Js.Text(life.Day)}"));
            var found = league.Teams.Values().Where(t => to == null ? t.Id != team.Id : t == to)
                .SelectMany(t => Farm.NhlRoster(league, t).Where(p => Ratings.Group(p) == Ratings.Group(me) && p.Injury == null && p.Contract != null).Select(p => (Team: t, Player: p)))
                .OrderBy(x => Math.Abs(Ratings.Overall(x.Player) - mine) * 2 + Math.Abs(x.Player.Contract!.Salary - pay) / 1e6 + rng.Next() * 3).First();
            Trades.Execute(league, team.Id, found.Team.Id, new List<TradeAsset> { Trades.PlayerAsset(me.Id) }, new List<TradeAsset> { Trades.PlayerAsset(found.Player.Id) });
            Farm.Balance(league, team);
            Farm.Balance(league, found.Team);
            Careers.Tell(league, $"You were traded to {found.Team.City} for {found.Player.LastName}.");
            life.Facts["traded"] = 1;
        }

        /// <summary>A friend goes to the best team that'll have him, for somebody as good.</summary>
        internal static void Away(League league, Team team, Player man)
        {
            if (Trades.WindowClosed(league) != null || man.TeamId != team.Id) return;
            var (his, pay) = (Ratings.Overall(man), man.Contract?.Salary ?? 0);
            var best = Standings.Of(league).Where(r => r.TeamId != team.Id).OrderByDescending(r => r.Pts).Take(4).Select(r => league.Teams[r.TeamId]).ToList();
            var found = best.SelectMany(t => Farm.NhlRoster(league, t).Where(p => Ratings.Group(p) == Ratings.Group(man) && p.Injury == null && p.Contract != null).Select(p => (Team: t, Player: p)))
                .OrderBy(x => Math.Abs(Ratings.Overall(x.Player) - his) * 2 + Math.Abs(x.Player.Contract!.Salary - pay) / 1e6).ThenBy(x => x.Player.Id, StringComparer.Ordinal).First();
            Trades.Execute(league, team.Id, found.Team.Id, new List<TradeAsset> { Trades.PlayerAsset(man.Id) }, new List<TradeAsset> { Trades.PlayerAsset(found.Player.Id) });
            Farm.Balance(league, team);
            Farm.Balance(league, found.Team);
            Careers.Tell(league, $"{man.LastName} was traded to {found.Team.City} for {found.Player.LastName}.");
        }

        /// <summary>He's with somebody else now: what was between him and the old place is over.</summary>
        internal static void NewTeam(League league, string from)
        {
            if (league.Career!.Life is not { } life) return;
            // (Traded by people who didn't ask him, or let go in the summer.)
            if (life.Facts.Or("leaving", 0) != 1 && from != "") Marks.Give(league, "grudge", team: from);
            life.Facts["leaving"] = 0;
            life.Promises.RemoveAll(p => p.To == "coach");
            life.Clocks.RemoveAll(x => x.Id is "coach" or "trade" or "secret");
            life.Effects.RemoveAll(e => e.Kind is "line" or "job" or "mate");
            life.Rival = null;
            life.People["gm"] = 0;
            People.NewTeam(league);
        }

        /// <summary>Down to the farm, or back up: another coach, and another room. (Nobody has let him go, so there's nothing to hold against them.)</summary>
        internal static void Moved(League league)
        {
            if (league.Career!.Life is not { } life) return;
            life.Promises.RemoveAll(p => p.To == "coach");
            life.Clocks.RemoveAll(x => x.Id is "coach" or "trade" or "secret");
            life.Effects.RemoveAll(e => e.Kind is "line" or "job" or "mate");
            (life.Rival, life.Vote, life.Scene) = (null, null, null);
            if (life.Plan is "mate" or "clock") (life.Plan, life.PlanWho) = ("extra", null);
        }

        /// <summary>A new season: what was a year ago is forgotten, most of it.</summary>
        internal static void NewSeason(League league)
        {
            var life = Of(league);
            Marks.NewSeason(league);
            Callings.NewSeason(league);
            People.NewSeason(league);
            life.Promises.Clear();
            life.Effects.Clear();
            life.Clocks.RemoveAll(x => x.Id != "hip");
            life.Rival = null;
            Becoming.NewSeason(league);
            life.Nerve = Tenth(life.Nerve + (70 - life.Nerve) * 0.7);
            life.Facts["dry"] = 0;
            foreach (var k in life.People.Keys().ToList()) life.People[k] = Tenth(life.People[k] * 0.8);
            if (life.Plan is "mate" or "clock") (life.Plan, life.PlanWho) = ("extra", null);
        }

        // ---- His word ----

        internal static bool Promise(League league, CareerPromise p)
        {
            var life = Of(league);
            if (life.Promises.Count >= MostPromises) return false;
            life.Promises.RemoveAll(x => x.Kind == p.Kind && x.To == p.To);
            life.Promises.Add(p);
            return true;
        }

        /// <summary>Did he do on this night what he'd said he would?</summary>
        /// <param name="saw">The match was watched. If not, there's only the box score to go by.</param>
        internal static bool Kept(string kind, Func<string, double> n, bool saw) => kind switch
        {
            "back" => saw ? n("rushes") < 2 || n("back") / n("rushes") >= 0.7 : n("goals-against") == 0,
            "hits" => n("hits") >= 2,
            "shoot" => n("shots") >= 2,
            "blocks" => n("blocks") >= 1,
            "clean" => n("penalties") == 0 && n("giveaways-own-end") <= 1,
            "short" => saw ? n("long-shifts") == 0 : n("penalties") == 0,
            "setup" => saw ? n("set-ups") >= 1 : n("assists") >= 1 || n("goals-for") >= 1,
            "draws" => n("draws-won") >= n("draws-lost"),
            _ => n("goals") + n("assists") >= 1,
        };

        private static readonly (string Kind, double Rate)[] Usual =
        {
            ("back", 0.55), ("hits", 0.4), ("shoot", 0.45), ("blocks", 0.5), ("clean", 0.65), ("short", 0.6), ("setup", 0.4), ("draws", 0.45), ("points", 0.35),
        };

        /// <summary>How many of the next so many games he'd have to do it in for it to be worth promising: a little more than he does now.</summary>
        internal static int Need(CareerLife life, string kind, int games) =>
            (int)Clamp(Math.Round(games * (life.Facts.Or("does:" + kind, Usual.First(u => u.Kind == kind).Rate) + 0.04)), 1, games - 1);

        /// <summary>After a game he played in: count what he'd promised, and settle what's settled.</summary>
        internal static void Count(League league, Func<string, double> n, bool saw)
        {
            if (league.Career!.Life is not { } life) return;
            foreach (var (kind, usual) in Usual)
            {
                var does = life.Facts.Or("does:" + kind, usual);
                life.Facts["does:" + kind] = Math.Round((does + ((Kept(kind, n, saw) ? 1 : 0) - does) * 0.07) * 1000) / 1000;
            }
            foreach (var p in life.Promises.ToList())
            {
                p.Played++;
                if (Kept(p.Kind, n, saw)) p.Done++;
                var kept = p.Done >= p.Need;
                if (!kept && p.Done + (p.Games - p.Played) >= p.Need) continue;
                life.Promises.Remove(p);
                if (kept) life.Kept++;
                else life.Broken++;
                Nerve(league, kept ? 8 : -6);
                Careers.Tell(league, Scenes.Settle(league, p, kept));
            }
        }

        internal static void Chose(League league, CareerChoice x)
        {
            var life = Of(league);
            life.Choices.Add(x);
            if (life.Choices.Count > ChoicesKept) life.Choices.RemoveAt(0);
        }
    }
}
