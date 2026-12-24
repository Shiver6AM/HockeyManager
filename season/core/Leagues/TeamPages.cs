using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    // The rest of a team's pages: its contracts, prospects, trends and records. The twins of data.contracts, data.teamTrends
    // and records.ts on the website.

    /// <summary>What a player's deal makes of one season.</summary>
    public enum DealYear { None, Contract, Extension, Offer, Rfa, Ufa }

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
    }

    /// <summary>A season's cap, as things stand.</summary>
    public sealed class CapYear
    {
        public double Season, Cap, Signed, Salaries, Dead, Offered;
        public double Room => Cap - Salaries - Dead;
    }

    public sealed class ContractsPage
    {
        public List<double> Seasons = new List<double>();
        public List<ContractRow> Players = new List<ContractRow>();
        public List<CapYear> Cap = new List<CapYear>();
        /// <summary>Paid to men who've left: who, how much, and until when.</summary>
        public List<(string Name, double Amount, double Until)> Dead = new List<(string, double, double)>();

        internal static ContractsPage Of(League league, Team team, Team? viewer) => Memo.Within(() =>
        {
            var mine = viewer?.Id == team.Id;
            var first = Contracts.CapSeason(league);
            var os = league.Offseason;
            // (Until re-signing wraps up, the season that just ended is still counted in the years left.)
            var before = league.Phase == "offseason" && (os == null || os.Stage is "fantasy-draft" or "draft" or "re-sign");
            var page = new ContractsPage { Seasons = Enumerable.Range(0, 7).Select(i => first + i).ToList() };
            foreach (var p in team.Roster.Select(id => league.Players[id]))
            {
                var c = p.Contract;
                var left = c == null ? 0 : Math.Max(0, c.YearsLeft - (before ? 1 : 0));
                var next = p.Extension;
                PendingOffer? offer = null;
                if (mine && next == null && os?.PendingOffers != null && os.PendingOffers.TryGet(p.Id, out var sent) && sent.TeamId == team.Id) offer = sent;
                var starts = c == null ? 0 : Math.Max(0, c.YearsLeft - 1);
                var row = new ContractRow { Player = PlayerInfo.Of(league, p, viewer ?? team), CapHit = Farm.CapHit(p), Years = new (double?, DealYear)[page.Seasons.Count] };
                for (var i = 0; i < row.Years.Length; i++)
                    row.Years[i] = i < left ? (c!.Salary, DealYear.Contract)
                        : next != null && i < left + next.Years ? (next.Salary, DealYear.Extension)
                        : offer != null && i >= starts && i < starts + offer.Offer.Years ? (offer.Offer.Salary, DealYear.Offer)
                        : i == left + (next?.Years ?? 0) ? ((double?)null, (next != null ? Contracts.ExpiresAs(Ratings.Age(p, first + left + next.Years), 99) : c?.ExpiresAs ?? "UFA") == "RFA" ? DealYear.Rfa : DealYear.Ufa)
                        : (null, DealYear.None);
                if (mine)
                {
                    var interest = Negotiation.InterestIn(league, p, team);
                    (row.Interest, row.InterestScore) = (interest.Label, interest.Score);
                    row.Reasons = interest.Factors.Select(f => (f.Label, f.Effect > 0)).ToList();
                    row.CanExtend = next == null && Signings.CanExtend(league, p);
                }
                page.Players.Add(row);
            }
            page.Players = page.Players.OrderBy(r => r.Player.Farm).ThenByDescending(r => r.CapHit).ThenBy(r => r.Player.Id, StringComparer.Ordinal).ToList();
            var offers = mine ? Offers(league, team) : new List<(double From, ContractOffer Offer)>();
            for (var i = 0; i < page.Seasons.Count; i++)
            {
                var year = new CapYear { Season = page.Seasons[i], Cap = Js.Round(league.Settings.SalaryCap * Math.Pow(1.025, i) / 100_000) * 100_000, Dead = Contracts.DeadCap(league, team, page.Seasons[i]) };
                foreach (var r in page.Players)
                    if (r.Years[i] is ({ } salary, DealYear.Contract or DealYear.Extension))
                    {
                        year.Signed++;
                        year.Salaries += r.Player.Farm ? Math.Max(0, salary - Farm.BuryExempt) : salary;
                    }
                foreach (var (from, offer) in offers)
                    if (i >= from && i < from + offer.Years) year.Offered += offer.Salary;
                page.Cap.Add(year);
            }
            page.Dead = (team.DeadCap ?? new List<DeadCapHit>()).Where(d => d.UntilSeason >= first).Select(d => (d.PlayerName, d.Amount, d.UntilSeason)).ToList();
            return page;
        });

        /// <summary>Every offer a team has out, and how many seasons from now it would start.</summary>
        internal static List<(double From, ContractOffer Offer)> Offers(League league, Team team)
        {
            var all = new List<(double, ContractOffer)>();
            if (!(league.Offseason is { } os)) return all;
            foreach (var x in os.PendingOffers?.Entries() ?? Enumerable.Empty<KeyValuePair<string, PendingOffer>>())
                if (x.Value.TeamId == team.Id && league.Players.TryGet(x.Key, out var p)) all.Add((p.Contract == null ? 0 : Math.Max(0, p.Contract.YearsLeft - 1), x.Value.Offer));
            foreach (var kind in new[] { os.Bids, os.Sheets })
                if (kind != null && kind.TryGet(team.Id, out var mine))
                    foreach (var x in mine.Entries())
                        if (league.Players.Has(x.Key)) all.Add((0, x.Value));
            return all;
        }
    }

    /// <summary>A drafted player who hasn't signed, or a man on the farm: where he plays and how he's doing there.</summary>
    public sealed class ProspectRow
    {
        public PlayerInfo Player = null!;
        /// <summary>He hasn't signed yet.</summary>
        public bool Unsigned;
        public string Club = "", LeagueName = "";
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
        public double Seasons, Season;
        public double Gp, G, A, Pm, Pim, Ppg, Gwg, Sog, W, So, Sa, Ga, Toi;
        public double P => G + A;
        public double? SavePct => Sa > 0 ? 1 - Ga / Sa : (double?)null;
        public double? Average => Toi > 0 ? Ga * 3600 / Toi : (double?)null;

        internal void Add(CareerLine l)
        {
            Seasons++;
            Season = l.Season;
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
        public List<RecordRow> Skaters = new List<RecordRow>(), Goalies = new List<RecordRow>(), Best = new List<RecordRow>();
        /// <summary>The first season on record.</summary>
        public double Since;

        internal static RecordsPage Of(League league, Team team)
        {
            var page = new RecordsPage { Since = league.Season };
            var seasons = new List<RecordRow>();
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
                    if (pos == "G") continue;
                    var one = Row();
                    one.Add(l);
                    seasons.Add(one);
                }
                (pos == "G" ? page.Goalies : page.Skaters).Add(all);
            }
            page.Skaters = page.Skaters.OrderByDescending(r => r.P).ThenByDescending(r => r.G).ThenBy(r => r.Player.Id, StringComparer.Ordinal).Take(50).ToList();
            page.Goalies = page.Goalies.OrderByDescending(r => r.W).ThenBy(r => r.Player.Id, StringComparer.Ordinal).Take(10).ToList();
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
