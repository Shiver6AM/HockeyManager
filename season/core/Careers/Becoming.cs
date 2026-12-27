using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Becoming somebody else: wing to center at 23, or scorer to checker at 33. All his points come back, his ratings go some of the way, and he
    /// spends a year learning it in front of everybody. Twice in a career at most, and only in the summer.
    /// </summary>
    public static class Becoming
    {
        public const int From = 23, Most = 2, Apart = 6;
        private const double WorseAtFirst = 4, OfTheWay = 0.6;

        public static bool Can(League league) => league.Career is { Ended: null } c && league.Offseason != null && Ratings.Age(Careers.Me(league), league.Season) >= From
            && (c.Changed == null || c.Changed.Count < Most && c.Changed.All(x => league.Season - x.Season >= Apart));

        /// <summary>What he could be instead, by position. (A forward stays a forward: nobody learns to skate backwards at thirty.)</summary>
        public static (string[] Positions, string[] Types) Choices(Player me) => me.Pos == "D" ? (new[] { "D" }, Careers.DefenseTypes) : (new[] { "C", "LW", "RW" }, Careers.ForwardTypes);

        public static void Become(League league, string pos, string type)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            if (!Can(league)) throw new InvalidOperationException("Not now");
            var (positions, types) = Choices(me);
            if (!positions.Contains(pos) || !types.Contains(type)) throw new InvalidOperationException("He can't become that");
            if (pos == me.Pos && type == me.Archetype) throw new InvalidOperationException("That's what you are");
            var (was, before) = (new CareerChange { Season = league.Season, Pos = me.Pos, Archetype = me.Archetype }, Ratings.Overall(me));

            // The points come back, and what they'd made of him goes with them.
            foreach (var id in c.Taken)
                if (SkillWeb.Find(id)?.Rating is SkaterRating r) me.Skater![r] = Math.Max(25, me.Skater[r] - SkillWeb.RatingEach);
            var bare = Ratings.Overall(me);
            c.Taken = new List<string> { SkillWeb.StartsFor(type)[0].Id };
            c.Spot = null;
            foreach (var m in c.Marks ?? new List<CareerMark>()) m.At = null;

            var toward = Generator.Between(pos, me.Archetype, type);
            for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++) me.Skater![k] = Math.Max(25, Math.Min(99, Js.Round(me.Skater[k] + toward[(int)k] * OfTheWay)));
            if (pos == "C" && me.Pos != "C") me.Skater![SkaterRating.Faceoffs] = Math.Max(me.Skater[SkaterRating.Faceoffs], 52);
            (me.Pos, me.Archetype) = (pos, type);
            Generator.FitToTarget(me, bare - WorseAtFirst);
            if (Ratings.ArchetypeCeiling(type) is double cap) me.Hidden.Potential = Math.Min(me.Hidden.Potential, Math.Max(cap, Ratings.Overall(me)));

            (c.Changed ??= new List<CareerChange>()).Add(was);
            var ready = Life.Of(league).Facts.Or("asked-to-change", 0) == league.Season;
            c.Trust = Math.Max(0, c.Trust - (ready ? 2 : 10));
            Life.Of(league).Facts["learning"] = 1;
            Careers.Tell(league, $"You're a {type.ToLowerInvariant()}{(pos != was.Pos ? $" now, and a {Name(pos)}" : " now")}. You were {Js.Text(before)} at the other thing. There'll be a year of people watching you learn this one.");
        }

        private static string Name(string pos) => pos switch { "C" => "center", "LW" => "left wing", "RW" => "right wing", _ => "defenseman" };

        /// <summary>The year in public.</summary>
        internal static void NewSeason(League league)
        {
            var life = Life.Of(league);
            if (life.Facts.Or("learning", 0) != 1) return;
            life.Facts.Remove("learning");
            Life.Effect(league, "learn", 35, 82, "Learning it all again");
            Life.Effect(league, "rating", -4, 30, "Thinking about it first", key: "OffIQ");
            Life.Effect(league, "rating", -4, 30, "Thinking about it first", key: "DefIQ");
        }
    }
}
