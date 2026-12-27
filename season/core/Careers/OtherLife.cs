using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// The other life. When he signs, and somebody else wanted him too, the league is kept as it was that day. On his last night it's played out with
    /// the other signature on it, as a league the computer runs. It isn't written, and it isn't always worse: it's one way it could have gone.
    /// </summary>
    public static class OtherLife
    {
        /// <summary>The one he's about to turn down, if it's worth wondering about: which offer, and how much.</summary>
        internal static (int Offer, double Worth)? Fork(League league, int chosen)
        {
            var offers = league.Career?.Offers;
            if (offers == null || chosen < 0 || chosen >= offers.Count) return null;
            var other = offers.Select((o, i) => (O: o, I: i)).Where(x => x.I != chosen && x.O.Kind is "deal" or "sheet" && x.O.TeamId != offers[chosen].TeamId).OrderByDescending(x => x.O.Salary * x.O.Years).FirstOrDefault();
            return other.O == null ? null : (other.I, other.O.Salary * other.O.Years);
        }

        /// <summary>Play it out from that day to the summer it is now.</summary>
        /// <param name="then">The league as it was.</param>
        /// <param name="on">Told how far it has got, 0 to 1. False stops it.</param>
        public static CareerOther? Play(League then, int offer, League now, double clock, Func<double, bool>? on = null)
        {
            var o = then.Career!.Offers![offer];
            var (id, team, from) = (then.Career.PlayerId, o.TeamId, then.Season);
            var life = then.Career.Life;
            var stayed = then.Career.TeamId == team;
            // What he made of himself on the web afterwards, he'd have made there too, a year at a time.
            var years = Math.Max(1, now.Season - from);
            var grown = new List<(SkaterRating Of, double By)>();
            foreach (var r in now.Career!.Taken.Except(then.Career.Taken).Select(n => SkillWeb.Find(n)?.Rating).Where(r => r != null).GroupBy(r => r!.Value)) grown.Add((r.Key, r.Count() * SkillWeb.RatingEach / years));
            Careers.Accept(then, offer);
            then.Career = null; // (from here he's one of eight hundred, and looks after himself)
            var until = now.Season;
            while (then.Season < until || then.Phase != "offseason" || then.Offseason == null)
            {
                if (on?.Invoke(Math.Min(1, (then.Season - from + (then.Phase == "offseason" ? 0 : 0.5)) / Math.Max(1, until - from))) == false) return null;
                if (then.Phase != "offseason")
                {
                    LeagueYear.ToEndOfSeason(then);
                    continue;
                }
                var season = then.Season;
                Offseason.Step(then, true, clock);
                if (then.Season != season && then.Players.TryGet(id, out var him) && him.Skater != null)
                    foreach (var (of, by) in grown) him.Skater[of] = Math.Min(99, Math.Round((him.Skater[of] + by) * 10) / 10);
            }
            return new CareerOther { Season = from, TeamId = team, Lines = Told(then, now, id, team, from, life, stayed) };
        }

        private static List<string> Told(League then, League now, string id, string team, double from, CareerLife? life, bool stayed)
        {
            var said = new List<string>();
            var city = then.Teams[team].City;
            var gone = then.Retired != null && then.Retired.TryGet(id, out var r) ? r : null;
            var all = gone?.Career ?? (then.CareerStats != null && then.CareerStats.TryGet(id, out var x) ? x : new List<CareerLine>());
            var lines = all.Where(l => l.Season > from && l.Skater is { Gp: > 0 }).ToList();
            string Year(double s) => Js.Text(s + 1);
            double Points(IEnumerable<CareerLine> of) => of.Sum(l => (l.Skater?.G ?? 0) + (l.Skater?.A ?? 0));

            // How long he was there, and where he went.
            var stops = new List<(string Team, double Season)>();
            foreach (var l in lines) if (l.TeamId is { Length: > 0 } t && then.Teams.Has(t) && (stops.Count == 0 || stops[^1].Team != t)) stops.Add((t, l.Season));
            var signed = stayed ? $"You stayed in {city}" : $"You signed in {city}";
            if (lines.Count == 0) said.Add($"{signed}, and never played another game in this league. It happens. Nobody can tell you why.");
            else if (stops.Count == 1) said.Add($"{signed}, and you never left.");
            else said.Add($"{signed}. {string.Join(" ", stops.Skip(1).Take(3).Select(s => $"By {Year(s.Season)} you were in {then.Teams[s.Team].City}."))}{(stops.Count > 4 ? " And so on." : "")}");

            // What was won, with him and without.
            var with = then.History.Where(h => h.Season > from && h.Champion is { Length: > 0 } && lines.Any(l => l.Season == h.Season && l.TeamId == h.Champion)).ToList();
            var mine = now.History.Count(h => h.Season > from && h.Champion is { Length: > 0 } && now.CareerStats != null && now.CareerStats.TryGet(id, out var real) && real.Any(l => l.Season == h.Season && l.TeamId == h.Champion));
            said.Add(with.Count > 0 ? $"You won it in {Words(with.Select(h => Year(h.Season)))}{(with.Count > mine ? ". That's more than you did." : with.Count == mine ? ". It comes to the same." : ". Here you did better.")}"
                : mine > 0 ? "You never won it. Not once. You'd be asked about it for the rest of your life." : "You never won it there either.");
            var theirs = then.History.Where(h => h.Season > from && h.Champion == team).Select(h => Year(h.Season)).ToList();
            var here = now.History.Where(h => h.Season > from && h.Champion == team).Select(h => Year(h.Season)).ToList();
            if (theirs.Count > 0 && with.All(h => h.Champion != team)) said.Add($"{city} won it in {Words(theirs)}, after you'd gone.");
            else if (here.Count > 0) said.Add($"(In the real one, {city} won it in {Words(here)} without you.)");

            var (his, my) = (Points(all), now.CareerStats != null && now.CareerStats.TryGet(id, out var m) ? Points(m) : 0);
            if (lines.Count > 0) said.Add($"{Js.Text(his)} points in all{(his > my ? $", {Js.Text(his - my)} more than you have" : his < my ? $". You have {Js.Text(my - his)} more" : ", exactly as many as you have")}. {(gone != null ? $"You stopped in {Js.Text(gone.RetiredAfter + 1)}." : "You're still playing. You can't think why.")}");

            // Whom he'd have missed, or kept.
            foreach (var k in now.Career?.Life?.Known ?? new List<CareerKnown>())
            {
                if (said.Count >= 7) break;
                if (k.Season <= from || k.As is not ("friend" or "kid")) continue;
                var met = then.CareerStats != null && then.CareerStats.TryGet(k.Id, out var they) && they.Any(l => lines.Any(y => y.Season == l.Season && y.TeamId == l.TeamId));
                if (!met) said.Add($"You never met {k.Name}.");
            }
            foreach (var f in life?.Friends ?? new List<CareerFriend>())
            {
                if (said.Count >= 8) break;
                if (now.Career?.Life?.Known?.Find(k => k.Id == f.Id) is not { } friend || then.Retired == null || !then.Retired.TryGet(f.Id, out var old)) continue;
                said.Add($"{friend.Name} stopped in {Js.Text(old.RetiredAfter + 1)}{(old.LastTeamId != null && then.Teams.TryGet(old.LastTeamId, out var lt) ? $", in {lt.City}" : "")}.");
            }
            return said;
        }

        private static string Words(IEnumerable<string> of)
        {
            var all = of.ToList();
            return all.Count <= 1 ? string.Concat(all) : $"{string.Join(", ", all.Take(all.Count - 1))} and {all[^1]}";
        }
    }
}
