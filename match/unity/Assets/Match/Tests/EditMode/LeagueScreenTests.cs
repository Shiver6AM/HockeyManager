using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using HockeyGM.Game.Gm;
using HockeyGM.Season;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Tests
{
    /// <summary>The league screens (stage S5 of docs/unity-standalone-plan.md), over a real league in a folder of its own.</summary>
    public sealed class LeagueScreenTests
    {
        private GameObject _root;
        private GameUi _ui;
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            Device.Use(pad: false);
            _dir = Path.Combine(Path.GetTempPath(), "hgm-leagues-" + Guid.NewGuid().ToString("N"));
            _root = new GameObject("League screens test");
            var app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(app, null);
            _ui = _root.AddComponent<GameUi>();
            _ui.Build(app, new VisualElement(), null, new SaveFolder(_dir));
            _ui.Screens.Go(Screens.Page.Main);
        }

        [TearDown]
        public void TearDown()
        {
            _ui.Screens.Quit();
            UnityEngine.Object.DestroyImmediate(_root);
            Prefs.ReadOnly = false;
            // (A league left open is closed, which takes a moment.)
            for (var n = 0; Directory.Exists(_dir); n++)
                try
                {
                    Directory.Delete(_dir, true);
                }
                catch (Exception e) when (n < 50 && e is IOException or UnauthorizedAccessException)
                {
                    System.Threading.Thread.Sleep(100);
                }
        }

        private LeagueView Season => _ui.Screens.Season;
        private Button Find(string name) => _ui.Root.Query<Button>().ToList().FirstOrDefault(b => b.name == name);
        private Button Starting(string name) => _ui.Root.Query<Button>().ToList().FirstOrDefault(b => b.name.StartsWith(name, StringComparison.Ordinal));
        /// <summary>A view at the top of the page. (Something else may have the same name: the inbox is also at the bottom.)</summary>
        private Button View(string name) => _ui.Root.Query<Button>(className: "view").ToList().FirstOrDefault(b => b.name == name);
        private string Words(string cls) => string.Join("\n", _ui.Root.Query<Label>(className: cls).ToList().Select(l => l.text));

        /// <summary>Press a button, without a panel for a real click to go through.</summary>
        private static void Press(Button b)
        {
            Assert.That(b, Is.Not.Null, "a button to press");
            typeof(Clickable).GetMethod("Invoke", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(b.clickable, new object[] { null });
        }

        private IEnumerator Until(Func<bool> done, string what)
        {
            var end = DateTime.UtcNow.AddSeconds(60);
            while (!done())
            {
                Assert.That(DateTime.UtcNow, Is.LessThan(end), "waited a minute for " + what);
                _ui.Tick(0.05f);
                yield return null;
            }
        }

        private IEnumerator Opened(string team = "HAL")
        {
            Press(Find("Leagues"));
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Leagues));
            yield return Until(() => Find("New league") != null, "the list");
            Press(Find("New league"));
            Press(Find("Make the league"));
            yield return Until(() => Starting("pick ") != null, "teams to choose from");
            Assert.That(_ui.Root.Query<Button>().ToList().Count(b => b.name.StartsWith("pick ", StringComparison.Ordinal)), Is.EqualTo(32));
            Press(Find("pick " + team));
            yield return Until(() => Find("Manage this team") != null, "the team's page");
            Press(Find("Manage this team"));
            yield return Until(() => Season.Overview?.MyTeam?.Id == team && Season.Page is HomeScreen && Words("rail-name") != "" && Starting("team ") != null, "the home page");
        }

        /// <summary>A team is designed from its page, and wears that all over the league and on the ice.</summary>
        [UnityTest]
        public IEnumerator ATeamDesignedFromItsPageWearsItInTheLeague()
        {
            var folder = Designs.Folder;
            Designs.Folder = Path.Combine(_dir, "designs");
            try
            {
                yield return Opened();
                Assert.That(Designs.Made("HAL"), Is.Null);
                Press(Find("My team"));
                yield return Until(() => Find("uniforms") != null, "the team's page");
                Press(Find("uniforms"));
                var team0 = (HockeyGM.Match.Contract.TeamSetup)typeof(Studio).GetProperty("Team", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_ui.Screens.Studio);
                Assert.That((_ui.Screens.Open, team0.Abbr), Is.EqualTo((Screens.Page.Design, "HAL")));
                _ui.Screens.Back();
                yield return Until(() => _ui.Screens.Open == Screens.Page.Season && Season.Page is TeamScreen { Has: true }, "the team's page again");
                var d = Designs.Copy(Designs.Worn("HAL", ("#112233", "#445566")));
                d.Palette[0] = "#a01020";
                Designs.Save("HAL", d);
                Assert.That(Designs.Made("HAL").Palette[0], Is.EqualTo("#a01020"));
                Press(Find("Home"));
                var app = _root.GetComponent<MatchApp>();
                for (var i = 0; i < 10 && Find("Play it") == null; i++)
                {
                    var day = Season.Overview.Day;
                    Press(Find("Sim 1 day"));
                    yield return Until(() => Season.Overview.Day > day && Season.League.Progress is not { Running: true } && Season.Page.Has, "a day");
                    for (var n = 0; n < 5; n++) _ui.Tick(0.05f);
                }
                Press(Find("Play it"));
                yield return Until(() => Find("Drop the puck") != null, "the level to choose");
                Press(Find("Drop the puck"));
                yield return Until(() => app.League != null && app.Match != null, "the ice");
                var team = new[] { app.Match.Setup.Home, app.Match.Setup.Away }.Single(t => t.Abbr == "HAL");
                Assert.That((team.Design.Palette[0], team.Colors[0]), Is.EqualTo(("#a01020", "#a01020")));
                // What a friends' league says goes there, and nothing made here.
                Designs.In(new System.Collections.Generic.Dictionary<string, string> { ["BOS"] = HockeyGM.Match.Contract.ContractJson.Write(d) }, false);
                Assert.That((Designs.Made("HAL") == null, Designs.Made("BOS")?.Palette[0]), Is.EqualTo((true, "#a01020")));
            }
            finally
            {
                Designs.Folder = folder;
                Designs.In(null, true);
            }
        }

        /// <summary>What you're told opens the page it's about, and the names in it their players.</summary>
        [UnityTest]
        public IEnumerator ANoticeOpensWhatItsAbout()
        {
            yield return Opened();
            var asked = Season.League.TeamContracts("HAL");
            yield return Until(() => asked.IsCompleted, "the team");
            var him = asked.Result.Players[0].Player;
            void Told(string link)
            {
                var n = new Notice { Id = 1, Kind = "x", Text = "Something about " + him.Name, Link = link, At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
                n.Players.Add((him.Id, him.Name));
                Season.Root.Q("told")?.RemoveFromHierarchy();
                var box = new VisualElement { name = "told" };
                Season.Root.Add(box);
                typeof(LeagueView).GetMethod("Told", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Season, new object[] { box, n });
            }
            foreach (var (link, page) in new[] { ("/trades", typeof(TradesScreen)), ("/draft", typeof(DraftScreen)), ("/waivers", typeof(FreeAgentsScreen)), ("/free-agents", typeof(FreeAgentsScreen)), ("/team/ATL", typeof(TeamScreen)), ("/player/" + him.Id, typeof(PlayerScreen)), (null, typeof(PlayerScreen)) })
            {
                Press(Find("Home"));
                yield return Until(() => Season.Page is HomeScreen { Has: true }, "home");
                Told(link);
                Press(Find("notice 1"));
                yield return Until(() => Season.Page.GetType() == page && Season.Page.Has, link ?? "the player");
            }
            Told("/trades");
            Press(Season.Root.Q("told").Q<Button>(className: "link"));
            yield return Until(() => Season.Page is PlayerScreen { Has: true }, "the name in it");
        }

        /// <summary>Whoever runs a team for the first time is told where everything is, once.</summary>
        [UnityTest]
        public IEnumerator TheFirstTeamComesWithAWelcome()
        {
            try
            {
                Prefs.Fresh = true;
                yield return Opened();
                Assert.That(Season.Over, Is.EqualTo("ask"));
                Assert.That(Words("welcome-what"), Does.Contain("Lineup"));
                Press(Find("Got it"));
                Assert.That(Season.Over, Is.EqualTo(""));
                Press(Find("Standings"));
                yield return Until(() => Season.Page is StandingsScreen { Has: true }, "another page");
                Press(Find("Home"));
                yield return Until(() => Season.Page is HomeScreen { Has: true }, "the home page again");
                for (var n = 0; n < 5; n++) _ui.Tick(0.05f);
                Assert.That(Season.Over, Is.EqualTo(""), "only the once");
            }
            finally { Prefs.Fresh = false; }
        }

        [UnityTest]
        public IEnumerator TheTeamsOwnGameIsPlayedOnTheIceAndCounts()
        {
            yield return Opened();
            for (var i = 0; i < 10 && Find("Play it") == null; i++)
            {
                var day = Season.Overview.Day;
                Press(Find("Sim 1 day"));
                yield return Until(() => Season.Overview.Day > day && Season.League.Progress is not { Running: true } && Season.Page.Has, "a day");
                for (var n = 0; n < 5; n++) _ui.Tick(0.05f);
            }
            var app = _root.GetComponent<MatchApp>();

            // Left half way, it's still there.
            Press(Find("Play it"));
            yield return Until(() => Find("Drop the puck") != null, "the level to choose");
            Press(Find("Drop the puck"));
            yield return Until(() => app.League != null, "the game to start");
            Assert.That((app.League.Solo, _ui.Screens.Open), Is.EqualTo((true, Screens.Page.None)));
            _ui.Screens.Escape();
            _ui.Screens.Leave();
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Season));
            yield return Until(() => Find("Play it") != null, "the same game again");

            // Played to the end, it's in the league.
            Press(Find("Play it"));
            yield return Until(() => Find("Drop the puck") != null, "the level again");
            Press(Find("Drop the puck"));
            yield return Until(() => app.League != null, "the game to start again");
            for (var i = 0; i < 40 && !app.Match.IsOver; i++)
            {
                app.Hurry(200000);
                app.Continue();
            }
            Assert.That(app.Match.IsOver);
            _ui.Tick(0.1f);
            _ui.Screens.Go(Screens.Page.Final);
            yield return Until(() => Words("league-note").Contains("counts once"), "the league to have it");
            Press(Find("Back to the league"));
            yield return Until(() => Find("Finish the day") != null, "the day to finish");
            var before = Season.Overview.Day;
            Press(Find("Finish the day"));
            yield return Until(() => Season.Overview.Day > before && Season.League.Progress is not { Running: true }, "the day to be over");
            var home = Season.League.Home();
            yield return Until(() => home.IsCompleted, "the results");
            Assert.That(home.Result.Recent.Last().PlayedFor?.TeamId, Is.EqualTo("HAL"));
        }

        [UnityTest]
        public IEnumerator ALeagueIsMadeATeamTakenOverAndTheDaysGoBy()
        {
            yield return Opened();
            // The day of a game is about the game; the room is a step back from it, and then says when the next one is.
            if (Words("tonight-when") != "")
            {
                Assert.That(Find("Sim it"), Is.Not.Null);
                StringAssert.Contains("In goal", Words("compare-what"));
                _ui.Screens.Escape();
                Assert.That(Season.Page is HomeScreen, Is.True, "back in the room, not out of the league");
            }
            StringAssert.Contains("Next game", Words("home-when"));
            StringAssert.Contains(" game", Find("main").text);
            Assert.That(Words("top-date"), Is.EqualTo("Tue, Oct 6"));
            Assert.That(Words("rail-item later").Split('\n').Length, Is.GreaterThan(0));

            Press(Find("Sim 1 day"));
            yield return Until(() => Season.Overview.Day == 1 && Season.League.Progress is not { Running: true }, "a day");
            Assert.That(Words("top-date"), Is.EqualTo("Wed, Oct 7"));

            // Everyone on the team, a view at a time.
            Press(Find("My team"));
            yield return Until(() => Season.Page is TeamScreen && Find("Contracts") != null, "the team");
            foreach (var (view, heading) in new[] { ("Season", "sort PPG"), ("Ratings", "sort Skating"), ("Contracts", "sort Kind"), ("Prospects", "sort Playing for"), ("Trends", ""), ("Records", ""), ("Overview", "sort Salary") })
            {
                Press(View(view));
                yield return Until(() => heading == "" ? View(view).ClassListContains("on") : _ui.Root.Q(heading) != null, view);
            }

            // Back goes the way we came, and then home.
            Press(Starting("team ") ?? Find("Contracts"));
            _ui.Screens.Escape();
            yield return Until(() => Season.Page is HomeScreen, "home again");

            // Leaving keeps it, and it opens where it was left.
            Press(Find("Leave league"));
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Leagues));
            yield return Until(() => Starting("open ") != null, "the league in the list");
            Press(Starting("open "));
            yield return Until(() => Season?.Overview != null, "the league to open again");
            Assert.That((Season.Overview.MyTeam?.Id, Season.Overview.Day), Is.EqualTo(("HAL", 1d)));
            Press(Find("Leave league"));
            yield return Until(() => Starting("ask to delete ") != null, "the list again");
            Press(Starting("ask to delete "));
            Press(Starting("keep "));
            Assert.That(Starting("open "), Is.Not.Null, "it's kept if you think again");
            Press(Starting("ask to delete "));
            Press(Starting("delete "));
            yield return Until(() => Starting("open ") == null && Find("New league") != null, "the league to go");
            Assert.That(Directory.GetFiles(_dir), Is.Empty);
        }

        [UnityTest]
        public IEnumerator APageStillBeingAskedForIsLeftAlone()
        {
            yield return Opened();
            // The days start and stop going by, and the page is asked to draw itself, before the league has answered.
            Press(Find("My team"));
            Assert.That(Season.Page, Is.InstanceOf<TeamScreen>());
            void Call(string name, params object[] with) => typeof(LeagueView).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance, null, with.Select(w => w.GetType()).ToArray(), null)!.Invoke(Season, with);
            foreach (var status in new[] { "running", "done" }) Call("Strip", new AdvanceProgress { Status = status, Season = Season.Overview.Season, Phase = "regular-season" });
            Call("Redraw");
            typeof(LeagueView).GetField("_shown", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Season, null); // (the league itself never moved)
            yield return Until(() => Find("Contracts") != null, "the team");
        }

        [UnityTest]
        public IEnumerator PlayersAreFoundOpenedAndGoneThrough()
        {
            yield return Opened("QUE");
            Press(Find("My team"));
            yield return Until(() => Season.Page is TeamScreen && Find("Contracts") != null, "the players");
            Press(Find("Overview")); // (it opens at the view it was left at)
            yield return Until(() => _ui.Root.Query<Button>(className: "data-row").ToList().Count > 0, "their names");
            var rows = _ui.Root.Query<Button>(className: "data-row").ToList();
            Press(rows[0]);
            yield return Until(() => Season.Page is PlayerScreen && Words("man-name") != "", "his page");
            string Man() => Words("man-name");
            var first = Man();
            foreach (var view in PlayerScreen.Views)
            {
                Press(View(view));
                yield return Until(() => View(view).ClassListContains("on"), view);
            }
            Press(Find("Overview"));
            Press(Find("player after"));
            yield return Until(() => Man() != first && Man() != "", "the next player");
            Press(Find("player before"));
            yield return Until(() => Man() == first, "the first again");
            Press(Find("Release"));
            Assert.That(Season.Over, Is.EqualTo("ask"), "it asks first");
            Press(Find("Cancel"));
            _ui.Screens.Escape();
            yield return Until(() => Season.Page is TeamScreen && _ui.Root.Query<Button>(className: "data-row").ToList().Count > 1, "back to the team");
            // Everything about him is in his row: letting him go is a press, and one to be sure.
            var second = _ui.Root.Query<Button>(className: "data-row").ToList()[1];
            Assert.That(second.Query<Button>(className: "row-act").ToList().Select(b => b.text), Does.Contain("Send down").And.Contain("Release"));
            Press(second.Q<Button>("Release"));
            Assert.That(Season.Over, Is.EqualTo("ask"), "it asks first");
            Press(Find("Cancel"));
            Press(second);
            yield return Until(() => Season.Page is PlayerScreen && Man() != first && Man() != "", "his page, in one press");

            Season.Search(first);
            yield return Until(() => Starting("found ") != null, "him to be found");
            StringAssert.Contains(first, Words("found-name"));
            Season.Search("zzzz");
            yield return Until(() => Words("dim").Contains("Nobody called"), "nobody to be found");
            _ui.Screens.Escape();
            Press(Find("Leave league"));
        }

        private sealed class Row
        {
            public string Name;
            public double A;
        }

        [UnityTest]
        public IEnumerator SomebodyIsFoundAndADealIsOfferedForHim()
        {
            yield return Opened();
            Season.Tab("Trades");
            yield return Until(() => Season.Page is TradesScreen && View("Search players") != null, "the trade center");
            Press(View("Search players"));
            yield return Until(() => View("Search players")?.ClassListContains("on") == true && _ui.Root.Query<Button>(className: "data-row").ToList().Count > 20, "players to trade for");
            var row = _ui.Root.Query<Button>(className: "data-row").ToList()[20];
            var id = row.name;
            Press(row.Query<Button>(className: "row-act").ToList().Single(b => b.name == "Trade for"));
            yield return Until(() => Find("in " + id) != null && _ui.Root.Q(className: "deal-says") != null, "him in a deal, and what they'd say");
            Assert.That(Find("send").enabledInHierarchy, Is.EqualTo(!_ui.Root.Q(className: "deal-says").ClassListContains("no")), "it can be sent if it's allowed");
            Press(Find("in " + id));
            yield return Until(() => Find("in " + id) == null, "him out of it again");
            Assert.That(Find("send").enabledInHierarchy, Is.False, "there's nothing to send");
            Press(Find("Leave league"));
        }

        [UnityTest]
        public IEnumerator AProspectIsWatchedAndAScoutSentFromTheirOwnRows()
        {
            yield return Opened();
            Season.Tab("Draft");
            yield return Until(() => Season.Page is DraftScreen && Season.Page.Has && View("The board") != null, "the draft");
            Press(View("The board"));
            Button Act(string words) => _ui.Root.Query<Button>(className: "row-act").Where(b => b.text == words && b.enabledSelf).First();
            yield return Until(() => Act("Watch") != null, "the class");
            var name = Act("Watch").name;
            Press(Act("Watch"));
            yield return Until(() => Find(name)?.text == "Watched", "him on the list");

            Press(View("Scouts"));
            yield return Until(() => Act("Send") != null, "the scouts");
            Press(Act("Send"));
            yield return Until(() => Find("to sweden") != null, "where he could go");
            Press(Find("to sweden"));
            yield return Until(() => Find("to sweden") == null && Words("cell-text").Contains("Sweden"), "him in Sweden");
            Press(View("The board"));
        }

        /// <summary>Re-sign and Playoffs are on the rail while they're happening, and views of other pages the rest of the year.</summary>
        [UnityTest]
        public IEnumerator TheRailHasReSignAndPlayoffsOnlyWhileTheyreOn()
        {
            yield return Opened();
            bool There(string name) => Find(name).style.display != DisplayStyle.None;
            string Lit() => _ui.Root.Query<Button>(className: "rail-item").ToList().Single(b => b.ClassListContains("on")).name;
            Assert.That((There("Re-sign"), There("Playoffs")), Is.EqualTo((false, false)));

            IEnumerator To(string tab, string view, string lit)
            {
                Press(_ui.Root.Query<Button>(className: "rail-item").ToList().Find(b => b.name == tab));
                yield return Until(() => View(view)?.ClassListContains("on") == true && Season.Page.Has, tab);
                Assert.That((Lit(), Season.Page.Title), Is.EqualTo((lit, lit)));
            }
            // (Said to be so, rather than simming a year. The league isn't asked again until a page is.)
            void Now(string phase, string stage)
            {
                (Season.Overview.Phase, Season.Overview.OffseasonStage) = (phase, stage);
                typeof(LeagueView).GetMethod("Reframe", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Season, null);
            }
            Now("playoffs", null);
            Assert.That((There("Re-sign"), There("Playoffs")), Is.EqualTo((false, true)));
            Now("offseason", "re-sign");
            Assert.That((There("Re-sign"), There("Playoffs")), Is.EqualTo((true, false)));
            Now("regular-season", null);

            // The rest of the year they're where they were.
            yield return To("Schedule", ScheduleScreen.Views[0], "Schedule");
            Press(View("Playoffs"));
            yield return Until(() => View("Playoffs")?.ClassListContains("on") == true, "the bracket");
            Assert.That(Lit(), Is.EqualTo("Schedule"));
            Press(View(ScheduleScreen.Views[0]));
            yield return To("Free agents", FreeAgentsScreen.Views[0], "Free agents");
        }

        [UnityTest]
        public IEnumerator EveryPageAboutTheLeagueShowsSomethingInEveryView()
        {
            yield return Opened();
            foreach (var (tab, page, views) in new (string, Type, string[])[]
            {
                ("Standings", typeof(StandingsScreen), StandingsScreen.Views), ("Schedule", typeof(ScheduleScreen), ScheduleScreen.Views),
                ("Free agents", typeof(FreeAgentsScreen), FreeAgentsScreen.Views), ("Draft", typeof(DraftScreen), DraftScreen.Views), ("Settings", typeof(SettingsScreen), SettingsScreen.Views),
                ("Players", typeof(PlayersScreen), PlayersScreen.Views), ("News", typeof(NewsScreen), NewsScreen.Views), ("Lineup", typeof(LineupScreen), LineupScreen.Views), ("Staff", typeof(StaffScreen), StaffScreen.Views), ("Trades", typeof(TradesScreen), TradesScreen.Views),
            })
            {
                Season.Tab(tab);
                yield return Until(() => page.IsInstanceOfType(Season.Page) && View(views[0]) != null, tab);
                foreach (var view in views)
                {
                    Press(View(view));
                    yield return Until(() => View(view)?.ClassListContains("on") == true && Season.Page.Has, $"{tab}, {view}");
                    Assert.That(_ui.Root.Q(className: "roster"), Is.Not.Null, $"{tab}, {view}");
                }
                Press(View(views[0]));
            }

            // Our first game: looked at, watched to its end, and then there's a score sheet of it.
            SchedulePage schedule;
            var asked = Season.League.Schedule();
            yield return Until(() => asked.IsCompleted, "the schedule");
            schedule = asked.Result;
            var first = schedule.Games.First(g => g.Home.Id == "HAL" || g.Away.Id == "HAL");
            Season.OpenGame(first.Id);
            yield return Until(() => Season.Page is GameScreen && Season.Page.Has, "the game");
            Assert.That(Season.Page.Title, Is.EqualTo("Tonight").Or.EqualTo("Coming up"));
            Assert.That(Words("game-city"), Does.Contain("Halifax"));
            if (Season.Page.Option == null) Season.Advance(AdvanceTarget.For(first.Day - Season.Overview.Day));
            yield return Until(() => Season.Page is GameScreen && Season.Page.Has && Season.Page.Option == "Simcast", "the day of the game");
            Season.Page.Opt();
            yield return Until(() => Season.Page is WatchScreen && Find("to the end") != null, "the game on");
            Press(Find("to the end"));
            yield return Until(() => Find("Done") != null, "the end of it");
            Assert.That(Words("play-words"), Does.Contain("Final"));
            Press(Find("Done"));
            // (It counts once the rest of the day has been played.)
            yield return Until(() => Season.Page is GameScreen && Season.Page.Has, "the game again");
            Season.Advance(AdvanceTarget.For(1));
            yield return Until(() => Season.Page is GameScreen && Season.Page.Has && Season.Page.Title.StartsWith("Final", StringComparison.Ordinal), "the score sheet");
            Assert.That(_ui.Root.Query<Button>(className: "data-row").ToList().Count, Is.GreaterThanOrEqualTo(36), "both teams' men");
        }

        /// <summary>A goal in a simcast goes up over the ice with whose it was, and is heard: the horn at home, a groan if it's against them.</summary>
        [UnityTest]
        public IEnumerator AGoalInASimcastIsShownAndHeard()
        {
            yield return Opened();
            for (var i = 0; i < 10 && Find("Simcast") == null; i++)
            {
                var day = Season.Overview.Day;
                Press(Find("Sim 1 day"));
                yield return Until(() => Season.Overview.Day > day && Season.League.Progress is not { Running: true } && Season.Page.Has, "a day");
                for (var n = 0; n < 5; n++) _ui.Tick(0.05f);
            }
            var heard = new System.Collections.Generic.List<HockeyGM.Match.Sound.Sfx>();
            Ui.Heard = (sound, level) => heard.Add(sound);
            Press(Find("Simcast"));
            yield return Until(() => Season.Page is WatchScreen { Has: true }, "the simcast");
            var watch = (WatchScreen)Season.Page;
            watch.Step(4);
            for (var i = 0; i < 400 && watch.Shown == null; i++) _ui.Tick(0.1f);
            var goal = watch.Shown;
            Assert.That(goal, Is.Not.Null, "a goal");
            var pop = _ui.Root.Q(className: "goal-pop");
            var words = pop.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(words, Does.Contain("GOAL!"));
            Assert.That(words, Does.Contain(watch.Named(goal.By)));
            Assert.That(heard.Contains(goal.Home == true ? HockeyGM.Match.Sound.Sfx.Horn : HockeyGM.Match.Sound.Sfx.Groan), string.Join(", ", heard));
            Assert.That(watch.Noise, Is.Not.Null);

            // It's gone again by itself, and paused, nothing more happens.
            Press(Find("pause"));
            StringAssert.Contains("Paused", _ui.Root.Q(className: "watch-clock").Query<Label>().ToList().Aggregate("", (all, l) => all + l.text));
            var at = watch.At;
            for (var i = 0; i < 45; i++) _ui.Tick(0.1f);
            Assert.That((watch.Shown, _ui.Root.Q(className: "goal-pop"), watch.At), Is.EqualTo(((PlayRow)null, (VisualElement)null, at)));
        }

        /// <summary>From late in a simcast onto the ice: the same score and clock, nobody playing, and how it ends there is how it ended.</summary>
        [UnityTest]
        public IEnumerator ASimcastIsWatchedOnTheIceAndCounts()
        {
            yield return Opened();
            for (var i = 0; i < 10 && Find("Simcast") == null; i++)
            {
                var day = Season.Overview.Day;
                Press(Find("Sim 1 day"));
                yield return Until(() => Season.Overview.Day > day && Season.League.Progress is not { Running: true } && Season.Page.Has, "a day");
                for (var n = 0; n < 5; n++) _ui.Tick(0.05f);
            }
            Assert.That(Find("on the ice"), Is.Not.Null, "it can be watched from the start too");
            Press(Find("Simcast"));
            yield return Until(() => Season.Page is WatchScreen { Has: true }, "the simcast");
            var watch = (WatchScreen)Season.Page;
            for (var i = 0; i < 2; i++) watch.Opt(); // (to the third period, and most of the way through it)
            watch.Step(4);
            for (var i = 0; i < 400 && watch.At < 3500; i++) _ui.Tick(0.1f);
            var (at, score) = (watch.At, watch.Score);
            Press(Find("on the ice"));
            var app = _root.GetComponent<MatchApp>();
            yield return Until(() => app.Watching, "the ice");
            var m = app.Match;
            Assert.That((m.GameSeconds, m.Away.Score, m.Home.Score), Is.EqualTo(((int)Math.Floor(at), (int)score.Away, (int)score.Home)));
            Assert.That(app.Controlled, Is.EqualTo(-1));

            // Left before the end, the simcast is where it was, waiting.
            _ui.Screens.Leave();
            yield return Until(() => Season.Page == watch && watch.Has && Find("on the ice") != null, "the simcast again");
            Assert.That(watch.At, Is.EqualTo(at));
            Press(Find("on the ice"));
            yield return Until(() => app.Watching, "the ice again");
            m = app.Match;
            for (var i = 0; i < 40 && !m.IsOver; i++)
            {
                app.Hurry(6000);
                app.Continue();
                yield return null;
            }
            Assert.That(m.IsOver);
            yield return Until(() => _ui.Root.Query<Label>(className: "league-note").ToList().Any(l => l.text.StartsWith("It's in the league", StringComparison.Ordinal)), "its result in the league");
            _ui.Screens.Escape();
            yield return Until(() => Season.Page is HomeScreen { Has: true }, "the home page");
            var before = Season.Overview.Day;
            Season.Advance(AdvanceTarget.For(1));
            yield return Until(() => Season.Overview.Day > before && Season.League.Progress is not { Running: true }, "the day to be over");
            var asked = Season.League.Game(watch.Id);
            yield return Until(() => asked.IsCompleted, "the score sheet");
            Assert.That((asked.Result.Away.Goals, asked.Result.Home.Goals), Is.EqualTo(((double)m.Away.Score, (double)m.Home.Score)));
            Assert.That(asked.Result.Goals.Count, Is.EqualTo(m.GoalEvents.Count));
        }

        [UnityTest]
        public IEnumerator TwoPressesSwapTwoMenAndAThirdUndoesIt()
        {
            yield return Opened();
            Season.Tab("Lineup");
            yield return Until(() => Season.Page is LineupScreen && View(LineupScreen.Views[0]) != null, "the lineup");
            Press(View(LineupScreen.Views[0]));
            yield return Until(() => Find("spot Line 1 1") != null, "the lines");
            string Man(string spot) => Find(spot).Q<Label>(className: "spot-name").text;
            var (one, two) = (Man("spot Line 0 1"), Man("spot Line 1 1"));
            Press(Find("spot Line 0 1"));
            Assert.That(Find("spot Line 0 1").ClassListContains("chosen"), "he's picked up");
            Press(Find("spot Line 1 1"));
            yield return Until(() => Find("undo") is { enabledSelf: true } && Man("spot Line 1 1") == one, "the swap");
            Assert.That(Man("spot Line 0 1"), Is.EqualTo(two));
            var asked = Season.League.Lineup();
            yield return Until(() => asked.IsCompleted, "the lines the league has");
            Assert.That(asked.Result.Man(LineupPage.At(asked.Result.Lines, new Spot(UnitKind.Line, 1, 1))).Player.LastName, Is.EqualTo(one.Substring(3)));
            yield return Until(() => Season.Page.Has && Find("undo") is { enabledSelf: true }, "the page after it");
            Press(Find("undo"));
            yield return Until(() => Man("spot Line 0 1") == one, "it undone");
        }

        /// <summary>Another team's lines and systems are on its page; one's own can be given up, and another picked.</summary>
        [UnityTest]
        public IEnumerator AnotherTeamIsLookedOverAndOnesOwnGivenUp()
        {
            yield return Opened();
            Season.OpenTeam("QUE");
            yield return Until(() => Season.Page is TeamScreen && Find("Lines") != null, "the other team");
            Press(Find("Lines"));
            yield return Until(() => Find("way pk") != null, "how they play");
            Press(Find("way pk"));
            Assert.That(Find("way pk").ClassListContains("on"));
            Season.Tab("Settings");
            yield return Until(() => Find("release") != null, "the settings");
            Press(Find("release"));
            Press(Find("yes"));
            yield return Until(() => Season.Page is PickTeamScreen && Season.Overview.MyTeam == null && Find("pick QUE") != null, "the teams to choose from");
        }

        /// <summary>One's own roster is narrowed down as the players of a trade are.</summary>
        [UnityTest]
        public IEnumerator ARosterIsFiltered()
        {
            yield return Opened();
            Season.Tab("My team");
            yield return Until(() => Season.Page is TeamScreen && Find("filter") != null, "the team");
            string Heads() => string.Join(" ", _ui.Root.Query<TextElement>().ToList().Select(l => l.text).Where(t => t != null && (t.StartsWith("Forwards (") || t.StartsWith("Defense (") || t.StartsWith("Goalies ("))));
            var all = Heads();
            Assert.That(all, Does.Contain("Forwards").And.Contain("Goalies"));
            Press(Find("filter"));
            Press(Find("filter Position"));
            Press(_ui.Root.Query<Button>().ToList().First(b => b.text == "G" && b.parent.ClassListContains("needs")));
            Assert.That(Heads(), Does.Contain("Goalies").And.Not.Contain("Forwards").And.Not.Contain("Defense"));
            Press(Find("filter"));
            Assert.That(Heads(), Is.EqualTo(all));
        }

        [UnityTest]
        public IEnumerator ALeagueIsCopiedAndDeletedFromItsSettings()
        {
            yield return Opened();
            var saves = new SaveFolder(_dir);
            Season.Tab("Settings");
            yield return Until(() => Find("copy") != null, "the settings");
            Press(Find("copy"));
            Assert.That(saves.List().Count, Is.EqualTo(2));
            yield return Until(() => Season?.Page is SettingsScreen && Find("delete") != null, "the settings again");
            Press(Find("delete"));
            Press(Find("yes"));
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Leagues));
            Assert.That(saves.List().Single().About.Name, Does.EndWith("(copy)"));
        }

        [Test]
        public void ATableSortsBothWaysAndKeepsTiesInOrder()
        {
            Row R(string name, double a) => new Row { Name = name, A = a };
            var rows = new[] { R("Bo", 2), R("al", 3), R("Cy", 2) };
            var table = new DataTable<Row>("test " + Guid.NewGuid(), new[]
            {
                new Column<Row> { Title = "Name", Left = true, ByName = r => r.Name, Text = r => r.Name },
                new Column<Row> { Title = "A", By = r => r.A, Text = r => r.A.ToString() },
            }, rows, r => r.Name, null);
            string Order() => string.Join(" ", table.Shown.Select(r => r.Name));
            Assert.That(Order(), Is.EqualTo("Bo al Cy"));
            table.SortBy("A");
            Assert.That(Order(), Is.EqualTo("al Bo Cy"));
            table.SortBy("A");
            Assert.That(Order(), Is.EqualTo("Bo Cy al"));
            table.SortBy("Name");
            Assert.That(Order(), Is.EqualTo("al Bo Cy"));
            table.SortBy("Name");
            Assert.That(Order(), Is.EqualTo("Cy Bo al"));
        }

        /// <summary>
        /// A column short of room takes what the others have to spare, so its words aren't cut short; and a gamepad on a row's button is
        /// still on it when a column has to go.
        /// </summary>
        [UnityTest]
        public IEnumerator ATableMakesRoomForItsWordsAndKeepsTheGamepadsPlace()
        {
            var rows = new[] { new Row { Name = "Bo", A = 1 }, new Row { Name = "Al", A = 2 }, new Row { Name = "Cy", A = 3 } };
            var table = new DataTable<Row>("test " + Guid.NewGuid(), new[]
            {
                new Column<Row> { Title = "Style", Width = 40, Left = true, Text = _ => "Contend for the championship" },
                new Column<Row> { Title = "A", Width = 300, Text = r => r.A.ToString() },
                new Column<Row> { Title = "Extra", Width = 100, Spare = 1, Text = _ => "–" },
                Rows.Acts<Row>(60, _ => new[] { new RowAct("Block", () => { }) }),
            }, rows, r => r.Name, (_, _) => { });
            var window = ScriptableObject.CreateInstance<UnityEditor.EditorWindow>();
            try
            {
                window.position = new Rect(50, 50, 700, 300);
                window.ShowPopup();
                var root = window.rootVisualElement;
                foreach (var sheet in new[] { "UI/Match", "UI/League" }) root.styleSheets.Add(Resources.Load<StyleSheet>(sheet));
                root.AddToClassList("gm");
                table.style.width = 600;
                root.Add(table);
                Label Long() => table.Query<Label>().ToList().First(l => l.text.StartsWith("Contend"));
                float Wants() => Long().MeasureTextSize(Long().text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                for (var n = 0; n < 200 && !(Long().contentRect.width >= Wants() && Wants() > 60); n++) yield return null;
                Assert.That(Long().contentRect.width, Is.GreaterThanOrEqualTo(Wants()).And.GreaterThan(60), "the words fit");

                Button Block() => table.Query<Button>(className: "row-act").ToList()[1];
                var before = Block();
                before.Focus();
                Assert.That(root.focusController.focusedElement, Is.SameAs(before));
                table.style.width = 450;
                for (var n = 0; n < 200 && Block() == before; n++) yield return null;
                Assert.That(table.Headings, Has.No.Member("Extra"));
                Assert.That(root.focusController.focusedElement, Is.SameAs(Block()).And.Not.SameAs(before), "the same button of the same row");
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>With columns side by side, a step stays in its own unless there's nothing more that way.</summary>
        [Test]
        public void AStepOnALeaguesPageKeepsToItsColumn()
        {
            var page = new System.Collections.Generic.List<(string, Rect, bool)>
            {
                ("tab", new Rect(20, 0, 100, 40), false), ("row 1", new Rect(0, 60, 400, 40), false), ("row 2", new Rect(0, 100, 400, 40), false),
                ("news 1", new Rect(500, 50, 300, 90), false), ("news 2", new Rect(500, 140, 300, 90), false),
            };
            string Step(string from, float x, float y) => Screens.Across(page.First(b => b.Item1 == from).Item2, page.Where(b => b.Item1 != from).ToList(), new Vector2(x, y));
            Assert.That(Step("tab", 0, 1), Is.EqualTo("row 1"));
            Assert.That(Step("row 1", 0, 1), Is.EqualTo("row 2"));
            Assert.That(Step("row 1", 1, 0), Is.EqualTo("news 1"));
            Assert.That(Step("news 1", 0, 1), Is.EqualTo("news 2"));
            Assert.That(Step("news 1", -1, 0), Is.EqualTo("row 1").Or.EqualTo("row 2"));
            Assert.That(Step("row 1", 0, -1), Is.EqualTo("tab"));
        }
    }
}
