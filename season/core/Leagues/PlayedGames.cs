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
            public double Seed;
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

        private static PresimmedGame? Kept(League league, double gameId) =>
            league.Presimmed?.Find(x => x.GameId == gameId && x.Season == league.Season && x.Day == league.Day);

        private static string MatchId(League league, double gameId) => $"{league.Id}:{Js.Text(league.Season)}:{Js.Text(gameId)}";

        // ---- Sending it ----

        /// <summary>
        /// Everything the match needs to play one of the next day's games, as a MatchSetup. Both teams are made ready first, as
        /// on the day itself, which changes the league: give it a copy.
        /// </summary>
        /// <param name="side">The side a person plays, "home" or "away". Null for none.</param>
        /// <param name="minutes">How long a period is. Null for the league's 20.</param>
        public static string Setup(League league, double gameId, string level, string? side, double? minutes)
        {
            var g = Ready(league, gameId, out var yesterday);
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
            foreach (var key in new[] { "injuryRate", "injuryLength", "scoring", "penalties", "fights", "homeIce", "randomness" }) Number(key, Sliders.Get(league, key));
            w.EndObject();
            w.EndObject();
            Text("difficulty", level);
            w.Key("controlledSide");
            if (side == null) w.Null();
            else w.Value(side);
            w.Key("home");
            TeamSetup(w, league, league.Teams[g.Home], seed, "home", playoff, yesterday.Contains(g.Home));
            w.Key("away");
            TeamSetup(w, league, league.Teams[g.Away], seed, "away", playoff, yesterday.Contains(g.Away));
            w.EndObject();
            return w.ToString();
        }

        private static ScheduledGame Ready(League league, double gameId, out HashSet<string> yesterday)
        {
            var g = LeagueYear.Upcoming(league).Find(x => x.Id == gameId) ?? throw new InvalidOperationException("That game is not on the next game day");
            Rosters.PrepareForGame(league, league.Teams[g.Home]);
            Rosters.PrepareForGame(league, league.Teams[g.Away]);
            yesterday = GameDay.TeamsPlayingOn(league, g.Day - 1);
            return g;
        }

        /// <summary>Everyone who dresses, skaters first.</summary>
        private static List<string> Dressed(Team team) => team.Lines.Forwards.Concat(team.Lines.Defense).SelectMany(u => u).Concat(team.Lines.Goalies).Distinct().ToList();

        private static void TeamSetup(JsWriter w, League league, Team team, double seed, string side, bool playoff, bool backToBack)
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
            Text("startingGoalie", l.Goalies[backup ? 1 : 0]);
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
            w.Null();
            Text("pos", p.Pos);
            w.Key("altPos");
            w.List(p.AltPos ?? new List<string>(), (to, x) => to.Value(x));
            Text("shoots", p.Shoots);
            Number("age", Ratings.Age(p, league.Season));
            Number("heightIn", height);
            Number("weightLb", weight);
            Text("archetype", p.Archetype);
            Number("overall", Ratings.Overall(p));
            w.Key("traits");
            w.Map(p.Traits ?? new JsMap<double>(), (to, x) => to.Value(x));
            // (What isn't shown to the player isn't sent: the match doesn't use it, and recordings keep the setup.)
            w.Key("hidden");
            w.BeginObject();
            Number("consistency", 0.5);
            Number("injuryProneness", 0.5);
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
            Result r;
            try
            {
                r = Result.Read(json);
            }
            catch (JsFormatException e)
            {
                throw new InvalidOperationException($"This result can't be read: {e.Message}");
            }
            var own = Next(league, team);
            if (own == null || r.MatchId != MatchId(league, own.Id)) throw new InvalidOperationException("That isn't your team's next game");
            if (own.Why != null) throw new InvalidOperationException(own.Why);
            var level = RulesPage.Levels.ToList().IndexOf(r.Difficulty);
            if (level < 0 || level < RulesPage.Levels.ToList().IndexOf(own.Easiest)) throw new InvalidOperationException("This league asks for a harder level than that");
            var game = Ready(copy, own.Id, out _);
            var against = new Expected
            {
                MatchId = MatchId(league, own.Id), Seed = GameDay.Seed(league, own.Id), Game = game,
                Home = new HashSet<string>(Dressed(copy.Teams[game.Home])), Away = new HashSet<string>(Dressed(copy.Teams[game.Away])),
            };
            var wrong = r.Kind != "MatchResult" || r.Schema != 1 || r.Producer != "match-core" || r.Box == null ? new List<string> { "it isn't from the match" } : Problems(against, r);
            if (r.Side != (own.Home ? "home" : "away")) wrong.Add("it was played for the other side");
            if (r.Box?.Injuries.Count > 0) wrong.Add("there are no injuries in played games yet");
            if (wrong.Count > 0) throw new InvalidOperationException($"This result can't be used: {string.Join("; ", wrong.Take(3))}");

            var kept = league.Presimmed?.Where(x => x.Season == league.Season && x.Day == league.Day && x.GameId != own.Id).ToList() ?? new List<PresimmedGame>();
            kept.Add(new PresimmedGame
            {
                Season = league.Season, Day = league.Day, GameId = own.Id, Events = r.Events,
                Result = new GameSummary
                {
                    HomeScore = r.HomeScore, AwayScore = r.AwayScore, Overtime = r.Overtime, Shootout = r.Shootout, Box = r.Box,
                    Played = new GameSummaryPlayed { By = by, Side = r.Side!, Difficulty = r.Difficulty },
                },
            });
            league.Presimmed = kept;
        }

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
                if (played > line.Shots || line.Shots > line.Attempts || line.PpGoals > line.PpOpps) wrong.Add($"{name}: the shots don't add up");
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
            }
            bool Known(string team) => team == of.Game.Home || team == of.Game.Away;
            if (b.Goals.Any(g => !Known(g.TeamId)) || b.Penalties.Any(p => !Known(p.TeamId))) wrong.Add("there's another team in it");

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
