using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Europe, where a year is a way out and not the end of anything, and two weeks with his country: the under-twenties at Christmas, and every
    /// fourth year in February the big one. In Europe he has no team in the big league at all. With his country he still has one, and it plays without him.
    /// </summary>
    public static partial class Elsewhere
    {
        // ---- Where ----

        private static readonly (string City, string Name)[] Abroads =
        {
            ("Visby", "Ravens"), ("Kalmar", "Shipwrights"), ("Falun", "Copper"), ("Vaasa", "Gulls"), ("Kemi", "Icebreakers"), ("Hamar", "Elks"), ("Odense", "Owls"),
            ("Trier", "Romans"), ("Ulm", "Sparrows"), ("Chur", "Ibex"), ("Thun", "Swans"), ("Graz", "Foxes"), ("Opava", "Weavers"), ("Trnava", "Bells"),
        };

        private static readonly Dictionary<string, (string Name, double Level, string Color, string Trim)> Nations = new Dictionary<string, (string, double, string, string)>
        {
            ["CAN"] = ("Canada", 64, "#C8102E", "#FFFFFF"), ["USA"] = ("United States", 63, "#1D3F8B", "#C8102E"), ["SWE"] = ("Sweden", 62, "#F2C300", "#1B5AA6"), ["FIN"] = ("Finland", 61, "#12397F", "#FFFFFF"),
            ["RUS"] = ("Russia", 62, "#B3202A", "#1C2F6B"), ["CZE"] = ("Czechia", 59, "#17458F", "#D7141A"), ["SVK"] = ("Slovakia", 57, "#0B4EA2", "#EE1C25"), ["GER"] = ("Germany", 56, "#1B1B1B", "#E8B200"),
        };

        /// <summary>It's his country he's playing for.</summary>
        public static bool Cup(string kind) => kind is "juniors" or "country";

        /// <summary>Two thousand seats, and not twenty.</summary>
        internal static bool Small(string team) => Is(team) && !Cup(KindOf(team));

        /// <summary>Who goes on from the table.</summary>
        internal static string Through(string kind) => Cup(kind) ? "Two go through" : kind == "europe" ? "Eight make the playoffs" : "Sixteen make the playoffs";

        /// <summary>How a line of his record says where it was.</summary>
        public static string Short(string kind) => kind switch { "junior" => "junior", "europe" => "Europe", "juniors" => "the world juniors", "country" => "for your country", _ => "the farm" };

        /// <summary>Every team in it, by whom it belongs to.</summary>
        private static List<string> Members(League league, string kind)
        {
            if (Cup(kind)) return Groups(league, kind).His;
            var ids = league.Teams.Keys().Where(id => !Is(id)).OrderBy(id => id, StringComparer.Ordinal);
            return (kind == "europe" ? ids.Take(Abroads.Length) : ids).ToList();
        }

        /// <summary>The team one of theirs is made from: whose colors, at least.</summary>
        private static Team Host(League league, string kind, string id)
        {
            if (!Cup(kind)) return league.Teams[id];
            var any = league.Teams.Values().First();
            return new Team { Id = id, City = Nations[id].Name, Name = "", Abbr = id, Colors = (Nations[id].Color, Nations[id].Trim), Conference = any.Conference, Division = any.Division, Controller = new TeamController { Kind = "ai" } };
        }

        // ---- Who ----

        /// <summary>How good a team of made-up men is this year. (Where he goes back to junior they aren't good, or they wouldn't have needed him.)</summary>
        private static double Level(League league, string team)
        {
            var kind = Kind(league);
            var by = Rng.DeriveSeed(league.Seed, $"{kind}:{Js.Text(league.Season)}:{team}");
            if (kind == "juniors") return Nations[team].Level - 2 + by % 4;
            if (kind == "europe") return 60 + by % 6;
            return team == league.Career?.Away?.Team ? 55 : 56 + by % 6;
        }

        private static Player Made(League league, Rng rng, string pos, double level, double age, string id, string? from)
        {
            var p = Generator.Player(rng, pos, level, league.Season, age);
            if (from != null)
            {
                var names = Names.Pools.First(x => x.Nationality == from);
                (p.Nationality, p.FirstName, p.LastName) = (from, rng.Pick(names.First), rng.Pick(names.Last));
            }
            (p.Id, p.Contract) = (Filler + id, new Contract { Salary = Contracts.MinSalary, YearsLeft = 1, Kind = "standard", ExpiresAs = "RFA", TwoWay = true, MinorSalary = 75_000 });
            return p;
        }

        /// <summary>A whole team of people the league has never heard of.</summary>
        private static List<Player> Made(League league, string team)
        {
            var kind = Kind(league);
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"{kind}-men:{Js.Text(league.Season)}:{team}"));
            var level = Level(league, team);
            var men = new List<Player>();
            foreach (var (group, most) in new[] { ('F', Forwards), ('D', Defense), ('G', Goalies) })
                for (var i = 0; i < most; i++)
                {
                    var from = kind switch { "juniors" => team, "europe" => rng.Pick(new[] { "SWE", "SWE", "FIN", "FIN", "CZE", "SVK", "GER", "GER", "CAN", "USA" }), _ => null };
                    var age = kind switch { "juniors" => 18 + i % 2, "europe" => 20 + (i * 5 + (int)rng.Int(0, 4)) % 16, _ => 17 + i % 4 };
                    men.Add(Made(league, rng, group == 'F' ? new[] { "C", "LW", "RW" }[i % 3] : group.ToString(), level + 3 - i * (group == 'F' ? 0.6 : 1), age, $"{team}:{group}{i}", from));
                }
            return men;
        }

        /// <summary>The best a country has got, and whoever it takes to fill the bench. They're the ones he plays against all winter.</summary>
        private static List<Player> Best(League league, string nation, string? him)
        {
            var men = new List<Player>();
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"country-men:{Js.Text(league.Season)}:{nation}"));
            var all = league.Players.Values().Where(p => p.Nationality == nation && p.Id != him && p.Injury == null && !Extra(p.Id) && !string.IsNullOrEmpty(p.TeamId) && p.DraftClass == null).ToList();
            foreach (var (group, most) in new[] { ('F', Forwards), ('D', Defense), ('G', Goalies) })
            {
                var have = all.Where(p => Ratings.Group(p) == group).OrderByDescending(Ratings.Overall).ThenBy(p => p.Id, StringComparer.Ordinal).Take(most).ToList();
                for (var i = 0; i < most; i++)
                {
                    var p = Made(league, rng, group == 'F' ? new[] { "C", "LW", "RW" }[i % 3] : group.ToString(), 60 - i % 4, 24 + i % 9, $"{nation}:{group}{i}", nation);
                    if (have.Count < most) have.Add(p);
                }
                men.AddRange(have);
            }
            return men;
        }

        // ---- His country ----

        /// <summary>When they ring: the week before Christmas, or the middle of February.</summary>
        private const int Christmas = 76, February = 124, Rings = 5;

        /// <summary>The first of the days the league stands still for the big one, and how many there are. (Whoever says yes on the last day they ring is back in time.)</summary>
        internal const int Stops = February + 1, Still = 12;

        /// <summary>It's a winter with the big one in it.</summary>
        internal static bool BigWinter(League league) => (int)league.Season % 4 == 1;

        /// <summary>The league has stopped: nobody plays until it's over.</summary>
        internal static bool Stopped(League league) => league.Phase == "regular-season" && BigWinter(league) && league.Day >= Stops && league.Day < Stops + Still && league.Schedule.All(g => g.Day < Stops || g.Day >= Stops + Still);

        /// <summary>
        /// Every fourth winter the league stops for two weeks in February, and whatever was to be played from there on comes later. The calendar itself
        /// is made as it always was: it's the same one as on the website, and there nobody stops for anything. Doing it twice changes nothing.
        /// </summary>
        internal static void Stop(League league)
        {
            if (league.Phase != "regular-season" || !BigWinter(league) || league.Day >= Stops) return;
            if (league.Schedule.All(g => g.Day < Stops || g.Day >= Stops + Still)) return;
            foreach (var g in league.Schedule)
                if (g.Day >= Stops) g.Day += Still;
        }

        /// <summary>They want him: "juniors", "country", or nothing.</summary>
        internal static string? Asked(League league)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            if (league.Phase != "regular-season" || c.Stage == "camp" || me.Injury != null || c.Away is { } a && Cup(a.Kind) || !Nations.TryGetValue(me.Nationality, out var nation)) return null;
            if (Life.Of(league).Facts.Or("asked", 0) == league.Season) return null;
            var (day, age, good) = (league.Day, Ratings.Age(me, league.Season), Ratings.Overall(me));
            if (day >= Christmas && day < Christmas + Rings && age <= 19) return good >= nation.Level - 3 ? "juniors" : null;
            if (day < February || day >= February + Rings || !BigWinter(league) || c.Games.Count < 10) return null;
            var group = Ratings.Group(me);
            var ahead = league.Players.Values().Count(p => p.Id != me.Id && p.Nationality == me.Nationality && !string.IsNullOrEmpty(p.TeamId) && p.DraftClass == null && p.Injury == null && !Extra(p.Id) && Ratings.Group(p) == group && Ratings.Overall(p) > good);
            // (Whoever said no once is asked again only if they can't do without him.)
            return ahead < (group == 'F' ? 12 : 6) / (Life.Of(league).Facts.Or("bridge", 0) > 0 ? 2 : 1) ? "country" : null;
        }

        internal static string Country(string nation) => nation == "USA" ? "the States" : Nations.TryGetValue(nation, out var n) ? n.Name : "home";

        /// <summary>Eight of them, four and four.</summary>
        private static (List<string> His, List<string> Others) Groups(League league, string kind)
        {
            var ids = new Rng(Rng.DeriveSeed(league.Seed, $"{kind}-groups:{Js.Text(league.Season)}")).Shuffle(Nations.Keys.OrderBy(x => x, StringComparer.Ordinal).ToList());
            var (a, b) = (ids.Take(4).ToList(), ids.Skip(4).ToList());
            return a.Contains(Careers.Me(league).Nationality) ? (a, b) : (b, a);
        }

        /// <summary>He's gone for two weeks. Whatever he has on his mind where he plays waits for him there.</summary>
        internal static void ForCountry(League league, string kind) => Later(() =>
        {
            var (c, me, life) = (league.Career!, Careers.Me(league), Life.Of(league));
            if (c.Away is { } has && Cup(has.Kind)) return;
            var a = new CareerAway
            {
                Kind = kind, Season = league.Season, Team = me.Nationality, Trust = c.Trust, Next = league.Day, Since = league.Day, Stats = new SkaterSeasonStats(), Back = c.Away, From = c.TeamId,
                Promises = life.Promises, Clocks = life.Clocks, Effects = life.Effects,
            };
            if (c.Away == null) (me.Farm, me.OnWaivers, me.InjuryCallUp) = (true, false, null);
            c.Away = a;
            foreach (var t in Members(league, kind)) a.Table[t] = new CareerAwayRow();
            (life.Promises, life.Clocks, life.Effects) = (new List<CareerPromise>(), new List<CareerClock>(), new List<CareerEffect>());
            (life.Rival, life.Vote) = (null, null);
            if (life.Plan is "mate" or "clock") (life.Plan, life.PlanWho) = ("extra", null);
            (c.Trust, c.Sat, c.Same, c.Line) = (55, 0, 0, "");
            Careers.Tell(league, $"You went to play for {Country(me.Nationality)}.");
        });

        /// <summary>He's back where he was, a bit older and a lot more tired.</summary>
        private static void Home(League league) => Later(() =>
        {
            var (c, me, life) = (league.Career!, Careers.Me(league), Life.Of(league));
            if (c.Away is not { } a || !Cup(a.Kind)) return;
            Remember(league, a, false);
            c.Away = a.Back;
            if (c.Away is { } back)
            {
                Others(league, (int)back.Next, (int)league.Day, true);
                back.Next = Math.Max(back.Next, league.Day);
            }
            else
            {
                me.Farm = null;
                if (me.TeamId is { Length: > 0 } id) Farm.Balance(league, league.Teams[id]);
            }
            (life.Promises, life.Clocks) = (a.Promises ?? life.Promises, a.Clocks ?? life.Clocks);
            life.Effects = (a.Effects ?? new List<CareerEffect>()).Concat(life.Effects.Where(e => e.Kind != "line" && e.Kind != "mate" && e.Kind != "job")).ToList();
            var rests = a.Back == null && life.Facts.Or("one-rest", 0) > 0;
            Life.Effect(league, "rating", rests ? -2 : -4, a.Kind == "country" ? 22 : 12, "Two weeks for your country", null, "Endurance");
            (life.Rival, life.Vote) = (null, null);
            (c.Trust, c.Sat, c.Same, c.Line) = (a.Trust, 0, 0, "");
            if (rests) c.Resting = true;
            life.Facts.Remove("one-rest");
        });

        /// <summary>Three days of the group: everybody meets everybody.</summary>
        private static List<(string Home, string Away)> Drawn(League league, int day)
        {
            var g = Members(league, Kind(league));
            return (day - (int)(league.Career!.Away!.Since ?? 0)) switch
            {
                1 => new List<(string, string)> { (g[0], g[1]), (g[2], g[3]) },
                2 => new List<(string, string)> { (g[2], g[0]), (g[3], g[1]) },
                4 => new List<(string, string)> { (g[0], g[3]), (g[1], g[2]) },
                _ => new List<(string, string)>(),
            };
        }

        private static ScheduledGame? CupGame(League league, CareerAway a)
        {
            for (var day = (int)a.Next; day <= league.Day; day++)
            {
                foreach (var (home, away) in Drawn(league, day))
                    if (home == a.Team || away == a.Team) return Game(league, day, home, away);
                if (a.Run is { } run && day - (int)(a.Since ?? 0) == (run.Round == 1 ? 6 : 8)) return Game(league, day, a.Team, run.Against, a.Kind);
            }
            return null;
        }

        /// <summary>The two who came through on the other side, the better one first.</summary>
        private static List<string> Across(League league, string kind)
        {
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"{kind}-across:{Js.Text(league.Season)}"));
            return Groups(league, kind).Others.Select(id => (id, By: Strength(league, id) + rng.Next() * 4)).OrderByDescending(x => x.By).Take(2).Select(x => x.id).ToList();
        }

        private static void CupOver(League league, CareerAway a, ScheduledGame g, bool won)
        {
            var us = Country(a.Team);
            var life = Life.Of(league);
            var day = (int)g.Day - (int)(a.Since ?? 0);
            if (day < 4) return;
            if (day == 4)
            {
                var at = Table(a).FindIndex(x => x.Team == a.Team);
                a.Run = new CareerAwayRun { Round = at < 2 ? 1 : 3, Met = new List<string>() };
                if (at < 2) a.Run.Met.Add(a.Run.Against = Across(league, a.Kind)[1 - at]);
                else life.Facts["medal"] = 5;
                Careers.Tell(league, at < 2 ? $"{Said(us)} came {(at == 0 ? "first" : "second")} in the group. It's {Country(a.Run.Against)} next." : $"{Said(us)} went out in the group. The plane was very quiet.");
                return;
            }
            var run = a.Run!;
            if (run.Round == 1)
            {
                // (Whoever he didn't meet from over there, against the one from here.)
                var other = Across(league, a.Kind).First(id => id != run.Against);
                var mine = Table(a).Take(2).Select(x => x.Team).First(id => id != a.Team);
                var rng = new Rng(Rng.DeriveSeed(league.Seed, $"{a.Kind}-semi:{Js.Text(league.Season)}"));
                var (best, less) = Strength(league, other) + rng.Next() * 5 > Strength(league, mine) + rng.Next() * 5 ? (other, mine) : (mine, other);
                (run.Round, run.Losses, run.Against) = (2, won ? 0 : 1, won ? best : less);
                run.Met.Add(run.Against);
                Careers.Tell(league, won ? $"{Said(us)} are in the final." : $"{Said(us)} lost the semifinal. There's a game for bronze, and nobody wants to play it until it starts.");
                return;
            }
            var medal = run.Losses == 0 ? won ? 1 : 2 : won ? 3 : 4;
            run.Round = 3;
            life.Facts["medal"] = medal;
            if (medal == 1) league.Career!.Extra++;
            Life.Nerve(league, medal switch { 1 => 30, 2 => -8, 3 => 12, _ => -12 });
            Careers.Tell(league, medal switch
            {
                1 => $"{Said(us)} won gold, and you stood on the line and couldn't sing. It's worth a skill point.",
                2 => $"{Said(us)} won silver. It's the only medal you get for losing.",
                3 => $"{Said(us)} won bronze. You'd have laughed at that a week ago. You're wearing it on the plane.",
                _ => $"{Said(us)} came fourth. There isn't anything for fourth.",
            });
        }

        internal static string Said(string country) => char.ToUpperInvariant(country[0]) + country.Substring(1);

        // ---- Europe ----

        /// <summary>What they'd pay him over there for a year.</summary>
        internal static double Pays(Player me) => Contracts.Round25K(Js.Clamp(500_000 + (Ratings.Overall(me) - 60) * 110_000, 400_000, 2_400_000));

        /// <summary>One of their teams, to sign with: they aren't the same ones every year.</summary>
        internal static string Offer(League league) => "europe:" + new Rng(Rng.DeriveSeed(league.Seed, $"europe-offer:{Js.Text(league.Season)}")).Pick(Members(league, "europe"));

        /// <summary>He belongs to nobody.</summary>
        internal static void Free(League league)
        {
            var me = Careers.Me(league);
            if (me.TeamId is not { Length: > 0 } id) return;
            league.Teams[id].Roster.Remove(me.Id);
            (me.TeamId, me.Farm, me.Contract, me.OnWaivers, me.InjuryCallUp) = (null, null, null, null, null);
            var b = Talks.Of(league);
            (b.NoTrade, b.Bonus) = (null, null);
        }

        /// <summary>He goes. In the autumn, with the contract he signed in the summer, or tomorrow, out of the one he has.</summary>
        internal static void ToEurope(League league) => Later(() =>
        {
            var (c, me, life) = (league.Career!, Careers.Me(league), Life.Of(league));
            var b = Talks.Of(league);
            if (c.Away is { } was) Remember(league, was, false);
            if (me.TeamId is { Length: > 0 } id)
            {
                b.Abroad = new CareerAbroad { Team = Offer(league), Salary = Contracts.Round25K(Pays(me) * Math.Max(0.2, 1 - league.Day / 180)) };
                Free(league);
                Farm.Balance(league, league.Teams[id]);
            }
            var to = Parent(b.Abroad!.Team);
            c.Away = new CareerAway { Kind = "europe", Season = league.Season, Team = to, Trust = c.Trust, Next = league.Day, Stats = new SkaterSeasonStats(), From = c.TeamId };
            foreach (var t in Members(league, "europe")) c.Away.Table[t] = new CareerAwayRow();
            Others(league, 0, (int)league.Day, true);
            (c.Trust, c.Sat, c.Same, c.Line, c.Stage) = (58, 0, 0, "", "season");
            Life.Moved(league);
            Words(life, true);
            life.Facts["europe"] = life.Facts.Or("europe", 0) + 1;
            Careers.Tell(league, $"You went to Europe, to play for {Label(league, "europe", to)}.");
        });

        /// <summary>Whoever had hardly a word at home understands everything there, and the other way about.</summary>
        private static void Words(CareerLife life, bool going)
        {
            if (going)
            {
                var knows = Tongue.Knows(life);
                life.Facts["words-home"] = knows;
                if (life.Facts.Has("words")) life.Facts.Remove("words");
                else life.Facts["words"] = Math.Max(Tongue.AtFirst, life.Facts.Or("words-there", 0));
            }
            else if (life.Facts.Has("words-home"))
            {
                if (life.Facts.Has("words")) life.Facts["words-there"] = Tongue.Knows(life);
                life.Facts.Remove("words");
                if (life.Facts.Or("words-home", 100) < 100) life.Facts["words"] = life.Facts["words-home"];
                life.Facts.Remove("words-home");
            }
        }

        /// <summary>The year there is over, and he belongs to nobody.</summary>
        internal static void FromEurope(League league)
        {
            var c = league.Career!;
            if (c.Away is not { Kind: "europe" } a) return;
            Remember(league, a, a.Run is { } run && run.Wins >= ToWin && run.Round >= Spring(a.Kind).Rounds);
            c.Away = null;
            (c.Trust, c.Sat, c.Same, c.Line) = (Math.Max(38, Math.Min(50, a.Trust)), 0, 0, "");
            Life.Moved(league);
            Words(Life.Of(league), false);
        }

        /// <summary>A day there, or with his country.</summary>
        private static void Abroad(League league, CareerAway a)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            if (me.TeamId is { Length: > 0 }) me.Farm = true; // (whoever has him, and whoever needs him: he isn't there)
            while (c.Away == a && Due(league) is { } g && g.Day < league.Day) Without(league, g);
            if (Cup(a.Kind))
            {
                if (Done(a) || league.Day > (a.Since ?? 0) + 9 || league.Phase != "regular-season") Home(league);
                return;
            }
            if (league.Phase == "playoffs" && a.Run == null)
            {
                a.Next = league.Day;
                if (Table(a).Take(Spring(a.Kind).Teams).Any(x => x.Team == a.Team)) Next(league, a);
                else a.Run = new CareerAwayRun { Round = 1, Losses = ToWin, Met = new List<string>() };
            }
            else if (league.Phase == "offseason")
                for (var day = 0; a.Run != null && !Done(a); day += 2) Without(league, Game(league, (int)a.Next + day, a.Team, a.Run.Against, "farm"));
        }
    }
}
