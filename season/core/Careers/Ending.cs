using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// How a career ends: when he says so, when the doctor won't sign, or when there's no room for him. And what's left of it: the count, his
    /// number in the rafters if he's earned it, and what the league really did with everybody he knew.
    /// </summary>
    public static class Ending
    {
        /// <summary>From this age he can tell everybody that it's his last season.</summary>
        public const int Tells = 30;
        private const int MostKnown = 14, MostFates = 8;

        // ---- Whom he knew ----

        internal static void Know(League league, string id, string how)
        {
            var life = Life.Of(league);
            if (id == league.Career!.PlayerId || Elsewhere.Extra(id) || !league.Players.TryGet(id, out var p)) return;
            life.Known ??= new List<CareerKnown>();
            if (life.Known.Find(k => k.Id == id) is { } known)
            {
                // (A friend is a friend, whatever he was first. What he did to somebody stays.)
                if (how == "friend" && known.As is "beside" or "vet" || how == "hurt") known.As = how;
                return;
            }
            life.Known.Add(new CareerKnown { Id = id, Name = Signings.Name(p), As = how, Season = league.Season });
            if (life.Known.Count > MostKnown) life.Known.RemoveAt(Math.Max(0, life.Known.FindIndex(k => k.As is "friend" or "vet")));
        }

        // ---- When ----

        /// <summary>He could tell everybody now that this is the last one.</summary>
        public static bool CanTell(League league) =>
            league.Career is { Ended: null, Stage: "season", Away: null } c && c.Last != league.Season && league.Phase == "regular-season" && Ratings.Age(Careers.Me(league), league.Season) >= Tells;

        /// <summary>Everybody knows now. There's no taking it back.</summary>
        public static void Tell(League league)
        {
            if (!CanTell(league)) throw new InvalidOperationException("There's nothing to say yet");
            var (c, life) = (league.Career!, Life.Of(league));
            c.Last = league.Season;
            foreach (var p in Farm.NhlRoster(league, league.Teams[c.TeamId])) if (p.Id != c.PlayerId) Life.Regard(life, p.Id, 8);
            Life.Nerve(league, 25);
            life.Clocks.RemoveAll(x => x.Id == "trade"); // (nobody trades a man for four months of him)
            Careers.Tell(league, "You told them this is the last one. It took a minute. You'd thought it would take longer.");
        }

        /// <summary>He could stop today: the season is over, and nothing keeps him.</summary>
        public static bool CanStop(League league) => league.Career is { Ended: null } && league.Phase == "offseason";

        public static void Stop(League league)
        {
            if (!CanStop(league)) throw new InvalidOperationException("Not in the middle of a season");
            league.Career!.Last = league.Season;
            // (On the day the season ends it isn't in the books yet. It is after the next step, and then he stops.)
            if (league.Offseason != null) End(league, "chosen");
        }

        /// <summary>The first day of the summer: was that the last one?</summary>
        internal static bool Summer(League league)
        {
            var c = league.Career!;
            var head = c.Life?.Facts.Or("no-more", 0) == 1;
            if (c.Ended != null || c.Last != league.Season && !head) return c.Ended != null;
            End(league, head ? "head" : "chosen");
            return true;
        }

        internal static void End(League league, string how)
        {
            var (c, me, life) = (league.Career!, Careers.Me(league), Life.Of(league));
            if (c.Ended != null) return;
            var seasons = Seasons(league);
            var end = new CareerEnd
            {
                Season = league.Season, Day = league.Day, How = how, Age = Ratings.Age(me, league.Season), TeamId = Elsewhere.Is(c.TeamId) ? me.TeamId ?? seasons.LastOrDefault().Team ?? Elsewhere.Parent(c.TeamId) : c.TeamId,
                Seasons = seasons.Select(s => s.Season).Distinct().Count(), Gp = seasons.Sum(s => s.Gp), G = seasons.Sum(s => s.G), A = seasons.Sum(s => s.A), Cups = Cups(league, seasons, _ => true),
            };
            var record = new RetiredPlayer
            {
                Id = me.Id, Name = Signings.Name(me), Pos = me.Pos, BirthYear = me.BirthYear, RetiredAfter = league.Season, LastTeamId = end.TeamId,
                PeakOverall = Math.Max(Ratings.Overall(me), Lines(league).Select(l => l.Overall).DefaultIfEmpty(0).Max()), Career = Lines(league),
            };
            if (News.HallOfFameScore(league, record) >= News.HallOfFameThreshold) end.Hall = true;
            end.Raised = Rafters(league, seasons, end.Hall == true);
            end.Fates = Fates(league);
            Wants.Judge(league, end);
            c.Ended = end;
            Talks.Over(league);
            (life.Scene, life.Vote, c.Resting) = (null, null, null);
            Careers.Tell(league, how switch
            {
                "head" => "The doctor won't sign, and there isn't another doctor. You drove home with the radio off.",
                "cut" => "It ended on a Tuesday, in an empty rink, with somebody driving the ice machine round you.",
                _ => "You stopped. The phone knew before you'd told anybody.",
            });
        }

        // ---- What it came to ----

        private static List<CareerLine> Lines(League league) => league.CareerStats != null && league.CareerStats.TryGet(league.Career!.PlayerId, out var all) ? all : new List<CareerLine>();

        /// <summary>What he did, team by team, with this season if it isn't in the books yet.</summary>
        private static List<(double Season, string? Team, double Gp, double G, double A)> Seasons(League league)
        {
            var c = league.Career!;
            var all = Lines(league).Where(l => l.Skater is { Gp: > 0 }).Select(l => (l.Season, l.TeamId, l.Skater!.Gp, l.Skater.G, l.Skater.A)).ToList();
            if (all.All(s => s.Season != league.Season) && league.SkaterStats.TryGet(c.PlayerId, out var now) && now.Gp > 0) all.Add((league.Season, c.TeamId, now.Gp, now.G, now.A));
            return all;
        }

        private static double Cups(League league, List<(double Season, string? Team, double Gp, double G, double A)> seasons, Func<string, bool> team) =>
            league.History.Count(h => !string.IsNullOrEmpty(h.Champion) && team(h.Champion!) && seasons.Any(s => s.Season == h.Season && s.Team == h.Champion));

        /// <summary>The team that hangs his number up, if one does: he has to have been there for years, and to have been somebody.</summary>
        private static string? Rafters(League league, List<(double Season, string? Team, double Gp, double G, double A)> seasons, bool hall)
        {
            var worth = Careers.Me(league).Pos == "D" ? 1.7 : 1;
            return seasons.Where(s => s.Team != null && league.Teams.Has(s.Team)).GroupBy(s => s.Team!)
                .Select(t => (Team: t.Key, Gp: t.Sum(s => s.Gp), Value: t.Sum(s => s.G + s.A) * worth + Cups(league, seasons, x => x == t.Key) * 90))
                .Where(t => t.Gp >= (hall ? 280 : 420) && t.Value >= (hall ? 250 : 420)).OrderByDescending(t => t.Value).ThenBy(t => t.Team, StringComparer.Ordinal).Select(t => t.Team).FirstOrDefault();
        }

        /// <summary>The team he played the most games for.</summary>
        internal static string? LongestWith(League league) => Seasons(league).Where(s => s.Team != null && league.Teams.Has(s.Team)).GroupBy(s => s.Team!).OrderByDescending(t => t.Sum(s => s.Gp)).ThenBy(t => t.Key, StringComparer.Ordinal).Select(t => t.Key).FirstOrDefault();

        // ---- What became of them ----

        private static List<CareerFate> Fates(League league)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            var rng = new Rng(Rng.DeriveSeed(league.Seed, "career-fates"));
            var said = new HashSet<string>();
            // (Nobody gets the words somebody else had, while there are others left.)
            string Pick(string[] from)
            {
                var free = from.Where(x => !said.Contains(x)).ToArray();
                var one = rng.Pick(free.Length > 0 ? free : from);
                said.Add(one);
                return one;
            }
            var known = (life.Known ?? new List<CareerKnown>()).ToList();
            var fates = known.OrderByDescending(k => k.As switch { "hurt" or "kid" or "beside" => 60, "secret" => 50, _ => 0 } + Math.Abs(Life.Regard(life, k.Id))).ThenBy(k => k.Id, StringComparer.Ordinal).Take(MostFates)
                .Select(k => new CareerFate { Id = k.Id, Name = k.Name, Was = Was(k), Text = $"{Where(league, k, rng)} {Between(league, k, Pick)}" }).ToList();
            if (life.Facts.Or("home", 0) == 1)
                fates.Add(new CareerFate
                {
                    Name = People.Name(league, "home"), Was = "Somebody at home",
                    Text = life.Facts.Or("married", 0) == 1 ? "Still asks how it was, and still doesn't mean the score. There's a list on the fridge of everything you've said you'd do when it was over. It's two pages."
                        : Life.Regard(life, "home") >= 20 ? "Came to the last one, and read a book through most of it, and cried in the car park." : "Moved out in the spring. It was kind, and it was a long time coming. There are still two mugs.",
                });
            return fates;
        }

        private static string Was(CareerKnown k) => k.As switch
        {
            "beside" => "The name next to yours", "kid" => "The kid", "vet" => "He took you in", "secret" => "What you knew about him", "hurt" => "You hurt him", _ => $"One of yours since {Js.Text(k.Season)}",
        };

        private static string Where(League league, CareerKnown k, Rng rng)
        {
            double Won(Func<double, string, bool> with) => league.History.Count(h => !string.IsNullOrEmpty(h.Champion) && with(h.Season, h.Champion!));
            string Rings(double n) => n <= 0 ? "" : n == 1 ? " He won it once." : $" He won it {(n == 2 ? "twice" : $"{Js.Text(n)} times")}.";
            if (league.Retired != null && league.Retired.TryGet(k.Id, out var r))
            {
                var points = r.Career.Sum(l => (l.Skater?.G ?? 0) + (l.Skater?.A ?? 0));
                var last = r.LastTeamId != null && league.Teams.TryGet(r.LastTeamId, out var t) ? $" in {t.City}" : "";
                var hall = league.HallOfFame?.Any(h => h.PlayerId == k.Id) == true ? " He's in the Hall of Fame, and wore a brown suit to it." : "";
                return $"He stopped in {Js.Text(r.RetiredAfter)}{last}{(points >= 50 ? $", with {Js.Text(points)} points" : "")}.{Rings(Won((s, team) => r.Career.Any(l => l.Season == s && l.TeamId == team)))}{hall}";
            }
            if (!league.Players.TryGet(k.Id, out var p)) return rng.Pick(new[] { "He fell out of the league, and nobody can tell you which summer.", "He went home. The number you have for him belongs to a dentist now.", "He sells boats. He's good at it." });
            var lines = league.CareerStats != null && league.CareerStats.TryGet(k.Id, out var all) ? all : new List<CareerLine>();
            var rings = Rings(Won((s, team) => lines.Any(l => l.Season == s && l.TeamId == team)));
            var year = lines.LastOrDefault(l => l.Season == league.Season)?.Skater is { } s ? s.G + s.A : (double?)null;
            var now = Js.Text(Ratings.Age(p, league.Season));
            if (p.TeamId is not { Length: > 0 } at || !league.Teams.TryGet(at, out var on)) return $"He's {now}, and waiting for somebody to ring.{rings}";
            if (p.Farm == true) return $"He's {now}, on the farm in {Farm.Affiliate(league, on).City}, and says he isn't finished.{rings}";
            return $"He's {now}, and still at it in {on.City}{(year >= 10 && p.Pos != "G" ? $": {Js.Text(year.Value)} points this year" : "")}.{rings}";
        }

        private static string Between(League league, CareerKnown k, Func<string[], string> pick)
        {
            var near = Life.Regard(Life.Of(league), k.Id);
            switch (k.As)
            {
                case "beside":
                    var (his, mine) = (HisPoints(league, k.Id), People.Points(league, league.Career!.PlayerId));
                    return mine > his ? $"You finished {Js.Text(mine - his)} points ahead of him. He sent a card with the number in it, and nothing else." : mine == his ? "You finished level. Neither of you has ever said so out loud." : $"He finished {Js.Text(his - mine)} points ahead of you. They still put the two photographs side by side.";
                case "hurt": return near >= 10 ? "He came over at your last game and shook your hand with his good arm." : near <= -10 ? "He was asked about you once, on the radio, and said \"Who?\"" : "You've written to him twice. Neither one was posted.";
                case "kid": return near >= 15 && league.Season - k.Season >= 6 ? "He's got somebody in his basement now. He makes him do the dishes." : near <= -10 ? "He tells people nobody ever helped him. It's half true." : pick(new[] { "He still leaves his boots in the middle of the hall. You've been told.", "He does the thing with the feet. He tells people it's his.", "He rings when he can't sleep. You're up anyway." });
                case "vet": return near >= 10 ? "There's a chair in his kitchen that's still called yours." : "You ought to ring him.";
                case "secret":
                    // (What a knock on the head does later, only later.)
                    var old = league.Season - k.Season >= 8;
                    return near >= 0 ? pick(old ? new[] { "Neither of you has ever told anybody. He forgets things now, and laughs about it first.", "He told a doctor in the end. He says that you were the hard part.", "You still look at him when the lights change. He's fine. He says he's fine." }
                        : new[] { "Neither of you has ever told anybody.", "He knows that you know. He buys the coffee.", "You still look at him when the lights change. He's fine. He says he's fine.", "It's never come up again, and you both know where it is." }) : "He found out who told. He'd have done the same, he said, years later, to somebody else.";
            }
            return near >= 45 ? pick(new[] { "He rang before the papers did.", "He's asked you to be there when his number's up as well.", "You're godfather to one of them. You can't always remember which.", "He drove six hours to sit in your kitchen and say nothing.", "He's coming in July. He'll bring too much food." })
                : near >= 15 ? pick(new[] { "You talk at Christmas.", "He's got a photograph of the two of you up in his garage, next to the hoses.", "He still does you, at parties. The walk, and the way you ask for water.", "He sends you pictures of fish.", "He says you owe him forty dollars. You've never found out what for." })
                : near <= -10 ? pick(new[] { "You don't talk.", "He crossed a street once. So did you, so you met.", "You were both at a funeral once, and stood at different ends of it." }) : pick(new[] { "You lost touch, the way you do.", "You've still got his jacket.", "You waved to each other in an airport.", "You always meant to ring him.", "His mother still sends a card." });
        }

        private static double HisPoints(League league, string id) => league.Retired != null && league.Retired.TryGet(id, out var r) ? r.Career.Sum(l => (l.Skater?.G ?? 0) + (l.Skater?.A ?? 0)) : People.Points(league, id);
    }
}
