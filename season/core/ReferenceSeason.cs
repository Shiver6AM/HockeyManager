using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// A season's games played out to compare with the TypeScript engine: the twin of tools/season-games.ts, which plays the
    /// same league the same way. Only what stage S2 covers happens in it (games, lineups, injuries, waivers, call-ups).
    /// </summary>
    public static class ReferenceSeason
    {
        /// <summary>Each step's name and what came of it, as a canonical document. The league is played to the end of its schedule.</summary>
        public static IEnumerable<(string Name, string Text)> Play(League L)
        {
            foreach (var step in Parts(L)) yield return step;
            for (var last = GameDay.LastDay(L); L.Day <= last;)
            {
                var name = $"day {Js.Text(L.Day)}";
                yield return (name, Json(w => w.List(Day(L), (x, g) => g.Write(x))));
            }
            yield return ("standings", Json(w => w.List(Standings.Of(L), (x, r) =>
            {
                x.BeginArray();
                foreach (var text in new[] { r.TeamId, r.Streak, r.Last10 })
                {
                    x.Item();
                    x.Value(text);
                }
                foreach (var n in new[] { r.Gp, r.W, r.L, r.Otl, r.Pts, r.Rw, r.Row, r.Gf, r.Ga, r.PointsPct })
                {
                    x.Item();
                    x.Value(n);
                }
                x.EndArray();
            })));
            foreach (var t in L.Teams.Values()) Rosters.PrepareForGame(L, t);
            yield return ("league", LeagueFile.ToJson(L));

            // Games that count for nothing, with a play-by-play: every other one by play-off rules.
            var teams = L.Teams.Values();
            for (var i = 0; i < 60; i++)
            {
                var events = new List<PlayEvent>();
                var res = GameSim.Play(L, teams[i % 32], teams[(i * 7 + 5) % 32], 1000 + i, i % 2 == 0, i % 3 == 0, i % 5 == 0, events);
                yield return ($"game {i}", Json(w =>
                {
                    w.BeginArray();
                    w.Item();
                    res.Write(w);
                    foreach (var e in events)
                    {
                        w.Item();
                        e.Write(w);
                    }
                    w.EndArray();
                }));
            }
        }

        private static string Json(System.Action<JsWriter> write)
        {
            var w = new JsWriter();
            write(w);
            return w.ToString();
        }

        /// <summary>One day of the calendar.</summary>
        private static List<GameSummary> Day(League L)
        {
            if (L.Day > 0)
            {
                var back = GameDay.HealInjuries(L);
                Waivers.Process(L);
                foreach (var t in L.Teams.Values())
                {
                    Farm.ReturnCallUps(L, t, back.Where(p => p.TeamId == t.Id && p.Farm != true).ToList());
                    Farm.Balance(L, t);
                }
            }
            var yesterday = GameDay.TeamsPlayingOn(L, L.Day - 1);
            var results = L.Schedule.Where(g => g.Day == L.Day && g.Result == null).ToList().Select(g => GameDay.Play(L, g, false, yesterday)).ToList();
            if (L.Day % 7 == 6)
                foreach (var t in L.Teams.Values()) Rosters.AiMoves(L, t);
            L.Day++;
            return results;
        }

        private static IEnumerable<(string, string)> Parts(League L)
        {
            yield return ("schedule", Json(w => w.List(ScheduleMaker.Build(L.Teams.Values(), new Rng(L.Seed + 5)), (x, g) => g.Write(x))));
            yield return ("players", Json(w => w.List(Enumerable.Range(0, 400).ToList(), (x, i) =>
            {
                var rng = new Rng(L.Seed + i);
                var p = Generator.Player(rng, new[] { "C", "LW", "RW", "D", "G" }[i % 5], 45 + i % 53, L.Season, i % 4 == 0 ? 18 + i % 21 : (double?)null, i % 40 == 1 ? "Generational" : null);
                p.Id = $"x{i}";
                p.AltPos = Positions.Alternatives(L, p);
                Traits.Refresh(p);
                p.Write(x);
            })));
            yield return ("skills", Json(w => w.List(L.Players.Values(), (x, p) =>
            {
                x.BeginArray();
                foreach (var n in Systems.RoleSkills(p).Concat(new[]
                {
                    Contracts.MarketValue(p, L.Season), Contracts.Asking(L, p).Salary, Contracts.Asking(L, p).Years, Contracts.SalaryPaid(p), Contracts.Buyout(L, p)?.PerSeason ?? 0, Contracts.Qualifying(p, L).Salary,
                }))
                {
                    x.Item();
                    x.Value(n);
                }
                x.EndArray();
            })));
        }
    }
}
