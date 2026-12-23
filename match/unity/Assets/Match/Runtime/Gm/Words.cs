#nullable enable
using System;
using System.Globalization;
using HockeyGM.Season;
using Calendar = HockeyGM.Season.Calendar;

namespace HockeyGM.Game.Gm
{
    /// <summary>How the league's numbers are written. As on the website (web/src/format.ts).</summary>
    public static class Words
    {
        private static readonly CultureInfo C = CultureInfo.InvariantCulture;

        public static string N(double v) => Math.Round(v).ToString("0", C);

        /// <summary>"$8.25M", "$12.5M".</summary>
        public static string Money(double dollars) => $"{(dollars < 0 ? "−" : "")}${(Math.Abs(dollars) / 1e6).ToString(Math.Abs(dollars) >= 9.995e6 ? "0.0" : "0.00", C)}M";

        /// <summary>".913"</summary>
        public static string Pct(double? v) => v is double x ? x >= 0.9995 ? "1.000" : x.ToString(".000", C) : "–";

        public static string Average(double? v) => v is double x ? x.ToString("0.00", C) : "–";

        /// <summary>Seconds as minutes: "18:04".</summary>
        public static string Time(double seconds) => $"{(int)Math.Round(seconds) / 60}:{(int)Math.Round(seconds) % 60:00}";

        /// <summary>"+7", "−3", "0".</summary>
        public static string Signed(double v) => v > 0 ? "+" + N(v) : v < 0 ? "−" + N(-v) : "0";

        /// <summary>6'2"</summary>
        public static string Height(double inches) => $"{(int)inches / 12}'{(int)inches % 12}\"";

        public static string Place(int n) => n + ((n % 100) is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

        /// <summary>"12-5-2"</summary>
        public static string Record(RecordInfo r) => $"{N(r.W)}-{N(r.L)}-{N(r.Otl)}";

        /// <summary>"Sat, Oct 10"</summary>
        public static string Date(double season, double day) => Calendar.DateOf(season, day).ToString("ddd, MMM d", C);

        /// <summary>"Saturday"</summary>
        public static string Weekday(double season, double day) => Calendar.DateOf(season, day).ToString("dddd", C);

        /// <summary>A day still to come, from where the league is: "tonight", "tomorrow", "Saturday", "Sat, Nov 28".</summary>
        public static string When(LeagueOverview o, double day) => (day - o.Day) switch { <= 0 => "tonight", 1 => "tomorrow", < 7 => Weekday(o.Season, day), _ => Date(o.Season, day) };

        /// <summary>One that has been: "Wed", or "Nov 12" when that's more than a week ago.</summary>
        public static string Since(LeagueOverview o, double season, double day) =>
            season != o.Season || o.Phase == "offseason" ? Season(season) : Calendar.DateOf(season, day).ToString(o.Day - day < 7 ? "ddd" : "MMM d", C);

        /// <summary>"2026-27"</summary>
        public static string Season(double year) => $"{N(year)}-{((int)year + 1) % 100:00}";

        /// <summary>"3 days ago", from milliseconds since 1970.</summary>
        public static string Ago(double at, DateTimeOffset now)
        {
            var gone = now - DateTimeOffset.FromUnixTimeMilliseconds((long)at);
            static string Some(double n, string unit) => $"{(int)n} {unit}{((int)n == 1 ? "" : "s")} ago";
            return gone.TotalMinutes < 1 ? "just now" : gone.TotalHours < 1 ? Some(gone.TotalMinutes, "minute") : gone.TotalDays < 1 ? Some(gone.TotalHours, "hour") : gone.TotalDays < 60 ? Some(gone.TotalDays, "day") : Some(gone.TotalDays / 30.4, "month");
        }

        /// <summary>How good a rating is, as a style: gold, green, plain or faint.</summary>
        public static string Tone(double rating) => rating >= 85 ? "tone-top" : rating >= 76 ? "tone-good" : rating >= 64 ? "tone-fair" : "tone-low";

        public static string GradeTone(string grade) => grade[0] switch { 'A' => "tone-top", 'B' => "tone-good", 'C' => "tone-fair", _ => "tone-low" };

        /// <summary>"Out 12 days", "Day to day".</summary>
        public static string Out(PlayerInfo p) => p.DayToDay ? "Day to day" : p.DaysOut == 1 ? "Out 1 day" : $"Out {N(p.DaysOut)} days";

        /// <summary>Over a column, where there isn't room for more.</summary>
        public static readonly string[] SkaterHeads = { "Skating", "Shot", "Passing", "Hands", "Offence", "Defence", "Checking", "Faceoffs", "Discipline", "Stamina" };
        public static readonly string[] SkaterLong = { "Skating", "Shooting", "Passing", "Puck handling", "Offensive sense", "Defensive sense", "Checking", "Faceoffs", "Discipline", "Endurance" };
        public static readonly string[] GoalieHeads = { "Reflexes", "Position", "Rebounds", "Mental" };
        public static readonly string[] GoalieLong = { "Reflexes", "Positioning", "Rebound control", "Mental game" };
    }
}
