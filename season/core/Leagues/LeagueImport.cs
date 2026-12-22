using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>A league from the website ("Download league data"), before it becomes a solo one. The twin of the site's leagueimport.ts.</summary>
    public sealed class LeagueImport
    {
        public readonly League League;
        /// <summary>Teams that had managers. The player takes over one of them, or any other, and the AI runs the rest.</summary>
        public readonly List<Team> Managed;

        private LeagueImport(League league)
        {
            League = league;
            Managed = league.Teams.Values().Where(t => t.Controller.Kind == "human").ToList();
        }

        /// <summary>The file as it was saved, gzipped or not. Refuses anything that isn't a league.</summary>
        public static LeagueImport Read(byte[] file)
        {
            string text;
            try
            {
                text = LeagueFile.Unpack(file);
            }
            catch (Exception)
            {
                throw new SaveException("That file couldn't be unpacked. Use the file from Download league data, as it was saved.");
            }
            try
            {
                var league = LeagueFile.Parse(text);
                if (league.Teams.Count < 2 || league.Players.Count == 0 || league.Schedule.Count == 0 && league.Phase != "offseason") throw new JsFormatException("It has no teams, players or schedule");
                return new LeagueImport(league);
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                throw new SaveException("That file isn't a league from the website.", e);
            }
        }
    }
}
