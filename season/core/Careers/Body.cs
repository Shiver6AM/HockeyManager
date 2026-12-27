using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// What his body has been through. Minutes, hits, blocked shots and every injury he played on are kept for life, part by part, and from
    /// his late twenties each summer takes something for them. Until then nobody would know.
    /// </summary>
    public static class Body
    {
        /// <summary>The parts of him, what each is used for, and what wears it.</summary>
        public static readonly (string Id, string Name, SkaterRating[] Ratings, string From)[] Parts =
        {
            ("legs", "Legs", new[] { SkaterRating.Skating, SkaterRating.Endurance }, "minutes, and blocked shots"),
            ("hands", "Hands", new[] { SkaterRating.Shooting, SkaterRating.Handling }, "blocked shots, and playing on a bad wrist"),
            ("frame", "Back and shoulders", new[] { SkaterRating.Checking, SkaterRating.Endurance }, "hits, given and taken"),
            ("head", "Head", new[] { SkaterRating.OffIQ, SkaterRating.DefIQ }, "knocks"),
        };

        /// <summary>From this age it's paid for. A part worn right through takes this much a summer more with every year.</summary>
        private const int From = 27;
        private const double EachYear = 0.5, Most = 3;

        public static double Of(Career c, string part) => c.Business?.Wear.Or(part, 0) ?? 0;

        internal static void Wear(League league, string part, double by)
        {
            var b = Talks.Of(league);
            if (by > 1 && Callings.Has(league.Career!, "It's Nothing")) by /= 2; // (an injury, not a night's work)
            b.Wear[part] = Math.Round(Math.Max(0, Math.Min(100, b.Wear.Or(part, 0) + by)) * 100) / 100;
        }

        /// <summary>Which part an injury is to.</summary>
        internal static string PartOf(string injury)
        {
            var s = injury.ToLowerInvariant();
            bool Any(params string[] words) => words.Any(s.Contains);
            return Any("concussion") ? "head" : Any("hand", "finger", "wrist") ? "hands" : Any("upper", "shoulder", "back") ? "frame" : "legs";
        }

        /// <summary>What a game did to him.</summary>
        /// <param name="taken">Hits he took, or less than 0 if nobody counted.</param>
        internal static void AfterGame(League league, SkaterGameLine line, double taken)
        {
            var (life, me) = (Life.Of(league), Careers.Me(league));
            var minutes = Math.Min(30, line.Toi / 60);
            if (taken < 0) taken = minutes * 0.09;
            Wear(league, "legs", minutes * 0.0022 + line.Blk * 0.022);
            Wear(league, "hands", minutes * 0.0008 + line.Blk * 0.028);
            Wear(league, "frame", line.Hits * 0.016 + Math.Min(8, taken) * 0.024);
            if (life.Effects.Find(e => e.Kind == "rating" && e.Text is "Playing on it" or "You can't feel it" or "Nobody knows") is { Key: { } key }) Wear(league, key is "Shooting" or "Handling" ? "hands" : "legs", 0.4);
            // (It's written down on the night, whatever he does about it afterwards.)
            if (me.Injury is { } i && i.SinceDay == league.Day) Wear(league, PartOf(i.Type), PartOf(i.Type) == "head" ? 9 + i.DaysLeft * 0.05 : Math.Min(8, i.DaysLeft * 0.07));
        }

        /// <summary>What a part will take off what it's used for this summer.</summary>
        public static double Takes(League league, string part)
        {
            var age = Ratings.Age(Careers.Me(league), league.Season) + 1;
            return age < From ? 0 : Math.Min(Most, Of(league.Career!, part) / 100 * (age - From + 1) * EachYear);
        }

        /// <summary>The first day of the summer: what it all cost, and then what he does with the months.</summary>
        internal static void Summer(League league)
        {
            var (c, me, b) = (league.Career!, Careers.Me(league), Talks.Of(league));
            if (b.Summer == league.Season) return;
            b.Summer = league.Season;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-body:{Js.Text(league.Season)}"));
            foreach (var part in Parts)
            {
                var takes = Takes(league, part.Id);
                double lost = 0;
                foreach (var k in part.Ratings)
                {
                    var off = Math.Floor(takes) + (rng.Chance(takes - Math.Floor(takes)) ? 1 : 0);
                    lost += off;
                    Rate(me, k, -off);
                }
                if (lost >= 2) Careers.Tell(league, part.Id switch
                {
                    "legs" => "Your legs aren't what they were. All those minutes, and all those pucks you got in front of.",
                    "hands" => "You can't close your left hand all the way in the mornings. The doctor counts the pucks it has stopped.",
                    "frame" => "It takes you an hour to stand up straight now. Everybody you ever hit is in there somewhere.",
                    _ => "You lose the thread sometimes, late in a day. You've started writing things down.",
                });
            }
            if (c.Life != null && c.Life.Scene == null) c.Life.Scene = new CareerMoment { Id = "summer", Who = new JsMap<string>() };
        }

        internal static void Rate(Player me, SkaterRating k, double by) => me.Skater![k] = Math.Max(25, Math.Min(99, me.Skater[k] + by));

        /// <summary>Opening night: what the summer still owes him.</summary>
        internal static void Opening(League league)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            if (c.Life is not { } life) return;
            void Out(string fact, string what, double days)
            {
                if (life.Facts.Or(fact, 0) != 1) return;
                life.Facts.Remove(fact);
                me.Injury = new Injury { Type = what, Severity = "medium-term", DaysLeft = Math.Max(days, me.Injury?.DaysLeft ?? 0), SinceDay = 0 };
            }
            Out("operated", "Getting over the operation", 24);
            Out("held-out", "Not signed", 20);
        }
    }
}
