using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Something the next one gets from the last: a skill, a stick or a grudge.</summary>
    public sealed class Bequest
    {
        public string Id = "", Name = "", Text = "";
    }

    /// <summary>A team that would have him run it.</summary>
    public sealed class GmChair
    {
        public TeamInfo Team = null!;
        public string Pitch = "";
    }

    /// <summary>
    /// What comes after a career, always in a copy of its league: his own team to manage, or another player in the same league, with something of the
    /// first one's. The league goes on with him as somebody who used to play in it.
    /// </summary>
    public static class Succession
    {
        /// <summary>What a friend takes off his price for the man he played with, and what somebody who can't stand him puts on, at most.</summary>
        private const double Friend = 0.16, Enemy = 0.2;
        private const double YoungEnough = 24;

        // ---- He used to play here ----

        private static League Renamed(League league, string from, string to) => LeagueFile.Parse(LeagueFile.ToJson(league).Replace($"\"{from}\"", $"\"{to}\""));

        /// <summary>He's in the books like anybody else who has stopped, and the league has no career in it any more.</summary>
        private static League Retired(League league, out CareerPast past)
        {
            var c = league.Career ?? throw new InvalidOperationException("This league has no career in it");
            if (c.Ended == null) throw new InvalidOperationException("It isn't over yet");
            var me = Careers.Me(league);
            var id = $"you-{Js.Text((league.Before?.Count ?? 0) + 1)}";
            var people = new JsMap<double>();
            foreach (var k in c.Life?.People.Keys() ?? new List<string>())
                if (league.Players.Has(k) && Math.Abs(c.Life!.People[k]) >= 10) people[k] = c.Life.People[k];
            past = new CareerPast { PlayerId = id, Name = Signings.Name(me), Number = c.Number, Pos = me.Pos, End = c.Ended, People = people };
            var from = me.TeamId is { Length: > 0 } at ? league.Teams[at] : null;
            (me.Extension, me.Injury, me.Farm) = (null, null, null);
            Offseason.Retire(league, me);
            league.Offseason?.Expiring.Remove(me.Id);
            league.SkaterStats.Remove(me.Id);
            league.PlayoffSkaterStats.Remove(me.Id);
            league.Career = null;
            if (from != null) Farm.Balance(league, from);
            (league.Before ??= new List<CareerPast>()).Add(past);
            var renamed = Renamed(league, Careers.PlayerId, id);
            past = renamed.Before![renamed.Before.Count - 1];
            return renamed;
        }

        // ---- The general manager's chair ----

        /// <summary>Three teams that would have him, for reasons of their own.</summary>
        public static List<GmChair> Chairs(League league)
        {
            var c = league.Career!;
            var end = c.Ended!;
            var table = Standings.Of(league).Select(r => r.TeamId).ToList();
            var rng = new Rng(Rng.DeriveSeed(league.Seed, "career-chairs"));
            var chairs = new List<GmChair>();
            void Would(string? id, string pitch)
            {
                if (id != null && league.Teams.TryGet(id, out var t) && chairs.All(x => x.Team.Id != id) && t.Controller.Kind == "ai") chairs.Add(new GmChair { Team = new TeamInfo(t), Pitch = pitch });
            }
            if (c.Life == null || Life.Regard(c.Life, "gm") > -30 || end.Raised != null)
                Would(end.Raised ?? end.TeamId, end.Raised != null ? "Your number's up there already. They'd forgive you a year. Perhaps two." : "You know where the light switches are. They asked before you'd cleaned out your stall.");
            Would(Ending.LongestWith(league), "You were there longer than anywhere. The woman at the front desk asked them to ask you.");
            Would(table.AsEnumerable().Reverse().FirstOrDefault(id => chairs.All(x => x.Team.Id != id)), "Nobody else wants it. You can do whatever you like, and nobody will be watching.");
            Would(table.Skip(6).Take(14).Where(id => chairs.All(x => x.Team.Id != id)).OrderBy(_ => rng.Next()).FirstOrDefault(), "They've had three general managers in five years. They say that this time it's different.");
            return chairs.Take(3).ToList();
        }

        /// <summary>The league as one he manages a team in.</summary>
        public static League Sit(League league, string teamId, string manager)
        {
            var after = Retired(league, out var past);
            past.Chair = teamId;
            after.Settings.Advance = new AdvanceMode { Mode = "commissioner" };
            after.Settings.TradeReview = null;
            var team = after.Teams[teamId];
            team.Controller = new TeamController { Kind = "human", UserId = manager };
            team.AutoLines = true;
            after.Name = SaveFolder.CleanName($"{past.Name}, {team.City}");
            News.Add(after, "milestone", $"{past.Name} is the new general manager in {team.City}{(past.End.Raised == teamId ? ", where his number hangs over the ice" : "")}", new List<string> { teamId }, new List<string>());
            LeagueYear.Ensure(after);
            return after;
        }

        /// <summary>What a player thinks of a team because of who manages it now, if they ever played together.</summary>
        internal static (string Why, double Effect)? Feels(League league, Team team, Player p)
        {
            if (team.Controller.Kind != "human" || league.Before?.FindLast(b => b.Chair == team.Id) is not { } past || past.People.Or(p.Id, 0) is not (>= 10 or <= -10)) return null;
            var by = past.People[p.Id] / 100;
            return by > 0 ? (by >= 0.45 ? "You were one of his people" : "Played with you, and would again", by * Friend) : (by <= -0.45 ? "Hasn't forgiven you" : "Played with you, and remembers", by * Enemy);
        }

        // ---- The next one ----

        /// <summary>What there is to leave to somebody.</summary>
        public static List<Bequest> Leaves(League league)
        {
            var c = league.Career!;
            var last = Careers.Me(league).LastName;
            var all = new List<Bequest> { new Bequest { Id = "stick", Name = "The stick", Text = "One named skill in reach of a socket, without a road to it." } };
            // (What he was known for: the named skill he took last is the one he'd got good enough for.)
            var skills = c.Taken.Select(SkillWeb.Find).Where(n => n is { Kind: "skill", Works: true, Match: not null }).Reverse().Take(2);
            all.AddRange(skills.Select(n => new Bequest { Id = "skill:" + n!.Id, Name = n.Name, Text = $"The way {last} did it. He shows you himself, on a pond." }));
            if (c.Marks?.FindLast(m => m.Id == "grudge" && m.Team != null && league.Teams.Has(m.Team)) is { } grudge)
                all.Add(new Bequest { Id = "grudge:" + grudge.Team, Name = $"The grudge against {league.Teams[grudge.Team!].City}", Text = "You weren't even born. You feel it anyway." });
            return all;
        }

        /// <summary>Young ones he knew who could be the next: the kid who lived in his basement.</summary>
        public static List<Player> Kids(League league) => (league.Career!.Life?.Known ?? new List<CareerKnown>()).Where(k => k.As is "kid" or "friend").OrderBy(k => k.As == "kid" ? 0 : 1)
            .Select(k => league.Players.TryGet(k.Id, out var p) ? p : null).Where(p => p is { Skater: not null, TeamId: { Length: > 0 } } && Ratings.Age(p, league.Season) <= YoungEnough).Take(3).ToList()!;

        /// <summary>The same league at its next opening night, with somebody else in it to play.</summary>
        /// <param name="leave">One of <see cref="Leaves"/>.</param>
        /// <param name="kid">Not somebody new but this one, as he is.</param>
        public static League Next(League league, NewCareer o, string leave, string? kid, double now)
        {
            if (Leaves(league).All(b => b.Id != leave)) throw new InvalidOperationException("Choose what he leaves you");
            if (kid != null && Kids(league).All(p => p.Id != kid)) throw new InvalidOperationException("He isn't here any more");
            var taken = (league.Before ?? new List<CareerPast>()).Select(b => (b.End, b.Number)).Append((league.Career!.Ended!, league.Career.Number)).ToList();
            if (o.TeamId != null && taken.Any(t => t.Item1.Raised == o.TeamId && t.Item2 == Math.Floor(o.Number))) throw new InvalidOperationException("That number is in the rafters there");

            var lodger = kid != null && league.Career.Life!.Known!.Any(k => k.Id == kid && k.As == "kid");
            var after = Retired(league, out var past);
            after.Seed = Rng.DeriveSeed(after.Seed, $"next:{Js.Text(after.Before!.Count)}");
            while (after.Phase != "regular-season" || after.Schedule.Any(g => g.Result != null))
                if (after.Phase == "offseason") Offseason.Step(after, true, now);
                else LeagueYear.ToEndOfSeason(after);
            if (kid != null && (!after.Players.TryGet(kid, out var grown) || string.IsNullOrEmpty(grown.TeamId))) throw new InvalidOperationException("He stopped, that summer. Somebody else, then");
            after.Name = SaveFolder.CleanName(kid != null ? Signings.Name(after.Players[kid]) : $"{o.FirstName} {o.LastName}");
            if (kid != null) after = As(after, kid, o, lodger ? "You've lived in his basement, and eaten his cereal, and now it's you they're looking at." : "You had the stall next to his, and now it's you they're looking at.");
            else Careers.Begin(after, o);

            var (c, life) = (after.Career!, Life.Of(after));
            // (They'd never give him that one, so somebody has chosen another for him.)
            for (var i = 0; i < 98 && after.Before!.Any(b => b.End.Raised == c.TeamId && b.Number == c.Number); i++) c.Number = c.Number % 98 + 1;
            life.Facts["next-one"] = after.Before!.Count;
            life.Names["last-one"] = past.Name.Substring(past.Name.LastIndexOf(' ') + 1);
            // Whoever liked him has heard about you.
            foreach (var id in past.People.Keys()) if (after.Players.Has(id)) Life.Regard(life, id, past.People[id] >= 40 ? 12 : past.People[id] <= -30 ? -8 : 0);
            var what = leave.Split(':');
            switch (what[0])
            {
                case "stick": Marks.Give(after, "stick", past.PlayerId); break;
                case "grudge": Marks.Give(after, "grudge", team: what[1]); break;
                case "skill": (life.Taught ??= new List<CareerLesson>()).Add(new CareerLesson { Skill = what[1], Who = past.PlayerId, Name = life.Names["last-one"], Season = after.Season }); break;
            }
            return after;
        }

        /// <summary>Somebody who's in the league already: his body, his contract and his team, and from now on he's played.</summary>
        private static League As(League league, string kid, NewCareer o, string said)
        {
            league = Renamed(league, kid, Careers.PlayerId);
            var me = league.Players[Careers.PlayerId];
            var team = league.Teams[me.TeamId!];
            var up = me.Farm != true;
            me.Farm = null;
            league.Career = new Career
            {
                PlayerId = me.Id, Opening = "rink-rat", Way = me.Draft == null ? "undrafted" : me.Draft.Round == 1 ? "top" : "late", Number = Math.Floor(o.Number), Level = o.Level, Minutes = o.Minutes, Stage = up ? "season" : "camp",
                Extra = Careers.StartPoints + 3 * Math.Max(0, Ratings.Age(me, league.Season) - 19), Back = Careers.BackEach, Taken = new List<string> { SkillWeb.StartsFor(me.Archetype)[0].Id }, Trust = up ? 55 : 40, TeamId = team.Id,
                Line = up ? "" : me.Pos == "D" ? "P3" : "L3",
            };
            Openings.Begin(league);
            Farm.Balance(league, team);
            Careers.Tell(league, $"You're {Signings.Name(me)}. {said}");
            return league;
        }
    }
}
