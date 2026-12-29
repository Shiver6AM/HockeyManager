#nullable enable
using System.Collections.Generic;
using HockeyGM.Season;

namespace HockeyGM.Game.Gm
{
    /// <summary>How the cap is said, the same on every page: always with the season it's for, and with what is and isn't counted in it.</summary>
    internal static class CapWords
    {
        /// <summary>"cap room 2027-28"</summary>
        public static string Label(double season) => $"cap room {Words.Season(season)}";

        /// <summary>The heading's: the room now, and next season's while this one is on.</summary>
        public static IEnumerable<(string Strong, string Soft, bool Warn)> Facts(CapYear now, CapYear? next)
        {
            yield return (Words.Money(now.Room), Label(now.Season), now.Room < 0);
            if (next != null) yield return (Words.Money(next.Room), $"in {Words.Season(next.Season)}", next.Room < 0);
        }

        /// <summary>The sum: the cap, what comes off it, and what's left.</summary>
        public static (string Strong, string Soft, bool Warn)[] Sum(CapYear y)
        {
            var all = new List<(string, string, bool)> { (Words.Money(y.Cap), $"cap for {Words.Season(y.Season)}", false), (Words.Money(-y.Salaries), $"{Words.N(y.Signed)} signed", false) };
            if (y.Qualifying > 0) all.Add((Words.Money(-y.Qualifying), Words.Some(y.Qualified, "qualifying offer"), false));
            if (y.Dead > 0) all.Add((Words.Money(-y.Dead), "to men who've left", false));
            all.Add((Words.Money(y.Room), "cap room", y.Room < 0));
            if (y.Offers > 0) all.Add((Words.Money(y.RoomIfTaken), $"if your {(y.Offers == 1 ? "offer is" : $"{y.Offers} offers are")} taken", y.RoomIfTaken < 0));
            return all.ToArray();
        }

        /// <summary>What isn't in it, which is why it's more than this season's. Empty when there's nothing to say.</summary>
        public static string Without(CapYear y, bool summer) => y.Ending == 0 ? ""
            : $"{Words.Some(y.Ending, "deal")} worth {Words.Money(y.EndingPay)} {(summer ? "ended with the season and" : "will have ended by then and")} {(y.Ending == 1 ? "isn't" : "aren't")} counted. Keeping {(y.Ending == 1 ? "him" : "any of them")} uses up some of this room.";
    }
}
