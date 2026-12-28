using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>The player's own next game, and whether he can play it on the ice now.</summary>
    public sealed class OwnGame
    {
        public double Id;
        public bool Home;
        /// <summary>Game days until the league gets to it. Only 0 can be played.</summary>
        public double InDays;
        /// <summary>Why it can't be played now. Null if it can.</summary>
        public string? Why;
        /// <summary>The easiest level and the shortest periods the league's settings allow.</summary>
        public string Easiest = "";
        public double Shortest;
        /// <summary>
        /// How it stands in a friends' league: ready, playing (started on the ice, and the league waits for it), invited (the other manager
        /// wants to play it against you), agree (played, and the other manager's result is to be agreed to), waiting (yours is), or no.
        /// </summary>
        public string State = "ready";
        /// <summary>The other team's manager in a friends' league, if it has one.</summary>
        public string? Rival;
        /// <summary>It can be played online: with friends on your team, and against that manager if there is one, which may be when it can't be played otherwise.</summary>
        public bool Online;
        /// <summary>The room the other manager is waiting in.</summary>
        public string? Room;
        /// <summary>He has played it, and it counts when the league gets through the day.</summary>
        public bool Done;
        /// <summary>It has a result already, for the day to use: he played it, or it was watched.</summary>
        public bool Simmed;
        public double HomeScore, AwayScore;
        public bool Overtime, Shootout;
    }

    /// <summary>
    /// Games played on the ice: what the match is sent, and what the league does with what comes back. The same as
    /// sim-core's match.ts, in the words of match/contract/match.schema.json. The match is a library of its own, so the two
    /// meet in the contract's JSON.
    /// </summary>
    public static class PlayedGames
    {
        /// <summary>What comes back from the match (MatchResult), as far as the league needs it.</summary>
        private sealed class Result
        {
            public string Kind = "", MatchId = "", Producer = "", Difficulty = "";
            public string? Side;
            public double Schema, Seed, HomeScore, AwayScore;
            public bool Overtime, Shootout;
            public BoxScore Box = null!;
            public List<PlayEvent> Events = new List<PlayEvent>();

            public static Result Read(string json)
            {
                var r = new JsReader(json);
                var o = new Result();
                r.BeginObject();
                while (r.NextKey() is string key)
                    switch (key)
                    {
                        case "kind": o.Kind = r.String(); break;
                        case "schemaVersion": o.Schema = r.Number(); break;
                        case "matchId": o.MatchId = r.String(); break;
                        case "seed": o.Seed = r.Number(); break;
                        case "producer":
                            r.BeginObject();
                            while (r.NextKey() is string of)
                                if (of == "name") o.Producer = r.String();
                                else r.Raw();
                            break;
                        case "difficulty": o.Difficulty = r.String(); break;
                        case "controlledSide": o.Side = r.Null() ? null : r.String(); break;
                        case "homeScore": o.HomeScore = r.Number(); break;
                        case "awayScore": o.AwayScore = r.Number(); break;
                        case "overtime": o.Overtime = r.Bool(); break;
                        case "shootout": o.Shootout = r.Bool(); break;
                        case "box": o.Box = BoxScore.Read(r); break;
                        case "events": o.Events = r.List(PlayEvent.Read); break;
                        default: r.Raw(); break;
                    }
                r.End();
                return o;
            }
        }

        /// <summary>What a result is checked against.</summary>
        private sealed class Expected
        {
            public string MatchId = "";
            public double Seed, InjuryLength = 1;
            public ScheduledGame Game = null!;
            public HashSet<string> Home = null!, Away = null!;
        }

        /// <summary>The team's next game, and whether its manager can play it himself now. Null without one.</summary>
        public static OwnGame? Next(League league, Team? team)
        {
            if (team == null) return null;
            bool Ours(ScheduledGame g) => g.Home == team.Id || g.Away == team.Id;
            var game = LeagueYear.Upcoming(league).Find(Ours);
            if (game == null && league.Phase == "regular-season")
                foreach (var g in league.Schedule)
                    if (Ours(g) && g.Result == null && g.Day >= league.Day && (game == null || g.Day < game.Day)) game = g;
            if (game == null) return null;
            var rules = RulesPage.Of(league);
            var other = league.Teams[game.Home == team.Id ? game.Away : game.Home];
            var own = new OwnGame { Id = game.Id, Home = game.Home == team.Id, InDays = game.Day - league.Day, Easiest = rules.Easiest, Shortest = rules.Shortest };
            var pre = Kept(league, game.Id);
            own.Simmed = pre != null;
            if (pre?.Result.Played != null)
            {
                own.Done = true;
                (own.HomeScore, own.AwayScore, own.Overtime, own.Shootout) = (pre.Result.HomeScore, pre.Result.AwayScore, pre.Result.Overtime, pre.Result.Shootout);
            }
            own.Why = !rules.Play ? "Playing your own games is turned off in this league's settings"
                : own.InDays > 0 ? $"The league gets to it in {Js.Text(own.InDays)} day{(own.InDays == 1 ? "" : "s")}"
                : other.Controller.Kind == "human" && league.Settings.Playable?.VersusManagers != true ? $"{other.City} has a manager too, so the sim plays this one"
                : pre != null ? "This game has already been played"
                : null;
            own.Online = own.Why == null;
            return own;
        }

        internal static PresimmedGame? Kept(League league, double gameId) =>
            league.Presimmed?.Find(x => x.GameId == gameId && x.Season == league.Season && x.Day == league.Day);

        private static string MatchId(League league, double gameId) => $"{league.Id}:{Js.Text(league.Season)}:{Js.Text(gameId)}";

        // ---- Sending it ----

        /// <summary>
        /// Everything the match needs to play one of the next day's games, as a MatchSetup. Both teams are made ready first, as
        /// on the day itself, which changes the league: give it a copy.
        /// </summary>
        /// <param name="side">The side a person plays, "home" or "away". Null for none.</param>
        /// <param name="minutes">How long a period is. Null for the league's 20.</param>
        /// <param name="start">Where a simcast has got to, for the match to take it up from there. Null for the opening faceoff.</param>
        public static string Setup(League league, double gameId, string level, string? side, double? minutes, GameSoFar? start = null)
        {
            var g = Ready(league, gameId, out var yesterday);
            return Setup(league, g, yesterday, level, side, minutes, start);
        }

        /// <summary>
        /// A pro career's next game, or one of camp's: he's himself all game, with his skills, on whatever line the coach has him.
        /// </summary>
        /// <param name="copy">Another copy of the league: getting the teams ready changes it.</param>
        public static string Career(League copy, ScheduledGame g)
        {
            var c = copy.Career!;
            var yesterday = new HashSet<string>();
            Elsewhere.Enter(copy); // (for good: it's a copy)
            if (c.Stage == "camp" || c.Away != null)
                foreach (var id in new[] { g.Home, g.Away }) Rosters.PrepareForGame(copy, copy.Teams[id]);
            else g = Ready(copy, g.Id, out yesterday);
            return Careers.AsTonight(copy, g, !string.IsNullOrEmpty(g.SeriesId), () => Setup(copy, g, yesterday, c.Level, g.Home == c.TeamId ? "home" : "away", c.Minutes, null));
        }

        /// <summary>A game that never was, with his team at home: who's on it and what they wear.</summary>
        /// <param name="copy">Another copy of the league: getting the teams ready changes it.</param>
        /// <param name="team">Not his team now but this one, for the night his number goes up there.</param>
        public static string Scene(League copy, string? team = null)
        {
            var c = copy.Career!;
            if (c.Ended != null)
            {
                // (He's nobody's any more, so for this he's put where he was, and fit to be seen there.)
                var me = Careers.Me(copy);
                foreach (var t in copy.Teams.Values()) t.Roster.Remove(me.Id);
                (c.TeamId, me.Injury, me.Farm, c.Away) = (team ?? c.Ended.TeamId, null, null, null);
                me.TeamId = c.TeamId;
                for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++) me.Skater![k] = 95;
                copy.Teams[c.TeamId].Roster.Add(me.Id);
            }
            else Elsewhere.Enter(copy);
            var g = new ScheduledGame { Id = -100, Day = copy.Day, Home = c.TeamId, Away = copy.Teams.Keys().First(id => id != c.TeamId) };
            foreach (var id in new[] { g.Home, g.Away }) Rosters.PrepareForGame(copy, copy.Teams[id]);
            if (!Dressed(copy.Teams[g.Home]).Contains(c.PlayerId))
            {
                // Hurt, or sitting tonight: he's still the one it's about. (It's a copy, and nobody plays this.)
                var me = Careers.Me(copy);
                (me.Injury, me.Farm, c.Trust) = (null, null, 100);
                for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++) me.Skater![k] = 95;
                Rosters.PrepareForGame(copy, copy.Teams[g.Home]);
            }
            return Setup(copy, g, new HashSet<string>(), c.Level, "home", c.Minutes, null);
        }

        /// <summary>The line somebody has in a result's box score, for a game that's in no schedule. Refused if it isn't that game's.</summary>
        internal static (double Home, double Away, bool Overtime, bool Shootout, SkaterGameLine? Line) Camp(League league, ScheduledGame g, string json, string player)
        {
            var r = Read(json);
            if (r.Kind != "MatchResult" || r.Box == null || r.MatchId != MatchId(league, g.Id)) throw new InvalidOperationException("That isn't this game");
            return (r.HomeScore, r.AwayScore, r.Overtime, r.Shootout, r.Box.Skaters.TryGet(player, out var line) ? line : null);
        }

        private static string Setup(League league, ScheduledGame g, HashSet<string> yesterday, string level, string? side, double? minutes, GameSoFar? start)
        {
            var playoff = !string.IsNullOrEmpty(g.SeriesId);
            var seed = GameDay.Seed(league, g.Id);
            var w = new JsWriter();
            void Text(string key, string value)
            {
                w.Key(key);
                w.Value(value);
            }
            void Number(string key, double value)
            {
                w.Key(key);
                w.Value(value);
            }
            w.BeginObject();
            Text("kind", "MatchSetup");
            Number("schemaVersion", 1);
            Text("matchId", MatchId(league, g.Id));
            Number("seed", seed);
            w.Key("league");
            w.BeginObject();
            Text("id", league.Id);
            Text("name", league.Name);
            Number("season", league.Season);
            Number("day", g.Day);
            w.EndObject();
            w.Key("game");
            w.BeginObject();
            Number("id", g.Id);
            w.Key("playoff");
            w.Value(playoff);
            if (playoff)
            {
                Text("seriesId", g.SeriesId!);
                if (g.GameNumber is double n) Number("gameNumber", n);
            }
            if (Elsewhere.Small(g.Home)) Text("venue", "small");
            w.EndObject();
            // Regular season: one 5-minute 3-on-3 period, then a shootout. Play-offs: 20-minute 5-on-5 periods until a goal.
            w.Key("rules");
            w.BeginObject();
            Number("periods", 3);
            Number("periodSeconds", (minutes ?? 20) * 60);
            w.Key("overtime");
            w.BeginObject();
            Number("skaters", playoff ? 5 : 3);
            Number("periodSeconds", playoff ? 1200 : 300);
            w.Key("maxPeriods");
            if (playoff) w.Null();
            else w.Value(1.0);
            w.EndObject();
            w.Key("shootout");
            w.Value(!playoff);
            w.Key("sliders");
            w.BeginObject();
            Number("injuryRate", Sliders.Get(league, "injuryRate") * Sliders.Get(league, "matchInjuries"));
            foreach (var key in new[] { "injuryLength", "scoring", "penalties", "fights", "homeIce", "randomness" }) Number(key, Sliders.Get(league, key));
            // How the match itself plays: only what the commissioner has changed is sent.
            foreach (var (from, to) in MatchSliders)
                if (Sliders.Get(league, from) is var v && v != 1) Number(to, v);
            w.EndObject();
            w.EndObject();
            Text("difficulty", level);
            w.Key("controlledSide");
            if (side == null) w.Null();
            else w.Value(side);
            if (side != null && league.Career != null)
            {
                w.Key("people");
                w.BeginArray();
                w.BeginObject();
                Text("side", side);
                Text("name", league.Players[league.Career.PlayerId].LastName);
                Text("playerId", league.Career.PlayerId);
                w.EndObject();
                w.EndArray();
                if (Scraps.Tonight(league, g) is { } foe)
                {
                    w.Key("badBlood");
                    w.BeginArray();
                    w.BeginObject();
                    Text("by", foe);
                    Text("on", league.Career.PlayerId);
                    w.EndObject();
                    w.EndArray();
                }
            }
            w.Key("home");
            var table = Standings.Of(league);
            TeamSetup(w, league, table, league.Teams[g.Home], seed, "home", playoff, yesterday.Contains(g.Home), start?.Home.Goalie);
            w.Key("away");
            TeamSetup(w, league, table, league.Teams[g.Away], seed, "away", playoff, yesterday.Contains(g.Away), start?.Away.Goalie);
            if (start != null)
            {
                w.Key("start");
                w.BeginObject();
                Number("period", start.Period);
                Number("clock", start.Clock);
                w.Key("box");
                start.Box.Write(w);
                foreach (var (key, s) in new[] { ("home", start.Home), ("away", start.Away) })
                {
                    w.Key(key);
                    w.BeginObject();
                    w.Key("penalties");
                    w.List(s.Box, (to, b) =>
                    {
                        to.BeginObject();
                        to.Key("playerId");
                        to.Value(b.Id);
                        to.Key("minutes");
                        to.Value(b.Minutes);
                        to.Key("left");
                        to.Value(b.Left);
                        to.EndObject();
                    });
                    w.Key("out");
                    w.List(s.Out, (to, id) => to.Value(id));
                    w.EndObject();
                }
                w.Key("events");
                w.List(start.Events, (to, e) => e.Write(to));
                w.EndObject();
            }
            w.EndObject();
            return w.ToString();
        }

        /// <summary>Sliders only sent when they're changed, and what the match calls them.</summary>
        private static readonly (string From, string To)[] MatchSliders =
        {
            ("contact", "contact"), ("hitting", "hitting"), ("pace", "skating"), ("shotPower", "shotPower"), ("bounce", "bounce"), ("glide", "glide"),
            ("nets", "nets"), ("blocking", "blocking"), ("powerPlay", "powerPlay"), ("faceoffs", "faceoffs"), ("fatigue", "fatigue"),
        };

        /// <summary>
        /// One of today's games for the match to play by itself, for somebody to watch. From a point in a simcast, it takes the simmed game up
        /// there; otherwise it starts with the opening faceoff, and the game can't have been played yet.
        /// </summary>
        /// <param name="copy">Another copy of the league: getting the teams ready changes it.</param>
        public static string ToWatch(League copy, double gameId, double? from)
        {
            var pre = Kept(copy, gameId);
            if (pre?.Result.Played != null) throw new InvalidOperationException("This game has already been played");
            if (from == null)
            {
                if (pre != null) throw new InvalidOperationException("This game has already been played. It can still be watched from its simcast");
                return Setup(copy, gameId, WatchedLevel, null, null);
            }
            if (pre?.Events == null) throw new InvalidOperationException("That game isn't being watched");
            var g = Ready(copy, gameId, out var yesterday);
            var at = GameSim.Upto(copy, copy.Teams[g.Home], copy.Teams[g.Away], GameDay.Seed(copy, g.Id), !string.IsNullOrEmpty(g.SeriesId), yesterday.Contains(g.Home), yesterday.Contains(g.Away), (int)from.Value)
                ?? throw new InvalidOperationException("There's nothing left of this game to watch");
            // (It's simmed again, up to there. A line changed since, or an end watched on the ice, makes another game of it.)
            for (var i = 0; i < at.Events.Count; i++)
                if (i >= pre.Events.Count || at.Events[i].T != pre.Events[i].T || at.Events[i].Type != pre.Events[i].Type || at.Events[i].Player != pre.Events[i].Player)
                    throw new InvalidOperationException("This game isn't as it was simmed any more, so it can only be watched here");
            return Setup(copy, gameId, WatchedLevel, null, null, at);
        }

        /// <summary>How well both teams think when nobody plays: what the match was tuned at.</summary>
        private const string WatchedLevel = "pro";

        private static ScheduledGame Ready(League league, double gameId, out HashSet<string> yesterday)
        {
            var g = LeagueYear.Upcoming(league).Find(x => x.Id == gameId) ?? throw new InvalidOperationException("That game is not on the next game day");
            Rosters.PrepareForGame(league, league.Teams[g.Home]);
            Rosters.PrepareForGame(league, league.Teams[g.Away]);
            yesterday = GameDay.TeamsPlayingOn(league, g.Day - 1);
            return g;
        }

        /// <summary>Everyone who dresses, skaters first.</summary>
        internal static List<string> Dressed(Team team) => team.Lines.Forwards.Concat(team.Lines.Defense).SelectMany(u => u).Concat(team.Lines.Goalies).Distinct().ToList();

        private static void TeamSetup(JsWriter w, League league, List<StandingsRow> table, Team team, double seed, string side, bool playoff, bool backToBack, string? goalie = null)
        {
            var tactics = team.Tactics ?? Systems.DefaultTactics();
            var skaters = team.Lines.Forwards.Concat(team.Lines.Defense).SelectMany(u => u).Select(id => league.Players[id]).ToList();
            var l = Lineups.Complete(team.Lines, skaters, tactics);
            void Text(string key, string value)
            {
                w.Key(key);
                w.Value(value);
            }
            void Unit(string key, List<string>? ids)
            {
                w.Key(key);
                w.List(ids ?? new List<string>(), (to, id) => to.Value(id));
            }
            void Units(string key, List<List<string>>? units)
            {
                w.Key(key);
                w.List(units ?? new List<List<string>>(), (to, unit) => to.List(unit, (into, id) => into.Value(id)));
            }
            w.BeginObject();
            Text("id", team.Id);
            Text("city", team.City);
            Text("name", team.Name);
            Text("abbr", team.Abbr);
            Unit("colors", new List<string> { team.Colors.Item1, team.Colors.Item2 });
            if (league.Designs != null && league.Designs.TryGet(team.Id, out var design))
            {
                w.Key("design");
                design.Write(w);
            }
            if (table.Find(x => x.TeamId == team.Id) is { Gp: > 0 } record)
            {
                w.Key("record");
                w.BeginObject();
                foreach (var (key, value) in new[] { ("w", record.W), ("l", record.L), ("otl", record.Otl) })
                {
                    w.Key(key);
                    w.Value(value);
                }
                w.EndObject();
            }
            w.Key("tactics");
            w.BeginObject();
            Text("forecheck", tactics.Forecheck);
            Text("offense", tactics.Offense);
            Text("pp", tactics.Pp);
            Text("pk", tactics.Pk);
            Text("fUsage", tactics.FUsage ?? "balanced");
            Text("dUsage", tactics.DUsage ?? "balanced");
            w.EndObject();
            w.Key("lines");
            w.BeginObject();
            Units("forwards", l.Forwards);
            Units("defense", l.Defense);
            Unit("goalies", l.Goalies);
            Units("pp", l.Pp);
            Units("pk", l.Pk);
            Units("fourOnFour", l.FourOnFour);
            Units("threeOnThree", l.ThreeOnThree);
            Unit("pp4", l.Pp4);
            Unit("pk3", l.Pk3);
            Unit("extraAttacker", l.ExtraAttacker);
            Unit("shootout", l.Shootout);
            w.EndObject();
            // Who starts in goal: the same odds as in a simmed game, drawn from the match's seed.
            var rng = new Rng(Rng.DeriveSeed(seed, $"starting-goalie:{side}"));
            var backup = !playoff && l.Goalies.Count > 1 && rng.Chance(backToBack ? GameSim.BackupStartBackToBack : GameSim.BackupStart);
            Text("startingGoalie", goalie ?? l.Goalies[backup ? 1 : 0]);
            w.Key("backToBack");
            w.Value(backToBack);
            w.Key("players");
            w.List(Dressed(team), (to, id) => PlayerSetup(to, league, league.Players[id]));
            w.EndObject();
        }

        private static void PlayerSetup(JsWriter w, League league, Player p)
        {
            var (height, weight) = Bodies.Of(p, league.Season);
            void Text(string key, string value)
            {
                w.Key(key);
                w.Value(value);
            }
            void Number(string key, double value)
            {
                w.Key(key);
                w.Value(value);
            }
            w.BeginObject();
            Text("id", p.Id);
            Text("firstName", p.FirstName);
            Text("lastName", p.LastName);
            w.Key("number");
            if (Careers.Is(league, p.Id)) w.Value(league.Career!.Number);
            else w.Null();
            Text("pos", p.Pos);
            w.Key("altPos");
            w.List(p.AltPos ?? new List<string>(), (to, x) => to.Value(x));
            Text("shoots", p.Shoots);
            Number("age", Ratings.Age(p, league.Season));
            Number("heightIn", height);
            Number("weightLb", weight);
            Text("archetype", p.Archetype);
            Number("overall", Ratings.Overall(p));
            if (Careers.ForMatch(league, p.Id) is { } web)
            {
                w.Key("skills");
                w.BeginObject();
                foreach (var s in web) Number(s.Key, s.Value);
                w.EndObject();
            }
            w.Key("traits");
            w.Map(p.Traits ?? new JsMap<double>(), (to, x) => to.Value(x));
            // (What isn't shown to the player isn't sent: the match doesn't use it, and recordings keep the setup.)
            w.Key("hidden");
            w.BeginObject();
            Number("consistency", 0.5);
            Number("injuryProneness", 0.3); // (what's usual)
            w.EndObject();
            if (p.Skater != null)
            {
                w.Key("skater");
                p.Skater.Write(w);
                w.Key("roleSkills");
                w.BeginObject();
                var skills = Systems.RoleSkills(p);
                for (var i = 0; i < Systems.RoleCount; i++) Number(Systems.RoleNames[i], skills[i]);
                w.EndObject();
            }
            if (p.Goalie != null)
            {
                w.Key("goalie");
                p.Goalie.Write(w);
            }
            if (!string.IsNullOrEmpty(p.Look)) Text("look", p.Look!);
            var played = league.SkaterStats.TryGet(p.Id, out var skated) ? skated : null;
            var n = league.GoalieStats.TryGet(p.Id, out var kept) ? kept : null;
            if ((played?.Gp ?? 0) + (n?.Gp ?? 0) > 0)
            {
                w.Key("season");
                w.BeginObject();
                Number("gp", p.Goalie != null ? n?.Gp ?? 0 : played?.Gp ?? 0);
                Number("g", played?.G ?? 0);
                Number("a", played?.A ?? 0);
                Number("w", n?.W ?? 0);
                Number("l", n?.L ?? 0);
                Number("otl", n?.Otl ?? 0);
                Number("so", n?.So ?? 0);
                Number("sa", n?.Sa ?? 0);
                Number("ga", n?.Ga ?? 0);
                Number("toi", n?.Toi ?? 0);
                w.EndObject();
            }
            w.EndObject();
        }

        // ---- What comes back ----

        /// <summary>
        /// Keep a game the team's manager has played: the day uses it instead of simming that game. Refused if it isn't his
        /// game, isn't today's, breaks the league's rules for played games, or doesn't add up.
        /// </summary>
        /// <param name="copy">Another copy of the league, to work out who was dressed.</param>
        public static void Book(League league, League copy, Team team, string json, string by)
        {
            var r = Read(json);
            var own = Next(league, team);
            if (own == null || r.MatchId != MatchId(league, own.Id)) throw new InvalidOperationException("That isn't your team's next game");
            if (own.Why != null) throw new InvalidOperationException(own.Why);
            var level = RulesPage.Levels.ToList().IndexOf(r.Difficulty);
            if (level < 0 || level < RulesPage.Levels.ToList().IndexOf(own.Easiest)) throw new InvalidOperationException("This league asks for a harder level than that");
            var wrong = Wrong(league, copy, own.Id, r);
            if (r.Side != (own.Home ? "home" : "away")) wrong.Add("it was played for the other side");

            if (wrong.Count > 0) throw new InvalidOperationException($"This result can't be used: {string.Join("; ", wrong.Take(3))}");

            Keep(league, own.Id, r, new GameSummaryPlayed { By = by, Side = r.Side!, Difficulty = r.Difficulty });
        }

        private static Result Read(string json)
        {
            try
            {
                return Result.Read(json);
            }
            catch (JsFormatException e)
            {
                throw new InvalidOperationException($"This result can't be read: {e.Message}");
            }
        }

        private static List<string> Wrong(League league, League copy, double gameId, Result r)
        {
            if (r.Kind != "MatchResult" || r.Schema != 1 || r.Producer != "match-core" || r.Box == null) return new List<string> { "it isn't from the match" };
            var game = Ready(copy, gameId, out _);
            return Problems(new Expected
            {
                MatchId = MatchId(league, gameId), InjuryLength = Sliders.Get(league, "injuryLength"), Seed = GameDay.Seed(league, gameId), Game = game,
                Home = new HashSet<string>(Dressed(copy.Teams[game.Home])), Away = new HashSet<string>(Dressed(copy.Teams[game.Away])),
            }, r);
        }

        private static void Keep(League league, double gameId, Result r, GameSummaryPlayed? played)
        {
            var kept = league.Presimmed?.Where(x => x.Season == league.Season && x.Day == league.Day && x.GameId != gameId).ToList() ?? new List<PresimmedGame>();
            kept.Add(new PresimmedGame
            {
                Season = league.Season, Day = league.Day, GameId = gameId, Events = r.Events,
                Result = new GameSummary { HomeScore = r.HomeScore, AwayScore = r.AwayScore, Overtime = r.Overtime, Shootout = r.Shootout, Box = r.Box, Played = played },
            });
            league.Presimmed = kept;
        }

        /// <summary>Keep a game the match played by itself (<see cref="ToWatch"/>): the day uses it, instead of the sim's if it was taken up from a simcast.</summary>
        public static void BookWatched(League league, League copy, string json)
        {
            var r = Read(json);
            var game = LeagueYear.Upcoming(league).Find(g => MatchId(league, g.Id) == r.MatchId) ?? throw new InvalidOperationException("That game isn't on the next game day");
            var pre = Kept(league, game.Id);
            if (pre?.Result.Played != null) throw new InvalidOperationException("This game has already been played");
            var wrong = Wrong(league, copy, game.Id, r);
            if (r.Side != null) wrong.Add("somebody played in it");
            // (Whoever was hurt in the simcast before it still is, unless the simcast hadn't got to that.)
            if (wrong.Count > 0) throw new InvalidOperationException($"This result can't be used: {string.Join("; ", wrong.Take(3))}");
            Keep(league, game.Id, r, null);
        }

        /// <summary>More than this many hurt on one side isn't a game of hockey.</summary>
        private const int MostHurt = 6;

        /// <summary>Is he out for as long as an injury like that takes?</summary>
        private static bool CanBe(InjuryEvent i, double length) =>
            GameSim.InjuryKinds.Any(k => k.Severity == i.Severity && i.Days >= Math.Max(1, Js.Round(k.Least * length)) && i.Days <= Math.Max(1, Js.Round(k.Most * length)));

        /// <summary>What can't be right about a result. Nothing if it can be used.</summary>
        private static List<string> Problems(Expected of, Result r)
        {
            var wrong = new List<string>();
            var (b, playoff) = (r.Box, !string.IsNullOrEmpty(of.Game.SeriesId));
            var most = playoff ? 10 : 1;
            double longest = 3 * 1200 + most * (playoff ? 1200 : 300);
            if (r.Seed != of.Seed) wrong.Add("it has another game's seed");
            var homeWon = r.HomeScore > r.AwayScore;
            var by = Math.Abs(r.HomeScore - r.AwayScore);
            if (r.HomeScore != b.Home.Goals || r.AwayScore != b.Away.Goals) wrong.Add("the score isn't the box score's");
            if (r.Overtime != b.Overtime || r.Shootout != b.Shootout) wrong.Add("the overtime isn't the box score's");
            if (by == 0) wrong.Add("it ended tied");
            if (r.Shootout && (!r.Overtime || playoff)) wrong.Add("there can't have been a shootout");
            if ((r.Overtime || r.Shootout) && by != 1) wrong.Add("overtime is won by one goal");

            foreach (var (home, name, line, id, dressed, men) in new[]
                     {
                         (true, "home", b.Home, of.Game.Home, b.Rosters.Home, of.Home), (false, "away", b.Away, of.Game.Away, b.Rosters.Away, of.Away),
                     })
            {
                var played = line.Goals - (r.Shootout && homeWon == home ? 1 : 0);
                var goals = b.Goals.Where(g => g.TeamId == id).ToList();
                if (goals.Count != played) wrong.Add($"{name}: {goals.Count} goals listed of {Js.Text(played)}");
                if (line.PeriodGoals.Count != 3 || line.PeriodGoals.Sum() != goals.Count(g => g.Period <= 3)) wrong.Add($"{name}: the periods don't add up");
                // (The sim counts one chance for a five on three, and two goals can come of it: a game taken up from a simcast has its count.)
                if (played > line.Shots || line.Shots > line.Attempts || line.PpGoals > line.PpOpps && r.Side != null) wrong.Add($"{name}: the shots don't add up");
                if (line.Shots > 90) wrong.Add($"{name}: {Js.Text(line.Shots)} shots");
                foreach (var p in dressed.Where(p => !men.Contains(p))) wrong.Add($"{name}: {p} wasn't dressed");
                var decisions = b.Goalies.Entries().Where(g => men.Contains(g.Key) && g.Value.Decision != null).Select(g => g.Value.Decision).ToList();
                if (decisions.Count != 1 || decisions[0] == "W" != (homeWon == home)) wrong.Add($"{name}: the goalies' decisions");
                foreach (var g in goals)
                {
                    if (!men.Contains(g.Scorer) || g.Assists.Any(a => !men.Contains(a))) wrong.Add($"{name}: a goal by somebody who wasn't dressed");
                    if (g.Assists.Count > 2 || g.Assists.Contains(g.Scorer) || g.Assists.Distinct().Count() != g.Assists.Count) wrong.Add($"{name}: a goal's assists");
                    if (g.Period > 3 + most) wrong.Add($"{name}: a goal in period {Js.Text(g.Period)}");
                }
                if (b.Penalties.Any(p => p.TeamId == id && !men.Contains(p.PlayerId))) wrong.Add($"{name}: a penalty to somebody who wasn't dressed");
                var hurt = b.Injuries.Where(i => i.TeamId == id).ToList();
                if (hurt.Count > MostHurt || hurt.Select(i => i.PlayerId).Distinct().Count() != hurt.Count || hurt.Any(i => !men.Contains(i.PlayerId) || !CanBe(i, of.InjuryLength))) wrong.Add($"{name}: the injuries");
            }
            bool Known(string team) => team == of.Game.Home || team == of.Game.Away;
            if (b.Goals.Any(g => !Known(g.TeamId)) || b.Penalties.Any(p => !Known(p.TeamId)) || b.Injuries.Any(i => !Known(i.TeamId))) wrong.Add("there's another team in it");

            var all = new HashSet<string>(b.Rosters.Home.Concat(b.Rosters.Away));
            foreach (var s in b.Skaters.Entries())
            {
                var (id, l) = (s.Key, s.Value);
                if (!all.Contains(id)) wrong.Add($"{id} has a line but wasn't dressed");
                if (l.G != b.Goals.Count(g => g.Scorer == id) || l.A != b.Goals.Count(g => g.Assists.Contains(id))) wrong.Add($"{id}'s goals and assists aren't the listed ones");
                if (l.Toi > longest || l.Sog > l.Att) wrong.Add($"{id}'s line can't be right");
            }
            foreach (var id in b.Goals.SelectMany(g => g.Assists.Append(g.Scorer)).Distinct())
                if (!b.Skaters.Has(id) && !b.Goalies.Has(id)) wrong.Add($"{id} scored without a line");
            foreach (var g in b.Goalies.Entries())
                if (!all.Contains(g.Key) || g.Value.Ga > g.Value.Sa || g.Value.Toi > longest) wrong.Add($"goalie {g.Key}'s line can't be right");
            if (b.Gwg != null && !all.Contains(b.Gwg) || b.Stars.Any(s => !all.Contains(s))) wrong.Add("a star who wasn't dressed");
            return wrong;
        }
    }
}
