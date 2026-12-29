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
            if (!GameDay)
            {
                Aside(into.Box("home"));
                return;
            }
            Tonight(into.Box("tonight"));
            Below(into.Box("home team-below"));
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
            if (own is { Done: true })
            {
                var how = own.Shootout ? ", in a shootout" : own.Overtime ? ", in overtime" : "";
                var (ours, theirs) = own.Home ? (own.HomeScore, own.AwayScore) : (own.AwayScore, own.HomeScore);
                page.Text($"You {(ours > theirs ? "won" : "lost")} it {Words.N(Math.Max(ours, theirs))}-{Words.N(Math.Min(ours, theirs))}{how}. It counts once the day is finished.", "own-words");
            }
            var plays = Ice(page, "Play it", "solid tall first", "solid tall quiet");
            var (words, on) = Frame.Onward(own is { Simmed: true } ? "Finish the day" : "Sim it", () => Frame.Advance(AdvanceTarget.For(1)));
            page.Press(words, on, plays ? "solid tall quiet" : "solid tall first");
            var two = page.Box("team-pair");
            var live = Frame.Overview!.Friends?.Live;
            if (live == null || live.Id == g.Id) two.Press(live == null ? "Simcast" : "Join the simcast", () => Frame.Go(new WatchScreen(g.Id)), "solid tall quiet");
            else two.Press($"Watch {live.Host}'s simcast", () => Frame.Go(new WatchScreen(live.Id)), "solid tall quiet").name = "join tonight";
            var watch = Frame.Watches && own is { Simmed: false };
            if (watch) two.Press("Watch in 3D", () => Frame.WatchOnIce(g.Id), "solid tall quiet").name = "on the ice";
            (watch ? page : two).Press("Back to the room", Out, "solid tall quiet");
        }

        /// <summary>What can be done about the team's own game on the ice: play it, or answer the other manager about it. False if there's nothing.</summary>
        private bool Ice(VisualElement page, string play, string main, string quiet)
        {
            if (Data.Own is not { Done: false } own || Frame.PlayGame == null) return false;
            switch (own.State)
            {
                case "invited":
                    page.Text($"{own.Why}.", "own-words");
                    if (own.Room is { } room && Frame.JoinRoom is { } join) page.Press($"Join {own.Rival}", () => Frame.Do(join(room)), main);
                    page.Press("Not this time", () => Frame.Do(Frame.League.GiveToSim(own.Id)), quiet);
                    return true;
                case "agree":
                    page.Text($"{own.Why}.", "own-words");
                    page.Press("That's right", () => Frame.Do(Frame.League.Answer(own.Id, true)), main);
                    page.Press("It isn't", () => Frame.Sure("Give it to the sim?", "The game you played doesn't count then, for either of you.", "Give it to the sim", () => Frame.Do(Frame.League.Answer(own.Id, false))), quiet);
                    return true;
                case "waiting":
                    page.Text($"{own.Why}.", "own-words");
                    return false;
            }
            if (own.Why != null && !(own.Online && Frame.PlayTogether != null)) return false;
            page.Press(play, () => Frame.Go(new PlayScreen()), main);
            return true;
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
            Further(left, o);
            Warn(left);
            Ours(left);
            Division(left);
            Form(left);
            Hurt(left);
            Games(right, o);
            Points(right, o);
            News(right, o);
            Dates(right, o);
        }

        /// <summary>On the day of a game, the same under it: nothing is further off than on any other day.</summary>
        private void Below(VisualElement page)
        {
            var o = Frame.Overview!;
            var (left, middle, right) = (page.Box("home-column"), page.Box("home-column"), page.Box("home-column last"));
            Warn(left);
            Ours(left);
            Division(left);
            Form(left);
            Hurt(left);
            Games(middle, o);
            Points(middle, o);
            Further(middle, o);
            News(right, o);
            Dates(right, o);
        }

        /// <summary>The start of a part of the page, and where there's more of it.</summary>
        private static void Head(VisualElement page, string words, string more, Action open)
        {
            var head = page.Box("home-news");
            head.Text(words, "home-head");
            head.Press(more, open, "home-kind team-link");
        }

        /// <summary>Your own team in a line.</summary>
        private void Ours(VisualElement page)
        {
            if (Data.Mine is not { } r) return;
            Line(page, "my team", $"{r.Team.City} {r.Team.Name}, {Words.Place(r.Rank)} overall", $"{Words.Record(r)}, {Words.Some(r.Pts, "point")}", "", () => Frame.OpenTeam(r.Team.Id));
        }

        private void Form(VisualElement page)
        {
            if (Data.Recent.Count == 0) return;
            page.Text(Data.Recent.Count >= 5 ? "Your last five" : "So far", "home-head");
            page.Text(Words.First(string.Join(", ", Data.Recent.Select(g => Ended(g, Data.Mine!.Team.Id)))), "home-words");
        }

        private void Hurt(VisualElement page)
        {
            if (Data.Injured.Count == 0) return;
            page.Text("Hurt", "home-head");
            var all = Data.Injured.Select(p => p.Id).ToList();
            foreach (var p in Data.Injured) Line(page, $"hurt {p.Id}", $"{p.Name}, {p.Pos}, {p.Injury!.ToLowerInvariant()}", p.DayToDay ? "Day to day" : Words.Some(p.DaysOut, "day"), "down", () => Frame.OpenPlayer(p.Id, all));
        }

        /// <summary>Every game of today, and of the last day there were any: your own first.</summary>
        private void Games(VisualElement page, LeagueOverview o)
        {
            void All(IEnumerable<GameInfo> games, bool over)
            {
                var grid = page.Box("team-games");
                foreach (var g in games)
                {
                    var b = grid.Press("", () => Frame.OpenGame(g.Id), "team-game" + (g.Has(Data.Mine?.Team.Id) ? " on" : ""));
                    (b.name, b.tooltip) = ($"game {Words.N(g.Id)}", $"{g.Away.City} at {g.Home.City}");
                    foreach (var (team, goals, won) in new[] { (g.Away, g.AwayScore, g.AwayScore > g.HomeScore), (g.Home, g.HomeScore, g.HomeScore > g.AwayScore) })
                    {
                        b.Logo(team, "crest-play");
                        b.Text(team.Abbr, "tile-team" + (over && !won ? " lost" : ""));
                        if (over) b.Text(Words.N(goals), "tile-goals" + (won ? "" : " lost"));
                        else if (team == g.Away) b.Text("at", "tile-goals lost");
                    }
                    if (over && (g.Shootout || g.Overtime)) b.Text(g.Shootout ? "SO" : "OT", "tile-how");
                }
            }
            if (Data.Today.Count > 0)
            {
                Head(page, "Today", "Schedule", () => Frame.Tab("Schedule"));
                All(Data.Today, false);
            }
            else if (o.Phase != "offseason") page.Text("No games today", "home-head");
            if (Data.Results.Count == 0 || Data.ResultsDay is not double day) return;
            Head(page, o.Phase == "offseason" ? "The last game" : day == o.Day - 1 ? "Last night" : Words.Date(o.Season, day), "All scores", () => Frame.Tab("Schedule"));
            All(Data.Results, true);
        }

        private void Points(VisualElement page, LeagueOverview o)
        {
            if (Data.Scorers.Count == 0) return;
            Head(page, o.Phase == "playoffs" ? "Points in the playoffs" : "Points", "Stats", () => Frame.Tab("Players"));
            var all = Data.Scorers.Select(s => s.Player.Id).ToList();
            foreach (var s in Data.Scorers.Take(5))
            {
                var team = o.Teams.Find(t => t.Id == s.Player.TeamId);
                Line(page, $"scorer {s.Player.Id}", team == null ? s.Player.Name : $"{s.Player.Name}, {team.City}", Words.N(s.Value), "", () => Frame.OpenPlayer(s.Player.Id, all));
            }
        }

        private void News(VisualElement page, LeagueOverview o)
        {
            if (Data.News.Count == 0) return;
            Head(page, "News", "All news", () => Frame.Tab("News"));
            var kinds = page.Box("team-kinds");
            for (var i = 0; i < Kinds.Length; i++)
            {
                var k = i;
                kinds.Press(Kinds[i].Name, () =>
                {
                    _kind = k;
                    Frame.Redraw();
                }, "home-kind" + (i == _kind ? " on" : "")).focusable = false; // (the right stick goes through them)
            }
            var news = Data.News.Where(n => Kinds[_kind].Fits(n, Data.Mine?.Team.Id)).Take(10).ToList();
            if (news.Count == 0) page.Text("Nothing lately.", "home-words");
            foreach (var item in news)
            {
                var line = Line(page, $"story {Data.News.IndexOf(item)}", item.Headline, Words.Since(o, item.Season, item.Day), "", item.Players.Count > 0 ? () => Frame.OpenPlayer(item.Players[0].Id, item.Players.Select(p => p.Id).ToList())
                    : item.Teams.Count > 0 ? () => Frame.OpenTeam(item.Teams[0].Id) : (Action?)null);
                line.AddToClassList("team-story");
                if (item.Teams.Count == 0) continue;
                var crest = line.Logo(item.Teams[0], "crest-row");
                crest.SendToBack(); // (before the words)
            }
        }

        private void Dates(VisualElement page, LeagueOverview o)
        {
            if (Data.Dates.Count == 0) return;
            page.Text("Dates to know", "home-head");
            foreach (var (on, what) in Data.Dates.Take(3)) Line(page, what, what, Words.Date(o.Season, on), "", null);
        }

        /// <summary>Everywhere the league can be moved on to, a press each, as on the website's calendar.</summary>
        private void Further(VisualElement page, LeagueOverview o)
        {
            if (!Frame.Running)
            {
                if (o.Friends?.Live is { } live) page.Press($"{live.Host} is showing {live.Of}: watch it", () => Frame.Go(new WatchScreen(live.Id)), "solid home-live").name = "join";
                foreach (var line in Frame.Waiting()) page.Text(line, "home-words home-waits");
            }
            if (!o.CanAdvance || Frame.Running || o.OffseasonStage is "draft" or "fantasy-draft") return;
            var row = page.Box("team-further");
            row.Text("Move on", "home-words");
            foreach (var (words, to) in LeagueView.Targets(o)) row.Press(words, () => Frame.Advance(to), "row-act").name = $"on {words}";
        }

        /// <summary>A hurt man is still in the lines: the coach can put that right.</summary>
        private void Warn(VisualElement page)
        {
            void Box(string name, string strong, string words, Action act)
            {
                var box = page.Press("", act, "home-warning");
                box.name = name;
                box.Text(strong, "strong");
                box.Text(words, "home-words");
            }
            if (Frame.Overview!.TradeOffers is { Count: > 0 } offers)
            {
                static string These(List<string> x) => x.Count == 0 ? "nothing" : string.Join(", ", x);
                var soonest = offers.Where(x => x.DaysLeft != null).Select(x => x.DaysLeft!.Value).DefaultIfEmpty(0).Min();
                Box("trade offers", offers.Count == 1 ? $"{offers[0].From.City} {(offers[0].FromAi ? "called" : "sent an offer")}: you get {These(offers[0].YouGet)} for {These(offers[0].YouGive)}." : $"{offers.Count} trade offers, from {string.Join(", ", offers.Select(x => x.From.City).Distinct())}.",
                    $"{(soonest <= 0 ? "" : $"{(offers.Count > 1 ? "The first runs" : "It runs")} out {(soonest == 1 ? "when the next day is played" : $"in {Words.N(soonest)} days")}. ")}Press to look at {(offers.Count == 1 ? "it" : "them")}.", () => Frame.Tab("Trades"));
            }
            if (Data.HurtInLines.Count > 0)
            {
                var (p, where) = Data.HurtInLines[0];
                Box("fix the lines", Data.HurtInLines.Count == 1 ? $"{p.Name} is hurt and still on {where.ToLowerInvariant()}." : $"{Data.HurtInLines.Count} men who are hurt are still in the lines.",
                    $"{Words.Out(p)}. Press to let the coach set the lines.", () => Frame.Do(Frame.League.CoachSetsLines(), () => Frame.Say("The coach has set the lines without the men who are hurt.")));
            }
            if (Data.Benched.Count > 0)
            {
                var b = Data.Benched[0];
                Box("better men sitting out", Data.Benched.Count == 1 ? $"{b.Player.Name} is fit and sitting out." : $"{Data.Benched.Count} fit men are sitting out while weaker ones play.",
                    $"{b.Player.LastName} ({Words.N(b.Overall)}) sits while {b.Plays.LastName} ({Words.N(b.PlaysOverall)}) plays. Press to go to your lines.", () => Frame.Tab("Lineup"));
            }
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
                Club(page, next, Data.Series is { Won: null } s ? Standing(s) : $"{Words.Record(next)}, {Words.Place(next.DivisionRank)} in the {next.Team.Division}{(next.Last10 == "" ? "" : $"\nLast ten: {next.Last10}")}");
                var day = g.Day - o.Day;
                Main(page, on, day <= 0 ? "Go to tonight's game" : day == 1 ? "Go to tomorrow's game" : day < 7 ? $"Go to {when}'s game" : $"Go to the game on {when}", () =>
                {
                    if (day <= 0) Into(-1);
                    else Frame.Advance(AdvanceTarget.For((int)day));
                }, day <= 0);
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
                if (!on && Ice(page, "Play tonight's game", "solid", "solid"))
                {
                }
                else if (Data.Own is { Done: true }) page.Text("You've played tonight's game. It counts once the day is finished.", "home-words");
            }
            else if (o.Phase == "offseason")
            {
                top.Text(o.StageLabel, "home-when");
                if (o.OffseasonStage == "fantasy-draft") page.Text(Data.Summer!.Say, "home-big");
                else if (o.FreshStart)
                {
                    page.Text("A new league", "home-big");
                    page.Text(o.OffseasonStage == "draft" ? "It opens on the day of the draft." : o.OffseasonStage == "re-sign" ? "It opens the week before free agency. The draft has just been: keep the men you want, and then go after the free agents." : "It opens in the summer.", "home-words");
                }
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
            // What the summer has him do now comes before moving on from it.
            if (Data.Summer is { } summer && o.OffseasonStage != "fantasy-draft")
            {
                page.Text(summer.Say, summer.First ? "home-words home-now" : "home-words");
                if (!on && summer.Where != SummerNext.Place.Draft && Frame.Doing(summer) is { } to) page.Press(to.Words, to.Act, summer.First ? "solid first now" : "solid now").name = "summer next";
            }
            if (o.OffseasonStage is "draft" or "fantasy-draft") Main(page, on, "Go to the draft", () => Frame.Tab("Draft"));
            else Main(page, on, "Move the league on", Frame.OpenSim, false, Data.Summer?.First == true);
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

        /// <param name="anyone">It doesn't move the league on, so it's for everybody in a friends' league.</param>
        /// <param name="quiet">Something else comes first.</param>
        private void Main(VisualElement page, bool running, string words, Action act, bool anyone = true, bool quiet = false)
        {
            if (!anyone) (words, act) = Frame.Onward(words, act);
            var b = page.Press(running ? "Stop" : words, running ? () => Frame.League.CancelAdvance() : act, quiet && !running ? "solid" : "solid first");
            b.name = "main";
        }

        private static VisualElement Line(VisualElement page, string name, string words, string end, string tone, Action? open)
        {
            var row = open == null ? page.Box("line") : page.Press("", open, "line opens");
            row.name = name;
            row.Text(words, "line-name");
            row.Text(end, "line-end " + tone);
            return row;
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
