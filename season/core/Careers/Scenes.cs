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
        /// <summary>Days before it can happen again. None for once in a career.</summary>
        public double Again;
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
        public string N(string part) => Who.Has(part) ? P(part).LastName : part == "coach" ? Season.Life.Coach(Team) : Life.Names.Or(part, part);

        private bool Put(string part, Player? p)
        {
            if (p == null) return false;
            Who[part] = p.Id;
            return true;
        }

        private List<Player>? _mates;
        public List<Player> Mates => _mates ??= Farm.NhlRoster(League, Team).Where(p => p.Id != Me.Id).ToList();
        private IEnumerable<Player> Fit => Mates.Where(p => p.Injury == null);

        /// <summary>Somebody who plays beside him, the one he's closest to, or the one he's furthest from.</summary>
        public bool Linemate(Func<Player, bool>? but = null, bool cold = false)
        {
            var unit = Team.Lines.Forwards.Concat(Team.Lines.Defense).FirstOrDefault(u => u.Contains(Me.Id));
            var men = (unit ?? new List<string>()).Where(id => id != Me.Id).Select(id => League.Players[id]).Where(p => p.Injury == null && p.TeamId == Team.Id && (but == null || but(p)));
            return Put("mate", men.OrderBy(p => (cold ? 1 : -1) * Season.Life.Regard(Life, p.Id)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
        }

        public bool Rival() => Life.Rival is { } id && League.Players.TryGet(id, out var p) && p.TeamId == Team.Id && Put("rival", p);
        public bool Vet() => Put("vet", Fit.Where(p => p.Pos != "G" && p.Id != Life.Rival && Ratings.Age(p, League.Season) >= 30).OrderBy(p => p.BirthYear).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault());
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
        public void Rate(string rating, double by, int games, string text, string? part = null) => Season.Life.Effect(League, "rating", by, games, text, part == null ? null : Who[part], rating);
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
            if (c.Stage == "camp" || league.Phase == "offseason" || Careers.MyTeam(league) is not { } team || team.Id != c.TeamId) return null;
            var life = Life.Of(league);
            var since = life.Day - life.Facts.Or("scene", -10);
            var pick = new Cast(league, "pick");
            var quiet = since < Gap || !pick.Rng.Chance(0.3);
            var fits = new List<(Scene Scene, double Weight, JsMap<string> Who)>();
            foreach (var s in All)
            {
                if (life.Seen.TryGet(s.Id, out var seen) && (s.Again <= 0 || life.Day - seen < s.Again)) continue;
                var cast = new Cast(league, s.Id) { Scene = s.Id };
                var w = s.Fits(cast);
                if (w >= 100 || w > 0 && !quiet) fits.Add((s, w, cast.Who));
            }
            if (fits.Count == 0) return null;
            var now = fits.Where(f => f.Weight >= 100).ToList();
            var from = now.Count > 0 ? now : fits;
            var at = pick.Rng.Next() * from.Sum(f => f.Weight);
            var chosen = from.FirstOrDefault(f => (at -= f.Weight) <= 0);
            if (chosen.Scene == null) chosen = from[^1];
            life.Seen[chosen.Scene.Id] = life.Day;
            life.Facts["scene"] = life.Day;
            return new CareerMoment { Id = chosen.Scene.Id, Who = chosen.Who };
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
            var page = new ScenePage { Id = s.Id, Title = s.Title, Kind = s.Kind, Where = Fill(cast, s.Where(cast)), Lines = s.Lines(cast).Select(l => (l.Who == null ? null : Fill(cast, l.Who), Fill(cast, l.Text))).ToList() };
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
            if (nerve != 0) Life.Nerve(league, -nerve);
            if (a.Lean.By != 0) Life.Lean(life, a.Lean.Nature, a.Lean.By);
            var x = new CareerChoice { Season = league.Season, Day = league.Day, Scene = s.Id, Title = s.Title, Answer = said, After = Fill(cast, a.Do(cast)) };
            Life.Chose(league, x);
            return x;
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
