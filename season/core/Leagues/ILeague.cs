using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    /// <summary>
    /// A league as the game's screens see it. They ask here and never touch the league itself, so they don't know whether it's
    /// a solo league on this computer (<see cref="LocalLeague"/>) or a friends' league on the server. What each screen reads and
    /// does is added with the screen.
    ///
    /// Something that isn't allowed is refused with an InvalidOperationException, whose message is for the player.
    /// </summary>
    public interface ILeague
    {
        string Name { get; }

        /// <summary>The league has changed: what's on screen should be asked for again.</summary>
        event Action? Changed;
        /// <summary>It's being moved on, and has got a bit further. The last one says how it ended.</summary>
        event Action<AdvanceProgress>? Advancing;

        Task<LeagueOverview> Overview();
        Task<List<TeamListing>> Teams();

        Task<HomePage> Home();
        Task<TeamPage> Team(string teamId);
        /// <summary>Null if there's no such player (he's retired).</summary>
        Task<PlayerInfo?> Player(string playerId);
        /// <summary>Everything about him: his career, how his season is going, what can be done with him.</summary>
        Task<PlayerPage?> PlayerPage(string playerId);
        /// <summary>A team's contracts, season by season.</summary>
        Task<ContractsPage> TeamContracts(string teamId);
        /// <summary>Its drafted players who haven't signed, and its farm team.</summary>
        Task<List<ProspectRow>> TeamProspects(string teamId);
        /// <summary>Its season, game by game.</summary>
        Task<TrendsPage> TeamTrends(string teamId);
        /// <summary>The best it has had.</summary>
        Task<RecordsPage> TeamRecords(string teamId);

        /// <summary>What a new deal with one of the player's own men would take.</summary>
        Task<DealTerms> ExtensionTerms(string playerId);
        Task<OfferAnswer> OfferExtension(string playerId, double salary, double years, bool twoWay = false);
        /// <summary>To the farm, or onto waivers if he has to clear them. Says which.</summary>
        Task<string> SendDown(string playerId);
        Task CallUp(string playerId, string? sendDownId = null);
        /// <summary>Hand the lines to the assistant coach, who sets them now and before every game.</summary>
        Task CoachSetsLines();
        /// <summary>Everything about the player's own lines.</summary>
        Task<LineupPage> Lineup();
        /// <summary>Play these lines, set by hand: from then on the coach leaves them alone.</summary>
        Task SetLines(Lines lines);
        /// <summary>The coach's lines as they'd be now, to keep or to change by hand.</summary>
        Task FillInLines();
        /// <summary>The best special units for the lines as they are.</summary>
        Task FillInUnits();
        /// <summary>Tell the coach where to play somebody: "L1" to "L4", "top6", "top9", "bottom6", "P1" to "P3", "top4", "G1", "G2" or "scratch", and a forward's position. Null for wherever he likes. Says what came of it.</summary>
        Task<string> Place(string playerId, string? where, string? position);
        /// <summary>Take back everything he has been told.</summary>
        Task PlaceNobody();
        /// <summary>Play it another way: a group of <see cref="LineupPage.Systems"/> or <see cref="LineupPage.IceTime"/>, and a choice in it.</summary>
        Task SetSystem(string group, string choice);
        /// <summary>Play the four systems the coach would.</summary>
        Task CoachPicksSystems();
        /// <summary>Who works for a team, and its money: the player's own if none is named.</summary>
        Task<StaffPage> TeamStaff(string? teamId = null);
        /// <summary>Hire somebody of <see cref="StaffPage.Pool"/>. A coach, trainer, head scout or goalie coach takes the place of the one there is, whose settlement this is.</summary>
        Task<double> HireStaff(string id);
        /// <summary>Let a skills coach, a goalie coach or a scout go: what it cost.</summary>
        Task<double> ReleaseStaff(string id);
        /// <summary>The players one of the skills coaches could work with, and on what.</summary>
        Task<List<Pupil>> Pupils(string coachId);
        /// <summary>Who a skills coach works with, each on a skill or "auto"; or let him choose.</summary>
        Task SetCoachPlan(string coachId, bool auto, IReadOnlyList<(string PlayerId, string Skill)> players);
        /// <summary>Offers and deals, what every team wants, and what the player's own has up.</summary>
        Task<TradesPage> TradeCenter();
        /// <summary>Everything the player's team and another could trade.</summary>
        Task<DealTable> DealTable(string teamId);
        /// <summary>How a deal looks before it's sent.</summary>
        Task<DealCheck> CheckDeal(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get);
        /// <summary>The least more of ours that would make them say yes. None if nothing would.</summary>
        Task<List<AssetRow>> WhatWouldDoIt(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get);
        /// <summary>Offer it. A team the computer runs answers at once: its status says how.</summary>
        Task<DealRow> OfferDeal(string teamId, IReadOnlyList<DealPart> give, IReadOnlyList<DealPart> get);
        Task<DealRow> AnswerDeal(string id, bool accept);
        Task WithdrawDeal(string id);
        /// <summary>Tell the league who and what is up for trade, and what's wanted for it.</summary>
        Task SetTradeBlock(IReadOnlyList<string> assets, IReadOnlyList<string> needs, string note);
        /// <summary>Players on other teams, the most valuable first.</summary>
        Task<List<AssetRow>> TradeTargets(TargetAsk ask);
        /// <summary>Give a prospect his entry-level deal.</summary>
        Task SignProspect(string playerId, bool toFarm);
        /// <summary>Let a man go. What's left of his contract is bought out.</summary>
        Task Release(string playerId);

        Task<StandingsPage> Standings();
        /// <summary>The season's games, its dates and the play-offs.</summary>
        Task<SchedulePage> Schedule();
        /// <summary>One game: how it went, or who's playing. Null if there's no such game this season.</summary>
        Task<GamePage?> Game(double gameId);
        /// <summary>One of today's games, to be watched play by play. It's played now, and the day uses its result.</summary>
        Task<WatchedGame> Watch(double gameId);
        /// <summary>Everybody's numbers.</summary>
        Task<StatsPage> Stats(StatsAsk ask);
        /// <summary>The best outside the league: prospects, or those still to be drafted.</summary>
        Task<MinorsPage> Minors(bool undrafted, double? season = null);
        Task<List<TeamStatsRow>> TeamStats();
        /// <summary>What has happened, everywhere or to one team.</summary>
        Task<NewsPage> News(string? teamId = null);
        Task<HistoryPage> History();
        Task<SummerPage> Summer();
        /// <summary>Put a prospect on the player's own list for the draft, or take him off it.</summary>
        Task WatchProspect(string playerId, bool on);

        /// <summary>Teams and players by name.</summary>
        Task<SearchResults> Search(string text, int most = 12);

        /// <summary>What a player looks like, as the match writes it (Look.Write); null for how he looks by himself.</summary>
        Task SetLook(string playerId, string? look);

        /// <summary>Become a team's manager.</summary>
        Task ClaimTeam(string teamId);
        /// <summary>Hand the team back to the AI.</summary>
        Task ReleaseTeam();

        Task<List<SliderSetting>> SimSettings();
        Task UpdateSimSettings(IReadOnlyDictionary<string, double> values);

        /// <summary>Move the league on. It ends when the target is reached, or when it's cancelled or fails (which isn't thrown).</summary>
        Task<AdvanceProgress> Advance(AdvanceTarget target);
        void CancelAdvance();
        /// <summary>The advance under way, or the last one. Null if there hasn't been any.</summary>
        AdvanceProgress? Progress { get; }
        /// <summary>The last times it was moved on, newest first.</summary>
        Task<List<AdvanceEntry>> AdvanceLog();

        /// <summary>What the player has been told, newest first.</summary>
        Task<List<Notice>> Notices(int limit = 40);
        /// <summary>Mark a notice as read, or all of them.</summary>
        Task MarkRead(double? id = null);
    }
}
