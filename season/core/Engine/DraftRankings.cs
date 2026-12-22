using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Central Scouting: the league's own ranking of the draft class, with an update every two weeks. Its opinions drift, and
    /// the guesswork shrinks as the season goes on. The twin of sim-core's css.ts.
    /// </summary>
    public static class DraftRankings
    {
        private const int Every = 14;

        public sealed class Rank
        {
            /// <summary>In the whole class, and in his own list.</summary>
            public double Overall, InList;
            /// <summary>"NA skaters", "Intl skaters", "NA goalies" or "Intl goalies".</summary>
            public string List = "";
            /// <summary>His overall rank in the update before (null for the first list).</summary>
            public double? Previous;
        }

        public readonly struct Update
        {
            /// <summary>0 is the preliminary list, then one more every two weeks.</summary>
            public readonly double Index;
            public readonly bool Final;
            public readonly string Label;
            /// <summary>The day it was published (null for the final list).</summary>
            public readonly double? Day;
            /// <summary>0 to 1: how far through the season.</summary>
            public readonly double Progress;

            internal Update(double index, bool final, string label, double? day, double progress) => (Index, Final, Label, Day, Progress) = (index, final, label, day, progress);
        }

        /// <summary>The list that's out now.</summary>
        public static Update Current(League league)
        {
            var last = GameDay.LastDay(league);
            if (last == 0) last = 180;
            if (league.Phase != "regular-season") return new Update(Math.Floor(last / Every) + 1, true, "Final", null, 1);
            var index = Math.Floor(league.Day / Every);
            return new Update(index, false, index == 0 ? "Preliminary" : $"Update {Js.Text(index)}", index * Every, Math.Min(1, index * Every / last));
        }

        private static bool Eligible(Player p, double season) => p.DraftClass == season && string.IsNullOrEmpty(p.TeamId) && string.IsNullOrEmpty(p.ProspectOf);

        /// <summary>The current rankings of a draft class, for players who can still be drafted.</summary>
        public static Dictionary<string, Rank> Of(League league, double season) => Memo.Get($"css:{Js.Text(season)}", () =>
        {
            var u = Current(league);
            var cls = league.Players.Values().Where(p => Eligible(p, season)).ToList();
            var published = league.Css != null && league.Css.Season == season && league.Css.Index == u.Index ? league.Css : null;
            var order = published != null
                ? Js.Sort(cls.Where(p => published.Ranks.Has(p.Id)).ToList(), (a, b) => published.Ranks[a.Id] - published.Ranks[b.Id])
                : Order(league, season, cls, u.Index, u.Progress);
            var ranks = new Dictionary<string, Rank>();
            var counts = new Dictionary<string, int>();
            for (var i = 0; i < order.Count; i++)
            {
                var p = order[i];
                var here = Scouting.RegionOf(league, p) is "west" or "ontario" or "quebec" or "usa";
                var list = $"{(here ? "NA" : "Intl")} {(p.Pos == "G" ? "goalies" : "skaters")}";
                counts.TryGetValue(list, out var n);
                counts[list] = n + 1;
                ranks[p.Id] = new Rank { Overall = published?.Ranks[p.Id] ?? i + 1, List = list, InList = n + 1, Previous = published?.Prev != null && published.Prev.TryGet(p.Id, out var prev) ? prev : (double?)null };
            }
            return ranks;
        });

        /// <summary>Publish a new list if one is due (every simulated day asks). The one before is kept to show who moved.</summary>
        public static void Publish(League league)
        {
            var cls = league.DraftClass;
            if (cls == null) return;
            var u = Current(league);
            var now = league.Css != null && league.Css.Season == cls.Season ? league.Css : null;
            if (now != null && now.Index == u.Index) return;
            var players = new List<Player>();
            foreach (var id in cls.Ids)
                if (league.Players.TryGet(id, out var p) && Eligible(p, cls.Season)) players.Add(p);
            var next = new CentralScouting { Season = cls.Season, Index = u.Index, Prev = now?.Ranks };
            var order = Order(league, cls.Season, players, u.Index, u.Progress);
            for (var i = 0; i < order.Count; i++) next.Ranks[order[i].Id] = i + 1;
            league.Css = next;
        }

        private static List<Player> Order(League league, double season, List<Player> cls, double index, double progress)
        {
            var spread = 6.5 - 3.5 * progress;
            var form = Form(league, cls);
            double Score(Player p)
            {
                // An opinion that drifts from update to update rather than jumping.
                var rng = new Rng(Rng.DeriveSeed(league.Seed, $"css:{Js.Text(season)}:{p.Id}"));
                var z = rng.Normal(0, 1);
                for (var k = 1; k <= index; k++) z = 0.9 * z + 0.436 * rng.Normal(0, 1);
                form.TryGetValue(p.Id, out var f);
                return 0.72 * Drafts.ApparentPotential(league, p) + 0.28 * Ratings.Overall(p) + 1.5 * progress * f + spread * z - (p.Pos == "G" ? 2.5 : 0);
            }
            return Js.Sort(cls.Select(p => (Player: p, Score: Score(p))).ToList(), (a, b) => b.Score - a.Score).Select(x => x.Player).ToList();
        }

        /// <summary>How each prospect is doing in his league this season, in standard deviations: points a game, or save percentage.</summary>
        private static Dictionary<string, double> Form(League league, List<Player> cls)
        {
            var form = new Dictionary<string, double>();
            var groups = new Dictionary<string, List<(string Id, double V)>>();
            foreach (var p in cls)
            {
                if (league.ProspectStats == null || !league.ProspectStats.TryGet(p.Id, out var s) || s.Gp < 5) continue;
                var v = p.Pos == "G" ? (s.Sa is double sa && sa != 0 ? 1 - (s.Ga ?? 0) / sa : 0) * 100 : (s.G + s.A) / s.Gp;
                var key = $"{s.League}:{Ratings.Group(p)}";
                if (!groups.TryGetValue(key, out var group)) groups[key] = group = new List<(string, double)>();
                group.Add((p.Id, v));
            }
            foreach (var xs in groups.Values)
            {
                if (xs.Count < 3) continue;
                double sum = 0, squares = 0;
                foreach (var x in xs) sum += x.V;
                var mean = sum / xs.Count;
                foreach (var x in xs) squares += (x.V - mean) * (x.V - mean);
                var sd = Math.Sqrt(squares / xs.Count);
                if (sd == 0 || double.IsNaN(sd)) sd = 1;
                foreach (var x in xs) form[x.Id] = Math.Max(-2, Math.Min(2, (x.V - mean) / sd));
            }
            return form;
        }
    }
}
