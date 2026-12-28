using System;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// His fights, and what's left of them the next day and the next time those two teams meet. What's kept is in his life's facts:
    /// "scrap" is the day of the last one, "scrap-how" how it went (1, 0 or -1), "scrap-on" whether there's more to come (1 he has said so,
    /// -1 it's done with), "scraps" how many there have been, and the name "scrap" is who it was.
    /// </summary>
    internal static class Scraps
    {
        /// <summary>How likely the other man is to want another, if nothing has been said.</summary>
        private const double WantsMore = 0.35;

        /// <summary>Who somebody fought in this game, or null. (Two majors for fighting at the same moment, one a side.)</summary>
        internal static string? Against(BoxScore box, string who)
        {
            var mine = box.Penalties.Find(p => p.PlayerId == who && p.Infraction == "Fighting");
            return mine == null ? null : box.Penalties.Find(p => p.Infraction == "Fighting" && p.TeamId != mine.TeamId && p.Period == mine.Period && p.Time == mine.Time)?.PlayerId;
        }

        internal static void AfterGame(League league, CareerGame game, BoxScore box, string? watched)
        {
            if (game.How is not ("played" or "simmed")) return;
            var (life, me) = (Life.Of(league), Careers.Me(league));
            if (game.How == "played" && CoachBook.Counted(watched, "turned-down") > 0) life.Facts["scrap-no"] = life.Day + 1;
            var foe = Against(box, me.Id);
            if (foe == null || !league.Players.TryGet(foe, out var him))
            {
                // They've met again, and it came to nothing: that's the end of it.
                if (life.Names.TryGet("scrap", out var old) && box.Rosters.Home.Concat(box.Rosters.Away).Contains(old)) life.Facts["scrap-on"] = -1;
                return;
            }
            double how;
            if (game.How == "played") how = CoachBook.Counted(watched, "fights-won") > 0 ? 1 : CoachBook.Counted(watched, "fights-lost") > 0 ? -1 : 0;
            else
            {
                var luck = new Rng(Rng.DeriveSeed(league.Seed, $"career-scrap:{Js.Text(league.Season)}:{Js.Text(game.Day)}")).Next();
                var even = 0.5 + ((me.Skater?.Checking ?? 60) - (him.Skater?.Checking ?? 60)) * 0.006;
                how = luck < even - 0.1 ? 1 : luck > even + 0.1 ? -1 : 0;
            }
            life.Names["scrap"] = foe;
            life.Facts["scrap"] = life.Day + 1; // (the morning after)
            life.Facts["scrap-season"] = league.Season;
            life.Facts["scrap-how"] = how;
            life.Facts["scrap-on"] = 0;
            life.Facts["scraps"] = life.Facts.Or("scraps", 0) + 1;
            Body.Wear(league, "hands", 0.5);
            if (how < 0) Body.Wear(league, "head", 0.5);
            Careers.Tell(league, $"You fought {him.FirstName} {him.LastName}{(how > 0 ? ", and won" : how < 0 ? ", and lost" : "")}.");
        }

        /// <summary>The man he fought, if there could be more of it when they play this game.</summary>
        internal static Player? Again(League league, ScheduledGame g)
        {
            if (league.Career?.Life is not { } life || life.Facts.Or("scrap-season", 0) != league.Season || life.Facts.Or("scrap-on", 0) < 0) return null;
            if (!life.Names.TryGet("scrap", out var id) || !league.Players.TryGet(id, out var him) || him.Injury != null) return null;
            var other = g.Home == league.Career.TeamId ? g.Away : g.Home;
            return him.TeamId == other && PlayedGames.Dressed(league.Teams[other]).Contains(id) ? him : null;
        }

        /// <summary>Who will come over to him tonight about the last time, or null.</summary>
        internal static string? Tonight(League league, ScheduledGame g)
        {
            if (Again(league, g) is not { } him) return null;
            var said = league.Career!.Life!.Facts.Or("scrap-on", 0) > 0;
            return said || new Rng(Rng.DeriveSeed(league.Seed, $"career-scrap-again:{Js.Text(g.Id)}")).Chance(WantsMore) ? him.Id : null;
        }
    }
}
