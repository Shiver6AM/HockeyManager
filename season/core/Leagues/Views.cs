using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    // What screens are given to show. The fields are the website's API's, so that a league on the server can fill them in too.
    // Hidden things (potential, personality and so on) never go in one: they're for scouting to find out.

    public sealed class TeamInfo
    {
        public readonly string Id, City, Name, Abbr, Conference, Division;
        public readonly (string, string) Colors;
        /// <summary>"human" or "ai".</summary>
        public readonly string Controller;

        public TeamInfo(Team t) =>
            (Id, City, Name, Abbr, Colors, Conference, Division, Controller) = (t.Id, t.City, t.Name, t.Abbr, t.Colors, t.Conference, t.Division, t.Controller.Kind);
    }

    public sealed class TeamListing
    {
        public TeamInfo Team = null!;
        /// <summary>The average overall of its lineup.</summary>
        public double Rating;
        public bool Mine;
        /// <summary>It has a manager, the player or somebody else.</summary>
        public bool Taken;

        /// <summary>How strong a team is at a glance: its skaters in the lineup and its starter.</summary>
        internal static double Rate(League league, Team t)
        {
            // (In the summer, lines can still name players who have left.)
            var lineup = t.Lines.Forwards.SelectMany(x => x).Concat(t.Lines.Defense.SelectMany(x => x)).Concat(t.Lines.Goalies.Take(1))
                .Where(id => league.Players.TryGet(id, out var p) && p.TeamId == t.Id).ToList();
            if (lineup.Count == 0) return 0;
            double sum = 0;
            foreach (var id in lineup) sum += Ratings.Overall(league.Players[id]);
            return Js.Round(sum / lineup.Count * 10) / 10;
        }
    }

    /// <summary>A trade offer waiting for the player's answer.</summary>
    public sealed class OfferSummary
    {
        public string Id = "";
        public TeamInfo From = null!;
        public bool FromAi;
        public List<string> YouGet = new List<string>(), YouGive = new List<string>();
        /// <summary>1: today is the last day. Null: it stands until it's answered.</summary>
        public double? DaysLeft;
    }

    /// <summary>Where a league is: what every screen's frame shows.</summary>
    public sealed class LeagueOverview
    {
        public string Name = "";
        /// <summary>Goes up with every change to the league.</summary>
        public int Version;
        public double Season, Day, LastRegularDay, GamesToday;
        /// <summary>"regular-season", "playoffs" or "offseason".</summary>
        public string Phase = "";
        /// <summary>The same in words: "Free agency · day 4 of 10".</summary>
        public string StageLabel = "";
        public string? OffseasonStage;
        /// <summary>The day of the re-signing week and of free agency, while they're on.</summary>
        public double? ResignDay, FreeAgencyDay;
        /// <summary>A new league that hasn't played a season yet.</summary>
        public bool FreshStart;
        /// <summary>The team picking in the fantasy draft, while it's on.</summary>
        public string? FantasyOnClock;
        /// <summary>In the regular season: the last day for trades, and how many days off it is.</summary>
        public double? TradeDeadline, DaysToDeadline;
        public List<OfferSummary> TradeOffers = new List<OfferSummary>();
        public TeamInfo? Champion, MyTeam;
        public List<TeamInfo> Teams = new List<TeamInfo>();
        /// <summary>Goes up when a team's logo or uniforms change.</summary>
        public double Designs;
        public int UnreadNotices;
        /// <summary>The player may move the league on. (In a friends' league that's up to the commissioner.)</summary>
        public bool CanAdvance;
        /// <summary>What there is to know about the others in a friends' league. Null in a solo one.</summary>
        public Friends? Friends;
    }

    /// <summary>A friends' league: who's in it, and who it's waiting for.</summary>
    public sealed class Friends
    {
        /// <summary>The player made the league, and decides its settings.</summary>
        public bool Commissioner;
        public string InviteCode = "";
        public List<Friend> Members = new List<Friend>();
        /// <summary>The player has said he's ready.</summary>
        public bool Ready;
        /// <summary>The league moves on by itself: when, in milliseconds since 1970, and whether it does so early once everybody is ready.</summary>
        public double? NextAdvance;
        public bool Early;
        /// <summary>When it moves on by itself. Null if somebody does it by hand.</summary>
        public LeagueClock? Clock;
        /// <summary>The day's games being played on the ice now. The league waits for them.</summary>
        public List<HeldGame> Playing = new List<HeldGame>();
        /// <summary>A game being simcast now, which everybody can watch together. Null if there's none.</summary>
        public LiveGame? Live;
    }

    /// <summary>A game somebody is showing the others.</summary>
    public sealed class LiveGame
    {
        public double Id;
        /// <summary>Whose simcast it is, and who's playing: "Ottawa at Halifax".</summary>
        public string Host = "", Of = "";
    }

    public sealed class HeldGame
    {
        public double Id;
        /// <summary>Who's playing it.</summary>
        public string By = "";
        public bool Mine;
    }

    public sealed class Friend
    {
        public string Name = "";
        /// <summary>Null if he hasn't chosen a team.</summary>
        public string? TeamId;
        public bool Ready, Me;
        /// <summary>What the website knows him by. Empty from a website that doesn't say.</summary>
        public string Id = "";
        /// <summary>He made the league; or he may move it on as well as whoever did.</summary>
        public bool Boss, Helps;
    }

    /// <summary>A friends' league that moves on by itself: when, as the website writes it, and how many days at a time.</summary>
    public sealed class LeagueClock
    {
        public string Cron = "", Zone = "";
        public double Days = 1;
        /// <summary>It doesn't wait for the hour once everybody is ready.</summary>
        public bool Early = true;

        /// <summary>The times the website offers.</summary>
        public static readonly IReadOnlyList<(string Words, string Cron, double Days)> Usual = new[]
        {
            ("Every night at 11 PM, a day at a time", "0 23 * * *", 1.0), ("At 9 AM and 9 PM, a day at a time", "0 9,21 * * *", 1.0), ("Weeknights at 10 PM, two days at a time", "0 22 * * 1-5", 2.0),
            ("Sundays at 8 PM, a week at a time", "0 20 * * 0", 7.0),
        };

        private static readonly Dictionary<string, string> Zones = new Dictionary<string, string>
        {
            ["Newfoundland Standard Time"] = "America/St_Johns", ["Atlantic Standard Time"] = "America/Halifax", ["Eastern Standard Time"] = "America/Toronto", ["Central Standard Time"] = "America/Winnipeg",
            ["Canada Central Standard Time"] = "America/Regina", ["Mountain Standard Time"] = "America/Edmonton", ["US Mountain Standard Time"] = "America/Phoenix", ["Pacific Standard Time"] = "America/Vancouver",
            ["Yukon Standard Time"] = "America/Whitehorse", ["Alaskan Standard Time"] = "America/Anchorage", ["Hawaiian Standard Time"] = "Pacific/Honolulu", ["GMT Standard Time"] = "Europe/London",
            ["Romance Standard Time"] = "Europe/Paris", ["W. Europe Standard Time"] = "Europe/Berlin", ["Central Europe Standard Time"] = "Europe/Prague", ["Central European Standard Time"] = "Europe/Warsaw",
            ["FLE Standard Time"] = "Europe/Helsinki", ["AUS Eastern Standard Time"] = "Australia/Sydney", ["New Zealand Standard Time"] = "Pacific/Auckland",
        };

        /// <summary>A time zone as the website names it. Windows has names of its own; one that isn't known goes by its hours from Greenwich, which summer time doesn't change.</summary>
        public static string ZoneOf(TimeZoneInfo zone)
        {
            if (zone.Id.Contains('/') || zone.Id == "UTC") return zone.Id;
            if (Zones.TryGetValue(zone.Id, out var known)) return known;
            var hours = (int)Math.Round(zone.BaseUtcOffset.TotalHours);
            return hours == 0 ? "UTC" : $"Etc/GMT{(hours > 0 ? "-" : "+")}{Math.Abs(hours)}"; // (they're written the other way round)
        }
    }

    /// <summary>One of the league's sliders and where it's set.</summary>
    public sealed class SliderSetting
    {
        public Sliders.Def Slider;
        public double Value;
    }

    /// <summary>How moving the league on is going, or how it ended.</summary>
    public sealed class AdvanceProgress
    {
        /// <summary>"running", "done", "cancelled" or "failed".</summary>
        public string Status = "running";
        /// <summary>What it's heading for: "the trade deadline".</summary>
        public string Label = "";
        /// <summary>Why it failed.</summary>
        public string? Error;
        public double Season, FromDay, Day;
        public string Phase = "";
        public string? Stage;
        /// <summary>Days or steps done, and roughly how many there are in all.</summary>
        public double Done, Total = 1;
        public int Games;
        /// <summary>Phases and off-season stages begun on the way.</summary>
        public List<string> Phases = new List<string>();

        public bool Running => Status == "running";
        /// <summary>0 to 1. It only gets to 1 at the end.</summary>
        public double Fraction => Running ? System.Math.Min(0.99, Done / System.Math.Max(1, Total)) : 1;
    }
}
