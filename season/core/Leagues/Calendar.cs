using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>How far to move a league: a number of days (or steps, in the off-season), or up to a point in the year.</summary>
    public sealed class AdvanceTarget
    {
        /// <summary>The points in the year that can be asked for.</summary>
        public const string Playoffs = "playoffs", EndOfSeason = "end-of-season", NextSeason = "next-season", TradeDeadline = "trade-deadline",
            FreeAgency = "free-agency", TrainingCamp = "training-camp";

        public readonly double Days;
        public readonly string? To;

        private AdvanceTarget(double days, string? to) => (Days, To) = (days, to);

        public static AdvanceTarget For(double days) =>
            days >= 1 && days <= 400 && days == Math.Floor(days) ? new AdvanceTarget(days, null) : throw new ArgumentOutOfRangeException(nameof(days));

        public static AdvanceTarget Until(string point) => point switch
        {
            Playoffs or EndOfSeason or NextSeason or TradeDeadline or FreeAgency or TrainingCamp => new AdvanceTarget(0, point),
            _ => throw new ArgumentException($"There's no \"{point}\" to advance to", nameof(point)),
        };
    }

    /// <summary>
    /// Where a league is in its year, in words, and how far it is to a point in it. The twin of the site's stageLabel
    /// (routers/leagues.ts) and of the target half of its advance.ts.
    /// </summary>
    public static class Calendar
    {
        /// <summary>The date of a day of the season: the first is the first Tuesday of October.</summary>
        public static DateTime DateOf(double season, double day)
        {
            var october = new DateTime((int)season, 10, 1);
            return october.AddDays((2 - (int)october.DayOfWeek + 7) % 7 + (int)day);
        }

        /// <summary>What's still to come this season, the soonest first: the day of it, and what it is.</summary>
        internal static List<(double Day, string What)> Ahead(League league)
        {
            if (league.Phase == "offseason") return new List<(double, string)>();
            var (last, deadline) = (GameDay.LastDay(league), Trades.Deadline(league));
            var dates = new List<(double Day, string What)> { (0, "Opening night"), (deadline, "Trade deadline"), (last, "Regular season ends") };
            if (league.Playoffs == null) dates.Add((last + 2, "Playoffs begin"));
            if (league.Career != null && Elsewhere.BigWinter(league)) dates.Add((Elsewhere.Stops, "The league stops for the world tournament"));
            return dates.Where(d => d.Day >= league.Day).OrderBy(d => d.Day).ToList();
        }

        /// <summary>"Regular season · deadline in 3d", "Free agency · day 4 of 10".</summary>
        public static string Label(League league, double now)
        {
            if (league.Fantasy is FantasyDraft f && f.Done != true)
                return f.Started ? $"Fantasy draft · pick {Js.Text(f.Current + 1)} of {f.Picks.Count}" : "Pre-draft (fantasy)";
            if (league.Phase == "regular-season")
            {
                if (league.Day == 0) return "Opening night";
                var d = Trades.Deadline(league) - league.Day;
                if (d > 0 && d <= 7) return $"Regular season · deadline in {Js.Text(d)}d";
                if (d == 0) return "Trade deadline day";
                return d < 0 ? "Regular season · stretch run" : "Regular season";
            }
            if (league.Phase == "playoffs")
                return (league.Playoffs?.Rounds.Count ?? 0) switch
                {
                    1 => "Playoffs · first round",
                    2 => "Playoffs · second round",
                    3 => "Conference finals",
                    4 => "Championship final",
                    _ => "Playoffs",
                };
            var os = league.Offseason;
            if (os == null) return "Season review";
            switch (os.Stage)
            {
                case "fantasy-draft":
                    return "Fantasy draft";
                case "draft":
                    var draft = os.Draft;
                    if (draft.LotteryHeld == false || draft.LotteryShow is double shown && shown != 0 && now < shown + Drafts.LotteryShowLength(league)) return "Draft lottery";
                    return draft.Current == 0 && draft.Clock == null
                        ? "Pre-draft"
                        : $"Entry draft · pick {Js.Text(Math.Min(draft.Current + 1, draft.Picks.Count))} of {draft.Picks.Count}";
                case "re-sign":
                    return $"Re-signing window · day {Js.Text(os.ResignDay ?? Offseason.ResignDays)} of {Js.Text(Offseason.ResignDays)}";
                case "free-agency":
                    return $"Free agency · day {Js.Text(FreeDay(os))} of {Js.Text(FreeAgency.Days)}";
                case "training-camp":
                    return "Pre-season · training camp";
                default:
                    return "Offseason";
            }
        }

        /// <summary>The day of free agency, without filling it in (as <see cref="FreeAgency.Today"/> does).</summary>
        internal static double FreeDay(OffseasonState os) => os.FaDay ?? ((os.FaRound ?? 1) - 1) * 3 + 1;

        /// <summary>What is being simmed to: "3 days", "the trade deadline".</summary>
        internal static string Name(AdvanceTarget target, bool summer) => target.To switch
        {
            null when summer => target.Days == 1 ? "next step" : $"{Js.Text(target.Days)} steps",
            null => target.Days == 1 ? "1 day" : $"{Js.Text(target.Days)} days",
            AdvanceTarget.Playoffs => "the end of the regular season",
            AdvanceTarget.EndOfSeason => "the end of the playoffs",
            AdvanceTarget.NextSeason => "next season",
            AdvanceTarget.TradeDeadline => "the trade deadline",
            AdvanceTarget.FreeAgency => "free agency",
            _ => "the end of free agency",
        };

        /// <summary>Roughly how many days or steps it takes, for a progress bar.</summary>
        internal static double Estimate(League league, AdvanceTarget target)
        {
            var left = league.Phase == "regular-season" ? Math.Max(0, GameDay.LastDay(league) - league.Day + 1) : 0;
            var playoffs = league.Phase == "offseason" ? 0 : league.Phase == "playoffs" ? 40 : 60;
            return target.To switch
            {
                null => target.Days,
                AdvanceTarget.Playoffs => left,
                AdvanceTarget.TradeDeadline => Math.Max(1, Trades.Deadline(league) - league.Day),
                AdvanceTarget.EndOfSeason => left + playoffs,
                AdvanceTarget.FreeAgency => 9,
                AdvanceTarget.TrainingCamp => league.Offseason?.Stage == "free-agency" ? FreeAgency.Days - FreeDay(league.Offseason) + 1 : FreeAgency.Days + 9,
                _ => left + playoffs + 16 + FreeAgency.Days,
            };
        }

        /// <param name="done">Days or steps so far.</param>
        /// <param name="from">The phase it set off from.</param>
        /// <param name="ended">The season has ended on the way.</param>
        internal static bool Reached(League league, AdvanceTarget target, double done, string from, bool ended)
        {
            var summer = league.Phase == "offseason";
            switch (target.To)
            {
                case null:
                    // (Days never carry over into the off-season, nor its steps into a season.)
                    return done >= target.Days || summer != (from == "offseason");
                case AdvanceTarget.Playoffs:
                    return league.Phase != "regular-season";
                case AdvanceTarget.TradeDeadline:
                    return league.Phase != "regular-season" || league.Day >= Trades.Deadline(league);
                case AdvanceTarget.EndOfSeason:
                    return summer;
                case AdvanceTarget.FreeAgency:
                    return !summer || league.Offseason != null && !BeforeFreeAgency(league.Offseason);
                case AdvanceTarget.TrainingCamp:
                    return !summer || league.Offseason?.Stage == "training-camp";
                default:
                    return league.Phase == "regular-season" && (from == "offseason" || ended);
            }
        }

        /// <summary>Refuses a point in the year that has passed or isn't coming.</summary>
        internal static void Check(League league, AdvanceTarget target)
        {
            static Exception No(string why) => new InvalidOperationException(why);
            var to = target.To;
            if (to == null) return;
            if (league.Phase == "offseason")
            {
                if (to != AdvanceTarget.NextSeason && to != AdvanceTarget.FreeAgency && to != AdvanceTarget.TrainingCamp) throw No("The season is over. Advance through the offseason instead.");
                if (to == AdvanceTarget.TrainingCamp && league.Offseason?.Stage == "training-camp") throw No("Free agency is already over");
                if (to == AdvanceTarget.FreeAgency && league.Offseason != null && !BeforeFreeAgency(league.Offseason)) throw No("Free agency is already open");
                return;
            }
            if (to == AdvanceTarget.FreeAgency || to == AdvanceTarget.TrainingCamp) throw No("Free agency is in the offseason");
            if (to != AdvanceTarget.TradeDeadline) return;
            if (league.Phase != "regular-season") throw No("The trade deadline is during the regular season");
            var day = Trades.Deadline(league);
            if (league.Day >= day) throw No(league.Day == day ? "It is already deadline day" : "The trade deadline has passed");
        }

        private static bool BeforeFreeAgency(OffseasonState os) => new[] { "fantasy-draft", "draft", "re-sign" }.Contains(os.Stage);
    }
}
