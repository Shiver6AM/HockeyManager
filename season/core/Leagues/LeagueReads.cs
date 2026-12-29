using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    /// <summary>
    /// A league's pages, made from the league itself: the same for a solo league (<see cref="LocalLeague"/>) and for a friends' league, of which
    /// this computer keeps a copy (<see cref="ServerLeague"/>). What's done to a league is up to them.
    /// </summary>
    public abstract class LeagueReads
    {
        /// <summary>Look something up. <paramref name="f"/> mustn't change the league or keep any of it.</summary>
        internal abstract Task<T> Read<T>(Func<League, T> f);

        /// <summary>A game's box score, while the league is being read. Null if there isn't one.</summary>
        private protected abstract BoxScore? Box(double season, double gameId);

        /// <summary>The player, as a team's manager in the league document.</summary>
        internal const string Me = "me";

        internal static Team? Mine(League league) => league.Teams.Values().Find(Is);

        private protected static bool Is(Team t) => t.Controller.Kind == "human" && t.Controller.UserId == Me;

        private protected static InvalidOperationException No(string why) => new InvalidOperationException(why);

        private protected static Team Their(League league, string teamId) => league.Teams.TryGet(teamId, out var team) ? team : throw No("No such team");

        private protected static Team Ours(League league) => Mine(league) ?? throw No("You don't manage a team");

        private protected static Player Man(League league, string playerId) => league.Players.TryGet(playerId, out var p) ? p : throw No("He isn't in the league any more");

        /// <summary>A copy to get teams ready on.</summary>
        private protected static League Another(League league) => LeagueFile.Parse(LeagueFile.ToJson(league));

        public Task<List<SliderSetting>> SimSettings() => Read(league => Sliders.All.Select(s => new SliderSetting { Slider = s, Value = Sliders.Get(league, s.Key) }).ToList());

        public Task<List<TeamListing>> Teams() => Read(league =>
            Js.Sort(league.Teams.Values().Select(t => new TeamListing { Team = new TeamInfo(t), Rating = TeamListing.Rate(league, t), Mine = Is(t), Taken = t.Controller.Kind == "human" }).ToList(), (a, b) =>
            {
                double by = string.CompareOrdinal(a.Team.Conference, b.Team.Conference);
                if (by == 0) by = string.CompareOrdinal(a.Team.Division, b.Team.Division);
                return by != 0 ? by : string.CompareOrdinal(a.Team.City, b.Team.City);
            }));

        /// <summary>What the league itself says about where it is. Its name, notices and who may move it on aren't in it.</summary>
        private protected static LeagueOverview OverviewOf(League league, double now)
        {
            var os = league.Offseason;
            var season = league.Phase == "regular-season";
            var mine = Mine(league);
            return new LeagueOverview
            {
                Season = league.Season,
                Day = league.Day,
                LastRegularDay = GameDay.LastDay(league),
                GamesToday = league.Schedule.Count(g => g.Day == league.Day),
                Phase = league.Phase,
                StageLabel = Calendar.Label(league, now),
                OffseasonStage = os?.Stage,
                ResignDay = os?.Stage == "re-sign" ? os.ResignDay ?? Offseason.ResignDays : (double?)null,
                FreeAgencyDay = os?.Stage == "free-agency" ? Calendar.FreeDay(os) : (double?)null,
                FreshStart = league.FreshStart == true,
                FantasyOnClock = league.Fantasy != null && league.Fantasy.Done != true ? FantasyDrafts.OnTheClock(league)?.TeamId : null,
                TradeDeadline = season ? Trades.Deadline(league) : (double?)null,
                DaysToDeadline = Trades.DaysToDeadline(league),
                TradeOffers = (league.Trades ?? new List<TradeProposal>()).Where(t => t.Status == "pending" && mine != null && t.ToTeam == mine.Id).Select(t => new OfferSummary
                {
                    Id = t.Id,
                    From = new TeamInfo(league.Teams[t.FromTeam]),
                    FromAi = t.Ai != null,
                    YouGet = t.Give.Select(a => Trades.Describe(league, a)).ToList(),
                    YouGive = t.Get.Select(a => Trades.Describe(league, a)).ToList(),
                    DaysLeft = AiOffers.DaysLeft(league, t),
                }).ToList(),
                Champion = string.IsNullOrEmpty(league.Playoffs?.Champion) ? null : new TeamInfo(league.Teams[league.Playoffs!.Champion!]),
                MyTeam = mine == null ? null : new TeamInfo(mine),
                Teams = league.Teams.Values().Select(t => new TeamInfo(t)).ToList(),
                Designs = league.DesignsRev ?? 0,
            };
        }

        public Task<Dictionary<string, string>> Designs() => Read(league =>
        {
            var all = new Dictionary<string, string>();
            if (league.Designs == null) return all;
            foreach (var t in league.Teams.Values())
                if (league.Designs.TryGet(t.Id, out var d))
                {
                    var w = new JsWriter();
                    d.Write(w);
                    all[t.Abbr] = w.ToString();
                }
            return all;
        });

        public virtual Task<HomePage> Home() => Read(league => HomePage.Of(league, Mine(league)));

        public Task<TeamPage> Team(string teamId) => Read(league =>
            TeamPage.Of(league, league.Teams.TryGet(teamId, out var team) ? team : throw new InvalidOperationException("No such team"), Mine(league)));

        public Task<PlayerInfo?> Player(string playerId) => Read(league => league.Players.TryGet(playerId, out var p) ? Memo.Within(() => PlayerInfo.Seen(league, p, Mine(league))) : null);

        public Task<SearchResults> Search(string text, int most = 12) => Read(league => SearchResults.Of(league, text, Mine(league), most));

        public Task<ContractsPage> TeamContracts(string teamId) => Read(league => ContractsPage.Of(league, Their(league, teamId), Mine(league)));

        public Task<List<ProspectRow>> TeamProspects(string teamId) => Read(league => ProspectRow.Of(league, Their(league, teamId), Mine(league)));

        public Task<TrendsPage> TeamTrends(string teamId) => Read(league => TrendsPage.Of(league, Their(league, teamId)));

        public Task<RecordsPage> TeamRecords(string teamId) => Read(league => RecordsPage.Of(league, Their(league, teamId)));

        public Task<PlayerPage?> PlayerPage(string playerId) => Read(league =>
            league.Players.TryGet(playerId, out var p) ? HockeyGM.Season.PlayerPage.Of(league, p, Mine(league), g => Box(league.Season, g.Id))
            : league.Retired != null && league.Retired.TryGet(playerId, out var gone) ? HockeyGM.Season.PlayerPage.Of(league, gone) : null);

        /// <summary>What he asks for: what he has told the league this summer, or what he'd ask anyone.</summary>
        private protected static ContractOffer Asked(League league, Player p) =>
            league.Offseason != null && league.Offseason.Expiring.TryGet(p.Id, out var asked) ? asked : Contracts.Asking(league, p);

        public Task<DealTerms> ExtensionTerms(string playerId) => Read(league => Memo.Within(() =>
        {
            var p = Man(league, playerId);
            var (terms, next) = (DealTerms.Of(league, p, Ours(league), Asked(league, p)), league.Season + 1);
            // (What he's down for then already comes off: his new deal takes its place.)
            terms.Room = (next, Contracts.CapRoom(league, Ours(league), next) + Contracts.CapHitIn(league, p, next));
            return terms;
        }));

        private protected const int MostWatched = 100;

        /// <summary>What the player's team did in games that have been read already. (They don't change, and there are 82 a season.)</summary>
        private readonly Dictionary<(double Season, double Game, string Team), GameNote> _notes = new Dictionary<(double, double, string), GameNote>();

        public Task<StandingsPage> Standings() => Read(league => StandingsPage.Of(league, Mine(league)));

        public Task<SchedulePage> Schedule() => Read(league =>
        {
            var mine = Mine(league);
            return SchedulePage.Of(league, mine, g =>
            {
                var key = (league.Season, g.Id, mine!.Id);
                if (_notes.TryGetValue(key, out var note)) return note;
                return (g.Result!.Box ?? Box(league.Season, g.Id)) is { } box ? _notes[key] = GameNote.Of(league, box, mine.Id, g.Home == mine.Id) : null;
            });
        });

        public Task<GamePage?> Game(double gameId) => Read(league => GamePage.Of(league, gameId, Mine(league), g => Box(league.Season, g.Id)));

        public Task<StatsPage> Stats(StatsAsk ask) => Read(league => StatsPage.Of(league, ask, Mine(league)));

        public Task<MinorsPage> Minors(bool undrafted, double? season = null) => Read(league => MinorsPage.Of(league, undrafted, season, Mine(league)));

        public Task<List<TeamStatsRow>> TeamStats() => Read(league => Memo.Within(() => TeamStatsRow.All(league)));

        public Task<NewsPage> News(string? teamId = null) => Read(league => NewsPage.Of(league, teamId));

        public Task<HistoryPage> History() => Read(HistoryPage.Of);

        public Task<SummerPage> Summer() => Read(league => SummerPage.Of(league, Mine(league)));

        public Task<LineupPage> Lineup() => Read(league => Memo.Within(() => LineupPage.Of(league, Ours(league))));

        public Task<StaffPage> TeamStaff(string? teamId = null) => Read(league => Memo.Within(() => StaffPage.Of(league, teamId == null ? Ours(league) : Their(league, teamId), Mine(league))));

        public Task<List<Pupil>> Pupils(string coachId) => Read(league => Memo.Within(() =>
        {
            var team = Ours(league);
            return Pupil.Of(league, team, Skills.CoachesOf(team).Find(c => c.Id == coachId) ?? throw No("Not one of your coaches"));
        }));

        private protected static List<TradeAsset> Parts(IReadOnlyList<DealPart> xs) => xs.Select(x => x.Asset).ToList();

        public Task<TradesPage> TradeCenter() => Read(league => TradesPage.Of(league, Ours(league)));

        public Task<DealTable> DealTable(string teamId) => Read(league => Memo.Within(() =>
        {
            var (mine, theirs) = (Ours(league), Their(league, teamId));
            return new DealTable { Mine = DealSide.Of(league, mine, mine, theirs), Theirs = DealSide.Of(league, theirs, mine, mine) };
        }));

        public Task<DealCheck> CheckDeal(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get) => Read(league => Memo.Within(() => DealCheck.Of(league, Ours(league), Their(league, teamId), Parts(give), Parts(get))));

        public Task<List<AssetRow>> WhatWouldDoIt(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get) => Read(league =>
        {
            var (mine, theirs) = (Ours(league), Their(league, teamId));
            if (theirs.Controller.Kind != "ai") throw No("Only teams run by the computer answer that");
            var more = Trades.Ask(league, theirs.Id, mine.Id, Parts(give), Parts(get));
            return Memo.Within(() => (more ?? new List<TradeAsset>()).Select(a => AssetRow.Of(league, mine, a)).ToList());
        });

        public Task<List<AssetRow>> TradeTargets(TargetAsk ask) => Read(league => Memo.Within(() => ask.Find(league, Ours(league))));

        private protected static string BidIn(League league, Player p)
        {
            var due = FreeAgency.DecidesIn(league, p.Id) ?? 0;
            return $"Your offer to {Signings.Name(p)} is in. He decides {(due <= 0 ? "today" : due == 1 ? "tomorrow" : $"in {Js.Text(due)} days")}.";
        }

        private protected static ContractOffer Deal(double salary, double years, bool twoWay) => new ContractOffer { Salary = Contracts.Round25K(salary), Years = years, TwoWay = twoWay ? true : (bool?)null };

        public Task<FreeAgentsPage> FreeAgents() => Read(league => FreeAgentsPage.Of(league, Ours(league)));

        public Task<OwnDealsPage> OwnDeals() => Read(league => OwnDealsPage.Of(league, Ours(league)));

        public Task<RestrictedPage> Restricted() => Read(league => RestrictedPage.Of(league, Ours(league)));

        public Task<WaiversPage> WaiverWire() => Read(league => WaiversPage.Of(league, Ours(league)));

        public Task<DraftPage> Draft() => Read(league => DraftPage.Of(league, Mine(league), MostWatched));

        public Task<ScoutsPage> Scouts() => Read(league => ScoutsPage.Of(league, Ours(league)));

        public Task<FantasyPage?> Fantasy() => Read(league => FantasyPage.Of(league, Mine(league)));

        public Task<RulesPage> Rules() => Read(RulesPage.Of);

        // ---- What's done the same way in both: worked out on a copy for a friends' league, and then asked of the website ----

        /// <summary>The coach sets the lines again after a change, if they're his to set.</summary>
        private protected static string Rebuilt(League league, Team team, string said)
        {
            if (team.AutoLines != true) return said;
            try
            {
                var (lines, up) = Rosters.RebuildLines(league, team);
                team.Lines = lines;
                return up.Count == 0 ? said : $"{said} Short of players, he called up {string.Join(" and ", up.Select(id => Signings.Name(league.Players[id])))}.";
            }
            catch (NotEnoughPlayers)
            {
                return $"{said} He'll set the lines on game day.";
            }
        }

        private protected static readonly Dictionary<string, string> Places = new Dictionary<string, string>
        {
            ["L1"] = "F", ["L2"] = "F", ["L3"] = "F", ["L4"] = "F", ["top6"] = "F", ["top9"] = "F", ["bottom6"] = "F", ["P1"] = "D", ["P2"] = "D", ["P3"] = "D", ["top4"] = "D", ["G1"] = "G", ["G2"] = "G", ["scratch"] = "FDG",
        };

        private protected static void SetSystem(League league, Team team, string group, string choice)
        {
            var now = team.Tactics ??= Systems.DefaultTactics();
            var to = new Tactics { Forecheck = now.Forecheck, Offense = now.Offense, Pp = now.Pp, Pk = now.Pk, FUsage = now.FUsage, DUsage = now.DUsage };
            bool In(IReadOnlyList<string> all) => all.Contains(choice) ? true : throw No("There's no such way to play");
            switch (group)
            {
                case "forecheck" when In(Systems.Forechecks): to.Forecheck = choice; break;
                case "offense" when In(Systems.Offenses): to.Offense = choice; break;
                case "pp" when In(Systems.PowerPlays): to.Pp = choice; break;
                case "pk" when In(Systems.PenaltyKills): to.Pk = choice; break;
                case "forwards" when In(new[] { "balanced", "top-heavy", "top6", "top9", "roll4" }): to.FUsage = choice; break;
                case "defense" when In(new[] { "balanced", "top2", "top4", "roll3" }): to.DUsage = choice; break;
                default: throw No("There's no such way to play");
            }
            team.Tactics = to;
            if (team.AutoLines == true) Rebuilt(league, team, "");
            // A new formation has other spots on the power play. The rest of the manager's lines stay.
            else if (now.Pp != to.Pp)
            {
                var lines = team.Lines.Copy();
                lines.Pp = new List<List<string>>();
                team.Lines = Lineups.Complete(lines, Farm.ActiveRoster(league, team), to);
            }
        }

        /// <summary>Without him, the assistant coach takes over the lines until the manager sees to them.</summary>
        private protected static void FixLines(League league, Team team, string playerId)
        {
            var lines = team.Lines;
            if (team.AutoLines != true && !lines.Skaters().Contains(playerId) && !lines.Goalies.Contains(playerId)) return;
            team.AutoLines = true;
            try
            {
                team.Lines = Rosters.CoachLines(league, team);
            }
            catch (NotEnoughPlayers)
            {
                // (Short of men until somebody is called up on game day.)
            }
        }

        private protected const int SmallestRoster = 20;

        internal static string Down(League league, string playerId)
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            if (Farm.NhlRoster(league, team).Count(x => x.Id != p.Id) < SmallestRoster) throw No($"You need at least {SmallestRoster} players on the main roster");
            var to = Waivers.AssignToFarm(league, team, p);
            FixLines(league, team, p.Id);
            return to == "waivers" ? $"{Signings.Name(p)} is on waivers. He goes down if nobody claims him by the next day." : $"{Signings.Name(p)} goes to {Farm.AffiliateLabel(league, team)}.";
        }

        internal static void CoachesLines(League league)
        {
            var team = Ours(league);
            team.Lines = Rosters.RebuildLines(league, team).Lines;
            team.AutoLines = false;
        }

        internal static void BestUnits(League league)
        {
            var team = Ours(league);
            team.Lines = Lineups.Complete(team.Lines, Farm.ActiveRoster(league, team), team.Tactics, true);
        }

        internal static string PlaceHim(League league, string playerId, string? where, string? position)
        {
            var (team, p) = (Ours(league), Man(league, playerId));
            if (p.TeamId != team.Id) throw No("He doesn't play for you");
            var forward = new[] { "C", "LW", "RW" };
            if (where != null)
            {
                if (!Places.TryGetValue(where, out var of)) throw No("There's no such place");
                var ok = where == "scratch" || (p.Pos == "G" ? of == "G" : of == "D" ? Positions.Plays(p, "D") : of == "F" && forward.Any(x => Positions.Plays(p, x)));
                if (!ok) throw No($"{Signings.Name(p)} can't be placed there");
            }
            if (position != null && (p.Pos == "G" || Array.IndexOf(forward, position) < 0)) throw No("That isn't a position to place him at");
            var pins = team.LinePins ??= new JsMap<LinePin>();
            if (where == null && position == null) pins.Remove(playerId);
            else pins[playerId] = new LinePin { Slot = where, Pos = position };
            return Rebuilt(league, team, where == null && position == null ? $"The coach decides about {p.LastName}." : $"The coach has been told about {p.LastName}.");
        }

        internal static void CoachesSystems(League league)
        {
            var team = Ours(league);
            var best = Systems.Suggest(Farm.ActiveRoster(league, team).Where(p => p.Pos != "G").ToList());
            foreach (var (group, choice) in new[] { ("forecheck", best.Forecheck), ("offense", best.Offense), ("pp", best.Pp), ("pk", best.Pk) }) SetSystem(league, team, group, choice);
        }

        internal static double Hire(League league, string id)
        {
            var team = Ours(league);
            if (league.StaffPool?.Exists(s => s.Id == id) == true) return Staff.Hire(league, team, id);
            if (league.ScoutPool?.Exists(s => s.Id == id) == true)
            {
                Scouting.Hire(league, team, id);
                return 0;
            }
            var before = team.Finances?.Staff ?? 0;
            Skills.Hire(league, team, id);
            return (team.Finances?.Staff ?? 0) - before; // (a goalie coach takes the old one's place)
        }

        internal static double LetGoOf(League league, string id)
        {
            var team = Ours(league);
            return team.Scouts?.Exists(s => s.Id == id) == true ? Scouting.Release(league, team, id) : Skills.Release(league, team, id);
        }
    }
}
