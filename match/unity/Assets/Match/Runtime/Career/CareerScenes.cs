#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Game.Gm;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;
using Life = HockeyGM.Season.Life;

namespace HockeyGM.Game.Pro
{
    /// <summary>
    /// The career off the ice: somebody wants an answer, what came of it, and who he's turning into (season/core/Careers/Scenes.cs and Life.cs).
    /// An answer shows what he's agreeing to and what it takes out of him, and never how they'll take it.
    /// </summary>
    public sealed partial class CareerView
    {
        /// <summary>What he has just answered, until he's read what came of it.</summary>
        private CareerChoice? _after;
        /// <summary>How things stood before he did.</summary>
        private CareerPage? _before;

        // ------------------------------------------------------------------ somebody wants an answer

        private static string Place(string kind) => kind switch
        {
            "tape" => "In the video room", "bench" => "On the ice", "office" => "In the office", "phone" => "On the phone", "scrum" => "Reporters", "road" => "On the road", "home" => "Away from the rink", _ => "In the room",
        };

        private void DrawScene(CareerPage d)
        {
            var c = Sheet(1, "career-scene");
            if (_after is { } was)
            {
                _head.Text(was.Title, "scene-title");
                c[0].Text(Quotes(was.Answer), "scene-said");
                c[0].Text(Quotes(was.After), "scene-text");
                if (_before != null) Changed(c[0].Box("scene-changed"), _before, d);
                c[0].Press("On", () =>
                {
                    (_after, _before) = (null, null);
                    Home();
                }, "solid tall first career-play scene-on").name = "on";
                return;
            }
            if (d.Scene is not { } s) return;
            if (s.With is { } man) Portrait(_head.Box("career-face"), man);
            var words = _head.Box("career-who");
            words.Text(Place(s.Kind), "career-first");
            words.Text(s.Title, "scene-title");
            c[0].Text(s.Where, "scene-text soft");
            foreach (var (who, text) in s.Lines)
            {
                if (who != null) c[0].Text(who, "scene-who");
                c[0].Text(who == null ? Quotes(text) : $"“{text}”", who == null ? "scene-text" : "scene-line");
            }
            var answers = c[0].Box("scene-answers");
            var first = true;
            for (var i = 0; i < s.Answers.Count; i++)
            {
                var (a, k) = (s.Answers[i], i);
                if (a.Text == "") continue;
                var b = answers.Press("", () => Answer(k), "scene-answer" + (first && !a.Cannot ? " first" : ""));
                b.name = $"answer {k}";
                var said = b.Box("scene-answer-words");
                said.Text(Quotes(a.Text), "scene-answer-text");
                if (a.Terms != "") said.Text(a.Terms, "scene-terms");
                if (a.Against) said.Text("It isn't like you", "scene-terms against");
                if (a.Nerve > 0) b.Text(a.Cannot ? $"Takes {Words.N(a.Nerve)} nerve. You have {Words.N(Math.Floor(d.Career.Life!.Nerve))}" : $"{Words.N(a.Nerve)} nerve", "scene-cost" + (a.Cannot ? " cannot" : ""));
                b.SetEnabled(!a.Cannot);
                if (!a.Cannot) first = false;
            }
            if (s.Answers.Any(a => a.Nerve > 0)) Nerve(c[0].Box("scene-nerve"), d.Career.Life!);
        }

        private void Answer(int k)
        {
            var (was, said) = (Data, League.AnswerScene(k));
            Do(said, () => (_after, _before) = (said.Result, was));
        }

        /// <summary>Quotation marks as they're printed.</summary>
        private static string Quotes(string text)
        {
            var s = new System.Text.StringBuilder(text);
            var open = false;
            for (var i = 0; i < s.Length; i++)
                if (s[i] == '"') s[i] = (open = !open) ? '“' : '”';
            return s.ToString();
        }

