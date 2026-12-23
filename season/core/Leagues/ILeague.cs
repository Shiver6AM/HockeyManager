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
