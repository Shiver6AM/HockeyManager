using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using HockeyGM.Game.Pro;
using HockeyGM.Season;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Tests
{
    /// <summary>A pro career's screens (docs/pro-career-plan.md), over a real career in a folder of its own.</summary>
    public sealed class CareerScreenTests
    {
        private GameObject _root;
        private GameUi _ui;
        private MatchApp _app;
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            Device.Use(pad: false);
            _dir = Path.Combine(Path.GetTempPath(), "hgm-careers-" + Guid.NewGuid().ToString("N"));
            _root = new GameObject("Career screens test");
            _app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_app, null);
            _ui = _root.AddComponent<GameUi>();
            _ui.Build(_app, new VisualElement(), null, new SaveFolder(Path.Combine(_dir, "leagues")), new SaveFolder(Path.Combine(_dir, "careers")));
            _ui.Screens.Go(Screens.Page.Main);
        }

        [TearDown]
        public void TearDown()
        {
            _ui.Screens.Quit();
            UnityEngine.Object.DestroyImmediate(_root);
            Prefs.ReadOnly = false;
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

        private CareerView Career => _ui.Screens.Career;
        private Button Find(string name) => _ui.Root.Query<Button>().ToList().FirstOrDefault(b => b.name == name);

        private void Press(string name)
        {
            var b = Find(name);
            Assert.That(b, Is.Not.Null, "a button to press: " + name);
            typeof(Clickable).GetMethod("Invoke", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(b.clickable, new object[] { null });
        }

        private IEnumerator Until(Func<bool> done, string what, int seconds = 60)
        {
            var end = DateTime.UtcNow.AddSeconds(seconds);
            while (!done())
            {
                Assert.That(DateTime.UtcNow, Is.LessThan(end), $"waited {seconds} seconds for {what}");
                _ui.Tick(0.05f);
                if (!_looking && Career?.Showing != null) _ui.Screens.Escape(); // (a scene comes before the page, and he has seen it)
                if (!_looking && _app.Stage != null) _app.EndFilm();
                yield return null;
            }
        }

        /// <summary>The test is about what's shown before a page, so it isn't put away by itself.</summary>
        private bool _looking;

        private IEnumerator Begun(params string[] picks)
        {
            Press("Pro career");
            yield return Until(() => Find("New career") != null, "the list");
            Press("New career");
            foreach (var pick in picks) Press(pick);
            var fields = _ui.Root.Query<TextField>().ToList();
            (fields[0].value, fields[1].value, fields[2].value) = ("Jake", "Morrow", "49");
            Press("Go to camp");
            yield return Until(() => Career?.Data != null && Find("play") != null, "his first camp game");
        }

        /// <summary>Play the game that's on, and go to what the coach saw.</summary>
        private IEnumerator ToTheEnd()
        {
            var end = DateTime.UtcNow.AddSeconds(100);
            while (!_app.Match.IsOver && DateTime.UtcNow < end)
            {
                if (_app.PeriodOver) _app.Continue();
                _app.Hurry(600);
                Assert.That(_app.Controlled, Is.EqualTo(-1).Or.EqualTo(_app.Him), "he's never anybody else");
                yield return null;
            }
            Assert.That(_app.Match.IsOver, "the game ends");
            yield return Until(() => Find("What the coach saw") != null, "the final score");
            Press("What the coach saw");
            yield return Until(() => _ui.Screens.Open == Screens.Page.Career && Career.On == CareerView.Page.Report, "the report");
        }

        /// <summary>The career that's in the folder already.</summary>
        private IEnumerator Opened()
        {
            Press("Pro career");
            yield return Until(() => _ui.Root.Query<Button>().ToList().Any(b => b.name.StartsWith("open ")), "the list");
            Press(_ui.Root.Query<Button>().ToList().First(b => b.name.StartsWith("open ")).name);
            yield return Until(() => Career?.Data != null && Find("play") != null, "his page");
        }

        /// <summary>He's made, he plays a camp game, and what the coach saw is there after it. Only his own shifts are his to play.</summary>
        [UnityTest]
        public IEnumerator AGameIsPlayedAndTheCoachHasSomethingToSay()
        {
            yield return Begun();
            Assert.That((Career.Data.Me.LastName, Career.Data.Number, Career.Data.Next, Career.Data.Points), Is.EqualTo(("Morrow", 49.0, "camp", Careers.StartPoints + 0)));
            Assert.That(HockeyGM.Match.Design.Look.Read(Career.Data.Me.Look), Is.Not.Null, "a face of his own");
            Press("play");
            yield return Until(() => _app.Career != null && _app.Match != null, "the ice");
            Assert.That(_app.League is { Career: true, Solo: true });
            var him = _app.Match.Players[_app.Him];
            Assert.That((him.Setup.LastName, him.Setup.Number), Is.EqualTo(("Morrow", (int?)49)));
            var cut = _app.Cutting;
            yield return ToTheEnd();
            var g = Career.Data.Career.Games.Single();
            Assert.That((g.How, g.Xp > 0, g.Learned?.Count > 0), Is.EqualTo(("camp", true, true)));
            // What was cut from it is beside the save, and in the report.
            var kept = new HockeyGM.Match.Career.ReelShelf(Career.League.Folder).List();
            Assert.That(kept.Count, Is.EqualTo(cut.Clips.Count));
            Assert.That(Find("clips") != null, Is.EqualTo(kept.Any(c => !HockeyGM.Match.Career.Reel.IsTheCoachs(c.Info.Kind))));
            Assert.That(Find("coach's clips") != null, Is.EqualTo(kept.Any(c => HockeyGM.Match.Career.Reel.IsTheCoachs(c.Info.Kind))));
            if (kept.Count > 0)
            {
                Press(Find("clips") != null ? "clips" : "coach's clips");
                Assert.That((_app.Current, _ui.Screens.Open), Is.EqualTo((MatchApp.Mode.Film, Screens.Page.None)));
                _ui.Screens.Escape();
                yield return Until(() => _ui.Screens.Open == Screens.Page.Career && Career.On == CareerView.Page.Report && Find("on") != null, "back at the report");
            }
            Press("on");
            yield return Until(() => Career.On == CareerView.Page.Home && Find("play") != null, "the next game");
        }

        /// <summary>Sent down, his page is about the farm: its team, its table and the way back. Its games are in a small building.</summary>
        [UnityTest]
        public IEnumerator TheFarmHasAPageAndABuildingOfItsOwn()
        {
            var saves = new SaveFolder(Path.Combine(_dir, "careers"));
            using (var league = saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 77, TeamId = "HAL" }))
            {
                var there = System.Threading.Tasks.Task.Run(async () =>
                {
                    for (var i = 0; i < 400; i++)
                    {
                        var p = await league.MyCareer();
                        if (p.Upstairs != null && p.Next == "game" && p.Career.Games.Count(g => g.Opponent.StartsWith("farm:")) >= 2) return;
                        if (p.Next != "scene") await league.CareerOn();
                        else await league.AnswerScene(p.Scene.Id is "last-cut" or "sent-down" ? 0 : Enumerable.Range(0, p.Scene.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot));
                    }
                });
                yield return Until(() => there.IsCompleted, "being sent down");
                there.GetAwaiter().GetResult();
            }
            yield return Opened();
            Assert.That(Career.Data.Upstairs, Is.Not.Null);
            var words = _ui.Root.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(words, Has.Some.EqualTo("Getting back to Halifax").And.Some.StartsWith(Career.Data.Team.City + ","));
            Press("play");
            yield return Until(() => _app.Career != null && _app.Match != null, "the ice");
            Assert.That(_app.Match.Setup.Game.Venue, Is.EqualTo("small"));
            var arena = _root.GetComponentsInChildren<ArenaView>().Single();
            Assert.That(arena.Small);
            Assert.That(_app.Match.Players[_app.Him].Setup.LastName, Is.EqualTo("Holloway"));
            var (games, them) = (Career.Data.Career.Away.Games, Career.Data.Opponent.Id);
            yield return ToTheEnd();
            var last = Career.Data.Career.Games[^1];
            Assert.That((last.How, last.Opponent, last.Xp > 0), Is.EqualTo(("played", them, true)));
            Assert.That(Career.Data.Career.Away.Games, Is.EqualTo(games + 1));
            Assert.That(Career.Data.Table.Sum(x => x.Row.Gf), Is.EqualTo(Career.Data.Table.Sum(x => x.Row.Ga)));
        }

        /// <summary>He's made as the form says, and a high pick who goes back to junior has its page, its table and its small rink.</summary>
        [UnityTest]
        public IEnumerator AHighPickFromAbroadGoesBackToJunior()
        {
            yield return Begun("One of the first", "The import");
            Assert.That((Career.Data.Career.Way, Career.Data.Career.Opening, Career.Data.Age), Is.EqualTo(("top", "import", 18.0)));
            Assert.That(Career.Data.Class[^1].Name, Is.EqualTo("Jake Morrow"));
            _ui.Screens.Escape();
            yield return Until(() => _ui.Root.Query<Button>().ToList().Any(b => b.name.StartsWith("open ", StringComparison.Ordinal)), "the list");
            var opens = _ui.Root.Query<Button>().ToList().First(b => b.name.StartsWith("open ", StringComparison.Ordinal)).name;
            var saves = new SaveFolder(Path.Combine(_dir, "careers"));
            using (var league = saves.Open(saves.List().Single().Id))
            {
                var there = System.Threading.Tasks.Task.Run(async () =>
                {
                    for (var i = 0; i < 200; i++)
                    {
                        var p = await league.MyCareer();
                        if (p.Upstairs != null && p.Next == "game") return;
                        if (p.Next != "scene") await league.CareerOn();
                        else await league.AnswerScene(p.Scene.Id == "go-back" ? 1 : Enumerable.Range(0, p.Scene.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot));
                    }
                });
                yield return Until(() => there.IsCompleted, "going back");
                there.GetAwaiter().GetResult();
            }
            Press(opens);
            yield return Until(() => Career?.Data?.Upstairs != null && Find("play") != null, "his page in junior");
            Assert.That(Career.Data.Career.Away.Kind, Is.EqualTo("junior"));
            Assert.That(_ui.Root.Query<Label>().ToList().Select(l => l.text), Has.Some.StartsWith("They can't call you up from here"));
            Press("play");
            yield return Until(() => _app.Career != null && _app.Match != null, "the ice");
            Assert.That(_app.Match.Setup.Game.Venue, Is.EqualTo("small"));
            yield return ToTheEnd();
            Assert.That((Career.Data.Career.Games[^1].How, Career.Data.Career.Away.Games), Is.EqualTo(("played", 1.0)));
            Press("on");
            yield return Until(() => Career.On == CareerView.Page.Home || Career.On == CareerView.Page.Scene, "what comes after it");
            if (Career.On == CareerView.Page.Home) Assert.That(_ui.Root.Query<Label>().ToList().Select(l => l.text), Has.Some.StartsWith(Career.Data.Team.City + ","), "the table");
        }

        /// <summary>Two weeks for his country: its table, its sweater, a big building, and a game that counts there.</summary>
        [UnityTest]
        public IEnumerator HePlaysForHisCountry()
        {
            var saves = new SaveFolder(Path.Combine(_dir, "careers"));
            using (var league = saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 40, TeamId = "HAL", Way = "top", Opening = "import" }))
            {
                var there = System.Threading.Tasks.Task.Run(async () =>
                {
                    for (var i = 0; i < 400; i++)
                    {
                        var p = await league.MyCareer();
                        if (p.Career.Away?.Kind == "juniors" && p.Career.Away.Games > 0 && p.Next == "game") return;
                        if (p.Next != "scene") await league.CareerOn();
                        else await league.AnswerScene(p.Scene.Id == "go-back" ? 1 : Enumerable.Range(0, p.Scene.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot));
                    }
                });
                yield return Until(() => there.IsCompleted, "the week before Christmas");
                there.GetAwaiter().GetResult();
            }
            yield return Opened();
            var words = _ui.Root.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(words, Has.Some.EqualTo("Meanwhile, in Halifax").And.Some.EqualTo("Two go through"));
            var games = Career.Data.Career.Away.Games;
            Press("play");
            yield return Until(() => _app.Career != null && _app.Match != null, "the ice");
            Assert.That(_app.Match.Setup.Game.Venue, Is.Not.EqualTo("small"));
            yield return ToTheEnd();
            Assert.That((Career.Data.Career.Games[^1].How, Career.Data.Career.Away.Games), Is.EqualTo(("played", games + 1)));
        }

        /// <summary>He becomes somebody else, stops, and what's left is a page: then somebody new begins in the same league, or he runs a team.</summary>
        [UnityTest]
        public IEnumerator HeStopsAndTheNextOneBegins()
        {
            var saves = new SaveFolder(Path.Combine(_dir, "careers"));
            using (var league = saves.Begin(new NewCareer { FirstName = "Sam", LastName = "Holloway", Seed = 5, TeamId = "HAL", Way = "late" }))
            {
                var there = System.Threading.Tasks.Task.Run(async () =>
                {
                    for (var i = 0; i < 400; i++)
                    {
                        var p = await league.MyCareer();
                        if (p.Next == "review") return;
                        if (p.Next != "scene") await league.CareerOn(5);
                        else await league.AnswerScene(Enumerable.Range(0, p.Scene.Answers.Count).First(k => p.Scene.Answers[k].Text != "" && !p.Scene.Answers[k].Cannot));
                    }
                });
                yield return Until(() => there.IsCompleted, "the end of the season", 300);
                there.GetAwaiter().GetResult();
            }
            Press("Pro career");
            yield return Until(() => _ui.Root.Query<Button>().ToList().Any(b => b.name.StartsWith("open ")), "the list");
            Press(_ui.Root.Query<Button>().ToList().First(b => b.name.StartsWith("open ")).name);
            yield return Until(() => Career?.Data != null && Find("stop") != null, "the season that's over");
            Press("stop");
            Assert.That(Career.On, Is.EqualTo(CareerView.Page.Review), "it asks once more");
            Press("stop");
            yield return Until(() => Career?.On == CareerView.Page.Over && Find("next one") != null, "it's over");
            var words = _ui.Root.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(words, Has.Some.EqualTo("You stopped when you wanted to").And.Some.EqualTo("What comes after"));
            Assert.That(Find("web"), Is.Null, "nothing left to spend");
            Press("chair");
            yield return Until(() => _ui.Root.Query<Button>().ToList().Any(b => b.name.StartsWith("take ")), "teams that would have him");
            Assert.That(_ui.Root.Query<Button>().ToList().Count(b => b.name.StartsWith("take ")), Is.InRange(2, 3));
            Press("Not now");
            Press("next one");
            var fields = _ui.Root.Query<TextField>().ToList();
            (fields[0].value, fields[1].value, fields[2].value) = ("Robbie", "Marsh", "71");
            Press("begin");
            yield return Until(() => Career?.Data?.Me.LastName == "Marsh" && Find("play") != null, "the next one's first camp");
            Assert.That((Career.Data.Next, Career.Data.Number, Career.Data.Career.Marks.Single().Id), Is.EqualTo(("camp", 71.0, "stick")));
            Assert.That(saves.List().Select(s => s.About.Stage), Has.Some.EqualTo("It's over"), "and the first one's is still there");
        }

        /// <summary>What there is to see comes before the page: one at a time with A, and B is enough of it.</summary>
        [UnityTest]
        public IEnumerator ScenesComeBeforeThePage()
        {
            _looking = true;
            yield return Begun();
            yield return Until(() => Career.Showing != null, "the first of them");
            Assert.That(Career.Showing.Kind, Is.EqualTo("draft"), "the summer nobody read his name out");
            Assert.That(Career.Data.Class.Count, Is.GreaterThan(5));
            for (var n = 0; n < 260; n++) _ui.Tick(0.05f);
            Assert.That(_ui.Root.Query<Label>().ToList().Any(l => l.text.StartsWith("That's everybody", StringComparison.Ordinal) && l.parent.style.display != DisplayStyle.None));
            Press("still");
            Assert.That(Career.Showing.Kind, Is.EqualTo("sweater"), "and his own name on a sweater, before anything else");
            for (var n = 0; n < 160; n++) _ui.Tick(0.05f);
            Press("still");
            Assert.That(Career.Showing, Is.Null);
            Moment Of(string kind) => new Moment { Kind = kind, Title = kind, Text = "Words", Team = Career.Data.Career.TeamId, Other = Career.Data.Career.TeamId, Name = kind == "letter" ? "C" : "Burr", From = "L4", To = "L2" };
            foreach (var kind in new[] { "sheet", "paper", "tv", "letter", "bus", "lights", "stall" })
            {
                Career.Show(Of(kind));
                Assert.That(Career.Showing?.Kind, Is.EqualTo(kind));
                for (var n = 0; n < 200; n++)
                {
                    _ui.Tick(0.05f);
                    if (n % 20 == 0) yield return null;
                }
                Press("still");
                Assert.That(Career.Showing, Is.Null, kind + " is over");
            }
            Career.Show(Of("phone"));
            for (var n = 0; n < 160; n++) _ui.Tick(0.05f);
            Press("still");
            Assert.That(Career.Showing?.Kind, Is.EqualTo("sweater"), "a trade is a call, and then a hook in another room");
            Career.Show(Of("bus"));
            _ui.Screens.Escape();
            Assert.That(Career.Showing, Is.Null, "enough of it");
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Career));
            Press("web");
            Assert.That(Career.On, Is.EqualTo(CareerView.Page.Web), "and the page is his again");
            // The Cup is carried on the ice, and he comes back to his page after it.
            _ui.Screens.Escape();
            Career.Show(Of("cup"));
            yield return Until(() => _app.Stage != null, "the ice");
            Assert.That((_app.Current, _app.Stage.Kind, _ui.Screens.Open), Is.EqualTo((MatchApp.Mode.Film, "cup", Screens.Page.None)));
            _app.EndFilm();
            yield return Until(() => _ui.Screens.Open == Screens.Page.Career && Find("play") != null, "his page");
            Assert.That(_app.Stage, Is.Null);
        }

        /// <summary>The skill web: what's too far can't be taken, what's near can, and it can be given back.</summary>
        [UnityTest]
        public IEnumerator ASkillIsTakenAndGivenBack()
        {
            yield return Begun();
            Press("web");
            var web = _ui.Root.Q<SkillWebView>();
            Assert.That(web, Is.Not.Null);
            web.Stand(SkillWeb.Nodes.First(n => n.IsKey && n.Works), true);
            Assert.That(Find("Take it") == null, "too dear for him");
            var near = SkillWeb.Find(Career.Data.Career.Taken[0]).Next.First();
            web.Stand(near, true);
            var had = Career.Data.Points;
            Press("Take it");
            yield return Until(() => Career.Data.Career.Taken.Contains(near.Id), "it to be his");
            Assert.That(Career.Data.Points, Is.EqualTo(had - 1));
            _ui.Root.Q<SkillWebView>().Stand(near, true);
            Press("Give it back");
            yield return Until(() => !Career.Data.Career.Taken.Contains(near.Id), "it to be given back");
            Assert.That(Career.Data.Points, Is.EqualTo(had));
        }

        /// <summary>The league he plays in has its own pages, with nothing on them to manage, and the way back is his page.</summary>
        [UnityTest]
        public IEnumerator HeLooksAroundTheLeague()
        {
            yield return Begun();
            Press("around");
            yield return Until(() => _ui.Screens.Season?.Drawn == true, "the standings");
            Assert.That(_ui.Screens.Season.Page.Tab, Is.EqualTo("Standings"));
            Assert.That((Find("Trades"), Find("Lineup"), Find("Players") != null), Is.EqualTo(((Button)null, (Button)null, true)));
            foreach (var tab in new[] { "Schedule", "Players", "News" })
            {
                _ui.Screens.Season.Tab(tab);
                yield return Until(() => _ui.Screens.Season.Page.Tab == tab && _ui.Screens.Season.Page.Has, tab);
            }
            _ui.Screens.Season.OpenTeam(Career.Data.Team.Id);
            yield return Until(() => _ui.Screens.Season.Page.Has, "his team's page");
            _ui.Screens.Escape();
            yield return Until(() => _ui.Screens.Season.Page.Tab == "News", "the page before it");
            _ui.Screens.Escape();
            Assert.That((_ui.Screens.Open, _ui.Screens.Season), Is.EqualTo((Screens.Page.Career, (HockeyGM.Game.Gm.LeagueView)null)));
            Assert.That(Find("play"), Is.Not.Null);
        }

        /// <summary>He writes something up in his stall, sees it on his own page, and takes it down again with two presses.</summary>
        [UnityTest]
        public IEnumerator HeWritesUpWhatHeWants()
        {
            yield return Begun();
            Press("want");
            Assert.That(Career.On, Is.EqualTo(CareerView.Page.Life));
            var want = Career.Data.CouldWant[0];
            Press("want " + want.Id);
            yield return Until(() => Find("drop " + want.Id) != null, "it to be up");
            Career.Escape();
            Assert.That(_ui.Root.Query(className: "tape").ToList().Count, Is.EqualTo(1));
            Press("life");
            Press("drop " + want.Id);
            Assert.That(Wants.On(Career.Data.Career.Life).Count(), Is.EqualTo(1), "it asks once more");
            Press("drop " + want.Id);
            yield return Until(() => !Wants.On(Career.Data.Career.Life).Any(), "it to be down");
        }

        /// <summary>He's called something: it takes two presses, for it's for good. Then he learns its first skill and makes a move of his own.</summary>
        [UnityTest]
        public IEnumerator HeAnswersACallingAndNamesHisMove()
        {
            yield return Begun();
            var any = BindingFlags.NonPublic | BindingFlags.Instance;
            var doc = (League)typeof(LocalLeague).GetFields(any).First(f => f.FieldType == typeof(League)).GetValue(Career.League);
            typeof(Life).GetMethod("AfterDay", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { doc, null });
            doc.Career.Life.Scene = null;
            doc.Career.Called = new System.Collections.Generic.List<string> { "showman" };
            typeof(CareerView).GetField("_stale", any)!.SetValue(Career, true);
            yield return Until(() => Career.Data.Career.Called?.Count > 0 && Find("calling") != null, "the way in");
            Press("calling");
            Press("answer showman");
            Assert.That(Career.Data.Career.Calling, Is.Null, "he's asked if he's sure");
            Press("answer showman");
            yield return Until(() => Career.Data.Career.Calling != null, "it to be his");
            Press("learn Signature");
            yield return Until(() => Career.Data.Career.Calling.Skills.Count == 1, "the first of them");
            Assert.That((Career.Data.CallingPoints, Find("learn He Bites First") == null), Is.EqualTo((0, true)), "the next takes something big");
            _ui.Root.Query<TextField>().ToList().Last().value = "The Back Alley";
            Press("First 6");
            yield return Until(() => doc.Career.Calling.Name == "The Back Alley", "its name");
            Assert.That((doc.Career.Calling.First, doc.Career.Calling.Second), Is.EqualTo(((double?)6, (double?)1)), "never the same one twice");
        }

        /// <summary>What he can call is a list on the D-pad: the game waits for it before the puck's down, and what he says is done.</summary>
        [Test]
        public void HeCallsSomething()
        {
            var setup = HockeyGM.Match.Contract.ContractJson.ReadSetup(Fixtures.All()[0].Text);
            setup.ControlledSide = "home";
            var id = setup.Home.Lines.Forwards[0][1];
            setup.Home.Players.First(p => p.Id == id).Skills = new System.Collections.Generic.Dictionary<string, double> { ["coach-on-the-ice"] = 1, ["tape-job"] = 1 };
            setup.People = new System.Collections.Generic.List<HockeyGM.Match.Contract.Person> { new HockeyGM.Match.Contract.Person { Side = "home", Name = "Me", PlayerId = id } };
            _app.StartCareer(setup, new LeagueGame { LeagueName = "Try", Solo = true, Career = true }, null);
            _ui.Screens.Close();
            if (_app.Opening) _app.EndShow();
            void Tap(HockeyGM.Match.View.PadKeys k)
            {
                foreach (var held in new[] { k, HockeyGM.Match.View.PadKeys.None })
                {
                    _app.HeldKeys = held;
                    _app.LookAtCalls();
                    _app.Hurry(2);
                    _ui.Hud.Update(_app, 0.02f);
                }
            }
            Tap(HockeyGM.Match.View.PadKeys.Right);
            Assert.That(_app.Calls!.Open);
            Assert.That(_ui.Hud.Calls.Words, Is.EqualTo("Forecheck"));
            var tick = _app.Match.Tick;
            Tap(HockeyGM.Match.View.PadKeys.Up);
            Assert.That((_ui.Hud.Calls.Words, _app.Match.Tick), Is.EqualTo(("Your stick", tick)), "the game waits");
            Tap(HockeyGM.Match.View.PadKeys.Right);
            Tap(HockeyGM.Match.View.PadKeys.Down);
            Assert.That(_ui.Hud.Calls.Words, Is.EqualTo("Your stick: More curve"));
            Tap(HockeyGM.Match.View.PadKeys.Right);
            Assert.That(_app.Match.Players[_app.Him].Feats.StickAs, Is.EqualTo(1));
            Tap(HockeyGM.Match.View.PadKeys.Left);
            Assert.That(_app.Calls.Open, Is.False);
        }

        /// <summary>Somebody wants an answer: he gives one, reads what came of it, and his word is on the home page. Then he chooses his evenings.</summary>
        [UnityTest]
        public IEnumerator HeIsAskedSomethingAndGivesHisWord()
        {
            // (One who's on the team when camp is over.)
            new SaveFolder(Path.Combine(_dir, "careers")).Begin(new NewCareer { FirstName = "Jake", LastName = "Morrow", Seed = 500, Pos = "C", Archetype = "Two-Way" }).Dispose();
            yield return Opened();
            for (var i = 0; i < 12 && Career.On != CareerView.Page.Scene; i++)
            {
                Press(Find("sim") != null ? "sim" : "on");
                yield return Until(() => !Busy, "a day");
            }
            Assert.That((Career.Data.Scene?.Id, Career.On), Is.EqualTo(("first-word", CareerView.Page.Scene)));
            Press("answer 0");
            yield return Until(() => Find("on") != null, "what came of it");
            Assert.That(Career.On, Is.EqualTo(CareerView.Page.Scene));
            Assert.That(_ui.Root.Query<Label>().ToList().Any(l => l.text == "You gave your word"));
            Press("on");
            yield return Until(() => Career.On == CareerView.Page.Home && Find("life") != null, "home");
            Assert.That(_ui.Root.Query<Label>().ToList().Any(l => l.text.EndsWith("be the first man back", StringComparison.Ordinal)));
            Press("life");
            Press("evening mate");
            var mate = Career.Data.Room[0];
            Press("with " + mate.Id);
            yield return Until(() => Career.Data.Career.Life.Plan == "mate", "his evenings");
            Assert.That(Career.Data.Career.Life.PlanWho, Is.EqualTo(mate.Id));
        }

        private bool Busy => ((System.Collections.ICollection)typeof(CareerView).GetField("_doing", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Career)).Count > 0 || (bool)typeof(CareerView).GetField("_busy", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Career) || Career.Data == null || typeof(CareerView).GetField("_asking", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Career) != null || (bool)typeof(CareerView).GetField("_stale", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Career);

        /// <summary>He rings somebody before he answers, sees which answer was meant, and can talk to the men who'll vote.</summary>
        [UnityTest]
        public IEnumerator HeRingsSomebodyAndTalksTheRoomRound()
        {
            yield return Begun();
            for (var i = 0; i < 12 && Career.Data.Career.Stage == "camp"; i++)
            {
                var day = Career.League.CareerOn();
                yield return Until(() => day.IsCompleted, "a camp day");
            }
            var doc = (League)typeof(LocalLeague).GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).First(f => f.FieldType == typeof(League)).GetValue(Career.League);
            var star = doc.Teams[doc.Career!.TeamId].Roster.First(id => id != doc.Career.PlayerId);
            Life.Of(doc).People[star] = 40;
            Life.Of(doc).Nerve = 90;
            var who = new JsMap<string>();
            who["star"] = star;
            Life.Of(doc).Scene = new CareerMoment { Id = "vote-coach", Who = who };
            typeof(CareerView).GetMethod("Home", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Career, null);
            yield return Until(() => !Busy && Find("ring father") != null, "somebody to ring");
            Press("ring father");
            yield return Until(() => !Busy && Career.Data.Scene?.Said != null, "what he says");
            Assert.That(_ui.Root.Query<Label>().ToList().Count(l => l.text == "What your father would do"), Is.EqualTo(1));
            Press("answer 0");
            yield return Until(() => !Busy && Find("on") != null, "what came of it");
            Press("on");
            yield return Until(() => Find("vote") != null, "the vote, at home");
            Press("vote");
            Press("room " + star);
            yield return Until(() => !Busy && Career.Data.Career.Life!.Vote!.Talked.Has(star), "him listening");
            Assert.That(Career.On, Is.EqualTo(CareerView.Page.Vote));
            _ui.Screens.Escape();
            Press("people");
            Assert.That(Career.On, Is.EqualTo(CareerView.Page.People));
        }

        /// <summary>A season goes by, he asks for more and signs again (which takes two presses), and he's in the list to come back to.</summary>
        [UnityTest]
        public IEnumerator ASeasonGoesByAndHeSigns()
        {
            yield return Begun();
            var reviewed = false;
            for (var i = 0; i < 160 && Career.Data.Next != "offers"; i++)
            {
                reviewed |= Career.On == CareerView.Page.Review;
                // (Whoever's waiting gets the least there is to say.)
                var days = Career.Data.Scene is { } s ? Career.League.AnswerScene(s.Answers.FindLastIndex(a => a.Text != "" && !a.Cannot)) : (System.Threading.Tasks.Task)Career.League.CareerOn(20);
                yield return Until(() => days.IsCompleted, "the days");
                Assert.That(days.IsFaulted, Is.False, days.Exception?.ToString());
                // (Asked from here and not from a button, so the page is told to look again.)
                typeof(CareerView).GetMethod("Home", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Career, null);
                var now = Career.League.MyCareer();
                yield return Until(() => now.IsCompleted && Career.Data.Next == now.Result.Next && Career.Data.Scene?.Id == now.Result.Scene?.Id && Career.Data.Career.Life!.Choices.Count == now.Result.Career.Life!.Choices.Count, "the page");
            }
            Assert.That(reviewed, "the season's review was shown");
            Assert.That(Career.On, Is.EqualTo(CareerView.Page.Offers), "a one-year deal is up");
            // (They may not want him: then it's anybody's after a week.)
            while (Career.Data.Career.Offers!.Count == 0)
            {
                var day = Career.Data.Business.Talks!.Day;
                Press("sleep");
                yield return Until(() => !Busy && Career.Data.Business.Talks!.Day != day, "a night's sleep");
            }
            var (pay, left) = (Career.Data.Career.Offers[0].Salary, Career.Data.Offers[0].Patience);
            Press("more 0");
            yield return Until(() => !Busy && Career.Data.Offers[0].Patience < left, "an answer");
            Assert.That(Career.Data.Career.Offers[0].Salary, Is.GreaterThan(pay), "they came up");
            Press("bonus 0");
            yield return Until(() => !Busy && Career.Data.Career.Offers[0].Bonus != null, "a clause");
            Press("offer 0");
            for (var n = 0; n < 5; n++) _ui.Tick(0.05f);
            Assert.That(Career.Data.Next, Is.EqualTo("offers"), "one press only asks");
            Press("offer 0");
            yield return Until(() => Career.On == CareerView.Page.Home, "him signed");
            Press("life");
            Assert.That(_ui.Root.Query<Label>().ToList().Any(l => l.text.Contains(" pays $")), "his bonus is among his money");
            Assert.That(_ui.Root.Query<Label>().ToList().Any(l => l.text == "Hands"), "and what his hands have been through");
            _ui.Screens.Escape();
            _ui.Screens.Escape();
            yield return Until(() => _ui.Root.Query<Button>().ToList().Any(b => b.name.StartsWith("open ", StringComparison.Ordinal)), "the list");
            Assert.That(_ui.Root.Query<Label>().ToList().Any(l => l.text == "Jake Morrow"));
        }
    }
}
