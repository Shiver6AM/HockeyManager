using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What a mark is: how it's come by, and what it does to the skills near it.</summary>
    public sealed class MarkKind
    {
        public string Id = "", Name = "", How = "", Does = "";
        /// <summary>It's for one named skill in reach, which he chooses.</summary>
        public bool Picks;
    }

    /// <summary>
    /// Marks: things that happened to him, which go in the sockets of the skill web and bend the small skills within reach. What a socket does is worked
    /// out for each night, so nothing has to be undone when he moves one.
    /// </summary>
    public static class Marks
    {
        /// <summary>How far a socket reaches on the web: about twenty small skills and six named ones.</summary>
        public const double Reach = 260;

        public static readonly IReadOnlyList<MarkKind> Kinds = new[]
        {
            new MarkKind { Id = "been-there", Name = "Been There", How = "You won a game seven.", Does = "Small skills in reach count double in the playoffs, and half before them." },
            new MarkKind { Id = "overtime", Name = "The One You Missed", How = "Overtime in the playoffs, and it ended without you.", Does = "Small skills in reach do nothing, until you score in a game that needs overtime. Then they count double, for good." },
            new MarkKind { Id = "bad-wrist", Name = "Bad Wrist", How = "You played on it when you shouldn't have.", Does = "Small Shot skills in reach work as Hands instead." },
            new MarkKind { Id = "press-box", Name = "The Press Box", How = "Twenty nights in a suit in one season.", Does = "Every small skill in reach gives a point of endurance as well." },
            new MarkKind { Id = "bus-legs", Name = "Bus Legs", How = "Two winters on the farm.", Does = "You've slept worse than this: small skills in reach count half as much again on the road." },
            new MarkKind { Id = "song", Name = "They Sang Your Name", How = "Three points at home, and a building that was yours.", Does = "Small skills in reach count double at home and nothing on the road. If you leave that team, it turns round." },
            new MarkKind { Id = "stick", Name = "A Friend's Stick", How = "He retired, and gave it to you.", Does = "One named skill in reach is yours, without a road to it.", Picks = true },
            new MarkKind { Id = "grudge", Name = "The Grudge", How = "They let you go.", Does = "Against that team, small skills in reach count double. It never fades." },
            new MarkKind { Id = "kid", Name = "The Kid You Taught", How = "He made it.", Does = "One named skill in reach is his as well, as long as you're on the same team.", Picks = true },
            new MarkKind { Id = "knew", Name = "What You Knew", How = "He told you, and you said nothing.", Does = "While anybody on your team is hurt, small skills in reach count half. When nobody is, half as much again." },
        };

        public static MarkKind Kind(string id) => Kinds.First(k => k.Id == id);

        public static bool Near(WebNode socket, WebNode n) => (socket.X - n.X) * (double)(socket.X - n.X) + (socket.Y - n.Y) * (double)(socket.Y - n.Y) <= Reach * Reach;

        /// <summary>The named skills in a socket's reach that one could be for.</summary>
        public static List<WebNode> InReach(WebNode socket) => SkillWeb.Nodes.Where(n => n.Kind == "skill" && n.Works && Near(socket, n)).OrderBy(n => n.Name, StringComparer.Ordinal).ToList();

        internal static void Give(League league, string id, string? who = null, string? team = null)
        {
            var c = league.Career!;
            c.Marks ??= new List<CareerMark>();
            // (Once each, but a grudge for every team, and a song for every building.)
            if (c.Marks.Any(m => m.Id == id && m.Team == team)) return;
            c.Marks.Add(new CareerMark { Id = id, Season = league.Season, Who = who, Team = team });
            Careers.Tell(league, $"{Kind(id).How} It has left a mark: {Kind(id).Name}.");
        }

        /// <summary>Put one in a socket he has, or take it out with null. What was there comes out.</summary>
        public static void Set(League league, int mark, string? socket, string? skill = null)
        {
            var c = league.Career!;
            if (c.Marks == null || mark < 0 || mark >= c.Marks.Count) throw new InvalidOperationException("There's no such mark");
            var m = c.Marks[mark];
            if (socket == null)
            {
                (m.At, m.Skill) = (null, null);
                return;
            }
            if (SkillWeb.Find(socket) is not { Kind: "socket" } at || !c.Taken.Contains(socket)) throw new InvalidOperationException("Take the socket first");
            if (Kind(m.Id).Picks)
            {
                if (skill == null || InReach(at).All(n => n.Id != skill)) throw new InvalidOperationException("Choose a skill in reach");
                if (m.Id == "kid" && !c.Taken.Contains(skill)) throw new InvalidOperationException("You can only teach what you know");
                if (m.Id == "stick" && c.Taken.Contains(skill)) throw new InvalidOperationException("You have that one already");
            }
            foreach (var other in c.Marks.Where(x => x.At == socket)) (other.At, other.Skill) = (null, null);
            (m.At, m.Skill) = (socket, Kind(m.Id).Picks ? skill : null);
        }

        private static IEnumerable<(CareerMark Mark, WebNode Socket)> Worn(Career c) =>
            (c.Marks ?? new List<CareerMark>()).Where(m => m.At != null && c.Taken.Contains(m.At)).Select(m => (m, SkillWeb.Find(m.At!)!));

        /// <summary>What a small skill counts for tonight: 1 as it is, 2 for double, 0 for nothing.</summary>
        internal static double Worth(League league, WebNode n, Night night)
        {
            var c = league.Career!;
            var worth = 1.0;
            foreach (var (m, socket) in Worn(c))
            {
                if (!Near(socket, n)) continue;
                worth *= m.Id switch
                {
                    "been-there" => night.Playoff ? 2 : 0.5, "overtime" => m.Done == true ? 2 : 0, "song" => m.Team == c.TeamId == night.Home ? 2 : 0, "bus-legs" => night.Home ? 1 : 1.5, "grudge" => m.Team == night.Opponent ? 2 : 1, "knew" => night.Hurt ? 0.5 : 1.5, _ => 1,
                };
            }
            return Math.Min(3, worth);
        }

        /// <summary>A Shot skill a bad wrist has turned into another.</summary>
        internal static bool Turned(Career c, WebNode n) => n.Region.Id == "shot" && Worn(c).Any(x => x.Mark.Id == "bad-wrist" && Near(x.Socket, n));

        /// <summary>What marks add to his ratings on the night, over what his skills give him anyway.</summary>
        internal static void OnRatings(League league, Night night, Action<SkaterRating, double> add)
        {
            var c = league.Career!;
            if (c.Marks == null) return;
            foreach (var id in c.Taken)
            {
                if (SkillWeb.Find(id) is not { Kind: "small" } n) continue;
                var worth = Worth(league, n, night);
                if (n.Rating is { } r)
                {
                    var to = Turned(c, n) && r == SkaterRating.Shooting ? SkaterRating.Handling : r;
                    if (to != r) add(r, -SkillWeb.RatingEach);
                    var more = SkillWeb.RatingEach * (to != r ? worth : worth - 1);
                    if (more != 0) add(to, more);
                }
                foreach (var (m, socket) in Worn(c))
                    if (m.Id == "press-box" && Near(socket, n)) add(SkaterRating.Endurance, 1);
            }
        }

        /// <summary>What the match is told somebody has tonight, or null if that's nothing: the player himself, or a kid he taught.</summary>
        internal static SortedDictionary<string, double>? ForMatch(League league, string player, Night night)
        {
            var c = league.Career;
            if (c == null) return null;
            var skills = new SortedDictionary<string, double>(StringComparer.Ordinal);
            if (player != c.PlayerId)
            {
                foreach (var (m, _) in Worn(c))
                    if (m.Id == "kid" && m.Who == player && m.Skill != null && SkillWeb.Find(m.Skill)?.Match is { } taught) skills[taught] = 1;
                if (Careers.Has(c, "Played With Him") && c.Mates?.Contains(player) == true && league.Players[player].TeamId != c.TeamId) skills["known"] = 1;
                if (Careers.Has(c, "Film Room") && league.Players[player].TeamId != c.TeamId)
                {
                    var him = league.Players[player];
                    if (him.Goalie != null) skills["weak-spot"] = Careers.WeakSpot(him);
                    else if (him.Pos == "D") skills["bad-turn"] = Careers.TurnsBadlyLeft(him) ? 1 : 2;
                }
                if (league.Players[player] is { Goalie: not null } g && g.TeamId != c.TeamId)
                {
                    var book = Callings.Book(c);
                    for (var i = 1; i <= 5; i++) if (book[i] != 1) skills["book-" + i] = book[i];
                }
                Callings.ForMate(league, player, night, skills);
                if (Callings.Star(league.Players[player]) is { Match: { } key } star) skills[key] = Callings.StarLevel(league.Players[player], star);
                return skills.Count > 0 ? skills : null;
            }
            void Has(WebNode n)
            {
                if (n.Match is not { } name) return;
                if (n.Kind != "small")
                {
                    skills[name] = n.Name switch { "One Spot" => c.Spot ?? 1, "The Shadow" => Careers.Ordinal(league, c.Shadow, night), "Nobody Touches Him" => Careers.Ordinal(league, c.Ward, night), _ => 1 };
                    return;
                }
                if (Turned(c, n)) name = name switch { "tight-spread" => "close-control", "hard-shot" => "quick-hands", _ => name };
                var worth = Worth(league, n, night);
                if (worth > 0) skills[name] = (skills.TryGetValue(name, out var has) ? has : 0) + worth;
            }
            foreach (var id in c.Taken)
                if (SkillWeb.Find(id) is { } n) Has(n);
            foreach (var (m, _) in Worn(c))
                if (m.Id == "stick" && m.Skill != null) Has(SkillWeb.Find(m.Skill)!);
            foreach (var t in c.Life?.Taught ?? new List<CareerLesson>())
                if (SkillWeb.Find(t.Skill) is { } n) Has(n);
            Callings.ForMatch(league, skills);
            return skills;
        }

        /// <summary>He has this one: taught, or a friend's.</summary>
        internal static bool Lent(Career c, string name) => People.Taught(c, name) || c.Marks != null && Worn(c).Any(x => x.Mark.Id == "stick" && x.Mark.Skill != null && SkillWeb.Find(x.Mark.Skill)?.Name == name);

        // ---- Coming by them ----

        internal static void AfterGame(League league, CareerGame game)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            var won = game.Score.StartsWith("W", StringComparison.Ordinal);
            var there = game.How is "played" or "simmed";
            var late = game.Score.EndsWith("OT", StringComparison.Ordinal);
            if (league.Phase == "playoffs")
            {
                var key = "series:" + game.Opponent;
                var n = life.Facts.Or(key, 0) + 1;
                life.Facts[key] = n;
                if (n == 7 && won && there) Give(league, "been-there");
                if (late && !won && there && game.Goals == 0) Give(league, "overtime");
            }
            if (late && there && game.Goals > 0)
                foreach (var m in c.Marks?.Where(m => m.Id == "overtime" && m.At != null && m.Done != true) ?? Enumerable.Empty<CareerMark>())
                {
                    m.Done = true;
                    Careers.Tell(league, "You scored, and it needed overtime. The One You Missed counts for you now.");
                }
            if (game.How == "scratched" && c.Rested >= 20) Give(league, "press-box");
            if (there && game.Home && won && game.Goals + game.Assists >= 3) Give(league, "song", team: c.TeamId);
            if (life.Facts.Or("wrist", 0) == 1 && !life.Effects.Any(e => e.Text == "Playing on it"))
            {
                life.Facts["wrist"] = 0;
                Give(league, "bad-wrist");
            }
            // The kid who sat down next to him: better than he was, and he knows whose doing it is.
            foreach (var key in life.Facts.Keys().Where(k => k.StartsWith("kid:", StringComparison.Ordinal)).ToList())
            {
                var id = key.Substring(4);
                if (!league.Players.TryGet(id, out var kid) || kid.TeamId != c.TeamId || Life.Regard(life, id) < 25 || Ratings.Overall(kid) < life.Facts[key] + 3) continue;
                life.Facts.Remove(key);
                Give(league, "kid", id);
            }
        }

        /// <summary>A summer on: who has gone, and what he left.</summary>
        internal static void NewSeason(League league)
        {
            var life = Life.Of(league);
            foreach (var k in life.Facts.Keys().Where(k => k.StartsWith("series:", StringComparison.Ordinal)).ToList()) life.Facts.Remove(k);
            var friend = life.People.Keys().Where(id => life.People[id] >= Life.Close && league.Retired?.Has(id) == true).OrderByDescending(id => life.People[id]).ThenBy(id => id, StringComparer.Ordinal).FirstOrDefault();
            if (friend != null) Give(league, "stick", friend);
            foreach (var id in life.People.Keys().Where(id => league.Retired?.Has(id) == true).ToList()) life.People.Remove(id);
        }
    }

    /// <summary>The night a game is played on, as far as marks go.</summary>
    internal readonly struct Night
    {
        public readonly string Opponent;
        public readonly bool Home, Playoff, Hurt;

        public Night(string opponent, bool home, bool playoff, bool hurt) => (Opponent, Home, Playoff, Hurt) = (opponent, home, playoff, hurt);
    }
}
