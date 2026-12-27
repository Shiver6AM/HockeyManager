#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Game.Gm;
using HockeyGM.Match.Career;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>
    /// Getting old, stopping, and what's after it (stage 7 of docs/pro-career-plan.md): the page a career ends on, with the film of it all, the life he
    /// didn't choose, a team to manage and somebody else to play. And becoming another kind of player while there's still time.
    /// </summary>
    public sealed partial class CareerView
    {
        /// <summary>Keeps a league that came out of this one: a team to manage (true), or somebody else's career. It takes a moment.</summary>
        public Func<HockeyGM.Season.League, bool, Task<LocalLeague>>? Found;
        /// <summary>Out of this career and into that one.</summary>
        public Action<LocalLeague, bool>? Into;

        /// <summary>What a second press is waited for on.</summary>
        private string _twice = "";
        private NewCareer? _next;
        private string? _leaves, _kid, _turnTo, _turnPos;
        private List<(TextField In, Action<string> Set)> _written = new List<(TextField, Action<string>)>();
        /// <summary>How far the other life has got, 0 to 1, while it's played.</summary>
        private float? _otherAt;
        private bool _closed;

        /// <summary>Something there's no way back from: it asks once more.</summary>
        private Button Sure(VisualElement into, string words, string again, string id, Action act, string classes = "solid quiet career-play")
        {
            var b = into.Press(_twice == id ? again : words, () =>
            {
                if (_twice != id)
                {
                    _twice = id;
                    Draw();
                    return;
                }
                _twice = "";
                act();
            }, classes + (_twice == id ? " spend" : ""));
            b.name = id;
            return b;
        }

        // ------------------------------------------------------------------ while he's still playing

        /// <summary>In the summer: stop here, or be somebody else from now on.</summary>
        private void Summer(VisualElement into, CareerPage d)
        {
            if (d.Types.Length > 0) into.Press("Become another kind of player", () => Go(Page.Turn), "solid quiet career-play spaced").name = "turn";
            if (d.CanStop) Sure(into, "That was the last one", "Press again, and it's over", "stop", () => Do(Stop(d.Next == "review")), "solid quiet career-play spaced");
        }

        /// <summary>(Before the books are closed on the season there's one more step to it.)</summary>
        private async Task Stop(bool review)
        {
            await League.StopPlaying();
            if (review) await League.CareerOn();
        }

        /// <summary>In the winter: tell them that it's the last one.</summary>
        private void Telling(VisualElement into, CareerPage d)
        {
            if (!d.CanTell) return;
            Head(into, "How long");
            into.Text("You can tell them that this one is the last. Every building says goodbye, and nobody will trade for you.", "career-clock");
            Sure(into, "Say this is the last one", "Press again to say it", "tell", () => Do(League.TellThem()));
        }

        private void DrawTurn(CareerPage d)
        {
            if (d.Types.Length == 0)
            {
                Home();
                return;
            }
            var c = Sheet(1, "talks");
            _head.Text("Become somebody else", "scene-title");
            c[0].Text("Every point on the web comes back, and you begin again at another kind of player's start. About half of what you were good at stays. It takes a season to learn, and you'll be worse before you're better.", "home-words");
            string[] Of(string pos) => pos == "D" ? HockeyGM.Season.Careers.DefenseTypes : HockeyGM.Season.Careers.ForwardTypes;
            var pos = _turnPos != null && d.Positions.Contains(_turnPos) ? _turnPos : d.Me.Pos;
            // (What he can't be isn't there: his own kind, unless he changes what he plays as well.)
            var kinds = Of(pos).Where(t => d.Types.Contains(t) || t == d.Me.Archetype && pos != d.Me.Pos).ToList();
            if (kinds.Count == 0) kinds = d.Types.ToList();
            var kind = _turnTo != null && kinds.Contains(_turnTo) ? _turnTo : kinds[0];
            (_turnPos, _turnTo) = (pos, kind);
            if (d.Positions.Length > 1)
                c[0].Pick("Position", d.Positions.Select(p => Words.First(Words.Position(p))).ToList(), Math.Max(0, Array.IndexOf(d.Positions, pos)), i =>
                {
                    (_turnPos, _turnTo, _twice) = (d.Positions[i], null, "");
                    Draw();
                });
            c[0].Pick("Kind of player", kinds, kinds.IndexOf(kind), i =>
            {
                (_turnTo, _twice) = (kinds[i], "");
                Draw();
            });
            c[0].Text(CareersScreen.About(kind), "dim wrap note under-pick");
            Sure(c[0], $"Come back as {("aeiou".Contains(char.ToLowerInvariant(kind[0])) ? "an" : "a")} {kind.ToLowerInvariant()}", "Press again to begin", "become", () => Do(League.BecomeSomebodyElse(pos, kind), Home), "solid tall first career-play");
            c[0].Press("Stay who you are", Home, "solid quiet career-play");
        }

        // ------------------------------------------------------------------ it's over

        private void DrawOver(CareerPage d)
        {
            if (d.Career.Ended is not { } end) return;
            var c = Sheet(2);
            Who(_head, d);
            var from = d.Spent.Count > 0 ? d.Spent.Min(t => t.From) : end.Season;
            c[0].Text($"{Words.N(from)} – {Words.N(end.Season + 1)}", "home-date");
            c[0].Text(end.How switch { "head" => "The doctor wouldn't sign", "cut" => "They let you go, and nobody else rang", _ => "You stopped when you wanted to" }, "home-big");
            if (end.Hall == true) c[0].Text("You're in the Hall of Fame.", "career-says");
            if (end.Raised != null && d.Teams.TryGetValue(end.Raised, out var home)) c[0].Text($"Number {Number(d)} hangs over the ice in {home.City}. Nobody there will ever wear it again.", "career-says");

            ReadReel();
            var film = OfItAll();
            if (film.Count > 0) c[0].Press($"The film of it all: {Words.Some(film.Count, "clip")}", () => Watch(film), "solid tall career-play first").name = "film of it all";
            var again = c[0].Box("career-pair");
            again.Press("The last skate", () => Again("skate"), "solid quiet" + (film.Count == 0 ? " first" : "")).name = "last skate";
            if (end.Raised != null) again.Press("The night it went up", () => Again("banner"), "solid quiet").name = "banner";

            c[0].Said("Seasons", Words.N(end.Seasons));
            c[0].Said("Games", Words.N(end.Gp));
            c[0].Said("Goals and assists", $"{Words.N(end.G)} and {Words.N(end.A)}");
            c[0].Said("Points", Words.N(end.G + end.A));
            c[0].Said("The Cup", end.Cups == 0 ? "Never" : end.Cups == 1 ? "Once" : end.Cups == 2 ? "Twice" : $"{Words.N(end.Cups)} times", end.Cups > 0 ? "up" : "");
            Taped(c[0], d);
            if (d.Spent.Count > 0)
            {
                Head(c[0], "Where you were");
                foreach (var (team, first, last, gp, g, a) in d.Spent)
                {
                    var row = c[0].Box("line over-team");
                    row.Logo(team.Abbr, team.Colors, "crest-row");
                    row.Text(team.City, "line-name");
                    row.Text($"{Words.N(first)}–{Words.N(last + 1)}", "voter-leans");
                    row.Text($"{Words.Some(gp, "game")}, {Words.Some(g + a, "point")}", "line-end");
                }
            }

            Head(c[1], "What comes after", true);
            var two = c[1].Box("career-pair");
            if (Found != null && d.Chairs.Count > 0) two.Press("Run a team", () => Go(Page.Chair), "solid").name = "chair";
            if (Found != null) two.Press("The next one", () => Go(Page.Next), "solid").name = "next one";
            c[1].Text("Both begin in a copy of this league. What you did here stays as it is.", "career-clock");
            if (end.Other is { } other)
            {
                Head(c[1], "The life you didn't choose");
                var where = d.Teams.TryGetValue(other.TeamId, out var t) ? t.City : other.TeamId;
                c[1].Text($"Summer {Words.N(other.Season + 1)}. {where} wanted you as well, and you said yes.", "career-clock");
                foreach (var line in other.Lines) c[1].Text(line, "career-story");
            }
            else if (League.HasOther)
            {
                c[1].Press("See the life you didn't choose", SeeOther, "solid quiet career-play spaced").name = "other life";
                c[1].Text("Somebody else wanted you once. It's played out from the day you signed, and it takes a minute.", "career-clock");
            }
            if (end.Fates.Count > 0)
            {
                Head(c[1], "What became of them");
                foreach (var f in end.Fates)
                {
                    var box = c[1].Box("friend");
                    box.Text(f.Name, "friend-name");
                    box.Text(f.Was, "career-clock");
                    box.Text(f.Text, "career-owed");
                }
            }
            Numbers(c[1], d);
            if (Around != null) c[1].Press("Around the league", Around, "solid quiet career-play spaced").name = "around";
        }

        private void Again(string kind)
        {
            if (Data is { } d && Moments.Again(d, kind) is { } m) Show(m);
        }

        /// <summary>The best of every year, and never more than anybody would sit through. (The newest first, as the reel is.)</summary>
        private List<(string File, ClipInfo Info)> OfItAll()
        {
            var his = _reel.Where(x => !Reel.IsTheCoachs(x.Info.Kind)).ToList();
            var best = his.GroupBy(x => x.Info.Season).SelectMany(y => y.OrderByDescending(x => x.Info.Worth).Take(1)).OrderByDescending(x => x.Info.Worth).Take(12).Select(x => x.File).ToList();
            // (The first of them all and the last are in it whatever they were.)
            foreach (var x in his.Skip(1).Any() ? new[] { his[0], his[his.Count - 1] } : Array.Empty<(string File, ClipInfo Info)>()) if (!best.Contains(x.File)) best.Add(x.File);
            // Short careers have room for more of the same year.
            foreach (var x in his.OrderByDescending(x => x.Info.Worth)) if (best.Count < 8 && !best.Contains(x.File)) best.Add(x.File);
            return his.Where(x => best.Contains(x.File)).ToList();
        }

        private void SeeOther()
        {
            _otherAt = 0;
            Do(Watched(League.SeeOther(x =>
            {
                _otherAt = (float)x;
                return !_closed;
            })));
        }

        private async Task Watched(Task other)
        {
            try
            {
                await other;
            }
            finally
            {
                _otherAt = null;
            }
        }

        // ------------------------------------------------------------------ a team of his own

        private void DrawChair(CareerPage d)
        {
            var c = Sheet(1, "talks");
            _head.Text("Run a team", "scene-title");
            c[0].Text("The same league, the same summer, and you on the other side of the table. Whoever loved playing with you signs for less, and whoever didn't wants more. They haven't forgotten.", "home-words");
            foreach (var chair in d.Chairs)
            {
                var box = c[0].Box("deal");
                var row = box.Box("deal-row");
                row.Logo(chair.Team.Abbr, chair.Team.Colors, "crest-next");
                var words = row.Box("career-who");
                words.Text($"{chair.Team.City} {chair.Team.Name}", "career-offer-team");
                words.Text(chair.Pitch, "career-says");
                box.Box("deal-acts").Press("Take it", () => Follow(League.TakeChair(chair.Team.Id), true), "view deal-sign" + (chair == d.Chairs[0] ? " first" : "")).name = $"take {chair.Team.Id}";
            }
            c[0].Press("Not now", Home, "solid quiet career-play apart");
        }

        private void Follow(Task<HockeyGM.Season.League> made, bool chair)
        {
            if (Found == null) return;
            Say(chair ? "They're putting your name on the door…" : "A summer goes by…");
            var kept = Keep(made, chair);
            Do(kept, () => Into?.Invoke(kept.Result, chair));
        }

        private async Task<LocalLeague> Keep(Task<HockeyGM.Season.League> made, bool chair) => await Found!(await made, chair);

        // ------------------------------------------------------------------ the next one

        private void DrawNext(CareerPage d)
        {
            var c = Sheet(1, "talks next-one");
            _head.Text("The next one", "scene-title");
            c[0].Text($"The same league, one summer on. {d.Me.LastName} is somebody who used to play in it. He leaves you one thing.", "home-words");
            _next ??= new NewCareer { Seed = unchecked((uint)Guid.NewGuid().GetHashCode()), Level = d.Career.Level, Minutes = d.Career.Minutes, Number = UnityEngine.Random.Range(40, 97) };
            var o = _next;
            _leaves = d.Leaves.Any(b => b.Id == _leaves) ? _leaves : d.Leaves[0].Id;
            if (d.Kids.All(k => k.Id != _kid)) _kid = null;
            void Keep() => _written.ForEach(w => w.Set(w.In.value));

            Label what = null!;
            c[0].Pick("He leaves you", d.Leaves.Select(b => b.Name).ToList(), d.Leaves.FindIndex(b => b.Id == _leaves), i =>
            {
                _leaves = d.Leaves[i].Id;
                what.text = d.Leaves[i].Text;
            });
            what = c[0].Text(d.Leaves.First(b => b.Id == _leaves).Text, "dim wrap note under-pick");
            if (d.Kids.Count > 0)
            {
                c[0].Pick("Who you are", new[] { "Somebody new" }.Concat(d.Kids.Select(k => $"{k.FirstName} {k.LastName}")).ToList(), d.Kids.FindIndex(k => k.Id == _kid) + 1, i =>
                {
                    Keep();
                    _kid = i == 0 ? null : d.Kids[i - 1].Id;
                    Draw();
                });
                if (_kid != null && d.Kids.First(k => k.Id == _kid) is { } kid)
                    c[0].Text($"{Position(kid)}, {Words.N(d.Year - kid.BirthYear)}, {kid.Archetype.ToLowerInvariant()}. {(d.Career.Life?.Known?.Any(k => k.Id == kid.Id && k.As == "kid") == true ? $"He lived in {d.Me.LastName}'s basement." : $"He had {d.Me.LastName}'s back once.")} He's in the league already: his team, his contract, his body.", "dim wrap note under-pick");
            }
            _written = _kid == null ? CareersScreen.Fields(c[0], o) : CareersScreen.Rest(c[0], o);
            c[0].Press("Begin", () =>
            {
                Keep();
                if (_kid == null && o.LastName.Trim() == "")
                {
                    Say("He needs a last name");
                    return;
                }
                Follow(League.NextOne(o, _leaves!, _kid), false);
            }, "solid tall career-play apart").name = "begin";
            c[0].Press("Not now", Home, "solid quiet career-play");
        }
    }
}