        /// <summary>What's different now that he has said it: his word, his place, what he can do, what's coming, and who minds.</summary>
        private static void Changed(VisualElement into, CareerPage was, CareerPage now)
        {
            if (was.Career.Life is not { } a || now.Career.Life is not { } b) return;
            foreach (var p in b.Promises.Where(p => !a.Promises.Any(x => x.Kind == p.Kind && x.To == p.To && x.Scene == p.Scene && x.Played <= p.Played))) into.Said("You gave your word", $"{p.Text}, {Words.N(p.Need)} of {Words.Some(p.Games, "game")}");
            string Key(CareerEffect e) => $"{e.Kind} {e.Who} {e.Key} {e.Text}";
            var had = new HashSet<string>(a.Effects.Select(Key));
            foreach (var e in b.Effects.Where(e => !had.Contains(Key(e)))) into.Said(Whose(now, e) + e.Text, $"{Does(e)}, {Words.Some(e.Games, "game")}", Good(e));
            foreach (var x in b.Clocks)
            {
                var before = a.Clocks.Find(y => y.Id == x.Id)?.At ?? 0;
                if (Math.Abs(x.At - before) >= 0.5) into.Said(x.Name, x.At > before ? before == 0 ? "It's coming" : "Closer" : "Further off", x.At > before ? "down" : "up");
            }
            foreach (var x in a.Clocks.Where(x => !b.Clocks.Any(y => y.Id == x.Id))) into.Said(x.Name, "Behind you", "up");
            var trust = now.Career.Trust - was.Career.Trust;
            if (Math.Abs(trust) >= 0.5) into.Said(now.Coach, Minds(trust * 2), trust > 0 ? "up" : "down");
            var men = now.Room.Select(p => (p.LastName, By: Life.Regard(b, p.Id) - Life.Regard(a, p.Id))).Where(p => Math.Abs(p.By) >= 1).ToList();
            if (men.Count > 8)
            {
                var all = men.Select(p => p.By).OrderBy(x => x).ElementAt(men.Count / 2);
                into.Said("The room", Minds(all * 1.5), all > 0 ? "up" : "down");
                men = men.Where(p => Math.Abs(p.By - all) >= 5).ToList();
            }
            foreach (var (name, by) in men) into.Said(name, Minds(by), by > 0 ? "up" : "down");
            foreach (var id in new[] { "gm", "trainer", "press" })
            {
                var by = Life.Regard(b, id) - Life.Regard(a, id);
                if (Math.Abs(by) >= 1) into.Said(b.Names.Or(id, ""), Minds(by), by > 0 ? "up" : "down");
            }
            if (was.Me.TeamId != now.Me.TeamId && now.Me.TeamId is { } team && now.Teams.TryGetValue(team, out var to)) into.Said("You're with", to.City);
            if (was.Me.Skater is { } r0 && now.Me.Skater is { } r1)
                for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++)
                    if (Math.Abs(r1[k] - r0[k]) >= 1) into.Said(Skills.GetValueOrDefault(k.ToString(), k.ToString()), Words.Signed(r1[k] - r0[k]), r1[k] > r0[k] ? "up" : "down");
            foreach (var (part, before) in now.Body.Zip(was.Body, (x, y) => (x, y.Worn)))
                if (Math.Abs(part.Worn - before) >= 1) into.Said(part.Name, part.Worn < before ? "Mended some" : "More worn", part.Worn < before ? "up" : "down");
            var put = now.Business.Saved - was.Business.Saved;
            if (Math.Abs(put) >= 5000) into.Said("Put away", $"{(put > 0 ? "+" : "")}{Words.Money(put)}", put > 0 ? "up" : "down");
            if (now.Me.Contract?.Salary != was.Me.Contract?.Salary && now.Me.Contract is { } paid) into.Said("Your contract", $"{Words.Money(paid.Salary)} a year");
            var nerve = b.Nerve - a.Nerve;
            if (Math.Abs(nerve) >= 1) into.Said("Nerve", $"{Words.Signed(Math.Round(nerve))}, to {Words.N(Math.Floor(b.Nerve))}", nerve > 0 ? "up" : "down");
        }

