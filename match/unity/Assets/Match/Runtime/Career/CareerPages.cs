#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Game.Gm;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>What's on each page of a career.</summary>
    public sealed partial class CareerView
    {
        /// <summary>A page down the right side of the room, in one or more columns.</summary>
        private VisualElement[] Sheet(int columns, string classes = "")
        {
            var page = _body.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "career-page " + classes).contentContainer;
            _head = page.Box("career-head");
            var row = page.Box("home");
            return Enumerable.Range(0, columns).Select(i => row.Box("home-column" + (i == columns - 1 ? " last" : ""))).ToArray();
        }

        private VisualElement _head = null!;

        private static string Position(Player p) => Words.First(Words.Position(p.Pos));

        /// <summary>"First line", "Third pair", "Not dressed".</summary>
        internal static string Spot(string spot) => spot.Length < 2 || spot == "scratch" ? "Not dressed" : $"{(spot[1] switch { '1' => "First", '2' => "Second", '3' => "Third", _ => "Fourth" })} {(spot[0] == 'P' ? "pair" : "line")}";

        /// <summary>What the coach thinks of him, as a colour.</summary>
        private static string OfTrust(double t) => t >= 75 ? "hot-5" : t >= 58 ? "hot-4" : t >= 42 ? "hot-3" : t >= 25 ? "hot-2" : "hot-1";

        private static VisualElement Bar(VisualElement into, double share, string level)
        {
            var bar = into.Box("bar career-bar");
            var fill = bar.Box("bar-fill " + level);
            fill.style.width = Length.Percent(Mathf.Clamp01((float)share) * 100);
            return bar;
        }

        private static void Head(VisualElement into, string words, bool first = false) => into.Text(words, "home-head" + (first ? " leads" : ""));

        // ------------------------------------------------------------------ home

        private void DrawHome(CareerPage d)
        {
            var c = Sheet(2);
            Who(_head, d);
            Next(c[0], d);
            Voting(c[0], d);
            Owed(c[0], d);
            Coach(c[0], d);
            Line(c[0], d);
            Upstairs(c[0], d);
            Summer(c[0], d);
            var two = c[0].Box("career-pair spaced");
            two.Press("How you look", () => Go(Page.Looks), "solid quiet").name = "looks";
            two.Press("How games are played", () => Go(Page.Settings), "solid quiet").name = "settings";
            Growth(c[1], d);
            Wanted(c[1], d);
            Self(c[1], d);
            Numbers(c[1], d);
            Standing(c[1], d);
            if (Around != null) c[1].Press("Around the league", Around, "solid quiet career-play spaced").name = "around";
            Lately(c[1], d);
            Story(c[1], d, 4);
            ReelIn(c[1]);
        }

        private void Who(VisualElement into, CareerPage d)
        {
            Portrait(into.Press("", () => Go(Page.Looks), "career-face"));
            into.Q<Button>(className: "career-face").tooltip = "How you look";
            var words = into.Box("career-who");
            words.Text(d.Me.FirstName, "career-first");
            words.Text(d.Me.LastName, "career-last");
            words.Text($"{Position(d.Me)}, {Words.N(d.Age)}, {d.Me.Archetype.ToLowerInvariant()}  ·  {d.Team.City} {d.Team.Name}", "career-line");
            into.Text(Number(d), "career-number");
            into.Tag(d.Overall, null, "large");
        }

        private void Next(VisualElement into, CareerPage d)
        {
            into.Text(d.Label, "home-date");
            var played = d.Next is "game" or "camp";
            if (d.Opponent is { } o)
            {
                var club = into.Box("home-club still");
                club.Logo(o.Abbr, o.Colors, "crest-next");
                var words = club.Box("home-club-words");
                words.Text(d.Next == "camp" ? d.NextText : d.Home ? "Tonight, at home" : "Tonight, on the road", "home-when");
                words.Text(d.Home ? $"{o.City} {o.Name}" : $"At {o.City}", "home-big");
                if (d.Series != "" && d.Upstairs != null) words.Text($"The series is {d.Series.Replace('-', '–')}", "home-words");
            }
            else into.Text(d.NextText, "home-big career-next");
            if (played)
            {
                if (d.Job is { } job)
                {
                    var ask = into.Box("career-job");
                    ask.Text($"{d.Coach} wants", "career-job-who");
                    ask.Text(job.Text, "career-job-text");
                }
                if (d.Film is { Count: > 0 } film)
                {
                    var seen = into.Box("career-job");
                    seen.Text("The film", "career-job-who");
                    foreach (var line in film) seen.Text(line, "career-film");
                }
                if (d.Book.Count + d.Stars.Count > 0)
                {
                    var known = into.Box("career-job");
                    known.Text("What to know tonight", "career-job-who");
                    foreach (var (man, key) in d.Stars.Where(s => s.Key != null).Take(3)) known.Text($"{man.LastName}, {man.Pos}: {key!.Name}. {key.Does}", "career-film");
                    var others = d.Stars.Where(s => s.Key == null).Select(s => s.Man.LastName).Take(3).ToList();
                    if (others.Count > 0) known.Text($"{(others.Count == 1 ? others[0] + " has" : string.Join(", ", others.Take(others.Count - 1)) + " and " + others[^1] + " have")} something of {(others.Count == 1 ? "his" : "their")} own. Play them and you'll find out what.", "career-film");
                    foreach (var line in d.Book) known.Text(line, "career-film");
                }
                into.Press("Play", Play, "solid tall first career-play").name = "play";
                var two = into.Box("career-pair");
                two.Press("Sim it", () => Do(League.CareerOn()), "solid quiet").name = "sim";
                if (d.Next == "game") two.Press("Sim five", () => Do(League.CareerOn(5)), "solid quiet").name = "sim five";
                Choice(into, d, true);
                Choice(into, d, false);
                if (d.CanRest) into.Press("Ask to sit tonight", () => Do(League.RestTonight()), "solid quiet career-play").name = "rest";
            }
            else into.Press("On", () => Do(League.CareerOn()), "solid tall first career-play").name = "on";
        }

        /// <summary>Onto the ice.</summary>
        private void Play()
        {
            var (game, star) = (League.CareerGame(), League.CareerMark());
            Do(System.Threading.Tasks.Task.WhenAll(game, star), () => _play(game.Result, star.Result, Data?.Career.Calling?.Name, WalkOut()));
        }

        private void Coach(VisualElement into, CareerPage d)
        {
            Head(into, d.Coach);
            into.Text($"“{d.CoachSays}”", "career-says");
            Bar(into, d.Career.Trust / 100, OfTrust(d.Career.Trust));
            var spot = d.Spot == "" ? Spot(d.Career.Line) : Spot(d.Spot);
            into.Said("Where you play", spot + (d.Career.Sat > 0 ? $", sat {Words.Some(d.Career.Sat, "game")}" : ""), d.Spot == "scratch" ? "down" : "");
        }

        private static void Line(VisualElement into, CareerPage d)
        {
            if (d.Line.Count < 2) return;
            Head(into, d.Me.Pos == "D" ? "Your partner" : "Your line");
            foreach (var p in d.Line.Where(p => p.Id != d.Me.Id))
            {
                var row = into.Box("line");
                row.Text($"{p.FirstName} {p.LastName}, {p.Pos}", "line-name");
                row.Tag(Ratings.Overall(p));
            }
        }

        /// <summary>The team that sent him down, and what it'll take.</summary>
        private static void Upstairs(VisualElement into, CareerPage d)
        {
            if (d.Upstairs == null) return;
            Head(into, d.UpHead);
            into.Text(d.UpSays, "career-says");
        }

        /// <summary>The farm league's table, from a little above his team to a little below it.</summary>
        private static void Standing(VisualElement into, CareerPage d)
        {
            var at = d.Table.FindIndex(x => x.Team.Id == d.Team.Id);
            if (at < 0 || d.Table[at].Row is var r && r.W + r.L + r.Otl == 0) return;
            Head(into, $"{d.Team.City}, {Words.Place(at + 1)} of {d.Table.Count}");
            var from = Math.Max(0, Math.Min(at - 2, d.Table.Count - 5));
            Table(into, d.TableSays, new[] { "W", "L", "OT", "PTS" }, d.Table.Skip(from).Take(5).Select((x, i) =>
                ($"{from + i + 1}. {x.Team.City}", new[] { Words.N(x.Row.W), Words.N(x.Row.L), Words.N(x.Row.Otl), Words.N(x.Row.W * 2 + x.Row.Otl) })).ToList(), at - from);
        }

        private void Growth(VisualElement into, CareerPage d)
        {
            var top = into.Box("career-level");
            top.Text($"Level {d.Level}", "home-big");
            top.Text($"{d.Into:N0} of {d.Of:N0}", "home-words");
            Bar(into, d.Into / Math.Max(1, d.Of), "career-xp");
            into.Press(d.Points > 0 ? $"Skill web: {Words.Some(d.Points, "point")} to spend" : "Skill web", () => Go(Page.Web), "solid career-play" + (d.Points > 0 ? " spend" : "")).name = "web";
            CallingIn(into, d);
        }

        private static readonly string[] Heads = { "GP", "G", "A", "P", "+/−", "Hits", "TOI" };

        private static string[] Row(SkaterSeasonStats s) => new[]
        {
            Words.N(s.Gp), Words.N(s.G), Words.N(s.A), Words.N(s.G + s.A), Words.Signed(s.Pm), Words.N(s.Hits), Words.Time(s.Toi / Math.Max(1, s.Gp)),
        };

        private static void Numbers(VisualElement into, CareerPage d)
        {
            var rows = d.Before.Where(b => b.Skater != null && b.Skater.Gp > 0).Select(b => (At: b.Season, Name: Words.Season(b.Season), Cells: Row(b.Skater!))).ToList();
            if (d.Season is { Gp: > 0 } now && !d.Before.Any(b => b.Season == d.Career.Games.LastOrDefault()?.Season)) rows.Add((9999, "This season", Row(now)));
            if (d.Playoffs is { Gp: > 0 } spring) rows.Add((9999, "Playoffs", Row(spring)));
            foreach (var s in d.Career.Spells ?? new List<CareerSpell>())
                rows.Add((s.Season, $"{Words.Season(s.Season)},\n{Elsewhere.Short(s.Kind)}{(s.Won == true ? ", won it" : "")}", new[] { Words.N(s.Gp), Words.N(s.G), Words.N(s.A), Words.N(s.G + s.A), Words.Signed(s.Pm), "", "" }));
            if (rows.Count == 0) return;
            Head(into, "What you've done");
            Table(into, "", Heads, rows.OrderBy(r => r.At).Reverse().Take(6).Select(r => (r.Name, r.Cells)).ToList());
        }

        private static void Table(VisualElement into, string named, string[] heads, List<(string Name, string[] Cells)> rows, int his = -1)
        {
            var t = into.Box("career-table");
            void Line(string name, string[] cells, string classes)
            {
                var r = t.Box("career-row " + classes);
                r.Text(name, "career-cell name");
                foreach (var x in cells) r.Text(x, "career-cell");
            }
            Line(named, heads, "heads");
            for (var i = 0; i < rows.Count; i++) Line(rows[i].Name, rows[i].Cells, i == his ? "his" : "");
        }

        private static string How(CareerGame g) => g.How switch
        {
            "hurt" => "Hurt", "scratched" => "Sat", _ => g.Goals + g.Assists == 0 ? "No points" : $"{(g.Goals > 0 ? Words.N(g.Goals) + " G" : "")}{(g.Goals > 0 && g.Assists > 0 ? ", " : "")}{(g.Assists > 0 ? Words.N(g.Assists) + " A" : "")}",
        };

        private void Lately(VisualElement into, CareerPage d)
        {
            var games = d.Career.Games.AsEnumerable().Reverse().Take(6).ToList();
            if (games.Count == 0) return;
            Head(into, "Lately");
            for (var i = 0; i < games.Count; i++)
            {
                var (g, k) = (games[i], i);
                var row = into.Press("", () => Report(k), "line opens career-game");
                row.name = $"game {i}";
                row.Text(g.Score, "career-score " + (g.Score.StartsWith("W") ? "up" : "down"));
                row.Text($"{(g.Home ? "" : "at ")}{(d.Teams.TryGetValue(g.Opponent, out var t) ? t.City : g.Opponent)}", "line-name");
                row.Text(How(g), "line-end soft");
                var by = g.After - g.Before;
                var moved = row.Box("moved");
                if (Math.Abs(by) >= 0.5) moved.Add(new Heat.Arrow(by > 0), "moved-by " + (by > 0 ? "up" : "down"));
            }
        }

        private static void Story(VisualElement into, CareerPage d, int most)
        {
            var said = d.Career.Story.AsEnumerable().Reverse().Take(most).ToList();
            if (said.Count == 0) return;
            Head(into, "Your story");
            foreach (var s in said) into.Text(s.Text, "career-story");
        }

        // ------------------------------------------------------------------ after a game

        /// <summary>What the coach saw in one of his games, counted back from the last.</summary>
        private void Report(int back)
        {
            if (Data == null) return;
            _about = Math.Max(0, Math.Min(Data.Career.Games.Count - 1, back));
            Go(Page.Report);
        }

        private void DrawReport(CareerPage d)
        {
            var g = d.Career.Games[d.Career.Games.Count - 1 - _about];
            var c = Sheet(2);
            var them = d.Teams.TryGetValue(g.Opponent, out var t) ? t : d.Team;
            _head.Logo(them.Abbr, them.Colors, "crest-next");
            var words = _head.Box("career-who");
            words.Text($"{(g.How == "camp" ? "Camp" : Words.Date(g.Season, g.Day))}, {(g.Home ? "at home to" : "at")} {them.City}", "career-first");
            words.Text($"{(g.Score.StartsWith("W") ? "Won" : "Lost")} {g.Score.Substring(2)}", "career-last");
            words.Text(g.How is "hurt" ? "You were hurt" : g.How == "scratched" ? "You sat" : $"{Spot(g.Line)}, {Words.Time(g.Toi)} on the ice, {How(g).ToLowerInvariant().Replace(" g", " G").Replace(" a", " A")}", "career-line");

            // What he said, and what it did.
            Head(c[0], d.Coach, true);
            if (g.Job != null)
            {
                var ask = c[0].Box("career-job " + (g.Done switch { true => "did", false => "didnt", _ => "" }));
                ask.Text(g.Done switch { true => "You did it", false => "You didn't", _ => g.How == "simmed" ? "He asked" : "There was nothing to judge it by" }, "career-job-who");
                ask.Text(g.Job, "career-job-text");
            }
            foreach (var n in g.Notes ?? new List<CareerNote>())
            {
                var row = c[0].Box("career-note");
                row.Box("career-dot " + (n.Good ? "good" : "bad"));
                row.Text(n.Text, "career-note-text");
            }
            if (g.How is not ("hurt" or "scratched"))
            {
                var by = g.After - g.Before;
                c[0].Said("What he thinks of you", Math.Abs(by) < 0.5 ? "About the same" : by >= 3 ? "Much better" : by > 0 ? "Better" : by <= -3 ? "Much worse" : "Worse", by >= 0.5 ? "up" : by <= -0.5 ? "down" : "");
                Bar(c[0], g.After / 100, OfTrust(g.After));
            }
            var mine = c[1].Box("");
            ReelOf(mine, c[0], g);
            var next = _about == 0;
            var on = c[0].Press(next ? "On" : "Back", Home, "solid tall first career-play");
            on.name = "on";

            // What he learned.
            if (g.Learned is { Count: > 0 } learned)
            {
                Head(c[1], "What you learned", true);
                foreach (var x in learned)
                {
                    var row = c[1].Box("line");
                    row.Text(x.Text, "line-name");
                    row.Text(Words.Signed(x.Xp), "line-end " + (x.Xp < 0 ? "down" : ""));
                }
                var all = c[1].Box("line career-sum");
                all.Text("In all", "line-name strong");
                all.Text(Words.Signed(g.Xp), "line-end");
            }
            else if (g.Xp > 0) c[1].Said("What you learned", Words.Signed(g.Xp));
            if (!next) return;
            var was = HockeyGM.Season.Careers.LevelAt(Math.Max(0, d.Career.Xp - g.Xp)).Level;
            var top = c[1].Box("career-level spaced");
            top.Text(d.Level > was ? $"Level {d.Level}!" : $"Level {d.Level}", "home-big" + (d.Level > was ? " up" : ""));
            top.Text($"{d.Into:N0} of {d.Of:N0}", "home-words");
            Bar(c[1], d.Into / Math.Max(1, d.Of), "career-xp");
            if (d.Points > 0) c[1].Press($"Skill web: {Words.Some(d.Points, "point")} to spend", () => Go(Page.Web), "solid career-play spend").name = "web";
        }

        // ------------------------------------------------------------------ the contract, and the year

        private void DrawReview(CareerPage d)
        {
            var c = Sheet(2);
            Who(_head, d);
            c[0].Text("The season is over", "home-big");
            c[0].Text($"{d.Team.City} finished {d.Record}.", "home-words");
            var games = d.Career.Games.Where(g => g.Season == d.Career.Games[^1].Season && g.How != "camp").ToList();
            double Of(params string[] how) => games.Count(g => how.Contains(g.How));
            if (games.Count > 0)
            {
                c[0].Said("Games you played yourself", Words.N(Of("played")));
                c[0].Said("Games that were simmed", Words.N(Of("simmed")));
                if (Of("scratched") > 0) c[0].Said("Nights you sat", Words.N(Of("scratched")), "down");
                if (Of("hurt") > 0) c[0].Said("Nights you were hurt", Words.N(Of("hurt")), "down");
                var asked = games.Where(g => g.Done != null).ToList();
                if (asked.Count > 0) c[0].Said("Did what the coach asked", $"{asked.Count(g => g.Done == true)} of {asked.Count}");
            }
            Coach(c[0], d);
            ReelOfTheYear(c[0], d);
            c[0].Press("Into the summer", () => Do(League.CareerOn()), "solid tall first career-play").name = "on";
            Summer(c[0], d);
            Growth(c[1], d);
            Numbers(c[1], d);
            Story(c[1], d, 6);
        }

        // ------------------------------------------------------------------ how his games go

        private static readonly double[] MinuteChoices = { 3, 5, 10, 20 };

        private void DrawSettings(CareerPage d)
        {
            var c = Sheet(1, "game-settings");
            c[0].Text("How your games are played", "home-big");
            var (level, minutes) = (d.Career.Level, d.Career.Minutes);
            c[0].Pick("Level", MatchApp.LevelNames, Math.Max(0, Array.IndexOf(MatchApp.Levels, level)), i => Do(League.CareerGames(level = MatchApp.Levels[i], minutes)));
            c[0].Pick("Periods", MinuteChoices.Select(m => $"{m:0} min").ToList(), Math.Max(0, Array.IndexOf(MinuteChoices, minutes)), i => Do(League.CareerGames(level, minutes = MinuteChoices[i])));
            c[0].Pick("On the bench", Prefs.BenchNames, Prefs.Bench, i => Prefs.Bench = i);
            c[0].Text("You learn as much from short periods as from long ones. Playing a game teaches you about twice what simming it does.", "home-words");
            c[0].Press("Back", Home, "solid tall career-play");
        }

        /// <summary>The man his skill is for tonight: a press goes on to the next of them.</summary>
        private void Choice(VisualElement into, CareerPage d, bool shadow)
        {
            var men = shadow ? d.Shadows : d.Wards;
            if (men == null || men.Count == 0) return;
            var at = Mathf.Max(0, men.FindIndex(p => p.Id == (shadow ? d.Career.Shadow : d.Career.Ward)));
            var b = into.Press($"{(shadow ? "Your shadow" : "You look after")}: {men[at].FirstName} {men[at].LastName}, {men[at].Pos}", () => Do(League.Choose(shadow, men[(at + 1) % men.Count].Id)), "solid quiet career-play");
            b.name = shadow ? "shadow" : "ward";
        }
    }
}
