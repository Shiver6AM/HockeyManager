using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What a step of the off-season did.</summary>
    public readonly struct OffseasonStep
    {
        /// <summary>Stages, or "review" before the first and "regular-season" after the last.</summary>
        public readonly string From, To, Note;

        internal OffseasonStep(string from, string to, string note) => (From, To, Note) = (from, to, note);
    }

    /// <summary>
    /// The summer between seasons: players age and develop and some retire, then the draft, a week to re-sign players, free
    /// agency and training camp, and the next season begins. <see cref="Step"/> moves it on, and waits for managers only when
    /// it isn't forced. The twin of sim-core's offseason.ts, with <see cref="Signings"/> and <see cref="FreeAgency"/>.
    /// </summary>
    public static class Offseason
    {
        public const double ResignDays = 7;

        public static string StageLabel(string stage) => stage switch
        {
            "fantasy-draft" => "Fantasy draft",
            "draft" => "Entry draft",
            "re-sign" => "Re-sign players",
            "free-agency" => "Free agency",
            _ => "Training camp",
        };

        // ---- The season is over ----

        private static void ArchiveCareers(League league)
        {
            var careers = league.CareerStats ??= new JsMap<List<CareerLine>>();
            foreach (var p in league.Players.Values())
            {
                var skater = league.SkaterStats.Or(p.Id, null!);
                var goalie = league.GoalieStats.Or(p.Id, null!);
                var minor = league.ProspectStats?.Or(p.Id, null!);
                if (skater == null && goalie == null && string.IsNullOrEmpty(p.TeamId) && minor == null) continue;
                var line = new CareerLine
                {
                    Season = league.Season, TeamId = p.TeamId, Age = Ratings.Age(p, league.Season), Overall = Ratings.Overall(p), Skater = skater, Goalie = goalie,
                    PlayoffSkater = league.PlayoffSkaterStats.Or(p.Id, null!), PlayoffGoalie = league.PlayoffGoalieStats.Or(p.Id, null!),
                };
                if (minor != null && minor.Gp > 0)
                {
                    line.Minor = minor;
                    line.OrgId = p.ProspectOf ?? p.TeamId;
                }
                if (!careers.TryGet(p.Id, out var lines)) careers[p.Id] = lines = new List<CareerLine>();
                lines.Add(line);
            }
        }

        internal static void Retire(League league, Player p)
        {
            var teamId = p.TeamId ?? p.ProspectOf;
            Team? team = null;
            if (!string.IsNullOrEmpty(teamId))
            {
                team = league.Teams[teamId!];
                team.Roster = team.Roster.Where(id => id != p.Id).ToList();
                team.Prospects = (team.Prospects ?? new List<string>()).Where(id => id != p.Id).ToList();
            }
            var career = league.CareerStats?.Or(p.Id, null!) ?? new List<CareerLine>();
            league.CareerStats?.Remove(p.Id);
            double gp = 0;
            foreach (var c in career) gp += (c.Skater?.Gp ?? 0) + (c.Goalie?.Gp ?? 0);
            var overall = Ratings.Overall(p);
            p.TeamId = null;
            p.ProspectOf = null;
            if (gp < 20 && overall < 70)
            {
                // He never really made it: dropped, to keep the save small.
                league.Players.Remove(p.Id);
                return;
            }
            var record = new RetiredPlayer { Id = p.Id, Name = Signings.Name(p), Pos = p.Pos, BirthYear = p.BirthYear, RetiredAfter = league.Season, LastTeamId = teamId, PeakOverall = overall, Career = career };
            foreach (var c in career) record.PeakOverall = Math.Max(record.PeakOverall, c.Overall);
            (league.Retired ??= new JsMap<RetiredPlayer>())[p.Id] = record;
            News.ConsiderForHallOfFame(league, record);
            var pro = Prospects.ProSeasons(career).Count;
            if (team != null && (overall >= 68 || pro >= 8)) Farm.Log(league, "retirement", team, p, $"{Signings.Name(p)} retires after {pro} season{(pro == 1 ? "" : "s")} (age {Js.Text(Ratings.Age(p, league.Season))})");
            p.Contract = null;
        }

        /// <summary>AI teams rethink their direction: the best contend and the worst rebuild.</summary>
        internal static void SetStrategies(League league, List<string> bestFirst)
        {
            for (var i = 0; i < bestFirst.Count; i++)
            {
                var c = league.Teams[bestFirst[i]].Controller;
                if (c.Kind == "ai") c.Strategy = i < 10 ? "contend" : i >= bestFirst.Count - 8 ? "rebuild" : "balanced";
            }
        }

        /// <summary>Contracts that end this summer, and what those players will ask.</summary>
        internal static JsMap<ContractOffer> Expiring(League league)
        {
            var expiring = new JsMap<ContractOffer>();
            foreach (var t in league.Teams.Values())
                foreach (var id in t.Roster)
                {
                    var p = league.Players[id];
                    if (p.Contract != null && p.Contract.YearsLeft <= 1) expiring[id] = Contracts.Asking(league, p);
                }
            return expiring;
        }

        /// <summary>The first step: careers recorded, players a year older, and the draft opened.</summary>
        private static void Open(League league, List<StandingsRow> table)
        {
            ArchiveCareers(league);
            SetStrategies(league, Js.Sort(table.ToList(), (a, b) => b.Pts - a.Pts).Select(r => r.TeamId).ToList());

            // Development and aging for everyone still playing. (How their seasons went is measured before anyone changes.)
            var rostered = new HashSet<string>(league.Teams.Values().SelectMany(t => t.Roster));
            var seasons = Performance.OfSeason(league);
            var development = new JsMap<(double, double)>();
            var performance = new JsMap<(double, double, List<double?>?)>();
            bool Active(Player p) => !(league.Retired?.Has(p.Id) ?? false) && p.DraftClass == null;
            foreach (var p in league.Players.Values())
            {
                if (!Active(p)) continue;
                var s = league.SkaterStats.Or(p.Id, null!);
                var g = league.GoalieStats.Or(p.Id, null!);
                var season = seasons.Or(p.Id, null!);
                if (season != null) performance[p.Id] = (season.Z, season.Bonus, Performance.Pack(season.Parts));
                development[p.Id] = Development.Summer(league, p, new Development.Usage
                {
                    Gp = s?.Gp ?? g?.Gp ?? 0, Toi = s != null && s.Gp != 0 ? s.Toi / s.Gp / 60 : 0, OnRoster = rostered.Contains(p.Id) && p.Farm != true, Performance = season?.Bonus ?? 0,
                });
            }
            AnchorTalent(league);

            // Sleepers who've broken out: late picks nobody saw coming.
            foreach (var p in league.Players.Values())
            {
                if (!(p.Hidden.Sleeper is double hidden) || hidden <= 0 || p.Draft == null || p.Draft.Round < 2 || Ratings.Overall(p) < 70) continue;
                var team = p.TeamId ?? p.ProspectOf;
                News.Add(league, "milestone",
                    $"Sleeper alert: {Signings.Name(p)}, a round-{Js.Text(p.Draft.Round)} pick (#{Js.Text(p.Draft.Overall)}) in {Js.Text(p.Draft.Season)}, has broken out ({Js.Text(Ratings.Overall(p))} OVR at {Js.Text(Ratings.Age(p, league.Season + 1))})",
                    string.IsNullOrEmpty(team) ? null : new List<string> { team! }, new List<string> { p.Id });
                p.Hidden.Sleeper = -hidden; // announced once (a negative value hides nothing)
            }

            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"retire:{Js.Text(league.Season)}"));
            foreach (var p in league.Players.Values())
            {
                if (!Active(p) || Careers.Is(league, p.Id)) continue; // (when a career ends is up to whoever plays it)
                var signed = p.Contract != null || !string.IsNullOrEmpty(p.ProspectOf);
                var chance = Development.RetirementChance(p, Ratings.Age(p, league.Season) + 1, signed) * (p.Contract != null && p.Contract.YearsLeft > 1 ? 0.5 : 1) * Sliders.Get(league, "retirement");
                if (rng.Chance(Math.Min(1, chance))) Retire(league, p);
            }

            var expiring = Expiring(league);
            var (draft, prospects) = Drafts.Create(league, table, league.Season, true);
            foreach (var p in prospects) league.Players[p.Id] = p;
            league.Negotiations = new JsMap<NegotiationState>();
            league.Offseason = new OffseasonState { Season = league.Season, Stage = "draft", Draft = draft, Expiring = expiring, Development = development, Performance = performance };
            league.Phase = "offseason";
        }

        /// <summary>
        /// Nudge every rating the same way so the league's talent keeps the average and spread it had when it was made.
        /// Everyone's standing against the others stays as it is.
        /// </summary>
        private static void AnchorTalent(League league, double strength = 0.6)
        {
            var set = league.Settings;
            if ((set.TalentAnchor ?? 0) == 0 || (set.TalentSpread ?? 0) == 0) return;
            (double Mean, double Spread) Talent(bool goalies) => Generator.Talent(league, !goalies, goalies);
            // Older leagues: today's talent is the anchor from now on.
            if (set.SkaterAnchor == null || set.GoalieAnchor == null)
            {
                var (sm, ss) = Talent(false);
                set.SkaterAnchor = new RatingAnchor { Mean = sm, Sd = ss };
                var (gm, gs) = Talent(true);
                set.GoalieAnchor = new RatingAnchor { Mean = gm, Sd = gs };
                return;
            }
            Func<double, double> Map(bool goalies, RatingAnchor target)
            {
                var (mean, sd) = Talent(goalies);
                var newMean = mean + (target.Mean - mean) * strength;
                var newSd = sd + (target.Sd - sd) * strength;
                var scale = sd > 0 ? newSd / sd : 1;
                return x => newMean + (x - mean) * scale;
            }
            var skaters = Map(false, set.SkaterAnchor);
            var goalies = Map(true, set.GoalieAnchor);
            foreach (var p in league.Players.Values())
            {
                var map = p.Pos == "G" ? goalies : skaters;
                double Moved(double x) => Js.Round(Math.Min(99, Math.Max(20, map(x))));
                if (p.Skater != null)
                {
                    for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++)
                        if (k != SkaterRating.Discipline) p.Skater[k] = Moved(p.Skater[k]);
                }
                else
                    for (var k = GoalieRating.Reflexes; k <= GoalieRating.Mental; k++) p.Goalie![k] = Moved(p.Goalie[k]);
                p.Hidden.Potential = Js.Round(Math.Min(99, Math.Max(Ratings.Overall(p), map(p.Hidden.Potential))));
            }
        }

        // ---- Stage by stage ----

        /// <summary>
        /// Move the off-season on. In the draft that's until a manager is on the clock; with <paramref name="force"/>, managers'
        /// choices are made for them and nothing waits.
        /// </summary>
        /// <param name="now">The time, in milliseconds since 1970, for the draft's clock.</param>
        public static OffseasonStep Step(League league, bool force, double now)
        {
            var step = Next(league, force, now);
            AiOffers.Day(league); // AI teams call managers through the re-signing week and free agency
            News.FromTransactions(league);
            return step;
        }

        private static OffseasonStep Next(League league, bool force, double now)
        {
            if (league.Phase != "offseason") throw new InvalidOperationException("Not in the offseason");
            var os = league.Offseason;
            if (os == null)
            {
                Open(league, Standings.Of(league));
                return new OffseasonStep("review", "draft", "Players aged and developed; the draft is open");
            }
            var from = os.Stage;
            switch (from)
            {
                case "fantasy-draft":
                {
                    var made = FantasyDrafts.Run(league, force);
                    if (FantasyDrafts.OnTheClock(league) != null) return new OffseasonStep(from, from, $"{made} fantasy picks made; a manager is on the clock");
                    return new OffseasonStep(from, FantasyDrafts.Finish(league), "The fantasy draft is complete");
                }
                case "draft":
                {
                    var d = os.Draft;
                    if (d.LotteryHeld == false)
                    {
                        Drafts.HoldLottery(league);
                        return new OffseasonStep(from, "draft", "The draft lottery has been drawn");
                    }
                    if (!force && d.Clock == null && d.Current < d.Picks.Count)
                    {
                        Drafts.StartClock(league, now);
                        return new OffseasonStep(from, "draft", "The draft is under way");
                    }
                    var made = Drafts.Run(league, force);
                    if (d.Current < d.Picks.Count)
                    {
                        if (d.Clock != null) Drafts.ResetClock(league, now);
                        return new OffseasonStep(from, "draft", $"{made} picks made; a manager is on the clock");
                    }
                    d.Clock = null;
                    FinishDraft(league);
                    Signings.AnswerPending(league);
                    os.Stage = "re-sign";
                    os.ResignDay = 1;
                    AiResignDay(league, 1);
                    return new OffseasonStep(from, "re-sign", $"Draft complete. The re-signing week is open (day 1 of {Js.Text(ResignDays)}).");
                }
                case "re-sign":
                {
                    // Offers made today are answered tomorrow.
                    var day = os.ResignDay ?? ResignDays;
                    if (day < ResignDays)
                    {
                        os.ResignDay = day + 1;
                        Signings.AnswerPending(league);
                        AiResignDay(league, day + 1);
                        return new OffseasonStep(from, "re-sign", $"Re-signing week: day {Js.Text(day + 1)} of {Js.Text(ResignDays)}");
                    }
                    Signings.AnswerPending(league, true);
                    var n = FinishResigning(league);
                    os.Stage = "free-agency";
                    return new OffseasonStep(from, "free-agency", $"{n} players re-signed");
                }
                case "free-agency":
                {
                    var day = FreeAgency.Today(os);
                    // Offer sheets are settled every day and decided every few days.
                    if (day % 3 == 0) RestrictedFreeAgents.ResolveSheets(league, day / 3);
                    else RestrictedFreeAgents.SettlePending(league);
                    var (signed, holdouts) = FreeAgency.Day(league);
                    if (day < FreeAgency.Days)
                        return new OffseasonStep(from, from, $"Free agency day {Js.Text(day)} of {Js.Text(FreeAgency.Days)}: {signed.Count} signed{(holdouts.Count > 0 ? $", {holdouts.Count} turned down every offer" : "")}");
                    RestrictedFreeAgents.HoldArbitration(league);
                    var n = FreeAgency.FillHoles(league);
                    os.Stage = "training-camp";
                    return new OffseasonStep(from, "training-camp", $"Free agency closes: {signed.Count} signed on the last day; {n} more depth signings");
                }
                default:
                {
                    TrainingCamp(league);
                    StartNewSeason(league);
                    var next = Js.Text(league.Season + 1);
                    return new OffseasonStep(from, "regular-season", $"The {Js.Text(league.Season)}-{next.Substring(Math.Min(2, next.Length))} season begins");
                }
            }
        }

        /// <summary>Undrafted players go back to junior, and out of the league's world.</summary>
        internal static void FinishDraft(League league)
        {
            var d = league.Offseason!.Draft;
            var drafted = new HashSet<string>(d.Picks.Where(p => p.PlayerId != null).Select(p => p.PlayerId!));
            foreach (var id in d.ClassIds)
            {
                if (drafted.Contains(id)) continue;
                league.Players.Remove(id);
                league.CareerStats?.Remove(id);
            }
            league.DraftClass = null;
        }

        // ---- Re-signing ----

        private static bool AiWantsBack(League league, Team team, Player p)
        {
            var overall = Ratings.Overall(p);
            var a = Ratings.Age(p, league.Season) + 1;
            var strategy = TradeBlocks.Strategy(team);
            if (strategy == "rebuild" && a >= 31 && overall < 78) return false;
            if (strategy == "contend" && overall >= 68) return true;
            if (overall >= 70) return true;
            if (a <= 24 && p.Hidden.Potential >= 70) return true;
            // Otherwise if he's better than the weakest who'd dress at his position.
            var g = Ratings.Group(p);
            var need = Farm.Dress(g);
            var peers = team.Roster.Select(id => league.Players[id]).Where(x => x.Id != p.Id && Ratings.Group(x) == g).Select(Ratings.Overall).OrderByDescending(x => x).ToList();
            return peers.Count < need || overall >= peers[need - 1] + 2;
        }

        /// <summary>How an AI team handles a player whose contract is up. The deal, or null to let him walk.</summary>
        private static ContractOffer? AiResign(League league, Team team, Player p, double room)
        {
            if (!AiWantsBack(league, team, p)) return null;
            var ask = league.Offseason!.Expiring[p.Id];
            var ours = Negotiation.AskFrom(league, p, team, ask);
            var value = Negotiation.AiValuation(league, team, p);
            // It opens at the lower of his value and his ask, then takes a counter if it can afford it.
            var first = new ContractOffer { Salary = Math.Min(ours.Salary, value), Years = ours.Years };
            if (first.Salary > room) return null;
            var r = Negotiation.Respond(league, p, team, first, general: ask);
            if (r.Result == "accept") return first;
            if (r.Result == "counter" && r.Counter!.Salary <= Math.Min(value * 1.1, room) && Negotiation.Respond(league, p, team, r.Counter, general: ask).Result == "accept") return r.Counter;
            return null;
        }

        /// <summary>AI teams work through their own during the week, the best players first.</summary>
        private static void AiResignDay(League league, double day)
        {
            var os = league.Offseason!;
            var decided = os.AiDecided ??= new JsMap<bool>();
            foreach (var team in league.Teams.Values())
            {
                if (team.Controller.Kind != "ai") continue;
                var ours = new List<Player>();
                foreach (var id in os.Expiring.Keys())
                    if (league.Players.TryGet(id, out var p) && p.TeamId == team.Id && p.Extension == null && !Careers.Is(league, id)) ours.Add(p);
                var today = Js.Sort(ours.Where(p => !decided.Has(p.Id)).ToList(), (a, b) => Ratings.Overall(b) - Ratings.Overall(a))
                    .Where((p, i) => day >= ResignDays || i % ResignDays < day || Rng.DeriveSeed(league.Seed, $"aiday:{p.Id}") % ResignDays < day).ToList();
                foreach (var p in today)
                {
                    decided[p.Id] = true;
                    if (p.Contract?.ExpiresAs == "RFA") continue; // settled when free agency opens
                    var deal = AiResign(league, team, p, Contracts.CapRoom(league, team));
                    if (deal == null) continue;
                    p.Extension = deal;
                    Farm.Log(league, "extension", team, p, $"{Signings.Name(p)} re-signs: {Signings.Terms(deal)}");
                }
            }
        }

        private static int FinishResigning(League league)
        {
            var os = league.Offseason!;
            var byTeam = new JsMap<List<string>>();
            foreach (var id in os.Expiring.Keys())
            {
                if (!league.Players.TryGet(id, out var p) || string.IsNullOrEmpty(p.TeamId)) continue; // retired or gone
                if (!byTeam.TryGet(p.TeamId!, out var ids)) byTeam[p.TeamId!] = ids = new List<string>();
                ids.Add(id);
            }
            // The room each has with nobody kept yet: they're added back below, best first.
            var rooms = new Dictionary<string, double>();
            foreach (var x in byTeam.Entries())
            {
                var free = Contracts.CapRoom(league, league.Teams[x.Key]);
                foreach (var id in x.Value) free += Contracts.CapHitIn(league, league.Players[id]);
                rooms[x.Key] = free;
            }
            // Every other contract has a year less to run now.
            foreach (var t in league.Teams.Values())
                foreach (var id in t.Roster)
                {
                    var c = league.Players[id].Contract;
                    if (c != null && !os.Expiring.Has(id)) c.YearsLeft = Math.Max(1, c.YearsLeft - 1);
                }
            var resigned = 0;
            foreach (var x in byTeam.Entries())
            {
                var team = league.Teams[x.Key];
                var human = team.Controller.Kind == "human";
                var room = rooms[x.Key];
                foreach (var id in Js.Sort(x.Value, (a, b) => Ratings.Overall(league.Players[b]) - Ratings.Overall(league.Players[a])))
                {
                    var p = league.Players[id];
                    var restricted = p.Contract?.ExpiresAs == "RFA";
                    // (Asked again after the assistant GM has had a go: he has talked with him by then.)
                    bool Undecided() => !os.Resign.Has(id) && !(league.Negotiations != null && league.Negotiations.TryGet(id, out var talks) && talks.TeamId == team.Id && talks.Attempts > 0);
                    var qualified = os.Qualified?.Or(id, false) ?? false;
                    ContractOffer? deal = null;
                    var byAssistant = false;
                    if (p.Extension != null) deal = p.Extension;
                    else if (Careers.Is(league, id)) deal = null; // (he's asked, and hasn't said yes)
                    else if (!human) deal = (os.AiDecided?.Or(id, false) ?? false) && !restricted ? null : AiResign(league, team, p, room);
                    // The assistant GM handles whoever a manager never got to. An explicit "let go" is respected.
                    else if (Undecided() && !qualified)
                    {
                        deal = AiResign(league, team, p, room);
                        byAssistant = deal != null;
                    }
                    if (deal == null && restricted)
                    {
                        // Qualifying is cheap: keep the rights to anyone useful, and to young players with upside.
                        bool AiWould() => (AiWantsBack(league, team, p) || Ratings.Age(p, league.Season) + 1 <= 24 && Drafts.ScoutedPotential(league, team.Id, p) >= 66 || Ratings.Overall(p) >= 64)
                            && RestrictedFreeAgents.AiWouldQualify(league, team, p);
                        if (Careers.Is(league, id) ? Talks.Wanted(league) : human ? qualified || Undecided() && AiWould() : AiWould())
                        {
                            // He stays on his qualifying offer for now; offer sheets and arbitration follow.
                            RestrictedFreeAgents.Open(league, team, p);
                            room -= p.Contract!.Salary;
                            continue;
                        }
                    }
                    if (deal != null)
                    {
                        Signings.Apply(league, p, deal);
                        room -= deal.Salary;
                        resigned++;
                        Farm.Log(league, "re-sign", team, p, $"{Signings.Name(p)} re-signs: {Signings.Terms(deal)}{(byAssistant ? " (assistant GM; no decision was made)" : "")}");
                        continue;
                    }
                    team.Roster = team.Roster.Where(y => y != id).ToList();
                    p.TeamId = null;
                    p.Contract = null;
                    Farm.Log(league, "departure", team, p, restricted ? $"{Signings.Name(p)} is not qualified and becomes an unrestricted free agent" : $"{Signings.Name(p)} leaves as a free agent");
                }
            }
            // Depth players looking for work join the pool, then everyone gets an asking price.
            AddJourneymen(league);
            foreach (var p in Rosters.FreeAgents(league)) os.FreeAgentAsks[p.Id] = Contracts.Asking(league, p);
            os.FaDay = 1;
            os.FaRound = null;
            os.Bids = new JsMap<JsMap<ContractOffer>>();
            os.FaClock = new JsMap<double>();
            os.FaHoldouts = new JsMap<double>();
            os.FaLog = new List<FaResult>();
            os.FaHoldoutLog = new List<FaHoldout>();
            return resigned;
        }

        private static void AddJourneymen(League league)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"fa-filler:{Js.Text(league.Season)}"));
            var have = Rosters.FreeAgents(league);
            var n = 0;
            foreach (var (g, target) in new[] { ('F', 45), ('D', 25), ('G', 10) })
                for (var i = have.Count(p => Ratings.Group(p) == g); i < target; i++)
                {
                    var pos = g == 'F' ? rng.Pick(new[] { "C", "LW", "RW" }) : g.ToString();
                    // Goalies are a little better than skaters: every team needs two.
                    var level = g == 'G' ? rng.Normal(64, 3) : rng.Normal(59, 3.5);
                    var p = Generator.Player(rng, pos, level, league.Season + 1, rng.Int(23, 31));
                    p.Id = $"f{Js.Text(league.Season)}-{n++}";
                    p.Contract = null;
                    league.Players[p.Id] = p;
                }
        }

        // ---- Training camp ----

        private static void TrainingCamp(League league)
        {
            var next = league.Season + 1;
            foreach (var team in league.Teams.Values())
            {
                var human = team.Controller.Kind == "human";
                List<Player> Kids()
                {
                    var kids = new List<Player>();
                    foreach (var id in team.Prospects ?? new List<string>())
                        if (league.Players.TryGet(id, out var p)) kids.Add(p);
                    return kids;
                }
                if (!human)
                    foreach (var p in Js.Sort(Kids(), (a, b) => Ratings.Overall(b) - Ratings.Overall(a)))
                    {
                        // Prospects who'd crack the lineup are promoted, and older ones with a future go to the farm.
                        var g = Ratings.Group(p);
                        var peers = Farm.NhlRoster(league, team).Where(x => Ratings.Group(x) == g).Select(Ratings.Overall).OrderByDescending(x => x).ToList();
                        var bar = peers.Count >= Farm.Dress(g) ? peers[Farm.Dress(g) - 1] : 0;
                        var age = Ratings.Age(p, next);
                        if (age >= 19 && Ratings.Overall(p) >= bar + 1) Signings.Promote(league, team, p);
                        else if (age >= 20 && team.Roster.Count < Farm.ContractMax - 2 && Drafts.ScoutedPotential(league, team.Id, p) >= 66) Signings.PromoteToFarm(league, team, p);
                    }
                // Those who aged out without a contract become free agents, and only so many are kept.
                foreach (var p in Kids())
                    if (Ratings.Age(p, next) >= 23) Signings.Release(league, team, p);
                var left = Js.Sort(Kids(), (a, b) => a.Hidden.Potential - b.Hidden.Potential);
                foreach (var p in left.Take(Math.Max(0, left.Count - Contracts.ProspectMax)).ToList()) Signings.Release(league, team, p);

                // Down to 23: the extra players go to the farm, keeping 12 forwards, 6 defensemen and 2 goalies.
                for (var roster = Farm.NhlRoster(league, team); roster.Count > Contracts.RosterMax; roster = Farm.NhlRoster(league, team))
                {
                    Player? cut = null;
                    double least = 0;
                    foreach (var p in roster)
                    {
                        var g = Ratings.Group(p);
                        if (roster.Count(x => Ratings.Group(x) == g) <= Farm.Dress(g) || Careers.Is(league, p.Id)) continue;
                        var cost = Ratings.Overall(p) + (Waivers.Needs(league, p) ? 1 : 0);
                        if (cut == null || cost < least) (cut, least) = (p, cost);
                    }
                    if (cut == null) break;
                    Waivers.AssignToFarm(league, team, cut);
                }
                Farm.TrimContracts(league, team, p => Signings.Release(league, team, p));
                if (human) continue;
                FillFarm(league, team);
                Rosters.AiMoves(league, team);
            }
        }

        /// <summary>AI farm teams sign depth to field a lineup, at the league minimum.</summary>
        private static void FillFarm(League league, Team team)
        {
            var farm = Farm.FarmRoster(league, team);
            foreach (var g in new[] { 'G', 'D', 'F' })
                for (var have = farm.Count(p => Ratings.Group(p) == g); have < Farm.Target(g) && team.Roster.Count < Farm.ContractMax - 1; have++)
                {
                    var p = Farm.Best(Rosters.FreeAgents(league).Where(x => Ratings.Group(x) == g && x.Injury == null && Ratings.Age(x, league.Season + 1) <= 30));
                    if (p == null) break;
                    Signings.Apply(league, p, new ContractOffer { Salary = Contracts.MinSalary, Years = 1 });
                    p.TeamId = team.Id;
                    p.Farm = true;
                    team.Roster.Add(p.Id);
                    league.Offseason?.FreeAgentAsks.Remove(p.Id);
                    Farm.Log(league, "signing", team, p, $"Signs {Signings.Name(p)} ({p.Pos}, {Js.Text(Ratings.Overall(p))} OVR) to a two-way deal with {Farm.AffiliateLabel(league, team)}");
                }
        }

        // ---- A new season ----

        private static void StartNewSeason(League league)
        {
            // Retired players and the long tail of unwanted free agents leave.
            foreach (var id in league.Retired?.Keys() ?? new List<string>()) league.Players.Remove(id);
            foreach (var p in Js.Sort(Rosters.FreeAgents(league), (a, b) => Ratings.Overall(b) - Ratings.Overall(a)).Skip(120).ToList()) league.Players.Remove(p.Id);
            Chemistry.ForgetGone(league);

            if (league.FreshStart == true)
            {
                // No season was played before this one: nothing to close.
                foreach (var t in league.Teams.Values()) t.Finances = new TeamFinances { Season = league.Season + 1 };
                league.FreshStart = null;
            }
            else Finances.CloseBooks(league);
            Staff.Summer(league);
            Skills.Summer(league);
            Scouting.Summer(league);
            league.Season += 1;
            league.Day = 0;
            league.Phase = "regular-season";
            league.Playoffs = null;
            league.Awards = new JsMap<AwardWinner>();
            league.SkaterStats = new JsMap<SkaterSeasonStats>();
            league.GoalieStats = new JsMap<GoalieSeasonStats>();
            league.PlayoffSkaterStats = new JsMap<SkaterSeasonStats>();
            league.PlayoffGoalieStats = new JsMap<GoalieSeasonStats>();
            league.ProspectStats = new JsMap<MinorLine>();
            league.Offseason = null;
            foreach (var t in league.Teams.Values())
                if (t.DeadCap != null) t.DeadCap = t.DeadCap.Where(d => d.UntilSeason >= league.Season).ToList();
            league.Negotiations = new JsMap<NegotiationState>();
            var grown = Contracts.CapGrowth(league);
            league.Settings.SalaryCap = Contracts.CapFor(league, league.Season + 1); // (what the summer went by)
            league.Settings.SalaryFloor = Js.Round(league.Settings.SalaryFloor * grown / 100_000) * 100_000;
            if (league.Transactions.Count > 1500) league.Transactions = league.Transactions.GetRange(league.Transactions.Count - 1500, 1500);

            // A summer heals most injuries.
            foreach (var p in league.Players.Values())
            {
                if (p.Injury == null) continue;
                p.Injury.DaysLeft -= 110;
                if (p.Injury.DaysLeft <= 0) p.Injury = null;
            }

            foreach (var team in league.Teams.Values())
            {
                Rosters.EnsureBodies(league, team);
                var valid = team.Lines.Skaters().Concat(team.Lines.Goalies).All(id => league.Players.TryGet(id, out var p) && p.TeamId == team.Id);
                if (team.Controller.Kind == "ai" || team.AutoLines == true || !valid) team.Lines = Rosters.CoachLines(league, team);
            }
            league.Schedule = ScheduleMaker.Build(league.Teams.Values(), new Rng(Rng.DeriveSeed(league.Seed, $"schedule:{Js.Text(league.Season)}")));
            Finances.SetOwnerGoals(league);
            // Next summer's draft class takes the ice now, so scouts can plan to follow it from opening night.
            Drafts.EnsureClass(league);
            if (league.NewsState != null) league.NewsState.Streaks = new JsMap<double>();
        }
    }
}
