using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>One thing he could say or do.</summary>
    public sealed class SceneAnswer
    {
        public string Text = "";
        /// <summary>What he's agreeing to, as far as he can know it. Never how they'll take it.</summary>
        public string Terms = "";
        /// <summary>What it takes out of him to do it.</summary>
        public double Nerve;
        /// <summary>Which way it leans, if anywhere: "hot", "open", "team" or "reckless", and how far.</summary>
        public (string Nature, double By) Lean;
        public Func<Cast, bool>? If;
        /// <summary>Does it, and says what came of it.</summary>
        public Func<Cast, string> Do = _ => "";
        /// <summary>What follows from the promise made here.</summary>
        public Func<Cast, string>? Kept, Broken;
    }

    /// <summary>
    /// Somebody, somewhere, wants something of him. A scene says when it fits and who's in it, and the one that fits best is played: there's no
    /// tree, so another can be written without touching the rest.
    /// </summary>
    public sealed class Scene
    {
        public string Id = "", Title = "";
        /// <summary>"tape", "bench", "room", "phone", "scrum", "office", "home" or "road".</summary>
        public string Kind = "room";
        /// <summary>"big" for something that only happens with the big team, "farm" for the farm, "any" for wherever he plays.</summary>
        public string Place = "big";
        /// <summary>Days before it can happen again. None for once in a career.</summary>
        public double Again;
        /// <summary>There's time to ring somebody first.</summary>
        public bool Big;
        /// <summary>How well it fits now, and who's in it. 0 for not at all, 100 and up for at once.</summary>
        public Func<Cast, double> Fits = _ => 0;
        public Func<Cast, string> Where = _ => "";
        /// <summary>Who says what. Nobody for what's only seen.</summary>
        public Func<Cast, (string? Who, string Text)[]> Lines = _ => Array.Empty<(string?, string)>();
        public SceneAnswer[] Answers = Array.Empty<SceneAnswer>();
    }

    /// <summary>Everybody a scene can speak of, and everything an answer can do.</summary>
    public sealed class Cast
    {
        public readonly League League;
        public readonly Career C;
        public readonly CareerLife Life;
        public readonly Player Me;
        public readonly Team Team;
        public readonly Rng Rng;
        /// <summary>The part each player has in it, by id.</summary>
        public JsMap<string> Who = new JsMap<string>();
        internal string Scene = "";
        internal int Answer;

        internal Cast(League league, string seed)
        {
            League = league;
            C = league.Career!;
            Life = Season.Life.Of(league);
            Me = Careers.Me(league);
            Team = league.Teams[C.TeamId];
            Rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-scene:{Js.Text(league.Season)}:{Js.Text(Life.Day)}:{seed}"));
        }

        // ---- What's so ----

        public List<CareerGame>? _season;
        public List<CareerGame> Games => _season ??= C.Games.Where(g => g.Season == League.Season && g.How != "camp").ToList();
        /// <summary>Seasons behind him.</summary>
        public int Years => League.CareerStats != null && League.CareerStats.TryGet(C.PlayerId, out var x) ? x.Count : 0;
        /// <summary>Games his team still has before the regular season is over, today's with them.</summary>
        public int Left() => League.Schedule.Count(g => g.Result == null && (g.Home == Team.Id || g.Away == Team.Id));
        public CareerGame? Last => Games.Count > 0 ? Games[^1] : null;
        public bool Played => Last?.How is "played" or "simmed";
        public bool Won => Last?.Score.StartsWith("W", StringComparison.Ordinal) == true;
        /// <summary>Of his team's last so many, how many they lost.</summary>
        public int Lost(int of) => Games.Skip(Math.Max(0, Games.Count - of)).Count(g => g.Score.StartsWith("L", StringComparison.Ordinal));
        public bool Playoffs => League.Phase == "playoffs" && Careers.Today(League) != null;
        public double Fact(string key) => Life.Facts.Or(key, 0);
        public void Fact(string key, double value) => Life.Facts[key] = value;
        public double Regard(string part) => Season.Life.Regard(Life, Who.Or(part, part));
        public bool Clock(string id) => Life.Clocks.Any(c => c.Id == id);
        public double Nature(string id) => Life.Nature.Or(id, 0);
        public int Overall(Player p) => (int)Ratings.Overall(p);

        // ---- Who's there ----

        public Player P(string part) => League.Players[Who[part]];
        /// <summary>A player's last name by his part, or the coach's, the general manager's and so on.</summary>
        public string N(string part) => Who.Has(part) ? P(part).LastName : part == "coach" ? Season.Life.Coach(Team) : part is "home" or "equip" ? People.Name(League, part) : Life.Names.Or(part, part);

        private bool Put(string part, Player? p)
        {
            if (p == null) return false;
            Who[part] = p.Id;
            return true;
        }

        private List<Player>? _mates;
        public List<Player> Mates => _mates ??= Farm.NhlRoster(League, Team).Where(p => p.Id != Me.Id && !Elsewhere.Extra(p.Id)).ToList();
        private IEnumerable<Player> Fit => Mates.Where(p => p.Injury == null);

        /// <summary>Somebody who plays beside him, the one he's closest to, or the one he's furthest from.</summary>
        public bool Linemate(Func<Player, bool>? but = null, bool cold = false)
        {
            var unit = Team.Lines.Forwards.Concat(Team.Lines.Defense).FirstOrDefault(u => u.Contains(Me.Id));
            var men = (unit ?? new List<string>()).Where(id => id != Me.Id).Select(id => League.Players[id]).Where(p => p.Injury == null && p.TeamId == Team.Id && !Elsewhere.Extra(p.Id) && (but == null || but(p)));
            return Put("mate", men.OrderBy(p => (cold ? 1 : -1) * Season.Life.Regard(Life, p.Id)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
        }

        public bool Rival() => Life.Rival is { } id && League.Players.TryGet(id, out var p) && p.TeamId == Team.Id && Put("rival", p);
        public bool Vet() => Put("vet", Fit.Where(p => p.Pos != "G" && p.Id != Life.Rival && Ratings.Age(p, League.Season) >= 30).OrderBy(p => p.BirthYear).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
        /// <summary>The oldest man in the room, wherever that is.</summary>
        public bool Old() => Put("old", Fit.Where(p => p.Pos != "G" && p.Id != Life.Rival && Ratings.Age(p, League.Season) >= 26).OrderBy(p => p.BirthYear).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
        public bool Kid() => Put("kid", Fit.Where(p => p.Pos != "G" && p.Id != Life.Rival && Ratings.Age(p, League.Season) <= 21).OrderByDescending(p => p.BirthYear).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
        public bool Star() => Put("star", Fit.Where(p => p.Pos != "G" && p.Id != Life.Rival).OrderByDescending(Ratings.Overall).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
        public bool Goalie() => Put("goalie", Fit.Where(p => p.Pos == "G").OrderByDescending(Ratings.Overall).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
        /// <summary>Whoever's closest to him in the whole room.</summary>
        public bool Friend(double least = 20) => Put("friend", Fit.Where(p => Season.Life.Regard(Life, p.Id) >= least).OrderByDescending(p => Season.Life.Regard(Life, p.Id)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
        /// <summary>The best man on the team they play next.</summary>
        public bool Foe()
        {
            if (Careers.Today(League) is not { } g) return false;
            var other = League.Teams[g.Home == Team.Id ? g.Away : g.Home];
            return Put("foe", Farm.ActiveRoster(League, other).Where(p => p.Pos != "G").OrderByDescending(Ratings.Overall).FirstOrDefault());
        }

        /// <summary>The best man on the team they've just played.</summary>
        public bool Beat() => Last is { } g && League.Teams.TryGet(g.Opponent, out var t) && Put("foe", Farm.ActiveRoster(League, t).Where(p => p.Pos != "G").OrderByDescending(Ratings.Overall).FirstOrDefault());
        /// <summary>The man he last fought.</summary>
        public bool Fought() => Life.Names.TryGet("scrap", out var id) && League.Players.TryGet(id, out var p) && Put("foe", p);
        /// <summary>The man he last fought is in the other room tonight, and it isn't settled.</summary>
        public bool Meets() => Careers.Today(League) is { } g && Scraps.Again(League, g) is { } p && Put("foe", p);
        /// <summary>One of his five who wants this, when it has got this far. He's on the team, or else he rings.</summary>
        public bool Wants(string want, int step)
        {
            if (Life.Friends?.Find(f => f.Want == want && f.Step == step && f.End == null && Life.Day >= f.Next) is not { } f || !League.Players.TryGet(f.Id, out var p)) return false;
            return p.TeamId == Team.Id && p.Injury == null && Put("friend", p);
        }
        /// <summary>That's how far it has got with him, and when it can go on.</summary>
        public void Step(double days)
        {
            if (People.Friend(Life, Who["friend"]) is not { } f) return;
            f.Step++;
            f.Next = Life.Day + days;
        }
        public void End(bool well)
        {
            if (People.Friend(Life, Who["friend"]) is { } f) f.End = well ? "well" : "badly";
        }
        /// <summary>One of the five who could teach him something, and would.</summary>
        public bool Teacher() => People.CanLearn(Life) && Put("friend", (Life.Friends ?? new List<CareerFriend>()).Where(f => League.Players.TryGet(f.Id, out var p) && p.TeamId == Team.Id && Fact("taught:" + f.Id) == 0 && (Season.Life.Regard(Life, f.Id) >= 58 || f.End == "well") && People.Teaches(League, p) != null)
            .OrderByDescending(f => Season.Life.Regard(Life, f.Id)).Select(f => League.Players[f.Id]).FirstOrDefault());
        public WebNode? Teaches(string part) => People.Teaches(League, P(part));
        public bool Beside(bool here) => Life.Beside is { } id && League.Players.TryGet(id, out var p) && p.TeamId != null && p.TeamId == Team.Id == here && Put("beside", p);
        /// <summary>It was lit years ago, and it's time. <paramref name="man"/>: it needs him still to be in the league.</summary>
        public bool Fuse(string id, bool man = false)
        {
            if (Life.Fuses?.Find(f => f.Id == id) is not { } f || League.Season < f.Due || Games.Count < 5) return false;
            var there = f.Who != null && League.Players.TryGet(f.Who, out var p) && Put("man", p);
            return there || !man;
        }
        /// <summary>It comes back years from now.</summary>
        public void Light(string id, int least, int most, string text, string? part = null) => People.Light(League, id, least, most, Scenes.Fill(this, text), part == null ? null : Who[part]);

        public string FoeTeam => League.Teams[P("foe").TeamId!].City;

        // ---- What it does ----

        public void Trust(double by) => Season.Life.Trust(C, by);
        public void Nerve(double by) => Season.Life.Nerve(League, by);
        /// <summary>What somebody thinks of him: a part in the scene, or "gm", "press", "trainer".</summary>
        public void Regard(string part, double by) => Season.Life.Regard(Life, Who.Or(part, part), by);
        /// <summary>The whole room.</summary>
        public void Room(double by)
        {
            foreach (var p in Mates) Season.Life.Regard(Life, p.Id, by);
        }

        /// <summary>The coach plays him higher or lower: points of overall, for some games.</summary>
        public void Line(double by, int games, string text) => Season.Life.Effect(League, "line", by, games, text, key: text);
        /// <summary>He plays with this man.</summary>
        public void With(string part, int games) => Season.Life.Effect(League, "mate", 1, games, $"On a line with {N(part)}", who: Who[part]);
        /// <summary>What the coach asks for every night.</summary>
        public void Job(string kind, int games, string text) => Season.Life.Effect(League, "job", 1, games, text, key: kind);
        public void Learn(double percent, int games, string text) => Season.Life.Effect(League, "learn", percent, games, text);
        public void Rate(string rating, double by, int games, string text, string? part = null)
        {
            if (!Enum.TryParse<SkaterRating>(rating, out _)) throw new ArgumentException($"Nobody has a {rating}");
            Season.Life.Effect(League, "rating", by, games, text, part == null ? null : Who[part], rating);
        }
        public void Trouble(string id, string name, string text, double at, double of, string? part = null) => Season.Life.Clock(League, id, name, text, at, of, part == null ? null : Who[part]);
        public void Wind(string id, double by) => Season.Life.Wind(Life, id, by);
        /// <summary>Another scene follows at once.</summary>
        public void Then(string id) => Life.Scene = new CareerMoment { Id = id, Who = Copy(Who) };
        public void Mark(string id) => Marks.Give(League, id);
        public void Tell(string text) => Careers.Tell(League, text);
        public void Hurt(string part, string what, double days) => P(part).Injury = new Injury { Type = what, Severity = days > 30 ? "major" : "moderate", DaysLeft = days, SinceDay = League.Day };

        /// <summary>He gives his word: on <paramref name="need"/> of the next <paramref name="games"/> games he plays.</summary>
        public void Promise(string to, string kind, int games, string text) => Season.Life.Promise(League, new CareerPromise
        {
            Scene = Scene, Answer = Answer, Who = Copy(Who), To = to == "coach" || to == "gm" ? to : Who[to], Kind = kind, Games = games, Need = Season.Life.Need(Life, kind, games), Text = text,
        });

        internal static JsMap<string> Copy(JsMap<string> of)
        {
            var o = new JsMap<string>();
            foreach (var k in of.Keys()) o[k] = of[k];
            return o;
        }
    }

    /// <summary>An answer as it's shown.</summary>
    public sealed class SceneChoice
    {
        public string Text = "", Terms = "";
        public double Nerve;
        /// <summary>It goes against who he has become, which is some of what it costs.</summary>
        public bool Against;
        /// <summary>He hasn't the nerve.</summary>
        public bool Cannot;
    }

    /// <summary>A scene as it's shown.</summary>
    public sealed class ScenePage
    {
        public string Id = "", Title = "", Kind = "", Where = "";
        public List<(string? Who, string Text)> Lines = new List<(string?, string)>();
        public List<SceneChoice> Answers = new List<SceneChoice>();
        /// <summary>The player he's talking with, if it's one.</summary>
        public Player? With;
        /// <summary>What it comes from, years ago.</summary>
        public string? From;
        /// <summary>Whom he could ring first. And whom he rang, what was said, and which answer that was.</summary>
        public List<(string Id, string Name, string What)> Calls = new List<(string, string, string)>();
        public string? Rang, Said;
        public int? Advice;
    }

    /// <summary>Choosing the scene, showing it, and doing what was answered.</summary>
    public static class Scenes
    {
        /// <summary>From here a nature speaks up, and going against it takes this much.</summary>
        private const double Strong = 45, AgainstIt = 6;
        private const int Gap = 4;

        public static IReadOnlyList<Scene> All => SceneBook.All;
        public static Scene? Find(string id) => SceneBook.ById.TryGetValue(id, out var s) ? s : null;

        /// <summary>Whatever fits best today, if anything does.</summary>
        internal static CareerMoment? Next(League league)
        {
            var c = league.Career!;
            if (c.Ended != null || c.Stage == "camp" || league.Phase == "offseason" || Careers.MyTeam(league) is not { } team || team.Id != c.TeamId) return null;
            var life = Life.Of(league);
            var since = life.Day - life.Facts.Or("scene", -10);
            var pick = new Cast(league, "pick");
            var quiet = since < Gap || !pick.Rng.Chance(0.3);
            var fits = new List<(Scene Scene, double Weight, JsMap<string> Who)>();
            foreach (var s in All)
            {
                if (s.Place != "any" && s.Place != (c.Away?.Kind ?? "big")) continue;
                if (life.Seen.TryGet(s.Id, out var seen) && (s.Again <= 0 || life.Day - seen < s.Again)) continue;
                var cast = new Cast(league, s.Id) { Scene = s.Id };
                var w = s.Fits(cast);
                // (What he has been through before comes round less and less.)
                if (w >= 100 || w > 0 && !quiet) fits.Add((s, w >= 100 ? w : w / (1 + 0.6 * life.Facts.Or("times:" + s.Id, 0)), cast.Who));
            }
            if (fits.Count == 0) return null;
            var now = fits.Where(f => f.Weight >= 100).ToList();
            var from = now.Count > 0 ? now : fits;
            var at = pick.Rng.Next() * from.Sum(f => f.Weight);
            var chosen = from.FirstOrDefault(f => (at -= f.Weight) <= 0);
            if (chosen.Scene == null) chosen = from[^1];
            life.Seen[chosen.Scene.Id] = life.Day;
            if (chosen.Scene.Again > 0) life.Facts["times:" + chosen.Scene.Id] = life.Facts.Or("times:" + chosen.Scene.Id, 0) + 1;
            life.Facts["scene"] = life.Day;
            var moment = new CareerMoment { Id = chosen.Scene.Id, Who = chosen.Who };
            // (What was lit years ago has gone off.)
            if (life.Fuses?.Find(f => f.Id == moment.Id) is { } fuse)
            {
                life.Fuses.Remove(fuse);
                moment.From = $"{Js.Text(fuse.Season)}, day {Js.Text(fuse.Day)}. {fuse.Text}";
            }
            return moment;
        }

        private static Cast CastOf(League league, string id, JsMap<string> who, int answer) => new Cast(league, id) { Scene = id, Who = who, Answer = answer };

        private static (double Nerve, bool Against) Cost(CareerLife life, SceneAnswer a)
        {
            var against = a.Lean.By != 0 && life.Nature.Or(a.Lean.Nature, 0) * Math.Sign(a.Lean.By) <= -Strong;
            return (a.Nerve + (against ? AgainstIt : 0), against);
        }

        /// <summary>What's waiting for him, or null.</summary>
        public static ScenePage? Page(League league)
        {
            if (league.Career?.Life?.Scene is not { } now || Find(now.Id) is not { } s) return null;
            var cast = CastOf(league, s.Id, now.Who, 0);
            var page = new ScenePage { Id = s.Id, Title = s.Title, Kind = s.Kind, Where = Fill(cast, s.Where(cast)), Lines = s.Lines(cast).Select(l => (l.Who == null ? null : Fill(cast, l.Who), Home(l.Who) ? Fill(cast, l.Text) : Tongue.Heard(cast.Life, Fill(cast, l.Text)))).ToList() };
            (page.From, page.Rang, page.Said, page.Advice) = (now.From, now.Rang == null ? null : Caller(league, now.Rang).Name, now.Said, (int?)now.Advice);
            if (s.Big && now.Rang == null)
                foreach (var who in Callers(league, now)) page.Calls.Add((who, Caller(league, who).Name, Caller(league, who).What));
            page.With = now.Who.Keys().Select(k => league.Players[now.Who[k]]).FirstOrDefault();
            for (var i = 0; i < s.Answers.Length; i++)
            {
                var a = s.Answers[i];
                var (nerve, against) = Cost(cast.Life, a);
                if (a.If?.Invoke(cast) == false) page.Answers.Add(new SceneChoice { Text = "" });
                else page.Answers.Add(new SceneChoice { Text = Fill(cast, a.Text), Terms = Fill(cast, a.Terms), Nerve = nerve, Against = against, Cannot = a.Nerve > 0 && nerve > cast.Life.Nerve });
            }
            return page;
        }

        /// <summary>It's only seen, or it's somebody who talks to him as they do at home.</summary>
        private static bool Home(string? who) => who == null || who == "Pavel" || who.StartsWith("Your ", StringComparison.Ordinal);

        /// <summary>"{mate}" is his last name, and "{points:8}" is in how many of eight games he'd have to score.</summary>
        internal static string Fill(Cast cast, string text)
        {
            for (var i = text.IndexOf('{'); i >= 0; i = text.IndexOf('{'))
            {
                var j = text.IndexOf('}', i);
                text = text.Substring(0, i) + Word(cast, text.Substring(i + 1, j - i - 1)) + text.Substring(j + 1);
            }
            return text;
        }

        private static string Word(Cast cast, string of) => of.IndexOf(':') is > 0 and var k ? Js.Text(Life.Need(cast.Life, of.Substring(0, k), int.Parse(of.Substring(k + 1)))) : cast.N(of);

        /// <summary>He answers, and it's done.</summary>
        public static CareerChoice Answer(League league, int i)
        {
            var life = Life.Of(league);
            if (life.Scene is not { } now || Find(now.Id) is not { } s) throw new InvalidOperationException("Nobody's waiting for an answer");
            var cast = CastOf(league, s.Id, now.Who, i);
            if (i < 0 || i >= s.Answers.Length || s.Answers[i].If?.Invoke(cast) == false) throw new InvalidOperationException("That can't be said");
            var a = s.Answers[i];
            var (nerve, _) = Cost(life, a);
            // (What takes no nerve of itself can always be done, even against who he is. It only wears him down.)
            if (a.Nerve > 0 && nerve > life.Nerve) throw new InvalidOperationException("You haven't the nerve for it");
            var said = Fill(cast, a.Text);
            life.Scene = null;
            if (now.Rang is { } rang) Life.Regard(life, rang, now.Advice == i ? 4 : -2);
            if (nerve != 0) Life.Nerve(league, -nerve);
            if (a.Lean.By != 0) Life.Lean(life, a.Lean.Nature, a.Lean.By);
            var x = new CareerChoice { Season = league.Season, Day = league.Day, Scene = s.Id, Title = s.Title, Answer = said, After = Fill(cast, a.Do(cast)), Rang = now.Rang, Took = now.Rang == null ? null : now.Advice == i };
            if (Meant.TryGetValue(s.Id, out var part) && now.Who.Has(part.Part)) Ending.Know(league, now.Who[part.Part], part.As);
            Life.Chose(league, x);
            return x;
        }

        /// <summary>What makes somebody a man he'll ask after when it's over.</summary>
        private static readonly Dictionary<string, (string Part, string As)> Meant = new Dictionary<string, (string, string)>
        {
            ["hit"] = ("foe", "hurt"), ["lodger"] = ("kid", "kid"), ["heir"] = ("kid", "kid"), ["basement"] = ("vet", "vet"), ["secret"] = ("mate", "secret"),
        };

        // ---- One phone call ----

        private static List<string> Callers(League league, CareerMoment now)
        {
            var life = Life.Of(league);
            var list = new List<string> { life.Facts.Or("home", 0) > 0 ? "home" : "father" };
            if (now.Who.Keys().All(k => k != "agent") && league.Career!.Business?.Agent != "self") list.Add("agent");
            list.AddRange((life.Friends ?? new List<CareerFriend>()).Select(f => f.Id).Where(id => league.Players.Has(id) && now.Who.Keys().All(k => now.Who[k] != id)).OrderByDescending(id => Life.Regard(life, id)).ThenBy(id => id, StringComparer.Ordinal).Take(2));
            return list;
        }

        private static (string Name, string What) Caller(League league, string who) => who switch
        {
            "father" => ("Your father", "Knows you"), "home" => (People.Name(league, "home"), "Knows you"), "agent" => (Life.Of(league).Names.Or("agent", "Your agent"), "Knows what it's worth"), _ => (league.Players[who].LastName, "Knows the room"),
        };

        /// <summary>
        /// He rings somebody first. Each of them is right about one thing: home about what it'll take out of him, the agent about the people who pay him, a
        /// friend about the room. So each answer is really tried on a copy of the league, and they tell him the best one for what they know about.
        /// </summary>
        internal static void Ring(League league, string who, Func<League> copy)
        {
            if (league.Career?.Life?.Scene is not { } now || Find(now.Id) is not { Big: true } s) throw new InvalidOperationException("There's nothing to ring about");
            if (now.Rang != null) throw new InvalidOperationException("There was time for one");
            if (!Callers(league, now).Contains(who)) throw new InvalidOperationException("Nobody picks up");
            var page = Page(league)!;
            var (best, most) = (-1, double.MinValue);
            for (var i = 0; i < s.Answers.Length; i++)
            {
                if (page.Answers[i].Text == "" || page.Answers[i].Cannot) continue;
                var there = copy();
                Answer(there, i);
                var by = Worth(there, who) - Worth(league, who);
                if (by > most + 1e-9) (best, most) = (i, by);
            }
            now.Rang = who;
            now.Advice = best;
            now.Said = who switch
            {
                "father" or "home" => most > 1 ? "You'd sleep after that one. I'm only saying what I'd see across the table." : "None of them will let you sleep. That one's the least bad, for you. I can't speak for the rest of them.",
                "agent" => most > 1 ? "That's the one that's good for you upstairs. Don't ask me what the boys will think, they don't return my calls." : "Upstairs won't love any of it. They'll mind that one least.",
                _ => most > 1 ? "The guys would be behind you on that. What the coach makes of it, I couldn't tell you." : "Nobody in the room will thank you whatever you do. That one they'd forget.",
            };
        }

        private static double Worth(League league, string who)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            if (who is "father" or "home") return life.Nerve + life.Effects.Where(e => e.Kind == "rating" && e.Who == null).Sum(e => e.By * e.Games) * 0.1 + (Life.Regard(life, "home") + Life.Regard(life, "family")) * 0.3 - life.Clocks.Sum(x => x.At) * 2 - (Careers.Me(league).Injury?.DaysLeft ?? 0) * 0.3;
            if (who == "agent") return c.Trust * 1.5 + Life.Regard(life, "gm") * 0.6 + Life.Regard(life, "press") * 0.2 + Life.Sum(life, "line") + (c.Business?.Saved ?? 0) / 1e5;
            var room = Farm.NhlRoster(league, league.Teams[c.TeamId]).Where(p => p.Id != c.PlayerId).ToList();
            return room.Sum(p => Life.Regard(life, p.Id)) / Math.Max(1, room.Count) * 6 + room.Max(p => Life.Regard(life, p.Id)) * 0.2 + room.Min(p => Life.Regard(life, p.Id)) * 0.2;
        }

        /// <summary>A promise is kept or broken: what the scene it was made in says about that.</summary>
        internal static string Settle(League league, CareerPromise p, bool kept)
        {
            var cast = CastOf(league, p.Scene, p.Who, (int)p.Answer);
            var a = Find(p.Scene)?.Answers.ElementAtOrDefault((int)p.Answer);
            var own = kept ? a?.Kept : a?.Broken;
            if (own != null) return Fill(cast, own(cast));
            if (p.To == "coach") cast.Trust(kept ? 5 : -8);
            else if (p.To == "gm") cast.Regard("gm", kept ? 10 : -14);
            else Life.Regard(cast.Life, p.To, kept ? 12 : -16);
            return kept ? $"You kept your word: {p.Text}" : $"You didn't keep your word: {p.Text}";
        }
    }
}
