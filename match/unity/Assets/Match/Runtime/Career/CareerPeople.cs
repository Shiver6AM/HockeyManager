#nullable enable
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Game.Gm;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>His people: the five and what they want, the man drafted beside him, and the room when it votes.</summary>
    public sealed partial class CareerView
    {
        private void DrawPeople(CareerPage d)
        {
            if (d.Career.Life is not { } life) return;
            var c = Sheet(2);
            _head.Text("Your people", "scene-title");

            if (d.Friends.Count == 0) c[0].Text("Nobody yet. Give somebody your evenings, play beside him, and he may have your back one day. There's room for five.", "home-words");
            foreach (var f in d.Friends)
            {
                var words = c[0].Box("friend");
                var row = words.Box("owed-row");
                row.Text($"{f.Man.FirstName} {f.Man.LastName}, {f.Man.Pos}", "friend-name");
                row.Tag(Ratings.Overall(f.Man));
                if (f.Man.TeamId != d.Career.TeamId) words.Text($"Plays for {f.Team} now", "career-clock");
                words.Text(f.Wants == "" ? "He wants something. He hasn't said what" : f.Wants, "career-owed");
                if (d.Behind?.Id == f.Man.Id) words.Text("Has your back on the ice", "career-clock");
                if (f.Teaches != null && f.Man.TeamId == d.Career.TeamId) words.Text($"Could teach you: {f.Teaches}", "career-clock");
                Bar(words, f.Regard / 100, "hot-" + Warm(f.Regard));
            }
            if (d.Friends.Count is > 0 and < Season.People.Most) c[0].Text($"Room for {Words.N(Season.People.Most - d.Friends.Count)} more.", "career-clock");
            if (life.Lesson is { } lesson) c[0].Said($"{lesson.Name} is teaching you {SkillWeb.Find(lesson.Skill)?.Name}", $"{Words.Some(lesson.Left, "game")} to go");
            foreach (var t in life.Taught ?? new List<CareerLesson>()) c[0].Said($"{t.Name} taught you", SkillWeb.Find(t.Skill)?.Name ?? "", "up");
            c[0].Press(life.Plan == "mate" ? $"Your evenings: {Evening(d)}" : "Give somebody your evenings", () => Go(Page.Life), "solid quiet career-play" + (d.Friends.Count == 0 ? " first" : "")).name = "evenings";

            if (d.Rival is { } r)
            {
                Head(c[1], "The man for your job", true);
                Man(c[1], r, Life.Regard(life, r.Id));
            }
            var others = d.People.Where(p => p.Man.Id != d.Rival?.Id && d.Friends.All(f => f.Man.Id != p.Man.Id)).ToList();
            if (others.Count > 0)
            {
                Head(c[1], "The room", d.Rival == null);
                foreach (var (man, regard) in others) Man(c[1], man, regard);
            }
            if (d.Beside is { } b)
            {
                Head(c[1], "Drafted beside you");
                Man(c[1], b, Life.Regard(life, b.Id));
                var ahead = d.IHave - d.BesideHas;
                c[1].Said("Points, you and him", $"{Words.N(d.IHave)} and {Words.N(d.BesideHas)}", ahead > 0 ? "up" : ahead < 0 ? "down" : "");
            }
            Head(c[1], "The others");
            if (life.Letter == "C") c[1].Said("The C", "Yours", "up");
            else if (d.Captain is { } captain) c[1].Said("The C", captain.LastName + (life.Letter == "A" ? ". You've got an A" : ""));
            if (life.Facts.Or("home", 0) > 0) c[1].Said($"{life.Names.Or("home", "")}, at home", Thinks(Life.Regard(life, "home")), "hot-" + Warm(Life.Regard(life, "home")));
            foreach (var (id, what) in new[] { ("gm", "general manager"), ("trainer", "trainer"), ("press", "the paper") }) c[1].Said($"{life.Names.Or(id, "")}, {what}", Thinks(Life.Regard(life, id)), "hot-" + Warm(Life.Regard(life, id)));
        }

        // ------------------------------------------------------------------ the room votes

        private void DrawVote(CareerPage d)
        {
            if (d.Career.Life?.Vote is not { } vote || d.VoteOn == null)
            {
                Home();
                return;
            }
            var c = Sheet(1, "talks");
            _head.Text("The room votes", "scene-title");
            var top = c[0].Box("talks-top");
            top.Text(d.VoteOn + ".", "talks-said");
            top.Text(vote.Days <= 1 ? "Tomorrow" : $"In {Words.Some(vote.Days, "day")}", "talks-day");
            var left = Season.People.Talks - vote.Talked.Keys().Count();
            c[0].Text($"You're {(vote.Side > 0 ? "for" : "against")} it. {(left > 0 ? $"You can talk to {Words.N(left)} {(left == 1 ? "man" : "men")} before it. Every one of them listens to one thing, and you know what it is if you know him: it's lit up." : "You've talked to four of them. The rest is up to them.")}", "home-words");
            foreach (var (man, leans, works, said) in d.Voters)
            {
                var row = c[0].Box("voter");
                row.Text($"{man.LastName}, {man.Pos}", "line-name");
                row.Text(leans is not { } l ? "You don't know" : l * vote.Side > 40 ? "With you" : l * vote.Side > 0 ? "Leans your way" : l * vote.Side > -40 ? "Leans the other way" : "Against you", "voter-leans " + (leans is not { } x ? "unknown" : x * vote.Side > 40 ? "hot-5" : x * vote.Side > 0 ? "hot-4" : x * vote.Side > -40 ? "hot-2" : "hot-1"));
                var acts = row.Box("voter-acts");
                if (said != null) acts.Text($"You talked about {Votes.Ways.First(w => w.Id == said).Name.ToLowerInvariant()}", "career-clock");
                else if (left > 0)
                    foreach (var (id, name, _) in Votes.Ways) acts.Press(name, () => Do(League.TalkRound(man.Id, id)), "view" + (works == id ? " on" : "")).name = $"{id} {man.Id}";
            }
        }

        /// <summary>On the home page, while there's a vote coming.</summary>
        private void Voting(VisualElement into, CareerPage d)
        {
            if (d.VoteOn == null || d.Career.Life?.Vote is not { } vote) return;
            Head(into, "The room votes");
            into.Said(d.VoteOn, vote.Days <= 1 ? "Tomorrow" : $"In {Words.Some(vote.Days, "day")}");
            into.Press("Talk to them", () => Go(Page.Vote), "solid career-play").name = "vote";
        }

        // ------------------------------------------------------------------ one phone call

        /// <summary>Before something big there's time for one call.</summary>
        private void Calls(VisualElement into, ScenePage s)
        {
            if (s.Rang != null)
            {
                into.Text(s.Rang, "scene-who");
                into.Text($"“{s.Said}”", "scene-line");
                return;
            }
            if (s.Calls.Count == 0) return;
            var row = into.Box("web-spots ringing");
            row.Text("There's time to ring somebody", "ringing-head");
            foreach (var (id, name, what) in s.Calls)
            {
                var b = row.Press(name, () => Do(League.RingFirst(id)), "view");
                b.name = "ring " + id;
                b.tooltip = what;
            }
        }
    }
}
