#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// The first page of a league: standing in your own dressing room, with who's next and how it's going down the side. On the
    /// day of a game it's the two teams instead, in the dark before the lights come up.
    /// </summary>
    public sealed class HomeScreen : LeaguePage<HomePage>
    {
        /// <summary>It's game day, but he has gone back to the room.</summary>
        private double _inRoom = -1;

        public override string Title => "Home";
        public override string Tab => "Home";
        protected override Task<HomePage> Read(ILeague league) => league.Home();

        private bool GameDay => !Frame.Running && Data is { Next: { } g, Mine: not null, Us: not null, Them: not null } && g.Day == Frame.Overview!.Day && _inRoom != g.Day;
        public override string Shape => GameDay ? "centre" : "aside";
        public override string? Within => GameDay ? "Back to the room" : null;
        public override void Out() => Into(Data.Next!.Day);

        private void Into(double room)
        {
            _inRoom = room;
            At = null;
            Frame.Reframe();
        }

        // ------------------------------------------------------------------ what's behind it

        public override RoomView? Room
        {
            get
            {
                if (GameDay) return null;
                var (o, team) = (Frame.Overview!, Data.Mine?.Team ?? Frame.Overview!.Champion ?? Data.Division[0].Team);
                var numbers = Data.Us == null ? null : Numbers.Of(Data.Us.Men);
                return new RoomView
                {
                    From = "home", Team = team, Next = Data.Next == null ? null : Data.Opponent?.Team, When = Data.Next == null ? "" : Words.When(o, Data.Next.Day),
                    Men = Data.Us == null ? Array.Empty<(string, string)>() : Data.Us.Men.Select(p => (p.LastName, Words.N(numbers![p.Id]))).ToList(),
                };
            }
        }

        internal override void Behind(VisualElement back)
        {
            base.Behind(back);
            if (!GameDay) return;
            (string, string, Match.Design.Look) Man(SideInfo s) => s.Star is { } p ? (p.LastName, Words.N(Numbers.Of(s.Men)[p.Id]), LeagueView.LookOf(p)) : ("", "", Match.Design.Look.Of(""));
            var f = Frame.Faceoff;
            f.Want(Data.Mine!.Team, Man(Data.Us!), Data.Opponent!.Team, Man(Data.Them!), Data.Next!.Home.Id == Data.Mine.Team.Id);
            foreach (var (picture, side) in new[] { (f.Us, "ours"), (f.Them, "theirs") })
                if (picture != null) back.Box("rival " + side).style.backgroundImage = Background.FromRenderTexture(picture);
        }

        internal override void Draw(VisualElement into)
        {
            if (GameDay) Tonight(into.Box("tonight"));
            else Aside(into.Box("home"));
        }

        // ------------------------------------------------------------------ game day

        private void Tonight(VisualElement page)
        {
            var (us, them, g) = (Data.Mine!, Data.Opponent!, Data.Next!);
            page.Text(g.Home.Id == us.Team.Id ? "Tonight, at home" : "Tonight, on the road", "tonight-when");
            var size = Mathf.Min(128, 900f / Mathf.Max(us.Team.City.Length, them.Team.City.Length));
            foreach (var r in new[] { us, them })
            {
                var b = page.Press(r.Team.City.ToUpperInvariant(), () => Frame.OpenTeam(r.Team.Id), "tonight-name");
                (b.name, b.focusable, b.style.fontSize, b.style.height) = ($"team {r.Team.Id}", !Device.Pad, size, size * 0.88f);
            }
            var table = page.Box("compare");
            void Row(string what, string ours, string theirs)
            {
                var row = table.Box("compare-row");
                row.Text(ours, "compare-ours");
                row.Text(what, "compare-what");
                row.Text(theirs, "compare-theirs");
            }
            if (Data.Series is { Won: null } s) Row("Series", Words.N(s.Wins), Words.N(s.Losses));
            Row("Record", Words.Record(us), Words.Record(them));
            Row("Place", $"{Words.Place(us.DivisionRank)}, {us.Team.Division}", $"{Words.Place(them.DivisionRank)}, {them.Team.Division}");
            var scored = Data.Us!.Star?.Skater is { P: > 0 } && Data.Them!.Star?.Skater is { P: > 0 };
            string Star(SideInfo side) => side.Star is not { } p ? "–" : scored ? $"{p.LastName}, {Words.N(p.Skater!.P)}" : $"{p.LastName}, {p.Pos}";
            Row(scored ? "Top scorer" : "To watch", Star(Data.Us), Star(Data.Them!));
            string Goalie(SideInfo side) => side.Goalie is not { } p ? "–" : p.GoalieStats?.SavePct is double pct ? $"{p.LastName}, {Words.Pct(pct)}" : p.LastName;
            Row("In goal", Goalie(Data.Us), Goalie(Data.Them!));
            var own = Data.Own;
            var plays = own is { Why: null } && Frame.PlayGame != null;
            if (own is { Done: true })
            {
                var how = own.Shootout ? ", in a shootout" : own.Overtime ? ", in overtime" : "";
                var (ours, theirs) = own.Home ? (own.HomeScore, own.AwayScore) : (own.AwayScore, own.HomeScore);
                page.Text($"You {(ours > theirs ? "won" : "lost")} it {Words.N(Math.Max(ours, theirs))}-{Words.N(Math.Min(ours, theirs))}{how}. It counts once the day is finished.", "play-words");
            }
            if (plays) page.Press("Play it", () => Frame.Go(new PlayScreen()), "solid tall first");
            page.Press(own is { Done: true } ? "Finish the day" : "Sim it", () => Frame.Advance(AdvanceTarget.For(1)), plays ? "solid tall quiet" : "solid tall first");
            page.Press("Watch it", () => Frame.Go(new WatchScreen(g.Id)), "solid tall quiet");
            page.Press("Back to the room", Out, "solid tall quiet");
        }

        // ------------------------------------------------------------------ any other day

        private static readonly (string Name, Func<NewsInfo, string?, bool> Fits)[] Kinds =
        {
            ("All", (_, _) => true), ("My team", (n, mine) => n.Teams.Any(t => t.Id == mine)), ("Trades", (n, _) => n.Kind == "trade"), ("Signings", (n, _) => n.Kind == "signing"), ("Injuries", (n, _) => n.Kind == "injury"),
        };
        private static int _kind;

        public override bool Sorts => !GameDay;
        public override string SortWords => "Which news";
        public override void Sort(int by)
        {
            _kind = (_kind + (by == 0 ? 1 : by) + Kinds.Length) % Kinds.Length;
            Frame.Redraw();
        }

        private void Aside(VisualElement page)
        {
            var o = Frame.Overview!;
            var (left, right) = (page.Box("home-column"), page.Box("home-column last"));
            Lead(left, o);
            Warn(left);
            Division(left);
            if (Data.Recent.Count > 0)
            {
                left.Text(Data.Recent.Count >= 5 ? "Your last five" : "So far", "home-head");
                left.Text(Words.First(string.Join(", ", Data.Recent.Select(g => Ended(g, Data.Mine!.Team.Id)))), "home-words");
            }
            if (Data.Injured.Count > 0)
            {
                left.Text("Hurt", "home-head");
                var all = Data.Injured.Select(p => p.Id).ToList();
                foreach (var p in Data.Injured.Take(5)) Line(left, $"hurt {p.Id}", $"{p.Name}, {p.Pos}", p.DayToDay ? "Day to day" : Words.Some(p.DaysOut, "day"), "down", () => Frame.OpenPlayer(p.Id, all));
                if (Data.Injured.Count > 5) left.Text($"and {Data.Injured.Count - 5} more", "home-words");
            }

            var mine = Data.Mine?.Team.Id;
            var others = Data.Today.Where(g => !g.Has(mine)).ToList();
            if (others.Count > 0)
            {
                right.Text(Data.Today.Count > others.Count ? "Also tonight" : "Tonight", "home-head leads");
                foreach (var g in others.Take(3)) Line(right, $"game {Words.N(g.Id)}", $"{g.Away.City} at {g.Home.City}", "", "", () => Frame.OpenGame(g.Id));
                if (others.Count > 3) right.Text($"and {others.Count - 3} more", "home-words");
            }
            if (Data.Results.Count > 0 && Data.ResultsDay is double day)
            {
                right.Text(day == o.Day - 1 ? "Last night" : o.Phase == "offseason" ? "The last game" : Words.Date(o.Season, day), "home-head" + (others.Count == 0 ? " leads" : ""));
                foreach (var g in Data.Results.Take(3)) Line(right, $"game {Words.N(g.Id)}", $"{g.Away.City} {Words.N(g.AwayScore)}, {g.Home.City} {Words.N(g.HomeScore)}", g.Shootout ? "SO" : g.Overtime ? "OT" : "", "", () => Frame.OpenGame(g.Id));
                if (Data.Results.Count > 3) right.Text($"and {Data.Results.Count - 3} more", "home-words");
            }
            if (Data.Scorers.Count > 0)
            {
                right.Text(o.Phase == "playoffs" ? "Points in the playoffs" : "Points", "home-head");
                var all = Data.Scorers.Select(s => s.Player.Id).ToList();
                foreach (var s in Data.Scorers.Take(5))
                {
                    var team = o.Teams.Find(t => t.Id == s.Player.TeamId);
                    Line(right, $"scorer {s.Player.Id}", team == null ? s.Player.Name : $"{s.Player.Name}, {team.City}", Words.N(s.Value), "", () => Frame.OpenPlayer(s.Player.Id, all));
                }
            }
            if (Data.News.Count > 0)
            {
                var head = right.Box("home-news");
                head.Text("News", "home-head");
                for (var i = 0; i < Kinds.Length; i++)
                {
                    var k = i;
                    head.Press(Kinds[i].Name, () =>
                    {
                        _kind = k;
                        Frame.Redraw();
                    }, "home-kind" + (i == _kind ? " on" : "")).focusable = false; // (the right stick goes through them)
                }
                var news = Data.News.Where(n => Kinds[_kind].Fits(n, mine)).Take(4).ToList();
                if (news.Count == 0) right.Text("Nothing lately.", "home-words");
                foreach (var item in news)
                    Line(right, $"story {Data.News.IndexOf(item)}", item.Headline, Words.Since(o, item.Season, item.Day), "", item.Players.Count == 0 ? null : () => Frame.OpenPlayer(item.Players[0].Id, item.Players.Select(p => p.Id).ToList()));
            }
            if (Data.Dates.Count > 0)
            {
                right.Text("Dates to know", "home-head");
                foreach (var (on, what) in Data.Dates.Take(3)) Line(right, what, what, Words.Date(o.Season, on), "", null);
            }
        }

        /// <summary>A hurt man is still in the lines: the coach can put that right.</summary>
        private void Warn(VisualElement page)
        {
            if (Data.HurtInLines.Count == 0) return;
            var (p, where) = Data.HurtInLines[0];
            var box = page.Press("", () => Frame.Do(Frame.League.CoachSetsLines(), () => Frame.Say("The coach has set the lines without the men who are hurt.")), "home-warning");
            box.name = "fix the lines";
            box.Text(Data.HurtInLines.Count == 1 ? $"{p.Name} is hurt and still on {where.ToLowerInvariant()}." : $"{Data.HurtInLines.Count} men who are hurt are still in the lines.", "strong");
            box.Text($"{Words.Out(p)}. Press to let the coach set the lines.", "home-words");
        }

        /// <summary>Who's next and going there; or, with nobody next, how things stand and what to do about it.</summary>
        private void Lead(VisualElement page, LeagueOverview o)
        {
            var top = page.Box("home-top");
            var on = Frame.Running;
            if (Data.Next is { } g && Data.Mine is { } mine && Data.Opponent is { } next)
            {
                var (when, home) = (Words.When(o, g.Day), g.Home.Id == mine.Team.Id);
                top.Text($"Next game {when}, {(home ? "at home" : "on the road")}", "home-when");
                top.Text(Words.Date(o.Season, o.Day), "home-date");
                Club(page, next, Data.Series is { Won: null } s ? Standing(s) : $"{Words.Record(next)}, {Words.Place(next.DivisionRank)} in the {next.Team.Division}{(next.Last10 == "" ? "" : $". Last ten: {next.Last10}")}");
                var day = g.Day - o.Day;
                Main(page, on, day <= 0 ? "Go to tonight's game" : day == 1 ? "Go to tomorrow's game" : day < 7 ? $"Go to {when}'s game" : $"Go to the game on {when}", () =>
                {
                    if (day <= 0) Into(-1);
                    else Frame.Advance(AdvanceTarget.For((int)day));
                });
                return;
            }
            if (Data.Mine == null)
            {
                page.Text("Nobody's in charge", "home-big");
                page.Text("The AI runs all 32 teams, and you can watch. Take one over whenever you like.", "home-words");
                Main(page, false, "Choose a team", () => Frame.Go(new PickTeamScreen()));
                return;
            }
            if (Data.Series is { Won: null } series && Data.Opponent is { } them)
            {
                top.Text(o.StageLabel, "home-when");
                Club(page, them, Standing(series));
                if (!on && Frame.PlayGame != null && Data.Own is { Why: null }) page.Press("Play tonight's game", () => Frame.Go(new PlayScreen()), "solid");
                else if (Data.Own is { Done: true }) page.Text("You've played tonight's game. It counts once the day is finished.", "home-words");
            }
            else if (o.Phase == "offseason")
            {
                top.Text(o.StageLabel, "home-when");
                if (o.Champion is { } c)
                {
                    var row = page.Press("", () => Frame.OpenTeam(c.Id), "home-club opens");
                    row.name = $"team {c.Id}";
                    row.Logo(c, "crest-next");
                    var words = row.Box("home-club-words");
                    Sized(words, $"{c.City} {c.Name}");
                    words.Text($"Champions of {Words.Season(o.Season)}", "home-words");
                }
            }
            else
            {
                top.Text(o.StageLabel, "home-when");
                page.Text(o.Phase != "playoffs" ? "No more games this season" : Data.Series is not { } last ? "You missed the playoffs" : last.Won == true ? $"You beat {Data.Opponent!.Team.City}" : $"{Data.Opponent!.Team.City} put you out", "home-big");
                page.Text(o.Phase != "playoffs" ? "The playoffs are next." : Data.Series is { Won: true } won ? $"In {Words.N(won.Wins + won.Losses)} games. The next round starts when the others are done." : "They go on without you.", "home-words");
            }
            Main(page, on, "Move the league on", Frame.OpenSim);
        }

        private static string Standing(SeriesInfo s) => s.Wins == s.Losses ? $"The series is tied {Words.N(s.Wins)}-{Words.N(s.Losses)}" : s.Wins > s.Losses ? $"You lead the series {Words.N(s.Wins)}-{Words.N(s.Losses)}" : $"They lead the series {Words.N(s.Losses)}-{Words.N(s.Wins)}";

        private void Club(VisualElement page, RecordInfo r, string said)
        {
            var row = page.Press("", () => Frame.OpenTeam(r.Team.Id), "home-club opens");
            row.name = $"team {r.Team.Id}";
            row.Logo(r.Team, "crest-next");
            var words = row.Box("home-club-words");
            Sized(words, $"{r.Team.City} {r.Team.Name}");
            words.Text(said, "home-words");
        }

        /// <summary>A name as large as it can be on one line.</summary>
        private static void Sized(VisualElement words, string name) => words.Text(name, "home-name").style.fontSize = Mathf.Clamp(700f / name.Length, 30, 50);

        private void Main(VisualElement page, bool running, string words, Action act)
        {
            var b = page.Press(running ? "Stop" : words, running ? () => Frame.League.CancelAdvance() : act, "solid first");
            b.name = "main";
        }

        private static void Line(VisualElement page, string name, string words, string end, string tone, Action? open)
        {
            var row = open == null ? page.Box("line") : page.Press("", open, "line opens");
            row.name = name;
            row.Text(words, "line-name");
            row.Text(end, "line-end " + tone);
        }

        /// <summary>"won", "lost in overtime"</summary>
        private static string Ended(GameInfo g, string teamId)
        {
            var home = g.Home.Id == teamId;
            var won = home ? g.HomeScore > g.AwayScore : g.AwayScore > g.HomeScore;
            return won ? "won" : g.Shootout ? "lost in a shootout" : g.Overtime ? "lost in overtime" : "lost";
        }

        private void Division(VisualElement page)
        {
            static Column<RecordInfo> C(string title, string help, int width, Func<RecordInfo, double> of, string style = "") => new Column<RecordInfo> { Title = title, Help = help, Width = width, Text = r => Words.N(of(r)), Class = _ => style };
            page.Add(new DataTable<RecordInfo>("division", new[]
            {
                C("", "", 36, r => r.DivisionRank),
                new Column<RecordInfo> { Title = $"{Data.Division[0].Team.Division} Division", Width = 210, Left = true, Text = r => r.Team.City, Class = _ => "strong" },
                C("GP", "Games played", 52, r => r.Gp),
                C("W", "Wins", 48, r => r.W),
                C("L", "Losses", 48, r => r.L),
                C("OTL", "Losses in overtime or a shootout", 54, r => r.Otl),
                C("PTS", "Points", 56, r => r.Pts, "strong"),
            }, Data.Division, r => $"team {r.Team.Id}", (r, _) => Frame.OpenTeam(r.Team.Id), r => r.Team.Id == Data.Mine?.Team.Id, tall: 33), "home-table");
        }
    }
}
