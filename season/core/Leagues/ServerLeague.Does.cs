using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // What's done to a friends' league: each is one of the website's own questions, as its pages ask them.
    public sealed partial class ServerLeague
    {
        private sealed class Input
        {
            private readonly JsWriter _w = new JsWriter();
            public Input(string id)
            {
                _w.BeginObject();
                Add("leagueId", id);
            }
            public Input Add(string key, string? x) => Add(key, w =>
            {
                if (x == null) w.Null();
                else w.Value(x);
            });
            public Input Add(string key, double x) => Add(key, w => w.Value(x));
            public Input Add(string key, bool x) => Add(key, w => w.Value(x));
            public Input Add(string key, IEnumerable<string> x) => Add(key, w => w.List(x.ToList(), (to, s) => to.Value(s)));
            public Input Add(string key, Action<JsWriter> x)
            {
                _w.Key(key);
                x(_w);
                return this;
            }
            public string Done()
            {
                _w.EndObject();
                return _w.ToString();
            }
        }

        private Task<string> Ask(string what, Func<Input, Input>? with, bool change) => _site.Ask(what, (with == null ? new Input(Id) : with(new Input(Id))).Done(), change);

        /// <summary>Do something there, and bring the copy up to date.</summary>
        private async Task<string> Do(string what, Func<Input, Input>? with = null)
        {
            if (_progress?.Running == true) throw No(Busy);
            var answer = await Ask(what, with, true).ConfigureAwait(false);
            await Try().ConfigureAwait(false);
            return answer;
        }

        private Task About(string what, string playerId) => Do(what, i => i.Add("playerId", playerId));

        /// <summary>Do it to a copy first: for what to say about it, or what it comes to. What the rules don't allow is refused here.</summary>
        private Task<T> OnACopy<T>(Func<League, T> f) => Read(league => f(Another(league)));

        // ---- Deals ----

        private static Input Terms(Input i, string playerId, double salary, double years, bool twoWay)
        {
            var deal = Deal(salary, years, twoWay);
            i.Add("playerId", playerId).Add("salary", deal.Salary).Add("years", deal.Years);
            return twoWay ? i.Add("twoWay", true) : i;
        }

        private static OfferAnswer Answer(string json)
        {
            var a = Dict(json);
            var counter = a.TryGetValue("counter", out var c) ? c as Dictionary<string, object?> : null;
            return new OfferAnswer
            {
                Accepted = S(a, "result") == "accept", Over = S(a, "result") == "refuse", Waiting = S(a, "result") == "pending", Message = S(a, "message") ?? "", AttemptsLeft = N(a, "attemptsLeft"),
                CounterSalary = counter == null ? (double?)null : N(counter, "salary"), CounterYears = counter == null ? (double?)null : N(counter, "years"), CounterTwoWay = counter != null && B(counter, "twoWay"),
            };
        }

        public async Task<OfferAnswer> OfferExtension(string playerId, double salary, double years, bool twoWay = false) =>
            Answer(await Do("offseason.negotiate", i => Terms(i, playerId, salary, years, twoWay)).ConfigureAwait(false));

        public async Task<OfferAnswer> OfferFreeAgent(string playerId, double salary, double years, bool twoWay = false)
        {
            if (!await Read(league => league.Phase == "offseason" && league.Offseason?.Stage == "free-agency").ConfigureAwait(false))
                return Answer(await Do("offseason.negotiateFreeAgent", i => Terms(i, playerId, salary, years, twoWay)).ConfigureAwait(false));
            await Do("offseason.placeBid", i => Terms(i, playerId, salary, years, twoWay)).ConfigureAwait(false);
            return new OfferAnswer { Waiting = true, Message = await Read(league => BidIn(league, Man(league, playerId))).ConfigureAwait(false) };
        }

        public Task WithdrawBid(string playerId) => About("offseason.withdrawBid", playerId);
        public Task OfferSheet(string playerId, double salary, double years) => Do("offseason.tenderOfferSheet", i => Terms(i, playerId, salary, years, false));
        public Task WithdrawSheet(string playerId) => About("offseason.withdrawOfferSheet", playerId);
        public Task DecideSheet(string playerId, bool match) => Do("offseason.decideOfferSheet", i => i.Add("playerId", playerId).Add("match", match));
        public Task DeclineAward(string playerId) => About("offseason.walkAway", playerId);
        public Task ClaimWaiver(string playerId, bool on) => Do("offseason.claimWaiver", i => i.Add("playerId", playerId).Add("claim", on));
        public Task LetGo(string playerId, bool on) => Do("offseason.setResign", i => i.Add("playerId", playerId).Add("resign", !on));
        public Task Qualify(string playerId, bool on) => Do("offseason.setQualify", i => i.Add("playerId", playerId).Add("qualify", on));
        public async Task<int> QualifyEveryone(bool on) => (int)N(Dict(await Do("offseason.setQualifyAll", i => i.Add("qualify", on)).ConfigureAwait(false)), "changed");
        public Task WithdrawExtension(string playerId) => About("offseason.withdrawOffer", playerId);
        public Task AcceptCounter(string playerId) => About("offseason.acceptCounter", playerId);
        public Task SignProspect(string playerId, bool toFarm) => About(toFarm ? "offseason.signToFarm" : "offseason.promote", playerId);
        public Task Release(string playerId) => About("offseason.release", playerId);

        // ---- Up, down and the lines ----

        public async Task<string> SendDown(string playerId)
        {
            var said = await OnACopy(league => Down(league, playerId)).ConfigureAwait(false);
            await About("offseason.sendDown", playerId).ConfigureAwait(false);
            return said;
        }

        public Task CallUp(string playerId, string? sendDownId = null) => Do("offseason.callUp", i => sendDownId == null ? i.Add("playerId", playerId) : i.Add("playerId", playerId).Add("sendDownId", sendDownId));

        public Task CoachSetsLines() => Do("data.setAutoLines", i => i.Add("enabled", true));

        /// <summary>He sets them, calling up whoever he needs, and then leaves them alone.</summary>
        public async Task FillInLines()
        {
            await Ask("data.setAutoLines", i => i.Add("enabled", true), true).ConfigureAwait(false);
            await Do("data.setAutoLines", i => i.Add("enabled", false)).ConfigureAwait(false);
        }

        public Task SetLines(Lines lines) => Do("data.setLines", i => i.Add("lines", lines.Write));

        public async Task FillInUnits() => await SetLines(await OnACopy(league =>
        {
            BestUnits(league);
            return Ours(league).Lines;
        }).ConfigureAwait(false)).ConfigureAwait(false);

        public async Task<string> Place(string playerId, string? where, string? position)
        {
            var (said, pins) = await OnACopy(league => (PlaceHim(league, playerId, where, position), Ours(league).LinePins ?? new JsMap<LinePin>())).ConfigureAwait(false);
            await Do("data.setLinePins", i => i.Add("pins", w => w.Map(pins, (to, pin) => pin.Write(to)))).ConfigureAwait(false);
            return said;
        }

        public Task PlaceNobody() => Do("data.setLinePins", i => i.Add("pins", w => w.Map(new JsMap<LinePin>(), (to, pin) => pin.Write(to))));

        private async Task Systems(Action<League> how)
        {
            var tactics = await OnACopy(league =>
            {
                how(league);
                return Ours(league).Tactics;
            }).ConfigureAwait(false);
            if (tactics != null) await Do("data.setTactics", i => i.Add("tactics", tactics.Write)).ConfigureAwait(false);
        }

        public Task SetSystem(string group, string choice) => Systems(league => SetSystem(league, Ours(league), group, choice));
        public Task CoachPicksSystems() => Systems(CoachesSystems);
        public Task SetLook(string playerId, string? look) => Do("data.setLook", i => i.Add("playerId", playerId).Add("look", string.IsNullOrEmpty(look) ? null : look));

        /// <summary>
        /// What the player's own team wears from now on, for everybody in the league: a design as match.schema.json has it, or null for what the
        /// team started with. The pictures it shows that the league hasn't got are sent first.
        /// </summary>
        /// <param name="pictures">The ids of all of them.</param>
        /// <param name="png">A picture's file in base64. Null if it isn't on this computer.</param>
        public async Task SaveDesign(string? design, IReadOnlyList<string> pictures, Func<string, string?> png)
        {
            if (_progress?.Running == true) throw No(Busy);
            if (pictures.Count > 0)
            {
                var missing = Dict(await Ask("design.missing", i => i.Add("ids", pictures), false).ConfigureAwait(false));
                foreach (var id in (missing.TryGetValue("ids", out var ids) ? ids as List<object?> : null) ?? new List<object?>())
                {
                    var file = png((string)id!) ?? throw No("One of its pictures isn't on this computer.");
                    if (file.Length > MostPicture) throw No("One of its pictures has too much detail for the website, which takes 3 MB. Bring in a smaller one.");
                    await Ask("design.addPicture", i => i.Add("png", file), true).ConfigureAwait(false);
                }
            }
            await Do("design.save", i => i.Add("json", design)).ConfigureAwait(false);
        }

        /// <summary>The largest picture the website takes (PICTURE_LIMITS there), in base64.</summary>
        private const int MostPicture = 4 * 1024 * 1024;

        /// <summary>A picture that a design of the league's shows: its file in base64, or null if the league hasn't got it.</summary>
        public async Task<string?> Picture(string id) => S(Dict(await Ask("design.picture", i => i.Add("id", id), false).ConfigureAwait(false)), "png");

        // ---- Staff and scouts ----

        public async Task<double> HireStaff(string id)
        {
            var (cost, kind) = await OnACopy(league =>
            {
                var of = league.StaffPool?.Exists(s => s.Id == id) == true ? "Staff" : league.ScoutPool?.Exists(s => s.Id == id) == true ? "Scout" : "SkillsCoach";
                return (Hire(league, id), of);
            }).ConfigureAwait(false);
            await Do("life.hire" + kind, i => i.Add(kind switch { "Staff" => "staffId", "Scout" => "scoutId", _ => "coachId" }, id)).ConfigureAwait(false);
            return cost;
        }

        public async Task<double> ReleaseStaff(string id)
        {
            var (cost, scout) = await OnACopy(league =>
            {
                var is1 = Ours(league).Scouts?.Exists(s => s.Id == id) == true;
                return (LetGoOf(league, id), is1);
            }).ConfigureAwait(false);
            await Do(scout ? "life.releaseScout" : "life.releaseSkillsCoach", i => i.Add(scout ? "scoutId" : "coachId", id)).ConfigureAwait(false);
            return cost;
        }

        public Task SetCoachPlan(string coachId, bool auto, IReadOnlyList<(string PlayerId, string Skill)> players) => Do("life.setCoachPlan", i => i.Add("coachId", coachId).Add("auto", auto)
            .Add("assignments", w => w.List(players.ToList(), (to, p) => new CoachAssignment { PlayerId = p.PlayerId, Skill = p.Skill }.Write(to))));

        public Task AssignScout(string scoutId, string region) => Do("life.assignScout", i => i.Add("scoutId", scoutId).Add("region", region));

        private Task<string> TheirLeague(IReadOnlyList<string> playerIds) => Read(league => MinorLeague.Of(league, Man(league, playerIds[0])).League);

        public async Task FollowProspects(string scoutId, IReadOnlyList<string> playerIds)
        {
            if (playerIds.Count == 0) throw No("Pick at least one prospect");
            var of = await TheirLeague(playerIds).ConfigureAwait(false);
            await Do("life.assignScoutTargets", i => i.Add("scoutId", scoutId).Add("league", of).Add("playerIds", playerIds)).ConfigureAwait(false);
        }

        public async Task PlanTrips(string scoutId, IReadOnlyList<(double Weeks, string Where, IReadOnlyList<string>? Players)> trips)
        {
            if (trips.Count == 0)
            {
                await Do("life.clearScoutPlan", i => i.Add("scoutId", scoutId)).ConfigureAwait(false);
                return;
            }
            var legs = new List<ScoutLeg>();
            foreach (var t in trips)
                legs.Add(new ScoutLeg
                {
                    Weeks = t.Weeks, Assignment = t.Where,
                    Targets = t.Where == "players" && t.Players is { Count: > 0 } ids ? new ScoutTargets { League = await TheirLeague(ids).ConfigureAwait(false), Ids = ids.ToList() } : null,
                });
            await Do("life.setScoutPlan", i => i.Add("scoutId", scoutId).Add("legs", w => w.List(legs, (to, leg) => leg.Write(to)))).ConfigureAwait(false);
        }

        // ---- Trades ----

        private async Task<DealRow> Deal(string json)
        {
            var id = S(Dict(json), "id");
            return await Read(league => DealRow.Of(league, Ours(league), league.Trades?.Find(t => t.Id == id) ?? throw No("That offer isn't there any more"))).ConfigureAwait(false);
        }

        public async Task<DealRow> OfferDeal(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get) => await Deal(await Do("trades.propose", i => i.Add("partner", teamId)
            .Add("give", w => w.List(Parts(give), (to, a) => a.Write(to))).Add("get", w => w.List(Parts(get), (to, a) => a.Write(to)))).ConfigureAwait(false)).ConfigureAwait(false);

        public async Task<DealRow> AnswerDeal(string id, bool accept) => await Deal(await Do("trades.respond", i => i.Add("tradeId", id).Add("accept", accept)).ConfigureAwait(false)).ConfigureAwait(false);
        public Task ReviewDeal(string id, bool approve) => Do("trades.review", i => i.Add("tradeId", id).Add("approve", approve));
        public Task SetReview(bool on) => Do("trades.setReview", i => i.Add("review", on ? "commissioner" : "none"));
        public Task WithdrawDeal(string id) => Do("trades.withdraw", i => i.Add("tradeId", id));

        public Task SetTradeBlock(IReadOnlyList<string> assets, IReadOnlyList<string> needs, string note) => Do("trades.setBlock", i =>
        {
            i.Add("players", assets.Where(a => !a.Contains(':'))).Add("picks", assets.Where(a => a.Contains(':'))).Add("needs", needs);
            return string.IsNullOrWhiteSpace(note) ? i : i.Add("note", note.Trim());
        });

        // ---- Drafts ----

        public Task RunDraft(DraftMove move) => move == DraftMove.Lottery ? Do("offseason.holdLottery", i => i.Add("live", false)) : Do("offseason.draftControl", i => i.Add("action", move switch
        {
            DraftMove.Start => "start", DraftMove.ToMe => "skip", DraftMove.Finish => "finish", DraftMove.Pause => "pause", _ => "resume",
        }));

        public Task MakePick(string playerId) => About("offseason.makePick", playerId);
        public Task SetDraftList(IReadOnlyList<string> playerIds) => Do("offseason.setDraftList", i => i.Add("playerIds", playerIds.Distinct().Take(MostWatched)));
        public Task WatchProspect(string playerId, bool on) => Do("offseason.setWatch", i => i.Add("playerId", playerId).Add("watched", on));
        public Task RunFantasy() => Do("offseason.proceed");
        public Task FantasyPick(string playerId) => About("offseason.fantasyPick", playerId);
        public Task FantasyAuto(bool on) => Do("offseason.setFantasyAuto", i => i.Add("enabled", on));
        public Task FantasyList(IReadOnlyList<string> playerIds) => Do("offseason.setFantasyList", i => i.Add("playerIds", playerIds.Distinct().Take(200)));

        // ---- The league ----

        public Task ClaimTeam(string teamId) => Do("leagues.claimTeam", i => i.Add("teamId", teamId));
        public Task ReleaseTeam() => Do("leagues.releaseTeam");
        public Task SetHelper(string member, bool on) => Do("leagues.setCoCommissioner", i => i.Add("userId", member).Add("value", on));
        public Task TakeTeam(string member) => Do("leagues.releaseTeam", i => i.Add("userId", member));
        public Task NewInvite() => Do("leagues.regenerateInvite");
        public Task SetClock(LeagueClock? clock) => Do("leagues.updateAdvance", i => i.Add("advance", w =>
        {
            w.BeginObject();
            w.Key("mode");
            w.Value(clock == null ? "commissioner" : "scheduled");
            if (clock != null)
            {
                w.Key("cron");
                w.Value(clock.Cron);
                w.Key("timezone");
                w.Value(clock.Zone);
                w.Key("daysPerTick");
                w.Value(clock.Days);
                w.Key("advanceEarlyWhenAllReady");
                w.Value(clock.Early);
            }
            w.EndObject();
        }));
        public Task SetReady(bool ready) => Do("sim.setReady", i => i.Add("ready", ready));
        public Task SetDeadline(double? day) => Do("leagues.setDeadline", i => i.Add("day", w =>
        {
            if (day is double d) w.Value(d);
            else w.Null();
        }));

        public async Task SetPlaying(bool on, string easiest, double shortest, double? hours = null, bool? versus = null)
        {
            var was = await Read(league => league.Settings.Playable).ConfigureAwait(false);
            await Do("play.updateRules", i => i.Add("rules", new PartialPlayableRules { On = on, MinDifficulty = easiest, MinMinutes = shortest, Hours = hours ?? was?.Hours ?? 3, VersusManagers = versus ?? was?.VersusManagers ?? false }.Write)).ConfigureAwait(false);
        }

        public Task UpdateSimSettings(IReadOnlyDictionary<string, double> values) => Do("leagues.updateSimSettings", i => i.Add("sim", w =>
        {
            w.BeginObject();
            foreach (var x in values)
            {
                w.Key(x.Key);
                w.Value(x.Value);
            }
            w.EndObject();
        }));

        // ---- Games ----

        /// <summary>Everybody can watch those at once: the one that's on, or else a new one the others can join.</summary>
        public async Task<WatchedGame> Watch(double gameId)
        {
            var state = await OnNow(null).ConfigureAwait(false);
            if (state.Count > 0 && N(state, "gameId") != gameId && !B(state, "done")) throw No($"{S(state, "host")} is showing another game now. Join that one, or wait until it's over.");
            if (state.Count == 0 || N(state, "gameId") != gameId)
            {
                await Do("simcast.start", i => i.Add("gameId", gameId)).ConfigureAwait(false);
                state = await OnNow(null).ConfigureAwait(false);
            }
            var w = await Read(league =>
            {
                var game = league.Schedule.Find(g => g.Id == gameId) ?? throw No("That game isn't there any more");
                var table = RecordInfo.Table(league);
                return new WatchedGame { Game = GameInfo.Of(league, game), Home = table.Find(r => r.Team.Id == game.Home)!, Away = table.Find(r => r.Team.Id == game.Away)!, Series = S(state, "seriesNote"), Playoffs = B(state, "playoff"), Shared = new SharedWatch() };
            }).ConfigureAwait(false);
            await Take(w, state).ConfigureAwait(false);
            return w;
        }

        private async Task<Dictionary<string, object?>> OnNow(WatchedGame? have) => Dict(await Ask("simcast.state", i =>
        {
            i.Add("app", true);
            return have == null ? i : i.Add("sid", have.Shared!.Sid).Add("after", have.Plays.Count);
        }, false).ConfigureAwait(false));

        public async Task WatchOn(WatchedGame game)
        {
            if (game.Shared != null) await Take(game, await OnNow(game).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public Task RunWatch(string what, double speed = 0) => Ask("simcast.control", i => what == "speed" ? i.Add("action", what).Add("speed", speed) : i.Add("action", what), true);

        /// <summary>Add what the website said of it to what's here.</summary>
        private Task Take(WatchedGame w, Dictionary<string, object?> state) => Read(league =>
        {
            var s = w.Shared!;
            if (state.Count == 0 || s.Sid != "" && S(state, "sid") != s.Sid)
            {
                s.Gone = true;
                return true;
            }
            var app = state.TryGetValue("app", out var x) && x is Dictionary<string, object?> known ? known : throw No("The website doesn't know this version of the game yet");
            static List<string> Names(Dictionary<string, object?> of, string key) => of.TryGetValue(key, out var l) && l is List<object?> list ? list.OfType<string>().ToList() : new List<string>();
            static List<double> Numbers(Dictionary<string, object?> of, string key) => of.TryGetValue(key, out var l) && l is List<object?> list ? list.OfType<double>().ToList() : new List<double>();
            (s.Sid, s.Host, s.Watching) = (S(state, "sid") ?? "", S(state, "host") ?? "", Names(state, "viewers"));
            (s.At, s.Pace, s.Shown, s.Speed) = (N(app, "at"), N(app, "pace"), N(state, "progress"), N(state, "speed"));
            (s.Paused, s.Done, s.Runs) = (B(state, "paused"), B(state, "done"), B(state, "canControl"));
            if (app.TryGetValue("dressed", out var d) && d is Dictionary<string, object?> dressed)
            {
                (w.HomeMen, w.AwayMen) = (Names(dressed, "home"), Names(dressed, "away"));
                foreach (var id in w.HomeMen.Concat(w.AwayMen).Where(league.Players.Has)) w.Men[id] = HomePage.Named(league, id)!;
            }
            // (Asked twice before the first answer came, a play would be here already.)
            var skip = w.Plays.Count - (int)N(state, "from");
            // (New lists each time: the page is reading the old ones.)
            var plays = w.Plays.ToList();
            foreach (var (p, who) in All(state, "plays").Zip(All(app, "who"), (p, who) => (p, who)).Skip(Math.Max(0, skip)))
                plays.Add(new PlayRow
                {
                    Period = N(p, "period"), Clock = N(p, "clock"), T = N(p, "t"), Kind = S(p, "type") ?? "", Text = S(p, "text") ?? "", Home = S(p, "side") is { } side ? side == "home" : (bool?)null,
                    By = S(who, "by"), To = S(who, "to"), Helped = Names(who, "helped"), Minutes = N(who, "minutes"), X = p.TryGetValue("x", out var px) ? px as double? : null, Y = p.TryGetValue("y", out var py) ? py as double? : null,
                    HomeScore = N(p, "homeScore"), AwayScore = N(p, "awayScore"), HomeShots = N(p, "homeShots"), AwayShots = N(p, "awayShots"), HomeBox = Numbers(who, "home"), AwayBox = Numbers(who, "away"),
                    HomePulled = S(who, "pulled") is { } pulled ? pulled == "home" : (bool?)null,
                });
            w.Plays = plays;
            w.Ended = All(app, "ended").ToDictionary(m => S(m, "id") ?? "", m => (N(m, "pm"), N(m, "toi")));
            return true;
        });
        public Task<string> WatchOnIce(double gameId, double? from) => Task.FromException<string>(No("In a friends' league, only your own game can be watched in 3D"));
        public Task BookWatched(string result) => Task.FromException(No("In a friends' league, only your own game can be watched in 3D"));

        /// <summary>From here the league waits for the result, for as long as its rules say.</summary>
        public async Task<string> PlayOwnGame(string level, double minutes, IReadOnlyList<Chair>? people = null)
        {
            var id = await Read(league => (PlayedGames.Next(league, Ours(league)) ?? throw No("Your team has no game to play")).Id).ConfigureAwait(false);
            var r = new JsReader(await Do("play.open", i =>
            {
                i.Add("gameId", id).Add("difficulty", level).Add("minutes", minutes).Add("version", _match);
                return people == null ? i : i.Add("people", w => Chair.Write(w, people));
            }).ConfigureAwait(false));
            r.BeginObject();
            while (r.NextKey() is string key)
                if (key == "setup") return r.Raw();
                else r.Raw();
            throw No("The website didn't send the game");
        }

        public async Task BookOwnGame(string result)
        {
            var id = await Read(league => (PlayedGames.Next(league, Ours(league)) ?? throw No("Your team has no game to play")).Id).ConfigureAwait(false);
            await Do("play.submit", i => i.Add("gameId", id).Add("result", w => w.Raw(result))).ConfigureAwait(false);
        }

        public Task GiveToSim(double gameId) => Do("play.release", i => i.Add("gameId", gameId));
        public Task CallOff(double gameId) => Do("play.release", i => i.Add("gameId", gameId).Add("unstarted", true));
        public Task Answer(double gameId, bool agreed) => Do("play.answer", i => i.Add("gameId", gameId).Add("agreed", agreed));

        // ---- Moving it on ----

        public async Task<AdvanceProgress> Advance(AdvanceTarget target)
        {
            if (_progress?.Running == true) throw No("The league is already simming");
            var started = Dict(await Ask("sim.advance", i => i.Add("target", w =>
            {
                w.BeginObject();
                w.Key(target.To == null ? "days" : "to");
                if (target.To == null) w.Value(target.Days);
                else w.Value(target.To);
                w.EndObject();
            }).Add("background", true), true).ConfigureAwait(false));
            var id = S(started, "jobId") ?? "";
            _heard = Environment.TickCount;
            while (!_closed)
            {
                var news = _news;
                if (_job == id && _progress is { Running: false }) break;
                if (await Task.WhenAny(news.Task, Task.Delay(2000)).ConfigureAwait(false) == news.Task || Environment.TickCount - _heard < 4000) continue;
                // Not a word: ask. (A sim that's over is still told of for a minute.)
                try
                {
                    if (Dict(await Ask("sim.status", null, false).ConfigureAwait(false)) is { Count: > 0 } job) Job(job);
                    else break;
                }
                catch (InvalidOperationException)
                {
                    // (The connection. It goes on there.)
                }
            }
            await Try().ConfigureAwait(false);
            return _progress ?? new AdvanceProgress { Status = "done" };
        }

        public async void CancelAdvance()
        {
            try
            {
                await Ask("sim.cancel", null, true).ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
                // (It has ended by itself, or isn't the player's to stop.)
            }
        }

        public async Task<List<AdvanceEntry>> AdvanceLog() => (new JsReader(await Ask("sim.log", null, false).ConfigureAwait(false)).Any() as List<object?> ?? new List<object?>()).OfType<Dictionary<string, object?>>().Select(x => new AdvanceEntry
        {
            FromDay = N(x, "fromDay"), ToDay = N(x, "toDay"), Games = N(x, "games"), At = When(S(x, "at")), Phases = x.TryGetValue("phaseChanges", out var p) && p is List<object?> all ? all.OfType<string>().ToList() : new List<string>(),
        }).ToList();

        private static double When(string? at) =>
            DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var x) ? x.ToUnixTimeMilliseconds() : 0;

        // ---- Notices ----

        public async Task<List<Notice>> Notices(int limit = 40) => All(Dict(await Ask("life.notifications", null, false).ConfigureAwait(false)), "items").Take(limit).Select(x => new Notice
        {
            Id = N(x, "id"), Kind = S(x, "kind") ?? "", Text = S(x, "text") ?? "", Link = S(x, "link"), At = When(S(x, "at")), Read = B(x, "read"),
            Players = All(x, "players").Select(p => (S(p, "id") ?? "", S(p, "name") ?? "")).ToList(),
        }).ToList();

        public Task MarkRead(double? id = null) => Do("life.markRead", i => id is double one ? i.Add("id", one) : i);
    }
}
