using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    // The rest of a team's pages: its contracts, prospects, trends and records. The twins of data.contracts, data.teamTrends
    // and records.ts on the website.

    /// <summary>What a player's deal makes of one season.</summary>
    public enum DealYear { None, Contract, Extension, Qualifying, Offer, Rfa, Ufa }

    public sealed class ContractRow
    {
        public PlayerInfo Player = null!;
        /// <summary>For each season of <see cref="ContractsPage.Seasons"/>: his salary, and what kind of a year it is.</summary>
        public (double? Salary, DealYear Kind)[] Years = Array.Empty<(double?, DealYear)>();
        public double CapHit;
        /// <summary>How keen he is to stay: "Interested". Null for another team's player.</summary>
        public string? Interest;
        /// <summary>0 to 100, and what moves it: the reasons, and whether each one helps.</summary>
        public double InterestScore;
        public List<(string Why, bool Good)> Reasons = new List<(string, bool)>();
        public bool CanExtend;
        /// <summary>His deal runs out, and there's no new one agreed.</summary>
        public bool RunsOut;
        /// <summary>He has an offer from his team he hasn't answered.</summary>
        public bool Offered;
        /// <summary>What a two-way deal pays while he's on the farm.</summary>
        public double? MinorSalary;
        /// <summary>To let him go. Null for another team's player, or when there's nothing to pay.</summary>
        public (double PerSeason, double Seasons, double Total)? Buyout;
    }

    /// <summary>An offer a team has out: to keep one of its own, to a free agent, or an offer sheet.</summary>
    public sealed class OpenOffer
    {
        public PlayerRef Player = null!;
        /// <summary>"Re-sign", "Free agent" or "Offer sheet".</summary>
        public string Kind = "";
        public double Salary, Years;
        /// <summary>The first season it would cover.</summary>
        public double From;
        /// <summary>"Answers tomorrow", "Decides in 3 days".</summary>
        public string Status = "";
    }

    /// <summary>
    /// A team's cap in a season, as things stand. Every page that says how much room there is takes it from here, and the rules go by the
    /// same sum (Contracts.CapRoom), so it's the same number wherever it's shown. From the day the summer starts that's next season's.
    /// </summary>
    public sealed class CapYear
    {
        public double Season, Cap, Signed, Salaries, Dead, Offered;
        /// <summary>Qualifying offers, made or about to be, and to how many: they count until he signs or goes.</summary>
        public double Qualifying, Qualified;
        /// <summary>Men on the team now who aren't signed for this season, and what they count today. Nothing here is in the sum.</summary>
        public double Ending, EndingPay;
        /// <summary>Offers out that would count in it.</summary>
        public int Offers;
        public double Payroll => Salaries + Qualifying + Dead;
        public double Room => Cap - Payroll;
        /// <summary>The room there'd be if every offer were taken.</summary>
        public double RoomIfTaken => Room - Offered;

        internal static CapYear Of(League league, Team team, double season, bool mine)
        {
            var year = new CapYear { Season = season, Cap = Contracts.CapFor(league, season), Dead = Contracts.DeadCap(league, team, season) };
            var from = season - Contracts.CapSeason(league);
            foreach (var p in team.Roster.Select(id => league.Players[id]))
            {
                if (p.Contract == null) continue;
                var (salary, hit) = (Contracts.SalaryIn(league, p, season), Contracts.CapHitIn(league, p, season));
                if (salary <= 0) (year.Ending, year.EndingPay) = (year.Ending + 1, year.EndingPay + Farm.CapHit(p));
                else if (from == 0 && (RestrictedFreeAgents.CaseOf(league, p.Id)?.TeamId == team.Id || ByQualifying(league, p))) (year.Qualified, year.Qualifying) = (year.Qualified + 1, year.Qualifying + hit);
                else (year.Signed, year.Salaries) = (year.Signed + 1, year.Salaries + hit);
            }
            if (!mine) return year;
            foreach (var (id, start, offer) in ContractsPage.Offers(league, team))
            {
                if (from < start || from >= start + offer.Years) continue;
                year.Offers++;
                // (A new deal takes the place of his qualifying offer.)
                year.Offered += offer.Salary - (league.Players[id].TeamId == team.Id ? Contracts.CapHitIn(league, league.Players[id], season) : 0);
            }
            return year;
        }

        /// <summary>His deal is up, and what he's down for is the qualifying offer his team means to make him.</summary>
        internal static bool ByQualifying(League league, Player p) =>
            Contracts.BeforeRollover(league) && p.Extension == null && (p.Contract?.YearsLeft ?? 2) <= 1 && Contracts.SalaryIn(league, p) > 0;
    }

    public sealed class ContractsPage
    {
        public List<double> Seasons = new List<double>();
        public List<ContractRow> Players = new List<ContractRow>();
        public List<CapYear> Cap = new List<CapYear>();
        /// <summary>Paid to men who've left: who, how much, and until when.</summary>
        public List<(string Name, double Amount, double Until)> Dead = new List<(string, double, double)>();
        public List<OpenOffer> Open = new List<OpenOffer>();

        internal static List<(string Name, double Amount, double Until)> StillPaid(League league, Team team) =>
            (team.DeadCap ?? new List<DeadCapHit>()).Where(d => d.UntilSeason >= Contracts.CapSeason(league)).Select(d => (d.PlayerName, d.Amount, d.UntilSeason)).ToList();

        internal static ContractsPage Of(League league, Team team, Team? viewer) => Memo.Within(() =>
        {
            var mine = viewer?.Id == team.Id;
            var first = Contracts.CapSeason(league);
            var os = league.Offseason;
            // (Until re-signing wraps up, the season that just ended is still counted in the years left.)
            var before = Contracts.BeforeRollover(league);
            var page = new ContractsPage { Seasons = Enumerable.Range(0, 7).Select(i => first + i).ToList() };
            foreach (var p in team.Roster.Select(id => league.Players[id]))
            {
                var c = p.Contract;
                var left = c == null ? 0 : Math.Max(0, c.YearsLeft - (before ? 1 : 0));
                var next = p.Extension;
                PendingOffer? offer = null;
                if (mine && next == null && os?.PendingOffers != null && os.PendingOffers.TryGet(p.Id, out var sent) && sent.TeamId == team.Id) offer = sent;
                var starts = c == null ? 0 : Math.Max(0, c.YearsLeft - 1);
                var row = new ContractRow { Player = PlayerInfo.Of(league, p, viewer ?? team), CapHit = Contracts.CapHitIn(league, p), RunsOut = left <= 1 && next == null, MinorSalary = Contracts.IsTwoWay(c) ? Contracts.MinorSalary(c!) : (double?)null, Years = new (double?, DealYear)[page.Seasons.Count] };
                for (var i = 0; i < row.Years.Length; i++)
                    row.Years[i] = i < left ? (c!.Salary, DealYear.Contract)
                        : next != null && i < left + next.Years ? (next.Salary, DealYear.Extension)
                        : offer != null && i >= starts && i < starts + offer.Offer.Years ? (offer.Offer.Salary, DealYear.Offer)
                        : i == left && offer == null && CapYear.ByQualifying(league, p) ? (Contracts.SalaryIn(league, p), DealYear.Qualifying)
                        : i == left + (next?.Years ?? (offer == null && CapYear.ByQualifying(league, p) ? 1 : 0)) ? ((double?)null, (next != null ? Contracts.ExpiresAs(Ratings.Age(p, first + left + next.Years), 99) : c?.ExpiresAs ?? "UFA") == "RFA" ? DealYear.Rfa : DealYear.Ufa)
                        : (null, DealYear.None);
                if (mine)
                {
                    var interest = Negotiation.InterestIn(league, p, team);
                    (row.Interest, row.InterestScore) = (interest.Label, interest.Score);
                    row.Reasons = interest.Factors.Select(f => (f.Label, f.Effect > 0)).ToList();
                    row.CanExtend = next == null && Signings.CanExtend(league, p);
                    row.Offered = offer != null;
                    row.Buyout = Contracts.Buyout(league, p);
                }
                page.Players.Add(row);
            }
            page.Players = page.Players.OrderBy(r => r.Player.Farm).ThenByDescending(r => r.CapHit).ThenBy(r => r.Player.Id, StringComparer.Ordinal).ToList();
            page.Cap = page.Seasons.Select(s => CapYear.Of(league, team, s, mine)).ToList();
            page.Dead = StillPaid(league, team);
            if (mine) page.Open = OpenOffers(league, team, first);
            return page;
        });

        /// <summary>The same by name, with how each stands. The twin of openOffers (offers.ts).</summary>
        internal static List<OpenOffer> OpenOffers(League league, Team team, double first)
        {
            var all = new List<OpenOffer>();
            if (!(league.Offseason is { } os)) return all;
            void Add(string id, string kind, ContractOffer o, double from, string status) =>
                all.Add(new OpenOffer { Player = HomePage.Named(league, id), Kind = kind, Salary = o.Salary, Years = o.Years, From = first + from, Status = status });
            foreach (var x in os.PendingOffers?.Entries() ?? Enumerable.Empty<KeyValuePair<string, PendingOffer>>())
                if (x.Value.TeamId == team.Id && league.Players.TryGet(x.Key, out var p))
                    Add(x.Key, "Re-sign", x.Value.Offer, p.Contract == null ? 0 : Math.Max(0, p.Contract.YearsLeft - 1),
                        os.Responses != null && os.Responses.TryGet(x.Key, out var r) && r.TeamId == team.Id && r.Result == "considering" ? "Thinking it over" : "Answers tomorrow");
            if (os.Bids != null && os.Bids.TryGet(team.Id, out var bids))
                foreach (var x in bids.Entries())
                    if (league.Players.Has(x.Key))
                        Add(x.Key, "Free agent", x.Value, 0, FreeAgency.DecidesIn(league, x.Key) is not { } days ? "Sealed offer" : days == 0 ? "Decides today" : $"Decides in {Js.Text(days)} day{(days == 1 ? "" : "s")}");
            if (os.Sheets != null && os.Sheets.TryGet(team.Id, out var sheets))
                foreach (var x in sheets.Entries())
                    if (league.Players.Has(x.Key)) Add(x.Key, "Offer sheet", x.Value, 0, "Waiting for his team");
            return all;
        }

        /// <summary>Every offer a team has out: to whom, and how many seasons from now it would start.</summary>
        internal static List<(string Id, double From, ContractOffer Offer)> Offers(League league, Team team)
        {
            var all = new List<(string, double, ContractOffer)>();
            if (!(league.Offseason is { } os)) return all;
            foreach (var x in os.PendingOffers?.Entries() ?? Enumerable.Empty<KeyValuePair<string, PendingOffer>>())
                if (x.Value.TeamId == team.Id && league.Players.TryGet(x.Key, out var p)) all.Add((x.Key, p.Contract == null ? 0 : Math.Max(0, p.Contract.YearsLeft - 1), x.Value.Offer));
            foreach (var kind in new[] { os.Bids, os.Sheets })
                if (kind != null && kind.TryGet(team.Id, out var mine))
                    foreach (var x in mine.Entries())
                        if (league.Players.Has(x.Key)) all.Add((x.Key, 0, x.Value));
            return all;
        }
    }

    /// <summary>What a team's manager needs to know to move a man. The twin of what data.team adds to a player on the website.</summary>
    public sealed class RosterNote
    {
        public bool CanExtend;
        /// <summary>He has an offer from his team he hasn't answered.</summary>
        public bool Offered;
        /// <summary>Called up to cover for somebody who's hurt.</summary>
        public bool Covering;
        /// <summary>Why he can go down without waivers; null if he'd have to clear them.</summary>
        public string? Exempt;
        /// <summary>To let him go. Null for another team's player, or when there's nothing to pay.</summary>
        public (double PerSeason, double Seasons, double Total)? Buyout;
        /// <summary>What he counts against the cap where he is, and where he'd be if he were moved up or down.</summary>
        public double CapHit, CapHitMoved;
        /// <summary>A goalie's games with the farm team.</summary>
        public double MinorWins;
        public double? MinorSavePct;

        internal static RosterNote Of(League league, Team team, Player p, bool mine)
        {
            var salary = Contracts.SalaryIn(league, p);
            var n = new RosterNote
            {
                Covering = p.InjuryCallUp == true, Exempt = Waivers.Exemption(league, p), CapHit = Contracts.CapHitIn(league, p), CapHitMoved = p.Farm == true ? salary : Math.Max(0, salary - Farm.BuryExempt),
            };
            if (league.ProspectStats != null && league.ProspectStats.TryGet(p.Id, out var m)) (n.MinorWins, n.MinorSavePct) = (m.W ?? 0, m.Sa > 0 ? 1 - (m.Ga ?? 0) / m.Sa : null);
            if (!mine) return n;
            n.CanExtend = p.Extension == null && Signings.CanExtend(league, p);
            n.Offered = league.Offseason?.PendingOffers != null && league.Offseason.PendingOffers.TryGet(p.Id, out var sent) && sent.TeamId == team.Id;
            n.Buyout = Contracts.Buyout(league, p);
            return n;
        }

        /// <summary>What its men did in other seasons, and in all.</summary>
        internal static void Seasons(League league, Team team, TeamPage page)
        {
            var past = new SortedDictionary<double, Dictionary<string, (SkaterLine?, GoalieLine?)>>();
            foreach (var id in team.Roster)
            {
                var lines = RecordsPage.Lines(league, league.Players[id]).Where(l => l.Skater != null || l.Goalie != null).ToList();
                if (lines.Count == 0) continue;
                page.AllTime[id] = (Totals.Of(lines.Select(l => l.Skater)), Totals.Of(lines.Select(l => l.Goalie)));
                foreach (var l in lines.Where(l => l.Season != league.Season))
                {
                    if (!past.TryGetValue(l.Season, out var men)) past[l.Season] = men = new Dictionary<string, (SkaterLine?, GoalieLine?)>();
                    if (!men.ContainsKey(id)) men[id] = (l.Skater == null ? null : new SkaterLine(l.Skater), l.Goalie == null ? null : new GoalieLine(l.Goalie));
                }
            }
            page.Past = past.Reverse().Select(x => (x.Key, x.Value)).ToList();
        }
    }

    /// <summary>Several seasons as one line. Null when there are none.</summary>
    internal static class Totals
    {
        public static SkaterLine? Of(IEnumerable<SkaterSeasonStats?> seasons)
        {
            SkaterSeasonStats? t = null;
            foreach (var s in seasons)
            {
                if (s == null) continue;
                t ??= new SkaterSeasonStats();
                (t.Gp, t.G, t.A, t.Pm, t.Pim, t.Sog, t.Hits, t.Blk) = (t.Gp + s.Gp, t.G + s.G, t.A + s.A, t.Pm + s.Pm, t.Pim + s.Pim, t.Sog + s.Sog, t.Hits + s.Hits, t.Blk + s.Blk);
                (t.Ppg, t.Ppa, t.Shg, t.Gwg, t.Fow, t.Fol, t.Toi) = (t.Ppg + s.Ppg, t.Ppa + s.Ppa, t.Shg + s.Shg, t.Gwg + s.Gwg, t.Fow + s.Fow, t.Fol + s.Fol, t.Toi + s.Toi);
            }
            return t == null ? null : new SkaterLine(t);
        }

        public static GoalieLine? Of(IEnumerable<GoalieSeasonStats?> seasons)
        {
            GoalieSeasonStats? t = null;
            foreach (var s in seasons)
            {
                if (s == null) continue;
                t ??= new GoalieSeasonStats();
                (t.Gp, t.Gs, t.W, t.L, t.Otl, t.Sa, t.Ga, t.So, t.Toi) = (t.Gp + s.Gp, t.Gs + s.Gs, t.W + s.W, t.L + s.L, t.Otl + s.Otl, t.Sa + s.Sa, t.Ga + s.Ga, t.So + s.So, t.Toi + s.Toi);
            }
            return t == null ? null : new GoalieLine(t);
        }
    }

    /// <summary>A healthy man sitting out while a worse one of his kind plays. The twin of betterScratches (lineup-check.ts).</summary>
    public sealed class BenchedMan
    {
        public PlayerRef Player = null!, Plays = null!;
        public double Overall, PlaysOverall;

        internal static List<BenchedMan> Of(League league, Team team, double margin = 5)
        {
            var found = new List<BenchedMan>();
            if (team.AutoLines == true) return found;
            var dressed = new HashSet<string>(team.Lines.Forwards.SelectMany(x => x).Concat(team.Lines.Defense.SelectMany(x => x)).Concat(team.Lines.Goalies));
            var fit = Farm.ActiveRoster(league, team);
            var used = new HashSet<string>();
            foreach (var s in fit.Where(p => !dressed.Contains(p.Id)).OrderByDescending(p => Ratings.Overall(p)))
            {
                var weakest = fit.Where(p => dressed.Contains(p.Id) && Ratings.Group(p) == Ratings.Group(s) && !used.Contains(p.Id)).OrderBy(p => Ratings.Overall(p)).FirstOrDefault();
                if (weakest == null || Ratings.Overall(s) - Ratings.Overall(weakest) < margin) continue;
                found.Add(new BenchedMan { Player = HomePage.Named(league, s.Id), Plays = HomePage.Named(league, weakest.Id), Overall = Ratings.Overall(s), PlaysOverall = Ratings.Overall(weakest) });
                used.Add(weakest.Id);
            }
            return found;
        }
    }

    /// <summary>A drafted player who hasn't signed, or a man on the farm: where he plays and how he's doing there.</summary>
    public sealed class ProspectRow
    {
        public PlayerInfo Player = null!;
        /// <summary>He hasn't signed yet.</summary>
        public bool Unsigned;
        public string Club = "", LeagueName = "";
        /// <summary>The part of the world he plays in: "Quebec & Maritimes".</summary>
        public string Region = "";
        public double Gp, G, A, W;
        public double P => G + A;
        public double? SavePct, Average;
        /// <summary>When he was drafted. Null if he wasn't.</summary>
        public double? DraftSeason, DraftRound, DraftOverall;

        internal static List<ProspectRow> Of(League league, Team team, Team? viewer) => Memo.Within(() =>
        {
            var farm = Farm.Affiliate(league, team).City;
            ProspectRow Row(Player p, bool unsigned)
            {
                var plays = unsigned ? MinorLeague.Of(league, p) : null;
                var r = new ProspectRow { Player = PlayerInfo.Of(league, p, viewer ?? team), Unsigned = unsigned, Club = plays?.Team ?? farm, LeagueName = plays?.League ?? "AHL" };
                r.Region = MinorLeague.Regions.FirstOrDefault(x => x.Id == MinorLeague.RegionOf(r.LeagueName)).Label ?? "North American pro";
                if (league.ProspectStats != null && league.ProspectStats.TryGet(p.Id, out var m))
                {
                    (r.Gp, r.G, r.A, r.W) = (m.Gp, m.G, m.A, m.W ?? 0);
                    if (m.Sa > 0) r.SavePct = 1 - (m.Ga ?? 0) / m.Sa;
                    if (m.Gp > 0 && p.Pos == "G") r.Average = (m.Ga ?? 0) / m.Gp;
                }
                if (p.Draft is { } d) (r.DraftSeason, r.DraftRound, r.DraftOverall) = (d.Season, d.Round, d.Overall);
                return r;
            }
            return (team.Prospects ?? new List<string>()).Where(league.Players.Has).Select(id => Row(league.Players[id], true))
                .Concat(Farm.FarmRoster(league, team).Select(p => Row(p, false)))
                .OrderBy(r => !r.Unsigned).ThenByDescending(r => r.Player.Overall).ThenBy(r => r.Player.Id, StringComparer.Ordinal).ToList();
        });
    }

    /// <summary>A team's special teams, shots and so on, for the season.</summary>
    public sealed class TeamStatsRow
    {
        public RecordInfo Record = null!;
        /// <summary>Games with team totals on record.</summary>
        public double Games, Sf, Sa, Ppg, Ppo, Ppga, Tsh, Pim, Fow, Fo;
        public double? PpPct => Ppo > 0 ? Ppg / Ppo : (double?)null;
        public double? PkPct => Tsh > 0 ? 1 - Ppga / Tsh : (double?)null;
        public int PpRank, PkRank;

        internal static TeamGameTotals? Totals(TeamGameLine? x) => x == null ? null : new TeamGameTotals { Sog = x.Shots, Ppg = x.PpGoals, Ppo = x.PpOpps, Pim = x.Pim, Fow = x.Fow };

        internal static (TeamGameTotals Home, TeamGameTotals Away)? Of(GameSummary? r) =>
            r?.Teams != null ? (r.Teams.Home, r.Teams.Away) : r?.Box != null ? (Totals(r.Box.Home)!, Totals(r.Box.Away)!) : ((TeamGameTotals, TeamGameTotals)?)null;

        internal static List<TeamStatsRow> All(League league) => Memo.Get("team stats", () =>
        {
            var all = RecordInfo.Table(league).ToDictionary(r => r.Team.Id, r => new TeamStatsRow { Record = r });
            foreach (var g in league.Schedule)
            {
                if (!(Of(g.Result) is { } t)) continue;
                foreach (var (id, mine, theirs) in new[] { (g.Home, t.Home, t.Away), (g.Away, t.Away, t.Home) })
                {
                    var s = all[id];
                    s.Games++;
                    (s.Sf, s.Sa) = (s.Sf + mine.Sog, s.Sa + theirs.Sog);
                    (s.Ppg, s.Ppo, s.Ppga, s.Tsh) = (s.Ppg + mine.Ppg, s.Ppo + mine.Ppo, s.Ppga + theirs.Ppg, s.Tsh + theirs.Ppo);
                    (s.Pim, s.Fow, s.Fo) = (s.Pim + mine.Pim, s.Fow + mine.Fow, s.Fo + mine.Fow + theirs.Fow);
                }
            }
            var n = 0;
            foreach (var s in all.Values.Where(s => s.PpPct != null).OrderByDescending(s => s.PpPct)) s.PpRank = ++n;
            n = 0;
            foreach (var s in all.Values.Where(s => s.PkPct != null).OrderByDescending(s => s.PkPct)) s.PkRank = ++n;
            return all.Values.ToList();
        });
    }

    /// <summary>A team's season game by game. Each list has a number a game; null where there's nothing to go by yet.</summary>
    public sealed class TrendsPage
    {
        /// <summary>Its points so far, the league's average, and what eighth in its conference had.</summary>
        public List<double?> Points = new List<double?>(), Average = new List<double?>(), InLine = new List<double?>();
        /// <summary>Over the last ten games.</summary>
        public List<double?> For = new List<double?>(), Against = new List<double?>(), PowerPlay = new List<double?>(), PenaltyKill = new List<double?>();
        /// <summary>Goals for less goals against, each game.</summary>
        public List<double?> Margin = new List<double?>();
        public TeamStatsRow Season = null!;
        public double? LeaguePowerPlay, LeaguePenaltyKill;
        /// <summary>Games in the whole season.</summary>
        public double Games;

        internal static TrendsPage Of(League league, Team team) => Memo.Within(() =>
        {
            var logs = league.Teams.Keys().ToDictionary(id => id, _ => new List<(double Gf, double Ga, double Pts, TeamGameTotals? Us, TeamGameTotals? Them)>());
            foreach (var g in league.Schedule.Where(g => g.Result != null).OrderBy(g => g.Day).ThenBy(g => g.Id))
            {
                var (r, t) = (g.Result!, TeamStatsRow.Of(g.Result));
                double Pts(double us, double them) => us > them ? 2 : r.Overtime || r.Shootout ? 1 : 0;
                logs[g.Home].Add((r.HomeScore, r.AwayScore, Pts(r.HomeScore, r.AwayScore), t?.Home, t?.Away));
                logs[g.Away].Add((r.AwayScore, r.HomeScore, Pts(r.AwayScore, r.HomeScore), t?.Away, t?.Home));
            }
            var sums = logs.ToDictionary(x => x.Key, x =>
            {
                double sum = 0;
                return x.Value.Select(g => sum += g.Pts).ToList();
            });
            var mine = logs[team.Id];
            var rivals = league.Teams.Values().Where(t => t.Conference == team.Conference).Select(t => sums[t.Id]).ToList();
            var page = new TrendsPage { Season = TeamStatsRow.All(league).Find(s => s.Record.Team.Id == team.Id)!, Games = league.Schedule.Count(g => g.Home == team.Id || g.Away == team.Id) };
            for (var i = 0; i < mine.Count; i++)
            {
                page.Points.Add(sums[team.Id][i]);
                // Only once most teams have played as many: the few who are ahead would skew it.
                var all = sums.Values.Where(s => s.Count > i).Select(s => s[i]).ToList();
                page.Average.Add(all.Count >= sums.Count * 0.75 ? all.Average() : (double?)null);
                var near = rivals.Where(s => s.Count > i).Select(s => s[i]).OrderByDescending(p => p).ToList();
                page.InLine.Add(near.Count >= Math.Max(8, rivals.Count * 0.75) ? near[7] : (double?)null);
                var ten = mine.Skip(Math.Max(0, i - 9)).Take(Math.Min(10, i + 1)).ToList();
                page.For.Add(ten.Average(g => g.Gf));
                page.Margin.Add(mine[i].Gf - mine[i].Ga);
                page.Against.Add(ten.Average(g => g.Ga));
                double Sum(Func<TeamGameTotals, double> of, bool us) => ten.Sum(g => (us ? g.Us : g.Them) is { } t ? of(t) : 0);
                var (chances, down) = (Sum(t => t.Ppo, true), Sum(t => t.Ppo, false));
                page.PowerPlay.Add(chances > 0 ? Sum(t => t.Ppg, true) / chances * 100 : (double?)null);
                page.PenaltyKill.Add(down > 0 ? (1 - Sum(t => t.Ppg, false) / down) * 100 : (double?)null);
            }
            var stats = TeamStatsRow.All(league);
            if (stats.Any(s => s.PpPct != null)) page.LeaguePowerPlay = stats.Where(s => s.PpPct != null).Average(s => s.PpPct!.Value) * 100;
            if (stats.Any(s => s.PkPct != null)) page.LeaguePenaltyKill = stats.Where(s => s.PkPct != null).Average(s => s.PkPct!.Value) * 100;
            return page;
        });
    }

    /// <summary>A man's numbers with a club, over several seasons or in one.</summary>
    public sealed class RecordRow
    {
        public PlayerRef Player = null!;
        /// <summary>He's with the club now. (Men who've left or retired stay on the list.)</summary>
        public bool Here;
        /// <summary>Retired, so there's no page to open.</summary>
        public bool Gone;
        /// <summary>How many seasons, the last of them, and the first.</summary>
        public double Seasons, Season, First;
        public double Gp, G, A, Pm, Pim, Ppg, Gwg, Sog, W, So, Sa, Ga, Toi;
        public double P => G + A;
        public double? SavePct => Sa > 0 ? 1 - Ga / Sa : (double?)null;
        public double? Average => Toi > 0 ? Ga * 3600 / Toi : (double?)null;

        internal void Add(CareerLine l)
        {
            First = Seasons == 0 ? l.Season : Math.Min(First, l.Season);
            Seasons++;
            Season = Math.Max(Season, l.Season);
            if (l.Skater is { } s)
            {
                (Gp, G, A, Pm, Pim) = (Gp + s.Gp, G + s.G, A + s.A, Pm + s.Pm, Pim + s.Pim);
                (Ppg, Gwg, Sog) = (Ppg + s.Ppg, Gwg + s.Gwg, Sog + s.Sog);
            }
            if (l.Goalie is { } g) (Gp, W, So, Sa, Ga, Toi) = (Gp + g.Gp, W + g.W, So + g.So, Sa + g.Sa, Ga + g.Ga, Toi + g.Toi);
        }
    }

    public sealed class RecordsPage
    {
        public List<RecordRow> Skaters = new List<RecordRow>(), Goalies = new List<RecordRow>(), Best = new List<RecordRow>(), BestGoalies = new List<RecordRow>();
        /// <summary>The first season on record.</summary>
        public double Since;

        internal static RecordsPage Of(League league, Team team)
        {
            var page = new RecordsPage { Since = league.Season };
            var (seasons, inGoal) = (new List<RecordRow>(), new List<RecordRow>());
            foreach (var (id, name, pos, now, gone, lines) in Careers(league))
            {
                var ours = lines.Where(l => l.TeamId == team.Id && ((l.Skater?.Gp ?? 0) > 0 || (l.Goalie?.Gp ?? 0) > 0)).ToList();
                if (ours.Count == 0) continue;
                RecordRow Row() => new RecordRow { Player = new PlayerRef { Id = id, Name = name, LastName = name, Pos = pos, TeamId = now }, Here = now == team.Id, Gone = gone };
                var all = Row();
                foreach (var l in ours)
                {
                    all.Add(l);
                    page.Since = Math.Min(page.Since, l.Season);
                    var one = Row();
                    one.Add(l);
                    (pos == "G" ? inGoal : seasons).Add(one);
                }
                (pos == "G" ? page.Goalies : page.Skaters).Add(all);
            }
            page.Skaters = page.Skaters.OrderByDescending(r => r.P).ThenByDescending(r => r.G).ThenBy(r => r.Player.Id, StringComparer.Ordinal).Take(50).ToList();
            page.Goalies = page.Goalies.OrderByDescending(r => r.W).ThenBy(r => r.Player.Id, StringComparer.Ordinal).Take(15).ToList();
            page.BestGoalies = inGoal.OrderByDescending(r => r.W).ThenBy(r => r.Player.Id, StringComparer.Ordinal).Take(5).ToList();
            page.Best = seasons.OrderByDescending(r => r.P).ThenByDescending(r => r.G).ThenBy(r => r.Player.Id, StringComparer.Ordinal).Take(10).ToList();
            return page;
        }

        /// <summary>Everyone's career, with the season that's on.</summary>
        internal static IEnumerable<(string Id, string Name, string Pos, string? Team, bool Gone, List<CareerLine> Lines)> Careers(League league)
        {
            foreach (var p in league.Players.Values())
            {
                var lines = Lines(league, p);
                if (lines.Count > 0) yield return (p.Id, $"{p.FirstName} {p.LastName}", p.Pos, p.TeamId, false, lines);
            }
            foreach (var r in league.Retired?.Values() ?? Enumerable.Empty<RetiredPlayer>())
                if (!league.Players.Has(r.Id)) yield return (r.Id, r.Name, r.Pos, null, true, r.Career);
        }

        /// <summary>A player's seasons, and the one that's on. (It's put on his record when the off-season opens.)</summary>
        internal static List<CareerLine> Lines(League league, Player p)
        {
            var lines = league.CareerStats != null && league.CareerStats.TryGet(p.Id, out var past) ? past.ToList() : new List<CareerLine>();
            if (league.Phase == "offseason" && league.Offseason != null) return lines;
            var (s, g) = (league.SkaterStats.Or(p.Id, null!), league.GoalieStats.Or(p.Id, null!));
            var m = league.ProspectStats?.Or(p.Id, null!);
            if (s == null && g == null && m == null) return lines;
            var line = new CareerLine
            {
                Season = league.Season, TeamId = p.TeamId, Age = Ratings.Age(p, league.Season), Overall = Ratings.Overall(p), Skater = s, Goalie = g,
                PlayoffSkater = league.PlayoffSkaterStats.Or(p.Id, null!), PlayoffGoalie = league.PlayoffGoalieStats.Or(p.Id, null!),
            };
            if (m != null) (line.Minor, line.OrgId) = (m, p.ProspectOf ?? p.TeamId);
            lines.Add(line);
            return lines;
        }
    }
}
