using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>One point on the skill web.</summary>
    public sealed class WebNode
    {
        public string Id = "", Name = "", Does = "", Price = "";
        /// <summary>"start", "small", "skill", "key" or "socket".</summary>
        public string Kind = "";
        /// <summary>Where it is, from the middle, y down.</summary>
        public int X, Y;
        public WebRegion Region = null!;
        /// <summary>The other region of one that sits between two.</summary>
        public WebRegion? Region2;
        public readonly List<WebNode> Next = new List<WebNode>();
        /// <summary>
        /// It does something in the game as it is. One that doesn't yet can still be passed through, and works from the day it's built; a
        /// keystone that doesn't can't be taken.
        /// </summary>
        public bool Works;
        /// <summary>Its name in a match's setup (match/core/Sim/Skills.cs), if the match is where it works.</summary>
        internal string? Match;
        /// <summary>The rating a small one adds to.</summary>
        internal SkaterRating? Rating;
        public bool IsKey => Kind == "key";
    }

    public sealed class WebRegion
    {
        public string Id = "", Name = "", Color = "", Type = "";
        /// <summary>What its skills are worth in a game he doesn't play himself.</summary>
        internal SkaterRating Skipped => Id switch
        {
            "wheels" => SkaterRating.Skating, "shot" => SkaterRating.Shooting, "hands" => SkaterRating.Handling, "grit" => SkaterRating.Checking, "leader" => SkaterRating.OffIQ,
            "pro" => SkaterRating.Endurance, "shutdown" => SkaterRating.DefIQ, _ => SkaterRating.Passing,
        };
        public WebNode Start = null!;
    }

    /// <summary>
    /// The skill web of a pro career: what's on it, what it costs, and what a player's own part of it comes to. Drawn up on docs/pro-career-web.html,
    /// which is where a change to it is made (npm run career:web).
    /// </summary>
    public static partial class SkillWeb
    {
        public static readonly List<WebRegion> Regions = new List<WebRegion>();
        public static readonly List<WebNode> Nodes = new List<WebNode>();
        private static readonly Dictionary<string, WebNode> ById = new Dictionary<string, WebNode>();
        private static readonly List<(string, string)> Clashes = new List<(string, string)>();

        /// <summary>What a small skill adds to a rating.</summary>
        public const double RatingEach = 2;

        /// <summary>Small skills the match knows, by what the web calls them.</summary>
        private static readonly Dictionary<string, (string Match, string Does)> Small = new Dictionary<string, (string, string)>
        {
            ["Quicker first step"] = ("first-step", "5% more push below half speed."),
            ["The puck stays closer"] = ("close-control", "It wobbles 5% less on your stick."),
            ["A faster stroke"] = ("quick-hands", "Your blade moves 5% faster."),
            ["A tighter spread"] = ("tight-spread", "Your shots go 4% closer to where you aimed."),
            ["A harder shot"] = ("hard-shot", "1.2% more speed on every shot."),
            ["Harder to move"] = ("solid", "It takes 3% more to knock you off the puck, or off your feet in a fight."),
            ["Nerve +"] = ("nerve", "A man on you hurries your shot 6% less."),
            ["Linemates' energy"] = ("linemates", "A shift takes 3% less out of whoever is on the ice with you."),
            ["A longer poke"] = ("long-poke", "3 cm more reach."),
            ["A pass that lies flat"] = ("flat-pass", "Your passes go 5% closer to where you aimed."),
        };

        /// <summary>Named ones that the match plays (as its Skill enum has them).</summary>
        internal static readonly string[] InMatch =
        {
            "Start and Stop", "Slipstream", "Crossunder", "Backpedal", "Second Wind", "Never Stops", "Red Line", "Coast to Coast", "Two Speeds", "Turtle", "Get It Back", "The Puck Is Yours",
            "Around the Block", "Quick Draw", "Off the Wrong Foot", "Through Traffic", "Knuckler", "Never Settles", "One Spot", "Heavy", "Cannon", "Paid in Blood", "Lift", "The Ear", "All for One",
            "Short Shifts", "The Last Ten Minutes", "Nothing Fancy", "Long Arm", "Eat the Shot", "Stick in the Lane", "Stay Home", "Look-Off", "Puppeteer",
            "Rest on the Ice", "Walk the Line", "All the Time in the World", "Highlight Reel", "Pull Through", "Off the Wall", "Patience", "Garbage Man", "Pad Shot", "The Freeze", "Freight Train", "Tenant",
            "Bounce Up", "Win the Wall", "First One In", "Rattle", "In His Eyes", "Eye for an Eye", "Public Enemy", "Nobody Touches Him", "Played With Him", "The Shadow", "Steer Him", "Last Man", "Strike Back",
            "Give and Go", "Slow the Game", "Home Run", "Decoy", "Five-Man Rush", "Leave It", "Before You Ask", "Hot Hand",
            "Settle Down", "Chirp", "Timeout", "Coach on the Ice", "Never Off Duty", "Film Room", "Tape Job", "Read the Bounce", "Won Clean", "The Thief", "Go There",
            "Free Arm", "Spin", "Reverse Hit", "Slap Pass",
        };
        /// <summary>The ones you do with a button you already have, and how.</summary>
        private static readonly Dictionary<string, string> How = new Dictionary<string, string>
        {
            ["Free Arm"] = "Cover the puck and shoot.",
            ["Spin"] = "Cover the puck just before he gets to you. Too early and it's an ordinary hit.",
            ["Reverse Hit"] = "Press hit when he's nearly there, with the puck or without.",
            ["Slap Pass"] = "Draw it back for a slap shot, then pass.",
        };
        /// <summary>And the ones that are about nights and seasons (<see cref="Careers.Tonight"/>).</summary>
        internal static readonly string[] InSeason = { "Creature of Habit", "Save It for Spring", "Old Legs", "I Know You", "Rookie's Keeper", "Old Dog" };

        static SkillWeb()
        {
            Fill();
            foreach (var n in Nodes)
            {
                if (n.Kind == "small")
                {
                    n.Works = true;
                    if (Small.TryGetValue(n.Name, out var small)) (n.Match, n.Does) = small;
                    else if (n.Name == "Heals faster") n.Does = "Injuries last 10% less.";
                    else
                    {
                        n.Rating = n.Name switch
                        {
                            "Skating +2" => SkaterRating.Skating, "Shooting +2" => SkaterRating.Shooting, "Passing +2" => SkaterRating.Passing, "Handling +2" => SkaterRating.Handling,
                            "Offensive sense +2" => SkaterRating.OffIQ, "Defensive sense +2" => SkaterRating.DefIQ, "Checking +2" => SkaterRating.Checking, "Faceoffs +2" => SkaterRating.Faceoffs,
                            "Discipline +2" => SkaterRating.Discipline, "Endurance +2" => SkaterRating.Endurance, _ => throw new InvalidOperationException($"What does {n.Name} do?"),
                        };
                        n.Does = "Two points on the rating, for good.";
                    }
                }
                else if (n.Kind == "start")
                {
                    n.Works = true;
                    n.Does = "Where a player like you begins.";
                }
                else if (n.Kind == "socket") (n.Works, n.Does) = (true, "A place for a mark. What happens to you leaves one, good or bad, and it changes the skills near where you put it.");
                else if (Array.IndexOf(InMatch, n.Name) >= 0) (n.Works, n.Match, n.Does) = (true, Kebab(n.Name), How.TryGetValue(n.Name, out var how) ? $"{n.Does} {how}" : n.Does);
                else n.Works = Array.IndexOf(InSeason, n.Name) >= 0;
            }
        }

        internal static string Kebab(string name) => name.Replace("'", "").Replace(' ', '-').ToLowerInvariant();

        private static void R(string id, string name, string color, string type) => Regions.Add(new WebRegion { Id = id, Name = name, Color = color, Type = type });

        private static void N(string id, string kind, int x, int y, int region, int region2, string name, string does, string price)
        {
            var n = new WebNode { Id = id, Kind = kind, X = x, Y = y, Region = Regions[region], Region2 = region2 < 0 ? null : Regions[region2], Name = name, Does = does, Price = price };
            Nodes.Add(n);
            ById[id] = n;
            if (kind == "start") n.Region.Start = n;
        }

        private static void L(string a, string b)
        {
            ById[a].Next.Add(ById[b]);
            ById[b].Next.Add(ById[a]);
        }

        private static void C(string a, string b) => Clashes.Add((a, b));

        public static WebNode? Find(string id) => ById.TryGetValue(id, out var n) ? n : null;

        /// <summary>Where each kind of player may begin: his own first.</summary>
        public static List<WebNode> StartsFor(string archetype)
        {
            var id = archetype switch
            {
                "Speedster" => new[] { "wheels", "hands" }, "Sniper" => new[] { "shot", "hands" }, "Playmaker" => new[] { "vision", "hands" }, "Power Forward" => new[] { "grit", "hands" },
                "Grinder" => new[] { "grit", "leader" }, "Enforcer" => new[] { "grit" }, "Two-Way" => new[] { "shutdown", "leader" }, "Offensive D" => new[] { "vision" },
                "Shutdown D" => new[] { "shutdown" }, "Two-Way D" => new[] { "pro" }, _ => new[] { "hands" },
            };
            return id.Select(x => ById[x + ".s"]).ToList();
        }

        /// <summary>The one it can't be had with.</summary>
        public static string? Rival(WebNode n)
        {
            foreach (var (a, b) in Clashes)
                if (a == n.Name) return b;
                else if (b == n.Name) return a;
            return null;
        }

        /// <summary>What it all costs: a point each, but the second keystone two, the third three... The start is free.</summary>
        public static int Cost(IEnumerable<string> taken)
        {
            int all = 0, keys = 0;
            foreach (var id in taken)
            {
                if (!ById.TryGetValue(id, out var n) || n.Kind == "start") continue;
                all += n.IsKey ? ++keys : 1;
            }
            return all;
        }

        /// <summary>
        /// The cheapest road to one of them from what he has, with it at the end. It goes round keystones he hasn't got. Empty if he has it;
        /// null if there's no way.
        /// </summary>
        public static List<WebNode>? Road(ICollection<string> taken, WebNode to)
        {
            if (taken.Contains(to.Id)) return new List<WebNode>();
            var from = new Dictionary<WebNode, WebNode?> { [to] = null };
            var queue = new Queue<WebNode>();
            queue.Enqueue(to);
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                foreach (var n in at.Next)
                {
                    if (from.ContainsKey(n)) continue;
                    if (taken.Contains(n.Id))
                    {
                        var road = new List<WebNode>();
                        for (var x = at; x != null; x = from[x]) road.Add(x);
                        return road;
                    }
                    from[n] = at;
                    if (!n.IsKey && n.Kind != "start") queue.Enqueue(n);
                }
            }
            return null;
        }

        /// <summary>Would everything else still hang together without it?</summary>
        public static bool CanGiveBack(ICollection<string> taken, WebNode n)
        {
            if (n.Kind == "start" || !taken.Contains(n.Id)) return false;
            var left = new HashSet<string>(taken);
            left.Remove(n.Id);
            var start = left.FirstOrDefault(id => ById.TryGetValue(id, out var x) && x.Kind == "start");
            if (start == null) return false;
            var reached = new HashSet<string> { start };
            var queue = new Queue<string>();
            queue.Enqueue(start);
            while (queue.Count > 0)
                foreach (var x in ById[queue.Dequeue()].Next)
                    if (left.Contains(x.Id) && reached.Add(x.Id)) queue.Enqueue(x.Id);
            return reached.Count == left.Count;
        }
    }
}
