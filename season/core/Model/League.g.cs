// Generated from packages/sim-core/src/types.ts by `npm run season:types`. Do not edit by hand.
#nullable enable
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>Arrays with a fixed place for each value.</summary>
    internal static class Tuples
    {
        public static (string, double, double) ReadStringNumberNumber(JsReader r)
        {
            r.BeginArray();
            r.Item();
            var a = r.String();
            r.Item();
            var b = r.Number();
            r.Item();
            var c = r.Number();
            r.EndArray();
            return (a, b, c);
        }
        public static void WriteStringNumberNumber(JsWriter w, (string, double, double) t)
        {
            w.BeginArray();
            w.Item();
            w.Value(t.Item1);
            w.Item();
            w.Value(t.Item2);
            w.Item();
            w.Value(t.Item3);
            w.EndArray();
        }

        public static (string, double) ReadStringNumber(JsReader r)
        {
            r.BeginArray();
            r.Item();
            var a = r.String();
            r.Item();
            var b = r.Number();
            r.EndArray();
            return (a, b);
        }
        public static void WriteStringNumber(JsWriter w, (string, double) t)
        {
            w.BeginArray();
            w.Item();
            w.Value(t.Item1);
            w.Item();
            w.Value(t.Item2);
            w.EndArray();
        }

        public static (double, double) ReadNumberNumber(JsReader r)
        {
            r.BeginArray();
            r.Item();
            var a = r.Number();
            r.Item();
            var b = r.Number();
            r.EndArray();
            return (a, b);
        }
        public static void WriteNumberNumber(JsWriter w, (double, double) t)
        {
            w.BeginArray();
            w.Item();
            w.Value(t.Item1);
            w.Item();
            w.Value(t.Item2);
            w.EndArray();
        }

        public static (double, double, List<double?>?) ReadNumberNumberList(JsReader r)
        {
            r.BeginArray();
            r.Item();
            var a = r.Number();
            r.Item();
            var b = r.Number();
            List<double?>? c = r.NextItem() ? r.List(static r => r.Null() ? null : (double?)r.Number()) : null;
            r.EndArray();
            return (a, b, c);
        }
        public static void WriteNumberNumberList(JsWriter w, (double, double, List<double?>?) t)
        {
            w.BeginArray();
            w.Item();
            w.Value(t.Item1);
            w.Item();
            w.Value(t.Item2);
            if (t.Item3 != null) { w.Item(); w.List(t.Item3, static (w, x) => { if (x == null) w.Null(); else w.Value(x.Value); }); }
            w.EndArray();
        }

        public static (string, string) ReadStringString(JsReader r)
        {
            r.BeginArray();
            r.Item();
            var a = r.String();
            r.Item();
            var b = r.String();
            r.EndArray();
            return (a, b);
        }
        public static void WriteStringString(JsWriter w, (string, string) t)
        {
            w.BeginArray();
            w.Item();
            w.Value(t.Item1);
            w.Item();
            w.Value(t.Item2);
            w.EndArray();
        }
    }

    public sealed partial class AdvanceMode : JsObject
    {
        public string Mode = "";
        /// <summary>Cron expression in the league's timezone, e.g. "0 23 * * *".</summary>
        public string? Cron;
        public string? Timezone;
        /// <summary>Sim days to advance per scheduled tick.</summary>
        public double? DaysPerTick;
        /// <summary>If true, a tick fires early once every human manager has readied up.</summary>
        public bool? AdvanceEarlyWhenAllReady;

        public static AdvanceMode Read(JsReader r)
        {
            var o = new AdvanceMode();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "mode": o.Mode = r.String(); seen |= 1UL << 0; break;
                    case "cron": if (r.Null()) r.Note("null"); else o.Cron = r.String(); break;
                    case "timezone": if (r.Null()) r.Note("null"); else o.Timezone = r.String(); break;
                    case "daysPerTick": if (r.Null()) r.Note("null"); else o.DaysPerTick = r.Number(); break;
                    case "advanceEarlyWhenAllReady": if (r.Null()) r.Note("null"); else o.AdvanceEarlyWhenAllReady = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 1) - 1) r.Missing(seen, "mode");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (AdvanceEarlyWhenAllReady != null) { w.Key("advanceEarlyWhenAllReady"); w.Value(AdvanceEarlyWhenAllReady.Value); }
            if (Cron != null) { w.Key("cron"); w.Value(Cron); }
            if (DaysPerTick != null) { w.Key("daysPerTick"); w.Value(DaysPerTick.Value); }
            w.Key("mode"); w.Value(Mode);
            if (Timezone != null) { w.Key("timezone"); w.Value(Timezone); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class AiPitch : JsObject
    {
        /// <summary>The offer clock (see offerClock) when it was made, and the last day it stands.</summary>
        public double Clock;
        public double Expires;
        /// <summary>The player the call was about.</summary>
        public string Headline = "";
        /// <summary>What their GM said.</summary>
        public string Pitch = "";

        public static AiPitch Read(JsReader r)
        {
            var o = new AiPitch();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "clock": o.Clock = r.Number(); seen |= 1UL << 0; break;
                    case "expires": o.Expires = r.Number(); seen |= 1UL << 1; break;
                    case "headline": o.Headline = r.String(); seen |= 1UL << 2; break;
                    case "pitch": o.Pitch = r.String(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "clock", "expires", "headline", "pitch");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("clock"); w.Value(Clock);
            w.Key("expires"); w.Value(Expires);
            w.Key("headline"); w.Value(Headline);
            w.Key("pitch"); w.Value(Pitch);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class AwardWinner : JsObject
    {
        public string? PlayerId;
        public string TeamId = "";
        /// <summary>Short, human-readable reason, e.g. "132 PTS".</summary>
        public string Note = "";

        public static AwardWinner Read(JsReader r)
        {
            var o = new AwardWinner();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "playerId": o.PlayerId = r.Null() ? null : r.String(); seen |= 1UL << 0; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 1; break;
                    case "note": o.Note = r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "playerId", "teamId", "note");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("note"); w.Value(Note);
            w.Key("playerId"); if (PlayerId == null) w.Null(); else w.Value(PlayerId);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class BoxScore : JsObject
    {
        public TeamGameLine Home = null!;
        public TeamGameLine Away = null!;
        public bool Overtime;
        public bool Shootout;
        public List<GoalEvent> Goals = new();
        public List<PenaltyEvent> Penalties = new();
        public List<InjuryEvent> Injuries = new();
        /// <summary>Who dressed for each side (skaters and goalies).</summary>
        public BoxScoreRosters Rosters = null!;
        public JsMap<SkaterGameLine> Skaters = new();
        public JsMap<GoalieGameLine> Goalies = new();
        /// <summary>Player credited with the game-winning goal (not in shootouts).</summary>
        public string? Gwg;
        public List<string> Stars = new();

        public static BoxScore Read(JsReader r)
        {
            var o = new BoxScore();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "home": o.Home = TeamGameLine.Read(r); seen |= 1UL << 0; break;
                    case "away": o.Away = TeamGameLine.Read(r); seen |= 1UL << 1; break;
                    case "overtime": o.Overtime = r.Bool(); seen |= 1UL << 2; break;
                    case "shootout": o.Shootout = r.Bool(); seen |= 1UL << 3; break;
                    case "goals": o.Goals = r.List(static r => GoalEvent.Read(r)); seen |= 1UL << 4; break;
                    case "penalties": o.Penalties = r.List(static r => PenaltyEvent.Read(r)); seen |= 1UL << 5; break;
                    case "injuries": o.Injuries = r.List(static r => InjuryEvent.Read(r)); seen |= 1UL << 6; break;
                    case "rosters": o.Rosters = BoxScoreRosters.Read(r); seen |= 1UL << 7; break;
                    case "skaters": o.Skaters = r.Map(static r => SkaterGameLine.Read(r)); seen |= 1UL << 8; break;
                    case "goalies": o.Goalies = r.Map(static r => GoalieGameLine.Read(r)); seen |= 1UL << 9; break;
                    case "gwg": o.Gwg = r.Null() ? null : r.String(); seen |= 1UL << 10; break;
                    case "stars": o.Stars = r.List(static r => r.String()); seen |= 1UL << 11; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 12) - 1) r.Missing(seen, "home", "away", "overtime", "shootout", "goals", "penalties", "injuries", "rosters", "skaters", "goalies", "gwg", "stars");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("away"); Away.Write(w);
            w.Key("goalies"); w.Map(Goalies, static (w, x) => { x.Write(w); });
            w.Key("goals"); w.List(Goals, static (w, x) => { x.Write(w); });
            w.Key("gwg"); if (Gwg == null) w.Null(); else w.Value(Gwg);
            w.Key("home"); Home.Write(w);
            w.Key("injuries"); w.List(Injuries, static (w, x) => { x.Write(w); });
            w.Key("overtime"); w.Value(Overtime);
            w.Key("penalties"); w.List(Penalties, static (w, x) => { x.Write(w); });
            w.Key("rosters"); Rosters.Write(w);
            w.Key("shootout"); w.Value(Shootout);
            w.Key("skaters"); w.Map(Skaters, static (w, x) => { x.Write(w); });
            w.Key("stars"); w.List(Stars, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class BoxScoreRosters : JsObject
    {
        public List<string> Home = new();
        public List<string> Away = new();

        public static BoxScoreRosters Read(JsReader r)
        {
            var o = new BoxScoreRosters();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "home": o.Home = r.List(static r => r.String()); seen |= 1UL << 0; break;
                    case "away": o.Away = r.List(static r => r.String()); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "home", "away");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("away"); w.List(Away, static (w, x) => { w.Value(x); });
            w.Key("home"); w.List(Home, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A pro career: everything about it that isn't the player himself, who is one of the league's.</summary>
    public sealed partial class Career : JsObject
    {
        public string PlayerId = "";
        /// <summary>Where he comes from: 'rink-rat', 'name', 'late-start' or 'import'.</summary>
        public string Opening = "";
        /// <summary>How highly he was picked: 'undrafted' (or none), 'late' or 'top'.</summary>
        public string? Way;
        /// <summary>The number on his back, wherever he plays.</summary>
        public double Number;
        /// <summary>How his games are played: the level, and minutes a period.</summary>
        public string Level = "";
        public double Minutes;
        /// <summary>'camp' until opening night of his first season.</summary>
        public string Stage = "";
        public double CampGames;
        /// <summary>What he has learned in all, and points that didn't come from levels.</summary>
        public double Xp;
        public double Extra;
        /// <summary>Points he may still take back this year.</summary>
        public double Back;
        /// <summary>Nodes of the skill web, in the order he took them, the start first.</summary>
        public List<string> Taken = new();
        /// <summary>One Spot: which of the five he chose.</summary>
        public double? Spot;
        /// <summary>The Shadow: the opponent he follows. Nobody Touches Him: the teammate he looks after. (None leaves it to the match: their best.)</summary>
        public string? Shadow;
        public string? Ward;
        /// <summary>Everybody he has ever played beside.</summary>
        public List<string>? Mates;
        /// <summary>What the coach thinks of him, 0 to 100.</summary>
        public double Trust;
        /// <summary>The team he's with, and where he played last: 'L4', 'P2', 'scratch'.</summary>
        public string TeamId = "";
        public string Line = "";
        /// <summary>Games in a row he has sat, games sat this season, and games in a row on the same line.</summary>
        public double Sat;
        public double Rested;
        public double Same;
        /// <summary>He has asked the coach to sit him.</summary>
        public bool? Resting;
        /// <summary>Hits he has given, for a man who pays for them.</summary>
        public double Wear;
        /// <summary>Games against each team this season.</summary>
        public JsMap<double> Met = new();
        /// <summary>What the match saw of the game he has just played, until its day is over.</summary>
        public string? Watched;
        /// <summary>His last games, the newest last.</summary>
        public List<CareerGame> Games = new();
        /// <summary>What has happened to him that stays: they go in the sockets of the skill web.</summary>
        public List<CareerMark>? Marks;
        /// <summary>Callings he has earned, and the one he answered.</summary>
        public List<string>? Called;
        public CareerCalling? Calling;
        /// <summary>The deals he can choose from, when his is up.</summary>
        public List<CareerOffer>? Offers;
        /// <summary>What has happened to him, the newest last.</summary>
        public List<CareerEvent> Story = new();
        /// <summary>Everything off the ice. (Careers begun before there was any have none until their next day.)</summary>
        public CareerLife? Life;
        public CareerBusiness? Business;
        /// <summary>Where he plays while it isn't in the big league, and what he has done there before, the newest last.</summary>
        public CareerAway? Away;
        public List<CareerSpell>? Spells;
        /// <summary>The season he has said is his last.</summary>
        public double? Last;
        /// <summary>When he became another kind of player, and what he was before.</summary>
        public List<CareerChange>? Changed;
        /// <summary>He has stopped.</summary>
        public CareerEnd? Ended;

        public static Career Read(JsReader r)
        {
            var o = new Career();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 0; break;
                    case "opening": o.Opening = r.String(); seen |= 1UL << 1; break;
                    case "way": if (r.Null()) r.Note("null"); else o.Way = r.String(); break;
                    case "number": o.Number = r.Number(); seen |= 1UL << 2; break;
                    case "level": o.Level = r.String(); seen |= 1UL << 3; break;
                    case "minutes": o.Minutes = r.Number(); seen |= 1UL << 4; break;
                    case "stage": o.Stage = r.String(); seen |= 1UL << 5; break;
                    case "campGames": o.CampGames = r.Number(); seen |= 1UL << 6; break;
                    case "xp": o.Xp = r.Number(); seen |= 1UL << 7; break;
                    case "extra": o.Extra = r.Number(); seen |= 1UL << 8; break;
                    case "back": o.Back = r.Number(); seen |= 1UL << 9; break;
                    case "taken": o.Taken = r.List(static r => r.String()); seen |= 1UL << 10; break;
                    case "spot": if (r.Null()) r.Note("null"); else o.Spot = r.Number(); break;
                    case "shadow": if (r.Null()) r.Note("null"); else o.Shadow = r.String(); break;
                    case "ward": if (r.Null()) r.Note("null"); else o.Ward = r.String(); break;
                    case "mates": if (r.Null()) r.Note("null"); else o.Mates = r.List(static r => r.String()); break;
                    case "trust": o.Trust = r.Number(); seen |= 1UL << 11; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 12; break;
                    case "line": o.Line = r.String(); seen |= 1UL << 13; break;
                    case "sat": o.Sat = r.Number(); seen |= 1UL << 14; break;
                    case "rested": o.Rested = r.Number(); seen |= 1UL << 15; break;
                    case "same": o.Same = r.Number(); seen |= 1UL << 16; break;
                    case "resting": if (r.Null()) r.Note("null"); else o.Resting = r.Bool(); break;
                    case "wear": o.Wear = r.Number(); seen |= 1UL << 17; break;
                    case "met": o.Met = r.Map(static r => r.Number()); seen |= 1UL << 18; break;
                    case "watched": if (r.Null()) r.Note("null"); else o.Watched = r.String(); break;
                    case "games": o.Games = r.List(static r => CareerGame.Read(r)); seen |= 1UL << 19; break;
                    case "marks": if (r.Null()) r.Note("null"); else o.Marks = r.List(static r => CareerMark.Read(r)); break;
                    case "called": if (r.Null()) r.Note("null"); else o.Called = r.List(static r => r.String()); break;
                    case "calling": if (r.Null()) r.Note("null"); else o.Calling = CareerCalling.Read(r); break;
                    case "offers": if (r.Null()) r.Note("null"); else o.Offers = r.List(static r => CareerOffer.Read(r)); break;
                    case "story": o.Story = r.List(static r => CareerEvent.Read(r)); seen |= 1UL << 20; break;
                    case "life": if (r.Null()) r.Note("null"); else o.Life = CareerLife.Read(r); break;
                    case "business": if (r.Null()) r.Note("null"); else o.Business = CareerBusiness.Read(r); break;
                    case "away": if (r.Null()) r.Note("null"); else o.Away = CareerAway.Read(r); break;
                    case "spells": if (r.Null()) r.Note("null"); else o.Spells = r.List(static r => CareerSpell.Read(r)); break;
                    case "last": if (r.Null()) r.Note("null"); else o.Last = r.Number(); break;
                    case "changed": if (r.Null()) r.Note("null"); else o.Changed = r.List(static r => CareerChange.Read(r)); break;
                    case "ended": if (r.Null()) r.Note("null"); else o.Ended = CareerEnd.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 21) - 1) r.Missing(seen, "playerId", "opening", "number", "level", "minutes", "stage", "campGames", "xp", "extra", "back", "taken", "trust", "teamId", "line", "sat", "rested", "same", "wear", "met", "games", "story");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Away != null) { w.Key("away"); Away.Write(w); }
            w.Key("back"); w.Value(Back);
            if (Business != null) { w.Key("business"); Business.Write(w); }
            if (Called != null) { w.Key("called"); w.List(Called, static (w, x) => { w.Value(x); }); }
            if (Calling != null) { w.Key("calling"); Calling.Write(w); }
            w.Key("campGames"); w.Value(CampGames);
            if (Changed != null) { w.Key("changed"); w.List(Changed, static (w, x) => { x.Write(w); }); }
            if (Ended != null) { w.Key("ended"); Ended.Write(w); }
            w.Key("extra"); w.Value(Extra);
            w.Key("games"); w.List(Games, static (w, x) => { x.Write(w); });
            if (Last != null) { w.Key("last"); w.Value(Last.Value); }
            w.Key("level"); w.Value(Level);
            if (Life != null) { w.Key("life"); Life.Write(w); }
            w.Key("line"); w.Value(Line);
            if (Marks != null) { w.Key("marks"); w.List(Marks, static (w, x) => { x.Write(w); }); }
            if (Mates != null) { w.Key("mates"); w.List(Mates, static (w, x) => { w.Value(x); }); }
            w.Key("met"); w.Map(Met, static (w, x) => { w.Value(x); });
            w.Key("minutes"); w.Value(Minutes);
            w.Key("number"); w.Value(Number);
            if (Offers != null) { w.Key("offers"); w.List(Offers, static (w, x) => { x.Write(w); }); }
            w.Key("opening"); w.Value(Opening);
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("rested"); w.Value(Rested);
            if (Resting != null) { w.Key("resting"); w.Value(Resting.Value); }
            w.Key("same"); w.Value(Same);
            w.Key("sat"); w.Value(Sat);
            if (Shadow != null) { w.Key("shadow"); w.Value(Shadow); }
            if (Spells != null) { w.Key("spells"); w.List(Spells, static (w, x) => { x.Write(w); }); }
            if (Spot != null) { w.Key("spot"); w.Value(Spot.Value); }
            w.Key("stage"); w.Value(Stage);
            w.Key("story"); w.List(Story, static (w, x) => { x.Write(w); });
            w.Key("taken"); w.List(Taken, static (w, x) => { w.Value(x); });
            w.Key("teamId"); w.Value(TeamId);
            w.Key("trust"); w.Value(Trust);
            if (Ward != null) { w.Key("ward"); w.Value(Ward); }
            if (Watched != null) { w.Key("watched"); w.Value(Watched); }
            if (Way != null) { w.Key("way"); w.Value(Way); }
            w.Key("wear"); w.Value(Wear);
            w.Key("xp"); w.Value(Xp);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerAbroad : JsObject
    {
        public string Team = "";
        public double Salary;

        public static CareerAbroad Read(JsReader r)
        {
            var o = new CareerAbroad();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "team": o.Team = r.String(); seen |= 1UL << 0; break;
                    case "salary": o.Salary = r.Number(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "team", "salary");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("salary"); w.Value(Salary);
            w.Key("team"); w.Value(Team);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A league he plays in that isn't the big one. Its teams are made when they're needed; this is what has to be remembered.</summary>
    public sealed partial class CareerAway : JsObject
    {
        /// <summary>'farm', 'junior', 'europe', or two weeks with his country: 'juniors' (under twenty) and 'country'.</summary>
        public string Kind = "";
        public double Season;
        /// <summary>His team there, by the team it belongs to.</summary>
        public string Team = "";
        /// <summary>What the coach upstairs thought of him when he left.</summary>
        public double Trust;
        /// <summary>The first day of the season that hasn't been played there yet, and the games since he came.</summary>
        public double Next;
        public double Games;
        public JsMap<CareerAwayRow> Table = new();
        public SkaterSeasonStats Stats = null!;
        /// <summary>Their play-offs, while they last.</summary>
        public CareerAwayRun? Run;
        /// <summary>With his country: the day he left, where he'll go back to if it isn't the big team, and what was on his mind there.</summary>
        public double? Since;
        public CareerAway? Back;
        /// <summary>Whose player he was, or had been.</summary>
        public string? From;
        public List<CareerPromise>? Promises;
        public List<CareerClock>? Clocks;
        public List<CareerEffect>? Effects;

        public static CareerAway Read(JsReader r)
        {
            var o = new CareerAway();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "kind": o.Kind = r.String(); seen |= 1UL << 0; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 1; break;
                    case "team": o.Team = r.String(); seen |= 1UL << 2; break;
                    case "trust": o.Trust = r.Number(); seen |= 1UL << 3; break;
                    case "next": o.Next = r.Number(); seen |= 1UL << 4; break;
                    case "games": o.Games = r.Number(); seen |= 1UL << 5; break;
                    case "table": o.Table = r.Map(static r => CareerAwayRow.Read(r)); seen |= 1UL << 6; break;
                    case "stats": o.Stats = SkaterSeasonStats.Read(r); seen |= 1UL << 7; break;
                    case "run": if (r.Null()) r.Note("null"); else o.Run = CareerAwayRun.Read(r); break;
                    case "since": if (r.Null()) r.Note("null"); else o.Since = r.Number(); break;
                    case "back": if (r.Null()) r.Note("null"); else o.Back = CareerAway.Read(r); break;
                    case "from": if (r.Null()) r.Note("null"); else o.From = r.String(); break;
                    case "promises": if (r.Null()) r.Note("null"); else o.Promises = r.List(static r => CareerPromise.Read(r)); break;
                    case "clocks": if (r.Null()) r.Note("null"); else o.Clocks = r.List(static r => CareerClock.Read(r)); break;
                    case "effects": if (r.Null()) r.Note("null"); else o.Effects = r.List(static r => CareerEffect.Read(r)); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 8) - 1) r.Missing(seen, "kind", "season", "team", "trust", "next", "games", "table", "stats");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Back != null) { w.Key("back"); Back.Write(w); }
            if (Clocks != null) { w.Key("clocks"); w.List(Clocks, static (w, x) => { x.Write(w); }); }
            if (Effects != null) { w.Key("effects"); w.List(Effects, static (w, x) => { x.Write(w); }); }
            if (From != null) { w.Key("from"); w.Value(From); }
            w.Key("games"); w.Value(Games);
            w.Key("kind"); w.Value(Kind);
            w.Key("next"); w.Value(Next);
            if (Promises != null) { w.Key("promises"); w.List(Promises, static (w, x) => { x.Write(w); }); }
            if (Run != null) { w.Key("run"); Run.Write(w); }
            w.Key("season"); w.Value(Season);
            if (Since != null) { w.Key("since"); w.Value(Since.Value); }
            w.Key("stats"); Stats.Write(w);
            w.Key("table"); w.Map(Table, static (w, x) => { x.Write(w); });
            w.Key("team"); w.Value(Team);
            w.Key("trust"); w.Value(Trust);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerAwayRow : JsObject
    {
        public double W;
        public double L;
        public double Otl;
        public double Gf;
        public double Ga;

        public static CareerAwayRow Read(JsReader r)
        {
            var o = new CareerAwayRow();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "w": o.W = r.Number(); seen |= 1UL << 0; break;
                    case "l": o.L = r.Number(); seen |= 1UL << 1; break;
                    case "otl": o.Otl = r.Number(); seen |= 1UL << 2; break;
                    case "gf": o.Gf = r.Number(); seen |= 1UL << 3; break;
                    case "ga": o.Ga = r.Number(); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "w", "l", "otl", "gf", "ga");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("ga"); w.Value(Ga);
            w.Key("gf"); w.Value(Gf);
            w.Key("l"); w.Value(L);
            w.Key("otl"); w.Value(Otl);
            w.Key("w"); w.Value(W);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Four rounds, best of five.</summary>
    public sealed partial class CareerAwayRun : JsObject
    {
        public double Round;
        public string Against = "";
        public double Wins;
        public double Losses;
        /// <summary>Everybody they've met in it.</summary>
        public List<string> Met = new();

        public static CareerAwayRun Read(JsReader r)
        {
            var o = new CareerAwayRun();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "round": o.Round = r.Number(); seen |= 1UL << 0; break;
                    case "against": o.Against = r.String(); seen |= 1UL << 1; break;
                    case "wins": o.Wins = r.Number(); seen |= 1UL << 2; break;
                    case "losses": o.Losses = r.Number(); seen |= 1UL << 3; break;
                    case "met": o.Met = r.List(static r => r.String()); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "round", "against", "wins", "losses", "met");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("against"); w.Value(Against);
            w.Key("losses"); w.Value(Losses);
            w.Key("met"); w.List(Met, static (w, x) => { w.Value(x); });
            w.Key("round"); w.Value(Round);
            w.Key("wins"); w.Value(Wins);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerBonus : JsObject
    {
        /// <summary>'goals' or 'points'.</summary>
        public string Of = "";
        public double Need;
        public double Pays;
        /// <summary>The season he last got there in.</summary>
        public double? Got;

        public static CareerBonus Read(JsReader r)
        {
            var o = new CareerBonus();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "of": o.Of = r.String(); seen |= 1UL << 0; break;
                    case "need": o.Need = r.Number(); seen |= 1UL << 1; break;
                    case "pays": o.Pays = r.Number(); seen |= 1UL << 2; break;
                    case "got": if (r.Null()) r.Note("null"); else o.Got = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "of", "need", "pays");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Got != null) { w.Key("got"); w.Value(Got.Value); }
            w.Key("need"); w.Value(Need);
            w.Key("of"); w.Value(Of);
            w.Key("pays"); w.Value(Pays);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>What he earns, who speaks for him, and what his body has been through.</summary>
    public sealed partial class CareerBusiness : JsObject
    {
        /// <summary>'friend', 'firm' or 'self'.</summary>
        public string Agent = "";
        /// <summary>What he has put away, and what he has been paid in all.</summary>
        public double Saved;
        public double Earned;
        /// <summary>The season he was last paid for, and the one whose summer he has given to something.</summary>
        public double? Paid;
        public double? Summer;
        /// <summary>In his contract: nobody trades him without asking; so many goals or points in a season pay him more.</summary>
        public bool? NoTrade;
        public CareerBonus? Bonus;
        /// <summary>What each part of him has been through, for life, 0 to 100: 'legs', 'hands', 'frame', 'head'.</summary>
        public JsMap<double> Wear = new();
        /// <summary>A year in Europe that he has signed for: with whom, and what it pays.</summary>
        public CareerAbroad? Abroad;
        /// <summary>Talks about his next contract, while they last: the deals are in Career.offers.</summary>
        public CareerTalks? Talks;

        public static CareerBusiness Read(JsReader r)
        {
            var o = new CareerBusiness();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "agent": o.Agent = r.String(); seen |= 1UL << 0; break;
                    case "saved": o.Saved = r.Number(); seen |= 1UL << 1; break;
                    case "earned": o.Earned = r.Number(); seen |= 1UL << 2; break;
                    case "paid": if (r.Null()) r.Note("null"); else o.Paid = r.Number(); break;
                    case "summer": if (r.Null()) r.Note("null"); else o.Summer = r.Number(); break;
                    case "noTrade": if (r.Null()) r.Note("null"); else o.NoTrade = r.Bool(); break;
                    case "bonus": if (r.Null()) r.Note("null"); else o.Bonus = CareerBonus.Read(r); break;
                    case "wear": o.Wear = r.Map(static r => r.Number()); seen |= 1UL << 3; break;
                    case "abroad": if (r.Null()) r.Note("null"); else o.Abroad = CareerAbroad.Read(r); break;
                    case "talks": if (r.Null()) r.Note("null"); else o.Talks = CareerTalks.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "agent", "saved", "earned", "wear");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Abroad != null) { w.Key("abroad"); Abroad.Write(w); }
            w.Key("agent"); w.Value(Agent);
            if (Bonus != null) { w.Key("bonus"); Bonus.Write(w); }
            w.Key("earned"); w.Value(Earned);
            if (NoTrade != null) { w.Key("noTrade"); w.Value(NoTrade.Value); }
            if (Paid != null) { w.Key("paid"); w.Value(Paid.Value); }
            w.Key("saved"); w.Value(Saved);
            if (Summer != null) { w.Key("summer"); w.Value(Summer.Value); }
            if (Talks != null) { w.Key("talks"); Talks.Write(w); }
            w.Key("wear"); w.Map(Wear, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>What his career has made of him (docs/pro-career-plan.md, "Callings"): one, for good.</summary>
    public sealed partial class CareerCalling : JsObject
    {
        /// <summary>'captain', 'villain', 'showman', 'ghost', 'professor', 'iron'.</summary>
        public string Id = "";
        public double Season;
        /// <summary>The ones of its three skills he has, by name.</summary>
        public List<string> Skills = new();
        /// <summary>Signature: the two moves it's made of, counted from 1, and what he calls it.</summary>
        public double? First;
        public double? Second;
        public string? Name;
        /// <summary>Teach It: whom, and what (a node of the skill web).</summary>
        public string? Who;
        public string? Lesson;

        public static CareerCalling Read(JsReader r)
        {
            var o = new CareerCalling();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 1; break;
                    case "skills": o.Skills = r.List(static r => r.String()); seen |= 1UL << 2; break;
                    case "first": if (r.Null()) r.Note("null"); else o.First = r.Number(); break;
                    case "second": if (r.Null()) r.Note("null"); else o.Second = r.Number(); break;
                    case "name": if (r.Null()) r.Note("null"); else o.Name = r.String(); break;
                    case "who": if (r.Null()) r.Note("null"); else o.Who = r.String(); break;
                    case "lesson": if (r.Null()) r.Note("null"); else o.Lesson = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "id", "season", "skills");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (First != null) { w.Key("first"); w.Value(First.Value); }
            w.Key("id"); w.Value(Id);
            if (Lesson != null) { w.Key("lesson"); w.Value(Lesson); }
            if (Name != null) { w.Key("name"); w.Value(Name); }
            w.Key("season"); w.Value(Season);
            if (Second != null) { w.Key("second"); w.Value(Second.Value); }
            w.Key("skills"); w.List(Skills, static (w, x) => { w.Value(x); });
            if (Who != null) { w.Key("who"); w.Value(Who); }
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>The summer he became another kind of player, and what he was until then.</summary>
    public sealed partial class CareerChange : JsObject
    {
        public double Season;
        public string Pos = "";
        public string Archetype = "";

        public static CareerChange Read(JsReader r)
        {
            var o = new CareerChange();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "pos": o.Pos = r.String(); seen |= 1UL << 1; break;
                    case "archetype": o.Archetype = r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "season", "pos", "archetype");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("archetype"); w.Value(Archetype);
            w.Key("pos"); w.Value(Pos);
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerChoice : JsObject
    {
        public double Season;
        public double Day;
        public string Scene = "";
        public string Title = "";
        /// <summary>What he said or did, and what came of it there and then.</summary>
        public string Answer = "";
        public string After = "";
        /// <summary>Whom he rang first, and whether he did as they said.</summary>
        public string? Rang;
        public bool? Took;

        public static CareerChoice Read(JsReader r)
        {
            var o = new CareerChoice();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    case "scene": o.Scene = r.String(); seen |= 1UL << 2; break;
                    case "title": o.Title = r.String(); seen |= 1UL << 3; break;
                    case "answer": o.Answer = r.String(); seen |= 1UL << 4; break;
                    case "after": o.After = r.String(); seen |= 1UL << 5; break;
                    case "rang": if (r.Null()) r.Note("null"); else o.Rang = r.String(); break;
                    case "took": if (r.Null()) r.Note("null"); else o.Took = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "season", "day", "scene", "title", "answer", "after");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("after"); w.Value(After);
            w.Key("answer"); w.Value(Answer);
            w.Key("day"); w.Value(Day);
            if (Rang != null) { w.Key("rang"); w.Value(Rang); }
            w.Key("scene"); w.Value(Scene);
            w.Key("season"); w.Value(Season);
            w.Key("title"); w.Value(Title);
            if (Took != null) { w.Key("took"); w.Value(Took.Value); }
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Trouble on its way.</summary>
    public sealed partial class CareerClock : JsObject
    {
        public string Id = "";
        public string Name = "";
        /// <summary>What happens when it's full.</summary>
        public string Text = "";
        public double At;
        public double Of;
        public string? Who;

        public static CareerClock Read(JsReader r)
        {
            var o = new CareerClock();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "text": o.Text = r.String(); seen |= 1UL << 2; break;
                    case "at": o.At = r.Number(); seen |= 1UL << 3; break;
                    case "of": o.Of = r.Number(); seen |= 1UL << 4; break;
                    case "who": if (r.Null()) r.Note("null"); else o.Who = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "id", "name", "text", "at", "of");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("at"); w.Value(At);
            w.Key("id"); w.Value(Id);
            w.Key("name"); w.Value(Name);
            w.Key("of"); w.Value(Of);
            w.Key("text"); w.Value(Text);
            if (Who != null) { w.Key("who"); w.Value(Who); }
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Something that's different for some games.</summary>
    public sealed partial class CareerEffect : JsObject
    {
        /// <summary>'line', 'mate', 'rating', 'job', 'learn'.</summary>
        public string Kind = "";
        public string? Who;
        public string? Key;
        public double By;
        public double Games;
        public string Text = "";

        public static CareerEffect Read(JsReader r)
        {
            var o = new CareerEffect();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "kind": o.Kind = r.String(); seen |= 1UL << 0; break;
                    case "who": if (r.Null()) r.Note("null"); else o.Who = r.String(); break;
                    case "key": if (r.Null()) r.Note("null"); else o.Key = r.String(); break;
                    case "by": o.By = r.Number(); seen |= 1UL << 1; break;
                    case "games": o.Games = r.Number(); seen |= 1UL << 2; break;
                    case "text": o.Text = r.String(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "kind", "by", "games", "text");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("by"); w.Value(By);
            w.Key("games"); w.Value(Games);
            if (Key != null) { w.Key("key"); w.Value(Key); }
            w.Key("kind"); w.Value(Kind);
            w.Key("text"); w.Value(Text);
            if (Who != null) { w.Key("who"); w.Value(Who); }
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>How it ended, and what's left of it.</summary>
    public sealed partial class CareerEnd : JsObject
    {
        public double Season;
        public double Day;
        /// <summary>'chosen', 'head' (the doctor wouldn't sign), or 'cut' (nobody had room for him).</summary>
        public string How = "";
        public double Age;
        /// <summary>Where he played last.</summary>
        public string TeamId = "";
        public double Seasons;
        public double Gp;
        public double G;
        public double A;
        public double Cups;
        /// <summary>The Hall of Fame.</summary>
        public bool? Hall;
        /// <summary>The team that put his number in the rafters.</summary>
        public string? Raised;
        /// <summary>What became of everybody.</summary>
        public List<CareerFate> Fates = new();
        /// <summary>The one he didn't choose, played out.</summary>
        public CareerOther? Other;

        public static CareerEnd Read(JsReader r)
        {
            var o = new CareerEnd();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    case "how": o.How = r.String(); seen |= 1UL << 2; break;
                    case "age": o.Age = r.Number(); seen |= 1UL << 3; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 4; break;
                    case "seasons": o.Seasons = r.Number(); seen |= 1UL << 5; break;
                    case "gp": o.Gp = r.Number(); seen |= 1UL << 6; break;
                    case "g": o.G = r.Number(); seen |= 1UL << 7; break;
                    case "a": o.A = r.Number(); seen |= 1UL << 8; break;
                    case "cups": o.Cups = r.Number(); seen |= 1UL << 9; break;
                    case "hall": if (r.Null()) r.Note("null"); else o.Hall = r.Bool(); break;
                    case "raised": if (r.Null()) r.Note("null"); else o.Raised = r.String(); break;
                    case "fates": o.Fates = r.List(static r => CareerFate.Read(r)); seen |= 1UL << 10; break;
                    case "other": if (r.Null()) r.Note("null"); else o.Other = CareerOther.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 11) - 1) r.Missing(seen, "season", "day", "how", "age", "teamId", "seasons", "gp", "g", "a", "cups", "fates");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("a"); w.Value(A);
            w.Key("age"); w.Value(Age);
            w.Key("cups"); w.Value(Cups);
            w.Key("day"); w.Value(Day);
            w.Key("fates"); w.List(Fates, static (w, x) => { x.Write(w); });
            w.Key("g"); w.Value(G);
            w.Key("gp"); w.Value(Gp);
            if (Hall != null) { w.Key("hall"); w.Value(Hall.Value); }
            w.Key("how"); w.Value(How);
            if (Other != null) { w.Key("other"); Other.Write(w); }
            if (Raised != null) { w.Key("raised"); w.Value(Raised); }
            w.Key("season"); w.Value(Season);
            w.Key("seasons"); w.Value(Seasons);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerEvent : JsObject
    {
        public double Season;
        public double Day;
        public string Text = "";

        public static CareerEvent Read(JsReader r)
        {
            var o = new CareerEvent();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    case "text": o.Text = r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "season", "day", "text");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            w.Key("season"); w.Value(Season);
            w.Key("text"); w.Value(Text);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>What became of somebody he knew.</summary>
    public sealed partial class CareerFate : JsObject
    {
        public string? Id;
        public string Name = "";
        public string Was = "";
        public string Text = "";

        public static CareerFate Read(JsReader r)
        {
            var o = new CareerFate();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": if (r.Null()) r.Note("null"); else o.Id = r.String(); break;
                    case "name": o.Name = r.String(); seen |= 1UL << 0; break;
                    case "was": o.Was = r.String(); seen |= 1UL << 1; break;
                    case "text": o.Text = r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "name", "was", "text");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Id != null) { w.Key("id"); w.Value(Id); }
            w.Key("name"); w.Value(Name);
            w.Key("text"); w.Value(Text);
            w.Key("was"); w.Value(Was);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>One of his people.</summary>
    public sealed partial class CareerFriend : JsObject
    {
        public string Id = "";
        /// <summary>The season it began.</summary>
        public double Since;
        /// <summary>What he wants, how far that has got, and from which day it can go on.</summary>
        public string Want = "";
        public double Step;
        public double Next;
        /// <summary>How it came out.</summary>
        public string? End;

        public static CareerFriend Read(JsReader r)
        {
            var o = new CareerFriend();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "since": o.Since = r.Number(); seen |= 1UL << 1; break;
                    case "want": o.Want = r.String(); seen |= 1UL << 2; break;
                    case "step": o.Step = r.Number(); seen |= 1UL << 3; break;
                    case "next": o.Next = r.Number(); seen |= 1UL << 4; break;
                    case "end": if (r.Null()) r.Note("null"); else o.End = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "id", "since", "want", "step", "next");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (End != null) { w.Key("end"); w.Value(End); }
            w.Key("id"); w.Value(Id);
            w.Key("next"); w.Value(Next);
            w.Key("since"); w.Value(Since);
            w.Key("step"); w.Value(Step);
            w.Key("want"); w.Value(Want);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Something he did that comes back years later.</summary>
    public sealed partial class CareerFuse : JsObject
    {
        public string Id = "";
        /// <summary>When it was lit, and the season it goes off.</summary>
        public double Season;
        public double Day;
        public double Due;
        public string? Who;
        /// <summary>What he did, as it's told when it comes back.</summary>
        public string Text = "";

        public static CareerFuse Read(JsReader r)
        {
            var o = new CareerFuse();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 1; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 2; break;
                    case "due": o.Due = r.Number(); seen |= 1UL << 3; break;
                    case "who": if (r.Null()) r.Note("null"); else o.Who = r.String(); break;
                    case "text": o.Text = r.String(); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "id", "season", "day", "due", "text");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            w.Key("due"); w.Value(Due);
            w.Key("id"); w.Value(Id);
            w.Key("season"); w.Value(Season);
            w.Key("text"); w.Value(Text);
            if (Who != null) { w.Key("who"); w.Value(Who); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerGame : JsObject
    {
        public double Season;
        public double Day;
        /// <summary>The game's id, or none in camp.</summary>
        public double? Id;
        public string Opponent = "";
        public bool Home;
        /// <summary>'W 3-2', 'L 1-4 OT'.</summary>
        public string Score = "";
        /// <summary>'played', 'simmed', 'scratched', 'hurt', 'camp'.</summary>
        public string How = "";
        public string Line = "";
        public double Goals;
        public double Assists;
        public double Toi;
        public double Xp;
        /// <summary>What the coach thought of him before and after.</summary>
        public double Before;
        public double After;
        /// <summary>What he was asked to do, and whether he did.</summary>
        public string? Job;
        public bool? Done;
        /// <summary>Only the last few games keep these: what he learned, and what the coach had to say.</summary>
        public List<CareerLearned>? Learned;
        public List<CareerNote>? Notes;

        public static CareerGame Read(JsReader r)
        {
            var o = new CareerGame();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    case "id": if (r.Null()) r.Note("null"); else o.Id = r.Number(); break;
                    case "opponent": o.Opponent = r.String(); seen |= 1UL << 2; break;
                    case "home": o.Home = r.Bool(); seen |= 1UL << 3; break;
                    case "score": o.Score = r.String(); seen |= 1UL << 4; break;
                    case "how": o.How = r.String(); seen |= 1UL << 5; break;
                    case "line": o.Line = r.String(); seen |= 1UL << 6; break;
                    case "goals": o.Goals = r.Number(); seen |= 1UL << 7; break;
                    case "assists": o.Assists = r.Number(); seen |= 1UL << 8; break;
                    case "toi": o.Toi = r.Number(); seen |= 1UL << 9; break;
                    case "xp": o.Xp = r.Number(); seen |= 1UL << 10; break;
                    case "before": o.Before = r.Number(); seen |= 1UL << 11; break;
                    case "after": o.After = r.Number(); seen |= 1UL << 12; break;
                    case "job": if (r.Null()) r.Note("null"); else o.Job = r.String(); break;
                    case "done": if (r.Null()) r.Note("null"); else o.Done = r.Bool(); break;
                    case "learned": if (r.Null()) r.Note("null"); else o.Learned = r.List(static r => CareerLearned.Read(r)); break;
                    case "notes": if (r.Null()) r.Note("null"); else o.Notes = r.List(static r => CareerNote.Read(r)); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 13) - 1) r.Missing(seen, "season", "day", "opponent", "home", "score", "how", "line", "goals", "assists", "toi", "xp", "before", "after");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("after"); w.Value(After);
            w.Key("assists"); w.Value(Assists);
            w.Key("before"); w.Value(Before);
            w.Key("day"); w.Value(Day);
            if (Done != null) { w.Key("done"); w.Value(Done.Value); }
            w.Key("goals"); w.Value(Goals);
            w.Key("home"); w.Value(Home);
            w.Key("how"); w.Value(How);
            if (Id != null) { w.Key("id"); w.Value(Id.Value); }
            if (Job != null) { w.Key("job"); w.Value(Job); }
            if (Learned != null) { w.Key("learned"); w.List(Learned, static (w, x) => { x.Write(w); }); }
            w.Key("line"); w.Value(Line);
            if (Notes != null) { w.Key("notes"); w.List(Notes, static (w, x) => { x.Write(w); }); }
            w.Key("opponent"); w.Value(Opponent);
            w.Key("score"); w.Value(Score);
            w.Key("season"); w.Value(Season);
            w.Key("toi"); w.Value(Toi);
            w.Key("xp"); w.Value(Xp);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Somebody he'll want to know about when it's over.</summary>
    public sealed partial class CareerKnown : JsObject
    {
        public string Id = "";
        public string Name = "";
        /// <summary>'friend', 'beside', 'kid', 'vet', 'secret' or 'hurt'.</summary>
        public string As = "";
        public double Season;

        public static CareerKnown Read(JsReader r)
        {
            var o = new CareerKnown();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "as": o.As = r.String(); seen |= 1UL << 2; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "id", "name", "as", "season");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("as"); w.Value(As);
            w.Key("id"); w.Value(Id);
            w.Key("name"); w.Value(Name);
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerLearned : JsObject
    {
        public string Text = "";
        public double Xp;

        public static CareerLearned Read(JsReader r)
        {
            var o = new CareerLearned();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "text": o.Text = r.String(); seen |= 1UL << 0; break;
                    case "xp": o.Xp = r.Number(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "text", "xp");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("text"); w.Value(Text);
            w.Key("xp"); w.Value(Xp);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A skill no point could buy.</summary>
    public sealed partial class CareerLesson : JsObject
    {
        public string Skill = "";
        public string Who = "";
        public string Name = "";
        public double Season;
        /// <summary>Games until he has it.</summary>
        public double Left;

        public static CareerLesson Read(JsReader r)
        {
            var o = new CareerLesson();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "skill": o.Skill = r.String(); seen |= 1UL << 0; break;
                    case "who": o.Who = r.String(); seen |= 1UL << 1; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 2; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 3; break;
                    case "left": o.Left = r.Number(); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "skill", "who", "name", "season", "left");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("left"); w.Value(Left);
            w.Key("name"); w.Value(Name);
            w.Key("season"); w.Value(Season);
            w.Key("skill"); w.Value(Skill);
            w.Key("who"); w.Value(Who);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A career off the ice: who's on his side, what he has promised, what's coming, and what he has to meet it with.</summary>
    public sealed partial class CareerLife : JsObject
    {
        /// <summary>Days lived since camp.</summary>
        public double Day;
        /// <summary>0 to 100. Bad nights wear it down, rest and people bring it back, and asking for things spends it.</summary>
        public double Nerve;
        /// <summary>'hot', 'open', 'team' and 'reckless', each -100 to 100: they move with what he does.</summary>
        public JsMap<double> Nature = new();
        /// <summary>What people think of him, -100 to 100: players by id, and 'gm', 'press', 'trainer', 'home'.</summary>
        public JsMap<double> People = new();
        /// <summary>Last names of those who aren't players: 'gm', 'press', 'trainer', 'agent'.</summary>
        public JsMap<string> Names = new();
        /// <summary>The man for his job.</summary>
        public string? Rival;
        public List<CareerPromise> Promises = new();
        /// <summary>Promises kept and broken in all.</summary>
        public double Kept;
        public double Broken;
        public List<CareerClock> Clocks = new();
        public List<CareerEffect> Effects = new();
        /// <summary>What's waiting for an answer.</summary>
        public CareerMoment? Scene;
        /// <summary>The day each scene was last played.</summary>
        public JsMap<double> Seen = new();
        /// <summary>Small things scenes remember.</summary>
        public JsMap<double> Facts = new();
        /// <summary>What he chose, the newest last.</summary>
        public List<CareerChoice> Choices = new();
        /// <summary>What his evenings go to: 'rest', 'extra', 'video', 'mate', 'clock', 'home'; with whom, or on what.</summary>
        public string Plan = "";
        public string? PlanWho;
        /// <summary>His people, five at most, and what each of them wants.</summary>
        public List<CareerFriend>? Friends;
        /// <summary>What was lit years ago and hasn't gone off.</summary>
        public List<CareerFuse>? Fuses;
        /// <summary>What the room is deciding.</summary>
        public CareerVote? Vote;
        /// <summary>What somebody is teaching him, and what he has been taught.</summary>
        public CareerLesson? Lesson;
        public List<CareerLesson>? Taught;
        /// <summary>Who wears the C on his team, and what he wears himself.</summary>
        public string? Captain;
        public string? Letter;
        /// <summary>The player drafted next to him: they're compared all their lives.</summary>
        public string? Beside;
        /// <summary>Everybody who meant something, for good or bad: they're asked after at the end.</summary>
        public List<CareerKnown>? Known;
        /// <summary>What he has written up in his stall that he wants, three at a time, and what came of the others.</summary>
        public List<CareerWant>? Wants;
        /// <summary>What he always does before a game, and what he did before the last good one.</summary>
        public List<string>? Routine;
        public string? NextStep;

        public static CareerLife Read(JsReader r)
        {
            var o = new CareerLife();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "day": o.Day = r.Number(); seen |= 1UL << 0; break;
                    case "nerve": o.Nerve = r.Number(); seen |= 1UL << 1; break;
                    case "nature": o.Nature = r.Map(static r => r.Number()); seen |= 1UL << 2; break;
                    case "people": o.People = r.Map(static r => r.Number()); seen |= 1UL << 3; break;
                    case "names": o.Names = r.Map(static r => r.String()); seen |= 1UL << 4; break;
                    case "rival": if (r.Null()) r.Note("null"); else o.Rival = r.String(); break;
                    case "promises": o.Promises = r.List(static r => CareerPromise.Read(r)); seen |= 1UL << 5; break;
                    case "kept": o.Kept = r.Number(); seen |= 1UL << 6; break;
                    case "broken": o.Broken = r.Number(); seen |= 1UL << 7; break;
                    case "clocks": o.Clocks = r.List(static r => CareerClock.Read(r)); seen |= 1UL << 8; break;
                    case "effects": o.Effects = r.List(static r => CareerEffect.Read(r)); seen |= 1UL << 9; break;
                    case "scene": if (r.Null()) r.Note("null"); else o.Scene = CareerMoment.Read(r); break;
                    case "seen": o.Seen = r.Map(static r => r.Number()); seen |= 1UL << 10; break;
                    case "facts": o.Facts = r.Map(static r => r.Number()); seen |= 1UL << 11; break;
                    case "choices": o.Choices = r.List(static r => CareerChoice.Read(r)); seen |= 1UL << 12; break;
                    case "plan": o.Plan = r.String(); seen |= 1UL << 13; break;
                    case "planWho": if (r.Null()) r.Note("null"); else o.PlanWho = r.String(); break;
                    case "friends": if (r.Null()) r.Note("null"); else o.Friends = r.List(static r => CareerFriend.Read(r)); break;
                    case "fuses": if (r.Null()) r.Note("null"); else o.Fuses = r.List(static r => CareerFuse.Read(r)); break;
                    case "vote": if (r.Null()) r.Note("null"); else o.Vote = CareerVote.Read(r); break;
                    case "lesson": if (r.Null()) r.Note("null"); else o.Lesson = CareerLesson.Read(r); break;
                    case "taught": if (r.Null()) r.Note("null"); else o.Taught = r.List(static r => CareerLesson.Read(r)); break;
                    case "captain": if (r.Null()) r.Note("null"); else o.Captain = r.String(); break;
                    case "letter": if (r.Null()) r.Note("null"); else o.Letter = r.String(); break;
                    case "beside": if (r.Null()) r.Note("null"); else o.Beside = r.String(); break;
                    case "known": if (r.Null()) r.Note("null"); else o.Known = r.List(static r => CareerKnown.Read(r)); break;
                    case "wants": if (r.Null()) r.Note("null"); else o.Wants = r.List(static r => CareerWant.Read(r)); break;
                    case "routine": if (r.Null()) r.Note("null"); else o.Routine = r.List(static r => r.String()); break;
                    case "nextStep": if (r.Null()) r.Note("null"); else o.NextStep = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 14) - 1) r.Missing(seen, "day", "nerve", "nature", "people", "names", "promises", "kept", "broken", "clocks", "effects", "seen", "facts", "choices", "plan");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Beside != null) { w.Key("beside"); w.Value(Beside); }
            w.Key("broken"); w.Value(Broken);
            if (Captain != null) { w.Key("captain"); w.Value(Captain); }
            w.Key("choices"); w.List(Choices, static (w, x) => { x.Write(w); });
            w.Key("clocks"); w.List(Clocks, static (w, x) => { x.Write(w); });
            w.Key("day"); w.Value(Day);
            w.Key("effects"); w.List(Effects, static (w, x) => { x.Write(w); });
            w.Key("facts"); w.Map(Facts, static (w, x) => { w.Value(x); });
            if (Friends != null) { w.Key("friends"); w.List(Friends, static (w, x) => { x.Write(w); }); }
            if (Fuses != null) { w.Key("fuses"); w.List(Fuses, static (w, x) => { x.Write(w); }); }
            w.Key("kept"); w.Value(Kept);
            if (Known != null) { w.Key("known"); w.List(Known, static (w, x) => { x.Write(w); }); }
            if (Lesson != null) { w.Key("lesson"); Lesson.Write(w); }
            if (Letter != null) { w.Key("letter"); w.Value(Letter); }
            w.Key("names"); w.Map(Names, static (w, x) => { w.Value(x); });
            w.Key("nature"); w.Map(Nature, static (w, x) => { w.Value(x); });
            w.Key("nerve"); w.Value(Nerve);
            if (NextStep != null) { w.Key("nextStep"); w.Value(NextStep); }
            w.Key("people"); w.Map(People, static (w, x) => { w.Value(x); });
            w.Key("plan"); w.Value(Plan);
            if (PlanWho != null) { w.Key("planWho"); w.Value(PlanWho); }
            w.Key("promises"); w.List(Promises, static (w, x) => { x.Write(w); });
            if (Rival != null) { w.Key("rival"); w.Value(Rival); }
            if (Routine != null) { w.Key("routine"); w.List(Routine, static (w, x) => { w.Value(x); }); }
            if (Scene != null) { w.Key("scene"); Scene.Write(w); }
            w.Key("seen"); w.Map(Seen, static (w, x) => { w.Value(x); });
            if (Taught != null) { w.Key("taught"); w.List(Taught, static (w, x) => { x.Write(w); }); }
            if (Vote != null) { w.Key("vote"); Vote.Write(w); }
            if (Wants != null) { w.Key("wants"); w.List(Wants, static (w, x) => { x.Write(w); }); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerLine : JsObject
    {
        public double Season;
        public string? TeamId;
        public double Age;
        public double Overall;
        public SkaterSeasonStats? Skater;
        public GoalieSeasonStats? Goalie;
        public SkaterSeasonStats? PlayoffSkater;
        public GoalieSeasonStats? PlayoffGoalie;
        /// <summary>A season in junior or the AHL (prospects).</summary>
        public MinorLine? Minor { get => _minor; set { _minor = value; HasMinor = true; } }
        private MinorLine? _minor;
        /// <summary>It's there, even if it's null. Setting it makes it so.</summary>
        public bool HasMinor;
        /// <summary>Organization holding his rights that season, for minor-league seasons.</summary>
        public string? OrgId { get => _orgId; set { _orgId = value; HasOrgId = true; } }
        private string? _orgId;
        /// <summary>It's there, even if it's null. Setting it makes it so.</summary>
        public bool HasOrgId;

        public static CareerLine Read(JsReader r)
        {
            var o = new CareerLine();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "teamId": o.TeamId = r.Null() ? null : r.String(); seen |= 1UL << 1; break;
                    case "age": o.Age = r.Number(); seen |= 1UL << 2; break;
                    case "overall": o.Overall = r.Number(); seen |= 1UL << 3; break;
                    case "skater": o.Skater = r.Null() ? null : SkaterSeasonStats.Read(r); seen |= 1UL << 4; break;
                    case "goalie": o.Goalie = r.Null() ? null : GoalieSeasonStats.Read(r); seen |= 1UL << 5; break;
                    case "playoffSkater": o.PlayoffSkater = r.Null() ? null : SkaterSeasonStats.Read(r); seen |= 1UL << 6; break;
                    case "playoffGoalie": o.PlayoffGoalie = r.Null() ? null : GoalieSeasonStats.Read(r); seen |= 1UL << 7; break;
                    case "minor": o.Minor = r.Null() ? null : MinorLine.Read(r); break;
                    case "orgId": o.OrgId = r.Null() ? null : r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 8) - 1) r.Missing(seen, "season", "teamId", "age", "overall", "skater", "goalie", "playoffSkater", "playoffGoalie");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("age"); w.Value(Age);
            w.Key("goalie"); if (Goalie == null) w.Null(); else Goalie.Write(w);
            if (HasMinor) { w.Key("minor"); if (Minor == null) w.Null(); else Minor.Write(w); }
            if (HasOrgId) { w.Key("orgId"); if (OrgId == null) w.Null(); else w.Value(OrgId); }
            w.Key("overall"); w.Value(Overall);
            w.Key("playoffGoalie"); if (PlayoffGoalie == null) w.Null(); else PlayoffGoalie.Write(w);
            w.Key("playoffSkater"); if (PlayoffSkater == null) w.Null(); else PlayoffSkater.Write(w);
            w.Key("season"); w.Value(Season);
            w.Key("skater"); if (Skater == null) w.Null(); else Skater.Write(w);
            w.Key("teamId"); if (TeamId == null) w.Null(); else w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Something that happened to him, and where on the skill web he has put it.</summary>
    public sealed partial class CareerMark : JsObject
    {
        /// <summary>'been-there', 'overtime', 'bad-wrist', 'press-box', 'song', 'stick', 'grudge', 'kid', 'knew'.</summary>
        public string Id = "";
        public double Season;
        /// <summary>The player or the team it's about.</summary>
        public string? Who;
        public string? Team;
        /// <summary>The socket it's in, and the named skill it's for.</summary>
        public string? At;
        public string? Skill;
        /// <summary>He has made up for it.</summary>
        public bool? Done;

        public static CareerMark Read(JsReader r)
        {
            var o = new CareerMark();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 1; break;
                    case "who": if (r.Null()) r.Note("null"); else o.Who = r.String(); break;
                    case "team": if (r.Null()) r.Note("null"); else o.Team = r.String(); break;
                    case "at": if (r.Null()) r.Note("null"); else o.At = r.String(); break;
                    case "skill": if (r.Null()) r.Note("null"); else o.Skill = r.String(); break;
                    case "done": if (r.Null()) r.Note("null"); else o.Done = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "id", "season");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (At != null) { w.Key("at"); w.Value(At); }
            if (Done != null) { w.Key("done"); w.Value(Done.Value); }
            w.Key("id"); w.Value(Id);
            w.Key("season"); w.Value(Season);
            if (Skill != null) { w.Key("skill"); w.Value(Skill); }
            if (Team != null) { w.Key("team"); w.Value(Team); }
            if (Who != null) { w.Key("who"); w.Value(Who); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerMoment : JsObject
    {
        public string Id = "";
        public JsMap<string> Who = new();
        /// <summary>The one he rang about it, what was said, and the answer that was meant.</summary>
        public string? Rang;
        public string? Said;
        public double? Advice;
        /// <summary>What it comes from, years ago.</summary>
        public string? From;

        public static CareerMoment Read(JsReader r)
        {
            var o = new CareerMoment();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "who": o.Who = r.Map(static r => r.String()); seen |= 1UL << 1; break;
                    case "rang": if (r.Null()) r.Note("null"); else o.Rang = r.String(); break;
                    case "said": if (r.Null()) r.Note("null"); else o.Said = r.String(); break;
                    case "advice": if (r.Null()) r.Note("null"); else o.Advice = r.Number(); break;
                    case "from": if (r.Null()) r.Note("null"); else o.From = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "id", "who");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Advice != null) { w.Key("advice"); w.Value(Advice.Value); }
            if (From != null) { w.Key("from"); w.Value(From); }
            w.Key("id"); w.Value(Id);
            if (Rang != null) { w.Key("rang"); w.Value(Rang); }
            if (Said != null) { w.Key("said"); w.Value(Said); }
            w.Key("who"); w.Map(Who, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerNote : JsObject
    {
        public string Text = "";
        public bool Good;

        public static CareerNote Read(JsReader r)
        {
            var o = new CareerNote();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "text": o.Text = r.String(); seen |= 1UL << 0; break;
                    case "good": o.Good = r.Bool(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "text", "good");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("good"); w.Value(Good);
            w.Key("text"); w.Value(Text);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerOffer : JsObject
    {
        public string TeamId = "";
        public double Salary;
        public double Years;
        /// <summary>Where they see him: 'L3'.</summary>
        public string Line = "";
        /// <summary>What they say.</summary>
        public string Pitch = "";
        /// <summary>'deal', 'qualifying' (one year, take it or leave it), 'sheet' (his own team may match it) or 'abroad' (a year in Europe).</summary>
        public string? Kind;
        /// <summary>A year's pay before clauses and years, what it could come to, and how often he may still ask. (Not for him to see.)</summary>
        public double? Base;
        public double? Most;
        public double? Patience;
        public double? Longest;
        /// <summary>Clauses asked for.</summary>
        public bool? NoTrade;
        public CareerBonus? Bonus;
        /// <summary>Whose contract is up too, what he'd have to leave on the table to keep him, and whether he does.</summary>
        public string? Friend;
        public double? Cut;
        public bool? Keeps;

        public static CareerOffer Read(JsReader r)
        {
            var o = new CareerOffer();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 0; break;
                    case "salary": o.Salary = r.Number(); seen |= 1UL << 1; break;
                    case "years": o.Years = r.Number(); seen |= 1UL << 2; break;
                    case "line": o.Line = r.String(); seen |= 1UL << 3; break;
                    case "pitch": o.Pitch = r.String(); seen |= 1UL << 4; break;
                    case "kind": if (r.Null()) r.Note("null"); else o.Kind = r.String(); break;
                    case "base": if (r.Null()) r.Note("null"); else o.Base = r.Number(); break;
                    case "most": if (r.Null()) r.Note("null"); else o.Most = r.Number(); break;
                    case "patience": if (r.Null()) r.Note("null"); else o.Patience = r.Number(); break;
                    case "longest": if (r.Null()) r.Note("null"); else o.Longest = r.Number(); break;
                    case "noTrade": if (r.Null()) r.Note("null"); else o.NoTrade = r.Bool(); break;
                    case "bonus": if (r.Null()) r.Note("null"); else o.Bonus = CareerBonus.Read(r); break;
                    case "friend": if (r.Null()) r.Note("null"); else o.Friend = r.String(); break;
                    case "cut": if (r.Null()) r.Note("null"); else o.Cut = r.Number(); break;
                    case "keeps": if (r.Null()) r.Note("null"); else o.Keeps = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "teamId", "salary", "years", "line", "pitch");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Base != null) { w.Key("base"); w.Value(Base.Value); }
            if (Bonus != null) { w.Key("bonus"); Bonus.Write(w); }
            if (Cut != null) { w.Key("cut"); w.Value(Cut.Value); }
            if (Friend != null) { w.Key("friend"); w.Value(Friend); }
            if (Keeps != null) { w.Key("keeps"); w.Value(Keeps.Value); }
            if (Kind != null) { w.Key("kind"); w.Value(Kind); }
            w.Key("line"); w.Value(Line);
            if (Longest != null) { w.Key("longest"); w.Value(Longest.Value); }
            if (Most != null) { w.Key("most"); w.Value(Most.Value); }
            if (NoTrade != null) { w.Key("noTrade"); w.Value(NoTrade.Value); }
            if (Patience != null) { w.Key("patience"); w.Value(Patience.Value); }
            w.Key("pitch"); w.Value(Pitch);
            w.Key("salary"); w.Value(Salary);
            w.Key("teamId"); w.Value(TeamId);
            w.Key("years"); w.Value(Years);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>What the league would have done if he'd signed the other thing.</summary>
    public sealed partial class CareerOther : JsObject
    {
        /// <summary>The summer it was, and who wanted him.</summary>
        public double Season;
        public string TeamId = "";
        public List<string> Lines = new();

        public static CareerOther Read(JsReader r)
        {
            var o = new CareerOther();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 1; break;
                    case "lines": o.Lines = r.List(static r => r.String()); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "season", "teamId", "lines");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("lines"); w.List(Lines, static (w, x) => { w.Value(x); });
            w.Key("season"); w.Value(Season);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A career that's over, in a league that went on.</summary>
    public sealed partial class CareerPast : JsObject
    {
        public string PlayerId = "";
        public string Name = "";
        public double Number;
        public string Pos = "";
        public CareerEnd End = null!;
        /// <summary>What people think of him still.</summary>
        public JsMap<double> People = new();
        /// <summary>The team he manages now.</summary>
        public string? Chair;

        public static CareerPast Read(JsReader r)
        {
            var o = new CareerPast();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "number": o.Number = r.Number(); seen |= 1UL << 2; break;
                    case "pos": o.Pos = r.String(); seen |= 1UL << 3; break;
                    case "end": o.End = CareerEnd.Read(r); seen |= 1UL << 4; break;
                    case "people": o.People = r.Map(static r => r.Number()); seen |= 1UL << 5; break;
                    case "chair": if (r.Null()) r.Note("null"); else o.Chair = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "playerId", "name", "number", "pos", "end", "people");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Chair != null) { w.Key("chair"); w.Value(Chair); }
            w.Key("end"); End.Write(w);
            w.Key("name"); w.Value(Name);
            w.Key("number"); w.Value(Number);
            w.Key("people"); w.Map(People, static (w, x) => { w.Value(x); });
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("pos"); w.Value(Pos);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Something he said he'd do, counted game by game.</summary>
    public sealed partial class CareerPromise : JsObject
    {
        /// <summary>The scene and the answer it was made in: what follows from it is written there.</summary>
        public string Scene = "";
        public double Answer;
        public JsMap<string> Who = new();
        /// <summary>'coach', or a player's id.</summary>
        public string To = "";
        public string Text = "";
        public string Kind = "";
        public double Games;
        public double Need;
        public double Played;
        public double Done;

        public static CareerPromise Read(JsReader r)
        {
            var o = new CareerPromise();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "scene": o.Scene = r.String(); seen |= 1UL << 0; break;
                    case "answer": o.Answer = r.Number(); seen |= 1UL << 1; break;
                    case "who": o.Who = r.Map(static r => r.String()); seen |= 1UL << 2; break;
                    case "to": o.To = r.String(); seen |= 1UL << 3; break;
                    case "text": o.Text = r.String(); seen |= 1UL << 4; break;
                    case "kind": o.Kind = r.String(); seen |= 1UL << 5; break;
                    case "games": o.Games = r.Number(); seen |= 1UL << 6; break;
                    case "need": o.Need = r.Number(); seen |= 1UL << 7; break;
                    case "played": o.Played = r.Number(); seen |= 1UL << 8; break;
                    case "done": o.Done = r.Number(); seen |= 1UL << 9; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 10) - 1) r.Missing(seen, "scene", "answer", "who", "to", "text", "kind", "games", "need", "played", "done");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("answer"); w.Value(Answer);
            w.Key("done"); w.Value(Done);
            w.Key("games"); w.Value(Games);
            w.Key("kind"); w.Value(Kind);
            w.Key("need"); w.Value(Need);
            w.Key("played"); w.Value(Played);
            w.Key("scene"); w.Value(Scene);
            w.Key("text"); w.Value(Text);
            w.Key("to"); w.Value(To);
            w.Key("who"); w.Map(Who, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Time spent in another league: one line of his record.</summary>
    public sealed partial class CareerSpell : JsObject
    {
        public double Season;
        public string Kind = "";
        /// <summary>What the team was called.</summary>
        public string Team = "";
        public double Gp;
        public double G;
        public double A;
        public double Pm;
        public double Pim;
        /// <summary>They won it, with him.</summary>
        public bool? Won;

        public static CareerSpell Read(JsReader r)
        {
            var o = new CareerSpell();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "kind": o.Kind = r.String(); seen |= 1UL << 1; break;
                    case "team": o.Team = r.String(); seen |= 1UL << 2; break;
                    case "gp": o.Gp = r.Number(); seen |= 1UL << 3; break;
                    case "g": o.G = r.Number(); seen |= 1UL << 4; break;
                    case "a": o.A = r.Number(); seen |= 1UL << 5; break;
                    case "pm": o.Pm = r.Number(); seen |= 1UL << 6; break;
                    case "pim": o.Pim = r.Number(); seen |= 1UL << 7; break;
                    case "won": if (r.Null()) r.Note("null"); else o.Won = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 8) - 1) r.Missing(seen, "season", "kind", "team", "gp", "g", "a", "pm", "pim");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("a"); w.Value(A);
            w.Key("g"); w.Value(G);
            w.Key("gp"); w.Value(Gp);
            w.Key("kind"); w.Value(Kind);
            w.Key("pim"); w.Value(Pim);
            w.Key("pm"); w.Value(Pm);
            w.Key("season"); w.Value(Season);
            w.Key("team"); w.Value(Team);
            if (Won != null) { w.Key("won"); w.Value(Won.Value); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CareerTalks : JsObject
    {
        /// <summary>'week' with his own team only, 'open' to anybody, or 'restricted': they have the last word on him.</summary>
        public string Stage = "";
        public double Day;
        public double Days;
        /// <summary>What came of what he did last.</summary>
        public string Said = "";
        /// <summary>He has asked for somebody outside to decide.</summary>
        public bool? Filed;
        /// <summary>A rival's sheet has been on the table.</summary>
        public bool? Sheet;

        public static CareerTalks Read(JsReader r)
        {
            var o = new CareerTalks();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "stage": o.Stage = r.String(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    case "days": o.Days = r.Number(); seen |= 1UL << 2; break;
                    case "said": o.Said = r.String(); seen |= 1UL << 3; break;
                    case "filed": if (r.Null()) r.Note("null"); else o.Filed = r.Bool(); break;
                    case "sheet": if (r.Null()) r.Note("null"); else o.Sheet = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "stage", "day", "days", "said");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            w.Key("days"); w.Value(Days);
            if (Filed != null) { w.Key("filed"); w.Value(Filed.Value); }
            w.Key("said"); w.Value(Said);
            if (Sheet != null) { w.Key("sheet"); w.Value(Sheet.Value); }
            w.Key("stage"); w.Value(Stage);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A thing the room votes on.</summary>
    public sealed partial class CareerVote : JsObject
    {
        /// <summary>'coach' or 'letter', and whom it's about.</summary>
        public string About = "";
        public string? Who;
        /// <summary>1 if he's for it, -1 if he's against.</summary>
        public double Side;
        /// <summary>Days until it's counted.</summary>
        public double Days;
        /// <summary>Which way each man leans, -100 to 100, and how he has been spoken to.</summary>
        public JsMap<double> Lean = new();
        public JsMap<string> Talked = new();

        public static CareerVote Read(JsReader r)
        {
            var o = new CareerVote();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "about": o.About = r.String(); seen |= 1UL << 0; break;
                    case "who": if (r.Null()) r.Note("null"); else o.Who = r.String(); break;
                    case "side": o.Side = r.Number(); seen |= 1UL << 1; break;
                    case "days": o.Days = r.Number(); seen |= 1UL << 2; break;
                    case "lean": o.Lean = r.Map(static r => r.Number()); seen |= 1UL << 3; break;
                    case "talked": o.Talked = r.Map(static r => r.String()); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "about", "side", "days", "lean", "talked");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("about"); w.Value(About);
            w.Key("days"); w.Value(Days);
            w.Key("lean"); w.Map(Lean, static (w, x) => { w.Value(x); });
            w.Key("side"); w.Value(Side);
            w.Key("talked"); w.Map(Talked, static (w, x) => { w.Value(x); });
            if (Who != null) { w.Key("who"); w.Value(Who); }
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Something he wants.</summary>
    public sealed partial class CareerWant : JsObject
    {
        /// <summary>What it is and whom it's about: 'win:HAL', 'never:QUE', 'terms'.</summary>
        public string Id = "";
        public string Text = "";
        public double Season;
        public string State = "";
        /// <summary>The season it was settled in.</summary>
        public double? Ended;

        public static CareerWant Read(JsReader r)
        {
            var o = new CareerWant();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "text": o.Text = r.String(); seen |= 1UL << 1; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 2; break;
                    case "state": o.State = r.String(); seen |= 1UL << 3; break;
                    case "ended": if (r.Null()) r.Note("null"); else o.Ended = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "id", "text", "season", "state");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Ended != null) { w.Key("ended"); w.Value(Ended.Value); }
            w.Key("id"); w.Value(Id);
            w.Key("season"); w.Value(Season);
            w.Key("state"); w.Value(State);
            w.Key("text"); w.Value(Text);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CentralScouting : JsObject
    {
        public double Season;
        public double Index;
        public JsMap<double> Ranks = new();
        public JsMap<double>? Prev;

        public static CentralScouting Read(JsReader r)
        {
            var o = new CentralScouting();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "index": o.Index = r.Number(); seen |= 1UL << 1; break;
                    case "ranks": o.Ranks = r.Map(static r => r.Number()); seen |= 1UL << 2; break;
                    case "prev": if (r.Null()) r.Note("null"); else o.Prev = r.Map(static r => r.Number()); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "season", "index", "ranks");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("index"); w.Value(Index);
            if (Prev != null) { w.Key("prev"); w.Map(Prev, static (w, x) => { w.Value(x); }); }
            w.Key("ranks"); w.Map(Ranks, static (w, x) => { w.Value(x); });
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class CoachAssignment : JsObject
    {
        public string PlayerId = "";
        public string Skill = "";

        public static CoachAssignment Read(JsReader r)
        {
            var o = new CoachAssignment();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 0; break;
                    case "skill": o.Skill = r.String(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "playerId", "skill");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("skill"); w.Value(Skill);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Contract : JsObject
    {
        /// <summary>Annual cap hit in dollars.</summary>
        public double Salary;
        /// <summary>Seasons remaining including the current one.</summary>
        public double YearsLeft;
        public string Kind = "";
        /// <summary>Status when this deal expires.</summary>
        public string ExpiresAs = "";
        /// <summary>Two-way deal: he earns `minorSalary` while in the AHL (one-way deals pay the NHL salary wherever he plays). Missing on older saves: see isTwoWay().</summary>
        public bool? TwoWay;
        public double? MinorSalary;

        public static Contract Read(JsReader r)
        {
            var o = new Contract();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "salary": o.Salary = r.Number(); seen |= 1UL << 0; break;
                    case "yearsLeft": o.YearsLeft = r.Number(); seen |= 1UL << 1; break;
                    case "kind": o.Kind = r.String(); seen |= 1UL << 2; break;
                    case "expiresAs": o.ExpiresAs = r.String(); seen |= 1UL << 3; break;
                    case "twoWay": if (r.Null()) r.Note("null"); else o.TwoWay = r.Bool(); break;
                    case "minorSalary": if (r.Null()) r.Note("null"); else o.MinorSalary = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "salary", "yearsLeft", "kind", "expiresAs");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("expiresAs"); w.Value(ExpiresAs);
            w.Key("kind"); w.Value(Kind);
            if (MinorSalary != null) { w.Key("minorSalary"); w.Value(MinorSalary.Value); }
            w.Key("salary"); w.Value(Salary);
            if (TwoWay != null) { w.Key("twoWay"); w.Value(TwoWay.Value); }
            w.Key("yearsLeft"); w.Value(YearsLeft);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class ContractOffer : JsObject
    {
        public double Salary;
        public double Years;
        /// <summary>Two-way (a lower AHL salary while in the minors). Left out, the usual default applies (see defaultTwoWay).</summary>
        public bool? TwoWay;

        public static ContractOffer Read(JsReader r)
        {
            var o = new ContractOffer();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "salary": o.Salary = r.Number(); seen |= 1UL << 0; break;
                    case "years": o.Years = r.Number(); seen |= 1UL << 1; break;
                    case "twoWay": if (r.Null()) r.Note("null"); else o.TwoWay = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "salary", "years");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("salary"); w.Value(Salary);
            if (TwoWay != null) { w.Key("twoWay"); w.Value(TwoWay.Value); }
            w.Key("years"); w.Value(Years);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class DeadCapHit : JsObject
    {
        public string PlayerName = "";
        public double Amount;
        public double FromSeason;
        public double UntilSeason;
        public bool? Retained;

        public static DeadCapHit Read(JsReader r)
        {
            var o = new DeadCapHit();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "playerName": o.PlayerName = r.String(); seen |= 1UL << 0; break;
                    case "amount": o.Amount = r.Number(); seen |= 1UL << 1; break;
                    case "fromSeason": o.FromSeason = r.Number(); seen |= 1UL << 2; break;
                    case "untilSeason": o.UntilSeason = r.Number(); seen |= 1UL << 3; break;
                    case "retained": if (r.Null()) r.Note("null"); else o.Retained = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "playerName", "amount", "fromSeason", "untilSeason");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("amount"); w.Value(Amount);
            w.Key("fromSeason"); w.Value(FromSeason);
            w.Key("playerName"); w.Value(PlayerName);
            if (Retained != null) { w.Key("retained"); w.Value(Retained.Value); }
            w.Key("untilSeason"); w.Value(UntilSeason);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A colour or a gradient of two.</summary>
    public sealed partial class DesignFill : JsObject
    {
        public string Kind = "";
        public string A = "";
        public string? B;
        /// <summary>Linear: which way it runs, degrees clockwise from left to right.</summary>
        public double? Angle;
        public double? AOpacity;
        public double? BOpacity;

        public static DesignFill Read(JsReader r)
        {
            var o = new DesignFill();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "kind": o.Kind = r.String(); seen |= 1UL << 0; break;
                    case "a": o.A = r.String(); seen |= 1UL << 1; break;
                    case "b": if (r.Null()) r.Note("null"); else o.B = r.String(); break;
                    case "angle": if (r.Null()) r.Note("null"); else o.Angle = r.Number(); break;
                    case "aOpacity": if (r.Null()) r.Note("null"); else o.AOpacity = r.Number(); break;
                    case "bOpacity": if (r.Null()) r.Note("null"); else o.BOpacity = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "kind", "a");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("a"); w.Value(A);
            if (AOpacity != null) { w.Key("aOpacity"); w.Value(AOpacity.Value); }
            if (Angle != null) { w.Key("angle"); w.Value(Angle.Value); }
            if (B != null) { w.Key("b"); w.Value(B); }
            if (BOpacity != null) { w.Key("bOpacity"); w.Value(BOpacity.Value); }
            w.Key("kind"); w.Value(Kind);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>One shape, mark or piece of text. A logo is 100 x 100 with y down; on cloth the units are centimetres.</summary>
    public sealed partial class DesignLayer : JsObject
    {
        /// <summary>A shape's id, mark.XXX for a team's mark, or text.</summary>
        public string Shape = "";
        public string? Text;
        /// <summary>A font's id.</summary>
        public string? Font;
        /// <summary>How far round a circle text, a shape or a mark is bent, degrees; up in the middle when positive.</summary>
        public double? Bend;
        public double X;
        public double Y;
        public double W;
        public double H;
        /// <summary>Turned clockwise, degrees.</summary>
        public double? R;
        public bool? FlipX;
        public bool? FlipY;
        /// <summary>Drawn again on the other side of the middle.</summary>
        public bool? Mirror;
        public DesignFill Fill = null!;
        public DesignLine? Line;
        public double? Opacity;
        /// <summary>Layers with the same number move together in the editor.</summary>
        public double? Group;
        /// <summary>Jersey art: where it is. x and y start from the middle of the front or back at the collar, or the outside of the sleeve at the shoulder.</summary>
        public string? On;

        public static DesignLayer Read(JsReader r)
        {
            var o = new DesignLayer();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "shape": o.Shape = r.String(); seen |= 1UL << 0; break;
                    case "text": if (r.Null()) r.Note("null"); else o.Text = r.String(); break;
                    case "font": if (r.Null()) r.Note("null"); else o.Font = r.String(); break;
                    case "bend": if (r.Null()) r.Note("null"); else o.Bend = r.Number(); break;
                    case "x": o.X = r.Number(); seen |= 1UL << 1; break;
                    case "y": o.Y = r.Number(); seen |= 1UL << 2; break;
                    case "w": o.W = r.Number(); seen |= 1UL << 3; break;
                    case "h": o.H = r.Number(); seen |= 1UL << 4; break;
                    case "r": if (r.Null()) r.Note("null"); else o.R = r.Number(); break;
                    case "flipX": if (r.Null()) r.Note("null"); else o.FlipX = r.Bool(); break;
                    case "flipY": if (r.Null()) r.Note("null"); else o.FlipY = r.Bool(); break;
                    case "mirror": if (r.Null()) r.Note("null"); else o.Mirror = r.Bool(); break;
                    case "fill": o.Fill = DesignFill.Read(r); seen |= 1UL << 5; break;
                    case "line": if (r.Null()) r.Note("null"); else o.Line = DesignLine.Read(r); break;
                    case "opacity": if (r.Null()) r.Note("null"); else o.Opacity = r.Number(); break;
                    case "group": if (r.Null()) r.Note("null"); else o.Group = r.Number(); break;
                    case "on": if (r.Null()) r.Note("null"); else o.On = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "shape", "x", "y", "w", "h", "fill");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Bend != null) { w.Key("bend"); w.Value(Bend.Value); }
            w.Key("fill"); Fill.Write(w);
            if (FlipX != null) { w.Key("flipX"); w.Value(FlipX.Value); }
            if (FlipY != null) { w.Key("flipY"); w.Value(FlipY.Value); }
            if (Font != null) { w.Key("font"); w.Value(Font); }
            if (Group != null) { w.Key("group"); w.Value(Group.Value); }
            w.Key("h"); w.Value(H);
            if (Line != null) { w.Key("line"); Line.Write(w); }
            if (Mirror != null) { w.Key("mirror"); w.Value(Mirror.Value); }
            if (On != null) { w.Key("on"); w.Value(On); }
            if (Opacity != null) { w.Key("opacity"); w.Value(Opacity.Value); }
            if (R != null) { w.Key("r"); w.Value(R.Value); }
            w.Key("shape"); w.Value(Shape);
            if (Text != null) { w.Key("text"); w.Value(Text); }
            w.Key("w"); w.Value(W);
            w.Key("x"); w.Value(X);
            w.Key("y"); w.Value(Y);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>An outline.</summary>
    public sealed partial class DesignLine : JsObject
    {
        public string Color = "";
        public double Width;

        public static DesignLine Read(JsReader r)
        {
            var o = new DesignLine();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "color": o.Color = r.String(); seen |= 1UL << 0; break;
                    case "width": o.Width = r.Number(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "color", "width");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("color"); w.Value(Color);
            w.Key("width"); w.Value(Width);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A repeated tile.</summary>
    public sealed partial class DesignPattern : JsObject
    {
        /// <summary>A pattern's id.</summary>
        public string Id = "";
        public string On = "";
        public double Size;
        public double Angle;
        public DesignFill Fill = null!;
        public double? Opacity;

        public static DesignPattern Read(JsReader r)
        {
            var o = new DesignPattern();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "on": o.On = r.String(); seen |= 1UL << 1; break;
                    case "size": o.Size = r.Number(); seen |= 1UL << 2; break;
                    case "angle": o.Angle = r.Number(); seen |= 1UL << 3; break;
                    case "fill": o.Fill = DesignFill.Read(r); seen |= 1UL << 4; break;
                    case "opacity": if (r.Null()) r.Note("null"); else o.Opacity = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "id", "on", "size", "angle", "fill");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("angle"); w.Value(Angle);
            w.Key("fill"); Fill.Write(w);
            w.Key("id"); w.Value(Id);
            w.Key("on"); w.Value(On);
            if (Opacity != null) { w.Key("opacity"); w.Value(Opacity.Value); }
            w.Key("size"); w.Value(Size);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A band round the cloth.</summary>
    public sealed partial class DesignStripe : JsObject
    {
        public string On = "";
        /// <summary>Its middle, per cent of the way up from the hem or cuff.</summary>
        public double At;
        /// <summary>Centimetres.</summary>
        public double Size;
        public DesignFill Fill = null!;

        public static DesignStripe Read(JsReader r)
        {
            var o = new DesignStripe();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "on": o.On = r.String(); seen |= 1UL << 0; break;
                    case "at": o.At = r.Number(); seen |= 1UL << 1; break;
                    case "size": o.Size = r.Number(); seen |= 1UL << 2; break;
                    case "fill": o.Fill = DesignFill.Read(r); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "on", "at", "size", "fill");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("at"); w.Value(At);
            w.Key("fill"); Fill.Write(w);
            w.Key("on"); w.Value(On);
            w.Key("size"); w.Value(Size);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class DraftClock : JsObject
    {
        /// <summary>Time allowed per pick (ms).</summary>
        public double PerPick;
        /// <summary>The pick (index into picks) and team the clock is running for.</summary>
        public double Pick;
        public string TeamId = "";
        /// <summary>When the manager on the clock runs out of time (his scouts' choice is taken).</summary>
        public double Deadline;
        /// <summary>When an AI team on the clock makes its pick.</summary>
        public double? AiAt;
        /// <summary>Paused: the time that was left (ms), and for an AI team, until its pick.</summary>
        public DraftClockPaused? Paused;

        public static DraftClock Read(JsReader r)
        {
            var o = new DraftClock();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "perPick": o.PerPick = r.Number(); seen |= 1UL << 0; break;
                    case "pick": o.Pick = r.Number(); seen |= 1UL << 1; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 2; break;
                    case "deadline": o.Deadline = r.Number(); seen |= 1UL << 3; break;
                    case "aiAt": o.AiAt = r.Null() ? null : (double?)r.Number(); seen |= 1UL << 4; break;
                    case "paused": if (r.Null()) r.Note("null"); else o.Paused = DraftClockPaused.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "perPick", "pick", "teamId", "deadline", "aiAt");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("aiAt"); if (AiAt == null) w.Null(); else w.Value(AiAt.Value);
            w.Key("deadline"); w.Value(Deadline);
            if (Paused != null) { w.Key("paused"); Paused.Write(w); }
            w.Key("perPick"); w.Value(PerPick);
            w.Key("pick"); w.Value(Pick);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class DraftClockPaused : JsObject
    {
        public double Left;
        public double? AiLeft;

        public static DraftClockPaused Read(JsReader r)
        {
            var o = new DraftClockPaused();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "left": o.Left = r.Number(); seen |= 1UL << 0; break;
                    case "aiLeft": o.AiLeft = r.Null() ? null : (double?)r.Number(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "left", "aiLeft");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("aiLeft"); if (AiLeft == null) w.Null(); else w.Value(AiLeft.Value);
            w.Key("left"); w.Value(Left);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class DraftPick : JsObject
    {
        public double Round;
        public double Overall;
        /// <summary>Team that currently owns the pick (picks become tradeable in Phase 5).</summary>
        public string TeamId = "";
        public string OriginalTeamId = "";
        public string? PlayerId;

        public static DraftPick Read(JsReader r)
        {
            var o = new DraftPick();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "round": o.Round = r.Number(); seen |= 1UL << 0; break;
                    case "overall": o.Overall = r.Number(); seen |= 1UL << 1; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 2; break;
                    case "originalTeamId": o.OriginalTeamId = r.String(); seen |= 1UL << 3; break;
                    case "playerId": o.PlayerId = r.Null() ? null : r.String(); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "round", "overall", "teamId", "originalTeamId", "playerId");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("originalTeamId"); w.Value(OriginalTeamId);
            w.Key("overall"); w.Value(Overall);
            w.Key("playerId"); if (PlayerId == null) w.Null(); else w.Value(PlayerId);
            w.Key("round"); w.Value(Round);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class DraftState : JsObject
    {
        public double Season;
        /// <summary>Prospect ids in the class (drafted or not).</summary>
        public List<string> ClassIds = new();
        public List<DraftPick> Picks = new();
        /// <summary>Index into picks of the pick on the clock; picks.length when done.</summary>
        public double Current;
        /// <summary>Teams that moved up in the lottery: [teamId, from, to].</summary>
        public List<(string, double, double)> Lottery = new();
        /// <summary>False until the lottery is drawn (left out: already drawn, as in older saves).</summary>
        public bool? LotteryHeld;
        /// <summary>Lottery teams worst first, with their odds (%) of winning a draw.</summary>
        public List<(string, double)>? LotteryOdds;
        /// <summary>The draw's result, decided when the draft was created and applied when it's held. Never shown before then.</summary>
        public DraftStateLotteryPlan? LotteryPlan;
        /// <summary>When the draw was shown live (ms since epoch): clients reveal it pick by pick from then.</summary>
        public double? LotteryShow;
        /// <summary>The draft clock. Absent until the draft is started (or when it's simmed straight through).</summary>
        public DraftClock? Clock;

        public static DraftState Read(JsReader r)
        {
            var o = new DraftState();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "classIds": o.ClassIds = r.List(static r => r.String()); seen |= 1UL << 1; break;
                    case "picks": o.Picks = r.List(static r => DraftPick.Read(r)); seen |= 1UL << 2; break;
                    case "current": o.Current = r.Number(); seen |= 1UL << 3; break;
                    case "lottery": o.Lottery = r.List(static r => Tuples.ReadStringNumberNumber(r)); seen |= 1UL << 4; break;
                    case "lotteryHeld": if (r.Null()) r.Note("null"); else o.LotteryHeld = r.Bool(); break;
                    case "lotteryOdds": if (r.Null()) r.Note("null"); else o.LotteryOdds = r.List(static r => Tuples.ReadStringNumber(r)); break;
                    case "lotteryPlan": if (r.Null()) r.Note("null"); else o.LotteryPlan = DraftStateLotteryPlan.Read(r); break;
                    case "lotteryShow": if (r.Null()) r.Note("null"); else o.LotteryShow = r.Number(); break;
                    case "clock": if (r.Null()) r.Note("null"); else o.Clock = DraftClock.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "season", "classIds", "picks", "current", "lottery");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("classIds"); w.List(ClassIds, static (w, x) => { w.Value(x); });
            if (Clock != null) { w.Key("clock"); Clock.Write(w); }
            w.Key("current"); w.Value(Current);
            w.Key("lottery"); w.List(Lottery, static (w, x) => { Tuples.WriteStringNumberNumber(w, x); });
            if (LotteryHeld != null) { w.Key("lotteryHeld"); w.Value(LotteryHeld.Value); }
            if (LotteryOdds != null) { w.Key("lotteryOdds"); w.List(LotteryOdds, static (w, x) => { Tuples.WriteStringNumber(w, x); }); }
            if (LotteryPlan != null) { w.Key("lotteryPlan"); LotteryPlan.Write(w); }
            if (LotteryShow != null) { w.Key("lotteryShow"); w.Value(LotteryShow.Value); }
            w.Key("picks"); w.List(Picks, static (w, x) => { x.Write(w); });
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class DraftStateLotteryPlan : JsObject
    {
        public List<string> Order = new();
        public List<(string, double, double)> Lottery = new();

        public static DraftStateLotteryPlan Read(JsReader r)
        {
            var o = new DraftStateLotteryPlan();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "order": o.Order = r.List(static r => r.String()); seen |= 1UL << 0; break;
                    case "lottery": o.Lottery = r.List(static r => Tuples.ReadStringNumberNumber(r)); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "order", "lottery");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("lottery"); w.List(Lottery, static (w, x) => { Tuples.WriteStringNumberNumber(w, x); });
            w.Key("order"); w.List(Order, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class DraftedAs : JsObject
    {
        public double Season;
        public double Round;
        public double Overall;
        public string TeamId = "";

        public static DraftedAs Read(JsReader r)
        {
            var o = new DraftedAs();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "round": o.Round = r.Number(); seen |= 1UL << 1; break;
                    case "overall": o.Overall = r.Number(); seen |= 1UL << 2; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "season", "round", "overall", "teamId");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("overall"); w.Value(Overall);
            w.Key("round"); w.Value(Round);
            w.Key("season"); w.Value(Season);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class FaHoldout : JsObject
    {
        public double Day;
        public string PlayerId = "";
        /// <summary>Teams that had offers in (they come off the table).</summary>
        public List<string> TeamIds = new();

        public static FaHoldout Read(JsReader r)
        {
            var o = new FaHoldout();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "day": o.Day = r.Number(); seen |= 1UL << 0; break;
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 1; break;
                    case "teamIds": o.TeamIds = r.List(static r => r.String()); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "day", "playerId", "teamIds");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("teamIds"); w.List(TeamIds, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class FaResult : JsObject
    {
        /// <summary>Free agency day he signed (older saves: the bidding round).</summary>
        public double Round;
        public string PlayerId = "";
        public string TeamId = "";
        public ContractOffer Offer = null!;
        /// <summary>How many teams had offers in when he decided.</summary>
        public double Bidders;

        public static FaResult Read(JsReader r)
        {
            var o = new FaResult();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "round": o.Round = r.Number(); seen |= 1UL << 0; break;
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 1; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 2; break;
                    case "offer": o.Offer = ContractOffer.Read(r); seen |= 1UL << 3; break;
                    case "bidders": o.Bidders = r.Number(); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "round", "playerId", "teamId", "offer", "bidders");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("bidders"); w.Value(Bidders);
            w.Key("offer"); Offer.Write(w);
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("round"); w.Value(Round);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A new league's fantasy draft: every signed player in one pool, snake order.</summary>
    public sealed partial class FantasyDraft : JsObject
    {
        /// <summary>The commissioner has started it (picks run until a manager is on the clock).</summary>
        public bool Started;
        /// <summary>Round-1 order (reversed in even rounds).</summary>
        public List<string> Order = new();
        public List<FantasyPick> Picks = new();
        public double Current;
        /// <summary>Everyone who went into the pool.</summary>
        public List<string> Pool = new();
        /// <summary>Where the league goes after the last pick.</summary>
        public string Then = "";
        /// <summary>Managers who let the AI pick for them.</summary>
        public JsMap<bool> Auto = new();
        /// <summary>Managers' ranked wish lists (used when they're picked for).</summary>
        public JsMap<List<string>>? Lists;
        public bool? Done;

        public static FantasyDraft Read(JsReader r)
        {
            var o = new FantasyDraft();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "started": o.Started = r.Bool(); seen |= 1UL << 0; break;
                    case "order": o.Order = r.List(static r => r.String()); seen |= 1UL << 1; break;
                    case "picks": o.Picks = r.List(static r => FantasyPick.Read(r)); seen |= 1UL << 2; break;
                    case "current": o.Current = r.Number(); seen |= 1UL << 3; break;
                    case "pool": o.Pool = r.List(static r => r.String()); seen |= 1UL << 4; break;
                    case "then": o.Then = r.String(); seen |= 1UL << 5; break;
                    case "auto": o.Auto = r.Map(static r => r.Bool()); seen |= 1UL << 6; break;
                    case "lists": if (r.Null()) r.Note("null"); else o.Lists = r.Map(static r => r.List(static r => r.String())); break;
                    case "done": if (r.Null()) r.Note("null"); else o.Done = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 7) - 1) r.Missing(seen, "started", "order", "picks", "current", "pool", "then", "auto");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("auto"); w.Map(Auto, static (w, x) => { w.Value(x); });
            w.Key("current"); w.Value(Current);
            if (Done != null) { w.Key("done"); w.Value(Done.Value); }
            if (Lists != null) { w.Key("lists"); w.Map(Lists, static (w, x) => { w.List(x, static (w, x) => { w.Value(x); }); }); }
            w.Key("order"); w.List(Order, static (w, x) => { w.Value(x); });
            w.Key("picks"); w.List(Picks, static (w, x) => { x.Write(w); });
            w.Key("pool"); w.List(Pool, static (w, x) => { w.Value(x); });
            w.Key("started"); w.Value(Started);
            w.Key("then"); w.Value(Then);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class FantasyPick : JsObject
    {
        public double Round;
        public double Overall;
        public string TeamId = "";
        public string? PlayerId;

        public static FantasyPick Read(JsReader r)
        {
            var o = new FantasyPick();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "round": o.Round = r.Number(); seen |= 1UL << 0; break;
                    case "overall": o.Overall = r.Number(); seen |= 1UL << 1; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 2; break;
                    case "playerId": o.PlayerId = r.Null() ? null : r.String(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "round", "overall", "teamId", "playerId");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("overall"); w.Value(Overall);
            w.Key("playerId"); if (PlayerId == null) w.Null(); else w.Value(PlayerId);
            w.Key("round"); w.Value(Round);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class GameSummary : JsObject
    {
        public double HomeScore;
        public double AwayScore;
        public bool Overtime;
        public bool Shootout;
        public BoxScore? Box;
        /// <summary>Each side's team totals, kept with the result (the full box score moves to its own table once the game is saved): for team stats and trends.</summary>
        public GameSummaryTeams? Teams;
        /// <summary>Set when a manager played this game himself: who, for which side, and on what level.</summary>
        public GameSummaryPlayed? Played;

        public static GameSummary Read(JsReader r)
        {
            var o = new GameSummary();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "homeScore": o.HomeScore = r.Number(); seen |= 1UL << 0; break;
                    case "awayScore": o.AwayScore = r.Number(); seen |= 1UL << 1; break;
                    case "overtime": o.Overtime = r.Bool(); seen |= 1UL << 2; break;
                    case "shootout": o.Shootout = r.Bool(); seen |= 1UL << 3; break;
                    case "box": o.Box = r.Null() ? null : BoxScore.Read(r); seen |= 1UL << 4; break;
                    case "teams": if (r.Null()) r.Note("null"); else o.Teams = GameSummaryTeams.Read(r); break;
                    case "played": if (r.Null()) r.Note("null"); else o.Played = GameSummaryPlayed.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "homeScore", "awayScore", "overtime", "shootout", "box");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("awayScore"); w.Value(AwayScore);
            w.Key("box"); if (Box == null) w.Null(); else Box.Write(w);
            w.Key("homeScore"); w.Value(HomeScore);
            w.Key("overtime"); w.Value(Overtime);
            if (Played != null) { w.Key("played"); Played.Write(w); }
            w.Key("shootout"); w.Value(Shootout);
            if (Teams != null) { w.Key("teams"); Teams.Write(w); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class GameSummaryPlayed : JsObject
    {
        public string By = "";
        public string Side = "";
        public string Difficulty = "";

        public static GameSummaryPlayed Read(JsReader r)
        {
            var o = new GameSummaryPlayed();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "by": o.By = r.String(); seen |= 1UL << 0; break;
                    case "side": o.Side = r.String(); seen |= 1UL << 1; break;
                    case "difficulty": o.Difficulty = r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "by", "side", "difficulty");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("by"); w.Value(By);
            w.Key("difficulty"); w.Value(Difficulty);
            w.Key("side"); w.Value(Side);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class GameSummaryTeams : JsObject
    {
        public TeamGameTotals Home = null!;
        public TeamGameTotals Away = null!;

        public static GameSummaryTeams Read(JsReader r)
        {
            var o = new GameSummaryTeams();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "home": o.Home = TeamGameTotals.Read(r); seen |= 1UL << 0; break;
                    case "away": o.Away = TeamGameTotals.Read(r); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "home", "away");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("away"); Away.Write(w);
            w.Key("home"); Home.Write(w);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class GoalEvent : JsObject
    {
        public double Period;
        public double Time;
        public string TeamId = "";
        public string Scorer = "";
        public List<string> Assists = new();
        public string Strength = "";

        public static GoalEvent Read(JsReader r)
        {
            var o = new GoalEvent();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "period": o.Period = r.Number(); seen |= 1UL << 0; break;
                    case "time": o.Time = r.Number(); seen |= 1UL << 1; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 2; break;
                    case "scorer": o.Scorer = r.String(); seen |= 1UL << 3; break;
                    case "assists": o.Assists = r.List(static r => r.String()); seen |= 1UL << 4; break;
                    case "strength": o.Strength = r.String(); seen |= 1UL << 5; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "period", "time", "teamId", "scorer", "assists", "strength");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("assists"); w.List(Assists, static (w, x) => { w.Value(x); });
            w.Key("period"); w.Value(Period);
            w.Key("scorer"); w.Value(Scorer);
            w.Key("strength"); w.Value(Strength);
            w.Key("teamId"); w.Value(TeamId);
            w.Key("time"); w.Value(Time);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>What only the goalie wears.</summary>
    public sealed partial class GoalieDesign : JsObject
    {
        /// <summary>A pad style's id.</summary>
        public string Style = "";
        public string Base = "";
        public string One = "";
        public string Two = "";
        public string Cage = "";
        /// <summary>Art: a logo on both sides. Layers: anything else, centimetres from the middle of the crown.</summary>
        public GoalieDesignMask Mask = null!;

        public static GoalieDesign Read(JsReader r)
        {
            var o = new GoalieDesign();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "style": o.Style = r.String(); seen |= 1UL << 0; break;
                    case "base": o.Base = r.String(); seen |= 1UL << 1; break;
                    case "one": o.One = r.String(); seen |= 1UL << 2; break;
                    case "two": o.Two = r.String(); seen |= 1UL << 3; break;
                    case "cage": o.Cage = r.String(); seen |= 1UL << 4; break;
                    case "mask": o.Mask = GoalieDesignMask.Read(r); seen |= 1UL << 5; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "style", "base", "one", "two", "cage", "mask");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("base"); w.Value(Base);
            w.Key("cage"); w.Value(Cage);
            w.Key("mask"); Mask.Write(w);
            w.Key("one"); w.Value(One);
            w.Key("style"); w.Value(Style);
            w.Key("two"); w.Value(Two);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class GoalieDesignMask : JsObject
    {
        public DesignFill Base = null!;
        public string Chin = "";
        public string Art = "";
        public DesignPattern? Pattern;
        /// <summary>At most 16.</summary>
        public List<DesignLayer>? Layers;

        public static GoalieDesignMask Read(JsReader r)
        {
            var o = new GoalieDesignMask();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "base": o.Base = DesignFill.Read(r); seen |= 1UL << 0; break;
                    case "chin": o.Chin = r.String(); seen |= 1UL << 1; break;
                    case "art": o.Art = r.String(); seen |= 1UL << 2; break;
                    case "pattern": if (r.Null()) r.Note("null"); else o.Pattern = DesignPattern.Read(r); break;
                    case "layers": if (r.Null()) r.Note("null"); else o.Layers = r.List(static r => DesignLayer.Read(r)); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "base", "chin", "art");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("art"); w.Value(Art);
            w.Key("base"); Base.Write(w);
            w.Key("chin"); w.Value(Chin);
            if (Layers != null) { w.Key("layers"); w.List(Layers, static (w, x) => { x.Write(w); }); }
            if (Pattern != null) { w.Key("pattern"); Pattern.Write(w); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class GoalieGameLine : JsObject
    {
        public double Sa;
        public double Ga;
        public double Toi;
        public string? Decision;

        public static GoalieGameLine Read(JsReader r)
        {
            var o = new GoalieGameLine();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "sa": o.Sa = r.Number(); seen |= 1UL << 0; break;
                    case "ga": o.Ga = r.Number(); seen |= 1UL << 1; break;
                    case "toi": o.Toi = r.Number(); seen |= 1UL << 2; break;
                    case "decision": o.Decision = r.Null() ? null : r.String(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "sa", "ga", "toi", "decision");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("decision"); if (Decision == null) w.Null(); else w.Value(Decision);
            w.Key("ga"); w.Value(Ga);
            w.Key("sa"); w.Value(Sa);
            w.Key("toi"); w.Value(Toi);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class GoalieRatings : JsObject
    {
        public double Reflexes;
        public double Positioning;
        public double Rebounds;
        public double Mental;

        public static GoalieRatings Read(JsReader r)
        {
            var o = new GoalieRatings();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "reflexes": o.Reflexes = r.Number(); seen |= 1UL << 0; break;
                    case "positioning": o.Positioning = r.Number(); seen |= 1UL << 1; break;
                    case "rebounds": o.Rebounds = r.Number(); seen |= 1UL << 2; break;
                    case "mental": o.Mental = r.Number(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "reflexes", "positioning", "rebounds", "mental");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("mental"); w.Value(Mental);
            w.Key("positioning"); w.Value(Positioning);
            w.Key("rebounds"); w.Value(Rebounds);
            w.Key("reflexes"); w.Value(Reflexes);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class GoalieSeasonStats : JsObject
    {
        public double Gp;
        public double Gs;
        public double W;
        public double L;
        public double Otl;
        public double Sa;
        public double Ga;
        public double So;
        public double Toi;

        public static GoalieSeasonStats Read(JsReader r)
        {
            var o = new GoalieSeasonStats();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "gp": o.Gp = r.Number(); seen |= 1UL << 0; break;
                    case "gs": o.Gs = r.Number(); seen |= 1UL << 1; break;
                    case "w": o.W = r.Number(); seen |= 1UL << 2; break;
                    case "l": o.L = r.Number(); seen |= 1UL << 3; break;
                    case "otl": o.Otl = r.Number(); seen |= 1UL << 4; break;
                    case "sa": o.Sa = r.Number(); seen |= 1UL << 5; break;
                    case "ga": o.Ga = r.Number(); seen |= 1UL << 6; break;
                    case "so": o.So = r.Number(); seen |= 1UL << 7; break;
                    case "toi": o.Toi = r.Number(); seen |= 1UL << 8; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 9) - 1) r.Missing(seen, "gp", "gs", "w", "l", "otl", "sa", "ga", "so", "toi");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("ga"); w.Value(Ga);
            w.Key("gp"); w.Value(Gp);
            w.Key("gs"); w.Value(Gs);
            w.Key("l"); w.Value(L);
            w.Key("otl"); w.Value(Otl);
            w.Key("sa"); w.Value(Sa);
            w.Key("so"); w.Value(So);
            w.Key("toi"); w.Value(Toi);
            w.Key("w"); w.Value(W);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class HallOfFamer : JsObject
    {
        public string PlayerId = "";
        public string Name = "";
        public string Pos = "";
        public double Inducted;
        public double Seasons;
        public string? LastTeamId;
        public string Summary = "";

        public static HallOfFamer Read(JsReader r)
        {
            var o = new HallOfFamer();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "pos": o.Pos = r.String(); seen |= 1UL << 2; break;
                    case "inducted": o.Inducted = r.Number(); seen |= 1UL << 3; break;
                    case "seasons": o.Seasons = r.Number(); seen |= 1UL << 4; break;
                    case "lastTeamId": o.LastTeamId = r.Null() ? null : r.String(); seen |= 1UL << 5; break;
                    case "summary": o.Summary = r.String(); seen |= 1UL << 6; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 7) - 1) r.Missing(seen, "playerId", "name", "pos", "inducted", "seasons", "lastTeamId", "summary");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("inducted"); w.Value(Inducted);
            w.Key("lastTeamId"); if (LastTeamId == null) w.Null(); else w.Value(LastTeamId);
            w.Key("name"); w.Value(Name);
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("pos"); w.Value(Pos);
            w.Key("seasons"); w.Value(Seasons);
            w.Key("summary"); w.Value(Summary);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Traits the user never sees directly. Scouting will reveal them imperfectly.</summary>
    public sealed partial class HiddenTraits : JsObject
    {
        /// <summary>Overall the player is trending toward at peak (40–99).</summary>
        public double Potential;
        /// <summary>0–1: how much game-to-game performance varies (1 = very steady).</summary>
        public double Consistency;
        /// <summary>0–1: likelihood of injury.</summary>
        public double InjuryProneness;
        public HiddenTraitsPersonality Personality = null!;
        /// <summary>Sleeper: a late bloomer whose ceiling scouts badly underrate. The number is how many points of potential they miss while he's a teenager (the disguise fades by about 21, as he develops).</summary>
        public double? Sleeper;

        public static HiddenTraits Read(JsReader r)
        {
            var o = new HiddenTraits();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "potential": o.Potential = r.Number(); seen |= 1UL << 0; break;
                    case "consistency": o.Consistency = r.Number(); seen |= 1UL << 1; break;
                    case "injuryProneness": o.InjuryProneness = r.Number(); seen |= 1UL << 2; break;
                    case "personality": o.Personality = HiddenTraitsPersonality.Read(r); seen |= 1UL << 3; break;
                    case "sleeper": if (r.Null()) r.Note("null"); else o.Sleeper = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "potential", "consistency", "injuryProneness", "personality");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("consistency"); w.Value(Consistency);
            w.Key("injuryProneness"); w.Value(InjuryProneness);
            w.Key("personality"); Personality.Write(w);
            w.Key("potential"); w.Value(Potential);
            if (Sleeper != null) { w.Key("sleeper"); w.Value(Sleeper.Value); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class HiddenTraitsPersonality : JsObject
    {
        public double Greed;
        public double Loyalty;
        public double Ambition;

        public static HiddenTraitsPersonality Read(JsReader r)
        {
            var o = new HiddenTraitsPersonality();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "greed": o.Greed = r.Number(); seen |= 1UL << 0; break;
                    case "loyalty": o.Loyalty = r.Number(); seen |= 1UL << 1; break;
                    case "ambition": o.Ambition = r.Number(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "greed", "loyalty", "ambition");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("ambition"); w.Value(Ambition);
            w.Key("greed"); w.Value(Greed);
            w.Key("loyalty"); w.Value(Loyalty);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Injury : JsObject
    {
        /// <summary>e.g. "Upper-body", "Knee sprain".</summary>
        public string Type = "";
        public string Severity = "";
        /// <summary>Calendar days until the player is healthy again.</summary>
        public double DaysLeft;
        /// <summary>Day the injury happened.</summary>
        public double SinceDay;

        public static Injury Read(JsReader r)
        {
            var o = new Injury();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "type": o.Type = r.String(); seen |= 1UL << 0; break;
                    case "severity": o.Severity = r.String(); seen |= 1UL << 1; break;
                    case "daysLeft": o.DaysLeft = r.Number(); seen |= 1UL << 2; break;
                    case "sinceDay": o.SinceDay = r.Number(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "type", "severity", "daysLeft", "sinceDay");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("daysLeft"); w.Value(DaysLeft);
            w.Key("severity"); w.Value(Severity);
            w.Key("sinceDay"); w.Value(SinceDay);
            w.Key("type"); w.Value(Type);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class InjuryEvent : JsObject
    {
        public double Period;
        public double Time;
        public string TeamId = "";
        public string PlayerId = "";
        public string Type = "";
        public string Severity = "";
        public double Days;

        public static InjuryEvent Read(JsReader r)
        {
            var o = new InjuryEvent();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "period": o.Period = r.Number(); seen |= 1UL << 0; break;
                    case "time": o.Time = r.Number(); seen |= 1UL << 1; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 2; break;
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 3; break;
                    case "type": o.Type = r.String(); seen |= 1UL << 4; break;
                    case "severity": o.Severity = r.String(); seen |= 1UL << 5; break;
                    case "days": o.Days = r.Number(); seen |= 1UL << 6; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 7) - 1) r.Missing(seen, "period", "time", "teamId", "playerId", "type", "severity", "days");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("days"); w.Value(Days);
            w.Key("period"); w.Value(Period);
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("severity"); w.Value(Severity);
            w.Key("teamId"); w.Value(TeamId);
            w.Key("time"); w.Value(Time);
            w.Key("type"); w.Value(Type);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>The jersey, in centimetres on the cloth.</summary>
    public sealed partial class JerseyDesign : JsObject
    {
        public DesignFill Base = null!;
        public DesignFill? Sleeves;
        public string Collar = "";
        /// <summary>The shoulders in another colour.</summary>
        public JerseyDesignYoke? Yoke;
        /// <summary>At most 16.</summary>
        public List<DesignStripe> Stripes = new();
        public DesignPattern? Pattern;
        /// <summary>On the chest.</summary>
        public JerseyDesignCrest Crest = null!;
        /// <summary>Patches.</summary>
        public JerseyDesignShoulders Shoulders = null!;
        /// <summary>On the back, and the sleeves if asked.</summary>
        public JerseyDesignNumber Number = null!;
        /// <summary>Across the shoulders.</summary>
        public JerseyDesignName Name = null!;
        public List<DesignLayer>? Art;

        public static JerseyDesign Read(JsReader r)
        {
            var o = new JerseyDesign();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "base": o.Base = DesignFill.Read(r); seen |= 1UL << 0; break;
                    case "sleeves": if (r.Null()) r.Note("null"); else o.Sleeves = DesignFill.Read(r); break;
                    case "collar": o.Collar = r.String(); seen |= 1UL << 1; break;
                    case "yoke": if (r.Null()) r.Note("null"); else o.Yoke = JerseyDesignYoke.Read(r); break;
                    case "stripes": o.Stripes = r.List(static r => DesignStripe.Read(r)); seen |= 1UL << 2; break;
                    case "pattern": if (r.Null()) r.Note("null"); else o.Pattern = DesignPattern.Read(r); break;
                    case "crest": o.Crest = JerseyDesignCrest.Read(r); seen |= 1UL << 3; break;
                    case "shoulders": o.Shoulders = JerseyDesignShoulders.Read(r); seen |= 1UL << 4; break;
                    case "number": o.Number = JerseyDesignNumber.Read(r); seen |= 1UL << 5; break;
                    case "name": o.Name = JerseyDesignName.Read(r); seen |= 1UL << 6; break;
                    case "art": if (r.Null()) r.Note("null"); else o.Art = r.List(static r => DesignLayer.Read(r)); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 7) - 1) r.Missing(seen, "base", "collar", "stripes", "crest", "shoulders", "number", "name");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Art != null) { w.Key("art"); w.List(Art, static (w, x) => { x.Write(w); }); }
            w.Key("base"); Base.Write(w);
            w.Key("collar"); w.Value(Collar);
            w.Key("crest"); Crest.Write(w);
            w.Key("name"); Name.Write(w);
            w.Key("number"); Number.Write(w);
            if (Pattern != null) { w.Key("pattern"); Pattern.Write(w); }
            w.Key("shoulders"); Shoulders.Write(w);
            if (Sleeves != null) { w.Key("sleeves"); Sleeves.Write(w); }
            w.Key("stripes"); w.List(Stripes, static (w, x) => { x.Write(w); });
            if (Yoke != null) { w.Key("yoke"); Yoke.Write(w); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class JerseyDesignCrest : JsObject
    {
        public string Art = "";
        public double Size;
        public double Y;
        public DesignLine? Line;

        public static JerseyDesignCrest Read(JsReader r)
        {
            var o = new JerseyDesignCrest();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "art": o.Art = r.String(); seen |= 1UL << 0; break;
                    case "size": o.Size = r.Number(); seen |= 1UL << 1; break;
                    case "y": o.Y = r.Number(); seen |= 1UL << 2; break;
                    case "line": if (r.Null()) r.Note("null"); else o.Line = DesignLine.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "art", "size", "y");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("art"); w.Value(Art);
            if (Line != null) { w.Key("line"); Line.Write(w); }
            w.Key("size"); w.Value(Size);
            w.Key("y"); w.Value(Y);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class JerseyDesignName : JsObject
    {
        /// <summary>A font's id.</summary>
        public string Font = "";
        public string Fill = "";
        public DesignLine? Line;
        public double Size;

        public static JerseyDesignName Read(JsReader r)
        {
            var o = new JerseyDesignName();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "font": o.Font = r.String(); seen |= 1UL << 0; break;
                    case "fill": o.Fill = r.String(); seen |= 1UL << 1; break;
                    case "line": if (r.Null()) r.Note("null"); else o.Line = DesignLine.Read(r); break;
                    case "size": o.Size = r.Number(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "font", "fill", "size");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("fill"); w.Value(Fill);
            w.Key("font"); w.Value(Font);
            if (Line != null) { w.Key("line"); Line.Write(w); }
            w.Key("size"); w.Value(Size);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class JerseyDesignNumber : JsObject
    {
        /// <summary>A font's id.</summary>
        public string Font = "";
        public DesignFill Fill = null!;
        public DesignLine? Line;
        public DesignLine? Line2;
        /// <summary>Height on the back, cm.</summary>
        public double Size;
        public bool Sleeves;

        public static JerseyDesignNumber Read(JsReader r)
        {
            var o = new JerseyDesignNumber();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "font": o.Font = r.String(); seen |= 1UL << 0; break;
                    case "fill": o.Fill = DesignFill.Read(r); seen |= 1UL << 1; break;
                    case "line": if (r.Null()) r.Note("null"); else o.Line = DesignLine.Read(r); break;
                    case "line2": if (r.Null()) r.Note("null"); else o.Line2 = DesignLine.Read(r); break;
                    case "size": o.Size = r.Number(); seen |= 1UL << 2; break;
                    case "sleeves": o.Sleeves = r.Bool(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "font", "fill", "size", "sleeves");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("fill"); Fill.Write(w);
            w.Key("font"); w.Value(Font);
            if (Line != null) { w.Key("line"); Line.Write(w); }
            if (Line2 != null) { w.Key("line2"); Line2.Write(w); }
            w.Key("size"); w.Value(Size);
            w.Key("sleeves"); w.Value(Sleeves);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class JerseyDesignShoulders : JsObject
    {
        public string Art = "";
        public double Size;

        public static JerseyDesignShoulders Read(JsReader r)
        {
            var o = new JerseyDesignShoulders();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "art": o.Art = r.String(); seen |= 1UL << 0; break;
                    case "size": o.Size = r.Number(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "art", "size");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("art"); w.Value(Art);
            w.Key("size"); w.Value(Size);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class JerseyDesignYoke : JsObject
    {
        /// <summary>A yoke's id.</summary>
        public string Style = "";
        public DesignFill Fill = null!;

        public static JerseyDesignYoke Read(JsReader r)
        {
            var o = new JerseyDesignYoke();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "style": o.Style = r.String(); seen |= 1UL << 0; break;
                    case "fill": o.Fill = DesignFill.Read(r); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "style", "fill");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("fill"); Fill.Write(w);
            w.Key("style"); w.Value(Style);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class League : JsObject
    {
        public string Id = "";
        public string Name = "";
        public double Seed;
        public double Season;
        /// <summary>Next sim day to be played (0-based).</summary>
        public double Day;
        public string Phase = "";
        public LeagueSettings Settings = null!;
        public JsMap<Team> Teams = new();
        public JsMap<Player> Players = new();
        public List<ScheduledGame> Schedule = new();
        public JsMap<SkaterSeasonStats> SkaterStats = new();
        public JsMap<GoalieSeasonStats> GoalieStats = new();
        public Playoffs? Playoffs;
        public JsMap<SkaterSeasonStats> PlayoffSkaterStats = new();
        public JsMap<GoalieSeasonStats> PlayoffGoalieStats = new();
        /// <summary>Awards for the current season as they're decided.</summary>
        public JsMap<AwardWinner> Awards = new();
        public List<SeasonRecord> History = new();
        public List<Transaction> Transactions = new();
        public OffseasonState? Offseason { get => _offseason; set { _offseason = value; HasOffseason = true; } }
        private OffseasonState? _offseason;
        /// <summary>It's there, even if it's null. Setting it makes it so.</summary>
        public bool HasOffseason;
        /// <summary>Coaches, scouts and trainers looking for work.</summary>
        public List<StaffMember>? StaffPool;
        public List<SkillsCoach>? SkillsCoachPool;
        public List<SkillsCoach>? GoalieCoachPool;
        /// <summary>Players on waivers right now.</summary>
        public List<WaiverEntry>? Waivers;
        /// <summary>Next draft's class, generated when the season starts so scouts can watch it.</summary>
        public LeagueDraftClass? DraftClass;
        /// <summary>Central Scouting's latest published list (see css.ts).</summary>
        public CentralScouting? Css;
        /// <summary>A new league's fantasy draft (see start.ts).</summary>
        public FantasyDraft? Fantasy;
        /// <summary>Created at an offseason start: no season has been played yet (no books to close).</summary>
        public bool? FreshStart;
        /// <summary>Scouting knowledge by team (see scouting.ts).</summary>
        public JsMap<TeamScouting>? Scouting;
        /// <summary>Area scouts on the job market.</summary>
        public List<Scout>? ScoutPool;
        /// <summary>This season's junior/AHL stats for prospects.</summary>
        public JsMap<MinorLine>? ProspectStats;
        /// <summary>Games already played out for a simcast, used when their day is simmed.</summary>
        public List<PresimmedGame>? Presimmed;
        public List<NewsItem>? News;
        /// <summary>Bookkeeping for news generation (streaks, processed transactions).</summary>
        public LeagueNewsState? NewsState;
        public List<HallOfFamer>? HallOfFame;
        /// <summary>Draft pick ownership by pick key "season:round:originalTeam". Missing = original team.</summary>
        public JsMap<string>? PickOwners;
        public List<TradeProposal>? Trades;
        /// <summary>Ongoing contract talks (reset each season/team).</summary>
        public JsMap<NegotiationState>? Negotiations;
        /// <summary>One line per player per season they appeared in.</summary>
        public JsMap<List<CareerLine>>? CareerStats;
        public JsMap<RetiredPlayer>? Retired;
        /// <summary>Logos and uniforms managers have designed (see design.ts), kept with the archive: they're big and seldom change.</summary>
        public JsMap<TeamDesign>? Designs;
        /// <summary>Goes up whenever a design changes, so pages know to fetch the logos again.</summary>
        public double? DesignsRev;
        /// <summary>One player's story, in a league the AI runs (docs/pro-career-plan.md). Only the standalone game has these.</summary>
        public Career? Career;
        /// <summary>Whoever had one here before, the first one first.</summary>
        public List<CareerPast>? Before;

        public static League Read(JsReader r)
        {
            var o = new League();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "seed": o.Seed = r.Number(); seen |= 1UL << 2; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 3; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 4; break;
                    case "phase": o.Phase = r.String(); seen |= 1UL << 5; break;
                    case "settings": o.Settings = LeagueSettings.Read(r); seen |= 1UL << 6; break;
                    case "teams": o.Teams = r.Map(static r => Team.Read(r)); seen |= 1UL << 7; break;
                    case "players": o.Players = r.Map(static r => Player.Read(r)); seen |= 1UL << 8; break;
                    case "schedule": o.Schedule = r.List(static r => ScheduledGame.Read(r)); seen |= 1UL << 9; break;
                    case "skaterStats": o.SkaterStats = r.Map(static r => SkaterSeasonStats.Read(r)); seen |= 1UL << 10; break;
                    case "goalieStats": o.GoalieStats = r.Map(static r => GoalieSeasonStats.Read(r)); seen |= 1UL << 11; break;
                    case "playoffs": o.Playoffs = r.Null() ? null : Playoffs.Read(r); seen |= 1UL << 12; break;
                    case "playoffSkaterStats": o.PlayoffSkaterStats = r.Map(static r => SkaterSeasonStats.Read(r)); seen |= 1UL << 13; break;
                    case "playoffGoalieStats": o.PlayoffGoalieStats = r.Map(static r => GoalieSeasonStats.Read(r)); seen |= 1UL << 14; break;
                    case "awards": o.Awards = r.Map(static r => AwardWinner.Read(r)); seen |= 1UL << 15; break;
                    case "history": o.History = r.List(static r => SeasonRecord.Read(r)); seen |= 1UL << 16; break;
                    case "transactions": o.Transactions = r.List(static r => Transaction.Read(r)); seen |= 1UL << 17; break;
                    case "offseason": o.Offseason = r.Null() ? null : OffseasonState.Read(r); break;
                    case "staffPool": if (r.Null()) r.Note("null"); else o.StaffPool = r.List(static r => StaffMember.Read(r)); break;
                    case "skillsCoachPool": if (r.Null()) r.Note("null"); else o.SkillsCoachPool = r.List(static r => SkillsCoach.Read(r)); break;
                    case "goalieCoachPool": if (r.Null()) r.Note("null"); else o.GoalieCoachPool = r.List(static r => SkillsCoach.Read(r)); break;
                    case "waivers": if (r.Null()) r.Note("null"); else o.Waivers = r.List(static r => WaiverEntry.Read(r)); break;
                    case "draftClass": if (r.Null()) r.Note("null"); else o.DraftClass = LeagueDraftClass.Read(r); break;
                    case "css": if (r.Null()) r.Note("null"); else o.Css = CentralScouting.Read(r); break;
                    case "fantasy": if (r.Null()) r.Note("null"); else o.Fantasy = FantasyDraft.Read(r); break;
                    case "freshStart": if (r.Null()) r.Note("null"); else o.FreshStart = r.Bool(); break;
                    case "scouting": if (r.Null()) r.Note("null"); else o.Scouting = r.Map(static r => TeamScouting.Read(r)); break;
                    case "scoutPool": if (r.Null()) r.Note("null"); else o.ScoutPool = r.List(static r => Scout.Read(r)); break;
                    case "prospectStats": if (r.Null()) r.Note("null"); else o.ProspectStats = r.Map(static r => MinorLine.Read(r)); break;
                    case "presimmed": if (r.Null()) r.Note("null"); else o.Presimmed = r.List(static r => PresimmedGame.Read(r)); break;
                    case "news": if (r.Null()) r.Note("null"); else o.News = r.List(static r => NewsItem.Read(r)); break;
                    case "newsState": if (r.Null()) r.Note("null"); else o.NewsState = LeagueNewsState.Read(r); break;
                    case "hallOfFame": if (r.Null()) r.Note("null"); else o.HallOfFame = r.List(static r => HallOfFamer.Read(r)); break;
                    case "pickOwners": if (r.Null()) r.Note("null"); else o.PickOwners = r.Map(static r => r.String()); break;
                    case "trades": if (r.Null()) r.Note("null"); else o.Trades = r.List(static r => TradeProposal.Read(r)); break;
                    case "negotiations": if (r.Null()) r.Note("null"); else o.Negotiations = r.Map(static r => NegotiationState.Read(r)); break;
                    case "careerStats": if (r.Null()) r.Note("null"); else o.CareerStats = r.Map(static r => r.List(static r => CareerLine.Read(r))); break;
                    case "retired": if (r.Null()) r.Note("null"); else o.Retired = r.Map(static r => RetiredPlayer.Read(r)); break;
                    case "designs": if (r.Null()) r.Note("null"); else o.Designs = r.Map(static r => TeamDesign.Read(r)); break;
                    case "designsRev": if (r.Null()) r.Note("null"); else o.DesignsRev = r.Number(); break;
                    case "career": if (r.Null()) r.Note("null"); else o.Career = Career.Read(r); break;
                    case "before": if (r.Null()) r.Note("null"); else o.Before = r.List(static r => CareerPast.Read(r)); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 18) - 1) r.Missing(seen, "id", "name", "seed", "season", "day", "phase", "settings", "teams", "players", "schedule", "skaterStats", "goalieStats", "playoffs", "playoffSkaterStats", "playoffGoalieStats", "awards", "history", "transactions");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("awards"); w.Map(Awards, static (w, x) => { x.Write(w); });
            if (Before != null) { w.Key("before"); w.List(Before, static (w, x) => { x.Write(w); }); }
            if (Career != null) { w.Key("career"); Career.Write(w); }
            if (CareerStats != null) { w.Key("careerStats"); w.Map(CareerStats, static (w, x) => { w.List(x, static (w, x) => { x.Write(w); }); }); }
            if (Css != null) { w.Key("css"); Css.Write(w); }
            w.Key("day"); w.Value(Day);
            if (Designs != null) { w.Key("designs"); w.Map(Designs, static (w, x) => { x.Write(w); }); }
            if (DesignsRev != null) { w.Key("designsRev"); w.Value(DesignsRev.Value); }
            if (DraftClass != null) { w.Key("draftClass"); DraftClass.Write(w); }
            if (Fantasy != null) { w.Key("fantasy"); Fantasy.Write(w); }
            if (FreshStart != null) { w.Key("freshStart"); w.Value(FreshStart.Value); }
            if (GoalieCoachPool != null) { w.Key("goalieCoachPool"); w.List(GoalieCoachPool, static (w, x) => { x.Write(w); }); }
            w.Key("goalieStats"); w.Map(GoalieStats, static (w, x) => { x.Write(w); });
            if (HallOfFame != null) { w.Key("hallOfFame"); w.List(HallOfFame, static (w, x) => { x.Write(w); }); }
            w.Key("history"); w.List(History, static (w, x) => { x.Write(w); });
            w.Key("id"); w.Value(Id);
            w.Key("name"); w.Value(Name);
            if (Negotiations != null) { w.Key("negotiations"); w.Map(Negotiations, static (w, x) => { x.Write(w); }); }
            if (News != null) { w.Key("news"); w.List(News, static (w, x) => { x.Write(w); }); }
            if (NewsState != null) { w.Key("newsState"); NewsState.Write(w); }
            if (HasOffseason) { w.Key("offseason"); if (Offseason == null) w.Null(); else Offseason.Write(w); }
            w.Key("phase"); w.Value(Phase);
            if (PickOwners != null) { w.Key("pickOwners"); w.Map(PickOwners, static (w, x) => { w.Value(x); }); }
            w.Key("players"); w.Map(Players, static (w, x) => { x.Write(w); });
            w.Key("playoffGoalieStats"); w.Map(PlayoffGoalieStats, static (w, x) => { x.Write(w); });
            w.Key("playoffSkaterStats"); w.Map(PlayoffSkaterStats, static (w, x) => { x.Write(w); });
            w.Key("playoffs"); if (Playoffs == null) w.Null(); else Playoffs.Write(w);
            if (Presimmed != null) { w.Key("presimmed"); w.List(Presimmed, static (w, x) => { x.Write(w); }); }
            if (ProspectStats != null) { w.Key("prospectStats"); w.Map(ProspectStats, static (w, x) => { x.Write(w); }); }
            if (Retired != null) { w.Key("retired"); w.Map(Retired, static (w, x) => { x.Write(w); }); }
            w.Key("schedule"); w.List(Schedule, static (w, x) => { x.Write(w); });
            if (ScoutPool != null) { w.Key("scoutPool"); w.List(ScoutPool, static (w, x) => { x.Write(w); }); }
            if (Scouting != null) { w.Key("scouting"); w.Map(Scouting, static (w, x) => { x.Write(w); }); }
            w.Key("season"); w.Value(Season);
            w.Key("seed"); w.Value(Seed);
            w.Key("settings"); Settings.Write(w);
            w.Key("skaterStats"); w.Map(SkaterStats, static (w, x) => { x.Write(w); });
            if (SkillsCoachPool != null) { w.Key("skillsCoachPool"); w.List(SkillsCoachPool, static (w, x) => { x.Write(w); }); }
            if (StaffPool != null) { w.Key("staffPool"); w.List(StaffPool, static (w, x) => { x.Write(w); }); }
            w.Key("teams"); w.Map(Teams, static (w, x) => { x.Write(w); });
            if (Trades != null) { w.Key("trades"); w.List(Trades, static (w, x) => { x.Write(w); }); }
            w.Key("transactions"); w.List(Transactions, static (w, x) => { x.Write(w); });
            if (Waivers != null) { w.Key("waivers"); w.List(Waivers, static (w, x) => { x.Write(w); }); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class LeagueDraftClass : JsObject
    {
        public double Season;
        public List<string> Ids = new();

        public static LeagueDraftClass Read(JsReader r)
        {
            var o = new LeagueDraftClass();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "ids": o.Ids = r.List(static r => r.String()); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "season", "ids");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("ids"); w.List(Ids, static (w, x) => { w.Value(x); });
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class LeagueNewsState : JsObject
    {
        public double TxCursor;
        public JsMap<double> Streaks = new();
        public double NextId;

        public static LeagueNewsState Read(JsReader r)
        {
            var o = new LeagueNewsState();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "txCursor": o.TxCursor = r.Number(); seen |= 1UL << 0; break;
                    case "streaks": o.Streaks = r.Map(static r => r.Number()); seen |= 1UL << 1; break;
                    case "nextId": o.NextId = r.Number(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "txCursor", "streaks", "nextId");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("nextId"); w.Value(NextId);
            w.Key("streaks"); w.Map(Streaks, static (w, x) => { w.Value(x); });
            w.Key("txCursor"); w.Value(TxCursor);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class LeagueSettings : JsObject
    {
        public double GamesPerTeam;
        public double SalaryCap;
        public double SalaryFloor;
        public AdvanceMode Advance = null!;
        /// <summary>Home-ice advantage multiplier on shot-attempt rate.</summary>
        public double HomeIce;
        /// <summary>Mean overall of the league's best (roster-sized) group of players at creation. Each summer ratings are nudged back toward it so talent can't slowly inflate or deflate over decades, which would throw off the game-sim calibration.</summary>
        public double? TalentAnchor;
        /// <summary>Standard deviation of that same group at creation (keeps the star/depth spread stable).</summary>
        public double? TalentSpread;
        /// <summary>Commissioner sliders (multipliers; see sliders.ts).</summary>
        public JsMap<double>? Sim;
        /// <summary>The same anchors for skaters and goalies separately (the best 21 skaters and 2 goalies per team). Goalies are anchored on their own so the size of the goalie pool (AHL depth) can't push goaltending up or scoring down.</summary>
        public RatingAnchor? SkaterAnchor;
        public RatingAnchor? GoalieAnchor;
        /// <summary>'commissioner' = trades involving a human team wait for commissioner approval.</summary>
        public string? TradeReview;
        /// <summary>Last regular-season day on which trades are allowed (default: ~78% of the season).</summary>
        public double? TradeDeadlineDay;
        /// <summary>Rules for games managers play themselves in the desktop app (see playableRules in match.ts).</summary>
        public PartialPlayableRules? Playable;

        public static LeagueSettings Read(JsReader r)
        {
            var o = new LeagueSettings();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "gamesPerTeam": o.GamesPerTeam = r.Number(); seen |= 1UL << 0; break;
                    case "salaryCap": o.SalaryCap = r.Number(); seen |= 1UL << 1; break;
                    case "salaryFloor": o.SalaryFloor = r.Number(); seen |= 1UL << 2; break;
                    case "advance": o.Advance = AdvanceMode.Read(r); seen |= 1UL << 3; break;
                    case "homeIce": o.HomeIce = r.Number(); seen |= 1UL << 4; break;
                    case "talentAnchor": if (r.Null()) r.Note("null"); else o.TalentAnchor = r.Number(); break;
                    case "talentSpread": if (r.Null()) r.Note("null"); else o.TalentSpread = r.Number(); break;
                    case "sim": if (r.Null()) r.Note("null"); else o.Sim = r.Map(static r => r.Number()); break;
                    case "skaterAnchor": if (r.Null()) r.Note("null"); else o.SkaterAnchor = RatingAnchor.Read(r); break;
                    case "goalieAnchor": if (r.Null()) r.Note("null"); else o.GoalieAnchor = RatingAnchor.Read(r); break;
                    case "tradeReview": if (r.Null()) r.Note("null"); else o.TradeReview = r.String(); break;
                    case "tradeDeadlineDay": if (r.Null()) r.Note("null"); else o.TradeDeadlineDay = r.Number(); break;
                    case "playable": if (r.Null()) r.Note("null"); else o.Playable = PartialPlayableRules.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "gamesPerTeam", "salaryCap", "salaryFloor", "advance", "homeIce");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("advance"); Advance.Write(w);
            w.Key("gamesPerTeam"); w.Value(GamesPerTeam);
            if (GoalieAnchor != null) { w.Key("goalieAnchor"); GoalieAnchor.Write(w); }
            w.Key("homeIce"); w.Value(HomeIce);
            if (Playable != null) { w.Key("playable"); Playable.Write(w); }
            w.Key("salaryCap"); w.Value(SalaryCap);
            w.Key("salaryFloor"); w.Value(SalaryFloor);
            if (Sim != null) { w.Key("sim"); w.Map(Sim, static (w, x) => { w.Value(x); }); }
            if (SkaterAnchor != null) { w.Key("skaterAnchor"); SkaterAnchor.Write(w); }
            if (TalentAnchor != null) { w.Key("talentAnchor"); w.Value(TalentAnchor.Value); }
            if (TalentSpread != null) { w.Key("talentSpread"); w.Value(TalentSpread.Value); }
            if (TradeDeadlineDay != null) { w.Key("tradeDeadlineDay"); w.Value(TradeDeadlineDay.Value); }
            if (TradeReview != null) { w.Key("tradeReview"); w.Value(TradeReview); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class LinePin : JsObject
    {
        public string? Slot;
        /// <summary>Forwards: the position to play.</summary>
        public string? Pos;

        public static LinePin Read(JsReader r)
        {
            var o = new LinePin();
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "slot": if (r.Null()) r.Note("null"); else o.Slot = r.String(); break;
                    case "pos": if (r.Null()) r.Note("null"); else o.Pos = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Pos != null) { w.Key("pos"); w.Value(Pos); }
            if (Slot != null) { w.Key("slot"); w.Value(Slot); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Lines : JsObject
    {
        /// <summary>4 forward lines: [LW, C, RW].</summary>
        public List<List<string>> Forwards = new();
        /// <summary>3 defense pairs.</summary>
        public List<List<string>> Defense = new();
        /// <summary>[starter, backup]</summary>
        public List<string> Goalies = new();
        /// <summary>Power-play units: 5 skaters each.</summary>
        public List<List<string>> Pp = new();
        /// <summary>Penalty-kill units: 4 skaters each (2F, 2D).</summary>
        public List<List<string>> Pk = new();
        /// <summary>4-on-4 units: [F, F, D, D]. (Optional fields: older saves are completed on first use.)</summary>
        public List<List<string>>? FourOnFour;
        /// <summary>3-on-3 (overtime) units: [F, F, D].</summary>
        public List<List<string>>? ThreeOnThree;
        /// <summary>4-on-3 power play: [half wall, flank, bumper, point].</summary>
        public List<string>? Pp4;
        /// <summary>3-man penalty kill (5-on-3, 4-on-3): [F, D, D].</summary>
        public List<string>? Pk3;
        /// <summary>Extra attacker when the goalie is pulled: 6 skaters.</summary>
        public List<string>? ExtraAttacker;
        /// <summary>Shootout order (first five shooters).</summary>
        public List<string>? Shootout;

        public static Lines Read(JsReader r)
        {
            var o = new Lines();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "forwards": o.Forwards = r.List(static r => r.List(static r => r.String())); seen |= 1UL << 0; break;
                    case "defense": o.Defense = r.List(static r => r.List(static r => r.String())); seen |= 1UL << 1; break;
                    case "goalies": o.Goalies = r.List(static r => r.String()); seen |= 1UL << 2; break;
                    case "pp": o.Pp = r.List(static r => r.List(static r => r.String())); seen |= 1UL << 3; break;
                    case "pk": o.Pk = r.List(static r => r.List(static r => r.String())); seen |= 1UL << 4; break;
                    case "fourOnFour": if (r.Null()) r.Note("null"); else o.FourOnFour = r.List(static r => r.List(static r => r.String())); break;
                    case "threeOnThree": if (r.Null()) r.Note("null"); else o.ThreeOnThree = r.List(static r => r.List(static r => r.String())); break;
                    case "pp4": if (r.Null()) r.Note("null"); else o.Pp4 = r.List(static r => r.String()); break;
                    case "pk3": if (r.Null()) r.Note("null"); else o.Pk3 = r.List(static r => r.String()); break;
                    case "extraAttacker": if (r.Null()) r.Note("null"); else o.ExtraAttacker = r.List(static r => r.String()); break;
                    case "shootout": if (r.Null()) r.Note("null"); else o.Shootout = r.List(static r => r.String()); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "forwards", "defense", "goalies", "pp", "pk");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("defense"); w.List(Defense, static (w, x) => { w.List(x, static (w, x) => { w.Value(x); }); });
            if (ExtraAttacker != null) { w.Key("extraAttacker"); w.List(ExtraAttacker, static (w, x) => { w.Value(x); }); }
            w.Key("forwards"); w.List(Forwards, static (w, x) => { w.List(x, static (w, x) => { w.Value(x); }); });
            if (FourOnFour != null) { w.Key("fourOnFour"); w.List(FourOnFour, static (w, x) => { w.List(x, static (w, x) => { w.Value(x); }); }); }
            w.Key("goalies"); w.List(Goalies, static (w, x) => { w.Value(x); });
            w.Key("pk"); w.List(Pk, static (w, x) => { w.List(x, static (w, x) => { w.Value(x); }); });
            if (Pk3 != null) { w.Key("pk3"); w.List(Pk3, static (w, x) => { w.Value(x); }); }
            w.Key("pp"); w.List(Pp, static (w, x) => { w.List(x, static (w, x) => { w.Value(x); }); });
            if (Pp4 != null) { w.Key("pp4"); w.List(Pp4, static (w, x) => { w.Value(x); }); }
            if (Shootout != null) { w.Key("shootout"); w.List(Shootout, static (w, x) => { w.Value(x); }); }
            if (ThreeOnThree != null) { w.Key("threeOnThree"); w.List(ThreeOnThree, static (w, x) => { w.List(x, static (w, x) => { w.Value(x); }); }); }
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A prospect's season in junior or the AHL. Goalie fields only for goalies.</summary>
    public sealed partial class MinorLine : JsObject
    {
        public string League = "";
        /// <summary>Club within that league (e.g. "Kingston" in the OHL, or the AHL affiliate).</summary>
        public string? Team;
        public double Gp;
        public double G;
        public double A;
        public double Pim;
        public double Pm;
        public double? W;
        public double? L;
        public double? Sa;
        public double? Ga;
        public double? So;

        public static MinorLine Read(JsReader r)
        {
            var o = new MinorLine();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "league": o.League = r.String(); seen |= 1UL << 0; break;
                    case "team": if (r.Null()) r.Note("null"); else o.Team = r.String(); break;
                    case "gp": o.Gp = r.Number(); seen |= 1UL << 1; break;
                    case "g": o.G = r.Number(); seen |= 1UL << 2; break;
                    case "a": o.A = r.Number(); seen |= 1UL << 3; break;
                    case "pim": o.Pim = r.Number(); seen |= 1UL << 4; break;
                    case "pm": o.Pm = r.Number(); seen |= 1UL << 5; break;
                    case "w": if (r.Null()) r.Note("null"); else o.W = r.Number(); break;
                    case "l": if (r.Null()) r.Note("null"); else o.L = r.Number(); break;
                    case "sa": if (r.Null()) r.Note("null"); else o.Sa = r.Number(); break;
                    case "ga": if (r.Null()) r.Note("null"); else o.Ga = r.Number(); break;
                    case "so": if (r.Null()) r.Note("null"); else o.So = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "league", "gp", "g", "a", "pim", "pm");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("a"); w.Value(A);
            w.Key("g"); w.Value(G);
            if (Ga != null) { w.Key("ga"); w.Value(Ga.Value); }
            w.Key("gp"); w.Value(Gp);
            if (L != null) { w.Key("l"); w.Value(L.Value); }
            w.Key("league"); w.Value(League);
            w.Key("pim"); w.Value(Pim);
            w.Key("pm"); w.Value(Pm);
            if (Sa != null) { w.Key("sa"); w.Value(Sa.Value); }
            if (So != null) { w.Key("so"); w.Value(So.Value); }
            if (Team != null) { w.Key("team"); w.Value(Team); }
            if (W != null) { w.Key("w"); w.Value(W.Value); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class NegotiationState : JsObject
    {
        public double Season;
        public string TeamId = "";
        public double Attempts;
        /// <summary>Raised by insulting offers.</summary>
        public double Annoyance;

        public static NegotiationState Read(JsReader r)
        {
            var o = new NegotiationState();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 1; break;
                    case "attempts": o.Attempts = r.Number(); seen |= 1UL << 2; break;
                    case "annoyance": o.Annoyance = r.Number(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "season", "teamId", "attempts", "annoyance");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("annoyance"); w.Value(Annoyance);
            w.Key("attempts"); w.Value(Attempts);
            w.Key("season"); w.Value(Season);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class NewsItem : JsObject
    {
        public double Id;
        public double Season;
        public double Day;
        public string Kind = "";
        public string Headline = "";
        public List<string> TeamIds = new();
        public List<string> PlayerIds = new();

        public static NewsItem Read(JsReader r)
        {
            var o = new NewsItem();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.Number(); seen |= 1UL << 0; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 1; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 2; break;
                    case "kind": o.Kind = r.String(); seen |= 1UL << 3; break;
                    case "headline": o.Headline = r.String(); seen |= 1UL << 4; break;
                    case "teamIds": o.TeamIds = r.List(static r => r.String()); seen |= 1UL << 5; break;
                    case "playerIds": o.PlayerIds = r.List(static r => r.String()); seen |= 1UL << 6; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 7) - 1) r.Missing(seen, "id", "season", "day", "kind", "headline", "teamIds", "playerIds");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            w.Key("headline"); w.Value(Headline);
            w.Key("id"); w.Value(Id);
            w.Key("kind"); w.Value(Kind);
            w.Key("playerIds"); w.List(PlayerIds, static (w, x) => { w.Value(x); });
            w.Key("season"); w.Value(Season);
            w.Key("teamIds"); w.List(TeamIds, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class OfferResponse : JsObject
    {
        public string TeamId = "";
        public ContractOffer Offer = null!;
        /// <summary>Re-sign day the answer arrived.</summary>
        public double Day;
        public string Result = "";
        public ContractOffer? Counter;
        public string Message = "";

        public static OfferResponse Read(JsReader r)
        {
            var o = new OfferResponse();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 0; break;
                    case "offer": o.Offer = ContractOffer.Read(r); seen |= 1UL << 1; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 2; break;
                    case "result": o.Result = r.String(); seen |= 1UL << 3; break;
                    case "counter": if (r.Null()) r.Note("null"); else o.Counter = ContractOffer.Read(r); break;
                    case "message": o.Message = r.String(); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "teamId", "offer", "day", "result", "message");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Counter != null) { w.Key("counter"); Counter.Write(w); }
            w.Key("day"); w.Value(Day);
            w.Key("message"); w.Value(Message);
            w.Key("offer"); Offer.Write(w);
            w.Key("result"); w.Value(Result);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class OfferSheet : JsObject
    {
        public string FromTeam = "";
        public ContractOffer Offer = null!;
        /// <summary>Draft picks (keys) the original team receives if it doesn't match.</summary>
        public List<string> Compensation = new();
        /// <summary>The original team's decision; undecided sheets are settled at the next advance.</summary>
        public string? Decision;
        public double Round;

        public static OfferSheet Read(JsReader r)
        {
            var o = new OfferSheet();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "fromTeam": o.FromTeam = r.String(); seen |= 1UL << 0; break;
                    case "offer": o.Offer = ContractOffer.Read(r); seen |= 1UL << 1; break;
                    case "compensation": o.Compensation = r.List(static r => r.String()); seen |= 1UL << 2; break;
                    case "decision": if (r.Null()) r.Note("null"); else o.Decision = r.String(); break;
                    case "round": o.Round = r.Number(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "fromTeam", "offer", "compensation", "round");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("compensation"); w.List(Compensation, static (w, x) => { w.Value(x); });
            if (Decision != null) { w.Key("decision"); w.Value(Decision); }
            w.Key("fromTeam"); w.Value(FromTeam);
            w.Key("offer"); Offer.Write(w);
            w.Key("round"); w.Value(Round);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class OffseasonState : JsObject
    {
        /// <summary>The season that just ended.</summary>
        public double Season;
        public string Stage = "";
        public DraftState Draft = null!;
        /// <summary>Players whose contracts end this summer, with what they're asking for.</summary>
        public JsMap<ContractOffer> Expiring = new();
        /// <summary>Explicit human decisions on expiring players: false = let him go. (Deals live on player.extension.)</summary>
        public JsMap<bool> Resign = new();
        /// <summary>RFAs whose team extended a qualifying offer (keeps his rights on a 1-year deal).</summary>
        public JsMap<bool>? Qualified;
        /// <summary>Old saves: free agency ran in three bidding rounds (now days; see faDay).</summary>
        public double? FaRound;
        /// <summary>Free agency day (1-based, up to FA_DAYS).</summary>
        public double? FaDay;
        /// <summary>Sealed offers by team. They stand until the player decides (or the team withdraws).</summary>
        public JsMap<JsMap<ContractOffer>>? Bids;
        /// <summary>The day each free agent with offers on the table will decide (he listens 3–5 days from the first offer).</summary>
        public JsMap<double>? FaClock;
        /// <summary>How many times each free agent has turned down every offer (he lowers his sights each time).</summary>
        public JsMap<double>? FaHoldouts;
        public List<FaResult>? FaLog;
        /// <summary>Free agents who turned down every offer they had.</summary>
        public List<FaHoldout>? FaHoldoutLog;
        /// <summary>Asking prices for this summer's free agents.</summary>
        public JsMap<ContractOffer> FreeAgentAsks = new();
        /// <summary>Each human team's ranked draft list, used when they're auto-picked for.</summary>
        public JsMap<List<string>>? DraftLists;
        /// <summary>Rating changes from this summer's development: [before, after].</summary>
        public JsMap<(double, double)> Development = new();
        /// <summary>How the season just played went for each qualified player: [standard deviations vs. expectation, overall points it added, and (skaters) each part's standing in the order of performance.ts's parts].</summary>
        public JsMap<(double, double, List<double?>?)>? Performance;
        /// <summary>Qualified RFAs without a deal: offer sheets during free agency, then arbitration.</summary>
        public JsMap<RfaCase>? Rfa;
        /// <summary>Offer sheets tendered this bidding round, by offering team.</summary>
        public JsMap<JsMap<ContractOffer>>? Sheets;
        /// <summary>Day of the re-signing week (1–7); free agency opens after day 7.</summary>
        public double? ResignDay;
        /// <summary>Offers to expiring players, answered on the next day.</summary>
        public JsMap<PendingOffer>? PendingOffers;
        /// <summary>The latest answer from each player a team made an offer to.</summary>
        public JsMap<OfferResponse>? Responses;
        /// <summary>Expiring players AI teams have already decided on this week.</summary>
        public JsMap<bool>? AiDecided;

        public static OffseasonState Read(JsReader r)
        {
            var o = new OffseasonState();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "stage": o.Stage = r.String(); seen |= 1UL << 1; break;
                    case "draft": o.Draft = DraftState.Read(r); seen |= 1UL << 2; break;
                    case "expiring": o.Expiring = r.Map(static r => ContractOffer.Read(r)); seen |= 1UL << 3; break;
                    case "resign": o.Resign = r.Map(static r => r.Bool()); seen |= 1UL << 4; break;
                    case "qualified": if (r.Null()) r.Note("null"); else o.Qualified = r.Map(static r => r.Bool()); break;
                    case "faRound": if (r.Null()) r.Note("null"); else o.FaRound = r.Number(); break;
                    case "faDay": if (r.Null()) r.Note("null"); else o.FaDay = r.Number(); break;
                    case "bids": if (r.Null()) r.Note("null"); else o.Bids = r.Map(static r => r.Map(static r => ContractOffer.Read(r))); break;
                    case "faClock": if (r.Null()) r.Note("null"); else o.FaClock = r.Map(static r => r.Number()); break;
                    case "faHoldouts": if (r.Null()) r.Note("null"); else o.FaHoldouts = r.Map(static r => r.Number()); break;
                    case "faLog": if (r.Null()) r.Note("null"); else o.FaLog = r.List(static r => FaResult.Read(r)); break;
                    case "faHoldoutLog": if (r.Null()) r.Note("null"); else o.FaHoldoutLog = r.List(static r => FaHoldout.Read(r)); break;
                    case "freeAgentAsks": o.FreeAgentAsks = r.Map(static r => ContractOffer.Read(r)); seen |= 1UL << 5; break;
                    case "draftLists": if (r.Null()) r.Note("null"); else o.DraftLists = r.Map(static r => r.List(static r => r.String())); break;
                    case "development": o.Development = r.Map(static r => Tuples.ReadNumberNumber(r)); seen |= 1UL << 6; break;
                    case "performance": if (r.Null()) r.Note("null"); else o.Performance = r.Map(static r => Tuples.ReadNumberNumberList(r)); break;
                    case "rfa": if (r.Null()) r.Note("null"); else o.Rfa = r.Map(static r => RfaCase.Read(r)); break;
                    case "sheets": if (r.Null()) r.Note("null"); else o.Sheets = r.Map(static r => r.Map(static r => ContractOffer.Read(r))); break;
                    case "resignDay": if (r.Null()) r.Note("null"); else o.ResignDay = r.Number(); break;
                    case "pendingOffers": if (r.Null()) r.Note("null"); else o.PendingOffers = r.Map(static r => PendingOffer.Read(r)); break;
                    case "responses": if (r.Null()) r.Note("null"); else o.Responses = r.Map(static r => OfferResponse.Read(r)); break;
                    case "aiDecided": if (r.Null()) r.Note("null"); else o.AiDecided = r.Map(static r => r.Bool()); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 7) - 1) r.Missing(seen, "season", "stage", "draft", "expiring", "resign", "freeAgentAsks", "development");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (AiDecided != null) { w.Key("aiDecided"); w.Map(AiDecided, static (w, x) => { w.Value(x); }); }
            if (Bids != null) { w.Key("bids"); w.Map(Bids, static (w, x) => { w.Map(x, static (w, x) => { x.Write(w); }); }); }
            w.Key("development"); w.Map(Development, static (w, x) => { Tuples.WriteNumberNumber(w, x); });
            w.Key("draft"); Draft.Write(w);
            if (DraftLists != null) { w.Key("draftLists"); w.Map(DraftLists, static (w, x) => { w.List(x, static (w, x) => { w.Value(x); }); }); }
            w.Key("expiring"); w.Map(Expiring, static (w, x) => { x.Write(w); });
            if (FaClock != null) { w.Key("faClock"); w.Map(FaClock, static (w, x) => { w.Value(x); }); }
            if (FaDay != null) { w.Key("faDay"); w.Value(FaDay.Value); }
            if (FaHoldoutLog != null) { w.Key("faHoldoutLog"); w.List(FaHoldoutLog, static (w, x) => { x.Write(w); }); }
            if (FaHoldouts != null) { w.Key("faHoldouts"); w.Map(FaHoldouts, static (w, x) => { w.Value(x); }); }
            if (FaLog != null) { w.Key("faLog"); w.List(FaLog, static (w, x) => { x.Write(w); }); }
            if (FaRound != null) { w.Key("faRound"); w.Value(FaRound.Value); }
            w.Key("freeAgentAsks"); w.Map(FreeAgentAsks, static (w, x) => { x.Write(w); });
            if (PendingOffers != null) { w.Key("pendingOffers"); w.Map(PendingOffers, static (w, x) => { x.Write(w); }); }
            if (Performance != null) { w.Key("performance"); w.Map(Performance, static (w, x) => { Tuples.WriteNumberNumberList(w, x); }); }
            if (Qualified != null) { w.Key("qualified"); w.Map(Qualified, static (w, x) => { w.Value(x); }); }
            w.Key("resign"); w.Map(Resign, static (w, x) => { w.Value(x); });
            if (ResignDay != null) { w.Key("resignDay"); w.Value(ResignDay.Value); }
            if (Responses != null) { w.Key("responses"); w.Map(Responses, static (w, x) => { x.Write(w); }); }
            if (Rfa != null) { w.Key("rfa"); w.Map(Rfa, static (w, x) => { x.Write(w); }); }
            w.Key("season"); w.Value(Season);
            if (Sheets != null) { w.Key("sheets"); w.Map(Sheets, static (w, x) => { w.Map(x, static (w, x) => { x.Write(w); }); }); }
            w.Key("stage"); w.Value(Stage);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class OwnerState : JsObject
    {
        public string Goal = "";
        /// <summary>0 … 100.</summary>
        public double Confidence;
        public string? LastReview;

        public static OwnerState Read(JsReader r)
        {
            var o = new OwnerState();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "goal": o.Goal = r.String(); seen |= 1UL << 0; break;
                    case "confidence": o.Confidence = r.Number(); seen |= 1UL << 1; break;
                    case "lastReview": o.LastReview = r.Null() ? null : r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "goal", "confidence", "lastReview");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("confidence"); w.Value(Confidence);
            w.Key("goal"); w.Value(Goal);
            w.Key("lastReview"); if (LastReview == null) w.Null(); else w.Value(LastReview);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>The commissioner's rules for games managers play themselves.</summary>
    public sealed partial class PartialPlayableRules : JsObject
    {
        public bool? On;
        /// <summary>The easiest level a league game may be played on.</summary>
        public string? MinDifficulty;
        /// <summary>The shortest periods, in minutes. A short game has fewer goals and shots than a simmed one.</summary>
        public double? MinMinutes;
        /// <summary>How long the league waits for a game being played before it can sim it instead.</summary>
        public double? Hours;
        /// <summary>May a manager play against another manager's team (which the AI then plays)?</summary>
        public bool? VersusManagers;

        public static PartialPlayableRules Read(JsReader r)
        {
            var o = new PartialPlayableRules();
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "on": if (r.Null()) r.Note("null"); else o.On = r.Bool(); break;
                    case "minDifficulty": if (r.Null()) r.Note("null"); else o.MinDifficulty = r.String(); break;
                    case "minMinutes": if (r.Null()) r.Note("null"); else o.MinMinutes = r.Number(); break;
                    case "hours": if (r.Null()) r.Note("null"); else o.Hours = r.Number(); break;
                    case "versusManagers": if (r.Null()) r.Note("null"); else o.VersusManagers = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Hours != null) { w.Key("hours"); w.Value(Hours.Value); }
            if (MinDifficulty != null) { w.Key("minDifficulty"); w.Value(MinDifficulty); }
            if (MinMinutes != null) { w.Key("minMinutes"); w.Value(MinMinutes.Value); }
            if (On != null) { w.Key("on"); w.Value(On.Value); }
            if (VersusManagers != null) { w.Key("versusManagers"); w.Value(VersusManagers.Value); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PastInjury : JsObject
    {
        public double Season;
        public double Day;
        public string Type = "";
        public string Severity = "";
        public double Days;

        public static PastInjury Read(JsReader r)
        {
            var o = new PastInjury();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    case "type": o.Type = r.String(); seen |= 1UL << 2; break;
                    case "severity": o.Severity = r.String(); seen |= 1UL << 3; break;
                    case "days": o.Days = r.Number(); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "season", "day", "type", "severity", "days");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            w.Key("days"); w.Value(Days);
            w.Key("season"); w.Value(Season);
            w.Key("severity"); w.Value(Severity);
            w.Key("type"); w.Value(Type);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PenaltyEvent : JsObject
    {
        public double Period;
        public double Time;
        public string TeamId = "";
        public string PlayerId = "";
        public double Minutes;
        public string Infraction = "";

        public static PenaltyEvent Read(JsReader r)
        {
            var o = new PenaltyEvent();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "period": o.Period = r.Number(); seen |= 1UL << 0; break;
                    case "time": o.Time = r.Number(); seen |= 1UL << 1; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 2; break;
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 3; break;
                    case "minutes": o.Minutes = r.Number(); seen |= 1UL << 4; break;
                    case "infraction": o.Infraction = r.String(); seen |= 1UL << 5; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "period", "time", "teamId", "playerId", "minutes", "infraction");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("infraction"); w.Value(Infraction);
            w.Key("minutes"); w.Value(Minutes);
            w.Key("period"); w.Value(Period);
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("teamId"); w.Value(TeamId);
            w.Key("time"); w.Value(Time);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PendingOffer : JsObject
    {
        public string TeamId = "";
        public ContractOffer Offer = null!;
        /// <summary>Offseason step (re-sign day) when it was made.</summary>
        public double MadeOn;
        /// <summary>He asked for an extra day to think it over.</summary>
        public bool? Delayed;

        public static PendingOffer Read(JsReader r)
        {
            var o = new PendingOffer();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 0; break;
                    case "offer": o.Offer = ContractOffer.Read(r); seen |= 1UL << 1; break;
                    case "madeOn": o.MadeOn = r.Number(); seen |= 1UL << 2; break;
                    case "delayed": if (r.Null()) r.Note("null"); else o.Delayed = r.Bool(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "teamId", "offer", "madeOn");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Delayed != null) { w.Key("delayed"); w.Value(Delayed.Value); }
            w.Key("madeOn"); w.Value(MadeOn);
            w.Key("offer"); Offer.Write(w);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>One play in a game's play-by-play (recorded only when a game is simcast).</summary>
    public sealed partial class PlayEvent : JsObject
    {
        /// <summary>Seconds since the opening faceoff.</summary>
        public double T;
        public double Period;
        /// <summary>Seconds into the period.</summary>
        public double Clock;
        public string Type = "";
        public string? Side;
        public string? Player;
        /// <summary>The goalie who saved it, the blocker, the player hit, the other fighter, a new goalie.</summary>
        public string? Other;
        public List<string>? Assists;
        public string? Strength;
        public bool? Rebound;
        /// <summary>Where the shot was taken, in feet from center ice (x toward the far goal, y across).</summary>
        public double? X;
        public double? Y;
        public string? Text;
        public double HomeScore;
        public double AwayScore;
        public double HomeShots;
        public double AwayShots;
        /// <summary>Penalty time left (seconds) for each player in the box, when anyone is.</summary>
        public PlayEventBox? Box;
        /// <summary>A team playing with its goalie pulled.</summary>
        public string? Pulled;

        public static PlayEvent Read(JsReader r)
        {
            var o = new PlayEvent();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "t": o.T = r.Number(); seen |= 1UL << 0; break;
                    case "period": o.Period = r.Number(); seen |= 1UL << 1; break;
                    case "clock": o.Clock = r.Number(); seen |= 1UL << 2; break;
                    case "type": o.Type = r.String(); seen |= 1UL << 3; break;
                    case "side": o.Side = r.Null() ? null : r.String(); seen |= 1UL << 4; break;
                    case "player": if (r.Null()) r.Note("null"); else o.Player = r.String(); break;
                    case "other": if (r.Null()) r.Note("null"); else o.Other = r.String(); break;
                    case "assists": if (r.Null()) r.Note("null"); else o.Assists = r.List(static r => r.String()); break;
                    case "strength": if (r.Null()) r.Note("null"); else o.Strength = r.String(); break;
                    case "rebound": if (r.Null()) r.Note("null"); else o.Rebound = r.Bool(); break;
                    case "x": if (r.Null()) r.Note("null"); else o.X = r.Number(); break;
                    case "y": if (r.Null()) r.Note("null"); else o.Y = r.Number(); break;
                    case "text": if (r.Null()) r.Note("null"); else o.Text = r.String(); break;
                    case "homeScore": o.HomeScore = r.Number(); seen |= 1UL << 5; break;
                    case "awayScore": o.AwayScore = r.Number(); seen |= 1UL << 6; break;
                    case "homeShots": o.HomeShots = r.Number(); seen |= 1UL << 7; break;
                    case "awayShots": o.AwayShots = r.Number(); seen |= 1UL << 8; break;
                    case "box": if (r.Null()) r.Note("null"); else o.Box = PlayEventBox.Read(r); break;
                    case "pulled": if (r.Null()) r.Note("null"); else o.Pulled = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 9) - 1) r.Missing(seen, "t", "period", "clock", "type", "side", "homeScore", "awayScore", "homeShots", "awayShots");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Assists != null) { w.Key("assists"); w.List(Assists, static (w, x) => { w.Value(x); }); }
            w.Key("awayScore"); w.Value(AwayScore);
            w.Key("awayShots"); w.Value(AwayShots);
            if (Box != null) { w.Key("box"); Box.Write(w); }
            w.Key("clock"); w.Value(Clock);
            w.Key("homeScore"); w.Value(HomeScore);
            w.Key("homeShots"); w.Value(HomeShots);
            if (Other != null) { w.Key("other"); w.Value(Other); }
            w.Key("period"); w.Value(Period);
            if (Player != null) { w.Key("player"); w.Value(Player); }
            if (Pulled != null) { w.Key("pulled"); w.Value(Pulled); }
            if (Rebound != null) { w.Key("rebound"); w.Value(Rebound.Value); }
            w.Key("side"); if (Side == null) w.Null(); else w.Value(Side);
            if (Strength != null) { w.Key("strength"); w.Value(Strength); }
            w.Key("t"); w.Value(T);
            if (Text != null) { w.Key("text"); w.Value(Text); }
            w.Key("type"); w.Value(Type);
            if (X != null) { w.Key("x"); w.Value(X.Value); }
            if (Y != null) { w.Key("y"); w.Value(Y.Value); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PlayEventBox : JsObject
    {
        public List<double> Home = new();
        public List<double> Away = new();

        public static PlayEventBox Read(JsReader r)
        {
            var o = new PlayEventBox();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "home": o.Home = r.List(static r => r.Number()); seen |= 1UL << 0; break;
                    case "away": o.Away = r.List(static r => r.Number()); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "home", "away");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("away"); w.List(Away, static (w, x) => { w.Value(x); });
            w.Key("home"); w.List(Home, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Player : JsObject
    {
        public string Id = "";
        public string FirstName = "";
        public string LastName = "";
        public string Pos = "";
        /// <summary>Other positions he can play (skaters). Worked out once for older saves.</summary>
        public List<string>? AltPos;
        public string Shoots = "";
        public double BirthYear;
        public string Nationality = "";
        public string Archetype = "";
        public string? TeamId;
        public SkaterRatings? Skater;
        public GoalieRatings? Goalie;
        public HiddenTraits Hidden = null!;
        public Contract? Contract;
        public Injury? Injury;
        /// <summary>Team holding this player's rights while he develops outside the NHL roster.</summary>
        public string? ProspectOf;
        /// <summary>A new deal agreed in advance (extension or re-signing); replaces his contract when it expires.</summary>
        public ContractOffer? Extension;
        /// <summary>How the player entered the league, if through the draft.</summary>
        public DraftedAs? Draft;
        /// <summary>Draft year while he's an eligible, undrafted prospect.</summary>
        public double? DraftClass;
        /// <summary>Where he plays outside the NHL this season (junior, college, Europe, AHL).</summary>
        public PlayerMinorTeam? MinorTeam;
        /// <summary>Natural development during the current regular season (see development.ts): his overall when it began, how many overall points have arrived since, and the fraction of a rating point still owed.</summary>
        public PlayerDevSeason? DevSeason;
        /// <summary>Every injury he has had in a game since this was first recorded, oldest first.</summary>
        public List<PastInjury>? InjuryLog;
        /// <summary>Signed but assigned to the team's AHL affiliate (farm team).</summary>
        public bool? Farm;
        /// <summary>On waivers (off the active roster until he's claimed or clears).</summary>
        public bool? OnWaivers;
        /// <summary>Last recalled from the farm (recent recalls go back down without waivers).</summary>
        public PlayerRecalledOn? RecalledOn;
        /// <summary>Called up to cover for an injury (goes back down when the regulars return, for auto-managed lineups).</summary>
        public bool? InjuryCallUp;
        /// <summary>What he looks like, as the 3D game writes it, if somebody chose; otherwise it follows from who he is.</summary>
        public string? Look;
        /// <summary>Waiting to be picked in a new league's fantasy draft.</summary>
        public bool? InFantasyPool;
        /// <summary>Height in inches and weight in pounds (derived from his frame when missing; see body.ts).</summary>
        public double? Height;
        public double? Weight;
        /// <summary>How much he gets out of coaching, 1–99 (derived from his id when missing; see skills.ts).</summary>
        public double? Coachability;
        /// <summary>Points added to situational skills by skills coaches.</summary>
        public JsMap<double>? RoleTraining;
        /// <summary>Fractional progress toward the next point, by skill.</summary>
        public JsMap<double>? TrainingProgress;
        /// <summary>Points gained from coaching this season, by skill.</summary>
        public PlayerTrainingLog? TrainingLog;
        /// <summary>Rare badges (see traits.ts), by tier 1–4. Re-checked each season.</summary>
        public JsMap<double>? Traits;
        /// <summary>Season his traits were last worked out.</summary>
        public double? TraitsSeason;

        public static Player Read(JsReader r)
        {
            var o = new Player();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "firstName": o.FirstName = r.String(); seen |= 1UL << 1; break;
                    case "lastName": o.LastName = r.String(); seen |= 1UL << 2; break;
                    case "pos": o.Pos = r.String(); seen |= 1UL << 3; break;
                    case "altPos": if (r.Null()) r.Note("null"); else o.AltPos = r.List(static r => r.String()); break;
                    case "shoots": o.Shoots = r.String(); seen |= 1UL << 4; break;
                    case "birthYear": o.BirthYear = r.Number(); seen |= 1UL << 5; break;
                    case "nationality": o.Nationality = r.String(); seen |= 1UL << 6; break;
                    case "archetype": o.Archetype = r.String(); seen |= 1UL << 7; break;
                    case "teamId": o.TeamId = r.Null() ? null : r.String(); seen |= 1UL << 8; break;
                    case "skater": if (r.Null()) r.Note("null"); else o.Skater = SkaterRatings.Read(r); break;
                    case "goalie": if (r.Null()) r.Note("null"); else o.Goalie = GoalieRatings.Read(r); break;
                    case "hidden": o.Hidden = HiddenTraits.Read(r); seen |= 1UL << 9; break;
                    case "contract": o.Contract = r.Null() ? null : Contract.Read(r); seen |= 1UL << 10; break;
                    case "injury": o.Injury = r.Null() ? null : Injury.Read(r); seen |= 1UL << 11; break;
                    case "prospectOf": if (r.Null()) r.Note("null"); else o.ProspectOf = r.String(); break;
                    case "extension": if (r.Null()) r.Note("null"); else o.Extension = ContractOffer.Read(r); break;
                    case "draft": if (r.Null()) r.Note("null"); else o.Draft = DraftedAs.Read(r); break;
                    case "draftClass": if (r.Null()) r.Note("null"); else o.DraftClass = r.Number(); break;
                    case "minorTeam": if (r.Null()) r.Note("null"); else o.MinorTeam = PlayerMinorTeam.Read(r); break;
                    case "devSeason": if (r.Null()) r.Note("null"); else o.DevSeason = PlayerDevSeason.Read(r); break;
                    case "injuryLog": if (r.Null()) r.Note("null"); else o.InjuryLog = r.List(static r => PastInjury.Read(r)); break;
                    case "farm": if (r.Null()) r.Note("null"); else o.Farm = r.Bool(); break;
                    case "onWaivers": if (r.Null()) r.Note("null"); else o.OnWaivers = r.Bool(); break;
                    case "recalledOn": if (r.Null()) r.Note("null"); else o.RecalledOn = PlayerRecalledOn.Read(r); break;
                    case "injuryCallUp": if (r.Null()) r.Note("null"); else o.InjuryCallUp = r.Bool(); break;
                    case "look": if (r.Null()) r.Note("null"); else o.Look = r.String(); break;
                    case "inFantasyPool": if (r.Null()) r.Note("null"); else o.InFantasyPool = r.Bool(); break;
                    case "height": if (r.Null()) r.Note("null"); else o.Height = r.Number(); break;
                    case "weight": if (r.Null()) r.Note("null"); else o.Weight = r.Number(); break;
                    case "coachability": if (r.Null()) r.Note("null"); else o.Coachability = r.Number(); break;
                    case "roleTraining": if (r.Null()) r.Note("null"); else o.RoleTraining = r.Map(static r => r.Number()); break;
                    case "trainingProgress": if (r.Null()) r.Note("null"); else o.TrainingProgress = r.Map(static r => r.Number()); break;
                    case "trainingLog": if (r.Null()) r.Note("null"); else o.TrainingLog = PlayerTrainingLog.Read(r); break;
                    case "traits": if (r.Null()) r.Note("null"); else o.Traits = r.Map(static r => r.Number()); break;
                    case "traitsSeason": if (r.Null()) r.Note("null"); else o.TraitsSeason = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 12) - 1) r.Missing(seen, "id", "firstName", "lastName", "pos", "shoots", "birthYear", "nationality", "archetype", "teamId", "hidden", "contract", "injury");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (AltPos != null) { w.Key("altPos"); w.List(AltPos, static (w, x) => { w.Value(x); }); }
            w.Key("archetype"); w.Value(Archetype);
            w.Key("birthYear"); w.Value(BirthYear);
            if (Coachability != null) { w.Key("coachability"); w.Value(Coachability.Value); }
            w.Key("contract"); if (Contract == null) w.Null(); else Contract.Write(w);
            if (DevSeason != null) { w.Key("devSeason"); DevSeason.Write(w); }
            if (Draft != null) { w.Key("draft"); Draft.Write(w); }
            if (DraftClass != null) { w.Key("draftClass"); w.Value(DraftClass.Value); }
            if (Extension != null) { w.Key("extension"); Extension.Write(w); }
            if (Farm != null) { w.Key("farm"); w.Value(Farm.Value); }
            w.Key("firstName"); w.Value(FirstName);
            if (Goalie != null) { w.Key("goalie"); Goalie.Write(w); }
            if (Height != null) { w.Key("height"); w.Value(Height.Value); }
            w.Key("hidden"); Hidden.Write(w);
            w.Key("id"); w.Value(Id);
            if (InFantasyPool != null) { w.Key("inFantasyPool"); w.Value(InFantasyPool.Value); }
            w.Key("injury"); if (Injury == null) w.Null(); else Injury.Write(w);
            if (InjuryCallUp != null) { w.Key("injuryCallUp"); w.Value(InjuryCallUp.Value); }
            if (InjuryLog != null) { w.Key("injuryLog"); w.List(InjuryLog, static (w, x) => { x.Write(w); }); }
            w.Key("lastName"); w.Value(LastName);
            if (Look != null) { w.Key("look"); w.Value(Look); }
            if (MinorTeam != null) { w.Key("minorTeam"); MinorTeam.Write(w); }
            w.Key("nationality"); w.Value(Nationality);
            if (OnWaivers != null) { w.Key("onWaivers"); w.Value(OnWaivers.Value); }
            w.Key("pos"); w.Value(Pos);
            if (ProspectOf != null) { w.Key("prospectOf"); w.Value(ProspectOf); }
            if (RecalledOn != null) { w.Key("recalledOn"); RecalledOn.Write(w); }
            if (RoleTraining != null) { w.Key("roleTraining"); w.Map(RoleTraining, static (w, x) => { w.Value(x); }); }
            w.Key("shoots"); w.Value(Shoots);
            if (Skater != null) { w.Key("skater"); Skater.Write(w); }
            w.Key("teamId"); if (TeamId == null) w.Null(); else w.Value(TeamId);
            if (TrainingLog != null) { w.Key("trainingLog"); TrainingLog.Write(w); }
            if (TrainingProgress != null) { w.Key("trainingProgress"); w.Map(TrainingProgress, static (w, x) => { w.Value(x); }); }
            if (Traits != null) { w.Key("traits"); w.Map(Traits, static (w, x) => { w.Value(x); }); }
            if (TraitsSeason != null) { w.Key("traitsSeason"); w.Value(TraitsSeason.Value); }
            if (Weight != null) { w.Key("weight"); w.Value(Weight.Value); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PlayerDevSeason : JsObject
    {
        public double Season;
        public double Start;
        public double Applied;
        public double Carry;

        public static PlayerDevSeason Read(JsReader r)
        {
            var o = new PlayerDevSeason();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "start": o.Start = r.Number(); seen |= 1UL << 1; break;
                    case "applied": o.Applied = r.Number(); seen |= 1UL << 2; break;
                    case "carry": o.Carry = r.Number(); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "season", "start", "applied", "carry");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("applied"); w.Value(Applied);
            w.Key("carry"); w.Value(Carry);
            w.Key("season"); w.Value(Season);
            w.Key("start"); w.Value(Start);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PlayerMinorTeam : JsObject
    {
        public double Season;
        public string League = "";
        public string Team = "";

        public static PlayerMinorTeam Read(JsReader r)
        {
            var o = new PlayerMinorTeam();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "league": o.League = r.String(); seen |= 1UL << 1; break;
                    case "team": o.Team = r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "season", "league", "team");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("league"); w.Value(League);
            w.Key("season"); w.Value(Season);
            w.Key("team"); w.Value(Team);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PlayerRecalledOn : JsObject
    {
        public double Season;
        public double Day;

        public static PlayerRecalledOn Read(JsReader r)
        {
            var o = new PlayerRecalledOn();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "season", "day");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PlayerTrainingLog : JsObject
    {
        public double Season;
        public JsMap<double> Gains = new();

        public static PlayerTrainingLog Read(JsReader r)
        {
            var o = new PlayerTrainingLog();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "gains": o.Gains = r.Map(static r => r.Number()); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "season", "gains");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("gains"); w.Map(Gains, static (w, x) => { w.Value(x); });
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class PlayoffSeries : JsObject
    {
        public string Id = "";
        public double Round;
        public string? Conference;
        /// <summary>Higher seed has home ice.</summary>
        public string High = "";
        public string Low = "";
        public double HighWins;
        public double LowWins;
        public List<ScheduledGame> Games = new();
        public string? Winner;

        public static PlayoffSeries Read(JsReader r)
        {
            var o = new PlayoffSeries();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "round": o.Round = r.Number(); seen |= 1UL << 1; break;
                    case "conference": o.Conference = r.Null() ? null : r.String(); seen |= 1UL << 2; break;
                    case "high": o.High = r.String(); seen |= 1UL << 3; break;
                    case "low": o.Low = r.String(); seen |= 1UL << 4; break;
                    case "highWins": o.HighWins = r.Number(); seen |= 1UL << 5; break;
                    case "lowWins": o.LowWins = r.Number(); seen |= 1UL << 6; break;
                    case "games": o.Games = r.List(static r => ScheduledGame.Read(r)); seen |= 1UL << 7; break;
                    case "winner": o.Winner = r.Null() ? null : r.String(); seen |= 1UL << 8; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 9) - 1) r.Missing(seen, "id", "round", "conference", "high", "low", "highWins", "lowWins", "games", "winner");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("conference"); if (Conference == null) w.Null(); else w.Value(Conference);
            w.Key("games"); w.List(Games, static (w, x) => { x.Write(w); });
            w.Key("high"); w.Value(High);
            w.Key("highWins"); w.Value(HighWins);
            w.Key("id"); w.Value(Id);
            w.Key("low"); w.Value(Low);
            w.Key("lowWins"); w.Value(LowWins);
            w.Key("round"); w.Value(Round);
            w.Key("winner"); if (Winner == null) w.Null(); else w.Value(Winner);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Playoffs : JsObject
    {
        public List<List<PlayoffSeries>> Rounds = new();
        /// <summary>Day the current round's game 1 is played.</summary>
        public double RoundStartDay;
        public string? Champion;

        public static Playoffs Read(JsReader r)
        {
            var o = new Playoffs();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "rounds": o.Rounds = r.List(static r => r.List(static r => PlayoffSeries.Read(r))); seen |= 1UL << 0; break;
                    case "roundStartDay": o.RoundStartDay = r.Number(); seen |= 1UL << 1; break;
                    case "champion": o.Champion = r.Null() ? null : r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "rounds", "roundStartDay", "champion");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("champion"); if (Champion == null) w.Null(); else w.Value(Champion);
            w.Key("roundStartDay"); w.Value(RoundStartDay);
            w.Key("rounds"); w.List(Rounds, static (w, x) => { w.List(x, static (w, x) => { x.Write(w); }); });
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A game already played out for a simcast; the day's sim uses this result.</summary>
    public sealed partial class PresimmedGame : JsObject
    {
        public double Season;
        public double Day;
        public double GameId;
        public GameSummary Result = null!;
        public List<PlayEvent>? Events;

        public static PresimmedGame Read(JsReader r)
        {
            var o = new PresimmedGame();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    case "gameId": o.GameId = r.Number(); seen |= 1UL << 2; break;
                    case "result": o.Result = GameSummary.Read(r); seen |= 1UL << 3; break;
                    case "events": if (r.Null()) r.Note("null"); else o.Events = r.List(static r => PlayEvent.Read(r)); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "season", "day", "gameId", "result");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            if (Events != null) { w.Key("events"); w.List(Events, static (w, x) => { x.Write(w); }); }
            w.Key("gameId"); w.Value(GameId);
            w.Key("result"); Result.Write(w);
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class RatingAnchor : JsObject
    {
        public double Mean;
        public double Sd;

        public static RatingAnchor Read(JsReader r)
        {
            var o = new RatingAnchor();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "mean": o.Mean = r.Number(); seen |= 1UL << 0; break;
                    case "sd": o.Sd = r.Number(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "mean", "sd");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("mean"); w.Value(Mean);
            w.Key("sd"); w.Value(Sd);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class RetiredPlayer : JsObject
    {
        public string Id = "";
        public string Name = "";
        public string Pos = "";
        public double BirthYear;
        public double RetiredAfter;
        public string? LastTeamId;
        public double PeakOverall;
        public List<CareerLine> Career = new();

        public static RetiredPlayer Read(JsReader r)
        {
            var o = new RetiredPlayer();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "pos": o.Pos = r.String(); seen |= 1UL << 2; break;
                    case "birthYear": o.BirthYear = r.Number(); seen |= 1UL << 3; break;
                    case "retiredAfter": o.RetiredAfter = r.Number(); seen |= 1UL << 4; break;
                    case "lastTeamId": o.LastTeamId = r.Null() ? null : r.String(); seen |= 1UL << 5; break;
                    case "peakOverall": o.PeakOverall = r.Number(); seen |= 1UL << 6; break;
                    case "career": o.Career = r.List(static r => CareerLine.Read(r)); seen |= 1UL << 7; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 8) - 1) r.Missing(seen, "id", "name", "pos", "birthYear", "retiredAfter", "lastTeamId", "peakOverall", "career");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("birthYear"); w.Value(BirthYear);
            w.Key("career"); w.List(Career, static (w, x) => { x.Write(w); });
            w.Key("id"); w.Value(Id);
            w.Key("lastTeamId"); if (LastTeamId == null) w.Null(); else w.Value(LastTeamId);
            w.Key("name"); w.Value(Name);
            w.Key("peakOverall"); w.Value(PeakOverall);
            w.Key("pos"); w.Value(Pos);
            w.Key("retiredAfter"); w.Value(RetiredAfter);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class RfaCase : JsObject
    {
        public string TeamId = "";
        public ContractOffer QualifyingOffer = null!;
        /// <summary>He filed for salary arbitration (heard at the end of free agency).</summary>
        public bool Arbitration;
        public string Status = "";
        public ContractOffer? Award;
        public OfferSheet? Sheet;

        public static RfaCase Read(JsReader r)
        {
            var o = new RfaCase();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 0; break;
                    case "qualifyingOffer": o.QualifyingOffer = ContractOffer.Read(r); seen |= 1UL << 1; break;
                    case "arbitration": o.Arbitration = r.Bool(); seen |= 1UL << 2; break;
                    case "status": o.Status = r.String(); seen |= 1UL << 3; break;
                    case "award": if (r.Null()) r.Note("null"); else o.Award = ContractOffer.Read(r); break;
                    case "sheet": if (r.Null()) r.Note("null"); else o.Sheet = OfferSheet.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "teamId", "qualifyingOffer", "arbitration", "status");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("arbitration"); w.Value(Arbitration);
            if (Award != null) { w.Key("award"); Award.Write(w); }
            w.Key("qualifyingOffer"); QualifyingOffer.Write(w);
            if (Sheet != null) { w.Key("sheet"); Sheet.Write(w); }
            w.Key("status"); w.Value(Status);
            w.Key("teamId"); w.Value(TeamId);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class ScheduledGame : JsObject
    {
        public double Id;
        public double Day;
        public string Home = "";
        public string Away = "";
        public GameSummary? Result;
        /// <summary>Set for playoff games.</summary>
        public string? SeriesId;
        public double? GameNumber;

        public static ScheduledGame Read(JsReader r)
        {
            var o = new ScheduledGame();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.Number(); seen |= 1UL << 0; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 1; break;
                    case "home": o.Home = r.String(); seen |= 1UL << 2; break;
                    case "away": o.Away = r.String(); seen |= 1UL << 3; break;
                    case "result": o.Result = r.Null() ? null : GameSummary.Read(r); seen |= 1UL << 4; break;
                    case "seriesId": if (r.Null()) r.Note("null"); else o.SeriesId = r.String(); break;
                    case "gameNumber": if (r.Null()) r.Note("null"); else o.GameNumber = r.Number(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "id", "day", "home", "away", "result");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("away"); w.Value(Away);
            w.Key("day"); w.Value(Day);
            if (GameNumber != null) { w.Key("gameNumber"); w.Value(GameNumber.Value); }
            w.Key("home"); w.Value(Home);
            w.Key("id"); w.Value(Id);
            w.Key("result"); if (Result == null) w.Null(); else Result.Write(w);
            if (SeriesId != null) { w.Key("seriesId"); w.Value(SeriesId); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Scout : JsObject
    {
        public string Id = "";
        public string Name = "";
        /// <summary>How well he evaluates talent, 40–95.</summary>
        public double Skill;
        /// <summary>How well he knows each region, 0–100.</summary>
        public JsMap<double> Familiarity = new();
        public double Salary;
        public double YearsLeft;
        /// <summary>Where he's scouting ('auto' lets the head scout decide; 'players' = a list of specific prospects).</summary>
        public string Assignment = "";
        /// <summary>With 'players': the prospects he's following (up to 10, all in one league).</summary>
        public ScoutTargets? Targets;
        /// <summary>A schedule of assignments, one after another (the last one carries on to the end of the season).</summary>
        public ScoutPlan? Plan;

        public static Scout Read(JsReader r)
        {
            var o = new Scout();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "skill": o.Skill = r.Number(); seen |= 1UL << 2; break;
                    case "familiarity": o.Familiarity = r.Map(static r => r.Number()); seen |= 1UL << 3; break;
                    case "salary": o.Salary = r.Number(); seen |= 1UL << 4; break;
                    case "yearsLeft": o.YearsLeft = r.Number(); seen |= 1UL << 5; break;
                    case "assignment": o.Assignment = r.String(); seen |= 1UL << 6; break;
                    case "targets": if (r.Null()) r.Note("null"); else o.Targets = ScoutTargets.Read(r); break;
                    case "plan": if (r.Null()) r.Note("null"); else o.Plan = ScoutPlan.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 7) - 1) r.Missing(seen, "id", "name", "skill", "familiarity", "salary", "yearsLeft", "assignment");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("assignment"); w.Value(Assignment);
            w.Key("familiarity"); w.Map(Familiarity, static (w, x) => { w.Value(x); });
            w.Key("id"); w.Value(Id);
            w.Key("name"); w.Value(Name);
            if (Plan != null) { w.Key("plan"); Plan.Write(w); }
            w.Key("salary"); w.Value(Salary);
            w.Key("skill"); w.Value(Skill);
            if (Targets != null) { w.Key("targets"); Targets.Write(w); }
            w.Key("yearsLeft"); w.Value(YearsLeft);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>One stop on a scout's schedule.</summary>
    public sealed partial class ScoutLeg : JsObject
    {
        public double Weeks;
        public string Assignment = "";
        public ScoutTargets? Targets;

        public static ScoutLeg Read(JsReader r)
        {
            var o = new ScoutLeg();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "weeks": o.Weeks = r.Number(); seen |= 1UL << 0; break;
                    case "assignment": o.Assignment = r.String(); seen |= 1UL << 1; break;
                    case "targets": if (r.Null()) r.Note("null"); else o.Targets = ScoutTargets.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "weeks", "assignment");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("assignment"); w.Value(Assignment);
            if (Targets != null) { w.Key("targets"); Targets.Write(w); }
            w.Key("weeks"); w.Value(Weeks);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class ScoutPlan : JsObject
    {
        /// <summary>The season it's for.</summary>
        public double Season;
        /// <summary>Regular-season day the first leg starts.</summary>
        public double StartDay;
        public List<ScoutLeg> Legs = new();

        public static ScoutPlan Read(JsReader r)
        {
            var o = new ScoutPlan();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "startDay": o.StartDay = r.Number(); seen |= 1UL << 1; break;
                    case "legs": o.Legs = r.List(static r => ScoutLeg.Read(r)); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "season", "startDay", "legs");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("legs"); w.List(Legs, static (w, x) => { x.Write(w); });
            w.Key("season"); w.Value(Season);
            w.Key("startDay"); w.Value(StartDay);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class ScoutTargets : JsObject
    {
        public string League = "";
        public List<string> Ids = new();

        public static ScoutTargets Read(JsReader r)
        {
            var o = new ScoutTargets();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "league": o.League = r.String(); seen |= 1UL << 0; break;
                    case "ids": o.Ids = r.List(static r => r.String()); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "league", "ids");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("ids"); w.List(Ids, static (w, x) => { w.Value(x); });
            w.Key("league"); w.Value(League);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class SeasonRecord : JsObject
    {
        public double Season;
        public string? Champion;
        public string? RunnerUp;
        public JsMap<AwardWinner> Awards = new();

        public static SeasonRecord Read(JsReader r)
        {
            var o = new SeasonRecord();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "champion": o.Champion = r.Null() ? null : r.String(); seen |= 1UL << 1; break;
                    case "runnerUp": o.RunnerUp = r.Null() ? null : r.String(); seen |= 1UL << 2; break;
                    case "awards": o.Awards = r.Map(static r => AwardWinner.Read(r)); seen |= 1UL << 3; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "season", "champion", "runnerUp", "awards");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("awards"); w.Map(Awards, static (w, x) => { x.Write(w); });
            w.Key("champion"); if (Champion == null) w.Null(); else w.Value(Champion);
            w.Key("runnerUp"); if (RunnerUp == null) w.Null(); else w.Value(RunnerUp);
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public partial class SkaterGameLine : JsObject
    {
        public double G;
        public double A;
        public double Pm;
        public double Pim;
        public double Sog;
        public double Att;
        public double Ppg;
        public double Ppa;
        public double Shg;
        public double Hits;
        public double Blk;
        public double Fow;
        public double Fol;
        public double Toi;

        public static SkaterGameLine Read(JsReader r)
        {
            var o = new SkaterGameLine();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "g": o.G = r.Number(); seen |= 1UL << 0; break;
                    case "a": o.A = r.Number(); seen |= 1UL << 1; break;
                    case "pm": o.Pm = r.Number(); seen |= 1UL << 2; break;
                    case "pim": o.Pim = r.Number(); seen |= 1UL << 3; break;
                    case "sog": o.Sog = r.Number(); seen |= 1UL << 4; break;
                    case "att": o.Att = r.Number(); seen |= 1UL << 5; break;
                    case "ppg": o.Ppg = r.Number(); seen |= 1UL << 6; break;
                    case "ppa": o.Ppa = r.Number(); seen |= 1UL << 7; break;
                    case "shg": o.Shg = r.Number(); seen |= 1UL << 8; break;
                    case "hits": o.Hits = r.Number(); seen |= 1UL << 9; break;
                    case "blk": o.Blk = r.Number(); seen |= 1UL << 10; break;
                    case "fow": o.Fow = r.Number(); seen |= 1UL << 11; break;
                    case "fol": o.Fol = r.Number(); seen |= 1UL << 12; break;
                    case "toi": o.Toi = r.Number(); seen |= 1UL << 13; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 14) - 1) r.Missing(seen, "g", "a", "pm", "pim", "sog", "att", "ppg", "ppa", "shg", "hits", "blk", "fow", "fol", "toi");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("a"); w.Value(A);
            w.Key("att"); w.Value(Att);
            w.Key("blk"); w.Value(Blk);
            w.Key("fol"); w.Value(Fol);
            w.Key("fow"); w.Value(Fow);
            w.Key("g"); w.Value(G);
            w.Key("hits"); w.Value(Hits);
            w.Key("pim"); w.Value(Pim);
            w.Key("pm"); w.Value(Pm);
            w.Key("ppa"); w.Value(Ppa);
            w.Key("ppg"); w.Value(Ppg);
            w.Key("shg"); w.Value(Shg);
            w.Key("sog"); w.Value(Sog);
            w.Key("toi"); w.Value(Toi);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class SkaterRatings : JsObject
    {
        public double Skating;
        public double Shooting;
        public double Passing;
        public double Handling;
        public double OffIQ;
        public double DefIQ;
        public double Checking;
        public double Faceoffs;
        public double Discipline;
        public double Endurance;

        public static SkaterRatings Read(JsReader r)
        {
            var o = new SkaterRatings();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "skating": o.Skating = r.Number(); seen |= 1UL << 0; break;
                    case "shooting": o.Shooting = r.Number(); seen |= 1UL << 1; break;
                    case "passing": o.Passing = r.Number(); seen |= 1UL << 2; break;
                    case "handling": o.Handling = r.Number(); seen |= 1UL << 3; break;
                    case "offIQ": o.OffIQ = r.Number(); seen |= 1UL << 4; break;
                    case "defIQ": o.DefIQ = r.Number(); seen |= 1UL << 5; break;
                    case "checking": o.Checking = r.Number(); seen |= 1UL << 6; break;
                    case "faceoffs": o.Faceoffs = r.Number(); seen |= 1UL << 7; break;
                    case "discipline": o.Discipline = r.Number(); seen |= 1UL << 8; break;
                    case "endurance": o.Endurance = r.Number(); seen |= 1UL << 9; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 10) - 1) r.Missing(seen, "skating", "shooting", "passing", "handling", "offIQ", "defIQ", "checking", "faceoffs", "discipline", "endurance");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("checking"); w.Value(Checking);
            w.Key("defIQ"); w.Value(DefIQ);
            w.Key("discipline"); w.Value(Discipline);
            w.Key("endurance"); w.Value(Endurance);
            w.Key("faceoffs"); w.Value(Faceoffs);
            w.Key("handling"); w.Value(Handling);
            w.Key("offIQ"); w.Value(OffIQ);
            w.Key("passing"); w.Value(Passing);
            w.Key("shooting"); w.Value(Shooting);
            w.Key("skating"); w.Value(Skating);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class SkaterSeasonStats : SkaterGameLine
    {
        public double Gp;
        public double Gwg;

        public static new SkaterSeasonStats Read(JsReader r)
        {
            var o = new SkaterSeasonStats();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "g": o.G = r.Number(); seen |= 1UL << 0; break;
                    case "a": o.A = r.Number(); seen |= 1UL << 1; break;
                    case "pm": o.Pm = r.Number(); seen |= 1UL << 2; break;
                    case "pim": o.Pim = r.Number(); seen |= 1UL << 3; break;
                    case "sog": o.Sog = r.Number(); seen |= 1UL << 4; break;
                    case "att": o.Att = r.Number(); seen |= 1UL << 5; break;
                    case "ppg": o.Ppg = r.Number(); seen |= 1UL << 6; break;
                    case "ppa": o.Ppa = r.Number(); seen |= 1UL << 7; break;
                    case "shg": o.Shg = r.Number(); seen |= 1UL << 8; break;
                    case "hits": o.Hits = r.Number(); seen |= 1UL << 9; break;
                    case "blk": o.Blk = r.Number(); seen |= 1UL << 10; break;
                    case "fow": o.Fow = r.Number(); seen |= 1UL << 11; break;
                    case "fol": o.Fol = r.Number(); seen |= 1UL << 12; break;
                    case "toi": o.Toi = r.Number(); seen |= 1UL << 13; break;
                    case "gp": o.Gp = r.Number(); seen |= 1UL << 14; break;
                    case "gwg": o.Gwg = r.Number(); seen |= 1UL << 15; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 16) - 1) r.Missing(seen, "g", "a", "pm", "pim", "sog", "att", "ppg", "ppa", "shg", "hits", "blk", "fow", "fol", "toi", "gp", "gwg");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("a"); w.Value(A);
            w.Key("att"); w.Value(Att);
            w.Key("blk"); w.Value(Blk);
            w.Key("fol"); w.Value(Fol);
            w.Key("fow"); w.Value(Fow);
            w.Key("g"); w.Value(G);
            w.Key("gp"); w.Value(Gp);
            w.Key("gwg"); w.Value(Gwg);
            w.Key("hits"); w.Value(Hits);
            w.Key("pim"); w.Value(Pim);
            w.Key("pm"); w.Value(Pm);
            w.Key("ppa"); w.Value(Ppa);
            w.Key("ppg"); w.Value(Ppg);
            w.Key("shg"); w.Value(Shg);
            w.Key("sog"); w.Value(Sog);
            w.Key("toi"); w.Value(Toi);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class SkillsCoach : JsObject
    {
        public string Id = "";
        public string Name = "";
        /// <summary>35–95 in each group.</summary>
        public JsMap<double> Ratings = new();
        /// <summary>The groups he's genuinely good at (1–3).</summary>
        public List<string> Specialties = new();
        public double Salary;
        public double YearsLeft;
        /// <summary>Pick players and skills automatically.</summary>
        public bool Auto;
        /// <summary>Up to five players (four goalies for a goalie coach), each on one skill ('auto' = the coach decides).</summary>
        public List<CoachAssignment> Assignments = new();
        /// <summary>A goalie coach works only with goalies.</summary>
        public string? Kind;

        public static SkillsCoach Read(JsReader r)
        {
            var o = new SkillsCoach();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "ratings": o.Ratings = r.Map(static r => r.Number()); seen |= 1UL << 2; break;
                    case "specialties": o.Specialties = r.List(static r => r.String()); seen |= 1UL << 3; break;
                    case "salary": o.Salary = r.Number(); seen |= 1UL << 4; break;
                    case "yearsLeft": o.YearsLeft = r.Number(); seen |= 1UL << 5; break;
                    case "auto": o.Auto = r.Bool(); seen |= 1UL << 6; break;
                    case "assignments": o.Assignments = r.List(static r => CoachAssignment.Read(r)); seen |= 1UL << 7; break;
                    case "kind": if (r.Null()) r.Note("null"); else o.Kind = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 8) - 1) r.Missing(seen, "id", "name", "ratings", "specialties", "salary", "yearsLeft", "auto", "assignments");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("assignments"); w.List(Assignments, static (w, x) => { x.Write(w); });
            w.Key("auto"); w.Value(Auto);
            w.Key("id"); w.Value(Id);
            if (Kind != null) { w.Key("kind"); w.Value(Kind); }
            w.Key("name"); w.Value(Name);
            w.Key("ratings"); w.Map(Ratings, static (w, x) => { w.Value(x); });
            w.Key("salary"); w.Value(Salary);
            w.Key("specialties"); w.List(Specialties, static (w, x) => { w.Value(x); });
            w.Key("yearsLeft"); w.Value(YearsLeft);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Socks.</summary>
    public sealed partial class SockDesign : JsObject
    {
        public DesignFill Base = null!;
        /// <summary>At most 16.</summary>
        public List<DesignStripe>? Stripes;
        public DesignPattern? Pattern;

        public static SockDesign Read(JsReader r)
        {
            var o = new SockDesign();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "base": o.Base = DesignFill.Read(r); seen |= 1UL << 0; break;
                    case "stripes": if (r.Null()) r.Note("null"); else o.Stripes = r.List(static r => DesignStripe.Read(r)); break;
                    case "pattern": if (r.Null()) r.Note("null"); else o.Pattern = DesignPattern.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 1) - 1) r.Missing(seen, "base");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("base"); Base.Write(w);
            if (Pattern != null) { w.Key("pattern"); Pattern.Write(w); }
            if (Stripes != null) { w.Key("stripes"); w.List(Stripes, static (w, x) => { x.Write(w); }); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class StaffMember : JsObject
    {
        public string Id = "";
        public string Name = "";
        public string Role = "";
        /// <summary>40 (poor) … 95 (elite).</summary>
        public double Rating;
        public double Salary;
        public double YearsLeft;

        public static StaffMember Read(JsReader r)
        {
            var o = new StaffMember();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    case "role": o.Role = r.String(); seen |= 1UL << 2; break;
                    case "rating": o.Rating = r.Number(); seen |= 1UL << 3; break;
                    case "salary": o.Salary = r.Number(); seen |= 1UL << 4; break;
                    case "yearsLeft": o.YearsLeft = r.Number(); seen |= 1UL << 5; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "id", "name", "role", "rating", "salary", "yearsLeft");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("id"); w.Value(Id);
            w.Key("name"); w.Value(Name);
            w.Key("rating"); w.Value(Rating);
            w.Key("role"); w.Value(Role);
            w.Key("salary"); w.Value(Salary);
            w.Key("yearsLeft"); w.Value(YearsLeft);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Tactics : JsObject
    {
        public string Forecheck = "";
        public string Offense = "";
        public string Pp = "";
        public string Pk = "";
        /// <summary>How even-strength ice time is spread over the four forward lines (left out: balanced).</summary>
        public string? FUsage;
        /// <summary>...and over the three defense pairs.</summary>
        public string? DUsage;

        public static Tactics Read(JsReader r)
        {
            var o = new Tactics();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "forecheck": o.Forecheck = r.String(); seen |= 1UL << 0; break;
                    case "offense": o.Offense = r.String(); seen |= 1UL << 1; break;
                    case "pp": o.Pp = r.String(); seen |= 1UL << 2; break;
                    case "pk": o.Pk = r.String(); seen |= 1UL << 3; break;
                    case "fUsage": if (r.Null()) r.Note("null"); else o.FUsage = r.String(); break;
                    case "dUsage": if (r.Null()) r.Note("null"); else o.DUsage = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 4) - 1) r.Missing(seen, "forecheck", "offense", "pp", "pk");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (DUsage != null) { w.Key("dUsage"); w.Value(DUsage); }
            if (FUsage != null) { w.Key("fUsage"); w.Value(FUsage); }
            w.Key("forecheck"); w.Value(Forecheck);
            w.Key("offense"); w.Value(Offense);
            w.Key("pk"); w.Value(Pk);
            w.Key("pp"); w.Value(Pp);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Team : JsObject
    {
        public string Id = "";
        public string City = "";
        public string Name = "";
        public string Abbr = "";
        public (string, string) Colors;
        public string Conference = "";
        public string Division = "";
        public TeamController Controller = null!;
        public List<string> Roster = new();
        /// <summary>Head coach, head scout and head trainer.</summary>
        public JsMap<StaffMember>? Staff;
        /// <summary>Market size: 0.7 (small) … 1.5 (big). Drives attendance, ticket prices and revenue.</summary>
        public double? Market;
        public TeamFinances? Finances;
        public List<TeamFinances>? FinanceHistory;
        /// <summary>Cumulative profit since the league began.</summary>
        public double? Cash;
        public OwnerState? Owner;
        /// <summary>Buyout charges: cap hits for players no longer on the team. Seasons inclusive.</summary>
        public List<DeadCapHit>? DeadCap;
        /// <summary>Draft picks and young players developing outside the active roster (junior/minors).</summary>
        public List<string>? Prospects;
        public Lines Lines = null!;
        /// <summary>Human teams only: let the assistant coach rebuild the lines before every game (the same logic AI teams use). Turned off when the manager edits lines.</summary>
        public bool? AutoLines;
        /// <summary>Where the manager wants players used when the assistant coach builds the lines: a line or group of lines, a position, or a healthy scratch.</summary>
        public JsMap<LinePin>? LinePins;
        /// <summary>Draft-eligible prospects the manager is keeping an eye on.</summary>
        public List<string>? Watchlist;
        /// <summary>Human managers' trade block (AI blocks are computed).</summary>
        public TradeBlock? TradeBlock;
        /// <summary>Coaching systems (AI teams pick theirs to suit the roster).</summary>
        public Tactics? Tactics;
        /// <summary>The AHL affiliate's name.</summary>
        public TeamAffiliate? Affiliate;
        /// <summary>The farm team has been stocked with its first players.</summary>
        public bool? FarmStocked;
        /// <summary>Area scouts (up to eight).</summary>
        public List<Scout>? Scouts;
        /// <summary>Skills coaches (up to three).</summary>
        public List<SkillsCoach>? SkillsCoaches;
        /// <summary>The goalie coach.</summary>
        public SkillsCoach? GoalieCoach;
        /// <summary>This week's practice plan, so a league plays on the same after a restart: who and what (coach, player and skill), and a hash of what it was made for.</summary>
        public TeamPractice? Practice;
        /// <summary>Games every two players (sorted ids joined by "|") have been linemates or partners for this team. Older leagues have whole lines here until their next game.</summary>
        public JsMap<double>? Chemistry;

        public static Team Read(JsReader r)
        {
            var o = new Team();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "city": o.City = r.String(); seen |= 1UL << 1; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 2; break;
                    case "abbr": o.Abbr = r.String(); seen |= 1UL << 3; break;
                    case "colors": o.Colors = Tuples.ReadStringString(r); seen |= 1UL << 4; break;
                    case "conference": o.Conference = r.String(); seen |= 1UL << 5; break;
                    case "division": o.Division = r.String(); seen |= 1UL << 6; break;
                    case "controller": o.Controller = TeamController.Read(r); seen |= 1UL << 7; break;
                    case "roster": o.Roster = r.List(static r => r.String()); seen |= 1UL << 8; break;
                    case "staff": if (r.Null()) r.Note("null"); else o.Staff = r.Map(static r => StaffMember.Read(r)); break;
                    case "market": if (r.Null()) r.Note("null"); else o.Market = r.Number(); break;
                    case "finances": if (r.Null()) r.Note("null"); else o.Finances = TeamFinances.Read(r); break;
                    case "financeHistory": if (r.Null()) r.Note("null"); else o.FinanceHistory = r.List(static r => TeamFinances.Read(r)); break;
                    case "cash": if (r.Null()) r.Note("null"); else o.Cash = r.Number(); break;
                    case "owner": if (r.Null()) r.Note("null"); else o.Owner = OwnerState.Read(r); break;
                    case "deadCap": if (r.Null()) r.Note("null"); else o.DeadCap = r.List(static r => DeadCapHit.Read(r)); break;
                    case "prospects": if (r.Null()) r.Note("null"); else o.Prospects = r.List(static r => r.String()); break;
                    case "lines": o.Lines = Lines.Read(r); seen |= 1UL << 9; break;
                    case "autoLines": if (r.Null()) r.Note("null"); else o.AutoLines = r.Bool(); break;
                    case "linePins": if (r.Null()) r.Note("null"); else o.LinePins = r.Map(static r => LinePin.Read(r)); break;
                    case "watchlist": if (r.Null()) r.Note("null"); else o.Watchlist = r.List(static r => r.String()); break;
                    case "tradeBlock": if (r.Null()) r.Note("null"); else o.TradeBlock = TradeBlock.Read(r); break;
                    case "tactics": if (r.Null()) r.Note("null"); else o.Tactics = Tactics.Read(r); break;
                    case "affiliate": if (r.Null()) r.Note("null"); else o.Affiliate = TeamAffiliate.Read(r); break;
                    case "farmStocked": if (r.Null()) r.Note("null"); else o.FarmStocked = r.Bool(); break;
                    case "scouts": if (r.Null()) r.Note("null"); else o.Scouts = r.List(static r => Scout.Read(r)); break;
                    case "skillsCoaches": if (r.Null()) r.Note("null"); else o.SkillsCoaches = r.List(static r => SkillsCoach.Read(r)); break;
                    case "goalieCoach": if (r.Null()) r.Note("null"); else o.GoalieCoach = SkillsCoach.Read(r); break;
                    case "practice": if (r.Null()) r.Note("null"); else o.Practice = TeamPractice.Read(r); break;
                    case "chemistry": if (r.Null()) r.Note("null"); else o.Chemistry = r.Map(static r => r.Number()); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 10) - 1) r.Missing(seen, "id", "city", "name", "abbr", "colors", "conference", "division", "controller", "roster", "lines");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("abbr"); w.Value(Abbr);
            if (Affiliate != null) { w.Key("affiliate"); Affiliate.Write(w); }
            if (AutoLines != null) { w.Key("autoLines"); w.Value(AutoLines.Value); }
            if (Cash != null) { w.Key("cash"); w.Value(Cash.Value); }
            if (Chemistry != null) { w.Key("chemistry"); w.Map(Chemistry, static (w, x) => { w.Value(x); }); }
            w.Key("city"); w.Value(City);
            w.Key("colors"); Tuples.WriteStringString(w, Colors);
            w.Key("conference"); w.Value(Conference);
            w.Key("controller"); Controller.Write(w);
            if (DeadCap != null) { w.Key("deadCap"); w.List(DeadCap, static (w, x) => { x.Write(w); }); }
            w.Key("division"); w.Value(Division);
            if (FarmStocked != null) { w.Key("farmStocked"); w.Value(FarmStocked.Value); }
            if (FinanceHistory != null) { w.Key("financeHistory"); w.List(FinanceHistory, static (w, x) => { x.Write(w); }); }
            if (Finances != null) { w.Key("finances"); Finances.Write(w); }
            if (GoalieCoach != null) { w.Key("goalieCoach"); GoalieCoach.Write(w); }
            w.Key("id"); w.Value(Id);
            if (LinePins != null) { w.Key("linePins"); w.Map(LinePins, static (w, x) => { x.Write(w); }); }
            w.Key("lines"); Lines.Write(w);
            if (Market != null) { w.Key("market"); w.Value(Market.Value); }
            w.Key("name"); w.Value(Name);
            if (Owner != null) { w.Key("owner"); Owner.Write(w); }
            if (Practice != null) { w.Key("practice"); Practice.Write(w); }
            if (Prospects != null) { w.Key("prospects"); w.List(Prospects, static (w, x) => { w.Value(x); }); }
            w.Key("roster"); w.List(Roster, static (w, x) => { w.Value(x); });
            if (Scouts != null) { w.Key("scouts"); w.List(Scouts, static (w, x) => { x.Write(w); }); }
            if (SkillsCoaches != null) { w.Key("skillsCoaches"); w.List(SkillsCoaches, static (w, x) => { x.Write(w); }); }
            if (Staff != null) { w.Key("staff"); w.Map(Staff, static (w, x) => { x.Write(w); }); }
            if (Tactics != null) { w.Key("tactics"); Tactics.Write(w); }
            if (TradeBlock != null) { w.Key("tradeBlock"); TradeBlock.Write(w); }
            if (Watchlist != null) { w.Key("watchlist"); w.List(Watchlist, static (w, x) => { w.Value(x); }); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TeamAffiliate : JsObject
    {
        public string City = "";
        public string Name = "";

        public static TeamAffiliate Read(JsReader r)
        {
            var o = new TeamAffiliate();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "city": o.City = r.String(); seen |= 1UL << 0; break;
                    case "name": o.Name = r.String(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "city", "name");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("city"); w.Value(City);
            w.Key("name"); w.Value(Name);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TeamController : JsObject
    {
        public string Kind = "";
        public string? Strategy;
        public string? UserId;

        public static TeamController Read(JsReader r)
        {
            var o = new TeamController();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "kind": o.Kind = r.String(); seen |= 1UL << 0; break;
                    case "strategy": if (r.Null()) r.Note("null"); else o.Strategy = r.String(); break;
                    case "userId": if (r.Null()) r.Note("null"); else o.UserId = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 1) - 1) r.Missing(seen, "kind");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("kind"); w.Value(Kind);
            if (Strategy != null) { w.Key("strategy"); w.Value(Strategy); }
            if (UserId != null) { w.Key("userId"); w.Value(UserId); }
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>A team's logo and uniforms as data (docs in match/README.md). Drawn from match/art/build_parts.py's library by the web app and by Unity.</summary>
    public sealed partial class TeamDesign : JsObject
    {
        public double Version;
        /// <summary>The team's colour scheme, 2 to 8 colours. Everything else can refer to these by position.</summary>
        public List<string> Palette = new();
        public List<DesignLayer> Logo = new();
        /// <summary>The second logo, for shoulders and so on.</summary>
        public List<DesignLayer>? Alt;
        public Uniform Home = null!;
        public Uniform Away = null!;
        public Uniform Third = null!;

        public static TeamDesign Read(JsReader r)
        {
            var o = new TeamDesign();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "version": o.Version = r.Number(); seen |= 1UL << 0; break;
                    case "palette": o.Palette = r.List(static r => r.String()); seen |= 1UL << 1; break;
                    case "logo": o.Logo = r.List(static r => DesignLayer.Read(r)); seen |= 1UL << 2; break;
                    case "alt": if (r.Null()) r.Note("null"); else o.Alt = r.List(static r => DesignLayer.Read(r)); break;
                    case "home": o.Home = Uniform.Read(r); seen |= 1UL << 3; break;
                    case "away": o.Away = Uniform.Read(r); seen |= 1UL << 4; break;
                    case "third": o.Third = Uniform.Read(r); seen |= 1UL << 5; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "version", "palette", "logo", "home", "away", "third");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Alt != null) { w.Key("alt"); w.List(Alt, static (w, x) => { x.Write(w); }); }
            w.Key("away"); Away.Write(w);
            w.Key("home"); Home.Write(w);
            w.Key("logo"); w.List(Logo, static (w, x) => { x.Write(w); });
            w.Key("palette"); w.List(Palette, static (w, x) => { w.Value(x); });
            w.Key("third"); Third.Write(w);
            w.Key("version"); w.Value(Version);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TeamFinances : JsObject
    {
        public double Season;
        public double HomeGames;
        public double Attendance;
        public double Gate;
        public double Media;
        public double Sponsorship;
        public double PlayoffGate;
        public double Salaries;
        public double Staff;
        public double Operations;
        /// <summary>Running record, used for fan demand.</summary>
        public double Gp;
        public double Pts;

        public static TeamFinances Read(JsReader r)
        {
            var o = new TeamFinances();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "homeGames": o.HomeGames = r.Number(); seen |= 1UL << 1; break;
                    case "attendance": o.Attendance = r.Number(); seen |= 1UL << 2; break;
                    case "gate": o.Gate = r.Number(); seen |= 1UL << 3; break;
                    case "media": o.Media = r.Number(); seen |= 1UL << 4; break;
                    case "sponsorship": o.Sponsorship = r.Number(); seen |= 1UL << 5; break;
                    case "playoffGate": o.PlayoffGate = r.Number(); seen |= 1UL << 6; break;
                    case "salaries": o.Salaries = r.Number(); seen |= 1UL << 7; break;
                    case "staff": o.Staff = r.Number(); seen |= 1UL << 8; break;
                    case "operations": o.Operations = r.Number(); seen |= 1UL << 9; break;
                    case "gp": o.Gp = r.Number(); seen |= 1UL << 10; break;
                    case "pts": o.Pts = r.Number(); seen |= 1UL << 11; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 12) - 1) r.Missing(seen, "season", "homeGames", "attendance", "gate", "media", "sponsorship", "playoffGate", "salaries", "staff", "operations", "gp", "pts");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("attendance"); w.Value(Attendance);
            w.Key("gate"); w.Value(Gate);
            w.Key("gp"); w.Value(Gp);
            w.Key("homeGames"); w.Value(HomeGames);
            w.Key("media"); w.Value(Media);
            w.Key("operations"); w.Value(Operations);
            w.Key("playoffGate"); w.Value(PlayoffGate);
            w.Key("pts"); w.Value(Pts);
            w.Key("salaries"); w.Value(Salaries);
            w.Key("season"); w.Value(Season);
            w.Key("sponsorship"); w.Value(Sponsorship);
            w.Key("staff"); w.Value(Staff);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TeamGameLine : JsObject
    {
        public double Goals;
        public double Shots;
        public double Attempts;
        public double Hits;
        public double Blocks;
        public double Pim;
        public double PpGoals;
        public double PpOpps;
        public double Fow;
        public List<double> PeriodGoals = new();

        public static TeamGameLine Read(JsReader r)
        {
            var o = new TeamGameLine();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "goals": o.Goals = r.Number(); seen |= 1UL << 0; break;
                    case "shots": o.Shots = r.Number(); seen |= 1UL << 1; break;
                    case "attempts": o.Attempts = r.Number(); seen |= 1UL << 2; break;
                    case "hits": o.Hits = r.Number(); seen |= 1UL << 3; break;
                    case "blocks": o.Blocks = r.Number(); seen |= 1UL << 4; break;
                    case "pim": o.Pim = r.Number(); seen |= 1UL << 5; break;
                    case "ppGoals": o.PpGoals = r.Number(); seen |= 1UL << 6; break;
                    case "ppOpps": o.PpOpps = r.Number(); seen |= 1UL << 7; break;
                    case "fow": o.Fow = r.Number(); seen |= 1UL << 8; break;
                    case "periodGoals": o.PeriodGoals = r.List(static r => r.Number()); seen |= 1UL << 9; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 10) - 1) r.Missing(seen, "goals", "shots", "attempts", "hits", "blocks", "pim", "ppGoals", "ppOpps", "fow", "periodGoals");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("attempts"); w.Value(Attempts);
            w.Key("blocks"); w.Value(Blocks);
            w.Key("fow"); w.Value(Fow);
            w.Key("goals"); w.Value(Goals);
            w.Key("hits"); w.Value(Hits);
            w.Key("periodGoals"); w.List(PeriodGoals, static (w, x) => { w.Value(x); });
            w.Key("pim"); w.Value(Pim);
            w.Key("ppGoals"); w.Value(PpGoals);
            w.Key("ppOpps"); w.Value(PpOpps);
            w.Key("shots"); w.Value(Shots);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>One team's totals for one game.</summary>
    public sealed partial class TeamGameTotals : JsObject
    {
        /// <summary>Shots on goal.</summary>
        public double Sog;
        /// <summary>Power-play goals and power-play opportunities.</summary>
        public double Ppg;
        public double Ppo;
        public double Pim;
        /// <summary>Faceoffs won.</summary>
        public double Fow;

        public static TeamGameTotals Read(JsReader r)
        {
            var o = new TeamGameTotals();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "sog": o.Sog = r.Number(); seen |= 1UL << 0; break;
                    case "ppg": o.Ppg = r.Number(); seen |= 1UL << 1; break;
                    case "ppo": o.Ppo = r.Number(); seen |= 1UL << 2; break;
                    case "pim": o.Pim = r.Number(); seen |= 1UL << 3; break;
                    case "fow": o.Fow = r.Number(); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "sog", "ppg", "ppo", "pim", "fow");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("fow"); w.Value(Fow);
            w.Key("pim"); w.Value(Pim);
            w.Key("ppg"); w.Value(Ppg);
            w.Key("ppo"); w.Value(Ppo);
            w.Key("sog"); w.Value(Sog);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TeamPractice : JsObject
    {
        public double Key;
        public List<string> Work = new();

        public static TeamPractice Read(JsReader r)
        {
            var o = new TeamPractice();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "key": o.Key = r.Number(); seen |= 1UL << 0; break;
                    case "work": o.Work = r.List(static r => r.String()); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "key", "work");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("key"); w.Value(Key);
            w.Key("work"); w.List(Work, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TeamScouting : JsObject
    {
        public double Season;
        /// <summary>Scouting days (weighted by quality) spent in each region this season, all scouts together.</summary>
        public JsMap<double> Points = new();
        /// <summary>The same, scout by scout (each read has its own ceiling). Missing on older saves: `points` counts as one scout's.</summary>
        public JsMap<TeamScoutingByScoutItem>? ByScout;
        /// <summary>Extra knowledge of specific prospects from scouts assigned to follow them.</summary>
        public JsMap<double>? PlayerPoints;

        public static TeamScouting Read(JsReader r)
        {
            var o = new TeamScouting();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "season": o.Season = r.Number(); seen |= 1UL << 0; break;
                    case "points": o.Points = r.Map(static r => r.Number()); seen |= 1UL << 1; break;
                    case "byScout": if (r.Null()) r.Note("null"); else o.ByScout = r.Map(static r => TeamScoutingByScoutItem.Read(r)); break;
                    case "playerPoints": if (r.Null()) r.Note("null"); else o.PlayerPoints = r.Map(static r => r.Number()); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "season", "points");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (ByScout != null) { w.Key("byScout"); w.Map(ByScout, static (w, x) => { x.Write(w); }); }
            if (PlayerPoints != null) { w.Key("playerPoints"); w.Map(PlayerPoints, static (w, x) => { w.Value(x); }); }
            w.Key("points"); w.Map(Points, static (w, x) => { w.Value(x); });
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TeamScoutingByScoutItem : JsObject
    {
        public double Skill;
        public JsMap<double> Points = new();

        public static TeamScoutingByScoutItem Read(JsReader r)
        {
            var o = new TeamScoutingByScoutItem();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "skill": o.Skill = r.Number(); seen |= 1UL << 0; break;
                    case "points": o.Points = r.Map(static r => r.Number()); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "skill", "points");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("points"); w.Map(Points, static (w, x) => { w.Value(x); });
            w.Key("skill"); w.Value(Skill);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TradeAsset : JsObject
    {
        public string Kind = "";
        public string? Id;
        public double? Retain;
        public string? Key;

        public static TradeAsset Read(JsReader r)
        {
            var o = new TradeAsset();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "kind": o.Kind = r.String(); seen |= 1UL << 0; break;
                    case "id": if (r.Null()) r.Note("null"); else o.Id = r.String(); break;
                    case "retain": if (r.Null()) r.Note("null"); else o.Retain = r.Number(); break;
                    case "key": if (r.Null()) r.Note("null"); else o.Key = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 1) - 1) r.Missing(seen, "kind");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Id != null) { w.Key("id"); w.Value(Id); }
            if (Key != null) { w.Key("key"); w.Value(Key); }
            w.Key("kind"); w.Value(Kind);
            if (Retain != null) { w.Key("retain"); w.Value(Retain.Value); }
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Players and picks a team is shopping, and what it wants back.</summary>
    public sealed partial class TradeBlock : JsObject
    {
        public List<string> Players = new();
        public List<string> Picks = new();
        public List<string> Needs = new();
        public string? Note;

        public static TradeBlock Read(JsReader r)
        {
            var o = new TradeBlock();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "players": o.Players = r.List(static r => r.String()); seen |= 1UL << 0; break;
                    case "picks": o.Picks = r.List(static r => r.String()); seen |= 1UL << 1; break;
                    case "needs": o.Needs = r.List(static r => r.String()); seen |= 1UL << 2; break;
                    case "note": if (r.Null()) r.Note("null"); else o.Note = r.String(); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "players", "picks", "needs");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("needs"); w.List(Needs, static (w, x) => { w.Value(x); });
            if (Note != null) { w.Key("note"); w.Value(Note); }
            w.Key("picks"); w.List(Picks, static (w, x) => { w.Value(x); });
            w.Key("players"); w.List(Players, static (w, x) => { w.Value(x); });
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class TradeProposal : JsObject
    {
        public string Id = "";
        public double Season;
        public double Day;
        public string FromTeam = "";
        public string ToTeam = "";
        /// <summary>Assets going from fromTeam to toTeam.</summary>
        public List<TradeAsset> Give = new();
        /// <summary>Assets going from toTeam to fromTeam.</summary>
        public List<TradeAsset> Get = new();
        public string Status = "";
        public string? Note;
        public double? ResolvedDay;
        /// <summary>Set on an offer an AI front office made to a manager.</summary>
        public AiPitch? Ai;

        public static TradeProposal Read(JsReader r)
        {
            var o = new TradeProposal();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "id": o.Id = r.String(); seen |= 1UL << 0; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 1; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 2; break;
                    case "fromTeam": o.FromTeam = r.String(); seen |= 1UL << 3; break;
                    case "toTeam": o.ToTeam = r.String(); seen |= 1UL << 4; break;
                    case "give": o.Give = r.List(static r => TradeAsset.Read(r)); seen |= 1UL << 5; break;
                    case "get": o.Get = r.List(static r => TradeAsset.Read(r)); seen |= 1UL << 6; break;
                    case "status": o.Status = r.String(); seen |= 1UL << 7; break;
                    case "note": if (r.Null()) r.Note("null"); else o.Note = r.String(); break;
                    case "resolvedDay": if (r.Null()) r.Note("null"); else o.ResolvedDay = r.Number(); break;
                    case "ai": if (r.Null()) r.Note("null"); else o.Ai = AiPitch.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 8) - 1) r.Missing(seen, "id", "season", "day", "fromTeam", "toTeam", "give", "get", "status");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            if (Ai != null) { w.Key("ai"); Ai.Write(w); }
            w.Key("day"); w.Value(Day);
            w.Key("fromTeam"); w.Value(FromTeam);
            w.Key("get"); w.List(Get, static (w, x) => { x.Write(w); });
            w.Key("give"); w.List(Give, static (w, x) => { x.Write(w); });
            w.Key("id"); w.Value(Id);
            if (Note != null) { w.Key("note"); w.Value(Note); }
            if (ResolvedDay != null) { w.Key("resolvedDay"); w.Value(ResolvedDay.Value); }
            w.Key("season"); w.Value(Season);
            w.Key("status"); w.Value(Status);
            w.Key("toTeam"); w.Value(ToTeam);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class Transaction : JsObject
    {
        public double Day;
        public double Season;
        public string Type = "";
        public string TeamId = "";
        public string PlayerId = "";
        public string Note = "";
        /// <summary>A trade: every player in it, and both teams.</summary>
        public List<string>? PlayerIds;
        public List<string>? TeamIds;

        public static Transaction Read(JsReader r)
        {
            var o = new Transaction();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "day": o.Day = r.Number(); seen |= 1UL << 0; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 1; break;
                    case "type": o.Type = r.String(); seen |= 1UL << 2; break;
                    case "teamId": o.TeamId = r.String(); seen |= 1UL << 3; break;
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 4; break;
                    case "note": o.Note = r.String(); seen |= 1UL << 5; break;
                    case "playerIds": if (r.Null()) r.Note("null"); else o.PlayerIds = r.List(static r => r.String()); break;
                    case "teamIds": if (r.Null()) r.Note("null"); else o.TeamIds = r.List(static r => r.String()); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 6) - 1) r.Missing(seen, "day", "season", "type", "teamId", "playerId", "note");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("day"); w.Value(Day);
            w.Key("note"); w.Value(Note);
            w.Key("playerId"); w.Value(PlayerId);
            if (PlayerIds != null) { w.Key("playerIds"); w.List(PlayerIds, static (w, x) => { w.Value(x); }); }
            w.Key("season"); w.Value(Season);
            w.Key("teamId"); w.Value(TeamId);
            if (TeamIds != null) { w.Key("teamIds"); w.List(TeamIds, static (w, x) => { w.Value(x); }); }
            w.Key("type"); w.Value(Type);
            WriteKept(w);
            w.EndObject();
        }
    }

    /// <summary>Everything a team wears for one game.</summary>
    public sealed partial class Uniform : JsObject
    {
        public string Name = "";
        public JerseyDesign Jersey = null!;
        public SockDesign Socks = null!;
        /// <summary>Side: a stripe down the outside of the leg.</summary>
        public UniformPants Pants = null!;
        /// <summary>Rolls: the padding across the fingers.</summary>
        public UniformGloves Gloves = null!;
        public string Helmet = "";
        public string Skates = "";
        public string Holders = "";
        /// <summary>Shaft and blade tape.</summary>
        public UniformStick Stick = null!;
        public GoalieDesign Goalie = null!;

        public static Uniform Read(JsReader r)
        {
            var o = new Uniform();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "name": o.Name = r.String(); seen |= 1UL << 0; break;
                    case "jersey": o.Jersey = JerseyDesign.Read(r); seen |= 1UL << 1; break;
                    case "socks": o.Socks = SockDesign.Read(r); seen |= 1UL << 2; break;
                    case "pants": o.Pants = UniformPants.Read(r); seen |= 1UL << 3; break;
                    case "gloves": o.Gloves = UniformGloves.Read(r); seen |= 1UL << 4; break;
                    case "helmet": o.Helmet = r.String(); seen |= 1UL << 5; break;
                    case "skates": o.Skates = r.String(); seen |= 1UL << 6; break;
                    case "holders": o.Holders = r.String(); seen |= 1UL << 7; break;
                    case "stick": o.Stick = UniformStick.Read(r); seen |= 1UL << 8; break;
                    case "goalie": o.Goalie = GoalieDesign.Read(r); seen |= 1UL << 9; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 10) - 1) r.Missing(seen, "name", "jersey", "socks", "pants", "gloves", "helmet", "skates", "holders", "stick", "goalie");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("gloves"); Gloves.Write(w);
            w.Key("goalie"); Goalie.Write(w);
            w.Key("helmet"); w.Value(Helmet);
            w.Key("holders"); w.Value(Holders);
            w.Key("jersey"); Jersey.Write(w);
            w.Key("name"); w.Value(Name);
            w.Key("pants"); Pants.Write(w);
            w.Key("skates"); w.Value(Skates);
            w.Key("socks"); Socks.Write(w);
            w.Key("stick"); Stick.Write(w);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class UniformGloves : JsObject
    {
        public string Base = "";
        public string Cuff = "";
        public string Rolls = "";

        public static UniformGloves Read(JsReader r)
        {
            var o = new UniformGloves();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "base": o.Base = r.String(); seen |= 1UL << 0; break;
                    case "cuff": o.Cuff = r.String(); seen |= 1UL << 1; break;
                    case "rolls": o.Rolls = r.String(); seen |= 1UL << 2; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 3) - 1) r.Missing(seen, "base", "cuff", "rolls");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("base"); w.Value(Base);
            w.Key("cuff"); w.Value(Cuff);
            w.Key("rolls"); w.Value(Rolls);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class UniformPants : JsObject
    {
        public DesignFill Base = null!;
        public DesignFill? Side;

        public static UniformPants Read(JsReader r)
        {
            var o = new UniformPants();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "base": o.Base = DesignFill.Read(r); seen |= 1UL << 0; break;
                    case "side": if (r.Null()) r.Note("null"); else o.Side = DesignFill.Read(r); break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 1) - 1) r.Missing(seen, "base");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("base"); Base.Write(w);
            if (Side != null) { w.Key("side"); Side.Write(w); }
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class UniformStick : JsObject
    {
        public string Shaft = "";
        public string Tape = "";

        public static UniformStick Read(JsReader r)
        {
            var o = new UniformStick();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "shaft": o.Shaft = r.String(); seen |= 1UL << 0; break;
                    case "tape": o.Tape = r.String(); seen |= 1UL << 1; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 2) - 1) r.Missing(seen, "shaft", "tape");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("shaft"); w.Value(Shaft);
            w.Key("tape"); w.Value(Tape);
            WriteKept(w);
            w.EndObject();
        }
    }

    public sealed partial class WaiverEntry : JsObject
    {
        public string PlayerId = "";
        public string FromTeam = "";
        public double Season;
        /// <summary>Day he was placed on waivers; he's claimed or clears when the next day is played.</summary>
        public double Day;
        /// <summary>Managers who've put in a claim.</summary>
        public List<string> Claims = new();

        public static WaiverEntry Read(JsReader r)
        {
            var o = new WaiverEntry();
            ulong seen = 0;
            r.BeginObject();
            while (r.NextKey() is string key)
                switch (key)
                {
                    case "playerId": o.PlayerId = r.String(); seen |= 1UL << 0; break;
                    case "fromTeam": o.FromTeam = r.String(); seen |= 1UL << 1; break;
                    case "season": o.Season = r.Number(); seen |= 1UL << 2; break;
                    case "day": o.Day = r.Number(); seen |= 1UL << 3; break;
                    case "claims": o.Claims = r.List(static r => r.String()); seen |= 1UL << 4; break;
                    default: o.Keep(key, r); break;
                }
            if (seen != (1UL << 5) - 1) r.Missing(seen, "playerId", "fromTeam", "season", "day", "claims");
            return o;
        }

        public override void Write(JsWriter w)
        {
            w.BeginObject();
            w.Key("claims"); w.List(Claims, static (w, x) => { w.Value(x); });
            w.Key("day"); w.Value(Day);
            w.Key("fromTeam"); w.Value(FromTeam);
            w.Key("playerId"); w.Value(PlayerId);
            w.Key("season"); w.Value(Season);
            WriteKept(w);
            w.EndObject();
        }
    }
}
