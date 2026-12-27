using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Three things he wants, on tape in his stall. He writes them himself, from what his life has to offer, and then they get in each other's way: a
    /// deal that's better in every way is with the one team he swore he'd never play for. What he got of them is what his career is measured by.
    /// </summary>
    public static class Wants
    {
        public const int Most = 3;

        public static IEnumerable<CareerWant> On(CareerLife? life) => (life?.Wants ?? new List<CareerWant>()).Where(w => w.State == "open");

        private static string Points(League league, string id) => Js.Text(People.Points(league, id));

        /// <summary>The team in the big league he belongs to, wherever he's playing. (While he's on the farm he's one of the farm's, and so is his page.)</summary>
        private static string? Home(League league)
        {
            var id = league.Career!.Away is { } a ? (a.Kind is "farm" or "junior" ? a.Team : null) : league.Career.TeamId;
            return string.IsNullOrEmpty(id) || Elsewhere.Is(id) || !league.Teams.Has(id) ? null : id;
        }

        /// <summary>What he could write now. The same all season, so that he can think about it.</summary>
        public static List<CareerWant> Could(League league)
        {
            var (c, life, me) = (league.Career!, Life.Of(league), Careers.Me(league));
            var could = new List<CareerWant>();
            if (c.Ended != null || On(life).Count() >= Most) return could;
            void Want(string id, string text)
            {
                // (Not twice, and not what he has given up.)
                if ((life.Wants ?? new List<CareerWant>()).All(w => w.Id != id)) could.Add(new CareerWant { Id = id, Text = text, Season = league.Season, State = "open" });
            }
            var age = Ratings.Age(me, league.Season);
            var gone = Home(league);
            var lines = league.CareerStats != null && league.CareerStats.TryGet(me.Id, out var all) ? all : new List<CareerLine>();
            var city = !string.IsNullOrEmpty(gone) && league.Teams.TryGet(gone, out var team) ? team.City : null;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-wants:{Js.Text(league.Season)}"));

            if (city != null) Want($"win:{gone}", $"Win it here, in {city}");
            // Whoever let him go; and if nobody has, whoever is in the way every spring.
            var never = c.Marks?.FindLast(m => m.Id == "grudge" && m.Team != null)?.Team;
            if (never == null && city != null) never = rng.Pick(league.Teams.Values().Where(t => t.Id != gone && t.Division == league.Teams[gone!].Division).Select(t => t.Id).ToList());
            if (never != null && never != gone && !On(life).Any(w => w.Id.StartsWith("never:", StringComparison.Ordinal)) && league.Teams.TryGet(never, out var other)) Want($"never:{never}", $"Never play for {other.City}");
            if (life.Letter != "C" && age <= 33) Want($"letter:{Js.Text(Math.Max(25, age + 4))}", $"Captain before {Js.Text(Math.Max(25, age + 4))}");
            var best = lines.Select(l => l.Skater?.G ?? 0).DefaultIfEmpty(0).Max();
            var goals = me.Pos == "D" ? (best >= 18 ? 25 : best >= 8 ? 20 : 10) : best >= 45 ? 60 : best >= 32 ? 50 : best >= 18 ? 40 : best >= 8 ? 30 : 20;
            Want($"score:{goals}", $"{goals} goals in one year");
            if (life.Beside is { } b && league.Players.TryGet(b, out var beside)) Want($"ahead:{b}", $"Finish ahead of {beside.LastName}");
            foreach (var f in life.Friends ?? new List<CareerFriend>())
                if (league.Players.TryGet(f.Id, out var man) && !string.IsNullOrEmpty(man.TeamId) && man.TeamId != gone) Want($"again:{f.Id}", $"One more year with {man.LastName}");
            if (city != null) Want($"years:{gone}", "Ten years in one sweater");
            Want("country", "Play for your country");
            Want("iron", "Every game, one whole year");
            var games = lines.Sum(l => l.Skater?.Gp ?? 0);
            Want($"games:{(games >= 700 ? 1000 : 500)}", $"{(games >= 700 ? "A thousand" : "Five hundred")} games");
            Want("money", "Ten million in the bank, and nobody can tell you anything");
            if (life.Facts.Or("married", 0) != 1) Want("home", "Somebody to come home to, for good");
            Want("terms", "Stop before anybody tells you to");
            // (Seven to choose from: the ones about people and places first.)
            return could.Take(4).Concat(could.Skip(4).OrderBy(_ => rng.Next())).Take(8).ToList();
        }

        public static void Write(League league, string id)
        {
            var life = Life.Of(league);
            var want = Could(league).Find(w => w.Id == id) ?? throw new InvalidOperationException(On(life).Count() >= Most ? "There's room for three" : "You can't write that now");
            (life.Wants ??= new List<CareerWant>()).Add(want);
            Life.Nerve(league, 4);
        }

        public static void Drop(League league, string id)
        {
            var want = On(Life.Of(league)).FirstOrDefault(w => w.Id == id) ?? throw new InvalidOperationException("That isn't up there");
            (want.State, want.Ended) = ("dropped", league.Season);
            Life.Nerve(league, -8);
            Careers.Tell(league, $"You took a strip of tape down. \"{want.Text}.\" It takes the paint with it.");
        }

        /// <summary>Which of them he couldn't have any more if he signed there.</summary>
        internal static List<string> Against(League league, string team) => On(league.Career!.Life).Where(w =>
        {
            var x = w.Id.Split(':');
            return x[0] is "win" or "years" ? x[1] != team : x[0] == "never" && x[1] == team;
        }).Select(w => w.Text).ToList();

        /// <summary>And which of them he'd only get by it.</summary>
        internal static List<string> For(League league, string team) => On(league.Career!.Life).Where(w => w.Id.Split(':') is { Length: 2 } x && x[0] == "again" && league.Players.TryGet(x[1], out var p) && p.TeamId == team).Select(w => w.Text).ToList();

        /// <summary>Has he got any of it, or lost it? Every day, and every step of the summer.</summary>
        internal static void Look(League league)
        {
            var (c, life) = (league.Career!, league.Career!.Life);
            if (life?.Wants == null) return;
            foreach (var w in On(life).ToList())
            {
                var at = At(league, w);
                if (at == null) continue;
                (w.State, w.Ended) = (at == true ? "done" : "gone", league.Season);
                if (at == true)
                {
                    c.Extra += 1;
                    Life.Nerve(league, 20);
                    life.Facts["tape-done"] = life.Day + 1;
                    Careers.Tell(league, $"\"{w.Text}.\" You did it. You left the tape up for a week, and then you took it down yourself.");
                }
                else
                {
                    Life.Nerve(league, -14);
                    life.Facts["tape-gone"] = life.Day + 1;
                    Careers.Tell(league, $"\"{w.Text}.\" That isn't going to happen now. The tape's still up.");
                }
                life.Names["tape"] = w.Text;
            }
        }

        /// <summary>It's over: what could only be said now.</summary>
        internal static void Judge(League league, CareerEnd end)
        {
            Look(league);
            foreach (var w in On(league.Career!.Life).ToList())
            {
                var x = w.Id.Split(':');
                var got = x[0] switch
                {
                    "never" => true, "terms" => end.How == "chosen", "ahead" => People.Points(league, league.Career.PlayerId) > People.Points(league, x[1]), _ => false,
                };
                (w.State, w.Ended) = (got ? "done" : "gone", league.Season);
            }
        }

        /// <summary>True when he has it, false when he never will, null while it's open.</summary>
        private static bool? At(League league, CareerWant w)
        {
            var (c, me, life) = (league.Career!, Careers.Me(league), league.Career!.Life!);
            var x = w.Id.Split(':');
            var on = x.Length > 1 ? x[1] : "";
            // (Between two contracts he's nobody's, and nothing is settled.)
            var gone = !string.IsNullOrEmpty(me.TeamId) && me.TeamId != on;
            var lines = league.CareerStats != null && league.CareerStats.TryGet(me.Id, out var all) ? all : new List<CareerLine>();
            var now = league.SkaterStats.TryGet(me.Id, out var s) ? s : null;
            // (And whoever he belongs to is settled when he's back with them.)
            if (c.Away != null && x[0] is "win" or "never" or "again" or "years") return null;
            switch (x[0])
            {
                case "win": return league.History.Any(h => h.Season >= w.Season && h.Champion == on && (lines.Any(l => l.Season == h.Season && l.TeamId == on) || h.Season == league.Season && me.TeamId == on)) ? true : gone ? false : (bool?)null;
                case "never": return me.TeamId == on ? false : (bool?)null;
                case "letter": return life.Letter == "C" ? true : Ratings.Age(me, league.Season) >= Number(on) ? false : (bool?)null;
                case "score": return now?.G >= Number(on) || lines.Any(l => l.Season >= w.Season && l.Skater?.G >= Number(on)) ? true : (bool?)null;
                case "again": return !league.Players.TryGet(on, out var man) ? false : man.TeamId != null && man.TeamId == me.TeamId ? true : (bool?)null;
                case "years": return gone ? false : lines.Where(l => l.TeamId == on).Select(l => l.Season).Distinct().Count() >= 10 ? true : (bool?)null;
                case "country": return c.Spells?.Any(p => p.Kind == "country" && p.Gp > 0) == true || c.Away is { Kind: "country", Games: > 0 } ? true : (bool?)null;
                case "iron": return now?.Gp >= league.Settings.GamesPerTeam ? true : (bool?)null;
                case "games": return lines.Where(l => l.Season != league.Season || now == null).Sum(l => l.Skater?.Gp ?? 0) + (now?.Gp ?? 0) >= Number(on) ? true : (bool?)null;
                case "money": return c.Business?.Saved >= 10_000_000 ? true : (bool?)null;
                case "home": return life.Facts.Or("married", 0) == 1 ? true : (bool?)null;
                default: return null;
            }
        }

        private static double Number(string s) => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    /// <summary>
    /// What he does before a game, always the same. It's made of what he happened to do on good nights, one thing at a time, and every one of them
    /// calms him a little. But the longer it is the more there is to go wrong with it, and then he has thought of nothing else all night.
    /// </summary>
    public static class Routines
    {
        public const int Most = 8;
        /// <summary>What each of them gives him before a game, how often one goes wrong, and what that costs.</summary>
        private const double Calm = 0.3, Slips = 0.018, OnTheRoad = 0.03;

        private static readonly (string Did, string Wrong)[] Things =
        {
            ("Left skate first", "You'd done up the right skate before you noticed."),
            ("The same coffee, from the same machine", "The coffee machine had a note on it."),
            ("Tap both posts and the bar", "Their goalie wouldn't let you near his net."),
            ("Ring home at four", "Nobody picked up at four."),
            ("The green tie", "The green tie was at the cleaner's."),
            ("Tape the stick from the toe", "Somebody had borrowed the white tape."),
            ("Asleep by two, up at ten past three", "They were digging up the road outside at two."),
            ("Last off the ice after the warm-up", "A rookie stayed out after you, shooting at nothing."),
            ("Pasta, no sauce, at noon", "There was only fish."),
            ("Walk in by the loading door", "The loading door was locked."),
            ("The same song, twice", "Somebody else had the music."),
            ("Two pucks over the glass, to a kid", "There weren't any pucks left."),
            ("Don't step on the crest", "Somebody pushed you, and you stood right on it."),
            ("Sit still for one minute with a towel on your head", "They came in to do an interview."),
        };

        /// <summary>After each game he was in.</summary>
        internal static void AfterGame(League league, CareerGame game, bool won)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            if (game.How is not ("played" or "simmed")) return;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-routine:{Js.Text(league.Season)}:{Js.Text(life.Day)}"));
            var steps = life.Routine ?? new List<string>();
            if (steps.Count > 0)
            {
                Life.Nerve(league, Calm * steps.Count);
                foreach (var s in steps)
                {
                    if (!rng.Chance(game.Home ? Slips : OnTheRoad)) continue;
                    // (One is enough. It's all he thinks about.)
                    Life.Nerve(league, -3 - steps.Count);
                    Life.Effect(league, "rating", -2, 2, Things.FirstOrDefault(t => t.Did == s).Wrong ?? "It wasn't the same", key: "Handling");
                    c.Same = 0;
                    if (steps.Count >= 3) life.Facts["bus"] = life.Day + 1;
                    break;
                }
            }
            life.NextStep = null;
            var good = game.Goals + game.Assists >= 2 || won && game.Goals > 0;
            var left = Things.Select(t => t.Did).Where(t => !steps.Contains(t)).ToList();
            if (good && steps.Count < Most && left.Count > 0 && rng.Chance(0.45)) life.NextStep = rng.Pick(left);
        }

        public static void Add(League league)
        {
            var life = Life.Of(league);
            if (life.NextStep == null) throw new InvalidOperationException("It has to come after a good night");
            (life.Routine ??= new List<string>()).Add(life.NextStep);
            life.NextStep = null;
        }

        /// <summary>All of it goes. That's a bad week, and then it's quiet.</summary>
        public static void Forget(League league)
        {
            var life = Life.Of(league);
            var had = life.Routine?.Count ?? 0;
            if (had == 0) throw new InvalidOperationException("There's nothing to forget");
            life.Routine = null;
            Life.Nerve(league, -2 * had);
        }

        /// <summary>The last so many of them go.</summary>
        internal static void Shorten(CareerLife life, int by)
        {
            if (life.Routine == null) return;
            life.Routine.RemoveRange(Math.Max(0, life.Routine.Count - by), Math.Min(by, life.Routine.Count));
            if (life.Routine.Count == 0) life.Routine = null;
        }
    }
}
