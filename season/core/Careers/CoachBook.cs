using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What the coach asks of him tonight.</summary>
    public sealed class NightJob
    {
        /// <summary>"short", "back", "draws", "hits", "star", "clean", "shoot" or "setup".</summary>
        public string Kind = "";
        public string Text = "";
        /// <summary>The man he's out there against, for "star".</summary>
        public string? Against;
        public double Need;
    }

    /// <summary>
    /// What a game was worth: the coach's job for the night and what he noticed, which moves his trust, and what the player learned from it. All of
    /// it is counted from what happened (match/core/Career/Watcher.cs, or a simmed game's box score), and he's paid for doing his job, not for goals.
    /// </summary>
    public static class CoachBook
    {
        private const double JobPays = 110;

        /// <summary>Tonight's job: the same however often it's asked for.</summary>
        public static NightJob Job(League league, ScheduledGame g)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            var rng = new Rng(Rng.DeriveSeed(GameDay.Seed(league, g.Id), "career-job"));
            var other = league.Teams[g.Home == c.TeamId ? g.Away : g.Home];
            var much = c.Minutes / 20; // (short periods have fewer of everything)
            double Few(double n) => Math.Max(1, Math.Round(n * Math.Pow(much, 0.6)));
            var kinds = new List<string> { "short", "back", "back", "clean" };
            if (me.Pos == "C") kinds.Add("draws");
            if (me.Archetype is "Grinder" or "Enforcer" or "Power Forward" or "Shutdown D") kinds.AddRange(new[] { "hits", "hits" });
            if (me.Archetype is "Sniper" or "Speedster" or "Power Forward" or "Offensive D") kinds.AddRange(new[] { "shoot", "shoot" });
            if (me.Archetype is "Playmaker" or "Offensive D" or "Two-Way D") kinds.AddRange(new[] { "setup", "setup" });
            if (c.Stage != "camp" && (c.Trust >= 55 || me.Archetype is "Two-Way" or "Shutdown D")) kinds.AddRange(new[] { "star", "star" });
            var job = new NightJob { Kind = rng.Pick(kinds) };
            // (What they've agreed on goes before what he feels like asking.)
            if (c.Life?.Effects.Find(e => e.Kind == "job")?.Key is { } agreed) job.Kind = agreed;
            switch (job.Kind)
            {
                case "short":
                    job.Need = 55;
                    job.Text = "Short shifts tonight. Under 55 seconds, and nobody over 75.";
                    break;
                case "back":
                    job.Need = 0.7;
                    job.Text = "Be the first one back. When they cross our line I want you there, seven times out of ten.";
                    break;
                case "clean":
                    job.Text = "Nothing in our own end. Don't give one away there, and stay out of the box.";
                    break;
                case "draws":
                    job.Need = 0.5;
                    job.Text = "Win your draws. Half of them, at least.";
                    break;
                case "hits":
                    job.Need = Few(4);
                    job.Text = $"Finish your checks. I want to see {Js.Text(job.Need)} good one{(job.Need == 1 ? "" : "s")}.";
                    break;
                case "shoot":
                    job.Need = Few(3);
                    job.Text = $"You pass up shots. {Js.Text(job.Need)} on net tonight.";
                    break;
                case "setup":
                    job.Need = Few(2.5);
                    job.Text = $"Find people. {(job.Need == 1 ? "One pass that turns" : $"{Js.Text(job.Need)} passes that turn")} into a shot.";
                    break;
                default:
                {
                    var star = Farm.ActiveRoster(league, other).Where(p => p.Pos != "G" && p.Pos != "D").OrderByDescending(Ratings.Overall).First();
                    (job.Against, job.Text) = (star.Id, $"You're out there against {star.LastName}. He doesn't score while you're on.");
                    break;
                }
            }
            return job;
        }

        /// <summary>Did he? Null when there was nothing to judge it by.</summary>
        private static bool? Did(NightJob job, Func<string, double> n) => job.Kind switch
        {
            "short" => n("shifts") < 3 ? (bool?)null : n("shift-seconds") / n("shifts") <= job.Need && n("long-shifts") == 0,
            "back" => n("rushes") < 2 ? (bool?)null : n("back") / n("rushes") >= job.Need,
            "clean" => n("giveaways-own-end") == 0 && n("penalties") == 0,
            "draws" => n("draws-won") + n("draws-lost") < 2 ? (bool?)null : n("draws-won") / (n("draws-won") + n("draws-lost")) >= job.Need,
            "hits" => n("hits") >= job.Need,
            "shoot" => n("shots") >= job.Need,
            "setup" => n("set-ups") >= job.Need,
            _ => n("star-goals-on") == 0,
        };

        /// <summary>What each kind of player is paid half as much again for.</summary>
        private static string[] Trade(string archetype) => archetype switch
        {
            "Sniper" => new[] { "shots", "goals" }, "Playmaker" => new[] { "set-ups", "passes-made", "assists" }, "Power Forward" => new[] { "hits", "shots" }, "Two-Way" => new[] { "back", "takeaways", "draws-won" },
            "Speedster" => new[] { "shots", "back" }, "Grinder" => new[] { "hits", "blocks", "good-shifts" }, "Enforcer" => new[] { "hits", "good-shifts", "fights" }, "Offensive D" => new[] { "set-ups", "shots", "passes-made" },
            "Shutdown D" => new[] { "blocks", "back", "hits" }, _ => new[] { "passes-made", "back", "blocks" },
        };

        /// <summary>Judge a game: fills in what he did, learned and was told, and moves his experience and the coach's trust.</summary>
        /// <param name="line">His line in the box score.</param>
        /// <param name="watched">What the match saw, or null for a game that was simmed.</param>
        internal static void Judge(League league, CareerGame game, SkaterGameLine? line, string? watched)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            var (n, moments, minutes) = Read(watched);
            double N(string key) => n.TryGetValue(key, out var x) ? x : 0;
            line ??= new SkaterGameLine();
            (game.Goals, game.Assists, game.Toi) = (line.G, line.A, line.Toi);
            var saw = watched != null;
            if (!saw)
            {
                (n["hits"], n["blocks"], n["shots"], n["goals"], n["assists"], n["draws-won"], n["draws-lost"], n["penalties"]) = (line.Hits, line.Blk, line.Sog, line.G, line.A, line.Fow, line.Fol, Math.Floor((line.Pim >= 5 && line.Pim % 2 == 1 ? line.Pim - 5 : line.Pim) / 2));
                n["fights"] = line.Pim >= 5 && line.Pim % 2 == 1 ? 1 : 0; // (nothing else is an odd number of minutes)
                (n["goals-for"], n["goals-against"]) = (Math.Max(0, line.Pm), Math.Max(0, -line.Pm));
                minutes = 20;
            }
            Life.Count(league, N, saw);
            n["good-shifts"] = Math.Max(0, N("shifts") - N("long-shifts") - N("slow-off"));
            // Everything is counted as if periods were twenty minutes, so that nobody learns faster by playing longer ones.
            var scale = 20 / Math.Max(1, minutes);
            var trade = Trade(me.Archetype);
            var learned = new List<CareerLearned>();
            void Pay(string key, double each, Func<double, string> text)
            {
                var count = N(key);
                if (count <= 0) return;
                // The same trick pays less each time.
                var xp = each * (1 - Math.Pow(0.85, count * scale)) / 0.15 * (trade.Contains(key) ? 1.5 : 1) / (key is "goals" or "assists" ? Math.Max(1, scale * 0.6) : 1);
                learned.Add(new CareerLearned { Text = text(count), Xp = Js.Round(xp) });
            }
            void Cost(string key, double each, Func<double, string> text)
            {
                var count = N(key);
                if (count > 0) learned.Add(new CareerLearned { Text = text(count), Xp = -Js.Round(Math.Min(60, each * count)) });
            }
            static string S(double x, string one, string many) => $"{Js.Text(x)} {(x == 1 ? one : many)}";
            learned.Add(new CareerLearned { Text = "You dressed", Xp = saw ? 40 : 60 });
            Pay("good-shifts", 4, x => $"{Js.Text(x)} of {S(N("shifts"), "shift", "shifts")} the right length");
            Pay("back", 8, x => $"Back in time on {Js.Text(x)} of their {S(N("rushes"), "rush", "rushes")}");
            Pay("set-ups", 16, x => S(x, "pass that became a shot", "passes that became shots"));
            Pay("passes-made", 2, x => $"{Js.Text(x)} of {S(N("passes"), "pass", "passes")} found their man");
            Pay("takeaways", 11, x => $"Took it off them {(x == 1 ? "once" : $"{Js.Text(x)} times")}");
            Pay("blocks", 13, x => S(x, "shot blocked", "shots blocked"));
            Pay("hits", 9, x => S(x, "hit", "hits"));
            Pay("fights", 14, x => x == 1 ? "Dropped the gloves" : $"Dropped the gloves {Js.Text(x)} times");
            Pay("draws-won", 8, x => $"Won {Js.Text(x)} of {S(N("draws-won") + N("draws-lost"), "draw", "draws")}");
            Pay("shots", 8, x => S(x, "shot on net", "shots on net"));
            Pay("goals-for", 14, x => $"On the ice for {S(x, "goal", "goals")}");
            Pay("goals", 30, x => S(x, "goal", "goals"));
            Pay("assists", 24, x => S(x, "assist", "assists"));
            Cost("giveaways-own-end", 8, x => $"Gave it away in your own end {(x == 1 ? "once" : $"{Js.Text(x)} times")}");
            Cost("on-him", 25, x => $"{S(x, "goal", "goals")} against that {(x == 1 ? "was" : "were")} on you");
            Cost("penalties", 15, x => S(x, "penalty", "penalties"));
            Cost("long-shifts", 8, x => $"{S(x, "shift", "shifts")} too long");

            var g = game.How == "camp" ? Careers.CampGame(league) : new ScheduledGame { Id = game.Id ?? 0, Home = game.Home ? c.TeamId : game.Opponent, Away = game.Home ? game.Opponent : c.TeamId };
            var job = Job(league, g);
            var did = saw ? Did(job, N) : null;
            (game.Job, game.Done) = (job.Text, did);
            Callings.Count(league, game, N, saw, did);
            if (did == true) learned.Add(new CareerLearned { Text = "You did what he asked", Xp = JobPays });
            if (c.Life?.Effects.FirstOrDefault(e => e.Kind == "learn") is { } more) learned.Add(new CareerLearned { Text = more.Text, Xp = Js.Round(Math.Max(30, learned.Sum(x => x.Xp)) * more.By / 100) });
            if (c.Away != null) learned.Add(new CareerLearned { Text = Elsewhere.Teaches(c.Away.Kind).Why, Xp = Js.Round(Math.Max(30, learned.Sum(x => x.Xp)) * Elsewhere.Teaches(c.Away.Kind).By / 100) });
            if (c.Opening == "late-start") learned.Add(new CareerLearned { Text = "You're catching up", Xp = Js.Round(Math.Max(30, learned.Sum(x => x.Xp)) * 0.1) });
            if (c.Life?.Plan == "extra") learned.Add(new CareerLearned { Text = "Stayed after practice", Xp = Js.Round(Math.Max(30, learned.Sum(x => x.Xp)) * 0.25) });

            // The coach.
            double trust = 0;
            if (did != null) trust += did == true ? 3 : -1.5;
            if (N("rushes") >= 3) trust += (N("back") / N("rushes") - 0.6) * 4;
            var s = Math.Sqrt(scale);
            trust -= Math.Min(3, (N("long-shifts") + N("slow-off")) * 0.6 * s) + Math.Min(3, N("giveaways-own-end") * 0.6 * s) + N("on-him") * 1.2 + N("penalties") * 0.8;
            trust += Math.Min(2, (N("blocks") * 0.4 + N("hits") * 0.2 + N("takeaways") * 0.3 + N("set-ups") * 0.3) * s);
            // What a fight does for a team depends on when it is. Going after a man who has said no is never worth it.
            trust += moments.Count(m => m.Item1 == "fight-behind") * 1.2 - moments.Count(m => m.Item1 == "fight-ahead") * 1.5 - moments.Count(m => m.Item1 == "jumped") * 2;
            trust += line.G * 1.2 + line.A * 0.8 + N("goals-for") * 0.5 - N("goals-against") * 0.4;
            if (!saw) trust = trust * 0.4 - 0.1; // (a night he hardly remembers)
            trust = Math.Max(-8, Math.Min(8, trust));
            // (It's hard to be thought the best, and hard to be given up on.)
            trust = Openings.Seen(league, trust);
            trust *= trust > 0 ? Math.Min(1, (102 - c.Trust) / 65) : Math.Min(1, (c.Trust + 5) / 45);
            c.Trust = Math.Round(Math.Max(0, Math.Min(100, c.Trust + trust)) * 10) / 10;

            game.Learned = learned;
            game.Xp = Math.Max(30, learned.Sum(x => x.Xp));
            game.After = c.Trust;
            game.Notes = saw ? Notes(league, me, job, did, N, moments) : new List<CareerNote>();
            var before = Careers.LevelAt(c.Xp).Level;
            c.Xp += game.Xp;
            var now = Careers.LevelAt(c.Xp).Level;
            if (now > before) Careers.Tell(league, $"Level {now}. {(now - before == 1 ? "A skill point" : $"{now - before} skill points")} to spend.");
        }

        private static readonly string[] Periods = { "", "first", "second", "third" };

        /// <summary>At most three things the coach says, each about something that happened, the worst and the best of it.</summary>
        private static List<CareerNote> Notes(League league, Player me, NightJob job, bool? did, Func<string, double> n, List<(string Kind, int Period, int Second, double Value)> moments)
        {
            var all = new List<(double Weight, bool Good, string Text)>();
            string When((string Kind, int Period, int Second, double Value) m) => $"{(m.Period <= 3 ? $"In the {Periods[m.Period]}" : "In overtime")}, {m.Second / 60}:{m.Second % 60:00}";
            void Bad(double weight, string text) => all.Add((weight, false, text));
            void Good(double weight, string text) => all.Add((weight, true, text));
            var seen = new HashSet<string>();
            foreach (var m in moments)
            {
                var first = seen.Add(m.Kind);
                switch (m.Kind)
                {
                    case "goal-off-giveaway": Bad(9, $"{When(m)}: that goal started with your stick."); break;
                    case "goal-tired": Bad(8.5, $"{When(m)}: they scored and you'd been out there {Js.Text(m.Value)} seconds."); break;
                    case "goal-not-back": Bad(8, $"{When(m)}: they scored and you were the last one back."); break;
                    case "long-shift" when first: Bad(5 + n("long-shifts") * 0.5, n("long-shifts") > 1 ? $"{Js.Text(n("long-shifts"))} shifts over {75} seconds. The first was {Js.Text(m.Value)}." : $"{When(m)}: a shift of {Js.Text(m.Value)} seconds."); break;
                    case "slow-off" when first: Bad(4.5, $"{When(m)}: I called you off and you took the scenic route."); break;
                    case "giveaway" when first: Bad(4 + n("giveaways-own-end") * 0.7, n("giveaways-own-end") > 1 ? $"You gave it away {Js.Text(n("giveaways-own-end"))} times in our end." : $"{When(m)}: you gave it away in our own end."); break;
                    case "not-back" when first: Bad(3.5, $"{When(m)}: they were over our line and you were {Js.Text(m.Value)} metres behind it."); break;
                    case "penalty" when first: Bad(4, $"{When(m)}: we didn't need that penalty."); break;
                    case "jumped": Bad(8.2, $"{When(m)}: he told you no, and you went anyway. We killed that off without you."); break;
                    case "fight-ahead": Bad(5.5, $"{When(m)}: we were ahead, and you gave them five minutes without you."); break;
                    case "fight-behind": Good(4.6, $"{When(m)}: we had nothing going, and you dropped them. The bench stood up."); break;
                    case "goal" when first: Good(5, n("goals") > 1 ? $"{Js.Text(n("goals"))} goals. I'll take it." : "Good goal."); break;
                    case "assist" when first: Good(3.6, $"{When(m)}: that's a goal because you moved it."); break;
                    case "takeaway" when first: Good(3, $"{When(m)}: you took it off him in our end. That's the job."); break;
                }
            }
            if (n("rushes") >= 4 && n("back") / n("rushes") >= 0.8) Good(4.4, $"You were back {Js.Text(n("back"))} times out of {Js.Text(n("rushes"))}. I noticed.");
            if (n("blocks") >= 2) Good(4, $"{Js.Text(n("blocks"))} blocked shots. The bench noticed.");
            if (n("tries-for") >= 5 && n("tries-for") > n("tries-against") * 1.5) Good(3.8, "We had the puck when you were out there.");
            else if (n("tries-against") >= 6 && n("tries-against") > n("tries-for") * 1.8) Bad(3.8, "We spent your shifts in our own end.");
            if (did == true) Good(6, "You did what I asked. Thank you.");
            else if (did == false) Bad(6, job.Kind switch
            {
                "short" => $"I asked for short shifts. You averaged {Js.Text(Js.Round(n("shift-seconds") / Math.Max(1, n("shifts"))))} seconds.",
                "back" => $"I asked you to be back. It was {Js.Text(n("back"))} out of {Js.Text(n("rushes"))}.",
                "draws" => $"{Js.Text(n("draws-won"))} draws out of {Js.Text(n("draws-won") + n("draws-lost"))}. I asked for half.",
                "hits" => $"I asked for {Js.Text(job.Need)} hit{(job.Need == 1 ? "" : "s")}, and I counted {Js.Text(n("hits"))}.",
                "shoot" => $"I asked for {Js.Text(job.Need)} shot{(job.Need == 1 ? "" : "s")}, and there {(n("shots") == 1 ? "was one" : n("shots") == 0 ? "weren't any" : $"were {Js.Text(n("shots"))}")}.",
                "setup" => "I asked you to find people. You didn't look for them.",
                "star" => $"{(job.Against != null && league.Players.TryGet(job.Against, out var s) ? s.LastName : "Their man")} scored with you out there. That was the one thing.",
                _ => "I asked for a quiet night in our own end.",
            });
            // The two that matter most, and something good if there was anything.
            var said = all.OrderByDescending(x => x.Weight).Take(2).ToList();
            var good = all.Where(x => x.Good && !said.Contains(x)).OrderByDescending(x => x.Weight).Take(1);
            var notes = said.Concat(said.Any(x => x.Good) && said.Count == 2 && !said.All(x => x.Good) ? Enumerable.Empty<(double, bool, string)>() : good).Select(x => new CareerNote { Text = x.Item3, Good = x.Item2 }).ToList();
            if (notes.Count == 0) notes.Add(new CareerNote { Text = "Nothing to say about you tonight. That can be a good thing.", Good = true });
            return notes;
        }

        /// <summary>How often something happened in a game he played, as if periods were twenty minutes, or less than 0 if nobody counted.</summary>
        internal static double Counted(string? watched, string key)
        {
            var (n, _, minutes) = Read(watched);
            return n.Count == 0 ? -1 : (n.TryGetValue(key, out var x) ? x : 0) * 20 / Math.Max(1, minutes);
        }

        /// <summary>What the match's watcher wrote: {"minutes":5,"n":{"shifts":21},"m":[["long-shift",2,341,92]]}.</summary>
        private static (Dictionary<string, double> N, List<(string, int, int, double)> Moments, double Minutes) Read(string? watched)
        {
            var (n, moments, minutes) = (new Dictionary<string, double>(), new List<(string, int, int, double)>(), 20.0);
            if (watched == null) return (n, moments, minutes);
            try
            {
                var r = new JsReader(watched);
                r.BeginObject();
                while (r.NextKey() is string key)
                    switch (key)
                    {
                        case "minutes": minutes = Math.Max(1, Math.Min(20, r.Number())); break;
                        case "n":
                            r.BeginObject();
                            while (r.NextKey() is string of) n[of] = Math.Max(0, Math.Min(5000, r.Number()));
                            break;
                        case "m":
                            moments = r.List(x =>
                            {
                                x.BeginArray();
                                x.Item();
                                var kind = x.String();
                                x.Item();
                                var period = (int)Math.Max(1, x.Number());
                                x.Item();
                                var second = (int)x.Number();
                                x.Item();
                                var value = x.Number();
                                x.EndArray();
                                return (kind, period, second, value);
                            });
                            break;
                        default: r.Raw(); break;
                    }
                r.End();
            }
            catch (JsFormatException e)
            {
                throw new InvalidOperationException($"What was seen of this game can't be read: {e.Message}");
            }
            return (n, moments, minutes);
        }
    }
}
