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

        /// <summary>A position in full: "left wing".</summary>
        public static string Position(string pos) => pos switch { "C" => "center", "LW" => "left wing", "RW" => "right wing", "D" => "defense", "G" => "goalie", _ => pos };

        public static string First(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>The kind of player he is: "Sniper", "Shutdown".</summary>
        public static string Style(PlayerInfo p) => p.Archetype.EndsWith(" D", StringComparison.Ordinal) ? p.Archetype.Substring(0, p.Archetype.Length - 2) : p.Archetype;

        /// <summary>"Left wing, 25, sniper"</summary>
        public static string About(PlayerInfo p) => $"{First(Position(p.Pos))}, {N(p.Age)}, {Style(p).ToLowerInvariant()}";

        public static string Country(string code) => code switch
        {
            "CAN" => "Canada", "USA" => "United States", "SWE" => "Sweden", "FIN" => "Finland", "RUS" => "Russia", "CZE" => "Czechia", "SVK" => "Slovakia", "GER" => "Germany", "SUI" => "Switzerland",
            "LAT" => "Latvia", "DEN" => "Denmark", "NOR" => "Norway", "AUT" => "Austria", "FRA" => "France", "BLR" => "Belarus", "SLO" => "Slovenia", _ => code,
        };

        /// <summary>"Won 2-1", "Lost 4-5 (OT)": his team's goals first.</summary>
        public static string Result(GameInfo g, string teamId)
        {
            var home = g.Home.Id == teamId;
            var (us, them) = home ? (g.HomeScore, g.AwayScore) : (g.AwayScore, g.HomeScore);
            return $"{(us > them ? "Won" : "Lost")} {N(us)}-{N(them)}{(g.Shootout ? " (SO)" : g.Overtime ? " (OT)" : "")}";
        }

        /// <summary>"at Regina", or "Regina" at home.</summary>
        public static string Against(GameInfo g, string teamId) => g.Home.Id == teamId ? g.Away.City : $"at {g.Home.City}";

        /// <summary>"3 of them", "one of them".</summary>
        public static string Some(double n, string one, string? many = null) => $"{N(n)} {(Math.Round(n) == 1 ? one : many ?? one + "s")}";

        /// <summary>"+0.4", "−1.2"</summary>
        public static string Gain(double v) => (v < -0.04 ? "−" : v > 0.04 ? "+" : "") + Math.Abs(v).ToString("0.0", C);

        /// <summary>What he is when his contract ends.</summary>
        public static string Then(string expiresAs) => expiresAs == "UFA" ? "Unrestricted free agent" : expiresAs == "RFA" ? "Restricted free agent" : "–";

        /// <summary>"One-way", "Two-way", "Entry level".</summary>
        public static string Deal(PlayerInfo p) => p.Salary == null ? "Unsigned" : p.EntryLevel ? "Entry level" : p.TwoWay ? "Two-way" : "One-way";

        /// <summary>"Out 12 days", "Day to day".</summary>
        public static string Out(PlayerInfo p) => p.DayToDay ? "Day to day" : p.DaysOut == 1 ? "Out 1 day" : $"Out {N(p.DaysOut)} days";

        /// <summary>Over a column, where there isn't room for more.</summary>
        public static readonly string[] SkaterHeads = { "Skating", "Shot", "Passing", "Hands", "Offense", "Defense", "Checking", "Faceoffs", "Discipline", "Stamina" };
        public static readonly string[] SkaterLong = { "Skating", "Shooting", "Passing", "Puck handling", "Offensive sense", "Defensive sense", "Checking", "Faceoffs", "Discipline", "Endurance" };
        public static readonly string[] Roles = { "Net front", "Slot", "Half wall", "One-timer", "Point", "Forecheck", "Transition", "Killing, forward", "Killing, defense", "Shootout" };
        /// <summary>What each of those jobs is.</summary>
        public static readonly string[] RoleHelp =
        {
            "Screens, tips and rebounds in front of the net", "Quick shots and passes from the middle of the power play", "Runs the power play from the half wall: vision and passing", "Hammers one-timers from the flank",
            "Walks the blue line: shots through traffic and puck movement", "Pressures defenders and wins pucks back", "Carries the puck up ice and makes plays off the rush", "Reads passing lanes and pressures on the penalty kill",
            "Clears the crease and blocks shots on the penalty kill", "Beats goalies one-on-one",
        };
        public static readonly string[] GoalieHeads = { "Reflexes", "Position", "Rebounds", "Mental" };
        public static readonly string[] GoalieLong = { "Reflexes", "Positioning", "Rebound control", "Mental game" };
    }
}
