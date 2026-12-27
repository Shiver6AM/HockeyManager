using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A way in, or a place to come from, as it's chosen.</summary>
    public sealed class Beginning
    {
        public string Id = "", Name = "", About = "";
    }

    /// <summary>
    /// How a career begins: how highly he was picked, and where he comes from. Two different questions, so there are twelve ways to start. What
    /// comes of them later is in the scenes (SceneBook.Openings.cs).
    /// </summary>
    public static class Openings
    {
        public static readonly IReadOnlyList<Beginning> Ways = new[]
        {
            new Beginning { Id = "undrafted", Name = "Nobody picked you", About = "You're twenty, and a team has asked you to camp anyway. One year, the league's smallest contract, and a coach who has to look up your name." },
            new Beginning { Id = "late", Name = "Round six", About = "You're nineteen. They have you for three years, and nobody's sure why. It takes twice as long for the coach to notice you, good or bad, and you've further to grow than most." },
            new Beginning { Id = "top", Name = "One of the first", About = "You're eighteen, on a bad team, and good enough to help now. Everybody's watching. What you do well is expected, and what you don't is news. You may go back to junior for a year." },
        };

        public static readonly IReadOnlyList<Beginning> Places = new[]
        {
            new Beginning { Id = "rink-rat", Name = "The rink rat", About = "A small town, and your father runs the ice. You last longer than anybody and you've never played against anyone. Eleven people put money in a hat." },
            new Beginning { Id = "name", Name = "The name", About = "Your father played nine hundred games, and everybody knows it. Doors open, the paper is kind, and the coach is slower to believe it's you." },
            new Beginning { Id = "late-start", Name = "The late one", About = "You started at eleven, and somebody paid for it. You learn a tenth faster than anybody, because you're behind: you read the game worse than you play it." },
            new Beginning { Id = "import", Name = "The import", About = "From abroad, with good hands and hardly any English. There are holes in what people say to you. They close as the months go by, and faster if somebody helps." },
        };

        /// <summary>His age, how far he is from the worst man who dresses, how much better he could get, and what the coach thinks before he's seen him.</summary>
        internal static (int Age, int Off, int Room, int Most, double Trust) Of(string way) => way switch { "top" => (18, 5, 21, 95, 46), "late" => (19, -2, 24, 89, 33), _ => (20, -1, 20, 86, 30) };

        /// <summary>What he's better and worse at for where he comes from, before he's made as good as he ought to be.</summary>
        internal static void Shape(Player me, string place)
        {
            void By(SkaterRating r, double by) => me.Skater![r] = Js.Clamp(me.Skater[r] + by, 25, 99);
            switch (place)
            {
                case "rink-rat":
                    By(SkaterRating.Endurance, 4);
                    By(SkaterRating.OffIQ, -2);
                    break;
                case "late-start":
                    By(SkaterRating.DefIQ, -4);
                    By(SkaterRating.OffIQ, -3);
                    By(SkaterRating.Skating, 2);
                    break;
                case "import":
                    By(SkaterRating.Handling, 4);
                    By(SkaterRating.Checking, -3);
                    break;
            }
        }

        /// <summary>Whose anthem it is: from abroad, or from one of the two countries the league's in.</summary>
        internal static string Country(double seed, string place)
        {
            var rng = new Rng(Rng.DeriveSeed(seed, "country"));
            return place == "import" ? rng.Pick(new[] { "SWE", "FIN", "CZE", "SVK", "GER" }) : rng.Chance(0.65) ? "CAN" : "USA";
        }

        /// <summary>The day he begins.</summary>
        internal static void Begin(League league)
        {
            var c = league.Career!;
            var life = Life.Of(league);
            if (c.Opening == "name")
            {
                Life.Regard(life, "press", 12);
                Life.Regard(life, "gm", 8);
            }
            if (c.Opening == "import") life.Facts["words"] = Tongue.AtFirst;
        }

        /// <summary>What the coach's opinion moves by, for who he is: a name is believed slowly, a late pick is hardly looked at, and a high one is looked at all the time.</summary>
        internal static double Seen(League league, double trust)
        {
            var c = league.Career!;
            var first = c.Games.Count(g => g.How is "played" or "simmed" && g.Season == league.Season);
            if (c.Way == "top" && Rookie(league)) trust *= trust > 0 ? 0.8 : 1.25;
            if (c.Way == "late" && Rookie(league) && first < 15) trust *= 0.6;
            if (c.Opening == "name" && trust > 0 && c.Life?.Facts.Or("not-him", 0) != 1) trust *= 0.88;
            return trust;
        }

        private static bool Rookie(League league) => league.CareerStats == null || !league.CareerStats.TryGet(league.Career!.PlayerId, out var x) || x.Count == 0;

        /// <summary>Every day of his.</summary>
        internal static void AfterDay(CareerLife life)
        {
            if (!life.Facts.Has("words")) return;
            // (Being told is easier than being taught.)
            Tongue.Learn(life, life.Facts.Or("lessons", 0) > 0 ? 0.8 : life.Facts.Or("voice", 0) > 0 && life.Facts.Or("voice-out", 0) == 0 ? 0.4 : 0.5);
        }
    }

    /// <summary>How much of what's said to him he understands, when it isn't his own language.</summary>
    public static class Tongue
    {
        internal const double AtFirst = 30;
        private const string Hole = "____";

        /// <summary>Of a hundred. All of it for anybody who grew up with it.</summary>
        internal static double Knows(CareerLife life) => life.Facts.Or("words", 100);

        internal static void Learn(CareerLife life, double by)
        {
            if (life.Facts.Has("words")) life.Facts["words"] = Math.Min(100, Math.Round((Knows(life) + by) * 10) / 10);
        }

        /// <summary>What he hears. A word he knows stays known, short ones come first, and a name is a name.</summary>
        internal static string Heard(CareerLife life, string text)
        {
            var knows = Knows(life);
            if (knows >= 100) return text;
            var o = new System.Text.StringBuilder();
            var start = true;
            for (var i = 0; i < text.Length;)
            {
                if (!Letter(text[i]))
                {
                    if (text[i] is '.' or '?' or '!') start = true;
                    o.Append(text[i++]);
                    continue;
                }
                var j = i;
                while (j < text.Length && (Letter(text[j]) || text[j] == '\'' && j + 1 < text.Length && Letter(text[j + 1]))) j++;
                var word = text.Substring(i, j - i);
                o.Append(word.Length < 4 || Common.Contains(word) || char.IsUpper(word[0]) && !start || How(word) < knows ? word : Hole);
                (start, i) = (false, j);
            }
            return o.ToString();
        }

        /// <summary>What anybody has picked up in a week.</summary>
        private static readonly HashSet<string> Common = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "when", "what", "with", "your", "you're", "this", "that", "they", "have", "don't", "I'll", "I've", "it's", "good", "play", "game", "puck", "team", "skate", "coach", "goal", "shoot", "pass", "okay", "yes", "from",
            "here", "there", "then", "home", "will", "want", "know", "like", "more", "one", "time", "never", "were", "take", "said",
        };

        private static bool Letter(char c) => char.IsLetter(c);

        /// <summary>When a word is learned, 0 to 99: the longer the later.</summary>
        private static double How(string word)
        {
            var h = 2166136261u;
            foreach (var c in word.ToLowerInvariant()) h = unchecked((h ^ c) * 16777619u);
            return Math.Min(99, h % 100 * 0.8 + Math.Min(9, word.Length) * 2);
        }
    }
}
