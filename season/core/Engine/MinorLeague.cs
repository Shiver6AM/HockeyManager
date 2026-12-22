using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Where players outside the NHL play: junior, college, European and minor leagues, each in a scouting region. The twin of
    /// sim-core's leagues.ts.
    /// </summary>
    public sealed class MinorLeague
    {
        public readonly string Id, Name;
        /// <summary>A scouting region, or "pro".</summary>
        public readonly string Region;
        /// <summary>The usual overall of a player there, and how many games they play.</summary>
        public readonly double Level, Games;
        public readonly IReadOnlyList<string> Teams;

        private MinorLeague(string id, string name, string region, double level, double games, params string[] teams)
        {
            (Id, Name, Region) = (id, name, region);
            (Level, Games, Teams) = (level, games, teams);
        }

        public static readonly IReadOnlyList<(string Id, string Label, string Leagues)> Regions = new[]
        {
            ("west", "Western Canada", "WHL"),
            ("ontario", "Ontario", "OHL"),
            ("quebec", "Quebec & Maritimes", "QMJHL"),
            ("usa", "United States", "USHL, NCAA"),
            ("sweden", "Sweden", "SHL, J20"),
            ("finland", "Finland", "Liiga, U20"),
            ("russia", "Russia", "KHL, MHL"),
            ("central", "Central Europe", "Czech Extraliga, Swiss NL, DEL"),
        };

        public static readonly IReadOnlyList<MinorLeague> All = new[]
        {
            new MinorLeague("WHL", "WHL", "west", 49, 68, "Kamloops", "Kelowna", "Portland", "Seattle", "Spokane", "Everett", "Regina", "Saskatoon", "Brandon", "Lethbridge", "Medicine Hat", "Red Deer", "Prince George", "Victoria", "Calgary", "Edmonton", "Moose Jaw", "Swift Current", "Vancouver", "Wenatchee"),
            new MinorLeague("OHL", "OHL", "ontario", 50, 68, "London", "Kitchener", "Oshawa", "Peterborough", "Ottawa", "Sudbury", "Kingston", "Barrie", "Windsor", "Sarnia", "Guelph", "Erie", "Flint", "Saginaw", "Niagara", "North Bay", "Owen Sound", "Sault Ste. Marie", "Brampton", "Brantford"),
            new MinorLeague("QMJHL", "QMJHL", "quebec", 48, 68, "Rimouski", "Halifax", "Moncton", "Saint John", "Quebec", "Shawinigan", "Drummondville", "Gatineau", "Sherbrooke", "Chicoutimi", "Charlottetown", "Cape Breton", "Val-d’Or", "Rouyn-Noranda", "Baie-Comeau", "Victoriaville", "Blainville", "Bathurst"),
            new MinorLeague("USHL", "USHL", "usa", 46, 62, "Sioux City", "Dubuque", "Green Bay", "Madison", "Chicago", "Omaha", "Fargo", "Lincoln", "Des Moines", "Youngstown", "Muskegon", "Tri-City", "Cedar Rapids", "Waterloo", "Sioux Falls", "Youngstown"),
            new MinorLeague("NCAA", "NCAA", "usa", 54, 36, "Boston University", "Boston College", "Minnesota", "Michigan", "North Dakota", "Denver", "Wisconsin", "Harvard", "Cornell", "Notre Dame", "Maine", "Providence", "Michigan State", "Minnesota Duluth", "Quinnipiac", "Penn State", "Ohio State", "Colorado College"),
            new MinorLeague("J20", "J20 Nationell", "sweden", 46, 44, "Stockholm", "Gothenburg", "Luleå", "Skellefteå", "Växjö", "Örebro", "Linköping", "Malmö", "Jönköping", "Karlstad", "Leksand", "Brynäs"),
            new MinorLeague("SHL", "SHL", "sweden", 61, 52, "Stockholm", "Gothenburg", "Luleå", "Skellefteå", "Växjö", "Örebro", "Linköping", "Malmö", "Jönköping", "Karlstad", "Leksand", "Gävle"),
            new MinorLeague("U20", "U20 SM-sarja", "finland", 46, 46, "Helsinki", "Tampere", "Turku", "Oulu", "Kuopio", "Jyväskylä", "Rauma", "Lahti", "Pori", "Hämeenlinna"),
            new MinorLeague("Liiga", "Liiga", "finland", 59, 60, "Helsinki", "Tampere", "Turku", "Oulu", "Kuopio", "Jyväskylä", "Rauma", "Lahti", "Pori", "Hämeenlinna", "Lappeenranta", "Vaasa"),
            new MinorLeague("MHL", "MHL", "russia", 47, 60, "Moscow", "St. Petersburg", "Kazan", "Yaroslavl", "Omsk", "Ufa", "Magnitogorsk", "Chelyabinsk", "Novosibirsk", "Nizhny Novgorod"),
            new MinorLeague("KHL", "KHL", "russia", 63, 68, "Moscow", "St. Petersburg", "Kazan", "Yaroslavl", "Omsk", "Ufa", "Magnitogorsk", "Chelyabinsk", "Novosibirsk", "Nizhny Novgorod", "Minsk", "Sochi"),
            new MinorLeague("Extraliga", "Czech Extraliga", "central", 58, 52, "Prague", "Brno", "Pilsen", "Třinec", "Liberec", "Pardubice", "Vítkovice", "Kladno", "Litvínov", "Olomouc"),
            new MinorLeague("NL", "Swiss NL", "central", 60, 52, "Zurich", "Bern", "Lugano", "Geneva", "Davos", "Zug", "Lausanne", "Fribourg", "Biel"),
            new MinorLeague("DEL", "DEL", "central", 58, 52, "Munich", "Berlin", "Mannheim", "Cologne", "Düsseldorf", "Ingolstadt", "Wolfsburg", "Nuremberg", "Straubing"),
            new MinorLeague("ECHL", "ECHL", "pro", 52, 72, "Florida", "Toledo", "Idaho", "Allen", "Cincinnati", "Reading", "South Carolina", "Wheeling", "Kalamazoo", "Norfolk"),
            new MinorLeague("AHL", "AHL", "pro", 58, 72),
        };

        private static readonly Dictionary<string, MinorLeague> ById = All.ToDictionary(x => x.Id);

        public static MinorLeague? Find(string id) => ById.TryGetValue(id, out var x) ? x : null;

        public static string RegionOf(string id) => Find(id)?.Region ?? "pro";

        /// <summary>Junior and professional leagues for European players.</summary>
        private static (string Junior, string Pro)? Europe(string nationality) => nationality switch
        {
            "SWE" => ("J20", "SHL"),
            "FIN" => ("U20", "Liiga"),
            "RUS" => ("MHL", "KHL"),
            "CZE" => ("Extraliga", "Extraliga"),
            "SVK" => ("Extraliga", "Extraliga"),
            "GER" => ("DEL", "DEL"),
            _ => null,
        };

        /// <summary>Where a player outside the NHL plays this season (kept on him, so it's the same all season).</summary>
        public static PlayerMinorTeam Of(League league, Player p, string? farmTeam = null)
        {
            var season = league.Season;
            var prev = p.MinorTeam;
            if (prev != null && prev.Season == season && (farmTeam == null || prev.League == "AHL")) return prev;
            if (farmTeam != null) return p.MinorTeam = new PlayerMinorTeam { Season = season, League = "AHL", Team = farmTeam };
            var a = Ratings.Age(p, season);
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"minor-league:{p.Id}"));
            var roll = rng.Next();
            string id;
            if (p.Nationality == "CAN") id = a <= 20 ? roll < 0.36 ? "OHL" : roll < 0.7 ? "WHL" : roll < 0.9 ? "QMJHL" : "NCAA" : roll < 0.25 ? "NCAA" : "ECHL";
            else if (p.Nationality == "USA") id = a <= 18 ? roll < 0.25 ? "OHL" : "USHL" : a <= 22 ? roll < 0.2 ? "OHL" : "NCAA" : "ECHL";
            // Some Europeans come over to Canada as teenagers.
            else if (Europe(p.Nationality) is { } home) id = a <= 19 && roll < 0.2 ? roll < 0.1 ? "OHL" : "WHL" : a <= 18 ? home.Junior : home.Pro;
            else id = a <= 19 ? "OHL" : "ECHL";
            // He stays with his club when he moves up in the same country.
            var teams = Find(id)!.Teams;
            var team = prev != null && teams.Contains(prev.Team) ? prev.Team : teams[(int)Math.Floor(rng.Next() * teams.Count)];
            return p.MinorTeam = new PlayerMinorTeam { Season = season, League = id, Team = team };
        }
    }
}
