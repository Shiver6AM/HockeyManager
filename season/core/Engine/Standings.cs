using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    public sealed class StandingsRow
    {
        public string TeamId = "";
        public double Gp, W, L, Otl, Pts;
        /// <summary>Wins in regulation, and in regulation or overtime.</summary>
        public double Rw, Row;
        public double Gf, Ga, PointsPct;
        public string Streak = "", Last10 = "";
    }

    /// <summary>The table. The twin of <c>standings</c> in sim-core's league.ts.</summary>
    public static class Standings
    {
        /// <summary>Best first: points, points percentage, regulation wins, regulation and overtime wins, wins, goal difference.</summary>
        public static List<StandingsRow> Of(League league)
        {
            var rows = new Dictionary<string, (StandingsRow Row, List<char> Results)>();
            var table = new List<StandingsRow>();
            foreach (var id in league.Teams.Keys())
            {
                var row = new StandingsRow { TeamId = id };
                table.Add(row);
                rows[id] = (row, new List<char>());
            }
            foreach (var g in Js.Sort(league.Schedule.Where(g => g.Result != null).ToList(), (a, b) => a.Day != b.Day ? a.Day - b.Day : a.Id - b.Id))
            {
                var r = g.Result!;
                var h = rows[g.Home];
                var a = rows[g.Away];
                var homeWon = r.HomeScore > r.AwayScore;
                h.Row.Gp++;
                a.Row.Gp++;
                h.Row.Gf += r.HomeScore;
                h.Row.Ga += r.AwayScore;
                a.Row.Gf += r.AwayScore;
                a.Row.Ga += r.HomeScore;
                var (win, lose) = homeWon ? (h, a) : (a, h);
                // The shootout winner's extra goal isn't counted.
                if (r.Shootout)
                {
                    win.Row.Gf--;
                    lose.Row.Ga--;
                }
                win.Row.W++;
                win.Row.Pts += 2;
                if (!r.Overtime) win.Row.Rw++;
                if (!r.Shootout) win.Row.Row++;
                win.Results.Add('W');
                if (r.Overtime)
                {
                    lose.Row.Otl++;
                    lose.Row.Pts++;
                    lose.Results.Add('O');
                }
                else
                {
                    lose.Row.L++;
                    lose.Results.Add('L');
                }
            }
            foreach (var (r, results) in rows.Values)
            {
                r.PointsPct = r.Gp > 0 ? r.Pts / (2 * r.Gp) : 0;
                if (results.Count == 0) continue;
                var last = results[results.Count - 1];
                var n = 0;
                for (var i = results.Count - 1; i >= 0 && results[i] == last; i--) n++;
                r.Streak = (last == 'O' ? "OT" : last.ToString()) + n;
                var ten = results.Skip(Math.Max(0, results.Count - 10)).ToList();
                r.Last10 = $"{ten.Count(x => x == 'W')}-{ten.Count(x => x == 'L')}-{ten.Count(x => x == 'O')}";
            }
            return Js.Sort(table, (a, b) =>
                b.Pts != a.Pts ? b.Pts - a.Pts
                : b.PointsPct != a.PointsPct ? b.PointsPct - a.PointsPct
                : b.Rw != a.Rw ? b.Rw - a.Rw
                : b.Row != a.Row ? b.Row - a.Row
                : b.W != a.W ? b.W - a.W
                : b.Gf - b.Ga - (a.Gf - a.Ga));
        }
    }
}