        private static string Minds(double by) => Math.Abs(by) >= 12 ? by > 0 ? "Thinks much more of you" : "Thinks much less of you" : by > 0 ? "Thinks more of you" : "Thinks less of you";
        private static string Whose(CareerPage d, CareerEffect e) => e.Who != null && e.Kind == "rating" ? (d.Room.FirstOrDefault(p => p.Id == e.Who)?.LastName ?? "A teammate") + ": " : "";
        private static string Good(CareerEffect e) => e.Kind is "rating" or "line" ? e.By > 0 ? "up" : "down" : "";
        private static string Does(CareerEffect e) => e.Kind switch
        {
            "rating" => $"{Skills.GetValueOrDefault(e.Key ?? "", e.Key ?? "")} {Words.Signed(e.By)}", "line" => e.By > 0 ? "Higher in the lineup" : "Lower in the lineup", "learn" => $"You learn {Words.N(e.By)}% more", "job" => "Asked of you every night", _ => "Together",
        };

        private static void Nerve(VisualElement into, CareerLife life)
        {
            into.Said("Nerve", $"{Words.N(Math.Floor(life.Nerve))} of 100", life.Nerve < 25 ? "down" : "");
            Bar(into, life.Nerve / 100, OfTrust(life.Nerve));
        }

        // ------------------------------------------------------------------ on the home page

        /// <summary>His word, and what's coming: they're counting, so he should see it.</summary>
        private static void Owed(VisualElement into, CareerPage d)
        {
            if (d.Career.Life is not { } life) return;
            if (life.Promises.Count > 0)
            {
                Head(into, "You gave your word");
                foreach (var p in life.Promises)
                {
                    var to = p.To == "coach" ? d.Coach : p.To == "gm" ? life.Names.Or("gm", "") : d.Room.FirstOrDefault(m => m.Id == p.To)?.LastName ?? "";
                    var left = p.Games - p.Played;
                    into.Text($"{to}: {p.Text}", "career-owed");
                    var row = into.Box("owed-row");
                    Pips(row, p.Done, p.Need, "hot-4");
                    row.Text($"{Words.N(p.Done)} of {Words.N(p.Need)}, {Words.Some(left, "game")} left", "line-end soft");
                }
            }
            if (life.Clocks.Count == 0) return;
            Head(into, "What's coming");
            foreach (var x in life.Clocks)
            {
                var row = into.Box("owed-row");
                row.Text(x.Name, "career-owed");
                Pips(row, Math.Floor(x.At), x.Of, x.At / x.Of >= 0.65 ? "hot-1" : "hot-2");
                into.Text(x.Text, "career-clock");
            }
        }

        private static void Pips(VisualElement into, double full, double of, string level)
        {
            var row = into.Box("pips");
            for (var i = 0; i < of; i++) row.Box("pip " + (i < full ? level : ""));
        }

        private void Self(VisualElement into, CareerPage d)
        {
            if (d.Career.Life is not { } life) return;
            Head(into, "Off the ice");
            Nerve(into, life);
            into.Said("Your evenings", Evening(d));
            into.Press("Who you are, and who's with you", () => Go(Page.Life), "solid quiet career-play").name = "life";
        }

        private static string Evening(CareerPage d)
        {
            var life = d.Career.Life!;
            return life.Plan switch
            {
                "mate" => d.Room.FirstOrDefault(p => p.Id == life.PlanWho)?.LastName ?? "A teammate",
                "clock" => life.Clocks.Find(x => x.Id == life.PlanWho)?.Name ?? "Dealing with it",
                _ => Life.Plans.FirstOrDefault(p => p.Id == life.Plan).Name ?? "Yours",
            };
        }

        // ------------------------------------------------------------------ off the ice

        private static readonly Dictionary<string, string> Skills = new Dictionary<string, string>
        {
            ["Skating"] = "Skating", ["Shooting"] = "Shooting", ["Passing"] = "Passing", ["Handling"] = "Handling", ["Checking"] = "Checking", ["OffIQ"] = "Reading the attack", ["DefIQ"] = "Reading the defence", ["Endurance"] = "Endurance",
        };

        /// <summary>The evening being chosen, while there's still somebody or something to choose for it.</summary>
        private string? _planning;

