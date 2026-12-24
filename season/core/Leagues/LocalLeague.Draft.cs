using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    // The draft, the scouts, the fantasy draft and the league's own rules: the twins of routers/offseason.ts's, life.ts's and leagues.ts's.
    public sealed partial class LocalLeague
    {
        public Task<DraftPage> Draft() => Read(league => DraftPage.Of(league, Mine(league), MostWatched));

        private static OffseasonState AtTheDraft(League league) =>
            league.Phase == "offseason" && league.Offseason is { Stage: "draft" } os ? os : throw No("The draft isn't on now");

        /// <summary>When the last pick is in, the summer goes on.</summary>
        private void AfterPicks(League league)
        {
            if (Drafts.OnTheClock(league) != null) return;
            if (league.Offseason?.Stage == "draft") Offseason.Step(league, false, _clock());
            Deliver("offseason", "The draft is complete. The re-signing window is open.", "/offseason");
        }

        public Task RunDraft(DraftMove move) => Change(league =>
        {
            var d = AtTheDraft(league).Draft;
            var now = _clock();
            if (move == DraftMove.Lottery)
            {
                Drafts.HoldLottery(league);
                return;
            }
            if (move is DraftMove.Pause or DraftMove.Resume)
            {
                Drafts.PauseClock(league, now, move == DraftMove.Pause);
                return;
            }
            if (d.LotteryHeld == false) Drafts.HoldLottery(league);
            if (move != DraftMove.Finish) Drafts.StartClock(league, now);
            if (move == DraftMove.Start) return;
            var made = Drafts.Run(league, move == DraftMove.Finish);
            // (A stopped clock that hasn't moved stays stopped.)
            if (made > 0) Drafts.ResetClock(league, now);
            AfterPicks(league);
        });

        public Task MakePick(string playerId) => Change(league =>
        {
            var d = AtTheDraft(league).Draft;
            Drafts.MakePick(league, Ours(league).Id, playerId);
            // The next pick's clock starts now (from here the draft is timed, if it wasn't already).
            Drafts.ResetClock(league, _clock());
            AfterPicks(league);
        });

        public Task SetDraftList(IReadOnlyList<string> playerIds) => Change(league =>
        {
            var os = AtTheDraft(league);
            var open = new HashSet<string>(Drafts.Available(league).Select(p => p.Id));
            (os.DraftLists ??= new JsMap<List<string>>())[Ours(league).Id] = playerIds.Distinct().Where(open.Contains).Take(MostWatched).ToList();
        });

        // ---- Scouts ----

        public Task<ScoutsPage> Scouts() => Read(league => ScoutsPage.Of(league, Ours(league)));

        public Task AssignScout(string scoutId, string region) => Change(league =>
        {
            if (region != "auto" && MinorLeague.Regions.All(r => r.Id != region)) throw No("Unknown region");
            Scouting.Assign(Ours(league), scoutId, region);
        });

        public Task FollowProspects(string scoutId, IReadOnlyList<string> playerIds) => Change(league =>
        {
            if (league.Phase == "offseason") throw No("Scouts follow prospects while they're playing: from opening night to the draft");
            if (playerIds.Count == 0) throw No("Pick at least one prospect");
            Scouting.AssignTargets(league, Ours(league), scoutId, MinorLeague.Of(league, Man(league, playerIds[0])).League, playerIds.ToList());
        });

        public Task PlanTrips(string scoutId, IReadOnlyList<(double Weeks, string Where, IReadOnlyList<string>? Players)> trips) => Change(league =>
        {
            var team = Ours(league);
            if (trips.Count == 0)
            {
                Scouting.ClearPlan(team, scoutId);
                return;
            }
            Scouting.SetPlan(league, team, scoutId, trips.Select(t => new ScoutLeg
            {
                Weeks = t.Weeks, Assignment = t.Where,
                Targets = t.Where == "players" && t.Players is { Count: > 0 } ids ? new ScoutTargets { League = MinorLeague.Of(league, Man(league, ids[0])).League, Ids = ids.ToList() } : null,
            }).ToList());
        });

        // ---- The fantasy draft ----

        public Task<FantasyPage?> Fantasy() => Read(league => FantasyPage.Of(league, Mine(league)));

        private static FantasyDraft AtTheFantasyDraft(League league) =>
            league.Phase == "offseason" && league.Offseason?.Stage == "fantasy-draft" && league.Fantasy != null ? league.Fantasy : throw No("There's no fantasy draft on");

        public Task RunFantasy() => Change(league =>
        {
            AtTheFantasyDraft(league);
            Offseason.Step(league, false, _clock());
        });

        public Task FantasyPick(string playerId) => Change(league =>
        {
            AtTheFantasyDraft(league);
            FantasyDrafts.Pick(league, Ours(league).Id, playerId);
            Offseason.Step(league, false, _clock());
        });

        public Task FantasyAuto(bool on) => Change(league =>
        {
            var f = AtTheFantasyDraft(league);
            var id = Ours(league).Id;
            f.Auto[id] = on;
            if (on && f.Started && FantasyDrafts.OnTheClock(league)?.TeamId == id) Offseason.Step(league, false, _clock());
        });

        public Task FantasyList(IReadOnlyList<string> playerIds) => Change(league =>
        {
            var f = AtTheFantasyDraft(league);
            (f.Lists ??= new JsMap<List<string>>())[Ours(league).Id] = playerIds.Distinct().Where(id => league.Players.TryGet(id, out var p) && p.InFantasyPool == true).Take(200).ToList();
        });

        // ---- The league's rules ----

        public Task<RulesPage> Rules() => Read(RulesPage.Of);

        public Task SetDeadline(double? day) => Change(league =>
        {
            if (league.Phase != "regular-season" || Trades.DaysToDeadline(league) < 0) throw No("The deadline has passed. It can be moved again next season");
            if (day is double d && (d <= league.Day || d > GameDay.LastDay(league) || Math.Floor(d) != d)) throw No("Pick a day between tomorrow and the end of the season");
            league.Settings.TradeDeadlineDay = day;
        });

        public Task SetPlaying(bool on, string easiest, double shortest) => Change(league =>
        {
            if (!RulesPage.Levels.Contains(easiest) || !RulesPage.Minutes.Contains(shortest)) throw No("No such level or length");
            var was = league.Settings.Playable;
            league.Settings.Playable = new PartialPlayableRules { On = on, MinDifficulty = easiest, MinMinutes = shortest, Hours = was?.Hours, VersusManagers = was?.VersusManagers };
        });
    }
}
