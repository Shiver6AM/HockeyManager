using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// A league he plays in that isn't the big one: the farm, or junior for a boy who went back (all of whose players are made up). The league itself only knows him as one of his team's farm players. What's kept of
    /// the other one is its table and his line in it (<see cref="CareerAway"/>), and its teams are put together from the real farm players, with
    /// some to fill the benches, whenever they're needed: <see cref="Within{T}"/> puts him on one of them, and everything that's about his team
    /// (the coach, the lines, the room, the match) is about that one until it's done.
    /// </summary>
    public static partial class Elsewhere
    {
        private const string Filler = "extra:";
        /// <summary>He plays this many before anybody upstairs thinks about him again.</summary>
        private const int Look = 6;
        private const int Forwards = 13, Defense = 7, Goalies = 2, ToWin = 3;

        /// <summary>What a game there teaches, beside one in the big league, of a hundred.</summary>
        internal static (string Why, double By) Teaches(string kind) => kind switch
        {
            "junior" => ("They're boys", -35),
            "europe" => ("Twenty-five minutes a night", -10),
            "juniors" or "country" => ("For your country", 60),
            _ => ("It's a league below", -25),
        };

        /// <summary>Teams in the play-offs there, and rounds of it.</summary>
        private static (int Teams, int Rounds) Spring(string kind) => kind == "europe" ? (8, 3) : (16, 4);

        /// <summary>He's one of those who fill a bench: nobody the league knows.</summary>
        public static bool Extra(string id) => id.StartsWith(Filler, StringComparison.Ordinal);

        /// <summary>The team in the big league that one belongs to, or the team itself.</summary>
        public static string Parent(string team) => team.Substring(team.IndexOf(':') + 1);

        /// <summary>"farm" or "junior", or nothing for a team in the big league.</summary>
        private static string KindOf(string team) => team.Substring(0, Math.Max(0, team.IndexOf(':')));

        /// <summary>The kind of place he's in.</summary>
        private static string Kind(League league) => league.Career?.Away?.Kind ?? "farm";

        private static bool Farmed(League league) => Kind(league) == "farm";

        internal static bool Is(string team) => team.IndexOf(':') > 0;

        internal static string Name(string kind) => kind switch { "junior" => "Junior", "europe" => "The European league", "juniors" => "The world juniors", "country" => "The world tournament", _ => "The American league" };

        /// <summary>The league, and how far they've got in what comes after it.</summary>
        internal static string Label(CareerAway a) => a.Run is not { } run ? Name(a.Kind) : Cup(a.Kind)
            ? run.Round >= 3 ? $"{Name(a.Kind)}, the morning after" : $"{Name(a.Kind)}, {(run.Round == 1 ? "semifinal" : run.Losses > 0 ? "for bronze" : "final")}"
            : Done(a) ? $"{Name(a.Kind)}, the season is over" : $"{Name(a.Kind)}, {Round(run.Round, a.Kind)}";

        /// <summary>There's nothing left of their season.</summary>
        private static bool Done(CareerAway a) => a.Run is { } run && (Cup(a.Kind) ? run.Round >= 3 : run.Losses >= ToWin || run.Wins >= ToWin);

        /// <summary>The other league's team, as it's shown.</summary>
        public static TeamInfo Info(League league, string team) => new TeamInfo(Shell(league, Host(league, KindOf(team), Parent(team)), KindOf(team)));

        private static readonly string[] Towns =
        {
            "Estevan", "Timmins", "Dryden", "Flin Flon", "Melfort", "Trail", "Nelson", "Fernie", "Kenora", "Hearst", "Espanola", "Amherst", "Truro", "Sussex", "Antigonish", "Gander", "Pembroke",
            "Renfrew", "Hawkesbury", "Thetford", "Alma", "Roberval", "Whitecourt", "Olds", "Taber", "Quesnel", "Merritt", "Cobalt", "Bonnyville", "Yorkton", "Virden", "Portage", "Weyburn", "Neepawa",
        };
        private static readonly string[] Clubs = { "Miners", "Loggers", "Rivermen", "Colts", "Pilots", "Millers", "Stags", "Owls", "Comets", "Barons", "Voyageurs", "Harvesters" };

        /// <summary>What a team there is called.</summary>
        private static (string City, string Name) Called(League league, string kind, string parent)
        {
            if (Cup(kind)) return (Nations[parent].Name, kind == "juniors" ? "Juniors" : "Nationals");
            if (kind == "europe") return Abroads[Members(league, kind).IndexOf(parent)];
            if (kind != "junior")
            {
                var a = Farm.Affiliate(league, league.Teams[parent]);
                return (a.City, a.Name);
            }
            var at = league.Teams.Keys().Where(id => !Is(id)).OrderBy(id => id, StringComparer.Ordinal).ToList().IndexOf(parent);
            var towns = new Rng(Rng.DeriveSeed(league.Seed, "junior-towns")).Shuffle(Towns.ToList());
            return (towns[at % towns.Count], Clubs[(int)(Rng.DeriveSeed(league.Seed, "junior-club:" + parent) % Clubs.Length)]);
        }

        internal static string Town(League league, string kind, string parent) => Called(league, kind, parent).City;

        private static string Label(League league, string kind, string parent) => Called(league, kind, parent) is var (city, name) ? $"{city} {name}" : "";

        /// <summary>Three letters of its name that nobody in the big league has: a crest goes by them.</summary>
        private static string Letters(League league, string of)
        {
            var taken = new HashSet<string>(league.Teams.Values().Where(t => !Is(t.Id)).Select(t => t.Abbr));
            for (var i = 1; i < of.Length - 1; i++)
                for (var j = i + 1; j < of.Length; j++)
                    if ($"{of[0]}{of[i]}{of[j]}" is var x && !taken.Contains(x)) return x;
            return of.Substring(0, Math.Min(3, of.Length));
        }

        private static Team Shell(League league, Team parent, string kind)
        {
            var a = Called(league, kind, parent.Id);
            var letters = new string(a.City.Where(char.IsLetter).ToArray());
            return new Team
            {
                Id = $"{kind}:{parent.Id}", City = a.City, Name = a.Name, Abbr = Cup(kind) ? parent.Id : Letters(league, letters.ToUpperInvariant()), Colors = parent.Colors,
                Conference = parent.Conference, Division = parent.Division, Controller = new TeamController { Kind = "ai" },
            };
        }

        // ---- Its teams ----

        /// <summary>Who'd dress for a farm team: its best healthy men, and as many more as it takes.</summary>
        private static List<Player> Men(League league, Team parent, string? him)
        {
            var men = new List<Player>();
            if (Kind(league) == "country") return Best(league, parent.Id, him);
            if (!Farmed(league)) return Made(league, parent.Id);
            var farm = Farm.FarmRoster(league, parent).Where(p => p.Injury == null && p.Id != him).ToList();
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"farm-men:{Js.Text(league.Season)}:{parent.Id}"));
            foreach (var (group, most) in new[] { ('F', Forwards), ('D', Defense), ('G', Goalies) })
            {
                var have = farm.Where(p => Ratings.Group(p) == group).OrderByDescending(Ratings.Overall).ThenBy(p => p.Id, StringComparer.Ordinal).Take(most).ToList();
                var level = have.Count > 0 ? Math.Min(58, have.Min(Ratings.Overall)) : 54;
                // (They're the same men all season, however many of them are needed tonight.)
                for (var i = 0; i < most; i++)
                {
                    var p = Generator.Player(rng, group == 'F' ? new[] { "C", "LW", "RW" }[i % 3] : group.ToString(), level - 1 - i % 3, league.Season, 22 + i % 7);
                    (p.Id, p.Contract) = ($"{Filler}{parent.Id}:{group}{i}", new Contract { Salary = Contracts.MinSalary, YearsLeft = 1, Kind = "standard", ExpiresAs = "UFA", TwoWay = true, MinorSalary = 70_000 });
                    if (have.Count < most) have.Add(p);
                }
                men.AddRange(have);
            }
            return men;
        }

        private static Team Side(League league, Team parent, string? him)
        {
            var side = Shell(league, parent, Kind(league));
            var men = Men(league, parent, him);
            side.Roster = men.Select(p => p.Id).ToList();
            var names = Names.Pools.SelectMany(p => p.Last.Take(60)).Distinct().ToList();
            var rng = new Rng(Rng.DeriveSeed(league.Seed, Kind(league) + "-coach:" + parent.Id));
            side.Staff = new JsMap<StaffMember> { ["coach"] = new StaffMember { Id = "farm-coach", Name = $"{rng.Pick(Names.Pools[0].First)} {rng.Pick(names)}", Role = "coach", Rating = 60, YearsLeft = 1 } };
            foreach (var p in men) league.Players[p.Id] = p;
            return side;
        }

        // ---- Being there ----

        [ThreadStatic] private static List<Action>? _after;

        /// <summary>Once he's back in the league he belongs to: something that moves him from one to the other.</summary>
        private static void Later(Action what)
        {
            if (_after != null) _after.Add(what);
            else what();
        }

        /// <summary>Put him on his team in the other league, if he's in one. What comes back undoes it.</summary>
        /// <param name="also">A team there that's needed as well as the one he plays next.</param>
        internal static Action Enter(League league, string? also = null)
        {
            var c = league.Career!;
            if (c.Away is not { } away || Is(c.TeamId)) return () => { };
            var me = Careers.Me(league);
            var were = new List<(Player P, string? Team, bool? Farm)>();
            var (home, farm, mine) = (me.TeamId, me.Farm, c.TeamId);
            var sides = new List<Team>();
            var about = new List<string> { away.Team };
            if (Due(league) is { } g) about.Add(Parent(Parent(g.Home) == away.Team ? g.Away : g.Home));
            if (also != null) about.Add(Parent(also));
            if (c.Games.Count > 0 && KindOf(c.Games[^1].Opponent) == away.Kind) about.Add(Parent(c.Games[^1].Opponent));
            foreach (var id in about.Distinct())
            {
                var his = id == away.Team;
                var side = Side(league, Host(league, away.Kind, id), his ? me.Id : null);
                foreach (var p in side.Roster.Select(x => league.Players[x]))
                {
                    were.Add((p, p.TeamId, p.Farm));
                    (p.TeamId, p.Farm) = (side.Id, null);
                }
                if (his) side.Roster.Add(me.Id);
                league.Teams[side.Id] = side;
                sides.Add(side);
            }
            (me.TeamId, me.Farm, c.TeamId) = ($"{away.Kind}:{away.Team}", null, $"{away.Kind}:{away.Team}");
            foreach (var side in sides)
            {
                side.Tactics = Systems.Suggest(Farm.ActiveRoster(league, side).Where(p => p.Pos != "G").ToList());
                side.Lines = Rosters.CoachLines(league, side);
            }
            return () =>
            {
                foreach (var (p, team, on) in were)
                {
                    (p.TeamId, p.Farm) = (team, on);
                    if (Extra(p.Id)) league.Players.Remove(p.Id);
                }
                foreach (var side in sides) league.Teams.Remove(side.Id);
                (me.TeamId, me.Farm, c.TeamId) = (home, farm, mine);
            };
        }

        /// <summary>Do something with him where he is.</summary>
        internal static T Within<T>(League league, Func<T> what, string? also = null)
        {
            if (league.Career?.Away == null || Is(league.Career.TeamId)) return what();
            var (outer, back) = (_after, Enter(league, also));
            var after = _after = new List<Action>();
            T done;
            try
            {
                done = what();
            }
            finally
            {
                back();
                _after = outer;
            }
            foreach (var x in after) x();
            return done;
        }

        internal static void Within(League league, Action what, string? also = null) => Within(league, () =>
        {
            what();
            return true;
        }, also);

        // ---- Its season ----

        /// <summary>Three days of the week, and nobody asks how far it is between them.</summary>
        private static bool PlaysOn(string kind, int day) => kind == "europe" ? day % 7 is 2 or 5 : day % 7 is 1 or 4 or 5;

        private static List<(string Home, string Away)> Pairs(League league, int day)
        {
            if (Cup(Kind(league))) return Drawn(league, day);
            if (!PlaysOn(Kind(league), day)) return new List<(string, string)>();
            var ids = new Rng(Rng.DeriveSeed(league.Seed, $"{Kind(league)}:{Js.Text(league.Season)}:{day}")).Shuffle(Members(league, Kind(league)));
            return Enumerable.Range(0, ids.Count / 2).Select(i => (ids[i * 2], ids[i * 2 + 1])).ToList();
        }

        private static ScheduledGame Game(League league, int day, string home, string away, string? series = null) => new ScheduledGame { Id = -1000 - day, Day = day, Home = $"{Kind(league)}:{home}", Away = $"{Kind(league)}:{away}", SeriesId = series };

        /// <summary>His team's next game there that the league has got to, whether he's in it or not.</summary>
        internal static ScheduledGame? Due(League league)
        {
            if (league.Career?.Away is not { } a || a.Season != league.Season || Done(a)) return null;
            if (Cup(a.Kind)) return CupGame(league, a);
            if (league.Phase == "regular-season")
                for (var day = (int)a.Next; day <= league.Day; day++)
                    foreach (var (home, away) in Pairs(league, day))
                        if (home == a.Team || away == a.Team) return Game(league, day, home, away);
            if (league.Phase == "playoffs" && a.Run is { } run)
                for (var day = (int)a.Next; day <= league.Day; day++)
                    if (day % 2 == 0) return (int)(run.Wins + run.Losses) is 0 or 1 or 4 ? Game(league, day, a.Team, run.Against, "farm") : Game(league, day, run.Against, a.Team, "farm");
            return null;
        }

        private static double Strength(League league, string team)
        {
            if (Kind(league) == "country") return Best(league, team, null).Average(Ratings.Overall);
            if (!Farmed(league)) return Level(league, team);
            var farm = Farm.FarmRoster(league, league.Teams[team]).Where(p => p.Injury == null).ToList();
            double sum = 0;
            foreach (var (group, n, worth) in new[] { ('F', 9, 1.0), ('D', 5, 1.0), ('G', 1, 5.0) })
            {
                var best = farm.Where(p => Ratings.Group(p) == group).Select(Ratings.Overall).OrderByDescending(x => x).Take(n).ToList();
                sum += (best.Sum() + (n - best.Count) * 52) * worth;
            }
            return sum / 19;
        }

        /// <summary>A score, for a game nobody looks at.</summary>
        private static (int Home, int Away, bool Late) Quick(Rng rng, double home, double away)
        {
            int Goals(double expects)
            {
                var n = 0;
                for (var i = 0; i < 12; i++) if (rng.Chance(Math.Max(0.08, Math.Min(0.5, expects / 12)))) n++;
                return n;
            }
            var (h, a) = (Goals(3.15 + (home - away) * 0.09), Goals(2.9 + (away - home) * 0.09));
            if (h != a) return (h, a, false);
            return rng.Chance(0.52) ? (h + 1, a, true) : (h, a + 1, true);
        }

        private static void Row(CareerAway a, string team, int gf, int ga, bool late)
        {
            if (!a.Table.TryGet(team, out var row)) a.Table[team] = row = new CareerAwayRow();
            if (gf > ga) row.W++;
            else if (late) row.Otl++;
            else row.L++;
            (row.Gf, row.Ga) = (row.Gf + gf, row.Ga + ga);
        }

        private static void Count(CareerAway a, ScheduledGame g, int home, int away, bool late)
        {
            Row(a, Parent(g.Home), home, away, late);
            Row(a, Parent(g.Away), away, home, late);
        }

        /// <summary>Everybody else's games, up to a day and without it.</summary>
        /// <param name="all">His team's as well: he wasn't there.</param>
        private static void Others(League league, int from, int to, bool all)
        {
            var a = league.Career!.Away!;
            var strong = new Dictionary<string, double>();
            double Of(string id) => strong.TryGetValue(id, out var x) ? x : strong[id] = Strength(league, id);
            for (var day = from; day < to; day++)
                foreach (var (home, away) in Pairs(league, day))
                {
                    if (!all && (home == a.Team || away == a.Team)) continue;
                    var (h, v, late) = Quick(new Rng(Rng.DeriveSeed(league.Seed, $"{Kind(league)}-score:{Js.Text(league.Season)}:{day}:{home}")), Of(home), Of(away));
                    Count(a, Game(league, day, home, away), h, v, late);
                }
        }

        /// <summary>The table, the best first.</summary>
        public static List<(string Team, CareerAwayRow Row)> Table(CareerAway a) =>
            a.Table.Keys().Select(k => (Team: k, Row: a.Table[k])).OrderByDescending(x => x.Row.W * 2 + x.Row.Otl).ThenByDescending(x => x.Row.Gf - x.Row.Ga).ThenBy(x => x.Team, StringComparer.Ordinal).ToList();

        // ---- Down, and up ----

        /// <summary>He could be sent there tomorrow, and nobody else would get a say in it.</summary>
        internal static bool CanGo(League league) => league.Career!.Away == null && league.Phase == "regular-season" && Careers.Me(league) is { Injury: null, TeamId: { Length: > 0 }, Contract: not null } me && me.TeamId == league.Career.TeamId && Waivers.Exemption(league, me) != null;

        /// <summary>He goes to play there: "farm", or "junior" for the rest of the year.</summary>
        internal static void Down(League league, string kind = "farm")
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            if (c.Away != null || me.TeamId is not { Length: > 0 } id) return;
            foreach (var t in league.Teams.Values()) Farm.Affiliate(league, t); // (in the same order, whoever asks first)
            var team = league.Teams[id];
            // (Junior or not, to the league he's one of theirs who isn't with them.)
            Farm.SendDown(league, team, me);
            c.Away = new CareerAway { Kind = kind, Season = league.Season, Team = id, Trust = c.Trust, Next = league.Day, Stats = new SkaterSeasonStats() };
            foreach (var t in Members(league, kind)) c.Away.Table[t] = new CareerAwayRow();
            Others(league, 0, (int)league.Day, true);
            (c.Trust, c.Sat, c.Same, c.Line) = (50, 0, 0, "");
            Life.Moved(league);
            Careers.Tell(league, kind == "junior" ? $"You went back to junior, to the {Label(league, kind, id)}." : $"You were sent down to {Farm.AffiliateLabel(league, team)}.");
        }

        /// <summary>He's back with the big team, or with whoever has him now.</summary>
        /// <param name="how">"called" for what he did there, "hurt" for somebody who's hurt here, "over" when that season is.</param>
        internal static void Up(League league, string how) => Later(() =>
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            if (c.Away is not { } a) return;
            Remember(league, a, false);
            var there = c.Trust;
            c.Away = null;
            if (me.Farm == true && me.TeamId is { Length: > 0 } id) Farm.CallUp(league, league.Teams[id], me, how == "over" ? " (their season is over)" : " ");
            me.Farm = null;
            (c.Trust, c.Sat, c.Same, c.Line) = (Math.Max(a.Trust, Math.Round(Math.Max(36, Math.Min(56, 44 + (there - 50) * 0.3)) * 10) / 10), 0, 0, "");
            Life.Moved(league);
            Life.Of(league).Facts["called"] = how == "over" ? 0 : how == "hurt" ? 2 : 1;
            if (me.TeamId == a.Team)
            {
                Farm.Balance(league, league.Teams[a.Team]);
                Careers.Tell(league, how switch { "called" => $"{league.Teams[a.Team].City} called you up.", "hurt" => $"Somebody's hurt. {league.Teams[a.Team].City} called you up.", _ => $"Their season is over. {league.Teams[a.Team].City} want you around for the rest of theirs." });
            }
        });

        /// <summary>One line of his record for it.</summary>
        private static void Remember(League league, CareerAway a, bool won)
        {
            var c = league.Career!;
            if (a.Stats.Gp == 0) return;
            c.Spells ??= new List<CareerSpell>();
            var team = Label(league, a.Kind, a.Team);
            var spell = c.Spells.Find(s => s.Season == a.Season && s.Team == team);
            if (spell == null) c.Spells.Add(spell = new CareerSpell { Season = a.Season, Kind = a.Kind, Team = team });
            (spell.Gp, spell.G, spell.A, spell.Pm, spell.Pim) = (spell.Gp + a.Stats.Gp, spell.G + a.Stats.G, spell.A + a.Stats.A, spell.Pm + a.Stats.Pm, spell.Pim + a.Stats.Pim);
            if (won) spell.Won = true;
            if (a.Kind == "country" || a.Kind == "juniors") spell.Won = Life.Of(league).Facts.Or("medal", 0) == 1 && a.Run?.Round >= 3 ? true : (bool?)null;
            a.Stats = new SkaterSeasonStats();
            if (c.Spells.Where(s => s.Kind == "farm").Select(s => s.Season).Distinct().Count() >= 2 && c.Spells.Where(s => s.Kind == "farm").Sum(s => s.Gp) >= 40) Marks.Give(league, "bus-legs");
        }

        // ---- His games ----

        /// <summary>A game of his there is over.</summary>
        internal static void Over(League league, ScheduledGame g, double homeScore, double awayScore, bool overtime, bool shootout, SkaterGameLine? line, string? watched, string how)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            var a = c.Away!;
            var home = Parent(g.Home) == a.Team;
            var playoff = !string.IsNullOrEmpty(g.SeriesId);
            if (!playoff)
            {
                Others(league, (int)a.Next, (int)g.Day, true);
                Others(league, (int)g.Day, (int)g.Day + 1, false);
                Count(a, g, (int)homeScore, (int)awayScore, overtime || shootout);
            }
            a.Next = g.Day + 1;
            a.Games++;
            var (us, them) = home ? (homeScore, awayScore) : (awayScore, homeScore);
            var game = new CareerGame
            {
                Season = league.Season, Day = g.Day, Id = g.Id, Opponent = home ? g.Away : g.Home, Home = home, Before = c.Trust, How = how,
                Score = $"{(us > them ? "W" : "L")} {Js.Text(us)}-{Js.Text(them)}{(shootout ? " SO" : overtime ? " OT" : "")}",
            };
            Within(league, () =>
            {
                Careers.After(league, game, league.Teams[c.TeamId], line, watched);
                Life.AfterGameThere(league, game);
            }, game.Opponent);
            if (how is "played" or "simmed" && line != null)
            {
                var s = a.Stats;
                s.Gp++;
                (s.G, s.A, s.Pm, s.Pim, s.Sog, s.Att, s.Ppg, s.Ppa) = (s.G + line.G, s.A + line.A, s.Pm + line.Pm, s.Pim + line.Pim, s.Sog + line.Sog, s.Att + line.Att, s.Ppg + line.Ppg, s.Ppa + line.Ppa);
                (s.Shg, s.Hits, s.Blk, s.Fow, s.Fol, s.Toi) = (s.Shg + line.Shg, s.Hits + line.Hits, s.Blk + line.Blk, s.Fow + line.Fow, s.Fol + line.Fol, s.Toi + line.Toi);
            }
            if (Cup(a.Kind)) CupOver(league, a, g, us > them);
            else if (playoff) Series(league, a, us > them);
        }

        private static void Series(League league, CareerAway a, bool won)
        {
            var run = a.Run!;
            if (won) run.Wins++;
            else run.Losses++;
            var city = Town(league, a.Kind, a.Team);
            var them = Town(league, a.Kind, run.Against);
            if (run.Losses >= ToWin)
            {
                Careers.Tell(league, $"{them} knocked {city} out in the {Round(run.Round, a.Kind)}.");
                if (a.Kind != "europe") Up(league, "over");
            }
            else if (run.Wins >= ToWin)
            {
                if (run.Round >= Spring(a.Kind).Rounds)
                {
                    if (a.Kind != "europe") Remember(league, a, true); // (there, he has the summer to look at it first)
                    league.Career!.Extra++;
                    Life.Of(league).Facts["farm-cup"] = league.Season;
                    Life.Nerve(league, 30);
                    Careers.Tell(league, a.Kind == "europe" ? $"{city} won it all. They sang in the square until it got light, and somebody's grandmother kissed you. It's worth a skill point." : $"{city} won it all. Two thousand people, and a cup nobody back home has heard of, and you'd have done it for nothing. It's worth a skill point.");
                    if (a.Kind != "europe") Up(league, "over");
                    return;
                }
                Careers.Tell(league, $"{city} beat {them} in the {Round(run.Round, a.Kind)}.");
                Next(league, a);
            }
        }

        public static string Round(double round, string kind) => (Spring(kind).Rounds - (int)round) switch { 0 => "final", 1 => "semifinal", 2 => "second round", _ => "first round" };

        private static void Next(League league, CareerAway a)
        {
            var run = a.Run ??= new CareerAwayRun { Round = 0, Met = new List<string>() };
            run.Round++;
            var left = Table(a).Take(Spring(a.Kind).Teams).Select(x => x.Team).Where(id => id != a.Team && !run.Met.Contains(id)).ToList();
            // (The good ones are still there at the end.)
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"{a.Kind}-run:{Js.Text(league.Season)}:{Js.Text(run.Round)}"));
            var from = run.Round <= 2 ? left.Skip(left.Count / 3).ToList() : left.Take(Math.Max(3, left.Count / 2)).ToList();
            run.Against = rng.Pick(from);
            run.Met.Add(run.Against);
            (run.Wins, run.Losses) = (0, 0);
        }

        /// <summary>His team plays without him: he's hurt, or not on the sheet.</summary>
        private static void Without(League league, ScheduledGame g)
        {
            var (h, v, late) = Quick(new Rng(Rng.DeriveSeed(league.Seed, $"{Kind(league)}-score:{Js.Text(league.Season)}:{Js.Text(g.Day)}:{Parent(g.Home)}")), Strength(league, Parent(g.Home)), Strength(league, Parent(g.Away)));
            Over(league, g, h, v, late, false, null, null, Careers.Me(league).Injury != null ? "hurt" : "scratched");
        }

        /// <summary>Sim the game that's due, if he's in it.</summary>
        internal static bool Sim(League league, Func<League> another)
        {
            var c = league.Career!;
            if (c.Offers != null || c.Life?.Scene != null || Due(league) is not { } g || !Dresses(league)) return false;
            var copy = another();
            Enter(copy);
            foreach (var id in new[] { g.Home, g.Away }) Rosters.PrepareForGame(copy, copy.Teams[id]);
            var playoff = !string.IsNullOrEmpty(g.SeriesId);
            var r = Careers.AsTonight(copy, g, playoff, () => GameSim.Play(copy, copy.Teams[g.Home], copy.Teams[g.Away], GameDay.Seed(copy, g.Id), playoff, false, false), true);
            var there = r.Box!.Skaters.TryGet(c.PlayerId, out var line);
            Over(league, g, r.HomeScore, r.AwayScore, r.Overtime, r.Shootout, line, null, there ? "simmed" : "scratched");
            return true;
        }

        /// <summary>What that's about.</summary>
        internal static string Head(CareerAway a, string city) => a.Kind == "europe" ? "Over there" : Cup(a.Kind) ? $"Meanwhile, in {city}" : $"Getting back to {city}";

        /// <summary>What the phone's waiting for, as he'd be told it.</summary>
        internal static string Says(League league)
        {
            var c = league.Career!;
            if (c.Away is not { } a) return "";
            if (a.Kind == "country" && a.Back == null && Stopped(league)) return "The whole league has stopped for it. Whoever isn't here is on a beach.";
            if (Cup(a.Kind)) return a.Back == null ? $"{league.Teams[Careers.Me(league).TeamId is { Length: > 0 } at && !Is(at) ? at : a.From!].City} are playing without you. You go back the morning after the last one." : "They're playing without you. You go back the morning after the last one.";
            if (a.Kind == "europe") return Done(a) ? "There's nothing left to play. In the summer the phone's allowed to ring." : "Nobody over there is watching. You signed for the year, and in the summer anybody can ring.";
            if (a.Kind == "junior") return a.Run != null ? "Nobody can call you before this is over, and nobody's asked you to hurry." : "They can't call you up from here. You play it out, and they watch, and then it's camp again.";
            if (a.Run != null) return "The phone can wait. You're still playing.";
            if (league.Phase != "regular-season") return "Nobody's moving anybody now.";
            if (a.Games < Look) return $"They won't look at anybody before six games. That's {Js.Text(Look - a.Games)} more.";
            return Wanted(league) <= 0 ? "Your coach here has to be able to say you're ready. Not yet." : Wanted(league) < 0.12 ? "They've asked about you. The phone could go any morning." : "They ask about you every day. Sleep with the phone on.";
        }

        internal static bool Dresses(League league) => Within(league, () => Careers.Dresses(league));

        // ---- Day by day ----

        /// <summary>After each of the league's days, while he's away.</summary>
        internal static void AfterDay(League league)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            var a = c.Away!;
            if (Cup(a.Kind) || a.Kind == "europe")
            {
                Abroad(league, a);
                Within(league, () => Life.AfterDay(league, null));
                return;
            }
            var junior = a.Kind == "junior";
            if (junior && me.TeamId is { Length: > 0 }) me.Farm = true; // (nobody can send for him, and whoever has traded for him will wait)
            if (me.Farm != true || me.TeamId != a.Team && !junior) Up(league, "hurt"); // (somebody upstairs needed a man, or he has been traded)
            else
            {
                // Whatever he didn't dress for.
                while (c.Away != null && Due(league) is { } g && g.Day < league.Day) Without(league, g);
                if (league.Phase == "playoffs" && a.Run == null)
                {
                    a.Next = league.Day;
                    if (Table(a).Take(Spring(a.Kind).Teams).Any(x => x.Team == a.Team)) Next(league, a);
                    else Up(league, "over");
                }
                else if (league.Phase == "offseason")
                    for (var day = 0; c.Away?.Run is { } run; day += 2) Without(league, Game(league, (int)a.Next + day, a.Team, run.Against, "farm"));
                if (league.Phase == "offseason" && c.Away != null) Up(league, "over");
            }
            Within(league, () => Life.AfterDay(league, null));
        }

        /// <summary>How likely it is that they call him up today.</summary>
        internal static double Wanted(League league)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            if (c.Away is not { Kind: "farm" } a || league.Phase != "regular-season" || a.Games < Look || c.Trust < 56 || me.Injury != null) return 0;
            var group = Ratings.Group(me);
            var short_ = Farm.ActiveRoster(league, league.Teams[a.Team]).Count(p => Ratings.Group(p) == group) - Farm.Dress(group);
            var noticed = c.Life != null && c.Life.Facts.Or("noticed", -100) > c.Life.Day - 20;
            return (noticed ? 0.1 : 0.03) + (c.Trust - 56) * 0.004 + (short_ <= 0 ? 0.25 : short_ == 1 ? 0.05 : 0);
        }
    }
}
