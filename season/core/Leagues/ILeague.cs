using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    /// <summary>
    /// A league as the game's screens see it. They ask here and never touch the league itself, so they don't know whether it's
    /// a solo league on this computer (<see cref="LocalLeague"/>) or a friends' league on the website (<see cref="ServerLeague"/>). What each screen reads and
    /// does is added with the screen.
    ///
    /// Something that isn't allowed is refused with an InvalidOperationException, whose message is for the player.
    /// </summary>
    public interface ILeague
    {
        /// <summary>Which one: the name of its save, or of the league on the website.</summary>
        string Id { get; }
        string Name { get; }
        /// <summary>What's wrong with keeping it, for as long as it is: it can't be saved, or the website can't be reached.</summary>
        string? Trouble { get; }
        /// <summary>Save what's to be saved, and let go of it.</summary>
        Task Close();

        /// <summary>The league has changed: what's on screen should be asked for again.</summary>
        event Action? Changed;
        /// <summary>It's being moved on, and has got a bit further. The last one says how it ended.</summary>
        event Action<AdvanceProgress>? Advancing;

        Task<LeagueOverview> Overview();
        /// <summary>What the teams that have been designed wear, by abbreviation, as match.schema.json has it. Ask again when the overview's Designs moves.</summary>
        Task<Dictionary<string, string>> Designs();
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
        /// <summary>The commissioner's word on a trade that waits for it.</summary>
        Task ReviewDeal(string id, bool approve);
        /// <summary>Whether trades wait for the commissioner in a friends' league.</summary>
        Task SetReview(bool on);
        /// <summary>Tell the league who and what is up for trade, and what's wanted for it.</summary>
        Task SetTradeBlock(IReadOnlyList<string> assets, IReadOnlyList<string> needs, string note);
        /// <summary>Players on other teams, the most valuable first.</summary>
        Task<List<AssetRow>> TradeTargets(TargetAsk ask);
        /// <summary>Who's on the market, or about to be, and who has signed.</summary>
        Task<FreeAgentsPage> FreeAgents();
        /// <summary>The player's own men whose deals are running out.</summary>
        Task<OwnDealsPage> OwnDeals();
        /// <summary>Restricted free agents: the player's own, and those another team could be outbid for.</summary>
        Task<RestrictedPage> Restricted();
        Task<WaiversPage> WaiverWire();
        /// <summary>An offer to a free agent. During free agency it's sealed and he decides in a few days (it takes the place of an earlier one); otherwise he answers at once.</summary>
        Task<OfferAnswer> OfferFreeAgent(string playerId, double salary, double years, bool twoWay = false);
        Task WithdrawBid(string playerId);
        /// <summary>An offer sheet for another team's restricted free agent, who may sign it and whose team may then match it.</summary>
        Task OfferSheet(string playerId, double salary, double years);
        Task WithdrawSheet(string playerId);
        /// <summary>Match the sheet one of ours has signed, or let him go for the picks.</summary>
        Task DecideSheet(string playerId, bool match);
        /// <summary>Walk away from what an arbitrator awarded one of ours, who's then free.</summary>
        Task DeclineAward(string playerId);
        /// <summary>Claim a man on waivers, or take the claim back. It's settled the next day.</summary>
        Task ClaimWaiver(string playerId, bool on);
        /// <summary>Let one of ours go when his deal ends, or take that back.</summary>
        Task LetGo(string playerId, bool on);
        /// <summary>Make a restricted free agent of ours his qualifying offer, which keeps the right to match for him.</summary>
        Task Qualify(string playerId, bool on);
        /// <summary>The same for all of ours who have no new deal and aren't being let go: how many.</summary>
        Task<int> QualifyEveryone(bool on);
        /// <summary>Take back an offer to one of ours that he's thinking over.</summary>
        Task WithdrawExtension(string playerId);
        /// <summary>Take the deal he came back with.</summary>
        Task AcceptCounter(string playerId);
        /// <summary>The coming draft: its class all season, and the picks while it's held.</summary>
        Task<DraftPage> Draft();
        /// <summary>Hold the lottery, start the clock, let the others pick until it's the player's turn, let the computer finish it, or stop the clock.</summary>
        Task RunDraft(DraftMove move);
        Task MakePick(string playerId);
        /// <summary>Whom to take if the player doesn't pick in time, the first choice first.</summary>
        Task SetDraftList(IReadOnlyList<string> playerIds);
        /// <summary>The player's scouts, those for hire, and what's known of each region.</summary>
        Task<ScoutsPage> Scouts();
        /// <summary>Send a scout to a region, or "auto" for wherever the head scout wants him.</summary>
        Task AssignScout(string scoutId, string region);
        /// <summary>Have a scout follow prospects who all play in one league.</summary>
        Task FollowProspects(string scoutId, IReadOnlyList<string> playerIds);
        /// <summary>A scout's trips, one after another: a region, "auto" or "players" and whom. None clears them.</summary>
        Task PlanTrips(string scoutId, IReadOnlyList<(double Weeks, string Where, IReadOnlyList<string>? Players)> trips);

        /// <summary>The fantasy draft a new league can begin with. Null if this one didn't.</summary>
        Task<FantasyPage?> Fantasy();
        /// <summary>Start it, or let the others pick until it's the player's turn.</summary>
        Task RunFantasy();
        Task FantasyPick(string playerId);
        /// <summary>Let the computer pick for the player from here on, or stop it.</summary>
        Task FantasyAuto(bool on);
        Task FantasyList(IReadOnlyList<string> playerIds);

        /// <summary>The trade deadline, and which games played by hand count.</summary>
        Task<RulesPage> Rules();
        /// <summary>Move the trade deadline. Null puts it back.</summary>
        Task SetDeadline(double? day);
        /// <param name="hours">How long a friends' league waits for somebody who's playing his. Null leaves it.</param>
        /// <param name="versus">Whether a game against another manager's team can be played too. Null leaves it.</param>
        Task SetPlaying(bool on, string easiest, double shortest, double? hours = null, bool? versus = null);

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
        /// <summary>What has happened since in a game several people are watching. Does nothing to one's own.</summary>
        Task WatchOn(WatchedGame game);
        /// <summary>Run one of those: "pause", "resume", "skip-period", "skip-end", "end", or "speed" with 1, 2, 4, 10 or 30.</summary>
        Task RunWatch(string what, double speed = 0);
        /// <summary>
        /// One of today's games for the 3D match to play by itself while the player watches: a MatchSetup, as for <see cref="PlayOwnGame"/>.
        /// The league doesn't change until <see cref="BookWatched"/>.
        /// </summary>
        /// <param name="from">Seconds into its simcast to take it up from. Null for the opening faceoff of a game that hasn't been played yet.</param>
        Task<string> WatchOnIce(double gameId, double? from);
        /// <summary>How it ended. The day uses it, instead of the sim's result if there was one.</summary>
        Task BookWatched(string result);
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
        /// <summary>For the commissioner of a friends' league: let somebody else move it on too, or no longer.</summary>
        Task SetHelper(string member, bool on);
        /// <summary>His too: take a manager's team from him, which the AI then runs. He stays in the league, and can pick another.</summary>
        Task TakeTeam(string member);
        /// <summary>His too: a new code to join with. The old one stops working.</summary>
        Task NewInvite();
        /// <summary>His too: when the league moves on by itself. Null for by hand.</summary>
        Task SetClock(LeagueClock? clock);

        Task<List<SliderSetting>> SimSettings();
        Task UpdateSimSettings(IReadOnlyDictionary<string, double> values);

        /// <summary>
        /// The team's next game, to be played on the ice: a MatchSetup in the match's own JSON (match/contract). The league doesn't
        /// change until <see cref="BookOwnGame"/>, so a game that's left half way is simply still to be played.
        /// </summary>
        /// <param name="people">To play it online: everybody's place, the player's own first. In a league on this computer whoever opens the room puts them in.</param>
        Task<string> PlayOwnGame(string level, double minutes, IReadOnlyList<Chair>? people = null);
        /// <summary>What came of it, as a MatchResult. The day uses it instead of simming the game.</summary>
        Task BookOwnGame(string result);

        /// <summary>In a friends' league: tell the others the player is ready for the next day.</summary>
        Task SetReady(bool ready);
        /// <summary>There too: have the sim play a game somebody has started on the ice, which the league is waiting for. The player's own, or anybody's for whoever moves the league on.</summary>
        Task GiveToSim(double gameId);
        /// <summary>There too: call off an online game whose puck hasn't been dropped. It's there to be played as it was before.</summary>
        Task CallOff(double gameId);
        /// <summary>There too: the other manager has sent the result of a game you played against each other. It's right, or the sim plays the game.</summary>
        Task Answer(double gameId, bool agreed);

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
