using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// His people: five at most out of the whole league, each with something he wants and something only he can teach. And what goes with them: the one
    /// phone call before a big decision, the room's votes, and what was lit years ago and goes off now.
    /// </summary>
    public static class People
    {
        public const int Most = 5, MostTaught = 3, Talks = 4;
        /// <summary>Below this he isn't one of his people any more.</summary>
        private const double Gone = 12;

        /// <summary>What a man can want, by id, in a few words.</summary>
        public static readonly IReadOnlyDictionary<string, string> Wants = new Dictionary<string, string>
        {
            ["start"] = "One start against the team that let him go", ["read"] = "Somebody to read his contract to him", ["after"] = "To coach, when his legs are done", ["homesick"] = "To stop wanting to go home",
            ["contract"] = "One more contract", ["baby"] = "To be there when the baby comes", ["brother"] = "His brother to pick up the phone", ["cup"] = "His name on the Cup, once",
        };

        internal static string Name(League league, string who)
        {
            var life = Life.Of(league);
            if (life.Names.Has(who)) return life.Names[who];
            var rng = new Rng(Rng.DeriveSeed(league.Seed, "career-name:" + who));
            var used = life.Names.Keys().Select(k => life.Names[k]).ToList();
            var from = who == "home" ? new[] { "Robin", "Sasha", "Alex", "Charlie", "Noa", "Kim", "Jess", "Andrea" } : Names.Pools.SelectMany(p => p.Last.Take(40)).Distinct().Where(n => !used.Contains(n) && n != Careers.Me(league).LastName).ToArray();
            return life.Names[who] = rng.Pick(from);
        }

        // ---- The five ----

        internal static void AfterDay(League league, Team team)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            if (c.Stage == "camp") return;
            life.Friends ??= new List<CareerFriend>();
            life.Fuses ??= new List<CareerFuse>();
            foreach (var f in life.Friends.ToList())
                if (!league.Players.Has(f.Id) || Life.Regard(life, f.Id) < Gone)
                {
                    life.Friends.Remove(f);
                    if (league.Players.TryGet(f.Id, out var gone)) Careers.Tell(league, $"You and {gone.LastName} don't talk any more.");
                }
            foreach (var p in Farm.NhlRoster(league, team).Where(p => p.Id != c.PlayerId && !Elsewhere.Extra(p.Id) && Life.Regard(life, p.Id) >= Life.Close).OrderByDescending(p => Life.Regard(life, p.Id)).ThenBy(p => p.Id, StringComparer.Ordinal))
            {
                if (life.Friends.Count >= Most) break;
                if (life.Friends.Any(f => f.Id == p.Id)) continue;
                Ending.Know(league, p.Id, "friend");
                life.Friends.Add(new CareerFriend { Id = p.Id, Since = league.Season, Want = WantOf(league, team, p), Next = life.Day + 5 });
                Careers.Tell(league, $"{p.LastName} is one of your people now. He has your back.");
            }
            if (life.Beside == null || !league.Players.Has(life.Beside)) FindBeside(league, team);
            if (life.Beside is { } next) Ending.Know(league, next, "beside");
            if (life.Vote is { } vote && --vote.Days <= 0) Votes.Count(league, team);
        }

        private static string WantOf(League league, Team team, Player p)
        {
            var taken = Life.Of(league).Friends!.Where(f => f.End == null).Select(f => f.Want).ToList();
            var age = Ratings.Age(p, league.Season);
            var fits = new List<string>();
            if (p.Pos == "G") fits.Add("start");
            if (age >= 33) fits.AddRange(new[] { "after", "cup" });
            if (age is >= 27 and < 35) fits.Add("baby");
            if (age <= 22) fits.Add("homesick");
            if (p.Contract is { YearsLeft: <= 1 } && age >= 24) fits.Add("contract");
            if (age >= 25) fits.Add("read");
            fits.Add("brother");
            var free = fits.Where(w => !taken.Contains(w)).ToList();
            return free.Count > 0 ? free[(int)(Rng.DeriveSeed(league.Seed, "career-want:" + p.Id) % (uint)Math.Min(2, free.Count))] : fits[0];
        }

        internal static CareerFriend? Friend(CareerLife life, string id) => life.Friends?.Find(f => f.Id == id);

        // ---- What they can teach ----

        /// <summary>The named skill he has that could be shown to somebody: from what he's best at. Null for nobody to learn from.</summary>
        public static WebNode? Teaches(League league, Player p)
        {
            var c = league.Career!;
            if (p.Skater is not { } r) return null;
            var region = new (string Id, double Has)[]
            {
                ("wheels", r.Skating), ("hands", r.Handling), ("shot", r.Shooting), ("vision", Math.Max(r.Passing, r.OffIQ)), ("shutdown", r.DefIQ), ("grit", r.Checking), ("pro", (r.Endurance + r.Discipline) / 2),
            }.OrderByDescending(x => x.Has).First().Id;
            var can = SkillWeb.Nodes.Where(n => n.Kind == "skill" && n.Works && n.Match != null && n.Region.Id == region && !Careers.Has(c, n.Name) && (SkillWeb.Rival(n) is not { } not || !Careers.Has(c, not))).OrderBy(n => n.Id, StringComparer.Ordinal).ToList();
            return can.Count == 0 ? null : can[(int)(Rng.DeriveSeed(league.Seed, "career-teaches:" + p.Id) % (uint)can.Count)];
        }

        internal static bool CanLearn(CareerLife life) => life.Lesson == null && (life.Taught?.Count ?? 0) < MostTaught;

        internal static void Learn(League league, Player from, int games)
        {
            if (Teaches(league, from) is not { } n) return;
            Life.Of(league).Lesson = new CareerLesson { Skill = n.Id, Who = from.Id, Name = from.LastName, Season = league.Season, Left = games };
        }

        internal static void AfterGame(League league, CareerGame game)
        {
            var life = Life.Of(league);
            if (life.Lesson is not { } lesson || game.How is not ("played" or "simmed") || --lesson.Left > 0) return;
            life.Lesson = null;
            (life.Taught ??= new List<CareerLesson>()).Add(lesson);
            Careers.Tell(league, $"You have it now: {SkillWeb.Find(lesson.Skill)!.Name}, the way {lesson.Name} does it. No point could have bought it.");
        }

        internal static bool Taught(Career c, string name) => c.Life?.Taught?.Any(t => SkillWeb.Find(t.Skill)?.Name == name) == true;

        // ---- The man drafted next to him ----

        private static void FindBeside(League league, Team team)
        {
            var (c, life, me) = (league.Career!, Life.Of(league), Careers.Me(league));
            if (life.Facts.Or("beside", 0) != 0) return;
            life.Facts["beside"] = 1;
            life.Beside = league.Players.Values().Where(p => p.Id != c.PlayerId && p.Skater != null && p.TeamId != null && p.TeamId != team.Id && Math.Abs(p.BirthYear - me.BirthYear) <= 1)
                .OrderBy(p => Math.Abs(p.Hidden.Potential - me.Hidden.Potential) + (p.Pos == me.Pos ? 0 : 4) + (p.BirthYear == me.BirthYear ? 0 : 3)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault()?.Id;
        }

        /// <summary>Goals and assists in all, this year's with them.</summary>
        internal static double Points(League league, string id)
        {
            var all = league.CareerStats != null && league.CareerStats.TryGet(id, out var before) ? before.Sum(l => (l.Skater?.G ?? 0) + (l.Skater?.A ?? 0)) : 0;
            return all + (league.SkaterStats.TryGet(id, out var now) ? now.G + now.A : 0);
        }

        /// <summary>The man a room looks at when it needs a captain.</summary>
        internal static Player? Eldest(League league, Team team, string? but) => Farm.NhlRoster(league, team).Where(p => p.Pos != "G" && p.Id != but && p.Id != league.Career!.PlayerId)
            .OrderByDescending(p => Math.Min(34, Ratings.Age(p, league.Season)) * 1.5 + Ratings.Overall(p) + p.Hidden.Personality.Loyalty * 10).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();

        // ---- What comes back ----


        internal static void Light(League league, string id, int least, int most, string text, string? who = null)
        {
            var life = Life.Of(league);
            life.Fuses ??= new List<CareerFuse>();
            if (life.Fuses.Any(f => f.Id == id)) return;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-fuse:{id}:{Js.Text(life.Day)}"));
            life.Fuses.Add(new CareerFuse { Id = id, Season = league.Season, Day = league.Day, Due = league.Season + rng.Int(least, most), Who = who, Text = text });
        }

        /// <summary>A new season: friends are a year older, and whoever has stopped isn't there to be compared with.</summary>
        internal static void NewSeason(League league)
        {
            var life = Life.Of(league);
            life.Vote = null;
            foreach (var f in life.Friends ?? new List<CareerFriend>()) f.Next = 0;
            if (life.Lesson != null) life.Lesson.Left = Math.Min(life.Lesson.Left, 8);
        }

        /// <summary>Another team: the letter stays where it was sewn on.</summary>
        internal static void NewTeam(League league)
        {
            var life = Life.Of(league);
            (life.Vote, life.Captain, life.Letter) = (null, null, null);
        }
    }

    /// <summary>What the room decides for itself. He's for it or against it, and has three days and four talks to bring them round.</summary>
    public static class Votes
    {
        /// <summary>How a man can be spoken to. Each of them hears one of these.</summary>
        public static readonly (string Id, string Name, string Text)[] Ways =
        {
            ("room", "The room", "For a man who'd do anything for these people"), ("gain", "Winning", "For a man who hasn't got much time to win"), ("favour", "What he'd get", "For a man who asks what's in it for him. You'll owe him"),
        };

        /// <summary>What works on him.</summary>
        public static string Works(Player p) => p.Hidden.Personality is not { } t ? "room" : t.Loyalty >= t.Ambition && t.Loyalty >= t.Greed ? "room" : t.Ambition >= t.Greed ? "gain" : "favour";

        /// <summary>He knows him well enough to know what he'd listen to, and which way he leans.</summary>
        public static bool Knows(CareerLife life, string id) => Life.Regard(life, id) >= 15;

        internal static void Call(League league, string about, double side, string? who = null)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            var team = league.Teams[c.TeamId];
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-vote:{about}:{Js.Text(life.Day)}"));
            var vote = new CareerVote { About = about, Who = who, Side = side, Days = 4, Lean = new JsMap<double>(), Talked = new JsMap<string>() };
            foreach (var p in Farm.NhlRoster(league, team).Where(p => p.Id != c.PlayerId && p.Id != who))
            {
                // For the coach's going: those he doesn't play. For somebody's letter: those who like him. And a little for whoever asks.
                var lean = rng.Int(-55, 55) + Life.Regard(life, p.Id) * 0.35 * side;
                if (about == "coach") lean += (p.Hidden.Personality.Ambition - p.Hidden.Personality.Loyalty) * 30;
                else lean += who == c.PlayerId ? Life.Regard(life, p.Id) * 0.4 + (c.Trust - 60) * 0.4 : 12;
                vote.Lean[p.Id] = Math.Round(Math.Max(-90, Math.Min(90, lean)));
            }
            life.Vote = vote;
        }

        public static void Talk(League league, string id, string way)
        {
            var life = league.Career?.Life ?? throw new InvalidOperationException("Nobody's voting");
            if (life.Vote is not { } vote || !vote.Lean.Has(id)) throw new InvalidOperationException("Nobody's voting");
            if (vote.Talked.Keys().Count() >= People.Talks) throw new InvalidOperationException("You've talked to four of them. The rest is up to them");
            if (vote.Talked.Has(id)) throw new InvalidOperationException("He's heard you");
            if (Ways.All(w => w.Id != way)) throw new InvalidOperationException("Say something else");
            var p = league.Players[id];
            var heard = Works(p) == way;
            vote.Talked[id] = way;
            vote.Lean[id] = Math.Max(-100, Math.Min(100, vote.Lean[id] + vote.Side * (heard ? 60 : way == "favour" ? 20 : -15)));
            Life.Regard(life, id, heard ? 4 : -5);
            if (way == "favour") Life.Nerve(league, -4);
            Careers.Tell(league, heard ? $"{p.LastName} listened, and he's thinking about it." : $"That wasn't the way to talk to {p.LastName}.");
        }

        /// <summary>For and against, his own with them.</summary>
        public static (int For, int Against) Stand(CareerVote vote) => (vote.Lean.Keys().Count(k => vote.Lean[k] > 0) + (vote.Side > 0 ? 1 : 0), vote.Lean.Keys().Count(k => vote.Lean[k] <= 0) + (vote.Side < 0 ? 1 : 0));

        internal static void Count(League league, Team team)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            var vote = life.Vote!;
            life.Vote = null;
            var (yes, no) = Stand(vote);
            var passed = yes > no;
            var mine = passed == vote.Side > 0;
            Careers.Tell(league, $"The room voted: {Js.Text(yes)} for, {Js.Text(no)} against. {(mine ? "You got what you wanted." : "You didn't get what you wanted, and everybody knows how you voted.")}");
            foreach (var id in vote.Lean.Keys().ToList())
                if (league.Players.Has(id)) Life.Regard(life, id, vote.Lean[id] > 0 == vote.Side > 0 ? 4 : -4);
            Life.Nerve(league, mine ? 8 : -6);
            if (vote.About == "coach")
            {
                if (passed)
                {
                    life.Clocks.RemoveAll(x => x.Id == "coach");
                    Life.Regard(life, "gm", vote.Side > 0 ? -12 : 4);
                    Life.Fire(league, team);
                    if (vote.Side > 0) People.Light(league, "f-coach", 1, 4, "The room went upstairs about the coach, and you were one of those who wanted to.");
                }
                else
                {
                    Life.Trust(c, vote.Side > 0 ? -14 : 9);
                    Life.Wind(life, "coach", -3);
                    foreach (var k in new[] { "OffIQ", "DefIQ" }) Life.Effect(league, "rating", vote.Side > 0 ? -2 : 3, 10, vote.Side > 0 ? "He knows who wanted him gone" : "He knows who stood up for him", key: k);
                }
                return;
            }
            var to = passed ? vote.Who! : People.Eldest(league, team, vote.Who)?.Id;
            Wear(league, to);
        }

        /// <summary>Somebody has the letter now.</summary>
        internal static void Wear(League league, string? id)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            if (id == null) return;
            life.Captain = id;
            life.Letter = id == c.PlayerId ? "C" : c.Trust >= 65 ? "A" : null;
            if (id == c.PlayerId)
            {
                News.Add(league, "team", $"{Careers.Me(league).FirstName} {Careers.Me(league).LastName} is the new captain in {league.Teams[c.TeamId].City}", new List<string> { c.TeamId });
                Careers.Tell(league, "They sewed the C on while you were at practice. It's heavier than it looks, and it's a piece of felt.");
                Life.Regard(life, "gm", 8);
            }
            else Careers.Tell(league, $"{league.Players[id].LastName} has the C.{(life.Letter == "A" ? " You've got an A." : "")}");
        }
    }
}
