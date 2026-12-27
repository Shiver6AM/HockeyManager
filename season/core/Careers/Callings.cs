using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>One of a calling's three.</summary>
    public sealed class CallingSkill
    {
        public string Name = "", Does = "";
        /// <summary>Its name in a match's setup, or null for one that's about nights and seasons.</summary>
        internal string? Match;
    }

    public sealed class Calling
    {
        public string Id = "", Name = "", How = "";
        /// <summary>What it says when it comes.</summary>
        public string Says = "";
        public CallingSkill[] Skills = Array.Empty<CallingSkill>();
    }

    /// <summary>
    /// What a career makes of him (docs/pro-career-plan.md, "Callings"). Nobody buys one: it comes for what he has done, he answers one of them in his
    /// life, and each of its three skills costs a big moment: a playoff series, the letter, his 250th game. The same file has the other things that
    /// follow from how he plays: what goalies have learned about him, and how he stands with the referees.
    /// </summary>
    public static class Callings
    {
        public const double Booed = 10, Beauties = 3, Unseen = 30, Right = 200, RightYears = 10, Straight = 300;

        private static CallingSkill S(string name, string does, bool match = true) => new CallingSkill { Name = name, Does = does, Match = match ? SkillWeb.Kebab(name) : null };

        public static readonly IReadOnlyList<Calling> Kinds = new[]
        {
            new Calling
            {
                Id = "captain", Name = "The Captain", How = "The room chose you.", Says = "They look at you now, before they look at the coach.", Skills = new[]
                {
                    S("Follow Me", "After you hit somebody or block a shot, your line comes after them harder for the shift."),
                    S("Look at the Bench", "The bench gets its wind back a quarter faster while you're out there."),
                    S("Last Word", "You choose the five men for the last minute. Name them from your calls."),
                },
            },
            new Calling
            {
                Id = "villain", Name = "The Villain", How = "You've been booed in ten buildings.", Says = "They know your name everywhere. They've got a song about it.", Skills = new[]
                {
                    S("Bait", "Stand still after a whistle, near one of them, and he may take a stupid penalty. Once a period."),
                    S("Feeds On It", "On the road you're better than you are. The louder, the better.", false),
                    S("Wide Berth", "Their skilled men stop coming down your side."),
                },
            },
            new Calling
            {
                Id = "showman", Name = "The Showman", How = "You've scored the ones they still show.", Says = "People buy tickets on the nights you're in town.", Skills = new[]
                {
                    S("He Bites First", "Alone with a goalie, he makes the first move."),
                    S("Signature", "Put two of your moves together into one of your own, and name it. Whoever's in front of you buys it."),
                    S("Bring the House Down", "Your goals at home stay with their goalie for twice as long."),
                },
            },
            new Calling
            {
                Id = "ghost", Name = "The Ghost", How = "You scored thirty, and nobody saw it coming.", Says = "Every coach who lost to you says the same thing. \"Where was he?\"", Skills = new[]
                {
                    S("Nobody Home", "Don't touch the puck for thirty seconds and they stop covering you."),
                    S("Back Door", "Two seconds behind a man's back, and he's forgotten you."),
                    S("Soft Landing", "With nobody near you, a pass always settles, however it comes."),
                },
            },
            new Calling
            {
                Id = "professor", Name = "The Professor", How = "You've been right for a very long time.", Says = "The kids sit where they can hear you.", Skills = new[]
                {
                    S("Seen This Before", "When they've made the same pass twice, you're shown the third one coming."),
                    S("Teach It", "A teammate can use one of your named skills, for as long as you play together.", false),
                    S("No Book On Me", "Goalies only ever learn half of where you shoot.", false),
                },
            },
            new Calling
            {
                Id = "iron", Name = "The Iron Man", How = "Three hundred games without missing one.", Says = "The trainer has stopped asking.", Skills = new[]
                {
                    S("It's Nothing", "Injuries last half as long, and take half as much out of your body.", false),
                    S("Grind Them Down", "Men you've hit have less left in the third."),
                    S("Every Night", "The longer you go without missing one, the less anything puts you off.", false),
                },
            },
        };

        public static Calling Kind(string id) => Kinds.First(k => k.Id == id);

        public static bool Has(Career c, string skill) => c.Calling?.Skills.Contains(skill) == true;

        /// <summary>Points from big moments that he hasn't used.</summary>
        public static int Points(Career c) => (int)(c.Life?.Facts.Or("big", 0) ?? 0) - (c.Calling?.Skills.Count ?? 0);

        /// <summary>Something people will remember happened.</summary>
        internal static void Big(League league, string what)
        {
            if (league.Career!.Calling is not { } has || has.Skills.Count + Points(league.Career) >= 3) return; // (nothing is saved up from before he had one)
            var life = Life.Of(league);
            life.Facts["big"] = life.Facts.Or("big", 0) + 1;
            Careers.Tell(league, $"{what} {Kind(has.Id).Name} has something new to learn.");
        }

        // ---- Answering one ----

        /// <summary>He answers it, once and for good. The first of its skills comes with it.</summary>
        public static void Answer(League league, string id)
        {
            var c = league.Career!;
            if (c.Calling != null) throw new InvalidOperationException("You have a calling. There's only one");
            if (c.Called?.Contains(id) != true) throw new InvalidOperationException("That isn't yours to answer");
            var life = Life.Of(league);
            life.Facts["big"] = 1;
            c.Calling = new CareerCalling { Id = id, Season = league.Season, Skills = new List<string>() };
            Careers.Tell(league, $"{Kind(id).Name}. {Kind(id).Says}");
        }

        /// <summary>Learn one of its three.</summary>
        public static void Learn(League league, string skill)
        {
            var c = league.Career!;
            if (c.Calling is not { } has || Kind(has.Id).Skills.All(s => s.Name != skill)) throw new InvalidOperationException("That isn't part of your calling");
            if (has.Skills.Contains(skill)) throw new InvalidOperationException("You have it");
            if (Points(c) < 1) throw new InvalidOperationException("It takes something big: a playoff series, the letter, your 250th game");
            has.Skills.Add(skill);
            if (skill == "Signature") (has.First, has.Second, has.Name) = (1, 6, "");
        }

        /// <summary>His own move: which of the match's six it's made of, in order, and its name.</summary>
        public static void Sign(League league, int first, int second, string name)
        {
            var c = league.Career!;
            if (!Has(c, "Signature")) throw new InvalidOperationException("You haven't got one yet");
            if (first < 1 || first > 6 || second < 1 || second > 6 || first == second) throw new InvalidOperationException("Choose two different moves");
            name = string.Join(" ", (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            (c.Calling!.First, c.Calling.Second, c.Calling.Name) = (first, second, name.Length > 24 ? name.Substring(0, 24).Trim() : name);
        }

        /// <summary>Teach It: whom, and which of his named skills.</summary>
        public static void Teach(League league, string who, string skill)
        {
            var c = league.Career!;
            if (!Has(c, "Teach It")) throw new InvalidOperationException("You can't teach yet");
            if (who == c.PlayerId || Careers.MyTeam(league)?.Roster.Contains(who) != true || league.Players[who].Skater == null) throw new InvalidOperationException("Choose a teammate");
            if (!CanTeach(c).Any(n => n.Id == skill)) throw new InvalidOperationException("You can only teach what you know");
            (c.Calling!.Who, c.Calling.Lesson) = (who, skill);
        }

        /// <summary>What he has that somebody else could use.</summary>
        public static List<WebNode> CanTeach(Career c) => c.Taken.Select(id => SkillWeb.Find(id)!).Where(n => n != null && n.Kind == "skill" && n.Match != null).OrderBy(n => n.Name, StringComparer.Ordinal).ToList();

        // ---- How it comes ----

        /// <summary>After a game he played in, with what was counted of it (<see cref="CoachBook.Judge"/>).</summary>
        internal static void Count(League league, CareerGame game, Func<string, double> n, bool saw, bool? did)
        {
            if (game.How == "camp" || league.Career!.Life is not { } life) return;
            void Add(string key, double by) => life.Facts[key] = life.Facts.Or(key, 0) + by;
            var won = game.Score.StartsWith("W", StringComparison.Ordinal);
            // They boo a man who beats them on his own, or who hurts them. And after two years they've somebody else to boo.
            if (!game.Home && (won && (game.Goals >= 2 || game.Goals + game.Assists >= 3) || n("penalties") >= 2 || n("hits") >= 8)) life.Facts["booed:" + game.Opponent] = league.Season;
            Add("beauties", saw ? n("beauties") : game.Goals >= 3 ? 1 : 0);
            if (did == true) Add("right", 1);
            if (league.Phase != "playoffs") Add("goals", game.Goals);
            Shots(life, n);
            // The referees: clean nights are forgotten slowly, and so is everything else.
            var refs = life.Facts.Or("refs", 0) * 0.99 + (n("penalties") == 0 ? 0.12 : -0.35 * n("penalties")) - 0.7 * n("argued") - 0.45 * n("dives");
            life.Facts["refs"] = Math.Round(Math.Max(-10, Math.Min(10, refs)) * 100) / 100;
        }

        /// <summary>After each of his team's games: what adds up over years.</summary>
        internal static void AfterGame(League league, CareerGame game)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            var there = game.How is "played" or "simmed";
            life.Facts["straight"] = there ? life.Facts.Or("straight", 0) + 1 : 0;
            if (there)
            {
                var all = life.Facts.Or("nights", 0) + 1;
                life.Facts["nights"] = all;
                if (all % 250 == 0) Big(league, $"Your {Js.Text(all)}th game.");
            }
            if (league.Phase == "playoffs" && game.Score.StartsWith("W", StringComparison.Ordinal))
            {
                var key = "wins:" + game.Opponent;
                life.Facts[key] = life.Facts.Or(key, 0) + 1;
                if (life.Facts[key] == 4)
                {
                    Big(league, "You won a series.");
                    var series = life.Facts.Or("serieswon", 0) + 1;
                    life.Facts["serieswon"] = series;
                    if (series == 4) Big(league, "You won all of it.");
                }
            }
            if (life.Letter == "C" && life.Facts.Or("captain", 0) == 0)
            {
                life.Facts["captain"] = 1;
                Big(league, "They gave you the letter.");
            }
            if (life.Facts.Or("since", 0) == 0) life.Facts["since"] = league.Season;
            Seen(league, game);
            if (c.Calling != null) return;
            foreach (var k in Kinds)
            {
                if (c.Called?.Contains(k.Id) == true || !Earned(league, k.Id)) continue;
                (c.Called ??= new List<string>()).Add(k.Id);
                Careers.Tell(league, $"{k.How} There's a name for that: {k.Name}. It's yours if you want it.");
            }
        }

        /// <summary>How far he is toward each of them, and what it takes.</summary>
        public static (double At, double Of, string What) Toward(League league, string id)
        {
            var life = Life.Of(league);
            double F(string key) => life.Facts.Or(key, 0);
            return id switch
            {
                "captain" => (life.Letter == "C" ? 1 : 0, 1, "Wear the C"),
                "villain" => (life.Facts.Keys().Count(k => k.StartsWith("booed:", StringComparison.Ordinal) && F(k) >= league.Season - 1), Booed, "Buildings that boo you now: beat them on your own there, or play it rough"),
                "showman" => (F("beauties"), Beauties, "Goals after beating two men on one carry, or three in a night"),
                "ghost" => (F("best") < 15 ? F("goals") : 0, Unseen, "Goals in a season, when you've never had fifteen before"),
                "professor" => F("right") / Right >= (league.Season - (F("since") > 0 ? F("since") : league.Season)) / RightYears ? (F("right"), Right, "Nights you did what the coach asked")
                    : (league.Season - F("since"), RightYears, "Seasons in the league"),
                _ => (F("straight"), Straight, "Games in a row"),
            };
        }

        private static bool Earned(League league, string id) => Toward(league, id) is var (at, of, _) && at >= of;

        internal static void NewSeason(League league)
        {
            var life = Life.Of(league);
            life.Facts["best"] = Math.Max(life.Facts.Or("best", 0), life.Facts.Or("goals", 0));
            life.Facts["goals"] = 0;
            life.Facts["serieswon"] = 0;
            foreach (var k in life.Facts.Keys().Where(k => k.StartsWith("wins:", StringComparison.Ordinal)).ToList()) life.Facts.Remove(k);
        }

        // ---- On the night ----

        /// <summary>What it gives him in the match.</summary>
        internal static void ForMatch(League league, SortedDictionary<string, double> skills)
        {
            var c = league.Career!;
            if (c.Life is not { } life) return;
            skills["referees"] = Math.Round((10 + life.Facts.Or("refs", 0)) * 10) / 10;
            if (c.Calling is not { } has) return;
            foreach (var s in Kind(has.Id).Skills)
                if (s.Match != null && has.Skills.Contains(s.Name)) skills[s.Match] = s.Name == "Signature" ? (has.First ?? 1) * 8 + (has.Second ?? 6) : 1;
            if (!Has(c, "Every Night")) return;
            var more = Math.Min(6, Math.Floor(life.Facts.Or("straight", 0) / 25));
            if (more <= 0) return;
            foreach (var k in new[] { "nerve", "solid" }) skills[k] = (skills.TryGetValue(k, out var n) ? n : 0) + more;
        }

        /// <summary>And what somebody else has from him: a skill he's taught, or his back.</summary>
        internal static void ForMate(League league, string player, Night night, SortedDictionary<string, double> skills)
        {
            var c = league.Career!;
            if (league.Players[player].TeamId != c.TeamId) return;
            if (Has(c, "Teach It") && c.Calling!.Who == player && c.Calling.Lesson != null && SkillWeb.Find(c.Calling.Lesson)?.Match is { } taught) skills[taught] = 1;
            if (Behind(league) == player) skills["nobody-touches-him"] = Careers.Ordinal(league, c.PlayerId, night);
        }

        /// <summary>The man who won't have him touched: of those who'd do anything for him, the one who hits hardest. Or nobody.</summary>
        internal static string? Behind(League league)
        {
            var c = league.Career!;
            if (c.Life is not { } life || !league.Teams.TryGet(c.TeamId, out var team)) return null;
            return team.Roster.Where(id => id != c.PlayerId && Life.Regard(life, id) >= 60 && league.Players[id] is { Skater: not null, Injury: null } p && p.Farm != true && p.Skater.Checking >= 65)
                .OrderByDescending(id => league.Players[id].Skater!.Checking).ThenBy(id => id, StringComparer.Ordinal).FirstOrDefault();
        }

        // ---- The book on him ----

        private static readonly string[] Spots = { "", "high on your left", "high on your right", "low on your left", "low on your right", "between the legs" };

        private static void Shots(CareerLife life, Func<string, double> n)
        {
            for (var i = 1; i <= 5; i++)
            {
                var now = n("spot-" + i);
                life.Facts["spot:" + i] = Math.Round((life.Facts.Or("spot:" + i, 0) * 0.98 + now) * 100) / 100;
            }
        }

        /// <summary>What goalies make of each of the five spots on the net: 1 for nothing, up to 2 where they wait for him, down to nothing where he never goes.</summary>
        internal static double[] Book(Career c)
        {
            var book = new double[6];
            for (var i = 0; i < 6; i++) book[i] = 1;
            if (c.Life is not { } life) return book;
            var all = Enumerable.Range(1, 5).Sum(i => life.Facts.Or("spot:" + i, 0));
            if (all < 10) return book;
            var sure = Math.Min(1, all / 60) * (Has(c, "No Book On Me") ? 0.5 : 1);
            for (var i = 1; i <= 5; i++) book[i] = Math.Round((1 + sure * Math.Max(-0.5, Math.Min(1, (life.Facts.Or("spot:" + i, 0) / all - 0.2) * 2.2))) * 100) / 100;
            return book;
        }

        /// <summary>The book, in words, if there is one.</summary>
        public static List<string> Told(Career c)
        {
            var book = Book(c);
            var said = new List<string>();
            var (most, least) = (Enumerable.Range(1, 5).OrderByDescending(i => book[i]).First(), Enumerable.Range(1, 5).OrderBy(i => book[i]).First());
            if (book[most] >= 1.15) said.Add($"{(book[most] >= 1.5 ? "Every goalie knows" : "Goalies have started to notice")} you go {Spots[most]}.");
            if (book[least] <= 0.88) said.Add($"Nobody expects you {Spots[least]}.");
            return said;
        }

        /// <summary>How the referees see him, if they have a view.</summary>
        public static string? Refs(Career c) => (c.Life?.Facts.Or("refs", 0) ?? 0) switch
        {
            <= -5 => "The referees have had enough of you. Close calls go against you.",
            <= -2 => "The referees are watching you.",
            >= 3 => "The referees like you. You get the close ones.",
            _ => null,
        };

        // ---- The league's stars ----

        /// <summary>From this overall a player has a keystone of his own.</summary>
        public const double StarAt = 84;

        /// <summary>The keystone a star of this league plays with in a career's games, or null for a man who isn't one.</summary>
        public static WebNode? Star(Player p)
        {
            if (p.Skater == null || Ratings.Overall(p) < StarAt) return null;
            var keys = p.Archetype switch
            {
                "Sniper" => new[] { "One Spot", "The Last Ten Minutes", "All for One" }, "Playmaker" => new[] { "Give and Go", "Slow the Game", "Highlight Reel" }, "Power Forward" => new[] { "Tenant", "Freight Train", "The Puck Is Yours" },
                "Speedster" => new[] { "Five-Man Rush", "Decoy", "Highlight Reel" }, "Grinder" or "Enforcer" => new[] { "Paid in Blood", "Public Enemy" }, "Offensive D" => new[] { "Give and Go", "Five-Man Rush" },
                "Shutdown D" => new[] { "The Shadow", "Strike Back" }, "Two-Way D" => new[] { "Nothing Fancy", "Strike Back" }, _ => new[] { "Strike Back", "The Shadow", "The Last Ten Minutes" },
            };
            var name = keys[Rng.HashString(p.Id + ":key") % (uint)keys.Length];
            return SkillWeb.Nodes.First(n => n.IsKey && n.Name == name);
        }

        internal static double StarLevel(Player p, WebNode key) => key.Name == "One Spot" ? 1 + Rng.HashString(p.Id + ":own spot") % 5 : 1;

        /// <summary>He's played against them, or beside them, and knows what they have.</summary>
        private static void Seen(League league, CareerGame game)
        {
            var life = Life.Of(league);
            if (game.How is not ("played" or "simmed")) return;
            foreach (var p in PlayedGames.Dressed(league.Teams[game.Opponent]).Select(id => league.Players[id]))
                if (Star(p) != null) life.Facts["star:" + p.Id] = 1;
        }

        /// <summary>He knows what this star does: he has met him, or has watched film, or it's one of his own team's.</summary>
        public static bool Knows(League league, Player p) => p.TeamId == league.Career!.TeamId || league.Career.Life?.Facts.Or("star:" + p.Id, 0) == 1 || Careers.Has(league.Career, "Film Room");
    }
}