        private void DrawLife(CareerPage d)
        {
            if (d.Career.Life is not { } life) return;
            var c = Sheet(2);
            _head.Text("Off the ice", "scene-title");

            Head(c[0], "Your evenings this week", true);
            var on = _planning ?? life.Plan;
            foreach (var (id, name, text) in Life.Plans)
            {
                if (id == "clock" && life.Clocks.Count == 0) continue;
                var b = c[0].Press("", () => Evenings(id), "scene-answer evening" + (id == on ? " on first" : ""));
                b.name = "evening " + id;
                var words = b.Box("scene-answer-words");
                words.Text(name, "scene-answer-text");
                words.Text(text, "scene-terms");
                if (id != on) continue;
                if (id is not ("mate" or "clock")) continue;
                var whos = id == "mate" ? d.Room.Take(12).Select(p => (p.Id, p.LastName)) : life.Clocks.Select(x => (x.Id, x.Name));
                var list = c[0].Box("web-spots");
                foreach (var (who, called) in whos) list.Press(called, () => Evenings(id, who), "view" + (who == life.PlanWho && life.Plan == id ? " on" : "")).name = "with " + who;
            }

            Head(c[0], "Who you are");
            foreach (var (id, low, high) in Life.Natures)
            {
                var at = life.Nature.Or(id, 0);
                var row = c[0].Box("nature");
                row.Text(low, "nature-end" + (at <= -20 ? " is" : ""));
                var bar = row.Box("nature-bar");
                var dot = bar.Box("nature-dot");
                dot.style.left = Length.Percent(Mathf.Clamp((float)(at + 100) / 2, 0, 100));
                row.Text(high, "nature-end high" + (at >= 20 ? " is" : ""));
            }
            c[0].Text("What you do moves these. The further they've gone, the more nerve it takes to act against them.", "career-clock");
            Nerve(c[0].Box("scene-nerve"), life);

            Money(c[0], d);
            Bones(c[0], d);

            if (d.Rival is { } r)
            {
                Head(c[1], "The man for your job", true);
                Man(c[1], r, Life.Regard(life, r.Id));
            }
            if (d.People.Count > 0)
            {
                Head(c[1], "The room", d.Rival == null);
                foreach (var (man, regard) in d.People.Where(p => p.Man.Id != d.Rival?.Id)) Man(c[1], man, regard);
            }
            Head(c[1], "The others");
            foreach (var (id, what) in new[] { ("gm", "general manager"), ("trainer", "trainer"), ("press", "the paper") }) c[1].Said($"{life.Names.Or(id, "")}, {what}", Thinks(Life.Regard(life, id)), "hot-" + Warm(Life.Regard(life, id)));
            var rated = life.Effects.Where(e => e.By != 0).ToList();
            if (rated.Count > 0)
            {
                Head(c[1], "What's on you now");
                foreach (var e in rated)
                {
                    var row = c[1].Box("effect");
                    row.Text(Whose(d, e) + e.Text, "career-owed");
                    row.Text($"{Does(e)}, {Words.Some(e.Games, "game")}", "effect-does " + Good(e));
                }
            }
            if (life.Choices.Count > 0)
            {
                Head(c[1], "What you said");
                foreach (var x in life.Choices.AsEnumerable().Reverse().Take(5))
                {
                    c[1].Text(x.Title, "career-owed");
                    c[1].Text(Quotes(x.Answer), "career-clock");
                }
            }
            c[1].Said("Your word", life.Kept + life.Broken == 0 ? "Not given yet" : $"Kept {Words.N(life.Kept)}, broken {Words.N(life.Broken)}");
        }

        private void Evenings(string id, string? who = null)
        {
            if (who == null && id is ("mate" or "clock"))
            {
                _planning = id;
                Draw();
                return;
            }
            _planning = null;
            Do(League.PlanEvenings(id, who));
        }

        private static void Man(VisualElement into, Player p, double regard)
        {
            var row = into.Box("line");
            row.Text($"{p.FirstName} {p.LastName}, {p.Pos}", "line-name");
            row.Text(Thinks(regard), "line-end thinks hot-" + Warm(regard));
            row.Tag(Ratings.Overall(p));
        }

        private static int Warm(double regard) => regard >= Life.Close ? 5 : regard >= 15 ? 4 : regard > -15 ? 3 : regard > -40 ? 2 : 1;
        private static string Thinks(double regard) => Warm(regard) switch { 5 => "Has your back", 4 => "Likes you", 3 => "No feelings", 2 => "Cool on you", _ => "Can't stand you" };
    }
}
