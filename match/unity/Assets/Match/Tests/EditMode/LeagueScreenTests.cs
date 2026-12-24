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
                Press(Find(view));
                yield return Until(() => heading == "" ? Find(view).ClassListContains("on") : _ui.Root.Q(heading) != null, view);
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
            void Call(string name, params object[] with) => typeof(LeagueView).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Season, with);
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
            yield return Until(() => Season.Page is PlayerScreen && Words("man-name") != "", "his page"); // (he was the one beside the table already)
            string Man() => Words("man-name");
            var first = Man();
            foreach (var view in PlayerScreen.Views)
            {
                Press(Find(view));
                yield return Until(() => Find(view).ClassListContains("on"), view);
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
            yield return Until(() => Season.Page is TeamScreen && _ui.Root.Query<Button>(className: "data-row").ToList().Count > 1 && Words("who-name") != "", "back to the team, with somebody beside the table");
            var second = _ui.Root.Query<Button>(className: "data-row").ToList()[1];
            Press(second);
            Assert.That(Season.Page, Is.InstanceOf<TeamScreen>(), "choosing him only shows him beside the table");
            yield return Until(() => Words("who-name") != first, "him beside the table");
            Press(Find("his page"));
            yield return Until(() => Season.Page is PlayerScreen && Man() != first && Man() != "", "his page");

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
