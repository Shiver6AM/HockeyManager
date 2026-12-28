using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Whole years of a league played out to compare with the TypeScript engine: the twin of tools/season-years.ts, which says
    /// what the words describing a league mean, and does the same things in the same order.
    /// </summary>
    public static class ReferenceYears
    {
        /// <summary>The league in season/fixtures/years.txt.</summary>
        public const string Fixture = "2 1 draft managed";

        private static readonly string[] RegionIds = { "auto", "west", "ontario", "usa", "sweden", "russia", "atlantis" };
        private static readonly string[] NeedTags = { "C", "W", "D", "G", "young", "prospects", "picks", "veteran", "cap-space", "luck" };

        private static string Json(Action<JsWriter> write)
        {
            var w = new JsWriter();
            write(w);
            return w.ToString();
        }

        private static string List<T>(IEnumerable<T> items) where T : JsObject => Json(w => w.List(items.ToList(), (x, o) => o.Write(x)));

        private static IEnumerable<T> Last<T>(List<T>? items, int n) => items == null ? Enumerable.Empty<T>() : items.Skip(Math.Max(0, items.Count - n));

        /// <summary>One manager's turn.</summary>
        private sealed class Manager
        {
            private readonly League L;
            private readonly Team T;
            private readonly Rng rng;
            private readonly double now;
            private readonly List<string> log;
            private bool any;

            public Manager(League league, Team team, Rng rng, double now, List<string> log) => (L, T, this.rng, this.now, this.log) = (league, team, rng, now, log);

            private void Act(string what, Func<string?> f)
            {
                string said;
                try
                {
                    said = f() ?? "done";
                }
                catch (InvalidOperationException e)
                {
                    said = e.Message;
                }
                log.Add($"{T.Id} {what}: {said}");
            }

            /// <summary>Try something now and then, with one of a list (if there are any).</summary>
            private void Maybe<T1>(double chance, string what, List<T1> from, Func<T1, string?> f)
            {
                if (!rng.Chance(chance) || from.Count == 0) return;
                var x = rng.Pick(from);
                Act(what, () => f(x));
            }

            private void Maybe<T1>(double chance, string what, List<T1> from, Action<T1> f) => Maybe(chance, what, from, x =>
            {
                f(x);
                return null;
            });

            private static readonly List<int> Once = new List<int> { 0 };

            private List<Player> Players(IEnumerable<string> ids)
            {
                var players = new List<Player>();
                foreach (var id in ids)
                    if (L.Players.TryGet(id, out var p)) players.Add(p);
                return players;
            }

            private List<T1> Times<T1>(double n, Func<T1> f)
            {
                var items = new List<T1>();
                for (var i = 0; i < n; i++) items.Add(f());
                return items;
            }

            private ContractOffer OfferNear(ContractOffer ask)
            {
                var salary = Js.Round(ask.Salary * (0.75 + rng.Next() * 0.35) / 25_000) * 25_000;
                var years = ask.Years + rng.Int(-1, 1);
                return new ContractOffer { Salary = salary, Years = years, TwoWay = rng.Chance(0.2) ? true : (bool?)null };
            }

            public void Turn()
            {
                var os = L.Offseason;
                DraftDay(os);
                if (os?.Stage == "fantasy-draft") return; // (nobody has a roster yet)
                any = T.Roster.Count > 0; // (it can all be traded away)
                TradeTalks();
                Employees();
                ContractTalks(os);
                if (L.Fantasy == null || L.Fantasy.Done == true) RosterMoves(os);
                if (rng.Chance(0.02)) T.AutoLines = rng.Chance(0.6);
                Maybe(0.05, "watch", LeagueYear.Upcoming(L), g =>
                {
                    var (_, result, events) = LeagueYear.Presim(L, g.Id);
                    return $"{Js.Text(result.HomeScore)}-{Js.Text(result.AwayScore)} in {events.Count} events";
                });
                Maybe(0.05, "ask about", L.Players.Values(), p =>
                {
                    var i = Negotiation.InterestIn(L, p, T);
                    var t = Negotiation.Term(L, p);
                    var said = new List<string> { string.Join("/", Negotiation.Priorities(p)), Js.Text(i.Score), i.Label, Js.Text(i.Utility) };
                    said.AddRange(i.Factors.Select(f => $"{f.Label} {Js.Text(f.Effect)}"));
                    said.AddRange(new[] { Js.Text(t.MoneyWeight), Js.Text(t.ShortPenalty), Js.Text(t.LongEffect), t.Label });
                    said.AddRange(Negotiation.PriceByTerm(L, p, T).Select(x => Js.Text(x.Salary)));
                    return string.Join(", ", said);
                });
            }

            private void DraftDay(OffseasonState? os)
            {
                var fantasy = FantasyDrafts.OnTheClock(L);
                if (fantasy != null)
                {
                    Maybe(0.1, "fantasy list", Once, _ =>
                    {
                        var pool = FantasyDrafts.Available(L);
                        (L.Fantasy!.Lists ??= new JsMap<List<string>>())[T.Id] = Times(5, () => rng.Pick(pool).Id);
                        L.Fantasy.Auto[T.Id] = rng.Chance(0.4);
                    });
                    if (fantasy.TeamId == T.Id) Maybe(0.9, "fantasy pick", FantasyDrafts.Available(L), p => FantasyDrafts.Pick(L, T.Id, p.Id));
                }
                if (os?.Stage != "draft") return;
                Maybe(0.1, "draft list", Once, _ => { (os.DraftLists ??= new JsMap<List<string>>())[T.Id] = Times(10, () => rng.Pick(os.Draft.ClassIds)); });
                var up = Drafts.OnTheClock(L);
                if (up != null) Maybe(up.TeamId == T.Id ? 0.9 : 0.01, "draft", Drafts.Available(L).Take(40).ToList(), p => Drafts.MakePick(L, T.Id, p.Id));
                if (os.Draft.Clock != null) Maybe(os.Draft.Clock.Paused != null ? 0.3 : 0.01, "pause", new List<bool> { true, false }, on => Drafts.PauseClock(L, now, on));
            }

            private void TradeTalks()
            {
                foreach (var t in (L.Trades ?? new List<TradeProposal>()).Where(x => x.Status == "pending" || x.Status == "awaiting-approval").ToList())
                {
                    if (!rng.Chance(0.25)) continue;
                    Act(t.Id, () =>
                    {
                        if (t.Status == "awaiting-approval") Trades.Review(L, t.Id, rng.Chance(0.7));
                        else if (t.ToTeam == T.Id || rng.Chance(0.1)) Trades.Respond(L, t.Id, T.Id, rng.Chance(0.6));
                        else Trades.Withdraw(L, t.Id, T.Id);
                        return $"{t.Status} {t.Note}";
                    });
                }
                Maybe(0.12, "trade", L.Teams.Values().Where(t => t.Id != T.Id).ToList(), other =>
                {
                    List<TradeAsset> Some(Team team)
                    {
                        var assets = new List<TradeAsset>();
                        for (var n = rng.Int(1, 2); n > 0; n--)
                        {
                            var kind = rng.Next();
                            if (kind < 0.55 && team.Roster.Count > 0)
                            {
                                var a = Trades.PlayerAsset(rng.Pick(team.Roster));
                                if (rng.Chance(0.15)) a.Retain = rng.Pick(new[] { 0.25, 0.5, 0.6 });
                                assets.Add(a);
                            }
                            else if (kind < 0.75 && team.Prospects?.Count > 0) assets.Add(Trades.PlayerAsset(rng.Pick(team.Prospects)));
                            else
                            {
                                var picks = Trades.PicksOf(L, team.Id);
                                if (picks.Count > 0) assets.Add(Trades.PickAsset(rng.Pick(picks)));
                            }
                        }
                        return assets;
                    }
                    var give = Some(T);
                    var get = Some(other);
                    var t = Trades.Propose(L, T.Id, other.Id, give, get);
                    var said = $"{t.Status} {t.Note}";
                    if (t.Status != "rejected") return said;
                    var ask = Trades.Ask(L, other.Id, T.Id, give, get);
                    if (ask == null) return said;
                    said += $" They ask for {string.Join(" and ", ask.Select(a => Trades.Describe(L, a)))}.";
                    if (rng.Chance(0.6)) said += $" {Trades.Propose(L, T.Id, other.Id, give.Concat(ask).ToList(), get).Status}";
                    return said;
                });
                Maybe(0.04, "block", any && Trades.PicksOf(L, T.Id).Count > 0 ? Once : new List<int>(), _ =>
                {
                    var b = new TradeBlock { Players = new List<string> { rng.Pick(T.Roster), rng.Pick(T.Roster), rng.Pick(L.Players.Keys()) }, Picks = new List<string> { rng.Pick(Trades.PicksOf(L, T.Id)) } };
                    b.Needs = new List<string> { rng.Pick(NeedTags), rng.Pick(NeedTags) };
                    b.Note = string.Concat(Times(rng.Int(1, 15), () => "Make me an offer. "));
                    TradeBlocks.Set(L, T, b);
                });
            }

            private void Employees()
            {
                Maybe(0.02, "hire staff", L.StaffPool ?? new List<StaffMember>(), s => Js.Text(Staff.Hire(L, T, s.Id)));
                Maybe(0.03, "hire coach", (L.SkillsCoachPool ?? new List<SkillsCoach>()).Concat(L.GoalieCoachPool ?? new List<SkillsCoach>()).ToList(), c => Skills.Hire(L, T, c.Id).Name);
                var coaches = Skills.CoachesOf(T);
                Maybe(0.02, "release coach", coaches, c => Js.Text(Skills.Release(L, T, c.Id)));
                Maybe(0.05, "coach plan", any ? coaches : new List<SkillsCoach>(), c =>
                {
                    var auto = rng.Chance(0.3);
                    Skills.SetPlan(L, T, c.Id, auto, Times(rng.Int(1, 5), () =>
                    {
                        var p = L.Players[rng.Pick(T.Roster)];
                        return new CoachAssignment { PlayerId = p.Id, Skill = rng.Chance(0.4) ? "auto" : rng.Pick(Skills.For(p)).Name };
                    }));
                });
                Maybe(0.03, "hire scout", L.ScoutPool ?? new List<Scout>(), s => Scouting.Hire(L, T, s.Id).Name);
                Maybe(0.02, "release scout", T.Scouts ?? new List<Scout>(), s => Js.Text(Scouting.Release(L, T, s.Id)));
                Maybe(0.08, "scout", T.Scouts ?? new List<Scout>(), s =>
                {
                    ScoutTargets Follow()
                    {
                        var cls = Players(L.DraftClass?.Ids ?? new List<string>());
                        if (cls.Count == 0) return new ScoutTargets { League = "nowhere" };
                        var name = MinorLeague.Of(L, rng.Pick(cls)).League;
                        var there = cls.Where(p => MinorLeague.Of(L, p).League == name).Select(p => p.Id).ToList();
                        return new ScoutTargets { League = name, Ids = Times(rng.Int(1, 4), () => rng.Pick(there)) };
                    }
                    switch (rng.Int(0, 3))
                    {
                        case 0:
                            Scouting.Assign(T, s.Id, rng.Pick(RegionIds.Take(6).ToList()));
                            break;
                        case 1:
                            var t = Follow();
                            Scouting.AssignTargets(L, T, s.Id, t.League, t.Ids);
                            break;
                        case 2:
                            Scouting.SetPlan(L, T, s.Id, Times(rng.Int(1, 4), () => rng.Chance(0.3)
                                ? new ScoutLeg { Weeks = rng.Int(1, 6), Assignment = "players", Targets = Follow() }
                                : new ScoutLeg { Weeks = rng.Int(1, 9), Assignment = rng.Pick(RegionIds) }));
                            break;
                        default:
                            Scouting.ClearPlan(T, s.Id);
                            break;
                    }
                });
            }

            private void ContractTalks(OffseasonState? os)
            {
                Maybe(0.1, "extend", Players(T.Roster).Where(p => Signings.CanExtend(L, p) && p.Extension == null).ToList(), p =>
                {
                    var offer = OfferNear(Negotiation.AskFrom(L, p, T));
                    if (Signings.AreDeferred(L)) return Signings.Submit(L, T, p, offer);
                    var r = Signings.Extend(L, T, p, offer);
                    return r.Result == "counter" && rng.Chance(0.5) ? $"{r.Message} {Signings.Extend(L, T, p, r.Counter!).Message}" : r.Message;
                });
                foreach (var x in os?.Responses?.Entries() ?? new List<KeyValuePair<string, OfferResponse>>())
                    if (x.Value.TeamId == T.Id && rng.Chance(0.2))
                        Act($"counter {x.Key}", () =>
                        {
                            Signings.AcceptCounter(L, T, L.Players[x.Key]);
                            return null;
                        });
                if (os?.Stage == "re-sign")
                {
                    var ours = os.Expiring.Keys().Where(id => L.Players.TryGet(id, out var p) && p.TeamId == T.Id).ToList();
                    Maybe(0.5, "let go", ours, id => { os.Resign[id] = false; });
                    Maybe(0.5, "qualify", ours, id => { (os.Qualified ??= new JsMap<bool>())[id] = rng.Chance(0.8); });
                    Maybe(0.1, "take back", ours, id => Signings.WithdrawOffer(L, T, id));
                }
                var cases = os?.Rfa?.Keys() ?? new List<string>();
                if (os?.Stage == "free-agency")
                {
                    for (var i = 0; i < 2; i++) Maybe(0.8, "bid", Rosters.FreeAgents(L), p => FreeAgency.Bid(L, T, p, OfferNear(os.FreeAgentAsks[p.Id])));
                    Maybe(0.1, "drop bid", Rosters.FreeAgents(L), p => FreeAgency.WithdrawBid(L, T, p.Id));
                    Maybe(0.5, "offer sheet", cases, id =>
                        RestrictedFreeAgents.Tender(L, T, L.Players[id], new ContractOffer { Salary = Js.Round(os.Rfa![id].QualifyingOffer.Salary * (0.95 + rng.Next() * 2) / 25_000) * 25_000, Years = rng.Int(1, 8) }));
                    Maybe(0.05, "drop sheet", cases, id => RestrictedFreeAgents.WithdrawSheet(L, T, id));
                    foreach (var id in cases)
                        if (os.Rfa![id].Sheet != null && os.Rfa[id].TeamId == T.Id && rng.Chance(0.6))
                            Act($"decide on {id}", () =>
                            {
                                RestrictedFreeAgents.Decide(L, T, id, rng.Chance(0.5));
                                return null;
                            });
                }
                if (os?.Stage != "training-camp") return;
                foreach (var id in cases)
                    if (os.Rfa![id].TeamId == T.Id && rng.Chance(0.4))
                        Act($"walk away from {id}", () =>
                        {
                            RestrictedFreeAgents.DeclineAward(L, T, id);
                            return null;
                        });
            }

            private void RosterMoves(OffseasonState? os)
            {
                Maybe(0.06, "sign", Rosters.FreeAgents(L), p => Signings.NegotiateWithFreeAgent(L, T, p, OfferNear(Contracts.Asking(L, p)), Contracts.Asking(L, p)).Message);
                var nhl = Farm.NhlRoster(L, T);
                if (nhl.Count > 21) Maybe(0.06, "to the farm", nhl, p => Waivers.AssignToFarm(L, T, p));
                Maybe(0.05, "call up", Farm.FarmRoster(L, T), p => Farm.CallUp(L, T, p));
                Maybe(0.2, "claim", L.Waivers ?? new List<WaiverEntry>(), w => Waivers.Claim(L, T, w.PlayerId));
                Maybe(0.05, "drop claim", L.Waivers ?? new List<WaiverEntry>(), w => Waivers.WithdrawClaim(L, T, w.PlayerId));
                Maybe(0.01, "release", Players(T.Roster.Concat(T.Prospects ?? new List<string>())), p => Signings.Release(L, T, p));
                Maybe(os != null ? 0.1 : 0.02, "promote", Players(T.Prospects ?? new List<string>()), p =>
                {
                    if (rng.Chance(0.5)) Signings.Promote(L, T, p);
                    else Signings.PromoteToFarm(L, T, p);
                });
                Maybe(0.02, "send back", Players(T.Roster), p => Signings.Demote(L, T, p));
            }
        }

        /// <summary>Each step's name and what came of it.</summary>
        public static IEnumerable<(string Name, string Text)> Play(string spec)
        {
            var words = spec.Split(' ');
            bool Has(string w) => words.Contains(w);
            var o = new NewLeague { Seed = int.Parse(words[0]), Name = "Reference years", Fantasy = Has("fantasy"), Start = new[] { "draft", "re-sign", "season" }.FirstOrDefault(Has) ?? "re-sign" };
            if (Has("managed")) (o.Managers["HAL"], o.Managers["QUE"], o.Managers["VIC"]) = ("user-1", "user-2", "user-3");
            var L = LeagueMaker.Create(o);
            if (Has("sliders"))
            {
                var sim = L.Settings.Sim = new JsMap<double>();
                foreach (var (key, value) in new[] { ("injuryRate", 1.7), ("scoring", 0.9), ("trades", 2.5), ("retirement", 1.5), ("development", 1.3), ("penalties", 1.2), ("pace", 1.1), ("hitting", 1.4), ("blocking", 0.8), ("powerPlay", 1.2), ("faceoffs", 2.0), ("fatigue", 1.3), ("chemistry", 1.5), ("surprises", 2.2), ("draftDepth", 1.9), ("scoutErrors", 0.6), ("tradeCalls", 1.5), ("tradePrice", 1.15), ("asking", 1.1), ("capGrowth", 2.4), ("waiverClaims", 1.6) }) sim[key] = value;
            }
            if (Has("review")) L.Settings.TradeReview = "commissioner";
            yield return ("new", LeagueFile.ToJson(L));
            var until = L.Season + int.Parse(words[1]) + (L.Phase == "offseason" ? 1 : 0);
            double now = 1_780_000_000_000;
            for (var step = 0; L.Season < until; step++)
            {
                var name = $"{Js.Text(L.Season)} {L.Offseason?.Stage ?? L.Phase} {step}";
                var log = new List<string>();
                now += 45_000;
                if (Has("managed"))
                {
                    var rng = new Rng(Rng.DeriveSeed(L.Seed, $"managers:{step}"));
                    foreach (var t in L.Teams.Values())
                        if (t.Controller.Kind == "human") new Manager(L, t, rng, now, log).Turn();
                }
                var games = "[]";
                var before = new Notices(L);
                var played = new List<ScheduledGame>();
                var phases = new List<string>();
                var summer = L.Phase == "offseason";
                var d = L.Offseason?.Stage == "draft" ? L.Offseason.Draft : null;
                if (!summer)
                {
                    var day = LeagueYear.Days(L, 1);
                    played = day.Games;
                    phases = day.PhaseChanges;
                    games = List(played);
                    foreach (var g in played) g.Result!.Box = null;
                }
                else if (Has("clock") && d?.LotteryHeld == false) Drafts.HoldLottery(L, now);
                else if (Has("clock") && d?.Clock != null) log.Add($"{Drafts.Tick(L, now)} picks on the clock");
                else
                {
                    var r = Offseason.Step(L, !Has("managed") || L.Season % 2 == 0, now);
                    log.Add($"{r.From} to {r.To}: {r.Note}");
                    phases.Add(r.To);
                }
                var (team, all) = before.Since(played, phases);
                foreach (var n in team) log.Add($"{n.TeamId} is told ({n.Kind}, {n.Link}{string.Concat(n.Players.Select(p => $", {p.Id} {p.Name}"))}): {n.Text}");
                log.AddRange(all.Select(x => $"All are told: {x}"));
                log.Add(Calendar.Label(L, now));
                var said = Json(w => w.List(log, (x, s) => x.Value(s)));
                yield return (name, $"[{said},{games},{List(Last(L.Transactions, 60))},{List(Last(L.News, 30))},{List(Last(L.Trades, 8))}]");
                // (During the draft there's a step for each pick: a look at everything now and then will do.)
                if (step % 25 == 0 || summer && d == null && L.Offseason?.Stage != "fantasy-draft") yield return ($"{name} league", LeagueFile.ToJson(L));
            }
            yield return ("end", LeagueFile.ToJson(L));
            var viewer = L.Teams["HAL"];
            yield return ("shown", string.Join("\n", L.Players.Values().Select(p =>
            {
                var x = PlayerInfo.Of(L, p, viewer);
                return string.Join(" ", new[] { x.Id, Js.Text(x.Age), Js.Text(x.Height), Js.Text(x.Weight), Js.Text(x.Overall), x.Change is double c ? Js.Text(c) : "-", x.Grade, x.Projection, Js.Text(x.TradeValue), x.Coachability }
                    .Concat(x.Traits.Select(t => $"{t.TierName} {t.Label}")));
            })));
        }
    }
}
