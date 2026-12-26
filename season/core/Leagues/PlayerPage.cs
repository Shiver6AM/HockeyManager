using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A season of a player's career.</summary>
    public sealed class CareerRow
    {
        public double Season, Age;
        /// <summary>At the end of it. Null for the one that's on.</summary>
        public double? Overall;
        public TeamInfo? Team;
        public SkaterLine? Skater, PlayoffSkater;
        public GoalieLine? Goalie, PlayoffGoalie;
        /// <summary>Where he played outside the league, if he did: "Owen Sound, OHL".</summary>
        public string? Minor;
        public double MinorGp, MinorG, MinorA;
    }

    /// <summary>One of a player's last games.</summary>
    public sealed class PlayerGame
    {
        public GameInfo Game = null!;
        /// <summary>Whether he was in it.</summary>
        public bool Played;
        public double G, A, Pm, Shots, Hits, Toi, Sa, Ga;
    }

    /// <summary>Everything about one player.</summary>
    public sealed class PlayerPage
    {
        public PlayerInfo Player = null!;
        /// <summary>He's on the player's own team, or one of its prospects.</summary>
        public bool Mine;
        /// <summary>Where he's used: "Line 1", "first power play".</summary>
        public List<string> Plays = new List<string>();
        public (double Season, double Round, double Overall, TeamInfo Team)? Draft;
        /// <summary>An offer the player has out to him: re-signing him, or a bid.</summary>
        public (double Salary, double Years)? Offer;
        public double Coachability;
        public string? Interest;
        public List<(string Why, bool Good)> Reasons = new List<(string, bool)>();
        /// <summary>To let him go: a season, for how many, and in all.</summary>
        public (double PerSeason, double Seasons, double Total)? Buyout;
        public List<CareerRow> Career = new List<CareerRow>();
        public List<PlayerGame> Games = new List<PlayerGame>();
        /// <summary>His season against what's expected of him. Null until he's played enough to say.</summary>
        public string? SeasonLabel;
        public double SeasonZ, SeasonBonus;
        /// <summary>What it's judged on: how far above or below, and its share of it (0 to 1).</summary>
        public List<(string Label, double Z, double Weight)> SeasonParts = new List<(string, double, double)>();
        /// <summary>Who's working with him, on what, how far along the next point is, and what a season of it adds.</summary>
        public (string Coach, string Skill, double Progress, double Pace)? Training;
        /// <summary>What coaching has added this season.</summary>
        public List<(string Skill, double Points)> Gains = new List<(string, double)>();
        /// <summary>What the team's best coach for it could add in a season.</summary>
        public List<(string Skill, string Coach, double Points)> Could = new List<(string, string, double)>();
        public List<(double Season, double Day, string What, double Days)> Injuries = new List<(double, double, string, double)>();
        public List<(double Season, string Award, string Note)> Awards = new List<(double, string, string)>();
        /// <summary>His place in his team's scoring. 0 if he has none.</summary>
        public int TeamRank;
        public bool CanExtend, CanSend, CanCallUp, CanSign, CanRelease;
        /// <summary>He can still be drafted, so he can go on the list of those to watch; and whether he's on it.</summary>
        public bool CanWatch, Watched;
        /// <summary>Why he can go down without waivers; null if he'd have to clear them.</summary>
        public string? Exempt;

        internal static PlayerPage Of(League league, Player p, Team? viewer, Func<ScheduledGame, BoxScore?> box) => Memo.Within(() =>
        {
            var team = p.TeamId != null ? league.Teams[p.TeamId] : null;
            var page = new PlayerPage
            {
                Player = PlayerInfo.Seen(league, p, viewer),
                Mine = viewer != null && (p.TeamId == viewer.Id || p.ProspectOf == viewer.Id),
                Coachability = Skills.Coachability(p, league.Season),
            };
            TeamInfo? Info(string? id) => id != null && league.Teams.TryGet(id, out var t) ? new TeamInfo(t) : null;
            if (p.Draft is { } d && Info(d.TeamId) is { } by) page.Draft = (d.Season, d.Round, d.Overall, by);
            foreach (var l in RecordsPage.Lines(league, p).OrderByDescending(l => l.Season))
                page.Career.Add(new CareerRow
                {
                    Season = l.Season, Age = l.Age, Overall = l.Season == league.Season && league.Phase != "offseason" ? (double?)null : l.Overall, Team = Info(l.TeamId),
                    Skater = l.Skater == null ? null : new SkaterLine(l.Skater), PlayoffSkater = l.PlayoffSkater == null ? null : new SkaterLine(l.PlayoffSkater),
                    Goalie = l.Goalie == null ? null : new GoalieLine(l.Goalie), PlayoffGoalie = l.PlayoffGoalie == null ? null : new GoalieLine(l.PlayoffGoalie),
                    Minor = l.Minor == null ? null : string.IsNullOrEmpty(l.Minor.Team) ? l.Minor.League : $"{l.Minor.Team}, {l.Minor.League}",
                    MinorGp = l.Minor?.Gp ?? 0, MinorG = l.Minor?.G ?? 0, MinorA = l.Minor?.A ?? 0,
                });
            foreach (var h in league.History)
                foreach (var a in h.Awards.Entries())
                    if (a.Value.PlayerId == p.Id) page.Awards.Add((h.Season, a.Key, a.Value.Note));
            page.Awards.Reverse();
            foreach (var x in p.InjuryLog ?? new List<PastInjury>()) page.Injuries.Add((x.Season, x.Day, x.Type, x.Days));
            page.Injuries.Reverse();
            if (!page.Player.Scouted) return page; // the rest is for whoever has watched him

            Judge(league, p, page);
            foreach (var x in p.TrainingLog is { } log && log.Season == league.Season ? log.Gains.Entries() : Enumerable.Empty<KeyValuePair<string, double>>())
                page.Gains.Add((Skills.Named(x.Key).Label, x.Value));
            if (team != null)
            {
                foreach (var x in Skills.PlanFor(league, team))
                    if (x.Player.Id == p.Id) page.Training = (x.Coach.Name, x.Skill.Label, (p.TrainingProgress?.Or(x.Skill.Name, 0) ?? 0) % 1, Skills.SeasonGain(league, x.Coach, p, x.Skill));
                foreach (var s in Skills.For(p))
                {
                    var best = Skills.CoachesOf(team).Where(c => c.Specialties.Contains(s.Group)).Select(c => (c.Name, Points: Skills.SeasonGain(league, c, p, s))).OrderByDescending(c => c.Points).FirstOrDefault();
                    if (best.Points > 0) page.Could.Add((s.Label, best.Name, best.Points));
                }
                page.Could = page.Could.OrderByDescending(c => c.Points).Take(6).ToList();
                Use(team.Lines, p.Id, page.Plays);
                if (league.SkaterStats.Has(p.Id))
                    page.TeamRank = 1 + team.Roster.Count(id => league.SkaterStats.TryGet(id, out var s) && s.G + s.A > league.SkaterStats[p.Id].G + league.SkaterStats[p.Id].A);
                // His team's last games, and what he did in them.
                foreach (var g in GameInfo.All(league).Where(g => g.Result != null && (g.Home == team.Id || g.Away == team.Id)).OrderByDescending(g => g.Day).Take(6))
                {
                    var game = new PlayerGame { Game = GameInfo.Of(league, g) };
                    var b = g.Result!.Box ?? box(g);
                    if (b != null && b.Skaters.TryGet(p.Id, out var s)) (game.Played, game.G, game.A, game.Pm, game.Shots, game.Hits, game.Toi) = (true, s.G, s.A, s.Pm, s.Sog, s.Hits, s.Toi);
                    if (b != null && b.Goalies.TryGet(p.Id, out var k) && k.Toi > 0) (game.Played, game.Sa, game.Ga, game.Toi) = (true, k.Sa, k.Ga, k.Toi);
                    page.Games.Add(game);
                }
            }
            page.CanWatch = viewer != null && p.TeamId == null && p.ProspectOf == null && Scouting.IsDraftClass(p);
            page.Watched = page.CanWatch && viewer!.Watchlist?.Contains(p.Id) == true;
            if (!page.Mine) return page;
            var interest = Negotiation.InterestIn(league, p, viewer!);
            page.Interest = interest.Label;
            page.Reasons = interest.Factors.Select(f => (f.Label, f.Effect > 0)).ToList();
            page.Buyout = Contracts.Buyout(league, p);
            page.CanSign = p.ProspectOf == viewer!.Id;
            page.CanRelease = true;
            page.CanExtend = p.Extension == null && Signings.CanExtend(league, p);
            page.CanCallUp = p.TeamId != null && p.Farm == true;
            page.CanSend = p.TeamId != null && p.Farm != true && p.OnWaivers != true;
            page.Exempt = Waivers.Exemption(league, p);
            if (league.Offseason?.PendingOffers != null && league.Offseason.PendingOffers.TryGet(p.Id, out var sent) && sent.TeamId == viewer.Id) page.Offer = (sent.Offer.Salary, sent.Offer.Years);
            return page;
        });

        private static void Judge(League league, Player p, PlayerPage page)
        {
            if (league.Phase == "offseason")
            {
                // It's over, and he has developed since: what it was judged as then.
                if (league.Offseason?.Performance == null || !league.Offseason.Performance.TryGet(p.Id, out var done)) return;
                (page.SeasonZ, page.SeasonBonus, page.SeasonLabel) = (done.Item1, done.Item2, Performance.Label(done.Item1));
                page.SeasonParts = Performance.Unpack(p, done.Item1, done.Item3).Select(x => (x.Label, x.Z, x.Weight)).ToList();
            }
            else if (Performance.OfSeason(league).TryGet(p.Id, out var now))
            {
                (page.SeasonZ, page.SeasonBonus, page.SeasonLabel) = (now.Z, now.Bonus, now.Label);
                page.SeasonParts = now.Parts.Select(x => (x.Label, x.Z, x.Weight)).ToList();
            }
        }

        internal static void Use(Lines lines, string id, List<string> plays)
        {
            void In(List<List<string>>? units, Func<int, string> what)
            {
                for (var i = 0; i < (units?.Count ?? 0); i++)
                    if (units![i].Contains(id)) plays.Add(what(i));
            }
            In(lines.Forwards, i => $"Line {i + 1}");
            In(lines.Defense, i => $"Pair {i + 1}");
            if (lines.Goalies.IndexOf(id) is var g && g >= 0) plays.Add(g == 0 ? "Starter" : "Backup");
            In(lines.Pp, i => i == 0 ? "first power play" : "second power play");
            In(lines.Pk, i => i == 0 ? "first penalty kill" : "second penalty kill");
            if (lines.Shootout?.Contains(id) == true) plays.Add("shootout");
        }
    }

    /// <summary>What a new deal would take: what he asks, and what his agent says each length would cost.</summary>
    public sealed class DealTerms
    {
        public double AskSalary, AskYears;
        /// <summary>How much he'd like to be here, 0 to 100, and in words.</summary>
        public double InterestScore;
        public string Interest = "", Term = "";
        public List<(string Why, bool Good)> Reasons = new List<(string, bool)>();
        public List<string> Priorities = new List<string>();
        public List<(double Years, double Salary)> Estimates = new List<(double, double)>();
        /// <summary>Times he'll still listen.</summary>
        public double AttemptsLeft;

        /// <summary>The twin of the site's dealTerms (deal.ts).</summary>
        internal static DealTerms Of(League league, Player p, Team team, ContractOffer general, double round = 0)
        {
            var ask = Negotiation.AskFrom(league, p, team, general);
            var interest = Negotiation.InterestIn(league, p, team);
            var noise = 1 + new Rng(Rng.DeriveSeed(league.Seed, $"agent:{Js.Text(league.Season)}:{p.Id}:{team.Id}")).Normal(0, 0.03);
            var talks = league.Negotiations != null && league.Negotiations.TryGet(p.Id, out var n) && n.TeamId == team.Id && n.Season == league.Season ? n.Attempts : 0;
            return new DealTerms
            {
                AskSalary = ask.Salary, AskYears = ask.Years, Interest = interest.Label, InterestScore = interest.Score, Term = Negotiation.Term(league, p).Label,
                Reasons = interest.Factors.Select(f => (f.Label, f.Effect > 0)).ToList(), Priorities = Negotiation.Priorities(p),
                Estimates = Negotiation.PriceByTerm(league, p, team, general, round).Select(x => (x.Years, Contracts.Round25K(x.Salary * noise))).ToList(),
                AttemptsLeft = Math.Max(0, Negotiation.MaxAttempts - talks),
            };
        }
    }

    /// <summary>What came of an offer.</summary>
    public sealed class OfferAnswer
    {
        public bool Accepted;
        /// <summary>His agent answers tomorrow.</summary>
        public bool Waiting;
        /// <summary>He won't discuss it any more.</summary>
        public bool Over;
        public string Message = "";
        /// <summary>What he'd take instead.</summary>
        public double? CounterSalary, CounterYears;
        public bool CounterTwoWay;
        public double AttemptsLeft;

        internal static OfferAnswer Of(OfferReply r) => new OfferAnswer
        {
            Accepted = r.Result == "accept", Over = r.Result == "refuse", Message = r.Message, CounterSalary = r.Counter?.Salary, CounterYears = r.Counter?.Years, CounterTwoWay = r.Counter?.TwoWay == true, AttemptsLeft = r.AttemptsLeft,
        };
    }
}
